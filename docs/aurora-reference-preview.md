# Packaged Aurora fixed-reference preview

The WYU executable consumes its exact verified Groundwork package for the finite Aurora field, catalogue stars and shared scene-linear optical composition. This mode builds one complete fixed spherical planet and one opaque foreground column. It does not open a saved world, publish terrain, mutate the game clock, advance hazards or assert coverage for a streamed Volume world.

From a verified Release build:

```powershell
WorldsYetUnseen.Client.exe --aurora-reference-contract-proof
WorldsYetUnseen.Client.exe --aurora-reference-preview --seed 42 --time 0 --activity 1 --quality 128
WorldsYetUnseen.Client.exe --aurora-reference-preview --seed 42 --tick 1008000 --quality 64 --paused
WorldsYetUnseen.Client.exe --aurora-reference-preview --seed 42 --time 0 --activity 1 --orbit --seconds 15 --warp
```

The second scheduled example starts at the beginning of warning day 28 (36,000 ticks per day). `--tick` uses the existing pure `AuroraSchedule`: nights 28/29 before day 30, nights 58/59 before day 60, and nights 88/89 before the stronger day-90 event. `--solar-altitude-sine` defaults to -1 and gates visibility only; it never changes the event phase. Scheduled input cannot be mixed with explicit `--time` or `--activity`. Explicit preview inputs own no scheduled event. Seed derivation and the 4096-second cycle use the shared WYU schedule without duplicating engine field/shader code.

Space pauses/resumes the diagnostic simulation clock; camera controls remain live. F1 selects the seeded surface view, F2 selects orbit, arrows turn, and PageUp/PageDown continuously change altitude. `[` and `]` adjust activity in explicit mode only; scheduled mode retains its prescribed activity. R restores the exact initial time/tick and activity. Escape, native close and Ctrl+C follow ordered shutdown. `--seconds 1..3600` supplies a bounded smoke duration, while omission leaves the interactive preview open. `--latitude-sine -.95.. .95` selects a fixed reference latitude; omission uses one bounded engine-field query when choosing the surface preset.

Arguments are validated before creating native resources. The actual renderer publishes `OpticalStatus`, submitted frame and draw fence; these diagnostic observations are not terrain, GPU-completion or physical-display authority. An exit without an observed signalled optical Ready frame and a native presented sequence is a failed preview smoke, even if a legacy fallback was visible. Debug Layer/DRED and cleanup counters are reported, and a native failure or incomplete release makes the process fail.

Ordinary WYU play, defaults, save slots and package provenance remain separate. The distinct [playable Volume preview](volume-aurora-preview.md) uses engine-issued current-world coverage for bounded no-hit tiles; it does not reuse this fixed-body authority. The fixed-reference flag is never passed to Volume/planet/session/replacement owners. Actual optical orbital-capture records remain unsupported until that profile is explicitly admitted. This preview does not qualify combined masked-prop/Optical composition, cloud/fog, installed lifecycle, final game-art quality or performance, and does not change #226/#214 or R09 gates.
