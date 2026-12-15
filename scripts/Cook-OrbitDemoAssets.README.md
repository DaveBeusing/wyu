# Standalone texture candidate cooking

`Cook-OrbitDemoAssets.cs` retains its two-directory invocation: it cooks `rock_01` and
`rocks_ground_05`. Optional `--assets bark_brown_02,pine_bark` selects one to four unique
names from those four fixed assets. Names, argument count and duplicates are validated
before any input is opened or output written; empty names, whitespace, path components
and unknown options are rejected. Input and output directories must already exist.

Each asset uses its existing `<name>_diff_1k.png`, `<name>_nor_dx_1k.png` and
`<name>_rough_1k.png` inputs. The existing 1024-to-512 semantic filter, DX normal
convention, RGBA8 recipe-v1 codec, ten mip levels, limits and roundtrip validation are
unchanged. Output filenames are `<name>_diff.gwtx`, `<name>_normal.gwtx` and
`<name>_rough.gwtx`. Each log row records the original PNG SHA256 and complete cooked
envelope asset ID (SHA256). Keep the source manifest, exact verified Rendering DLL
package/hash, executable/source hash and cook log with candidate outputs.

Use the existing project with an official verified Groundwork.Rendering assembly:

```powershell
dotnet run --project scripts/Cook-OrbitDemoAssets.csproj -c Release -p:OrbitCookerRenderingAssembly=<verified-dll> -- <input> <artifacts-output> --assets bark_brown_02,pine_bark
```

This standalone optional selection does not modify the original PowerShell producer's
immutable package guard, runtime asset manifest, package pins or material bindings.
Bark candidates remain authoring artifacts until separately selected and qualified.
