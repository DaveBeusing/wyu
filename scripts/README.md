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

## Play check on a Windows desktop

`PlayCheck` starts the real game, uses its menus by keyboard, reads the panel texts, takes pictures and compares them
with fixed limits. It covers the pause menu, window size, sky and brightness settings, world names, both ridge viewpoints,
the way out of the caves, digging and filling with stone, dense fog, the ground at close range, solid trees and rocks, the scanner, waypoints and home beacon,
and a power supply with generator, smelter and cable. The last three also turn the view with the mouse.

It also compares the window with the display scale, looks for clouds in the largest window, scans for coal and can check
that an autosave opens again after a flight. In the open valley it reads how many draws the fading plants need
and compares the ground with and without the shadows of trees and rocks.

```powershell
dotnet run --project scripts/PlayCheck -c Release -- <WorldsYetUnseen.Client.exe> <new output directory>
```

Without arguments it lists the runs and their expected time, about 5 minutes in the foreground in total. `--only fog,cave`
starts single runs. `fog`, `brightness`, `waypoints` and `power` use the world of `menus`; `cave-continue` uses the world of `cave`.
`sharp` also uses the world of `menus`. `autosave` starts only when it is named: the game saves by itself after five minutes,
so the run takes almost six. `viewpoints` also starts only by name. It needs about two and a half minutes and stores a picture
and the GPU time per frame (median and 95th percentile of four seconds) of each [fixed viewpoint](../docs/scene-views.md#fixed-viewpoints-for-image-checks).

`--game-interface` starts every run with the interface inside the game instead of the separate panels. Each run then also
fails when the game goes back to the panels. The checks then use the pages inside the game for worlds, settings and leaving. `--only interface` measures that interface in about three minutes, with or
without this option: one flight from takeoff to landing without a picture that lacks its display or instruments, the CPU time of each new picture, and the
GPU time of four games with and without it. The GPU part needs a build that knows `WYU_DIAG_GPU`. The CPU times come from
`WYU_DIAG_INTERFACE=<file>`, which also works without the play check.

- The game needs the foreground. The tool first waits for 60 seconds without input. When somebody uses the computer it stops
  the run, waits again and repeats it once. The second time it ends. Mouse movements up to 8 pixels about once a minute are ignored.
- It waits while another WYU client or ForgeLine runs, and closes only the game it started.
- Worlds and settings are in the output directory, except the scene views, which use their own folder. Sound is muted in the
  other runs. Saves of players are never opened.
- `report.html`, `results.json`, the pictures and `client.log` are written after each step. A feature that the build does not
  contain is `NotRun`. The exit code is 0 without a failure, 1 with one and 3 after a stop.

The limits find broken features. They do not judge how a picture looks or how a sound is heard, and they are no
performance qualification.

## Native fixed-orbit capture

See [native capture and offline replay](../docs/native-orbit-capture.md) for the bounded A/B/A/C diagnostic. It retains BLOCKED reference qualification and separate native Present/physical-display endpoints.
