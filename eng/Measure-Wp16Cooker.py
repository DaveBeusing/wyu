"""Serial, resumable WP16 native campaign. No process-wall-time GPU estimates.

Run the installed executable from one immutable verified package. Each output
directory is exclusive; failed rows are retained and never treated as passed.
"""
import argparse
import hashlib
import json
import math
import os
from pathlib import Path
from pathlib import PurePosixPath
import re
import subprocess
import sys

PREFIX = "WP16 DENSE FRAME "
PHASES = ("dense", "rapid-turn", "lod-transition")
METRICS = ("FrameGpuMicroseconds", "PropGpuMicroseconds", "VisibilityCpuMicroseconds",
           "LodCpuMicroseconds", "DrawRecordingCpuMicroseconds", "RenderOwnerAllocatedBytes")
FIXED_SETTINGS = {"WYU_WP15": "on", "WYU_PACKAGE_E": "on", "WYU_PACKAGE_G": "on",
                  "WYU_WP13_MEASURE": "on", "WYU_STATIC_PROP_ASSETS_TRACE": "1"}


def file_hash(path):
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(65536), b""):
            digest.update(block)
    return digest.hexdigest()


def verify_payload(exe, receipt):
    """Recheck an externally verified installer manifest; never infer producer approval."""
    if len(receipt) > 1024 * 1024:
        raise ValueError("Installer receipt exceeds one MiB")
    manifest = json.loads(receipt)
    if (manifest.get("schemaVersion") != 1 or manifest.get("sdk") != "10.0.403"
            or manifest.get("runtime") != "10.0.14"
            or not re.fullmatch(r"[a-fA-F0-9]{40}", manifest.get("groundworkCommit", ""))
            or not re.fullmatch(r"[a-fA-F0-9]{64}", manifest.get("groundworkManifestSha256", ""))
            or not re.fullmatch(r"0\.1\.0-dev\.[0-9]+\.[0-9]+", manifest.get("groundworkVersion", ""))):
        raise ValueError("Expected a verified versioned installer manifest")
    entries = manifest.get("payload", [])
    if not 1 <= len(entries) <= 1024:
        raise ValueError("Invalid bounded installer payload list")
    root = exe.parent
    names = set()
    total = 0
    for entry in entries:
        name = entry["path"]
        path = PurePosixPath(name)
        if (path.is_absolute() or any(p in ("", ".", "..") for p in name.split("/"))
                or "\\" in name or ":" in name or name.lower() in names
                or not re.fullmatch(r"[a-fA-F0-9]{64}", entry["sha256"])):
            raise ValueError("Unsafe or repeated installed payload path")
        names.add(name.lower())
        actual = root.joinpath(*path.parts)
        for ancestor in (actual, *actual.parents):
            if getattr(ancestor.lstat(), "st_file_attributes", 0) & 0x400 or ancestor.is_symlink():
                raise ValueError("Installed payload must not traverse reparse points")
            if ancestor == root:
                break
        actual.resolve(strict=True).relative_to(root.resolve(strict=True))
        if not actual.is_file():
            raise ValueError("Installed payload is not a regular file")
        total += actual.stat().st_size
        if total > 512 * 1024**2 or file_hash(actual) != entry["sha256"].lower():
            raise ValueError("Installed payload size or digest mismatch: " + name)
    if exe.name.lower() not in names or "worldsyetunseen.client.dll" not in names:
        raise ValueError("Receipt does not bind the executable and managed client")
    deps = json.loads((root / "WorldsYetUnseen.Client.deps.json").read_text(encoding="utf-8-sig"))
    engines = [key for key in deps["libraries"] if key.startswith("Groundwork.")]
    if len(engines) != 10 or any(key.split("/")[1] != manifest["groundworkVersion"] for key in engines):
        raise ValueError("Installed engine dependency tuple differs from receipt")
    return manifest


def percentile(values, percentile):
    values = sorted(values)
    return values[max(0, math.ceil(len(values) * percentile / 100) - 1)]


