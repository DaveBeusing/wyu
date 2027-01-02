# Recorded flight

Refs #508. The client flies a fixed route from takeoff through one orbit to the landing and records it. `PlayCheck` judges one recording or compares two. Both builds fly the same steps, because the flight, the clock, the clouds and the sun depend only on the step.

```powershell
WorldsYetUnseen.Client.exe --flight-recording noon C:\Temp\flight-noon
WorldsYetUnseen.Client.exe --flight-recording noon C:\Temp\flight-noon-times timed
dotnet run --project scripts/PlayCheck -c Release -- --flight C:\Temp\report C:\Temp\flight-noon
dotnet run --project scripts/PlayCheck -c Release -- --flight C:\Temp\report-2 C:\Temp\flight-noon C:\Temp\flight-noon-before
```

| Route | Seed | Start | Light |
| --- | ---: | ---: | --- |
| `noon` | 486 | 9,000 | high sun at takeoff, landing at night |
| `evening` | 18 | 17,000 | low sun at takeoff, landing in the morning |
| `coast-morning` | 14 | 0 | Summit Sea, low morning sun at takeoff, landing 7 km away by day |
| `coast-evening` | 31 | 16,500 | Summit Sea, afternoon at takeoff, landing 8 km away by day |

All routes cross the night side in orbit. They use clouds, ground fog, tree cutouts and distant hills. Worlds are created inside the new directory, and the settings of the player are neither read nor written. The log goes to the usual log directory.

A recording needs a directory that does not exist yet, room for a window of 1920x1080 pixels and a desktop that nobody uses meanwhile. Panels stay hidden. Esc stops the flight. A recording with pictures takes about four minutes, because each of its 1,700 frames waits until it is on the screen. Its frame times are therefore not judged. A `timed` recording takes no pictures.

| File | Content |
| --- | --- |
| `frames.csv` | step, flight phase, ground or globe, height, time since the last frame, mean color of the upper, middle and lower third |
| `to-orbit-before.bmp`, `-after.bmp` | last picture of the ground renderer and first one of the globe, same step and camera |
| `to-ground-before.bmp`, `-after.bmp` | the same for the way back |
| `tick-<step>.bmp` | one small picture per second of flight |
| `flight.json` | written only after the landing |
| `error.txt` | the exception that stopped the flight. The client then ends with code 1 and shows no dialog |

## Judgement

- **Same picture**: 95 % of the outlines move by at most 2 pixels at a change, at most 5 % of them are lost, and the mean color changes by at most 2 % of white. Outlines are followed in blocks of 32 pixels up to 8 pixels far, so a larger movement counts as lost. The largest movement is reported too, because the issue asks for every outline.
- **Mean color**: at most 2 % of white between two frames, in any third of the picture. A third also shows missing ground.
- **Held picture**: no frame of a timed recording takes longer than 100 ms, the two changes included.
- **Frame times**: with an earlier timed recording, median and 95 % of each phase are at most 1.0 ms longer. The renderer presents in step with the display, so at 60 Hz the times are multiples of about 16.7 ms. This check finds missed frames, but not more GPU work that still fits into the same frame. The limit of #508 therefore also needs measured GPU times, which a recording does not contain yet.
- Small pictures of two recordings are shown where they differ most. They are judged by eye.

## Landing at another coast

`noon` and `evening` return to their pad, like every flight of a player. The two coast routes fly one full orbit and then land at another coast, on the shortest way from the pad. Only a recorded route can name such a place. The steps, the camera and the landing of a player's flight do not change.

- The ground of the landing place is loaded during the orbit. The pad there is known only then, so it may lie up to 1 m above or below the expected height. The last two metres are a slow approach in any case.
- The weather around the craft belongs to the pad until the orbit starts. During the orbit it turns evenly into that of the landing place. The weather of the places in between is not shown: it would move the whole cloud field in every picture.
- The recording ends with the touchdown. The player of its world stays at the start, and the landing is not saved.
- The marker on the globe stays at the pad.

## What a recording shows today

- The first two recordings of `coast-morning` on the reference laptop (73750878) reached the landing without an error, but fail three limits:
  - At the two changes of view 86 and 89 % of the outlines are lost (limit 5 %), and 95 % of the others move by 7.8 and 8.9 pixels (limit 2).
  - The change to the ground holds the picture for 241 ms (limit 100).
  - In orbit the color jumped by up to 28 % between two pictures (limit 2 %). The weather of the places in between had raised the clouds into the height of the craft and moved them in every picture. That weather is no longer shown, which halved the jumps to 15 % (020297e3).
  - The rest came from clouds close below. The craft flew 30 to 43 m above them and moves on by 53 m between two pictures, about half the width of a cloud. The orbit now lies at 1,000 m instead of 320 m there, and at 500 m instead of 160 m over Far Horizon. A calculation of the cloud field on the processor gives jumps of at most 1.3 % on all four routes, and 13.7 % at the old height of this route. A flight takes about a tenth longer. A new recording must confirm this.
- In the game the textured globe leaves out the detailed hills around the pad, because its meshes had no room for them. That is why most outlines are lost at a change. DaveBeusing/Groundwork#696 makes the room.
- The globe has detailed hills only around the takeoff. At another coast more outlines can move at the change to the ground than at the pad.
