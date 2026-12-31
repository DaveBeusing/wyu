# Wading, swimming and diving

`ReferenceSwimming` holds the rules for a player in water. No published world has water yet. The rules know no renderer and no terrain: they take the depth of the feet below the surface and give the pace and the vertical speed of one fixed step. The host passes that speed to `TryPlanMovementInWater` of the engine, which checks the terrain.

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

## Not included

- The game does not use the rules yet. That needs the new world with a sea level and an engine package with the water step.
- Nothing lifts a player over an edge above the water. A steep cliff has to be swum around.
- Waves do not move the player. Dug holes below the sea level stay dry.
- `BreathState` is not part of a save yet.
