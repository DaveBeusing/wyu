# Wading, swimming and diving

`ReferenceSwimming` holds the rules for a player in water. The rules know no renderer and no terrain: they take the depth of the feet below the surface and give the pace and the vertical speed of one fixed step. The host passes that speed to `TryPlanMovementInWater` of the engine, which checks the terrain.

All numbers are starting values until the owner approves them.

| Rule | Value |
| --- | --- |
| Wading | full pace down to 0.2 m, then slower in equal parts to half the pace at 1.35 m |
| Swimming | 2 m/s. The feet of a resting swimmer hang 1.35 m deep, and the eyes are 0.25 m above the water |
| Diving | 1.5 m/s up and down with input. Without input a diver rises at 0.6 m/s |
| Falls | five metres of water break every fall. Shallow water takes less speed, so the ground still hurts |
| Air | 60 s, warning in the last 15 s, full again after 5 s at the surface |
| Without air | 5 points of health per second, so 20 s from full health |
| Water temperature | yearly mean of the air at that place, from -1.8 to 30 °C, equal by day and night |
| Cold water | feels 8 °C colder than air. A player is exhausted after 50 s at 0 °C, 118 s at 5 °C and 834 s at 10 °C. From 13 °C it is comfortable |
| Coat | does not warm once half of the body depth is under water |

A player walks as long as the feet reach the ground at 1.35 m or less. So every beach that can be walked on leads out of the water without extra input.

## In the game

[Summit Sea](summit-sea.md) uses the rules. The client reads the depth from the level of the sea or the mountain lake at that place and drives the water step of the engine.

- **Keys:** the key for *Climb out* rises and the key for *Second function* dives. Both are held.
- **Air:** the sidebar shows the seconds left. Without air the diver rises, whatever the input says, and the existing survival rule costs 5 health per played second until the eyes are above water. Planning a refused step consumes neither air nor health.
- **Temperature:** body warmth reads the same climate as snow, then blends the warmed air with the yearly water temperature by immersion. A coat stops helping once half the body is submerged. The craft keeps its existing temperature rules. The display names the temperature of the water and advises to get out.
- **Heated rooms:** water closes a room like a wall, so a dug room with a flooded entrance keeps its warmth. The water in a room stays cold. A heater that stands in water uses power but warms nothing. The coat warms again as soon as its wearer is out of the water.
- **Death:** the bundle lies on the ground under water if the player dies there or up to 2 m above it. Who dies while swimming leaves it at the last place to stand, or keeps everything if that is too far away.
- **Falls:** water drag alone never counts as an impact. An actual contact with shallow ground still uses the existing fall-damage rule.
- **Holes:** the sea or a lake fills every place below its level, also a dug hole inland, because the picture shows water there.
- **Sound:** steps splash in shallow water. Below the surface there is neither wind nor rain.
- **Digging and building** work below the surface as above it.

## Not included

- Nothing lifts a player over an edge above the water. A steep cliff has to be swum around.
- Waves do not move the player.
- `BreathState` is not part of a save. A diver has full air after Continue.