def summarize(log, seed, phase, arm, strict=True):
    gate_failures = []
    expected_mode = "legacy" if arm == "legacy" else "cooked"
    if "COOKED-PROP mode=fallback" in log or any(f"COOKED-PROP mode={expected_mode} asset={fixture} " not in log for fixture in ("BoulderLod0", "BoulderLod1", "ConstructionBlock")):
        raise ValueError("Actual asset-arm trace is incomplete or used fallback")
    rows = [json.loads(line[len(PREFIX):]) for line in log.splitlines() if line.startswith(PREFIX)]
    if len(rows) != 2000 or [r["frame"] for r in rows] != list(range(1, 2001)):
        raise ValueError("Exactly 2,000 consecutive measured frames are required")
    sequences = [r["sequence"] for r in rows]
    if sequences != sorted(set(sequences)):
        raise ValueError("Repeated or unordered native frame sequence")
    for row in rows:
        m = row["measurement"]
        if row["cameraInput"]["phaseFrame"] != row["frame"] - 1:
            raise ValueError("Measured camera input index differs from frame index")
        if (row["Seed"] != seed or row["Phase"] != phase or row["propsEnabled"] != (arm != "off")
                or row["selector"] != ("legacy" if arm == "legacy" else "cooked")
                or (row["width"], row["height"]) != (1920, 1080)
                or m["Sequence"] != row["sequence"] or m["TimestampFrequency"] <= 0
                or m["Status"] not in (0, "Retired") or m["DroppedSamples"] != 0):
            raise ValueError("Measurement identity, availability, phase, size or sample-loss mismatch")
        for key in METRICS:
            if not isinstance(m[key], (float, int)) or not math.isfinite(m[key]) or m[key] < 0:
                raise ValueError("Unavailable or invalid metric: " + key)
        if (phase != "lod-transition" and row["PayloadBytes"] != 0) or row["UploadBytes"] > 2 * 1024**2 or row["Draws"] > 96:
            raise ValueError("Camera-only payload/upload/draw bound failed")
        if max(row["NativeBytes"], row["livePropBacking"] + row["retainedPropBacking"],
               m["RetainedCpuUpperBoundBytes"] + m["MeasurementCpuUpperBoundBytes"] + row["producerCpuUpperBound"]) > 64 * 1024**2:
            raise ValueError("Prop memory bound failed")
        if arm == "off" and (row["submittedAfterCulling"] != 0 or m["PropGpuMicroseconds"] != 0):
            raise ValueError("Disabled baseline contains props")
        if arm != "off" and phase == "dense" and (row["submittedAfterCulling"] != 52001
                or row["boulderNear"] != 1000 or row["boulderFar"] != 1000 or row["boulderDraws"] != 2):
            raise ValueError("Dense post-cull population or Boulder draw gate failed")
        if m["RenderOwnerAllocatedBytes"] != 0:
            gate_failures.append("Post-warmup render-owner prop allocation is nonzero")
    if percentile([r["measurement"]["PropGpuMicroseconds"] for r in rows], 95) > 2000 or percentile([r["measurement"]["PropGpuMicroseconds"] for r in rows], 99) > 3000:
        gate_failures.append("Prop GPU p95/p99 exceeds 2/3 ms")
    if percentile([sum(r["measurement"][k] for k in ("VisibilityCpuMicroseconds", "LodCpuMicroseconds", "DrawRecordingCpuMicroseconds")) for r in rows], 99) > 500:
        gate_failures.append("Combined prop CPU p99 exceeds 0.50 ms")
    if strict and gate_failures:
        raise ValueError("; ".join(sorted(set(gate_failures))))
    if phase == "lod-transition":
        summaries = [json.loads(line[len("WP16 DENSE SUMMARY "):]) for line in log.splitlines() if line.startswith("WP16 DENSE SUMMARY ")]
        if len(summaries) != 1 or summaries[0]["coverageTransitions"] < 10 or summaries[0]["additionalTerrainBrickRequests"] != 0:
            raise ValueError("Missing actual streaming coverage receipt")
        if arm != "off" and (summaries[0]["lodInstanceTransitions"] == 0 or summaries[0]["stableHysteresisSamples"] == 0 or max(r["PayloadBytes"] for r in rows) == 0):
            raise ValueError("Missing actual LOD hysteresis or streaming upload evidence")
    return {"gateFailures": sorted(set(gate_failures)), "measuredFrames": len(rows), "firstSequence": sequences[0], "lastSequence": sequences[-1],
            "cameraInputsSha256": hashlib.sha256(json.dumps([r["cameraInput"] for r in rows], sort_keys=True, separators=(",", ":")).encode()).hexdigest(),
            "metrics": {key: {"p50": percentile([r["measurement"][key] for r in rows], 50),
                              "p95": percentile([r["measurement"][key] for r in rows], 95),
                              "p99": percentile([r["measurement"][key] for r in rows], 99),
                              "max": max(r["measurement"][key] for r in rows)} for key in METRICS}}


