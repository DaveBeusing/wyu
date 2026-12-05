# Groundwork package handover

WYU independently versions its source at `0.1.1` and uses exact NuGet
references to the eleven Groundwork modules. `NuGet.Config` maps `Groundwork.*`
to a verified local feed and the committed lockfile records the SDK-generated
package content hashes. NuGet.org supplies the renderer's transitive
`TerraFX.Interop.Windows` dependency at `10.0.26100.6` and the optional
client solver's `BepuPhysics` and `BepuUtilities` dependencies at `2.4.0`.
The gameplay library consumes only `Groundwork.Voxels`; solver ownership stays
in the client. `Confirm-BepuDependencies.ps1` verifies the BEPU archive hashes,
NuGet signatures and restored assembly bytes before build.

| Groundwork producer | Pinned value |
| --- | --- |
| Package version | `0.1.0-dev.47511523128.1` |
| Master commit | `915cdde64c62f0c9349320851f7fece8c27ee853` |
| Windows CI run and attempt | [`47511523128.1`](https://github.com/DaveBeusing/Groundwork/actions/runs/47511523128/attempts/1) |
| Build manifest SHA-256 | `910C42ACBC2F27E2B7D82A91D4BA3948990412013609090ED57A625E0ADB466C` |
| Archive record SHA-256 | `2766F12EB1AA200142BBC3BD41A4BC0CD94EE1F4AB728F7B0AB4F12BFA6344C3` |
| License SHA-256 | `B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7` |

Consumer integration requires the [immutable GitHub release](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47511523128.1-immutable-complete)
with the original eleven CI packages, the build manifest, the archive
record, and the Apache-2.0 license. Keep the release available while any
consumer pins the version. The archived license preserves the exact bytes of
the pinned source commit; the installer and CI enforce its digest.

CI pins the exact successful `push` producer on `master`, checks
immutable release metadata, archive asset hashes and commit, then invokes
`Test-VerifiedGroundworkConsumer.ps1`. This archive identifies its individual
assets rather than an expiring producer artifact ZIP. The independently pinned
record must explicitly declare opt-in activation and no production qualification.
The script checks every package hash, rejects missing, tampered, and
incompatible packages, then restores and builds with a fresh cache from an
external feed. Full local verification additionally runs WP07 rule and WP11
reference planet tests. Headless startup and controlled-fault checks run on
affected PRs; save recovery runs in explicit workflow-dispatch validation. See
[Windows host verification](../docs/build-bootstrap.md)
for the clean-checkout command and interactive Windows and D3D12 smoke options.

To qualify the WP12 cave route on a Windows desktop with NVIDIA and Graphics
Tools, build the verified consumer and run the two-process smoke harness:

```powershell
pwsh -File eng/Test-CaveExploration.ps1
```

The harness creates its own temporary cave world, checks the mined checkpoint
in a fresh process and records native shutdown with the Debug Layer and DRED.

Run the gameplay tests by themselves with the pinned .NET SDK and verified feed:

```powershell
dotnet run --project tests/WorldsYetUnseen.Gameplay.Tests -c Release
```

The test executable uses the WYU gameplay project and verified Groundwork
packages. It runs without a Windows desktop.

For a diagnostic GPU trace of one Twilight flight, run `pwsh -File eng/Trace-ReferenceSky.ps1 -NsysPath <nsys.exe> -BuildDirectory <self-contained-payload> -BuildManifest <installer-manifest.json> -OutputDirectory <fresh-directory>`. Use the manifest from the published build and select the route and sky arm with `-Composition` and `-Atmosphere`. The helper retains the `.nsys-rep`, SQLite export, and launch provenance. The game streams are in SQLite `ProcessStreams`; the console logs describe the profiler. Use `Measure-ReferenceSky.ps1` for qualification.
