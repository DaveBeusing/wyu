# Groundwork package handover

WYU independently versions its source at `0.1.1` and uses exact NuGet
references to the ten Groundwork modules. `NuGet.Config` maps `Groundwork.*`
to a verified local feed and the committed lockfile records the SDK-generated
package content hashes. NuGet.org supplies the renderer's transitive
`TerraFX.Interop.Windows` dependency at `10.0.26100.6`.

| Groundwork producer | Pinned value |
| --- | --- |
| Package version | `0.1.0-dev.47207145122.1` |
| Master commit | `251b6173084ce2155b9daa782904749657930fc2` |
| Windows CI run and attempt | [`47207145122.1`](https://github.com/DaveBeusing/Groundwork/actions/runs/47207145122/attempts/1) |
| Build manifest SHA-256 | `D90EA0A0DFBFC3EEEC4300F238B9617EDF79B284D83E879606435EE981724F8D` |
| Archive record SHA-256 | `A42E1BC46B13510BB0845E35AF13496D7DBBA0E3DBFA69BE9D29985ECA423573` |
| License SHA-256 | `A99DA262F66CB0D3881991D9F79D690DB18F83F84D22FDE5E56EE43EEA9151BF` |

Consumer integration requires the [immutable GitHub release](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47207145122.1-immutable-complete)
with the original ten CI packages, the build manifest, the archive
record, and the Apache-2.0 license. Keep the release available while any
consumer pins the version.

CI pins the exact successful `workflow_dispatch` producer on `master`, checks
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
