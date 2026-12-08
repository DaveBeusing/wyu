# Engineering tools and package integration

WYU versions its source independently and uses exact NuGet
references to the eleven Groundwork modules. `NuGet.Config` maps `Groundwork.*`
to a verified local feed and the committed lockfile records the SDK-generated
package content hashes. NuGet.org supplies the renderer's transitive
`TerraFX.Interop.Windows` dependency at `10.0.26100.6` and the optional
client solver's `BepuPhysics` and `BepuUtilities` dependencies at `2.4.0`.
The gameplay library consumes only `Groundwork.Voxels`; solver ownership stays
in the client. `Confirm-BepuDependencies.ps1` verifies the BEPU archive hashes,
NuGet signatures and restored assembly bytes before build.

## Verified engine packages

The [build and verification guide](../docs/build-bootstrap.md) is the human-readable source for the current package version, source commit, archive and manifest digests. The [consumer workflow](../.github/workflows/verified-groundwork-consumer.yml) and project lockfiles enforce the exact pin. Keep immutable producer archives available while any consumer references them. The installer and CI verify the archived engine license.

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

## Validation and diagnostics

To qualify the WP12 cave route on a Windows desktop with NVIDIA and Graphics
Tools, build the verified consumer and run the two-process smoke harness:

```powershell
pwsh -File scripts/Test-CaveExploration.ps1
```

The harness creates its own temporary cave world, checks the mined checkpoint
in a fresh process and records native shutdown with the Debug Layer and DRED.

Run the gameplay tests by themselves with the pinned .NET SDK and verified feed:

```powershell
dotnet run --project tests/WorldsYetUnseen.Gameplay.Tests -c Release
```

The test executable uses the WYU gameplay project and verified Groundwork
packages. It runs without a Windows desktop.

For a diagnostic GPU trace of one Twilight flight, run `pwsh -File scripts/Trace-ReferenceSky.ps1 -NsysPath <nsys.exe> -BuildDirectory <self-contained-payload> -BuildManifest <installer-manifest.json> -OutputDirectory <fresh-directory>`. Use the manifest from the published build and select the route and sky arm with `-Composition` and `-Atmosphere`. The helper retains the `.nsys-rep`, SQLite export, and launch provenance. The game streams are in SQLite `ProcessStreams`; the console logs describe the profiler. Use `Measure-ReferenceSky.ps1` for qualification.

## Native fixed-orbit capture

See [native capture and offline replay](../docs/native-orbit-capture.md) for the bounded A/B/A/C diagnostic. It retains BLOCKED reference qualification and separate native Present/physical-display endpoints.
