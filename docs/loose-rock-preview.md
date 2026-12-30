# Serial loose-rock preview

This opt-in scene consumes the original immutable Groundwork
`0.1.0-dev.48846061942.1` archive, source
`825b02d55015165f9e35a7806dbe7ac94b3599fe`. Build through the
[verified package gate](build-bootstrap.md); source-overlay engine DLLs cannot
substitute for the pinned package.

From the built client:

```powershell
./artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.exe --loose-body-demo
```

An optional data-root argument isolates a rehearsal, followed optionally by
`hardware` or `warp`. The default root is
`%LOCALAPPDATA%/WorldsYetUnseen/LooseBodyDemo`, separate from normal worlds.
Create a world or continue a saved demo. The camera stays at its verified parked
player position; mouse look remains available. Three rocks start above the terrain.

| Control | Action |
| --- | --- |
| Mouse | Look at the rocks |
| Space | Queue another rock, up to 32 committed or pending bodies |
| P | Pause or resume physics |
| R | Queue removal/reset and three replacement rocks |
| E | Remove terrain under the first committed rock |
| B | Rebase the rendering origin |
| F5 | Save the committed world and rock states |
| F10 | Save and leave |
| Escape | Session menu |

Only an actual initial Core commit and Fleet adoption enable controls and saving.
Uncommitted membership changes survive a held attempt; rendering and checkpointing
use committed snapshots only. Missing coverage or exhausted query budgets retain
the last committed states. Pause, edit, rebase, menus and save/leave execute without
a pending proposal. Save sections are bounded and validated before restoration;
Continue creates a fresh runtime and participant registration before terrain starts.

A synchronous serial physics read produces a proposal. Core seals value candidates,
stages the Fleet participant, prepares and finalizes the transaction against the
existing immutable root, and authenticates adoption. The mode reserves publication
backing before world creation and binds before the first BeginTick. It neither
registers a two-lane batch nor adds a worker queue or per-tick completion source.

`--loose-body-proof` exercises the portable consumer contract: committed-state
holds, canceled/stale/session proposal rejection, bounded checkpoint validation,
32-body membership/restore, deterministic replay and rebase, and motion after
support removal before terrain restoration, and the contacts between rocks described below. It creates no renderer or game window.
`--loose-body-smoke <fixture-root> hardware|warp` is a bounded native correctness
route requiring a fresh isolated directory with a `wyu-volume-smoke.fixture` marker.

## Projected contact

This scene uses the engine's projected contact. It passed the WP18 frame gate below in all five
scenarios with package `0.1.0-dev.51400892054.1`, but is NOT RUN with the pinned one.
`WYU_WP18_PROJECTED_CONTACT=0` selects the original contact for comparisons. Results below call the original contact "default", because it was the default then.

A save does not record the contact path, and its format is unchanged, so older demo worlds open as
before. Their rocks continue with projected contact. In 60 sampled saves at 20 start places on four
planets, 1,918 of 1,920 rocks ended within 0.5 mm of the original path after 20 seconds. The other two
ended up to 9 cm away in one save, where the original contact had held rocks in place. Resting rocks
settle by up to 3 mm, as with the original contact. `--loose-body-proof` repeats three of these saves.
Only the demo's own worlds contain loose rocks.

`scripts/Measure-LooseRocks.ps1 -OutputDirectory <new directory>` compares both paths in
five alternating pairs of the scripted route. Each run drops 32 rocks every 90 frames and
records 2,000 frames after 256 warm-up frames. Physics time covers the synchronous read
and proposal. Frame time covers host work from the tick to the submitted camera and
excludes the wait for the next tick and GPU time. The route has no recorded-playback arm
and does not evaluate the WP18 gate.

## Contacts between rocks

The rocks of `--loose-body-demo` collide with each other and can be piled up. `WYU_WP18_BODY_CONTACTS=0`
turns this off for comparisons. The original contact path cannot do it, so `WYU_WP18_PROJECTED_CONTACT=0`
turns it off as well. The frame gate below and `Measure-LooseRocks.ps1` always run without it, because the
gate reuses resting places and its results describe rocks that pass through each other. The WP18 gate is
NOT RUN with contacts between rocks.

The save format is unchanged. Older demo worlds can hold rocks inside each other, because every drop starts
at the same place. Such rocks separate when the world is continued. `--loose-body-proof` checks on the game's
own terrain:

- 32 rocks dropped every 20 ticks onto one spot overlap by at most 1.13 % of their combined radii, and the
  limit is 2 %. Some come to rest on others. A moved rendering origin does not change any rock.
- Four rocks dropped in the same tick, at exactly the same place, separate.
- A save from the middle of the drop and an older save with rocks inside each other settle without an
  overlap above the limit. No rock is thrown further than 5 m.

Single rocks still creep down the slightest slope at about 2 cm/s, as they do without contacts.

The contacts need 265,728 more bytes. The demo holds at most 32 rocks, so it needs smaller snapshot copies
than the frame gate: eight copies with together 39,168 bytes cover the committed, displayed, saved and
restored rocks. The memory bound explained below is therefore 7,587,696 bytes for the demo on the
reference planet.

## Frame gate with 128 active and 1,024 sleeping rocks

`scripts/Measure-LooseRockFrameGate.ps1 -OutputDirectory <new directory>` compares live
physics with recorded playback on the reference machine. It runs five pairs of 10,000
measured ticks at 60 Hz with projected contact; `-Contact original` selects the original path.
Expect about 35 minutes per contact path. Keep the game window visible and the machine idle.
The script clears inherited `WYU_*` settings for its runs and restores them afterwards.

Both arms use the same world, camera, visible rocks, tick barriers and submission. Playback
omits the physics read, proposal, staging and adoption. The first live run writes the
recording. Every later live run must reproduce it exactly or the script stops.

