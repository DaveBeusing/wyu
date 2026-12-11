# Playable Volume Aurora preview

Launch the verified Release executable with the explicit Far Horizon opt-in:

```powershell
WorldsYetUnseen.Client.exe --volume-aurora-contract-proof
WorldsYetUnseen.Client.exe --volume-aurora
WorldsYetUnseen.Client.exe --volume-aurora --preview-activity 1
```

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
It does not invent terrain coverage from a depth clear value, nominal planet
sphere or camera far plane. It has no temporal
history and does not admit general foreground optical composition. Optical
orbital captures remain unsupported/incomplete for the existing oracle.

The portable contract proof checks option validation, schedule/preview separation,
saved-clock checkpoint roundtrip, actual compact fine selection, production
64-brick startup admission with rejection controls, separate 512-brick dynamic
lease-accounting regression and status labels. It is
not a native gameplay, installed, visual-quality or performance qualification.
Native gameplay validation must additionally exercise camera movement, terrain
edits, save/reload and safe fallback with the exact packaged engine revision.
