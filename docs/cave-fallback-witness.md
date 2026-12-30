# Cave fallback witness

Close to several surfaces the ordinary walking sweep can stop at its 256
iterations without an answer. `CaveTerrain.TryPlanMovement` then plans the same
input with `ExactSlide` within the same limits (DaveBeusing/Groundwork#329).

## Saved world

```powershell
$client = 'artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'
dotnet $client --cave-fallback-fixture D:\path\to\new-directory
dotnet $client --cave-fallback-proof D:\path\to\new-directory hardware
```

The first command needs no window. It creates an Ember Ridges world with seed
42, commits 15 backward steps from the start one by one, saves with the ordinary
save format, and continues the save once in a fresh world. The second command
opens that save in the game with its own terrain loading, renderer and
publication. `warp` selects the software adapter and is the default. It commits
31 backward steps, does not save, and exits with 0 only if the first step used
up the ordinary sweep and every step got the answer of its planner.
`CAVE_FALLBACK_REPLAY` lists the exhausted steps. Exit code 2 means that the
directory is no complete fixture. The world catalogue proof runs the CPU part,
and CI runs both commands on WARP.

The state is exact. After one standing tick, none of the next 60 backward steps
uses up the sweep. Opening the world by hand and pressing S later is therefore
no reproduction.

## Step cost

```powershell
$env:DOTNET_TieredCompilation = '0'
dotnet run --project tests/WorldsYetUnseen.Gameplay.Tests -c Release -- --measure-cave-fallback
```

This times every step of the fixed walks in `ConnectedPlanetTests`: five seeds,
nine directions, 120 steps each. A triangle count is the smallest allowance that
still answers, sampled on every sixtieth step. Result in a Linux container on 29
December 2026, a comparison only and no acceptance of the reference computer:

| Step | Count | p50 | p95 | p99 | Maximum |
| --- | ---: | ---: | ---: | ---: | ---: |
| Ordinary | 5,201 | 0.08 ms | 0.37 ms | 0.92 ms | 1.68 ms |
| Exhausted, both passes | 199 | 1.83 ms | 2.91 ms | 3.40 ms | 3.45 ms |
| Exact pass alone | 199 | 0.21 ms | 0.29 ms | 0.32 ms | 0.35 ms |

All 199 exhausted steps stopped at the iteration limit. None reached 16,000,000
triangle tests. Most of their time is the ordinary sweep that ends without an
answer. The longest run of consecutive exhausted steps was 103. The slowest step
took 21 percent of a 60 Hz tick.

### First step after a start

The first exact step of a process also compiles its code. The game therefore plans one exact step right after
a world opens and drops it, before the player walks (`ReferenceWalking.TryPrepareExactStep`). In five
alternating pairs of fresh processes (Linux container, 30 December 2026), the first exact step at the saved
position took 9.5 to 9.8 ms without this and 0.09 to 0.10 ms with it. The preparation itself took 9.7 to
11.5 ms. It moves the cost to the first tick of a session and does not remove it.

## First portable witness

The explicit Gameplay.Tests option `--cave-fallback-first-witness` runs only the
existing connected seed-42 start window and walking paths. Use the already-built,
verified `WorldsYetUnseen.Gameplay.Tests.dll` in a coordinated CPU window with
the existing owned-child deadline and retained stdout/stderr. It stops at the
first real `None` policy `BudgetExceeded`, verifies the production fallback
against direct `ExactSlide`, and writes one `CAVE_FALLBACK_FIRST_WITNESS` JSON
line. No other seed, landing route or default suite runs in this mode.

The existing production capsule, selection, 16,000,000 triangle tests and 256
iterations remain unchanged. The bounded paths reset to the confirmed start for
each of nine directions and contain at most 120 steps per direction; a missing
witness fails. The record includes roundtrip input/output state, direction and
tick, actual publication/generation/view/plan identities, selection requests,
clearance and loaded assembly hashes. Bind it to the source/package receipt.
The published root's player remains unchanged: this extracts a portable planned
state, and does not qualify committed native movement, installed execution or
the separate native acceptance gates.