- **Sleepers:** 1,024 rocks drop onto the terrain and must come to rest before the run. Where
  level places run out, proven resting places are reused, because rocks do not collide in this gate.
- **Active rocks:** 128 frictionless, spinning rocks stay awake. They drift downhill, so they
  are replaced every 240 frames. The two frames without all 128 are not measured.
- **Physics time:** the synchronous read and proposal. Limits are p95 1 ms and p99 2 ms.
- **CPU frame time:** host work from the start of the tick to the submitted camera. Live
  physics may add at most 1 ms at p95 and 2 ms at p99 to playback. This is the contract's
  "integrated CPU frame time". It excludes GPU time and the render thread. The added time is the live
  percentile minus the playback percentile, not a percentile of per-tick differences. The added p99
  can therefore be smaller than the added p95.
- **Frame interval:** the time from one tick start to the next, for information only. It
  includes the wait for 60 Hz, which can hide extra work.
- **Processors:** ticks and CPU frame time per logical processor at the start of the tick, for
  information only. Performance and efficiency cores run the same work at different speeds.
- **Clock probe:** a fixed loop without memory access runs after every timed tick. Its duration
  follows the clock of the core, for information only.

`-Pacing` changes the wait between two ticks, only to find the cause of slow ticks. `timer` is the
default and matches the game: a timer resumes the tick on any thread of the pool. `thread` blocks,
so the ticks stay on one thread. `spin` also stays busy for 1 ms before each tick. The game does
not use the last two, so their runs always report `NOT RUN`.

A result is `PASSED` or `FAILED` only for five pairs of 10,000 ticks on hardware, and every
pair must stay within the limits. Other settings report `NOT RUN`. The D3D12 debug layer is
off on this route. `Measure-LooseRocks.ps1` keeps it on in both of its arms.

`overall` is `FAILED` when any verdict is. The script then still writes `summary.json` and stops with an
error. A verdict that the scenario cannot give stays `NOT RUN` and does not change `overall`.

