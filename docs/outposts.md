# Abandoned outposts

New Far Horizon and Summit Sea worlds contain small abandoned stations. Cave worlds, the orbit demo and every world
that was created before this feature have none.

## Rules

- `OutpostSites` picks the places from the world seed. They are about one kilometre apart.
- `OutpostPlanner` turns one place into areas for living, power and storage, then into modules on a 25 cm grid, then
  into details. It tries at most eight plans and leaves the place empty when none fits the ground.
- `OutpostReach` walks each plan. A plan with a blocked door or a room that nobody can reach is rejected.
- The same seed and place always give the same outpost, whatever direction the player comes from.

## Saves

`VolumeWorldSlot.CreateNew` writes the planner version into the manifest. A manifest without it means a world without
outposts. `OutpostPlanner.Version` must change when a rule changes the result for an existing seed; a save keeps only
what the player took or opened, in at most 640 bytes.

## Checks

```
dotnet run -c Release --project tests/WorldsYetUnseen.Gameplay.Tests -- --outposts-only
WorldsYetUnseen.Client --action-feedback-contract-proof
WorldsYetUnseen.Client --world-catalogue-proof      # Windows only
```
