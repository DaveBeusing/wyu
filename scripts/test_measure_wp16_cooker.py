"""Parser/gate tests only; synthetic records are never native qualification evidence."""
import copy
import importlib.util
import json
from pathlib import Path
import unittest
import sys
import tempfile

sys.dont_write_bytecode = True

spec = importlib.util.spec_from_file_location("campaign", Path(__file__).with_name("Measure-Wp16Cooker.py"))
campaign = importlib.util.module_from_spec(spec)
spec.loader.exec_module(campaign)


class CampaignTests(unittest.TestCase):
    def test_installed_payload_receipt_rejects_managed_code_mutation(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            exe = root / "WorldsYetUnseen.Client.exe"
            exe.write_bytes(b"apphost")
            (root / "WorldsYetUnseen.Client.dll").write_bytes(b"managed code")
            version = "0.1.0-dev.123.1"
            (root / "WorldsYetUnseen.Client.deps.json").write_text(json.dumps({
                "libraries": {"Groundwork." + str(n) + "/" + version: {} for n in range(10)}}))
            receipt = dict(schemaVersion=1, sdk="10.0.403", runtime="10.0.14",
                           groundworkCommit="1" * 40, groundworkManifestSha256="2" * 64,
                           groundworkVersion=version,
                           payload=[dict(path=p.name, sha256=campaign.file_hash(p)) for p in root.iterdir()])
            data = json.dumps(receipt).encode()
            campaign.verify_payload(exe, data)
            (root / "WorldsYetUnseen.Client.dll").write_bytes(b"changed actual code")
            with self.assertRaises(ValueError):
                campaign.verify_payload(exe, data)
            receipt["payload"][0]["path"] = "../outside"
            with self.assertRaises(ValueError):
                campaign.verify_payload(exe, json.dumps(receipt).encode())

    def rows(self):
        measurement = dict(Epoch=1, TimestampFrequency=1000000, Status=0, DroppedSamples=0,
                           FrameGpuMicroseconds=1000, PropGpuMicroseconds=500,
                           VisibilityCpuMicroseconds=20, LodCpuMicroseconds=30,
                           DrawRecordingCpuMicroseconds=40, RenderOwnerAllocatedBytes=0,
                           SourceCpuBytes=10, ResidentCpuBytes=20, PendingCpuBytes=0, ScratchCpuBytes=30,
                           RetainedCpuUpperBoundBytes=100, MeasurementCpuUpperBoundBytes=100)
        return [dict(frame=n, sequence=n + 60, Seed=42, Phase="dense", propsEnabled=True,
                     selector="cooked", width=1920, height=1080, PayloadBytes=0, UploadBytes=100,
                     Draws=4, NativeBytes=100, livePropBacking=100, retainedPropBacking=0,
                     submittedAfterCulling=52001, boulderNear=1000, boulderFar=1000, boulderDraws=2,
                     producerCpuUpperBound=100, cameraInput=dict(phaseFrame=n - 1, X=0, Y=0, Z=0, angle=0, lift=0),
                     measurement=dict(measurement, Sequence=n + 60)) for n in range(1, 2001)]

    def check(self, rows):
        traces = "\n".join(f"COOKED-PROP mode=cooked asset={fixture} triangles=1" for fixture in ("BoulderLod0", "BoulderLod1", "ConstructionBlock"))
        return campaign.summarize(traces + "\n" + "\n".join(campaign.PREFIX + json.dumps(r) for r in rows), 42, "dense", "cooked")

    def test_exact_denominator_and_percentiles(self):
        self.assertEqual(self.check(self.rows())["measuredFrames"], 2000)
        self.assertEqual(campaign.percentile([1, 2, 3, 4], 95), 4)

    def test_missing_duplicate_unavailable_and_wrong_arm_fail(self):
        for mutation in (lambda rows: rows.pop(),
                         lambda rows: rows[9].update(frame=9),
                         lambda rows: rows[9]["measurement"].update(Sequence=1),
                         lambda rows: rows[9]["measurement"].update(FrameGpuMicroseconds=None),
                         lambda rows: rows[9].update(propsEnabled=False),
                         lambda rows: rows[9]["measurement"].update(DroppedSamples=1)):
            rows = self.rows()
            mutation(rows)
            with self.assertRaises(ValueError):
                self.check(rows)

    def test_allocation_payload_and_percentile_bounds_fail(self):
        for key, value in (("RenderOwnerAllocatedBytes", 1), ("PropGpuMicroseconds", 3001),
                           ("VisibilityCpuMicroseconds", 501), ("RetainedCpuUpperBoundBytes", 64 * 1024**2)):
            rows = self.rows()
            for row in rows:
                row["measurement"][key] = value
            with self.assertRaises(ValueError):
                self.check(rows)
        rows = self.rows()
        rows[0]["PayloadBytes"] = 1
        with self.assertRaises(ValueError):
            self.check(rows)


if __name__ == "__main__":
    unittest.main()
