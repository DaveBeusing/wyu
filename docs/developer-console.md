# Developer console and diagnostics

Open the world console with **F3** while exploring a supported planet on foot. Commands depend on the active world and presentation features. This reference describes the alpha's development and test tools, not production gameplay requirements.

[Return to README](../README.md) · [Build and verification](build-bootstrap.md)

In the world console, type a command and press **Enter**. **Tab** completes
commands and supported values, **Up/Down** recalls earlier input, and **Esc**
returns control to the game. **Ctrl+R** searches earlier commands. Press it
again for an older match, **Enter** to edit the match, or **Esc** to return to
your draft. **Page Up** and **Page Down** scroll through help and earlier output.
Type **help** for the commands available in the
current world. **help <command>** shows usage, an example and the current value
where available. **help 2** opens the second command page. **status** shows the world, seed, generator, position and
presentation settings. **reset** restores the default field of view, live time
and automatic fog where available. Use **fov** to adjust the vertical field of view, **stats** to
toggle F1 diagnostics, and **time** and **fog** where the world supports weather.
Use **time day**, **time sunset**, or **time night** to hold the presentation lighting.
**time sunset** holds reference tick 18,000 at the evening downcrossing; the sun's
local elevation depends on your position. This is a lighting preview, not a
guarantee of a visible sunset from every location.
Use **time live** to return to the world clock. Console overrides apply during
the current exploration session and are left out of the save.

Hold **Shift** with **Left/Right**, **Home** or **End** to select text in the input.
**Ctrl+A** selects all of it, **Ctrl+C** copies, **Ctrl+X** cuts and **Ctrl+V** pastes.
Without a selection, **Ctrl+C** copies the last result, or the help page while it is open.
Pasted text with several lines never runs on its own. The first line is ready in the input, and
each **Enter** runs one line and brings the next one. **Esc** drops the rest. A paste holds up to
32 lines of 80 characters.