def run(args):
    exe = args.executable.resolve(strict=True)
    evidence = args.evidence.resolve()
    # Producer provenance is checked externally; this additionally binds every
    # installed code/resource byte on initial launch, resume and before each run.
    receipt = args.package_receipt.resolve(strict=True).read_bytes()
    verify_payload(exe, receipt)
    evidence.mkdir(parents=True, exist_ok=True)
    identity = {"executable": str(exe), "executableSha256": hashlib.sha256(exe.read_bytes()).hexdigest(),
                "packageReceiptSha256": hashlib.sha256(receipt).hexdigest(),
                "warmupFrames": 60, "measuredFramesPerRun": 2000, "pairsPerPhase": 5,
                "phaseInputs": "fixed-frame-index", "gpuSource": "native-retired-timestamp-query",
                "selectedSeeds": sorted(set(args.seeds)), "selectedPhases": sorted(set(args.phases)),
                "fixedSettings": FIXED_SETTINGS,
                "lifecycleAndProtectedMixedLoad": "NOT INCLUDED; separate real-world proof required"}
    campaign = {"identity": identity, "runs": [], "comparisons": [], "status": "BLOCKED"}
    target = evidence / "campaign.json"
    if target.exists():
        campaign = json.loads(target.read_text(encoding="utf-8"))
        if campaign["identity"] != identity:
            raise ValueError("Resume executable/package identity differs")
    else:
        with (evidence / "package-receipt.json").open("xb") as output:
            output.write(receipt)
    for seed in args.seeds:
        for phase in args.phases:
            for pair in range(1, 6):
                result = {}
                # Alternation reduces monotonic heat/clock bias; all arms use
                # the same executable/package and fixed camera samples.
                arms = ("off", "legacy", "cooked") if pair % 2 else ("cooked", "legacy", "off")
                for arm in arms:
                    verify_payload(exe, receipt)
                    name = f"seed-{seed}-{phase}-pair-{pair}-{arm}"
                    directory = evidence / name
                    previous = [r for r in campaign["runs"] if (r["seed"], r["phase"], r["pair"], r["arm"]) == (seed, phase, pair, arm)]
                    if previous:
                        if len(previous) != 1 or previous[0].get("dataStatus") != "PASSED":
                            raise ValueError("Existing failed run retained; use fresh campaign directory for a corrected rerun")
                        result[arm] = summarize((directory / "native.log").read_text(encoding="utf-8"), seed, phase, arm, strict=False)
                        continue
                    directory.mkdir()
                    environment = {key: value for key, value in os.environ.items()
                                   if not key.upper().startswith(("WYU_", "GROUNDWORK_", "NUGET_", "DOTNET_", "COMPLUS_", "CORECLR_"))}
                    environment.update(FIXED_SETTINGS)
                    environment.update({"__COMPAT_LAYER": "HIGHDPIAWARE", "WYU_WP16_QUALIFICATION_SEED": str(seed),
                                        "WYU_WP16_QUALIFICATION_PHASE": phase,
                                        "WYU_WP16_QUALIFICATION_PROPS": "off" if arm == "off" else "on",
                                        "WYU_STATIC_PROP_ASSETS": "legacy" if arm == "legacy" else "cooked",
                                        "WYU_STATIC_PROP_ASSETS_TRACE": "1", "WYU_WP15": "on",
                                        "WYU_PACKAGE_E": "on", "WYU_PACKAGE_G": "on", "WYU_WP13_MEASURE": "on",
                                        "WYU_DENSE_CAPTURE_DIR": str(directory)})
                    with (directory / "native.log").open("x", encoding="utf-8") as output:
                        completed = subprocess.run([str(exe), "--wp16-cooked-qualification", "hardware"],
                                                   env=environment, stdout=output, stderr=subprocess.STDOUT,
                                                   timeout=360, check=False)
                    entry = {"seed": seed, "phase": phase, "pair": pair, "arm": arm,
                             "exitCode": completed.returncode, "log": str(directory / "native.log")}
                    try:
                        native_log = (directory / "native.log").read_text(encoding="utf-8")
                        entry["summary"] = summarize(native_log, seed, phase, arm, strict=False)
                        if completed.returncode != 0 and "Dense qualification produced a native debug warning." not in native_log:
                            raise ValueError("Native shutdown/debug validation failed")
                        if completed.returncode != 0:
                            entry["summary"]["gateFailures"].append("Native debug warning zero-warning gate failed")
                        entry["dataStatus"] = "PASSED"
                        entry["status"] = "CHANGES REQUIRED" if entry["summary"]["gateFailures"] else "PASSED"
                        result[arm] = entry["summary"]
                    except (ValueError, KeyError) as error:
                        entry.update(status="CHANGES REQUIRED", dataStatus="CHANGES REQUIRED", error=str(error))
                    campaign["runs"].append(entry)
                    target.write_text(json.dumps(campaign, indent=2), encoding="utf-8")
                    if entry["dataStatus"] != "PASSED":
                        return 1
                comparison = {"seed": seed, "phase": phase, "pair": pair,
                              "totalGpuP95DeltaMicroseconds": result["cooked"]["metrics"]["FrameGpuMicroseconds"]["p95"] - result["off"]["metrics"]["FrameGpuMicroseconds"]["p95"],
                              "cookedMinusLegacy": {k: {p: result["cooked"]["metrics"][k][p] - result["legacy"]["metrics"][k][p]
                                                        for p in ("p50", "p95", "p99", "max")} for k in METRICS}}
                comparison["status"] = "PASSED"
                if len({result[arm]["cameraInputsSha256"] for arm in arms}) != 1:
                    raise ValueError("Paired arms used different camera inputs")
                for percentile_name, limit in (("p95", 0.15), ("p99", 0.20)):
                    baseline = result["off"]["metrics"]["FrameGpuMicroseconds"][percentile_name]
                    enabled = result["cooked"]["metrics"]["FrameGpuMicroseconds"][percentile_name]
                    if baseline <= 0 or enabled > baseline * (1 + limit):
                        comparison["status"] = "CHANGES REQUIRED"
                campaign["comparisons"] = [c for c in campaign["comparisons"] if (c["seed"], c["phase"], c["pair"]) != (seed, phase, pair)]
                campaign["comparisons"].append(comparison)
                target.write_text(json.dumps(campaign, indent=2), encoding="utf-8")
    full_matrix = set(args.seeds) == {42, 20261111} and set(args.phases) == set(PHASES) and len(campaign["runs"]) == 90 and len(campaign["comparisons"]) == 30
    campaign["scopedNativeMatrixStatus"] = "PASSED"
    campaign["nativeMatrixStatus"] = "PASSED" if full_matrix else "BLOCKED: selected subset only"
    campaign["nativeAcceptanceStatus"] = "CHANGES REQUIRED" if any(r["status"] != "PASSED" for r in campaign["runs"]) or any(c["status"] != "PASSED" for c in campaign["comparisons"]) else "PASSED"
    # Full acceptance additionally needs the issue-defined numeric gates,
    # lifecycle/mixed-load checks and independent visual/hardware approval.
    target.write_text(json.dumps(campaign, indent=2), encoding="utf-8")
    return 0 if campaign["nativeAcceptanceStatus"] == "PASSED" else 1


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--executable", type=Path, required=True)
    parser.add_argument("--package-receipt", type=Path, required=True)
    parser.add_argument("--evidence", type=Path, required=True)
    parser.add_argument("--seeds", type=int, nargs="+", choices=(42, 20261111), default=[42, 20261111])
    parser.add_argument("--phases", nargs="+", choices=PHASES, default=list(PHASES))
    try:
        sys.exit(run(parser.parse_args()))
    except (ValueError, OSError, subprocess.TimeoutExpired) as error:
        print(str(error), file=sys.stderr)
        sys.exit(1)
