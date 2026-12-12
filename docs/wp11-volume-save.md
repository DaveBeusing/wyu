# WP11-W03 terrain edits and checkpoints

From the alpha sidebar, open **New World** to enter the planet world
selector. Select **New World** again to reserve a separate world with a seed,
or select **Continue** to open a committed world. The planet slots live in
`%LOCALAPPDATA%/WorldsYetUnseen/WP11/v2`.

- Aim at terrain 3.5–10 m away. Press **E** to remove or **Q** to add a small
  3D brush. Press **1** for basalt or **2** for ochre stone.
- **F5** saves. **F10** saves and leaves only after confirming the current save.
  **Esc** opens the session menu: Resume, Save, Save and Leave, or Leave.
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

## Action feedback

A missing target asks you to aim at visible terrain. Coverage holds ask you to
wait or aim closer; Busy work asks you to wait before making a fresh attempt.
An outdated edit requires a new aim. Invalid targeting, invalid terrain data,
a closed session and rejected publication have separate notices. A rejection
never reports an edited revision or awards ore. Success requires the matching
committed edit receipt and presented revision. Identical active notices share
one fixed-duration slot; they create neither a notification queue nor retries.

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