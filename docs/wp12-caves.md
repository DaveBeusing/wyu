# WP12-W01 · Ember Caves

From the alpha launcher, open **New World**, then press **Up** to select **New Cave World**. The route uses seed 42 and begins at a collision-checked natural entrance. Walk down the ramp with **W** and use mouse look and the centered reticle. Rock and ore use distinct cues along the route. The HUD identifies the aimed material and shows the ore inventory. Press **F** to scan the loaded terrain within 5 m of your feet. The scanner names the nearest ore with distance, direction and height, and the number of ore cells in range. Mined ore and terrain that you filled in do not count. If a part of the range is still loading, it asks you to scan again. In Far Horizon it names the rock you aim at, because that world has no ore. More than 64 m from the start place the display shows the **home beacon** with distance and direction, up to 1,000 m. The place follows from the seed, so older saves have it as well. Use **E** to mine, **Q** to fill, **F5** to save, or **F10** to save and quit. Reopen the slot through **Continue** in the planet world selector. Press **Space** anywhere underground to climb back to the surface. Beside the mining point the climb follows the fixed exit rope. Everywhere else `CaveExit` searches an open way through the caves, including the deep shaft that a player falls into by walking straight on from the entrance. Each climbing step checks the current collision, and the climb stops if an edit or a constructed block is in the way. The search knows terrain edits in the loaded window and constructed blocks only on contact. It reads the current position alone, so it also works after Continue and needs no save data.

The game uses the V2 geology field, protected cave streaming and the atomic terrain/inventory publication from Groundwork. The V2 slot manifest and game payload keep the original WP11 planet save selection available. Ore inventory and terrain depletion come from the same finalized checkpoint. The route is a fixed seed qualification fixture.

## Light and rock colors

Above the ground a fixed sun with terrain shadows lights the cave worlds. Between 1.5 m and 4 m below the natural ground the sun fades and a head lamp takes over. In between the ambient light is stronger, so no wall gets darker there. The lamp shines from the eye in the view direction, so every wall, edge and side passage shows its shape. The view fades into darkness up to 48 m away. Openings to the sky stay bright and mark the way out. Below 16 m missing terrain at the edge of the loaded window is dark instead of sky blue.

A pit that is open to the sky keeps the daylight. One ray per tick looks from the eye in one of nine directions through the published terrain and the blocks. If at least half of them reach the sky, the light of the surface reaches down to the player. A narrow shaft gets a part of it, and a roof brings the lamp back. The change takes at least three quarters of a second. More than 16 m below the ground the lamp always takes over.

The rocks have natural colors with layers and patches: brown basalt, gray slate, dark deep basalt, rust-brown ore and black coal. Pale dust covers level rock and thins out on slopes between about 30 and 75 degrees, and ceilings are about half as bright as walls, so a passage shows where it leads. Ore and coal have no dust, so they stand out on a floor. The rocks run into each other over a few metres instead of following the one-metre lattice in steps. Ore and coal keep at least 75 % of their color, slate takes at most 35 % of theirs, and ore and coal do not mix. For this the color asks the generator for four places around each corner, so digging does not change it. Basalt next to a deposit takes only the color of the slate around it. The globe shows level ground with the same dust. Loose stones have the color of the rock around a deposit, never of ore or coal, because nobody can mine them. Dripstones are paler, because they are lime. Stones, blocks and machines follow sun and lamp with the direction of each triangle (`VolumeCamera.PropSunlight`), so they do not glow in front of a dark wall. They receive no shadows, so a stone in the shade of an entrance is still sunlit while the eye is outside. Saves and terrain do not change. `WYU_WP15=off` turns the sun and the lamp off. `--tree-cutout-material-contract-proof` checks the transition from the sun to the lamp.

## Dripstones and loose stones

Dripstones, loose stones and boulders show the size and the distance of a cave. Boulders stand along the edge of every natural entrance, so it can be found from the surface. The places follow from the seed and the published ground. Nothing is saved. A dripstone leaves at least 2.3 m of headroom. Boulders are solid, everything else is passable, so no stone closes a narrow cave. No boulder stands within 3 m of a place where the player can start. Where few places fit, the edge still gets one boulder for every 8 m cell with a fitting place. In 40 worlds at least three boulders stand within 12 m of the start area.

The debris follows the rock. Slate breaks into slabs and basalt into blocks, and both lie mostly beside walls. Plates of broken rock show through the dust of level floors. In wet places, where dripstones grow, still water stands in basins of lime, but only where the ground neither falls on a side nor rises above the water. Slabs, blocks and plates lie only where the ground carries all of them, smaller ones where it is uneven. Ore and coal stay free of these forms, so they are as easy to find as before. These forms stay below 0.45 m and are passable. Boulders, dripstones and stalagmites keep the places they had before these forms existed.

Ground that a player dug or filled stays empty, and stones keep 4 m distance to every block. A new block hides the stones around it, and a removed block brings them back.

With the setting *Stone and bark* they show a rock texture, see [stone and bark](wp16-props.md#stone-and-bark). Shape, colors and triangle counts stay the same.

The stones use the prop stream of the buildings. The terrain mesh does not change, so a cave window builds as fast as before. Measured in a Linux container (Xeon 2.1 GHz, Ember Caves, seed 42):

| Place | Terrain triangles | Stone triangles in the worst view | Stones in range |
| --- | ---: | ---: | ---: |
| Entrance | 41,490 | 11,873 | 163 |
| Side passage, 23 m deep | 147,382 | 8,876 | 160 |
| Upper shaft, 52 m deep | 88,100 | 5,532 | 51 |
| Deep caves, 76 m deep | not measured | 15,348 | 278 |

The worst view is the worst direction from any place on the ground at the widest camera angle of 100 degrees. In 53 cave windows of nine worlds (Ember Caves 42 and Ember Seams with eight seeds) it selects at most 17,426 stone triangles, 17,509 before the debris and the pools existed. Rock in front of the stones is not counted, so the game draws less.

The search for places runs on a worker and takes 19 ms per window in the median of the 53 windows, 2 ms of them for the debris and the pools, and at most 45 ms after the first one. `--walking-preview-proof` checks the shapes, the places, the headroom, the triangles in the worst view, blocks and a dug room without a renderer. `WYU_CAVE_STONES=off` turns the stones off. Frame times on the reference workstation are not measured.

## Windows qualification

- The WP12 qualification used Groundwork package `0.1.0-dev.43301223359.1`. [Immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.43301223359.1-immutable)
- On NVIDIA RTX PRO 5000 Blackwell Laptop, driver `32.0.15.9653`, the scripted player descended to 10.3 m below the reference surface. A ray from the player's eye contacted the cave roof before reaching the reference surface. Mining awarded four ore. The fresh process restored generation 1 and terrain revision 2 at the identical underground position, verified the same edit overlay, and committed a simulation tick. Committed member hashes remained unchanged.
- Debug Layer and DRED were enabled. The mining and Continue processes reported eight and two warnings respectively and zero errors, corruption, discarded messages, or live GPU child objects.
- Run `pwsh -File scripts/Test-CaveExploration.ps1` on a Windows desktop with NVIDIA and Graphics Tools after the verified consumer build. The harness uses a temporary save directory.

The exit-rope regression restores the original underground checkpoint, climbs to supported terrain outside the entrance, and preserves the committed ore inventory and edit overlay. Reference production qualification remains open. [Groundwork #89](https://github.com/DaveBeusing/Groundwork/issues/89)
