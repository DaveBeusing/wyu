"""Bounded source-overlay WP16 diagnostic, not immutable-package qualification.

Reuses the frozen 2,000-frame oracle; never launches an installer or resumes a
failed run. Before/candidate/candidate/before ordering limits ordering bias.
"""
import argparse
import importlib.util
import json
import os
from pathlib import Path
import re
import subprocess
import sys

spec = importlib.util.spec_from_file_location("wp16", Path(__file__).with_name("Measure-Wp16Cooker.py"))
wp16 = importlib.util.module_from_spec(spec)
spec.loader.exec_module(wp16)
ALLOWED = {f"Groundwork.{name}.dll" for name in
           ("Core", "Platform.Windows", "Rendering", "Rendering.D3D12", "Voxels")}


def verify_variant(root, receipt, variant):
    root = root.resolve(strict=True)
    overrides = variant["overrides"]
    if set(overrides) != ALLOWED or not re.fullmatch(r"[a-f0-9]{40}", variant["source"]):
        raise ValueError("Only the explicitly declared five-module source overlay is supported")
    expected_names = {entry["path"] for entry in receipt["payload"]}
    if {p.relative_to(root).as_posix() for p in root.rglob("*") if p.is_file()} != expected_names:
        raise ValueError("Diagnostic directory has missing or extra payload files")
    for entry in receipt["payload"]:
        relative = entry["path"]
        path = root.joinpath(*relative.split("/"))
        path.resolve(strict=True).relative_to(root)
        for ancestor in (path, *path.parents):
            if ancestor.is_symlink() or getattr(ancestor.lstat(), "st_file_attributes", 0) & 0x400:
                raise ValueError("Diagnostic payload must not traverse reparse points")
            if ancestor == root:
                break
        expected = overrides.get(relative, entry["sha256"])
        if not re.fullmatch(r"[a-fA-F0-9]{64}", expected) or wp16.file_hash(path) != expected.lower():
            raise ValueError("Diagnostic payload differs: " + relative)
    if not ALLOWED <= {entry["path"] for entry in receipt["payload"]}:
        raise ValueError("Frozen manifest does not bind every overlay module")


