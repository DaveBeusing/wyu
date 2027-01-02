# WP11-W03 terrain edits and checkpoints

From the alpha sidebar, open **New World** to enter the planet world
selector. Select **New World** again to reserve a separate world with a seed,
or select **Continue** to open a committed world. The planet slots live in
`%LOCALAPPDATA%/WorldsYetUnseen/WP11/v2`.

## Choosing a world

Existing entries show the local date and time of their last save, their seed,
world profile, stable world identity and the
last validated checkpoint identity. Recovery checkpoints are explicitly marked
read-only. Missing, incompatible or unreadable information stays unavailable;
browsing does not repair saves or create a writer. Opening performs a fresh
check, so a successful metadata observation does not promise that saving is
currently available.

Use **Up/Down** to select, **Enter** to open and **Esc** to leave the selector.
**F2** names the selected world. A name has up to 24 letters, digits, spaces and
`.` `,` `-`; an empty name removes it. **F3** copies the selected world and **Del** deletes
it after a confirmation. **F5** refreshes
while retaining the selected world identity when it still exists. **More worlds** continues the
bounded scan. Each page contains at most 32 worlds and examines at most 256
filesystem entries. A sparse segment may therefore be empty while more entries
remain. Missing-manifest directories and
orphaned manifests stay visible so an unavailable world is not silently hidden.

The list also refreshes after a failed open or returning from seed/import
confirmation. Normal and Free Test World catalogues keep their separate roots;
each has its own deleted worlds.
Checkpoint information is inspected only for the selected entry, with at most
one outstanding read and no queued work for every row. Stale completions never
replace another world's metadata or notice.

The name is stored as UTF-8 text in `<world identity>.name` beside the world
manifest and is replaced atomically. It is display text only: naming changes
neither the manifest nor the checkpoint, and a missing or damaged name file
shows the world without a name. Importing a world into a new slot keeps its name.

The save time is the last write time of the committed checkpoint file. The save
format does not store it, so existing worlds show it too. Copying a save with a
tool that resets file times changes the shown time. The alpha menu shows the
latest mission or flight save next to **Continue**, and the Free Test World menu
shows it for each rescue mission.

### Copying a world

A copy starts from the last save. It has the same terrain, inventory and
construction, and its own identity. A newer autosave is copied too, so opening
the copy offers the same choice as the original. The copy is named after the
original, for example `Red Moon copy`. No file of the original changes.

The game writes the copy as a new world instead of copying the folder, so an
incomplete source folder does not lead to a copy that cannot be saved. The copy
is listed after all of it was committed and read back; a failed copy is removed.
If the last save is damaged, the copy starts from the surviving older save and
can be saved again. A busy world and a world without a readable save are not
copied.

### Deleting and restoring a world

Deleting moves a world with its name and autosaves to `trash/v2` beside the
world list; `trash/autosave` holds its autosaves. No file is erased, so deleting
does not free disk space. **Deleted worlds** at the end of the selector appears
when the trash holds a world. There **Enter** restores the selected world
unchanged. The game never empties the trash. Remove the `trash` folder by hand
to erase its worlds for good.

All steps are renames on the same drive and never replace a file. A failed step
undoes the earlier ones. If the game is killed in between, the world shows up
incomplete in both lists, and deleting or restoring it again moves the rest. A
world whose files are in use is not deleted. Another running game that has
opened the world but not saved it yet is not detected. Its manual saves fail
until the world is restored; its autosaves continue and are kept on restoring.

## Editing and saving

This page names the standard keys. **Settings > Keys** changes them. `settings.json` stores only the
changed keys under `keys`, so files without this field keep the standard keys.

- Aim at terrain 3.5–10 m away. Press **E** to remove or **Q** to add a small
  3D brush. Press **1** for basalt or **2** for ochre stone.
- **F5** saves. **F10** saves and leaves only after confirming the current save.
  **Esc** opens the session menu: Resume, Save, Settings, Controls, Leave,
  or Save and Leave.
  Cancel a pending leave with Esc; an uncertain save keeps the session open.
- An incompatible slot stays protected. **New World** allocates a distinct
  slot. A recovered checkpoint can be explored read-only. The alpha mission
  retains its own save location.

