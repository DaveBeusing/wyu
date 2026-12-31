# Terrain cost

CPU cost of the terrain without a renderer. The numbers price a new landscape
against Far Horizon before it runs in the game.

```powershell
dotnet run --project tests/WorldsYetUnseen.Gameplay.Tests -c Release -- --measure-terrain far-horizon
```

One case takes about 40 seconds, `caves` about 65. Without a name all cases run.
A new world adds one entry to `Cases` in `TerrainCostMeasurement.cs` with its
source, its color function and its start. The globe has its own tool:
`OrbitGroupProbe --globe-build <client.dll> 20`.

| Case | Terrain |
| --- | --- |
| `far-horizon` | The recipe of the game |
| `high-relief` | Relief of up to 496 m instead of 96 m. It prices mountains and sea floors and is not a proposal for their shape |
| `caves` | Connected cave world |
| `sampled-only` | Far Horizon through `SampleDensity` and `SampleMaterial` alone |

## Measured on 30 December 2026

Linux container, Xeon 2.1 GHz, one worker, engine source `feb324cb`, three seeds.
A window has 64 bricks of 32 x 32 x 32 cells. Times are p50 / p95 in milliseconds.
They are diagnostic. The reference workstation was not used.

| Work | Far Horizon | High relief |
| --- | ---: | ---: |
| Window at the start | 144 / 157 | 168 / 203 |
| Window for takeoff and landing | 145 / 151 | 186 / 283 |
| Next window after 12.5 m, same bricks | 128 / 151 | 168 / 287 |
| The same, reusing published bricks | 72 / 88 | 82 / 127 |
| Next window after 12.5 m, moved bricks | 139 / 167 | 158 / 292 |
| The same, reusing published bricks | 78 / 117 | 95 / 188 |
| Distant hills, 400 m | 31 / 33 | 34 / 42 |
| Distant hills, 800 m | 64 / 67 | 71 / 87 |
| Colors of the near window | 1.6 / 1.9 | not measured |
| Globe, two workers | 26 / 28 | not measured |
| Allocated for one window | 19 MB | 24 MB |

- A brick costs 2.0 to 2.3 ms with its share of the mesh. About 45% is sampling,
  25% the mesh plan and 30% the mesh.
- One window through the public sampler alone took 1,745 ms, 12 times as much.
  One `SampleDensity` call takes about 700 ns. Far Horizon avoids most calls with
  its row sampler and its density intervals.
- With high relief no brick is proven free of surface before sampling. Far Horizon
  skips 13 to 16 of 64.
- `SampleLandform` takes about 690 ns in Far Horizon. Globe and hills call it for
  every point. They take 8 and 26 ms in the connected cave world, whose landform is cheaper.
- The renderer asks for one color per triangle corner, about 60,000 for a near
  window. One color takes about 26 ns here, including the walk over the mesh.
- The first window of a process also compiles its code and takes longer. The
  measurement leaves it out.

## Proposed budgets

For new terrain in the same container, always beside a fresh Far Horizon run.
They guide the design and are no gate. The reference workstation decides.

| Work | Budget, p50 | Reason |
| --- | ---: | --- |
| Any window | 180 ms | 1.25 times Far Horizon, about the price of high relief |
| Any window, p95 | 300 ms | Walking starts the next window about one second ahead |
| Memory allocated for one window | 24 MB | The price of high relief |
| Distant hills, 800 m | 65 ms | As today |
| Globe | 30 ms | As today |
| One color | 100 ns | At most 6 ms for a near window |

Two rules follow. A new generator needs a row sampler and density intervals,
because one window through the public sampler alone misses the one second of
walking. Climate belongs in a cheap function or a table, not in several noise
calls per vertex.

## Where time is left

- The window built ahead of a walking player samples all bricks again, although 48 to
  64 of 64 are already published. Reusing them saves 40 to 45% of the build. The engine
  does not offer that for work that survives a view change.
- A cheaper `SampleLandform` helps globe and hills at once.
- Bricks do not depend on each other. One worker builds them one after another.
