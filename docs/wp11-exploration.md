# WP11-W02 procedural exploration

Open **New World** in the alpha sidebar, or launch with `--new-world`.
Enter a decimal unsigned 64-bit seed, or leave the field blank to generate
one. The loading panel shows the recipe name, seed, generator version and
coverage status. Use **Continue** in the planet world selector to reopen a
committed checkpoint. See [terrain editing and saves](wp11-volume-save.md).
Use **F6** for the [procedural flight route](wp11-flight.md).

Use WASD to walk, the mouse to look, F1 for terrain and frame diagnostics,
and Esc to close the exploration window. The F1 panel shows the two brick
stride counts and current CPU and native-buffer reservations. Those numbers
are development diagnostics. Production budgets remain open.

The host streams a four-brick-wide window, checks the spawn against its
committed collision, then uses Groundwork's fixed 60 Hz movement step.
On a rebase it closes movement, keeps the last image in the window, builds one
bounded terrain candidate, and publishes its prepared geometry through Core. A
takeoff keeps the image too. The first load of a world, a landing, a distant destination and
every load of an R09 session present a neutral mask instead. Movement
reopens at a later BeginTick after D3D12 acknowledges the matching frame.
Camera frames use the same view and origin as the committed terrain.
The load follows the step that crosses the distance, and its first image shows
that step. The scripted route and R09 sessions load at the next tick instead.

The render origin moves after 12 m. From 8 m on, the client builds the terrain
for the expected crossing in the background while the player keeps walking,
within the speculative share of the streaming budget. A player who turns away
gets a new prediction, at most three per origin and one build at a time.
A fall crosses 12 m in less than half a second. Faster than 6 m/s, the
prediction follows the accelerating fall and starts one second ahead, usually
right after the last crossing. A crossing that comes before the build of the
same window has finished waits for the rest of it instead of starting again.
Falls do not count towards the three predictions per origin.
The load at the crossing then takes over matching bricks and meshes, so the
held image no longer covers their generation. A missing or
outdated build only costs time: the load selects, admits and publishes its own
terrain as before. R09 measurements and sessions with loose rocks never build
ahead. Distant hills with their trees and rocks are built at the same time if
the terrain window will move, at most one window ahead. A load that comes
earlier waits for the rest of that build. A walker who turns crosses beside
the expected point. The load keeps the expected terrain window up to 4 m away
if all bricks in the support halo of the player are present at full detail.
This depends only on the walked path, not on the progress of the background
build. Caves keep their exact window.
`WYU_WALK_PREBUILD=off` restores the previous load for comparisons. With
`WYU_WP13_MEASURE=on`, `walk-prebuild` and `walk-hold` separate the
background build from the time without a walking view.
`--walking-preview-proof` walks across render origins without a renderer and
compares the terrain with full builds. It also falls down the deep shaft of
both cave worlds.

## Windows route

Build in Release with the [verified package workflow](build-bootstrap.md),
then run the following from an interactive Windows desktop with Graphics
Tools installed.

```powershell
./scripts/Test-VolumeExploration.ps1
```

The script runs seeds 42 and 20261111 in fresh WARP and NVIDIA processes.
Each run verifies spawn, scripted look rotation, minimization and restore,
480 fixed movement ticks, origin rebases, a terrain-window change, and
native window close. The route starts next to a 2:1 boundary and traverses
into its neighboring brick after the streamer promotes it to full collision
detail. The script compares the spawn and both route checkpoints across
adapters for each seed. Seed 20261111 uses the second spawn candidate.

For a manual check, start seed 42, let the loading panel clear and hold D
with the initial camera heading. The route is approximately 32 m along +Z.
Use F1 to watch the terrain change, move the mouse to turn, and minimize and
restore the window. A movement hold is reported in the sidebar if a
collision query exhausts its budget or coverage is unavailable.
