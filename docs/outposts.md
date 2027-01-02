# Abandoned outposts

New Far Horizon and Summit Sea worlds contain small abandoned stations. Cave worlds, the orbit demo and every world
that was created before this feature have none.

## Rules

- `OutpostSites` picks the places from the world seed. They are about one kilometre apart.
- `OutpostPlanner` turns one place into areas for living, power and storage, then into modules on a 25 cm grid, then
  into details. It tries at most eight plans and leaves the place empty when none fits the ground.
- `OutpostReach` walks each plan. A plan with a blocked door or a room that nobody can reach is rejected.
- The same seed and place always give the same outpost, whatever direction the player comes from.

## Age

`RuinWear` decides how an old building looks: the color of its paint, what lies on level parts, what grows on walls, what
the wind left at their feet and which plants stand in joints and along walls.

- The climate at the place picks the kind and the amount from a table with one line for each of the nine zones. A place
  between two zones mixes patches of both.
- The shape decides where. Only parts under the open sky collect much, growth climbs from the ground and prefers walls
  that face the nearer pole, and rust runs down below openings.
- Plants follow the rules of the ground cover and use its models.
- A patch belongs to one part and goes with it. Wrecks get aged paint only. Blocks of the player stay clean.
- It is a picture only. Nothing of it is in a save or in a collision, so the table may change at any time.

A building has at most 288 patches. They share two models of their own. Together with the wrecks, 63 of the 64 models of a
stream are in use in worlds with distant plants.

## Saves

`VolumeWorldSlot.CreateNew` writes the planner version into the manifest. New Summit Sea worlds also have
[wrecks](wrecks.md), which share the list of changes. A manifest without it means a world without
outposts. A save keeps only what the player took or opened, in at most 640 bytes, and names parts by their number in the
plan.

A plan must therefore never change under its version. It also depends on the block sizes and the natural ground, and
`PlansStayTheSameUnderTheirVersion` notices any change. A changed plan needs a new `OutpostPlanner.Version`. The client
reads only the current version, so a new version alone makes every world with outposts unavailable. It must come with
either the old planner, kept for the worlds of the old version, or a conversion of their saves.

## Checks

```
dotnet run -c Release --project tests/WorldsYetUnseen.Gameplay.Tests -- --outposts-only
WorldsYetUnseen.Client --action-feedback-contract-proof
WorldsYetUnseen.Client --world-catalogue-proof      # Windows only
```