The default scenario covers sustained load on the game terrain. `-Terrain reference` selects the
[reference collision mesh](#reference-collision-mesh). Movement and edits under load have
[their own scenario](#protected-movement-and-edits).

### Memory peak

Loose rocks may add at most 8 MiB of CPU memory. Every run reports an upper bound, `memoryPeak` in
the summary judges it, and `--loose-body-proof` fails above the limit. The bound is computed and not
sampled, so it is the same on every machine and for every terrain within the mesh budget. For the
reference planet:

| Part | Bytes |
| --- | --- |
| Collision data of six terrain generations, each with its full 10 MiB mesh budget | 5,044,176 |
| Fleet with bodies, commands, wake index and caches | 2,101,512 |
| Two copies of the full snapshot | 350,272 |
| Stack for building the collision data and for queries | 131,072 |
| Core publication values | 6,040 |
| **Total** of 8,388,608 allowed | **7,633,072** |

There, six is the most that the streaming budget admits: two retained generations and one for each of its
four work classes. Groundwork's `--memory-overlap-no-gc-controls` builds six real generations and
confirms the parts. The bound leaves out the recording and the samples of this measurement, which the
game does not have.

**Cave worlds** have denser meshes and an ordinary budget of 32 MiB for each generation. Six such
generations could need 18,643,120 bytes. The rocks of `--loose-body-demo` therefore run there with less
terrain at once. At most three generations are admitted, two retained and one new, with 22 MiB of mesh
each. This lowers the bound to **8,068,776 bytes**, including the contacts between rocks, which is
319,832 bytes below the limit. `--loose-body-proof` checks it, loads both cave
worlds and confirms that a fourth generation waits for a release.

- The host changes terrain one step at a time, so three generations are enough and nothing waits in play.
- The budget holds 262,144 triangles. The densest of 71 sampled windows, on the surface and in the depth
  of both worlds, had 156,787. The densest one at the start place had 126,026. A sample is no guarantee:
  a window above the budget is refused, as it already is above 32 MiB without rocks.
- Cave worlds without loose rocks keep their budget. Timing in cave worlds is NOT RUN.

### Allocations

Physics may not allocate after the warm-up. The summary lists every tick with a nonzero counter in
`allocatedTicks`. The counter can move without an allocation: a background garbage collection pauses
the process a second time, and that pause returns the unused rest of the thread's 8 KiB block. Such a
tick has a collector pause inside the physics step and less than 8,192 bytes, and
`matchesCollectorPause` marks it. Bytes without such a pause have another cause. All bytes stay in
`physicsAllocatedBytes`, and a match alone does not prove that the step allocated nothing. The verdict
`physicsAllocation` is therefore `FAILED` for every nonzero counter, whatever its cause.

`scripts/Wp16AllocationCounterProbe` shows the effect without any physics. A longer variant ran
40,000 windows without an allocation (Linux, .NET 10.0.16). A new collection paused 1,317 of them, and
the counter stayed at zero. A later pause hit 1,217 others, and all of these were nonzero, up to
8,120 bytes. No window without a pause was. With background collection off, all 20,000 were zero.

### Contact sweeps

Each rock that a tick services may use at most two contact sweeps, and sleeping rocks outside the wake
queue none. `contactSweeps` judges this for every live tick. Serviced are the rocks that were active when
the tick started, the rechecked sleepers and the sleepers whose recheck failed. `sweepExcessTicks` counts
the ticks above the limit, and `maximumSweepsPerServicedRock` is the highest ratio of any tick.

The log does not count failed rechecks on their own. The smaller of held rocks and wake queue stands in for
them. It can only be too high while rocks are held, so during coverage loss the check is less strict.

### Edit wakes

`-Scenario wake` measures how terrain edits wake sleeping rocks. Pairs, ticks, recording and
limits stay the same. Expect about 40 minutes per contact path.

- **Rocks:** 1,024 rocks sleep. 128 of them lie in one 64 m collision mesh region, the other
  896 at least 4 m outside it. No rock is active before an edit, because woken rocks need the
  128 active places.
- **Edits:** every 40 ticks both arms publish the same real edit of 3 x 3 x 3 cells in that
  region, alternating removal and refill away from the rocks. The edit runs between two ticks
  and is not part of a sample.
- **Required wakes:** the four ticks after each edit must recheck exactly 32 rocks each. All
  128 must sleep again before the next edit, and the 896 others must keep their exact pose.
  Any other result stops the run.
- **Reset:** each wake lets rocks creep slightly downhill. After seven edits, one unmeasured
  cycle puts them back on their proven places.
- **Wake time:** the physics time of the four ticks after an edit, reported separately so that
  quiet ticks cannot hide it. Its limit is p99 2 ms.

### Coverage loss

`-Scenario coverage` measures rocks that lose the terrain below them because the streaming window
moves away. Pairs, ticks, recording and limits stay the same. Expect about 40 minutes per contact
path. The [reference result](#reference-result-for-coverage-loss-2026-12-22) is below.

- **Rocks:** 1,024 rocks. 896 lie in a mesh region that stays covered. 64 sleeping and 64 falling
  rocks lie in the neighbouring region that loses its coverage.
- **Terrain:** every 900 frames both arms move the window by one 64 m region while the 64 rocks
  still fall, and move it back 528 frames later. The player stays on covered ground. Loading runs
  between two ticks and is not part of a sample.
- **Required holds:** all 128 uncovered rocks must keep their exact position, velocity and sleep
  counter and report missing coverage. Every covered rock must be rechecked in the meantime. After
  the window returns, the held rocks continue, and all rocks must sleep again before the next
  period. Any other result stops the run.
- **Wakes:** each move changes the content of every mesh region, so all sleeping rocks wake, not
  only the uncovered ones. They are rechecked as active places become free.
- **Times:** ticks without coverage and ticks after the return are reported separately. Physics
  without coverage has the limits p95 1 ms and p99 2 ms, and after the return p99 2 ms.

The rocks lie in regions that keep their level of detail. Where a move changes the level of
detail, the ground can shift by a few millimetres and rise into a resting rock. Since Groundwork
`0.1.0-dev.51133305401.1` such a rock is set down on the new ground. Before, it stayed held until the
terrain changed again. In a portable probe with 896 rocks in such a region, 322 were stuck with the
previous package and none with the current one. This scenario does not cover that case.

### Protected movement and edits

`-Scenario protected -Terrain reference` checks that full rock physics leaves the approved WP11 limits
for movement and edits intact. It has five pairs with six measured periods each. Expect about 15
minutes. The [reference result](#reference-result-for-protected-movement-and-edits-2026-12-23) is below.

- **Load:** 128 rocks roll across the seam and into the wall while 1,024 sleep. The first window
  movement also wakes all 1,024 sleepers. They have to wait, because every active place is taken.
- **Work:** every ten seconds both arms remove a small piece of ground, move the terrain window up by
  one brick, move it back and refill the ground. The movement is that of the WP11 measurement.
- **Pressure:** as in WP11, one speculative job occupies a worker and a second one fills the queue. The
  renderer holds each upload until both are confirmed. No terrain is prepared in advance, so every
  worker builds the whole window.
- **Attempts:** every second period first refuses each admission once, so retries are measured too.
- **Judgement:** every single live sample must stay within its limit. Playback shows the same work
  without physics, for information only. Physics and frame times get no verdict here.

| Measure | Movement | Edit |
| --- | --- | --- |
| Publishing worker | under 1,500 ms | under 1,550 ms |
| Whole route up to the tick that uses the new terrain | 3,000 ms | 3,250 ms |
| Attempts | 3 | 2 |
| Upload release to ready, and presentation receipt to that tick | 50 ms each | 50 ms each |

Rock physics never runs at the same time as this work. The game changes terrain between two ticks, and
the rocks wait. Physics can therefore delay it only through the tick before. The route starts at the
beginning of that tick, as if the request had just missed it, and so includes one full physics step.

After the four changes the rolling rocks are removed for 360 frames. All waiting sleepers must be
rechecked and sleep again before the next period, or the run stops.

### Moved rendering origin

`-Scenario rebase` repeats the sustained load while the rendering origin moves. Pairs, ticks, recording and
limits stay the same. Expect about 35 minutes. The
[reference result](#reference-result-for-a-moved-rendering-origin-2026-12-24) is below.

- **Moves:** every 60 frames both arms move the origin 24 m to the side or back, as the `B` key of the demo
  does. The game reloads the same terrain window for the new origin between two ticks, outside a sample.
- **Required motion:** the ground stays the same, so no sleeper may be rechecked and no rock held. Any
  other result stops the run. `--loose-body-proof` compares every committed rock state with a run
  without moves, and they are identical.
- **Times:** all ticks count for the limits. The first tick after each move is also reported on its own, for
  information only.

### Installed game

WYU #46 asks for these runs with the exact package and installer. By default the script runs a built
checkout. With the three installer parameters it runs the registered installation instead. Everything else
stays the same. The [reference result](#reference-result-with-the-installed-game-2026-12-24) is below.

- **Identity:** the script first checks every installed file, the per-user registration and the client and
  renderer versions against the approved installer manifest. It repeats this check after the last run.
- **Runtime:** in every run the client prints the versions it has loaded and the path of its runtime. The run
  stops unless they match the manifest and the runtime comes from the installation.
- **Environment:** inherited `WYU_*`, `GROUNDWORK_*` and .NET runtime settings are cleared for the runs and
  restored afterwards.

Build the standard installer from a clean checkout as described in
[offline alpha installer rehearsal](build-bootstrap.md#offline-alpha-installer-rehearsal). It replaces an
existing WYU Alpha installation of the same user, so check for one first. Install it and measure each
scenario on its own. The first four take 30 to 40 minutes each and the protected one about 15:

```powershell
$installation = @{
  InstalledExecutable = "$env:LOCALAPPDATA\Programs\Worlds Yet Unseen Alpha\WorldsYetUnseen.Client.exe"
  InstallerManifest = '<installer directory>\installer-manifest.json'; ExpectedInstallerManifestSha256 = '<sha256>' }
foreach ($scenario in 'sustained', 'wake', 'coverage', 'rebase', 'protected') {
  ./scripts/Measure-LooseRockFrameGate.ps1 @installation -OutputDirectory "<new directory>\$scenario" -Scenario $scenario -Terrain reference
}
```

Add `-Pairs 1 -Ticks 64` for a short check of the installation first. It reports `NOT RUN`.

### Reference collision mesh

`-Terrain reference` runs any scenario on the collision mesh that the WP18 contract
asks for. Pairs, ticks, recording and limits stay the same. See the
[current results](#reference-collision-mesh-with-triangle-lanes-2026-12-23) and the
[earlier ones](#reference-result-on-the-reference-collision-mesh-2026-12-22).

- **Mesh:** the game's own terrain at the scripted start, in one window of 4 x 4 x 4 bricks. The
  first two X columns use full detail and the other two half detail, so a 2:1 seam runs along X =
  0. The map never changes with the view.
- **Wall:** before both arms measure, one normal terrain edit adds a wall of 16 x 4 m beside the
  seam. Edits refine nearby bricks, so the wall and all later edits stay in the detailed half.
- **Active rocks:** in the sustained scenario 48 rocks start on each side of the seam and roll
  across it on a slope of about 8 degrees. 32 more roll into the wall. All are frictionless and
  restart every 240 frames.
- **Evidence:** each run checks all 64 bricks and the seam and prints the triangle counts of the
  eight mesh regions and a hash of the geometry. Both arms and all pairs must use the same mesh.
  Each live run also counts crossings, wall contacts and held rock ticks with their reasons. A
  complete sustained run without crossings in both directions and wall contacts stops the script.

Every scenario also reports `uninterruptedMotion`. It is `FAILED` when a rock is held although its
terrain is covered. A held rock costs almost nothing and would otherwise improve the timing. The
default contact path holds rolling rocks on these slopes, so use projected contact here. It needs
Groundwork `0.1.0-dev.51175492557.1` or newer; before, projected contact held them as well.

### Reference result with the installed game, 2026-12-24

All five scenarios **PASSED** on L-KOLDBEUSING with the installed game, in every one of the five pairs. The
standard installer was built from WYU `32b8fc3` with Groundwork `0.1.0-dev.51400892054.1` and the bundled
runtime 10.0.14. Projected contact, mesh and power settings are those of the other runs on the reference
mesh. Each scenario ran once. The table shows the lowest and highest pair.

| Measure | Limit | Sustained | Edit wakes | Coverage loss | Moved origin |
| --- | --- | --- | --- | --- | --- |
| Physics step p95 | 1,000 µs | 674–749 µs | 510–542 µs | 404–516 µs | 756–784 µs |
| Physics step p99 | 2,000 µs | 823–905 µs | 642–715 µs | 710–869 µs | 1,078–1,141 µs |
| CPU frame p95 added to playback | 1,000 µs | 692–803 µs | 508–591 µs | 390–585 µs | 675–822 µs |
| CPU frame p99 added to playback | 2,000 µs | 632–749 µs | 260–335 µs | 438–645 µs | 528–594 µs |
| Physics p95 without coverage | 1,000 µs | | | 320–388 µs | |
| Physics p99 without coverage | 2,000 µs | | | 621–727 µs | |
| Physics p99 after the return or an edit | 2,000 µs | | 711–856 µs | 801–1,009 µs | |

The protected scenario judges single samples, 30 for each row. The table shows the live maximum:

| Work | Worker | Route | Upload release to ready | Receipt to tick |
| --- | --- | --- | --- | --- |
| Movement | 253 ms of 1,500 ms | 279 ms of 3,000 ms | 14.4 ms of 50 ms | 0.23 ms of 50 ms |
| Edit | 261 ms of 1,550 ms | 291 ms of 3,250 ms | 7.8 ms of 50 ms | 0.27 ms of 50 ms |

- The smallest margin is 178 µs, for the CPU frame p95 with a moved origin.
- Physics allocated nothing in any run. No rock was held except the uncovered ones during coverage loss,
  464,768 body ticks in every live run. Every later live run reproduced its recording exactly.
- No tick used more than two contact sweeps per serviced rock. Each live run made 2,519,552 sweeps under
  sustained load and with a moved origin, 1,920,000 with edit wakes, 1,762,906 with coverage loss and
  359,790 in the protected scenario.
- The runs used summary format v11, which did not judge allocations and sweeps. Both verdicts come from
  the stored logs, evaluated again with format v12. All other results stayed identical.
- The computed memory bound is 7,633,072 of 8,388,608 bytes in every run.
- The longest single physics step took 6.62 ms, in the fourth live run of coverage loss. A tick just before
  it needed 18.6 ms of host work. There was no garbage collection pause. A volume shadow copy and other
  background services had run less than a minute earlier, which may be the cause but is not proven. The
  limits apply to p95 and p99 only.
- Several desktop apps were open. The window was unlocked in all 30 samples, taken every five minutes.
- The installed files matched the manifest before and after the runs. The player's own game data was
  unchanged.
- Installer SHA-256 `90B5962FC4244195DF9AD0F5077C2B62FC579A55F9A9635FAED84DED240BC701`, manifest
  `94290DBA44FC563BE0AD6B1313109CBDF49472B08816EB9DD229B34801242634`.
- `summary.json` SHA-256: sustained
  `36C14F5BEA802F61BAA2A8FDBA3B4DC3A4BD98FBCADE78E49DC0F8B401FB1F04`, edit wakes
  `BAFF66E559E08467E45FACC9FEB69F372407AEB05BEA5C1901F26220FC536CC1`, coverage loss
  `D5D4D4CFDB154A6E6E329BD79CF295CFDB5314784137F40C9613EC7B3F3211B3`, moved origin
  `49851DDC759AE8485B325A1A55DABCF5137916601CE122EF0C9AEC3BE6C827A0`, protected
  `C3EC26FC3814938DBF8F4B227E3AA4817DCD236428C134167BA9C9118644F1B0`.

- The owner keeps all 50 logs with the five summaries and the installer manifest in one archive, SHA-256
  `0C455EB5852B2C34C3AB52B2130BCB5F38E3D39B43A7082208814BB8D2C1919C`. The recordings are not in it.

The original contact path and the cave worlds are NOT RUN with the installed game.

An independent review of WP18 on 2026-12-24 found no error in the contact code. It asked for the verdicts
on allocations and sweeps above. On the same day the owner confirmed the limits of 1 ms at p95 and 2 ms at
p99 for the added CPU frame time, which replace the +5 % and +10 % of the original issues. These results
apply to Groundwork `0.1.0-dev.51400892054.1`. A new package needs its own evidence.

### Reference result for a moved rendering origin, 2026-12-24

The rebase scenario **PASSED** with projected contact on L-KOLDBEUSING in all five pairs, at WYU `e44cf72`
with Groundwork `0.1.0-dev.51400892054.1` and no contact switch set. Mesh and power settings are those of
the other runs on the reference mesh. The table shows the lowest and highest pair. The last column repeats
the [sustained load without moves](#reference-collision-mesh-with-triangle-lanes-2026-12-23).

| Measure | Limit | Moved origin | Without moves |
| --- | --- | --- | --- |
| Physics step p95 | 1,000 µs | 707–738 µs | 710–731 µs |
| Physics step p99 | 2,000 µs | 1,068–1,152 µs | 870–920 µs |
| CPU frame p95 added to playback | 1,000 µs | 648–761 µs | 711–747 µs |
| CPU frame p99 added to playback | 2,000 µs | 536–750 µs | 695–771 µs |
| First physics step after a move, p50, information only | none | 1,080–1,122 µs | |
| First physics step after a move, p99, information only | none | 1,413–1,967 µs | |

- Each of the ten runs moved the origin 168 times. No sleeper was rechecked, no rock was held, and every
  later live run reproduced the recording exactly.
- The first physics step after a move takes about 1.1 ms instead of the usual 0.38 ms. These steps are 1.7 %
  of all ticks, enough to raise p99 but not p95. What makes them slower was not examined.
- 23 of 50,000 live physics steps took more than 2 ms, the longest 5.68 ms. The limits apply to p95 and p99
  only. The cause was not examined.
- Physics allocated nothing in all 50,000 live ticks.
- Task Manager and two desktop apps were open. The window was unlocked and present in all seven samples,
  taken every five minutes.
- `summary.json` SHA-256: `0C7FFF7F242C8C5344F1835689FEE612E92F9A51EF52686B766B4F63CD4A6152`.

The original contact path is NOT RUN in this scenario.

### Reference result for protected movement and edits, 2026-12-23

The protected scenario **PASSED** with projected contact on L-KOLDBEUSING at WYU `3a8678e` with
Groundwork `0.1.0-dev.51400892054.1`. Mesh and power settings are those of the other runs on the
reference mesh. All 120 live samples stayed within every limit, 30 for each row. The table shows
median and maximum.

| Work | Admission | Worker | Route | Route in playback |
| --- | --- | --- | --- | --- |
| Movement | first attempt | 168 / 274 ms | 196 / 308 ms | 187 / 243 ms |
| Movement | after one refusal | 170 / 247 ms | 195 / 280 ms | 193 / 256 ms |
| Edit | first attempt | 167 / 257 ms | 193 / 295 ms | 196 / 278 ms |
| Edit | after one refusal | 168 / 285 ms | 196 / 316 ms | 190 / 275 ms |

- The limits are 1,500 ms and 3,000 ms for movement and 1,550 ms and 3,250 ms for edits. The slowest
  live route took a tenth of its limit.
- Upload release to ready took at most 7.6 ms and the receipt to the next tick at most 0.25 ms, both
  with a limit of 50 ms. Every refused admission succeeded at the second attempt.
- The physics step before the work took up to 0.86 ms. The live maxima are 18 to 66 ms above playback,
  which this step does not explain. The cause was not examined.
- No rock was held, physics allocated nothing, and every later live run reproduced the recording exactly.
- Task Manager was open. The window was unlocked and fully visible in all three samples, taken every
  five minutes.
- `summary.json` SHA-256: `7EC3F062E6AAEFDC0E830D3E0D17B36F3880A1696E775A360DAEE9C96BDB2578`.

The default contact path is NOT RUN in this scenario.

### Reference collision mesh with triangle lanes, 2026-12-23

With projected contact, sustained load, edit wakes and coverage loss all **PASSED** on the reference
collision mesh, each in all five pairs. Machine, mesh, power settings and protocol are those of the
[first runs on this mesh](#reference-result-on-the-reference-collision-mesh-2026-12-22), with WYU
`21c9bcc` and Groundwork `0.1.0-dev.51400892054.1`. The table shows the lowest and highest pair.

| Measure | Limit | Sustained | Coverage loss | Edit wakes |
| --- | --- | --- | --- | --- |
| Physics step p95, all ticks | 1,000 µs | 710–731 µs | 456–539 µs | 501–537 µs |
| Physics step p99, all ticks | 2,000 µs | 870–920 µs | 762–840 µs | 632–693 µs |
| CPU frame p95 added to playback | 1,000 µs | 711–747 µs | 499–646 µs | 484–608 µs |
| CPU frame p99 added to playback | 2,000 µs | 695–771 µs | 540–753 µs | 261–360 µs |
| Physics p95 without coverage | 1,000 µs | | 337–401 µs | |
| Physics p99 without coverage | 2,000 µs | | 660–729 µs | |
| Physics p99 after the return or an edit | 2,000 µs | | 825–947 µs | 745–858 µs |
| Frame interval p95, information only | none | −0.3 to +0.1 % | −0.1 to +0.2 % | 0.0 to +0.1 % |

- The smallest margin is 253 µs, for the CPU frame p95 under sustained load. With the previous
  package this value was 1,037–1,295 µs and physics p95 was 1,052–1,241 µs.
- All three recordings have the same hash as with the earlier packages, so motion is unchanged. No
  rock was held under sustained load and edit wakes. During coverage loss only the uncovered rocks
  were held, 464,768 body ticks in every live run.
- Physics allocated nothing in 149,999 of 150,000 live ticks. One coverage tick, 133 frames after the
  terrain returned, reported 6,616 bytes. The four other live runs reported 0 for the same tick and
  the same motion. `scripts/Wp16AllocationCounterProbe` shows such values, 456 to 8,120 bytes, in
  windows without any allocation while a background garbage collection runs, and none with background
  collection off (Linux, .NET 10.0.16). That is the likely cause, but it was not observed in this
  run. Later runs record what is needed to [recognize it](#allocations). The script reports
  allocations and does not judge them.
- Performance cores started 95 % of the live ticks under sustained load and 84 % in the two other
  scenarios. Under sustained load the clock probe varied between 6.2 and 16.1 µs on them (p5 to p95).
- Single physics ticks took up to 3.18 ms. The limits apply to p95 and p99 only.
- A background download overlapped the last playback run of the edit wakes, which can make the added
  CPU frame time of that pair slightly too small. It overlapped no live run.
- Task Manager was open. The window was unlocked and fully visible in every sample.
- `summary.json` SHA-256: sustained
  `FE5AE0C1A57F73A4986475EADEF48D4F6BF87394341E744CE12C398DD337F8CF`, coverage loss
  `25EBA02F4993F63A3DFD202B5C857289404C37BF034EE30AF9753EB0A4BE0BC8`, edit wakes
  `91048B173F0C931D0165EADB61950EA32D636B701BC5D3ED70217EC8DEF933E9`.

The default contact path is NOT RUN on this mesh.

### Sustained load with cheaper sweeps, 2026-12-23

Sustained load on the reference collision mesh still **FAILED** with projected contact, now only at
p95. Machine, mesh, power settings and protocol are those of the
[previous run](#reference-result-on-the-reference-collision-mesh-2026-12-22), with WYU `14edfbb`
and Groundwork `0.1.0-dev.51358927729.1`.

| Measure | Limit | Previous package | This package |
| --- | --- | --- | --- |
| Physics step p95 | 1,000 µs | 1,239–1,344 µs, FAILED | 1,052–1,241 µs, FAILED |
| Physics step p99 | 2,000 µs | 1,592–2,031 µs, FAILED (1 of 5 pairs) | 1,268–1,523 µs, within |
| CPU frame p95 added to playback | 1,000 µs | 1,275–1,412 µs, FAILED | 1,037–1,295 µs, FAILED |
| CPU frame p99 added to playback | 2,000 µs | 1,481–2,031 µs, FAILED (1 of 5 pairs) | 1,046–1,380 µs, within |

- The recording has the same hash as with the previous package, so motion is unchanged. No rock was
  held and physics allocated nothing.
- Efficiency cores started 16 % of the live ticks. Physics p95 was 1,374 µs there and 1,053 µs on
  performance cores, so avoiding them would not be enough.
- Performance cores also ran the same work at two speeds. Split at 1.9 times the fastest run of each
  phase, 46 to 66 % of their ticks were slow in every run. Physics p95 was 645–681 µs in the fast
  ticks and 1,111–1,169 µs in the slow ones. The other CPU work slowed down with it.
- The processor changed between two ticks in 66 % of all cases, and ticks after a change were slower.
  The [pacing comparison](#pacing-comparison-2026-12-23) below traces most of this to the clock.
- Task Manager was open and used about 15 % of one core. The window was unlocked and fully visible in
  all six samples.
- `summary.json` SHA-256: `55DE10FF568EA942B152830FEA8DB9A608879832C740E89D5E5D4364A75DBBC6`.

### Pacing comparison, 2026-12-23

One pair of sustained runs per `-Pacing` value on the same machine and mesh, with WYU `c9ee45d` and
Groundwork `0.1.0-dev.51358927729.1`. This is a diagnostic, not a gate run. It asked whether another
wait between ticks makes physics at least 15 % faster.

| Physics step | Timer | Fixed thread | Fixed thread, 1 ms spin |
| --- | --- | --- | --- |
| p50 | 635 µs | 798 µs | 799 µs |
| p95 | 1,079 µs | 1,221 µs | 1,191 µs |
| p99 | 1,339 µs | 1,431 µs | 1,400 µs |

- Neither alternative helped, so the answer is **NO-GO** and the game keeps its timer.
- The clock probe before each tick took between 6.2 µs (p5) and 16.1 µs (p95) on performance cores,
  so their clock varied by more than a factor of two. With the timer it explains most of the slow
  ticks: its rank correlation with their slowness is 0.89. A change of core cost only 4 to 7 %.
- Scaled to the full clock, physics p95 on performance cores would be about 492 µs. This is an
  extrapolation, not a measurement. No power setting was changed.
- `summary.json` SHA-256: timer
  `F6AE0633BC6D96EBED24D95A2E50565F135C465DB51BF04079B921E007747C57`, fixed thread
  `11542F43726D570D2128577AABF1A984B5E56A4A9768B7ED2D94563E5C224EE5`, spin
  `742C3596684510AD2DC3D3371C775FC5F9537E801D12EE8F42787D81DAACCCA2`.

### Reference result on the reference collision mesh, 2026-12-22

With projected contact, coverage loss and edit wakes **PASSED** and sustained load **FAILED** on
L-KOLDBEUSING (Core Ultra 9 285HX, RTX PRO 5000 Blackwell Laptop, driver 596.53, Windows 11 build
26300) at WYU `9c41f94` with Groundwork `0.1.0-dev.51175492557.1`. Each scenario ran five pairs of
10,000 ticks. The table shows the lowest and highest pair.

| Measure | Limit | Sustained | Coverage loss | Edit wakes |
| --- | --- | --- | --- | --- |
| Physics step p95, all ticks | 1,000 µs | 1,239–1,344 µs, FAILED | 652–710 µs | 664–695 µs |
| Physics step p99, all ticks | 2,000 µs | 1,592–2,031 µs, FAILED (1 of 5 pairs) | 1,189–1,269 µs | 1,043–1,101 µs |
| CPU frame p95 added to playback | 1,000 µs | 1,275–1,412 µs, FAILED | 668–737 µs | 759–862 µs |
| CPU frame p99 added to playback | 2,000 µs | 1,481–2,031 µs, FAILED (1 of 5 pairs) | 1,106–1,209 µs | 489–956 µs |
| Physics p95 without coverage | 1,000 µs | | 532–577 µs | |
| Physics p99 without coverage | 2,000 µs | | 1,017–1,134 µs | |
| Physics p99 after the return or an edit | 2,000 µs | | 1,378–1,481 µs | 1,395–1,701 µs |
| Frame interval p95, information only | none | 0.0 % | 0.0 % | 0.0 % |

- All runs used the same mesh: 23,314 triangles with 200 in the transition, hash
  `C0F87FFCB8614776512751D4A85A43DD8937B2FD7A821B6194689A54FDB90CAF`.
- Each sustained live run crossed the seam 2,016 times in each direction and touched the wall in
  7,686 rock ticks. No rock was held in the sustained and edit scenarios (`uninterruptedMotion`
  `PASSED`). In the coverage scenario only the uncovered rocks were held.
- Physics allocated nothing, and every later live run reproduced the recording exactly.
- Single physics ticks took up to 8.9 ms. The limits apply to p95 and p99 only.
- In the sustained runs the same work ran at two speeds, about 1.8 times apart. Physics and the other
  CPU work slowed down together, often for single ticks and without drift. The cause is not proven.
  The processor has 8 performance and 16 efficiency cores, but these logs do not record the core.
- Task Manager was open and used about 23 % of one core. During coverage loss a background download
  ran for five minutes. The window was unlocked and fully visible in every sample, taken about
  every five minutes. The power plan was Balanced with the best-performance overlay, on mains.
- `summary.json` SHA-256: sustained
  `455A9C8599A25A4508D65DE0DC0A556241CDA8AC9C957DD5F6EE6E17D9000F75`, coverage loss
  `744F6E836ABF434BC40D97105F76AF21D4879FBEAB5487EB0501F1C2E03CDBD7`, edit wakes
  `B8DFF76FBC8A647FB4688B8C90231CCAD7DD156EF7E220DFAB2120ED3636313E`.

The default contact path is NOT RUN on this mesh.

### Reference result for coverage loss, 2026-12-22

The coverage scenario **PASSED** with both contact paths on L-KOLDBEUSING (Core Ultra 9 285HX, RTX
PRO 5000 Blackwell Laptop, driver 596.53, Windows 11 build 26300) at WYU `d818d3d` with Groundwork
`0.1.0-dev.51133305401.1`. Each path ran five pairs of 10,000 ticks. The table shows the lowest and
highest pair.

| Measure | Limit | Projected contact | Default contact |
| --- | --- | --- | --- |
| Physics p95 without coverage | 1,000 µs | 429–487 µs | 442–472 µs |
| Physics p99 without coverage | 2,000 µs | 822–845 µs | 821–860 µs |
| Physics p99 after the return | 2,000 µs | 1,048–1,092 µs | 1,034–1,077 µs |
| Physics step p95, all ticks | 1,000 µs | 607–737 µs | 640–723 µs |
| Physics step p99, all ticks | 2,000 µs | 977–1,005 µs | 981–1,012 µs |
| CPU frame p95 added to playback, all ticks | 1,000 µs | 681–752 µs | 716–743 µs |
| CPU frame p99 added to playback, all ticks | 2,000 µs | 652–813 µs | 720–781 µs |
| Physics p95 after the return, information only | none | 758–813 µs | 768–811 µs |

- Only the 128 uncovered rocks were held, 464,768 body ticks in every live run. They kept their exact
  state and slept again before the next period. Physics allocated nothing, and every later live run
  reproduced the recording exactly.
- Single physics ticks took longer than 2 ms: at most 2.31 ms with projected and 2.36 ms with
  default contact. The limits apply to p95 and p99, not to the maximum. The cause is not known.
- Task Manager was open. The window was unlocked and fully visible in all fourteen samples. The
  power plan was Balanced with the best-performance overlay, on mains.
- The two contact paths ran one after the other, so their difference is not a comparison.
- `summary.json` SHA-256: projected
  `B344578E98F33EC7AE505C530F1A90547DD597ED5B684BE347E50A1AFE7EBA90`, default
  `61E291A91A7599B8F41FCE6BF30E0FB24E79165C9D97597123437B6EA1DFB6B7`.

### Reference result for edit wakes, 2026-12-22

The wake scenario **PASSED** with both contact paths on L-KOLDBEUSING (Core Ultra 9 285HX, RTX PRO
5000 Blackwell Laptop, driver 596.53, Windows 11 build 26300) at WYU `c75db7f` with Groundwork
`0.1.0-dev.51050722650.1`. Each path ran five pairs of 10,000 ticks with 250 measured edits per
run. The table shows the lowest and highest pair.

| Measure | Limit | Projected contact | Default contact |
| --- | --- | --- | --- |
| Physics p99, four ticks after an edit | 2,000 µs | 984–1,234 µs | 1,012–1,265 µs |
| Physics step p95, all ticks | 1,000 µs | 680–729 µs | 685–716 µs |
| Physics step p99, all ticks | 2,000 µs | 870–980 µs | 895–1,007 µs |
| CPU frame p95 added to playback, all ticks | 1,000 µs | 710–788 µs | 720–808 µs |
| CPU frame p99 added to playback, all ticks | 2,000 µs | 325–480 µs | 316–419 µs |
| Physics p95, four ticks after an edit, information only | none | 912–1,087 µs | 926–1,107 µs |

- Every edit woke exactly the 128 expected rocks within four ticks. The 896 others kept their
  exact pose. Physics allocated nothing, no body was held, and every later live run reproduced the
  recording exactly.
- Single physics ticks took longer than 2 ms: at most 2.57 ms with projected and 4.16 ms with
  default contact. The limits apply to p95 and p99, not to the maximum. The cause is not known.
- Task Manager was open. The window was unlocked and fully visible in all sixteen samples. The
  power plan was Balanced with the best-performance overlay, on mains.
- `summary.json` SHA-256: projected
  `521504589081596D98CB36577A35B4642D9D94B2AE2652F06B569A6007AFA981`, default
  `5927B8496FDADE49CD9F779DF933931A14D90FECBBF7E13DB23E11F60E06894D`.

### Reference result with faster contact queries, 2026-12-22

The gate **PASSED** with both contact paths on L-KOLDBEUSING (Core Ultra 9 285HX, RTX PRO 5000
Blackwell Laptop, driver 596.53, Windows 11 build 26300) at WYU `37b9249` with Groundwork
`0.1.0-dev.51050722650.1`. Each path ran five pairs of 10,000 ticks. The table shows the lowest
and highest pair.

| Measure | Limit | Projected contact | Default contact |
| --- | --- | --- | --- |
| Physics step p95 | 1,000 µs | 677–793 µs | 768–830 µs |
| Physics step p99 | 2,000 µs | 879–965 µs | 921–972 µs |
| CPU frame p95 added to playback | 1,000 µs | 703–846 µs | 784–925 µs |
| CPU frame p99 added to playback | 2,000 µs | 683–745 µs | 754–883 µs |
| Frame interval p95, information only | none | −0.1 to 0.0 % | −0.2 to +0.1 % |

- The smallest margin is 75 µs, for the CPU frame p95 with default contact.
- Physics allocated nothing, no body was held, and every later live run reproduced the recording
  exactly. Both recordings have the same hash as with the previous package, so motion is unchanged.
- The two contact paths ran one after the other, so their difference is not a comparison.
- Task Manager was open. The window was unlocked and fully visible in all twelve samples, taken
  every five minutes. The power plan was Balanced with the best-performance overlay, on mains.
- `summary.json` SHA-256: projected
  `CE8CCB09D4DE16DDF859C09B3E3B57190137AA436264941ECEBE193330764EA5`, default
  `B7010F50849DA7295C57387B0DAA84A563046843D6892536E13D0DEE7B2396B5`.

This covers sustained load only. The parts of WP18 named above still need their own evidence.

### Earlier reference result, 2026-12-22

The gate **FAILED** with both contact paths on L-KOLDBEUSING (Core Ultra 9 285HX, RTX PRO 5000
Blackwell Laptop, driver 596.53, Windows 11 build 26300) at WYU `53b5935` with Groundwork
`0.1.0-dev.50916172956.1`. Each path ran five pairs of 10,000 ticks. The table shows the lowest
and highest pair. The CPU frame limits were still relative at that time. They have since become
the fixed amounts above, and this run was not evaluated again.

| Measure | Limit | Projected contact | Default contact |
| --- | --- | --- | --- |
| Physics step p95 | 1,000 µs | 1,070–1,147 µs, FAILED | 925–1,119 µs, FAILED (2 of 5 pairs within) |
| Physics step p99 | 2,000 µs | 1,261–1,326 µs, within | 1,166–1,257 µs, within |
| CPU frame p95 against playback | +5 % | +225 to +234 %, FAILED | +190 to +238 %, FAILED |
| CPU frame p99 against playback | +10 % | +129 to +157 %, FAILED | +121 to +160 %, FAILED |
| Frame interval p95, information only | none | −0.1 to +0.2 % | −0.1 to +0.1 % |

- Playback host work is only 0.49–0.53 ms at p95, so +5 % left about 25 µs for physics. On
  this light scene that CPU frame limit was far stricter than the 1 ms physics limit.
- Physics allocated nothing, no body was held, and every later live run reproduced the
  recording exactly.
- The two contact paths ran one after the other, so their difference is not a comparison.
- Task Manager, Teams and Chrome were open. The window was unlocked and fully visible in all
  twelve samples, taken every five minutes.

This is a functional preview, not full WP18 acceptance. The game keeps its 32-body cap.
All p95/p99, allocation, physical
peak, streaming, protected-work, integrated-frame, installed/reference and Runtime
#214/#226 gates remain unchanged. Two-lane adoption remains NO-GO. Player–rock
collision, vehicles and fracture are not implemented. Ordinary game,
Aurora, Night Sky, Tree and Capture routes do not enable this Fleet implicitly.
