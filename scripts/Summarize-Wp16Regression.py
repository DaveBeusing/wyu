"""Recompute compact WP16 pilot evidence from hash-bound raw logs, without launching a renderer."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import re

spec = importlib.util.spec_from_file_location("wp16", Path(__file__).with_name("Measure-Wp16Cooker.py"))
wp16 = importlib.util.module_from_spec(spec)
spec.loader.exec_module(wp16)


def summarize(path):
    receipt = json.loads(path.read_text(encoding="utf-8-sig"))
    result = {k: v for k, v in receipt.items() if k != "runs"}
    result["runs"] = []
    for run in receipt["runs"]:
        log_path = path.parent / run["log"]
        if wp16.file_hash(log_path) != run["logSha256"]:
            raise ValueError("Raw log hash differs")
        text = log_path.read_text(encoding="utf-8")
        rows = [json.loads(line[len(wp16.PREFIX):]) for line in text.splitlines() if line.startswith(wp16.PREFIX)]
        recalculated = wp16.summarize(text, 20261111, run["phase"], run["arm"], strict=False)
        if recalculated["cameraInputsSha256"] != run["summary"]["cameraInputsSha256"]:
            raise ValueError("Raw camera input differs")
        cpu = [sum(row["measurement"][key] for key in
                   ("VisibilityCpuMicroseconds", "LodCpuMicroseconds", "DrawRecordingCpuMicroseconds")) for row in rows]
        item = {k: v for k, v in run.items() if k != "summary"}
        item["summary"] = recalculated
        item["combinedCpuMicroseconds"] = {key: wp16.percentile(cpu, percentile) for key, percentile in (("p50", 50), ("p95", 95), ("p99", 99))}
        item["allocationEvents"] = [{"frame": r["frame"], "sequence": r["sequence"],
                                     "bytes": r["measurement"]["RenderOwnerAllocatedBytes"],
                                     "payloadBytes": r["PayloadBytes"], "metadataBytes": r["MetadataBytes"]}
                                    for r in rows if r["measurement"]["RenderOwnerAllocatedBytes"]]
        item["uploads"] = {"metadataTotal": sum(r["MetadataBytes"] for r in rows),
                           "metadataFrames": sum(r["MetadataBytes"] > 0 for r in rows),
                           "payloadTotal": sum(r["PayloadBytes"] for r in rows),
                           "payloadFrames": sum(r["PayloadBytes"] > 0 for r in rows),
                           "maximum": max(r["UploadBytes"] for r in rows)}
        item["accountedCpuMaximum"] = max(r["measurement"]["RetainedCpuUpperBoundBytes"] +
                                         r["measurement"]["MeasurementCpuUpperBoundBytes"] + r["producerCpuUpperBound"] for r in rows)
        item["nativeBackingMaximum"] = max(r["livePropBacking"] + r["retainedPropBacking"] for r in rows)
        item["nativeWarningIds"] = re.findall(r'"Id":(\d+),"Name":"([^"]+)"', text)
        native = [json.loads(line[len("WP16 NATIVE DEBUG "):]) for line in text.splitlines() if line.startswith("WP16 NATIVE DEBUG ")]
        if len(native) != 1:
            raise ValueError("Expected one final native diagnostic record")
        item["nativeDebug"] = native[0]
        item["nativeSummaryLines"] = [line for line in text.splitlines() if line.startswith("D3D12 live-object report:")]
        captures = [json.loads(line[len("WP16 DENSE CAPTURE "):]) for line in text.splitlines() if line.startswith("WP16 DENSE CAPTURE ")]
        if len(captures) != 1 or Path(captures[0]["file"]).name != captures[0]["file"]:
            raise ValueError("Expected one bounded first capture")
        capture = log_path.parent / captures[0]["file"]
        data = capture.read_bytes()
        if hashlib.sha256(data).hexdigest() != captures[0]["sha256"]:
            raise ValueError("Capture digest differs")
        item["capture"] = {**captures[0], "pixelSha256": hashlib.sha256(data[54:]).hexdigest()}
        result["runs"].append(item)
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pilot", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    result = summarize(args.pilot.resolve(strict=True))
    with args.output.open("x", encoding="utf-8") as target:
        json.dump(result, target, indent=2)