def run(args):
    config_path = args.configuration.resolve(strict=True)
    if config_path.stat().st_size > 1024 * 1024:
        raise ValueError("Configuration exceeds one MiB")
    config = json.loads(config_path.read_text(encoding="utf-8-sig"))
    if config.get("schemaVersion") != 1 or config.get("kind") != "unqualified-source-overlay":
        raise ValueError("Expected an explicitly unqualified diagnostic configuration")
    root = config_path.parent
    receipt_bytes = (root / "baseline-receipt.json").read_bytes()
    # This check applies ONLY to the untouched frozen payload, not the overlays.
    receipt = wp16.verify_payload(root / "baseline" / "WorldsYetUnseen.Client.exe", receipt_bytes)
    if wp16.file_hash(root / "baseline-receipt.json") != config["baselineReceiptSha256"]:
        raise ValueError("Frozen package receipt changed")
    variants = config["variants"]
    if set(variants) != {"before", "candidate"}:
        raise ValueError("Expected exactly before and candidate variants")
    for name in variants:
        verify_variant(root / name, receipt, variants[name])
    evidence = args.evidence.resolve()
    evidence.mkdir(parents=True, exist_ok=False)
    phases = ("lod-transition",) if args.allocation_recheck else ("dense", "lod-transition")
    order = ("candidate", "candidate") if args.allocation_recheck else ("before", "candidate", "candidate", "before")
    result = {"kind": config["kind"], "configurationSha256": wp16.file_hash(config_path),
              "sources": {k: v["source"] for k, v in variants.items()}, "runs": [],
              "matrix": "seed20261111; 2xLOD/cooked allocation-only; 60+2000 frames" if args.allocation_recheck else
                        "seed20261111; dense/LOD; off/cooked; ABBA; 60+2000 frames",
              "dataStatus": "PENDING", "productionQualified": False, "defaultActivation": False}
    target = evidence / "pilot.json"
    for phase in phases:
        for trial, variant in enumerate(order, 1):
            for arm in (("cooked",) if args.allocation_recheck else ("off", "cooked") if trial % 2 else ("cooked", "off")):
                executable = root / variant / "WorldsYetUnseen.Client.exe"
                verify_variant(executable.parent, receipt, variants[variant])
                directory = evidence / f"{phase}-{trial}-{variant}-{arm}"
                directory.mkdir()
                environment = {k: v for k, v in os.environ.items() if not k.upper().startswith(
                    ("WYU_", "GROUNDWORK_", "NUGET_", "DOTNET_", "COMPLUS_", "CORECLR_"))}
                environment.update(wp16.FIXED_SETTINGS)
                environment.update({"__COMPAT_LAYER": "HIGHDPIAWARE", "WYU_WP16_QUALIFICATION_SEED": "20261111",
                                    "WYU_WP16_QUALIFICATION_PHASE": phase,
                                    "WYU_WP16_QUALIFICATION_PROPS": "off" if arm == "off" else "on",
                                    "WYU_STATIC_PROP_ASSETS": "cooked", "WYU_DENSE_CAPTURE_DIR": str(directory)})
                log_path = directory / "native.log"
                with log_path.open("x", encoding="utf-8") as output:
                    process = subprocess.run([str(executable), "--wp16-cooked-qualification", "hardware"],
                                             cwd=executable.parent, env=environment, stdout=output,
                                             stderr=subprocess.STDOUT, timeout=360, check=False)
                text = log_path.read_text(encoding="utf-8")
                row = {"phase": phase, "trial": trial, "variant": variant, "arm": arm,
                       "exitCode": process.returncode, "log": log_path.relative_to(evidence).as_posix(),
                       "logSha256": wp16.file_hash(log_path)}
                try:
                    summary = wp16.summarize(text, 20261111, phase, arm, strict=False)
                    if process.returncode and "Dense qualification produced a native debug warning." not in text:
                        raise ValueError("Native process failed outside the known warning gate")
                    if process.returncode:
                        summary["gateFailures"].append("Native zero-warning gate failed")
                    row.update(summary=summary, dataStatus="PASSED")
                except (ValueError, KeyError) as error:
                    row.update(error=str(error), dataStatus="CHANGES REQUIRED")
                result["runs"].append(row)
                target.write_text(json.dumps(result, indent=2), encoding="utf-8")
                print(f"{phase} trial={trial} {variant}/{arm}: {row['dataStatus']}", flush=True)
                if row["dataStatus"] != "PASSED":
                    return 1
    hashes = {phase: {r["summary"]["cameraInputsSha256"] for r in result["runs"] if r["phase"] == phase}
              for phase in phases}
    if any(len(values) != 1 for values in hashes.values()):
        raise ValueError("Before/candidate/off/cooked camera inputs differ")
    comparisons = []
    for phase in hashes:
        for trial in (() if args.allocation_recheck else range(1, 5)):
            pair = {r["arm"]: r["summary"] for r in result["runs"] if r["phase"] == phase and r["trial"] == trial}
            delta = {p: pair["cooked"]["metrics"]["FrameGpuMicroseconds"][p] /
                     pair["off"]["metrics"]["FrameGpuMicroseconds"][p] - 1 for p in ("p95", "p99")}
            comparisons.append({"phase": phase, "trial": trial, "relativeGpu": delta,
                                "status": "PASSED" if delta["p95"] <= .15 and delta["p99"] <= .20 else "CHANGES REQUIRED"})
    result.update(dataStatus="PASSED", measuredFrames=4000 if args.allocation_recheck else 32000, comparisons=comparisons,
                  allocationGate="PASSED" if all(r["summary"]["metrics"]["RenderOwnerAllocatedBytes"]["max"] == 0
                                                for r in result["runs"] if r["variant"] == "candidate") else "CHANGES REQUIRED",
                  status="CHANGES REQUIRED" if any(r["summary"]["gateFailures"] for r in result["runs"] if r["variant"] == "candidate") or
                  any(c["status"] != "PASSED" for c in comparisons if c["trial"] in (2, 3)) else "PASSED")
    target.write_text(json.dumps(result, indent=2), encoding="utf-8")
    return 0 if result["status"] == "PASSED" else 1


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--configuration", type=Path, required=True)
    parser.add_argument("--evidence", type=Path, required=True)
    parser.add_argument("--allocation-recheck", action="store_true", help="Only two LOD/cooked runs; no paired GPU qualification")
    try:
        sys.exit(run(parser.parse_args()))
    except (ValueError, OSError, subprocess.TimeoutExpired) as error:
        print(str(error), file=sys.stderr)
        sys.exit(1)
