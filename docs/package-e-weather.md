# Package E · Daylight and regional fog

Far Horizon advances its clock at accepted walking and flight steps. A day is
36,000 ticks at 60 Hz. The canonical camera position and the +X solar axis
determine tint and sky color. Fog fades between 32 and 72 metres above the
reference radius. The orbital renderer uses the same daylight and sky.

The visible distance fog and the haze of the sky follow the density below on a
clock that runs 60 times slower, like the clouds and the ground fog. A change
takes a minute instead of a second. On the regional clock, the fog over ground
400 m away changed by up to 70% within a second, and the distance pulsed.
Both clocks agree at the initial tick.

The stateless `wyu.far-horizon.daylight.v1` presentation profile adds warm dawn
and dusk, neutral daylight and a darker cool night. Its elevation curves are
shared by fallback tint/fog and optional WP15 direct/ambient sunlight. The
weather-density recipe, 16-entry cache, clock and save format remain unchanged.
See [Package G](package-g-sky.md) for profile values, verification and pending
owner choices.

The recipe `wyu.reference-weather.v1` samples base elevation and meadow weight
at the centres of 256 m Cartesian regions. The cache retains at most sixteen
endpoints across the current and next 60-tick segments. Starting with the seed,
apply `Mix(value XOR input)` in order to the signed X, Y, Z region indices
as two's-complement 64-bit values, then the unsigned segment index. Mix is the
SplitMix64 finalizer with shifts 30, 27, 31 and multipliers
`0xbf58476d1ce4e5b9` and `0x94d049bb133111eb`. The high 24 bits provide noise.
At (128, 3968, −128), the opacity at ticks 0 and 60 is approximately
0.3540673 and 0.93092483 for seed 42, and 0.5552089 and 0.5875999 for seed 20261111.

Reference-world saves write WYUVOL03 with the environment tick, a landing flag,
and an optional landing record. WYUVOL01 and WYUVOL02 resume at tick 9,000.
Weather is reconstructed from seed, tick and pose. Ember Caves uses its existing
checkpoint payload and lighting.

## Windows checks

The gameplay tests cover both seeds, day phases, positive and negative region
boundaries, segment rollover, cache history, and altitude fade. The Windows
exploration and flight scripts check renderer handoff, landing and Continue.
The volume save and cave scripts exercise NTFS recovery and cave regression.

The Windows region fixture walks across x = 128 m with committed movement
steps and also presents x = 127.9999, 128 and 128.0001 m against the same
terrain publication. The flight replay checks matching
near/orbit daylight at the handoffs, zero orbital fog and its return at landing.
On NVIDIA, the replay blocks the third save's NTFS rename after a landed
checkpoint, terminates the writer and verifies the old checkpoint and fog
after restart. For interruption after installation, pass
`-AfterInstallAssembly` to `scripts/Test-ProceduralFlight.ps1` with a diagnostic
copy of the same client. Build its Groundwork persistence assembly from the
pinned source commit and suspend generation 3 in `VolumeCheckpointSlot`
immediately before the `AfterPublish` observer, after the installed file's
handle has closed. Gate the probe on `WYU_LANDED_AFTER_PUBLISH=1`, write
`WP11 LANDED AFTER INSTALL READY` and flush stdout before suspending.
The test kills only that writer and opens the installed generation twice
with the normal pinned client.

`scripts/Measure-ReferenceWeather.ps1 -PresentMon <path-to-PresentMon.exe>`
runs paired NVIDIA replays with the same seed-42 spawn view, resolution and
biomes in both variants. Each process presents 420 frames in each of three
weather phases. The weather probe follows predefined canonical positions while
the camera view and terrain generation stay fixed. The script discards the first
pair, alternates order in five measured pairs, and exports frame and phase CSVs.
PresentMon GPU Busy comes from ETW GPU scheduling events. D3D12 timestamp-query
qualification is tracked separately.

Reference-class timing and pressure are production qualification gates under the
[reference measurement policy](reference-measurement-policy.md). The functional
region, flight and checkpoint checks above still apply.

For an instrumented renderer that emits `TERRAIN GPU <sequence> <milliseconds>`,
set `WYU_PACKAGE_E_MEASURE=1`, `WYU_WP13_MEASURE=on` and
`WYU_PACKAGE_E_TIMESTAMP_PAIRS=1`, then run `--volume-smoke 42 hardware`.
The `PACKAGE E TIMESTAMP PAIRS` line gives the first sequence and frame count
per phase. The run alternates variants every frame, reverses their order every
44 frames, and evaluates both frames of a pair at the same weather sample.
Start five fresh processes. Each phase presents 1,056 frames per process.
Discard the first 176 frames per phase in each process, leaving 440 samples
per variant per phase and 2,200 across all five runs. The renderer probe brackets the terrain draw with
D3D12 timestamp queries. The released Groundwork package remains pinned.

Run the capture from an administrator PowerShell or an account in Performance
Log Users. The workstation build session could not create the ETW session.

## Portable regional Save/Continue control

The existing world-catalogue proof now creates and reopens actual checkpoints for
seeds 42 and 20261111. It saves environment tick 18059 rather than the initial
noon phase and checks that exploration resumes that exact clock. For each seed,
21 witnesses compare the biome blend, atmosphere and cloudiness at seven
canonical positions and at the saved tick, the next tick and the next weather
segment. The positions include both sides of the x=128 regional boundary.
The checkpoint game payload, player pose, edit overlay and published collision
hits must also remain identical. This extends the existing portable fixture;
it does not assert installed, visual, GPU-frame or pressure acceptance.