The host seals each brush at BeginTick and holds movement while the selected
window is rebuilt. Groundwork publishes the edited overlay, mesh and
collision in one Core root. WYU reports success after D3D12 presents that
generation. A checkpoint takes the finalized cut, then the I/O worker
writes it through the two-member NTFS protocol. The restore path rebuilds
terrain from the saved seed and overlay before admitting movement at the
saved position.

A world stores up to 65,536 changed terrain points, about 2 MiB in a save. Digging
in fresh ground needs 27 points and filling up to 91. Changing the same place again
needs no more. At the limit a new place is refused with its own notice, and places
that were already changed stay editable. Versions before this limit allowed 8,192
points and cannot open a world that holds more.

`--walking-preview-proof` repeats walking, editing, building, saving from the session
menu and near flight frames for four simulated hours. It fails when managed memory,
open handles, terrain readers or reserved terrain memory grow after the warm-up.
There is no renderer in it, and outside Windows it takes checkpoints without files.

The same proof then plays the newer features together for two simulated hours in each of
three worlds. In Ember Seams it mines ore and coal, supplies a base with power, smelts,
makes chests and a scanner module at the workbench and uses changed keys. In Far Horizon
it walks between solid trees, digs and fills. In Summit Sea it wades, swims, dives until
the air ends, digs and saves on the ground of the sea, comes out again and stands in a
snow shower. It flies once in a session there. It also digs down to ore and coal near its
base, supplies power, smelts and makes chests and a module. After every load it goes back
to older mines: the scanner counts what it counted before, and holes that are filled and dug
again give nothing. In one session of four the player dies twice, so the game forgets the
first bundle, and the next session fetches it. Every cycle also sets a waypoint, flies
in the other two worlds and saves. Every session ends with a deadly fall, or in Summit
Sea in turn with the end of the air in a deep sea, a fall, frost and cold water far from
any ground, where the player keeps everything. The player returns to the start,
sometimes only after the save was loaded, walks to the bundle and takes everything back.
Twice more in a session the player dies where a bundle has little room: at the bottom of
a dug pit, at its wall, on the slope beside it, on a block, and in Summit Sea on the
ground of the sea and below its surface. A bundle must lie within 4 m every time, except
below the surface, and the player fetches it on foot or by diving.
It digs and fills twenty holes that touch each other. After every fourth edit the same
terrain is built from nothing, and mesh and collision must be equal. In Far Horizon and
Summit Sea a tired player also dies in the frost without the coat and in the heat with it.
No ground can be put over a bundle.
Once in a session the player heats a room: a pit that closes with ground or, in turn,
with a roof of blocks. The heater warms up, loses its power, is switched off and on, and
moves to another place. The room is opened and closed, the player dies in it, and a second
game opens every save there and must find the same room, heat and material. The air must
follow the heat and the size of the room, and rays through the real collision must agree
that it is closed. No closed room may stay open. Only beside ground can a
real shaft stay, which more ground closes; the proof counts it and fails when that happens
often. A room that has not enough material or space is left out and counted.
Once in a session the player places two beds, chooses one, dies and wakes there, also in a
second game that opens the save. Then the bed is dismantled, buried, closed in, undermined
or, in Summit Sea, put on the ground of the sea. The player must wake on or beside a bed
with room, in the closed room without an opening, and otherwise at the start, never in the
ground, a block or water. In most sessions a bed stays for the next deaths and the next session.
Between the sessions the world is opened from its save or autosave, goes to the trash
and back, and is copied. The proof counts all material and energy itself and fails when
anything is missing. Managed memory counts only when it stays after up to 90 idle seconds,
because the runtime keeps used buffers for a while. The baseline after the
second session is taken after 35 idle seconds for the same reason. `--feature-soak-proof <sessions>` runs only this part, with as many
sessions as wanted.

## Autosave

Worlds opened from the planet or Free Test World selector are saved automatically
every five minutes. Settings → **Autosave** switches this off. A due autosave
waits up to one minute for a moment without walking, then runs anyway. It never
runs in flight, in a menu, during a terrain edit, a cave climb or a pending
construction update, and not in read-only worlds. After a landing a due
autosave follows on the ground. **F5** restarts the interval. Missions, the craft
pilot, loose-rock sessions, scene views and worlds opened with a slot argument
have no autosave.

