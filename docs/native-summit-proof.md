# Native Summit Sea movement proof

This explicit diagnostic uses one seed, 42, and a new isolated fixture. It does not change the world recipe or repeat a seed study. It requires the coordinated NVIDIA hardware window and the exact verified Groundwork package pinned by the checkout.

From a normally built Release client on Windows:

```powershell
$client = 'artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'
$fixture = 'D:\ChatGPT\GroundworkEngine\artifacts\native-summit-new-fixture'
dotnet $client --native-summit-fixture $fixture
if ($LASTEXITCODE -ne 0) { throw 'Fixture preparation failed.' }
dotnet $client --native-summit-proof first $fixture
if ($LASTEXITCODE -ne 0) { throw 'Native Summit Sea first process failed.' }
dotnet $client --native-summit-proof continue $fixture
if ($LASTEXITCODE -ne 0) { throw 'Native Summit Sea Continue process failed.' }
```

Launch in the visible desktop session. A hidden process cannot provide the active native window used by the normal overlay. Capture stdout and stderr separately outside the fixture if the runner needs files. Never overwrite an earlier proof directory: existing `first` or `continue` evidence is refused. UNC, device and reparse roots are refused, and native execution requires the dedicated fixture marker.

The fixture places an aerial player at one real coast near the seed's start and saves the collision-checked pose using the existing world barriers and checkpoint writer. Its marker is written only after that succeeds. This setup is diagnostic and supplies no additional spawn or seed coverage.

The two native commands open successive ordinary hardware hosts in separate processes. Continue verifies a different process ID, the first process's exact saved pose/generation/tick, and identical loaded assembly hashes. Each process has a three-minute deadline, and every acknowledged camera checkpoint has the existing fifteen-second renderer deadline. Together they:

- settles on the water, pauses presentation without advancing the simulation or waves, dives with production inputs until air runs out, and confirms automatic rise against held dive input;
- commits each production `PlanWalkingStep`/`PlanLife` result through `CommitResults`, checks the committed player identity, and acknowledges a native camera frame at each simulated second and phase boundary;
- checks that an underwater landing-pad query refuses with an actual reason without changing the committed world;
- sends one scripted underwater dig and one placement intent through the normal command handlers, preserves ordinary aiming/budgets/publication, logs their actual acceptance or refusal reason, and acknowledges each resulting native frame. One ordinary idle core step consumes the acknowledged edited terrain cut before placement; the player must remain underwater. The view looks to the side so a successful hole lies away from the later beach route. A refused intent must preserve committed authority, and accepted placement must preserve the committed player pose;
- writes a real underwater checkpoint, closes the first host, then opens a fresh process and restores that exact saved pose;
- checks the documented transient breath reset on Continue, rises with ordinary input, swims and walks out over the beach, rebuilding terrain through the ordinary bounded loader as needed;
- verifies native shutdown and zero remaining terrain readers/generations/resources.

`first/identity.json` and `continue/identity.json` record the hardware adapter, driver, loaded assembly paths, versions and SHA-256 hashes, and the complete planet identity. `movement.json` records the steps and requested/observed Present sequence checkpoints. Named phase boundaries hold their acknowledged frame for two seconds without advancing the simulation clock, for an observer to inspect. `first/checkpoint.json` binds the underwater save. `completed.json` is written only after native shutdown and zero-resource settlement pass, and binds `movement.json` by SHA-256. Continue requires this completed first-process receipt. The normal host writes its bounded `client.log` beside each result. A closed window or timeout before completion is a failure, even if the ordinary interactive host would treat closing as cancellation.

This is scripted production-input and native-Present evidence. Physical keyboard/mouse handling, owner visual approval, installed-route qualification and performance limits remain **NOT RUN**. Underwater tool scope is limited to the actual outcomes logged by the first process; a refusal does not establish successful construction or general tool behavior everywhere. The landing-pad refusal is recorded separately. It makes no claim about the existing ReducedClouds+water performance failure. It does not use or change the protected native Orbit capture, its admission rules or its frozen frame serialization.

## Interactive cold-shower preview

`--native-snow-fixture <new-root>` prepares a separate marker-guarded seed42 Summit Sea checkpoint at one actual cold shower found by the existing bounded 4,000-direction search. Its collision-checked pose and real weather tick are saved through the normal world barriers and checkpoint writer; no weather override or game rule changes. `snow-fixture.json` records source, planet, pose, clock and actual precipitation strength. Only this fixture's `settings/settings.json` selects cloud layers and rain; global settings remain untouched.

Optional `--native-snow-fixture <new-root> transition` uses the same bounded search but requires partial static snow cover between 0.05 and 0.5, while precipitation exceeds 0.6 and falls entirely as snow. It does not require the fully covered snow-footstep classification. Both modes confirm dry collision-checked ground and preserve the selected weather tick; the fixture records annual temperature and static cover. A missing candidate fails preparation rather than changing the search budget or climate. The original cold fixture remains useful for flakes/settings inspection; partial cover can reveal additional ground brightening with the later package.

Launch `dotnet <client.dll> --native-snow-preview <root>` in the visible coordinated hardware session. In the normal catalogue press Down once and Enter to open the existing Summit Sea save. Normal keyboard, mouse and Settings remain active. F10 saves and leaves; a ten-minute cancellation safeguard bounds the preview. Logs and client identity are retained in a new `preview-<UTC time>` directory. The sky options enter through saved settings without a test-mode override. This does not assert that a person has inspected the picture or that a performance limit passed. Ground brightening depends on the later exact engine package and its consumer integration; the fixture itself uses no such API.
