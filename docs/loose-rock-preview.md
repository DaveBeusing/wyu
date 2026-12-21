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
support removal before terrain restoration. It creates no renderer or game window.
`--loose-body-smoke <fixture-root> hardware|warp` is a bounded native correctness
route requiring a fresh isolated directory with a `wyu-volume-smoke.fixture` marker.

## Projected contact preview

`WYU_WP18_PROJECTED_CONTACT=1` selects the engine's unqualified projected contact for
this scene. It is off by default. Rock trajectories differ from the default path, so a
continued save can settle differently.

`scripts/Measure-LooseRocks.ps1 -OutputDirectory <new directory>` compares both paths in
five alternating pairs of the scripted route. Each run drops 32 rocks every 90 frames and
records 2,000 frames after 256 warm-up frames. Physics time covers the synchronous read
and proposal. Frame time covers host work from the tick to the submitted camera and
excludes the wait for the next tick and GPU time. The route has no recorded-playback arm
and does not evaluate the WP18 gate.

This is a functional preview, not full WP18 acceptance. The 32-body game cap does
not qualify the 128-active/1,024-sleeping workload. All p95/p99, allocation, physical
peak, streaming, protected-work, integrated-frame, installed/reference and Runtime
#214/#226 gates remain unchanged. Two-lane adoption remains NO-GO. Rock–rock and
player–rock collision, vehicles and fracture are not implemented. Ordinary game,
Aurora, Night Sky, Tree and Capture routes do not enable this Fleet implicitly.
