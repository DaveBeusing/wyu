# Playable Volume Aurora preview

Launch the verified Release executable with the explicit Far Horizon opt-in:

```powershell
WorldsYetUnseen.Client.exe --volume-aurora-contract-proof
WorldsYetUnseen.Client.exe --volume-aurora
WorldsYetUnseen.Client.exe --volume-aurora --preview-activity 1
```

To open your existing compatible world directly, replace the example GUID below
with its 32-hex-digit slot name under `%LOCALAPPDATA%/WorldsYetUnseen/WP11/v2`:

```powershell
WorldsYetUnseen.Client.exe --volume-aurora --continue 13790000000000000000000000000001 --preview-night --sky-view --preview-activity 1
```

For the existing Free Test World tools, opt in explicitly:

```powershell
WorldsYetUnseen.Client.exe --volume-aurora --free-test-world --preview-night --sky-view --preview-activity 1
```

This selects the existing test-mode controls, including F3 `spectate on`/`spectate off`,
and stores worlds separately under `%LOCALAPPDATA%/WorldsYetUnseen/TestWorlds/v2`.
The selector still admits only current Far Horizon worlds. Combine `--continue`
with `--free-test-world` only for a slot from that test-world root; the client
never searches the ordinary root, copies a save or converts it into test mode.
Omitting `--free-test-world` keeps the ordinary controls and save namespace.
All actual terrain, actor, opacity, publication and fence checks remain in force;
test mode does not certify Aurora or make unsupported flight optical profiles available.

For the explicit walking experiment, add `--preview-certified-walking` to a
`--volume-aurora` launch. It selects the engine's bounded horizontal-block policy
only for ordinary Aurora walking, including constructed static obstacles. Without
this option, walking keeps the existing policy. When that policy runs out of its
query budget, the same step is decided once by `ExactSlide` within the same limits,
so the player no longer stops with "budget exceeded" beside a slope or step. Other Aurora options never
select it. Cave walking, climbing, landing and validation retain their existing
paths. The option is startup-only and is not stored in a save.

