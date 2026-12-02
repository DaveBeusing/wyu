# Groundwork package handover

WYU independently versions its source at `0.1.0` and uses exact NuGet
references to the ten Groundwork modules. `NuGet.Config` maps `Groundwork.*`
to a verified local feed and the committed lockfile records the SDK-generated
package content hashes. NuGet.org supplies the renderer's transitive
`TerraFX.Interop.Windows` dependency at `10.0.26100.6`.

| Groundwork producer | Pinned value |
| --- | --- |
| Package version | `0.1.0-dev.46980975202.1` |
| Master commit | `ede8c3d921358cab03e5a0abb2c849535e197c5c` |
| Windows CI run and attempt | [`46980975202.1`](https://github.com/DaveBeusing/Groundwork/actions/runs/46980975202/attempts/1) |
| Producer artifact ZIP SHA-256 | `5BD1DD4FE38CDB35CE5D6F184E290428FB63656E633B812B724B3E99AD385FFD` |
| Build manifest SHA-256 | `141FFC1A1C7AFC89F45E97D62A39CA73B68D09947BBA9200A477E81DB47CED04` |
| Archive record SHA-256 | `5D78A313DCDAC2E77AC121C3C0C5FF984EA8D28572FEF8E20CE8B499ACB49116` |

Consumer integration requires the [immutable GitHub release](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.46980975202.1-immutable-complete)
with the original ten CI packages, the build manifest, the archive
record, and the Apache-2.0 license. Keep the release available while any
consumer pins the version.

CI validates the producer run and immutable release metadata, checks the
archive asset hashes and commit, then invokes `Test-VerifiedGroundworkConsumer.ps1`.
The script checks every package hash, rejects missing, tampered, and
incompatible packages, then restores and builds with a fresh cache from an
external feed. The WP07 rule tests, WP11 reference planet tests, headless startup, controlled-fault
and save recovery tests run on every PR and `master` push. See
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
