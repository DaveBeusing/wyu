# Scene color preview

Refs #67 and DaveBeusing/Groundwork#162. Unqualified startup preview, off by default and not saved.

The default route writes linear light to the screen without the sRGB encode, so terrain looks too dark and edges are not filtered. The preview draws the world into a linear color target. One output pass then applies the exposure, a tone curve, the sRGB encode and an edge filter. See the [engine contract](https://github.com/DaveBeusing/Groundwork/blob/master/docs/architecture/scene-color-output.md).

```powershell
$env:WYU_SCENE_COLOR = '1'
$env:WYU_SCENE_EXPOSURE = '0.8' # optional, above 0 and at most 64, default 1
WorldsYetUnseen.Client.exe --new-world
```

Use **render output** in the console to see the active setting. A change needs a restart.

- Biome, fog and material colors were tuned for the darker route and look brighter. Adjust the exposure before changing content.
- Clouds, aurora and ground fog that use optical composition are not drawn. The renderer reports its existing fallback.
- The option uses the direct sky shaders. The precomputed sky routes stay off.
- R09 receipts and native orbit captures ignore the option.

## GPU comparison

`scripts/Measure-SceneColor.ps1` alternates both routes with the same seed, camera, clock and terrain at 1920 x 1080. It records native GPU frame time for the surface, ascent and orbit views and the size of the color target. Five pairs give 2,000 samples per view and route. The result is diagnostic and has no limits.

```powershell
scripts/Measure-SceneColor.ps1 -OutputDirectory D:\evidence\scene-color -MachineLabel REFERENCE
```

The hardware comparison and the visual acceptance are NOT RUN.