An autosave never touches the manual save. It has its own slot in
`autosave/<world identity>/v2` beside the world list, in the same format and with
the same two-member protocol. The game loop only takes the committed cut between
two ticks; encoding, flushing and publishing run on one worker. Each session
reserves a new slot and lists it after its first commit. It then removes only
autosaves that were read when the world was opened, still hold the same state,
and were either offered to the player or passed by a manual save. Unreadable
autosaves and those of another running game stay.

When an autosave holds progress beyond the manual save, the selector shows its
time, and opening the world asks which state to continue. The world tick decides
this, so a computer clock that was set back does not hide an autosave. Continuing the
autosave leaves the manual save unchanged until the next **F5**. A world that was
never saved by hand can continue from its autosave. Leaving without saving
keeps the last autosave, so that choice can still be reversed.

If the manual save is damaged, an intact autosave can continue in a new world.
The damaged files are kept, and a surviving older save still opens read-only. If
an autosave cannot be read, for example while another program uses it, the
selector says so and can read it again.

A failed autosave shows one notice, keeps the previous autosave and retries every
minute. The session menu shows the time of the last autosave or that autosave is
failing. With diagnostics enabled, `autosave-capture` records the time on the game
loop and `autosave` the time on the worker.

## Action feedback

A missing target asks you to aim at visible terrain. Coverage holds ask you to
wait or aim closer; Busy work asks you to wait before making a fresh attempt.
An outdated edit requires a new aim. Invalid targeting, invalid terrain data,
a closed session and rejected publication have separate notices. A rejection
never reports an edited revision or awards ore. Success requires the matching
committed edit receipt and presented revision. Identical active notices share
one fixed-duration slot; they create neither a notification queue nor retries.

If the terrain coordinator closes, edits, aiming and saves report the closed
session without offering a retry, and no recovery load starts. Exploration then
holds on that notice. Escape opens the session menu, where Leave exits without
saving. The feedback contract check closes a real coordinator before aiming,
after sealing an edit and during its generation; the native `outcomes` proof
ends with the same closure.

Save notices distinguish read-only recovery, incompatible data, Busy work,
storage failure, cancellation and an unconfirmed pending write. Retry only when
the notice offers it. Confirmation of an earlier pending write identifies that
checkpoint and keeps the session open; save current progress explicitly before
leaving. Rejected originals and committed checkpoint members remain protected.

## Modular craft state

The [opt-in modular craft pilot](issue-112-modular-craft.md) saves its canonical
body state and remaining charge alongside inventory and static construction.
Interactive pilot slots live in `<save-directory>/v2`; settings use its sibling
`<save-directory>/settings`. Cave-profile slots remain preserved when the pilot
rejects them as unsupported.
Checkpoints containing a craft use `WYUGAME2`; its `WYUVOL04` game-state wrapper
contains the existing `WYUVOL03` environment record and a fixed 152-byte,
versioned `WYUCRAFT` record. Solver handles, caches and contacts are rebuilt.
This game-state wrapper is separate from the world-slot presentation marker.

Without a craft, the writer retains the existing `WYUGAME1` encoding. The new
reader accepts supported older saves; unsupported game, craft or fixture
versions follow protected-slot handling instead of being treated as an empty
craft. Older clients reject `WYUGAME2` through their unsupported-save path.
The shared game-state limit remains 65,536 bytes: inventory retains 32 KiB,
construction 24 KiB, and other state 8 KiB including the 16-byte shared header.

## Windows verification

After a Release build with the [verified feed](build-bootstrap.md), run
`./scripts/Test-VolumeSave.ps1` on an interactive Windows desktop with Graphics
Tools installed. It uses a disposable fixture under the Windows temp
directory and launches a fresh WARP process for each phase.

The fixture rejects an out-of-coverage brush, removes terrain at a brick
border, adds an ochre ledge, and shifts the active window away and back.
It checks the density, material, collision and exact overlay and pose after
normal restart. For the interruption, it holds the destination member open
for reading, lets the writer install the new intent and hit the blocked
NTFS rename, then terminates that writer. Both committed files must remain
byte-identical and Continue must rebuild generation 2 in a fresh process.
An incompatible occupied slot must also retain its original bytes.