F1 also shows the time that the interface itself takes for one update, as average and
worst value of the last second. Until the interface is drawn in the frame of the game
(#496), this is the time of the thread that draws the panels.

Use **render** to see which rendering features are active. **render sky off**
skips the sky pass, **render sky on** enables it, and **render sky auto**
restores the startup setting. **render textures off** uses untextured terrain
materials in Orbit sessions with PBR enabled. **render textures on** resumes
texture streaming. **render clouds** reports availability. **render output**
shows whether [scene color output](scene-color-preview.md) is on. The render overrides
apply to the current exploration session.

**preset save <name>** stores the three presentation settings for this session.
Use **preset show <name>** to read them, **preset diff <a> <b>** to see their
differences, and **preset load <name>** to apply them. **preset list** shows
the names and **preset delete <name>** removes one. **inspect** captures a read-only world snapshot at the current canonical
position. **inspect environment** retains the altitude, biome and regional-fog
diagnostics. **pos copy** copies the world,
seed, and coordinates to the Windows clipboard.

**preset copy <name>** copies a portable preset. Run **preset import** to
preview it from the clipboard, or enter **preset import <data>** with the copy
text. Use **preset import confirm** to store it under its original name, or
**preset import cancel** to discard the preview. Load it separately to apply
the imported settings. Fog and time overrides require a world that supports them.
Portable `wyu1` presets also support `sunset`; older clients reject that new value.
Existing `live`, `day`, and `night` values keep their meanings.
**undo** restores the presentation before the last
console edit, including a reset or preset load.

**preset pin <name>** saves a snapshot as a local preset for future sessions.
`preset list` marks pinned names with an asterisk. Pin again to update the
saved snapshot. **preset unpin <name>** removes it from future sessions while
keeping the current session's preset.

**inspect aim** reports the terrain hit along the camera ray. **stream status**
shows active terrain LODs and streaming resource use. **mark save <name>**
stores the current location for this session. **mark list** lists saved names
and coordinates, and **mark show <name>** shows the full location details.
**mark locate <name>** shows the straight-line distance, radial height
difference, and direction relative to the camera. **mark copy <name>** copies
the saved location, including its world and seed. **report here** copies the
build, location, view settings, terrain hit and streaming state. **stream why**
shows the reason for a terrain hold when the client can identify it.
**save status** shows checkpoint availability, pending work and the latest
F5 or F10 result.

**stream watch [sec]** shows peak sampled CPU and GPU charges, queue slots and
jobs. **profile trace [sec]** summarizes observed frame gaps and shows recent
renderer and terrain events with times relative to when the client observed
them. Both target 1–30 seconds and report the actual span. They default to five
seconds. Close F3 to move during capture and reopen it for the result. Use
**stream watch cancel** or **profile trace cancel** to stop the corresponding
capture.

**report trace** copies the last completed trace, including the starting build,
world, seed and position, with up to 128 recent events. The console displays
up to four events. Interrupted captures leave the previous report available.
Use **trace mark <label>** while a trace is running to add a timestamped
note. **report export** writes the current location and the last completed
trace, when available, to a text file in the local profile's `Reports` folder.
Each section identifies when it was captured.

The world snapshot reports seed/profile, canonical requested position, biome,
actual surface-hit material, published mesh LOD, collision status and terrain
revision. Missing coverage, stale publication or unsupported data remain explicit;
inspection never requests terrain loading or changes committed world data. The
requested point and any nearby surface hit are separate values. Coordinates use
invariant decimal notation and absolute canonical XYZ, not camera-local space.

**inspect assets** reports only validated metadata associated with currently bound
decorative prop meshes. It does not load asset bundles or upload resources.
Unavailable or partial metadata is explicit; this is not a complete construction
asset inventory.

After inspecting a point, **inspect export <route>** writes that last captured
snapshot under the profile's `Reports` directory. Route names contain 1–24 lowercase
letters, digits or hyphens. The filename includes the route and SHA-256 of the
canonical JSON bytes. Identical snapshots have identical bytes/hashes; an existing
identical fixture is retained and a different existing file is never overwritten.
The 16 KiB schema contains world/planet identity, seed/recipe, requested point,
query endpoints, revision, typed results and scoped manifest data. It excludes
capture time, file paths and presentation view/generation counters. Changing the
world after inspection does not silently recapture it during export. Export is
unavailable during an active profile or trace; the ordinary **report export**
remains a separate timestamped diagnostic report.

**inspect at <x> <y> <z>** looks for a surface within two meters along the
local vertical, using the loaded terrain. **mark rename <old> <new>** and
**mark delete <name>** manage session marks. **mark track <name>** shows
a direction and distance in the HUD while walking. Use **mark track off**
to clear the HUD hint. Use **mark track name off** to track a mark literally
named `off`.

In Free Test World, **spectate on** switches to a free camera in the loaded
terrain. Use WASD, mouse look, E to rise, and Q to descend. **spectate off**
or Esc returns to the avatar. **give ore|coal|metal|stone <1–64>** adds materials
through the existing inventory rules. Use **teleport mark <name>** or
**teleport <x> <y> <z>** to relocate anywhere on the planet, up to 16 km away, when the destination has
walkable ground. Coordinates are planet-centered meters at foot level.
**teleport back** returns to the last departure point in this session.

**save verify** checks the last committed checkpoint against the session's
saved data without writing to the slot. If a save is pending, retry it with F5
before verifying.

**preset diff live <name>** compares the current presentation to a saved preset.
Use **preset diff saved <a> <b>** to compare two saved presets when the first is
literally named `live`.

**profile 10** targets a ten-second sample of the on-foot view. The report gives
the actual sampled span. If the final poll is more than 250 ms late, the run
exits without a report. Close the console to
move during the measurement, then reopen it for the report. Use **profile** to
show the last completed result or **profile cancel** to stop a run. Observed
FPS counts at most one acknowledged sequence advance per poll. The report also
shows poll gaps and renderer replacement and skip counter deltas.

Use **profile keep a** or **profile keep b** to copy the last completed
measurement into that session's slot. A new measurement leaves the two slots
available. **profile compare** shows both measured durations and rates side by
side. The count-based metrics are shown per second, including poll gaps over
33 ms, so you can compare samples of different lengths.

**profile run <a> <b> [sec]** measures two saved presets from the same camera
position and direction. Keep the console open. Each preset has a one-second
warmup after its first presented frame, then a 1–30 second sample (5 seconds by
default). Presets with live time use the same lighting and weather tick for
comparison. A successful run fills both slots and restores your earlier settings.
**profile cancel** or closing the console restores your settings and preserves
the previous results.

**profile repeat <a> <b> [n]** runs 2–6 pairs (default 3) of five-second
samples, alternating which preset runs first. The comparison and copied report
include each preset's median and range of observed FPS. The report also includes
the settings and measurements from the last pair.

**report copy** copies the A/B comparison to the Windows clipboard. It includes
the client build and the world, seed, generator, position and presentation
settings recorded at the start of each measurement. Keep a profile in both A
and B before copying.

## Read-only inspector verification

After the exact verified Release build, run `./scripts/Test-WorldInspector.ps1`.
It starts two fresh headless clients, preserves their logs, validates the bounded
canonical JSON and compares the exported bytes and SHA-256. The real-host proof
checks committed-root stability, unchanged terrain request counters, retained
reader ownership, same-revision presentation rebase, missing/held/stale/terminal
states, published material replacement, culture/negative-zero normalization,
asset ordering/isolation and rejected export paths. Material replacement is a
published-fixture control, not a native brush-edit claim.

The pure capture helper borrows an existing immutable lease. Normal coordinator
acquisition may settle/release already-prepared bookkeeping; it does not publish
a committed world root or admit new density/mesh/brick work. Source and direct
request/root counters cover that distinction. Keyboard, focus and rendered
readability require a separately coordinated actual client session.