`--preview-exact-walking` instead selects the engine's opt-in `ExactSlide` policy
(Groundwork #329): one exact time-of-impact pass per walking stage and up to four
collide-and-slide passes, within the unchanged 2M/64 query limits. A blocked step
slides along the contact instead of stopping. It cannot be combined with
`--preview-certified-walking`. The isolated `--walking-preview <root>` launcher
now uses this policy. Both are unqualified opt-in previews of using a policy for
every step; the ordinary default changes only the steps that got no answer.

This preview pins engine `a2d9428f23e9f5272cb5c226b946d785e051ade7` / package
`0.1.0-dev.49524031146.1` from the validated original regular master producer
49524031146. Published immutable prerelease483094448 uses tag
`archive-groundwork-0.1.0-dev.49524031146.1-immutable-complete`.
All fifteen original assets passed draft and published byte checks; new-package
playable acceptance remains a separate gate. The earlier
66ef package's eight retained BudgetExceeded cases remain historical observations,
not outcomes attributed to this successor. Existing preview selection and normal
defaults are unchanged. Current-world/actor, collision/edit/save-reload, installed,
visual, performance and production/default activation remain unqualified; earlier
screenshots or saved movement endpoints do not transfer to this new pin.

These unique options may appear in any order. `--continue` accepts only a nonempty
GUID in N format, never a path; it opens a save in the selected namespace without conversion or
creation. Busy, incompatible, recovery-only and non-Far-Horizon/import saves are
rejected unchanged. Without this option, the selected interactive world catalogue stays.
`--preview-night` starts with the existing F3 `time night` presentation preset;
`time live` can restore live lighting. `--sky-view` starts at the ordinary camera's
0.8-radian upward pitch without moving geometry. Neither option advances the saved
world clock, moves the player, saves, exits or bypasses normal controls.

The selector offers a new Far Horizon world or an existing current Far Horizon
save. Cave, connected, Orbit and import saves are rejected without conversion.
Ordinary launch behavior is unchanged. The activity override makes the visual
field easier to inspect; animation still uses the saved world clock. It does not
advance a warning, storm or hazard clock and does not change saved activity.

Use the existing game controls: WASD to move, E to remove terrain, Q to fill,
F1 for diagnostics, F5 to save, F6 for flight, Escape for the session menu and
F10 to save and leave. Space retains its ordinary gameplay action. The separate
fixed-reference preview's pause and camera shortcuts do not apply here.
For a dark visual inspection, open the existing F3 console and use `time night`;
`time live` restores live lighting. This presentation override does not replace
the saved clock used by Aurora or trigger scheduled world events.

The Aurora opt-in explicitly uses the existing catalogue night-sky recipe and
its full-rate background, with real nonzero star and galactic-background radiance.
A separate `WYU_NIGHT_SKY` switch is not needed for this preview. Existing explicit
celestial inputs remain unchanged. Background orientation follows presentation
time; Aurora animation and activity still follow the saved actual world clock.
This selects a supported background, not additional coverage or qualification.

The HUD distinguishes inactive emission, pending renderer observations,
certified sky tiles and Legacy sky fallback. Certification applies only to
actual submitted frames and bounded canonical no-hit tiles. Opaque terrain and
prop pixels retain their original color and depth. Streaming, edits, stale
coverage, unsupported actors, camera domains or resource admission can select
the existing sky instead; the HUD reports that outcome.

The compact profile explicitly prepares 64 fine bricks in a 128-metre window,
using the existing 32 MiB mesh, native and packing budgets. The canonical fine
coverage is conservatively inset by one lattice cell. Pixels outside the proven
finite domain retain Legacy sky; this does not promise whole-view Aurora coverage.
For ordinary walking support, the game rounds this fixed-size window to the
nearest brick-grid centre rather than the containing brick's lower corner.
The requested focus changes only which complete bricks are prepared: the actual
player, rendered eye, saved pose and CurrentFrame authority are unchanged.
The actual player keeps at least 47 lattice cells of window margin, including
negative coordinates and half-cell ties; the eight-cell support halo is retained.
Saved Aurora landings use a separate twelve-cell support selection: they prefer
that same nearest-centred brick window only when the existing engine planner
also covers the actual midpoint and both the saved player and landing-foot
halos. The returned selection keeps the original midpoint camera. If either
endpoint does not fit, the original midpoint window remains. This changes no
saved pose, landing geometry or rendered camera. Generic twelve-cell selection,
ordinary walking and flight retain their existing behavior.
This corrects a planning alignment gap, not an optical certificate: current
source/publication, near clearance, actor and raster-tile checks still decide
whether any particular view can display Aurora.
It does not invent terrain coverage from a depth clear value, nominal planet
sphere or camera far plane. It has no temporal
history and does not admit general foreground optical composition. Optical
orbital captures remain unsupported/incomplete for the existing oracle.

The portable contract proof checks option validation, schedule/preview separation,
saved-clock checkpoint roundtrip, actual compact fine selection, production
64-brick startup admission with rejection controls, separate 512-brick dynamic
lease-accounting regression, saved-landing midpoint/endpoint halos and unchanged
generic twelve-/thirty-two-cell selections, and status labels. It is
not a native gameplay, installed, visual-quality or performance qualification.
Native gameplay validation must additionally exercise camera movement, terrain
edits, save/reload and safe fallback with the exact packaged engine revision.

The same bounded `WYU_VOLUME_AURORA_ACTUAL` line reports `overlapDetails=available`
only for an available observation from its existing frame/fence snapshot. It then
records the exact instance identity, registered model, packed transform, cell and
camera coordinates, optional precise scene origin, publication/version and radius
operands using invariant round-trip numbers and fixed-width packed-rotation hex.
`overlapDetails=unavailable` omits those operands; `sceneOriginAvailable=0` omits
scene coordinates. Detail refresh follows availability, instance/model index and
publication/version changes, not every moving-camera operand. Existing reason/
model changes, the 120-advancing-observation heartbeat and the 32-line lifetime cap
remain. This is diagnostic evidence, not a collision or admission/publication receipt;
no HUD or optical guard is changed.

When the actual engine reports an available NoCertifiedRasterTiles observation,
the same sampled line also contains rasterDetails=available and 138 explicit
raster scalar fields. These preserve both nine-counter terminal partitions, including global-sphere-miss acceptance,
accepted totals, terrain/prop/final envelopes, first and final vertex/clip operands,
view/projection/clip-uniform matrices, scene origin, dimensions and normalization,
rays and screen mapping, effective-eye enclosure, support plane and near/far
intervals. Numeric values use invariant round-trip formatting; matrices name each
M11 through M44 component in row-major order. Missing payload is only
rasterDetails=unavailable, without fabricated zero matrices or counts. World and
vertex/fine coordinates are canonical metres; ClipUniform maps origin-relative
positions to clip. Near/far intervals are projection axial distances, while near
clearance is a radial distance.

Raster availability changes can refresh the existing log sample. Camera/matrix/
counter-only changes do not force per-frame output; the existing 120-advancing-
observation heartbeat and 32-event lifetime cap remain. Formatting occurs only
inside that sampled branch. This extends diagnostics, not the HUD or an optical
decision, and the fields carry no new publication or admission authority.

For this new schema/revision, offline decoders should bound a complete line at
256 tokens and 16 KiB UTF-8. At most 32 retained diagnostic lines therefore occupy
512 KiB, excluding other client output or container metadata. A normal available
raster line has 136 raster fields, the existing 13 base fields and one unavailable
overlap marker (plus its log identifier). These limits are for the new decoder;
historical decoder source, bounds, binaries and evidence remain unchanged.

The existing no-GPU contract proof checks every raster scalar, distinct first/
final counts and envelopes, all three matrix orders, invariant cultures, exact
floating-point bits including signed zero and finite extremes, missing detail and
the complete-line bounds. Its synthetic reflection fixture only constructs data
for formatting and is not a classifier, valid world or optical-admission proof.

### Retained generation-13 ExactSlide control

`--retained-exact-slide-proof <absolute-retained-R5-packet>` is a CPU-only diagnostic.
It accepts only the SHA-256-bound historical R5 result, original inspection metadata and two original checkpoint
files, reads them without replacement, and regenerates the same four frozen plans.
It runs the original nine inputs through the current public ExactSlide planner,
checks final clearance with a separate ordinary public sweep (a fresh verification allowance, not refunded to movement), and commits one real moved
draft through Core. Other contexts finish without publishing a movement.
The saved actor, geometry, collider and 2M/64 ceilings stay fixed. Static actors,
actual historical yaw/flight, current-world save adoption, performance and native
playability are not covered. The private packet is not distributed with the game;
missing, modified or reparse inputs fail closed. Historical R5 output is untouched.

The packet must be a trusted local Windows drive-letter path. UNC/device/ADS paths
and network/unknown/unrooted drives are rejected before file inspection. Ancestor
reparse checks are point-in-time checks, not protection against adversarial
namespace replacement; this diagnostic is not a new filesystem namespace owner.