For focused feedback checks, `./scripts/Test-ActionFeedback.ps1` verifies typed
status/notice and session-input contracts without a GPU. With a coordinated
native test window, add `-Native -OutputDirectory <fresh-directory>` to exercise
real WARP edit receipts, Busy recovery, denied NTFS publication, pending-write
settlement and a later explicit save. The runner retains all attempts and logs;
these are functional proofs, not performance or installed qualification.
The headless `--world-catalogue-proof` checks bounded discovery, stable
selection/refresh, focus and same-frame input protection, actual read-only
checkpoint observations and byte preservation. Metadata uses the owning
persistence verifier rather than duplicating recovery classification. Its
selected-entry reads remain capped by the engine's 2,163,027-byte member limit;
two members plus reservation/intent consume at most 4,326,522 bytes, separately
from the at-most-50-byte WYU manifest. Full bounded checkpoint validation can
materialize overlay/game backing transiently; only projected metadata is kept.
These are source-derived data bounds, not a measured whole-process peak.
The UI-only layout harness runs with
`dotnet run --project tests/WorldsYetUnseen.Ui.Tests -c Release` after the
normal verified package setup. It checks the three supported client presets
(960×540, 1280×720, 1600×900) with native text measurement at
100/125/150/200% display scale, long uninterrupted reasons, and menu focus-loss /
same-snapshot navigation protection. Add `-- --preview` for an interactive
render of the actual overlay with synthetic catalogue and terminal messages
(Space cycles examples; Esc closes). Recovery/navigation panels take space
before optional diagnostics (hidden when their complete panel cannot fit),
widen only when required to fit, and wrap long
paths without discarding text. DPI geometry tests are not evidence of actual
OS scale transitions, real save outcomes, or complete #74 acceptance in the
running game. No reference workstation is needed for these UI checks.

## Waypoints

The list behind **M** holds up to 16 own waypoints per world and the choice which one
the display shows. It is part of the committed world state, so F5 and the autosave
keep it together with inventory and terrain.

A world with waypoints is saved as `WYUGAME4`. Its `WYUVOL06` section holds the
waypoints and, behind them, the unchanged `WYUVOL03`, `WYUVOL04` or `WYUVOL05` section.
A full list adds at most 1,568 bytes, which fits beside a craft and 32 loose bodies.
Without waypoints the writer keeps the earlier encoding byte for byte, and older saves
load with an empty list. Older clients reject `WYUGAME4` as unsupported and leave the
files unchanged.

## Power supply

The state holds up to 48 devices and 96 cables. A device belongs to the construction
block with the same ID, so its place and size stay in the construction section.

A world with devices is saved as `WYUGAME5`. Its `WYUVOL07` section has a 12-byte header
with the length of the power section, then that section, and behind it the unchanged
section that the same world has without power, `WYUVOL03` to `WYUVOL06`.

The power section holds a version, both counts and the revision in 12 bytes. Each device
takes 12 bytes for ID, energy, kind, input and output. Each cable takes two bytes, the
positions of its ends in the device list. A full supply adds 792 bytes. A device without
its block, a device block without its device, an unordered or repeated entry and any value
outside the rules reject the save.
The writer refuses such a state too.

Without devices the writer keeps the earlier encoding byte for byte, and older saves load
with an empty supply. Older clients reject `WYUGAME5` as unsupported and leave the files
unchanged.

A supply with a workbench writes version 2 of the power section. The last byte of a device,
which is zero for every other kind, holds the recipe of the workbench. Its input and output
count the unfinished and the finished pieces. Sizes stay the same. A supply without a workbench
keeps version 1 byte for byte. Older clients reject the block type 9 and version 2 as
unsupported and leave the files unchanged. This client does the same with an unknown recipe.

A supply with a heater writes version 3, with or without a workbench. The energy of the device
is its heat, and the input is 1 while it is switched off. Sizes stay the same. A supply without
a heater keeps version 1 or 2 byte for byte. Older clients reject the block type 10 and version 3
as unsupported and leave the files unchanged. Rooms are not saved.

A supply with a wall lamp or a floor lamp writes version 4. The input is 1 while the lamp is switched
off, and its energy is always zero. Sizes stay the same. A supply without a lamp keeps its earlier
version byte for byte. Older clients reject the block types 12 and 13 and version 4 as unsupported and
leave the files unchanged. The light is not saved, because it follows from the supply.

The scanner module is item 10 and recipe 2, and stands in equipment slot 4. It uses the existing
records, so a world without it is saved byte for byte as before. Older clients reject both
numbers as unsupported and leave the files unchanged.

