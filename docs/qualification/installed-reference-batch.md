# Installed reference batch

`scripts/Measure-InstalledReferenceBatch.ps1` runs the installed comparisons for
[Groundwork #211](https://github.com/DaveBeusing/Groundwork/issues/211) and
[Groundwork #212](https://github.com/DaveBeusing/Groundwork/issues/212) in one
unattended pass on the Windows reference workstation. It only orchestrates the
existing runners; their checks, limits and gates are unchanged. The result is
diagnostic evidence for the pinned package, not installed qualification.

| Step | Issue | Runner | Arms |
| --- | --- | --- | --- |
| R09 | #211 | `Measure-WyuR09.ps1` on the R09 installer | `FullSignScan` versus `ConservativeProof` in the same installed binary, `R09Pairs` alternating pairs (default 3), 5 measured flights per cohort, Normal and Retry, upload-latency trace, `AtHandoff` recovery |
| Orbit | #212 | `Capture-NativeOrbitSmoke.ps1` on the Orbit reference installer | Two A/B/A/C captures at the native target: Horizon only, then Horizon with `-NormalCone` (C arm only); vertex material, route trace, explicitly requested and verified 1920�1080 reference extent |

The WP16 installed prop route (#114) needs its own diagnostic-roots configuration
and is not part of this batch.

## Prerequisites

- WYU at the pin of Groundwork `0.1.0-dev.50609350325.1` (master `25f93b5`), whose
  immutable archive contains the normal-cone engine path (Groundwork PR 389).
- .NET SDK 10.0.403, reviewed Inno Setup 6.7.3, PowerShell 7, NVIDIA adapter,
  interactive non-elevated desktop, no other measurement running.

## Build and install (about 15 minutes)

Download all release assets of the archive into one directory (`$packages`) and
build both installers with the verified consumer from a clean checkout:

```powershell
$engine = @{ ArtifactDirectory = $packages; ExpectedManifestSha256 = '<manifest sha256>'
  ExpectedSourceCommit = '25f93b594fd95331d38c835a6e975836ef2c82f7'; ExpectedVersion = '0.1.0-dev.50609350325.1' }
./scripts/Test-VerifiedGroundworkConsumer.ps1 @engine -InstallerCompiler $iscc -InstallerOutputDirectory D:\wyu-r09 -R09MeasurementInstaller
./scripts/Test-VerifiedGroundworkConsumer.ps1 @engine -InstallerCompiler $iscc -InstallerOutputDirectory D:\wyu-orbit -OrbitReferenceInstaller
dotnet build scripts/OrbitGroupProbe -c Release
```

Install both EXEs (each has its own application ID and directory) and verify each
payload against its `installer-manifest.json`. Record both manifest SHA-256 values.

## Run (about 60–90 minutes)

```powershell
pwsh -NoProfile -File scripts/Measure-InstalledReferenceBatch.ps1 -OutputDirectory D:\measurements\installed-2026-12-20 `
  -R09InstalledDirectory <R09 install dir> -R09InstallerManifest D:\wyu-r09\installer-manifest.json -R09InstallerManifestSha256 <sha> `
  -OrbitExecutable <Orbit install dir>\WorldsYetUnseen.Client.exe -OrbitInstallerManifest D:\wyu-orbit\installer-manifest.json `
  -OrbitInstallerManifestSha256 <sha> -VerifierAssembly artifacts\bin\OrbitGroupProbe\release\OrbitGroupProbe.dll
```

Each runner call is its own process with a hard limit (`-StepTimeoutMinutes`,
default 45). Raw stdout/stderr stream to separate files under `logs/` from launch;
each `.log` records status, paths and cleanup evidence, including partial failures.
After the execution allowance, process exit is bounded to 5 seconds and output
drain to 2 seconds, with a final 1-second cancellation/drain attempt if uncertain.
These are teardown bounds, not additional client execution allowances. Uncertain
cleanup is INCOMPLETE and stops all further dispatch; retained outputs require
operator inspection before another batch. Ordinary failed steps continue only
after confirmed cleanup. Any failed, incomplete or missing selected step returns
exit code 1; success returns 0. `summary.json` remains the detailed outcome. The output holds every runner's original evidence, `machine.json`
(commit, script hash, installer manifest hashes, CPU, GPU and driver, power
scheme), `summary.json` and `sha256-manifest.json`.

## Normal-cone preview

`WYU_ORBIT_NORMAL_CONE=1` enables the engine's opt-in normal-cone rejection on top
of an admitted horizon. It requires `WYU_ORBIT_MESHES=horizon` and is off by default.
The in-process oracle and the offline capture verifier check every back-facing
group: each source triangle's winding normal must face away from the actual eye by
more than the relative tolerance, under the same current-core authority as the
horizon check. Edge-on triangles stay Unknown; degenerate triangles cover no pixels.
Records from older engines carry no back-facing mask and verify as before.

## Offline Unknown reason inspection

`OrbitGroupProbe --native-reasons <capture-directory>` uses the existing bounded
native-capture verifier replay once. Its envelope contains the unchanged legacy
`Verification` report, counts of final per-rejected-group Unknown oracle reasons,
at most 64 detail rows, and an explicit omitted-detail count. Existing clip and
core uncertainty labels remain distinct. Frame-level uncertainty (including
work-cap exhaustion before an oracle result and retained-color lineage) is counted
separately, without inventing group results. Counts cover only work actually
replayed; they do not prove that unexamined groups are safe. Ordinary
`--native-capture` output is unchanged, and observed mismatches still return failure.
No capture, renderer allowlist, tolerance, authority, work limit, implementation
approval or qualification is added. The report remains BLOCKED/NO-GO. Use the
existing retained data under a reviewed bounded offline window; do not capture
again merely to inspect reasons. `--native-reasons-proof` runs only synthetic
reason/parity controls and starts no application or GPU work.

### Retained-data result · 21 December 2026

One bounded read-only verification reused the two existing Horizon C captures at
renderer `25f93b5`, with the independently reviewed Probe source `3245955` and the
unchanged central `50696072816.1` package. Both calls exited normally; outer Job
settlement, output drains and cleanup were verified without termination. Separate
raw-data audit agrees; no capture or original evidence was rewritten.

Each legacy report remains exactly 1,605 native frames, 1,589 Known, 16 Unknown,
null aggregate mismatch and zero observed mismatches, with INCOMPLETE/BLOCKED/NO-GO
status. Both reason reports identify the same 17 groups across those 16 frames as
Frustum / `ClipBoundaryOrDegenerateTriangle`, with zero omitted details. No final
Core or BackFacing Unknown result is reported. This label does not distinguish
primitive clipping-boundary from degeneracy. Exact renderer `25f93b5` remains
outside the existing FP32 certificate eligibility; no version admission follows.

| Retained C capture | Submitted triangles | Terrain draw calls |
| --- | ---: | ---: |
| Horizon | 13,396,968 | 26,664 |
| Normal cone | 13,158,376 | 26,198 |

Geometry, matrices, viewport and numerical horizon inputs match across the 1,605
corresponding frames, but WorldId/PlanIdentity authorities differ. These are
standalone submission counts, not a qualified paired gain or CPU/GPU timings.
Reference extent, full-phase CPU/GPU, physical display and the broader acceptance
matrix remain missing. Raw output and identifiers stay local. The outer receipt
SHA256 is `EAC5EA6A810FF36D12C3FC1CD85F685A802DB193F904C6CF4154F67E5684D5C5`.
