# Wrecks

New Summit Sea worlds contain crashed capsules and debris fields with their craters. The mountains do not matter: smooth
and high ones have about as many, because a crash only lies on ground that is nearly level. Far Horizon has none, because its
generator cannot change the ground. Cave worlds and every world that was created before this feature have none either.

## Rules

- `WreckCrash` picks the crashes from the world seed, about 120 on the whole planet. One crash gives the direction,
  speed and size of an impact. Crater, trail, parts, burned ground and broken trees all follow from it. Water, steep
  ground, the first landing place and everything near it stay free, and outposts keep away from crashes.
- The crater and its trail are shapes of the terrain generator. Mesh, collision, digging and the distant ground
  therefore agree. They move control points only, so they cost no time in a brick.
- `WreckPlanner` spreads the parts. Heavy ones stay at the crater, light ones fly farther ahead, some lie on the trail.
  Every part is partly in the ground, and no two are inside each other. Parts have a free position, not the grid of an
  outpost.
- `ReferencePlanet.Scorch` says how much fire reached a place. The ground is darker there, trees and stones stay away
  from the middle and from every part, and plants around it are smaller, because they are younger.
- Wrecks have no names and no text that decides a story.

A player can walk against a wreck, search its crates and take its parts apart, as in an outpost.

## Saves

The craters are part of the generated ground, so the checkpoint has another generator version and recipe digest than a
world without wrecks. The manifest `WYUVOL07` has the version of `WreckPlanner` behind the one of `OutpostPlanner`.
Older manifests open as before and never get wrecks. Changed wrecks share the list of changes with outposts. Their
numbers start above all outpost numbers.

The digest covers every bit of a crater, but the last bits of a sine differ between processors. `WreckCrash.Shapes`
therefore rounds everything to 1/1024 m, so a world opens on every computer.

A crash, crater or plan must never change under its version. `CrashesStayTheSameUnderTheirVersion` notices it. A change
needs a new `WreckPlanner.Version`, and worlds of the old version need the old rules or a conversion.

## Limits

- Outposts and wrecks share 640 bytes for changes. That is enough for about 50 of them. Then a part stays where it is, and
  the game says so.
- At most 72 parts for one wreck. Wrecks are about 1.3 km apart, and the closest two in 20 worlds 988 m.
- A stream of props has at most 64 models. Wrecks add eight, which left no room in worlds with distant plants. Ghosts of
  blocks that are turns of each other therefore share one model.

## Checks

```
dotnet run -c Release --project tests/WorldsYetUnseen.Gameplay.Tests -- --wrecks-only
WorldsYetUnseen.Client --action-feedback-contract-proof
WorldsYetUnseen.Client --world-catalogue-proof      # Windows only
```