The dig module is item 11 and recipe 3, and stands in equipment slot 5, under the same rules. Older
clients allow five worn pieces. A sixth piece would need a weapon, which the game does not give out
yet. They would then reject the save as damaged instead of unsupported.

## Shapes of blocks, devices and the bed

Every device and the bed have their own shape instead of a tinted box. A shape fills its collision box and never leaves it,
so collisions, placement and saves stay as they are. The ghost of a placement is still that box. A shape follows from the
size of the box, so both ends look the same to the game: turning a bed by half a turn does not move its pillow. Devices
stand upright unless their box lies on its side. Coils and embers do not glow, because no shape shows whether a device runs.

Stone blocks are gray like rocks, differ a little by block ID and show their joints up to 10 to 13 m. A joint is a dark rim in
the side itself, so a wall has no gaps. A block has 60 triangles there and 12 farther away. A device has 72 to 288 up to 24 to
30 m and 60 to 192 farther away.

In the cave worlds sun and lamp light blocks and devices by the direction of each triangle, like the rock. Their colors are
scaled to 45 % there, because the rock is dark and its light strong. A stone block is then 0.68 to 1.06 times as bright as the rock in the same light.
In other worlds they get the ambient light alone. With `WYU_WP15=off` the
colors stay as they are. `--action-feedback-contract-proof` checks the boxes, the triangles, that no two sides of a device overlap in one
plane, that walls are tight and the brightness in caves.

## Health, death and the last bundle

A player who is hurt, who chose a bed, or whose last bundle still lies somewhere, is saved as `WYUGAME6`. Its
`WYUVOL08` section has a 12-byte header and 16 bytes: version, health, body warmth, seconds
until recovery, steps of the running second and the ID of the bundle. With a chosen bed the section
has version 2 and 20 bytes, and the block ID of the bed stands at its end. Without one it stays
version 1 byte for byte. Behind it stands the
unchanged section that the same world has without it, `WYUVOL03` to `WYUVOL07`. Values outside
the rules, a bundle that is not in the inventory section, and a bed that is not among the blocks,
reject the save.

A healthy player without a bundle and a bed adds nothing: the writer keeps the earlier encoding byte for
byte, and older saves load with full health. Older clients reject `WYUGAME6`, version 2
and the block type 11 of the bed, and leave the files unchanged.

A death is one change of the world state: health 0, the bundle with everything carried and worn,
and the last step of the fall. A save holds all of it or nothing. Health stays 0 until the player
stands at the bed or at the start again. A game that ends in between finishes the way back on **Continue** and
never drops anything a second time. The bundle uses the space that the inventory section
always keeps free for it. If there is no level spot in sight within 2 m of the place of death, it takes
the place of the body and sinks up to 2 m onto the ground or onto blocks, so a narrow pit holds it as
well. In the air or in deep water it lies where the player last stood. If there is no ground
either, the player keeps everything.

The bed that was placed or used last is the place to return to. The player wakes on it or beside it,
never behind a wall of blocks. If the bed is dismantled, if blocks, terrain or water fill every place, or if its
terrain does not load in three attempts, the way leads to the start. Dismantling the chosen bed does
not choose an earlier one.

The start can be dug away or built over. The player then stands at the nearest free place within
8 m to the side and 12 m up or down. If there is none, the player recovers where the fall ended.
A free place can lie in a closed room while the tool is in the bundle, so blocks and devices are
dismantled without the tool. Building and cables still need it.
A recovered read-only world costs no health.

## Stone

Digging gives one stone for each terrain point that is no longer solid, and filling costs one
stone for each point that becomes solid. Both are part of the publication that changes the
terrain. Stone only fills the bag up to the normal load, and what does not fit is lost. A fill
without enough stone changes nothing and names the missing amount. A fill that would bury a
block, a device, a chest or a bundle is refused as well. These rules also apply to
existing worlds. Scripted runs change terrain without stone.

Stone is item 9 and stone blocks are the block types 7 and 8 in the existing records, so there
is no new save version. A world without stone is saved byte for byte as before. Older clients
reject the new numbers as unsupported and leave the files unchanged. Cubes and long blocks of
earlier saves keep the types 1 and 2 and return ore when they are removed.
