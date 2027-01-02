# Interface art

Fonts and recipe of the atlas in `src/WorldsYetUnseen.Client/Assets/Interface`. Barlow Medium and Barlow Condensed Medium
are unmodified files of The Barlow Project Authors under the SIL Open Font License 1.1 in `OFL.txt`. DM Mono Medium for the
console is an unmodified file of The DM Mono Project Authors under the same license in `OFL-DMMono.txt`. `recipe.json` names
their source. The icons and arrows are our own. Their paths are in `src/WorldsYetUnseen.Interface/Icons.cs`.

After a change of an icon or a character, write the recipe and cook the atlas with a checkout of Groundwork:

```powershell
dotnet run --project tests/WorldsYetUnseen.Interface.Tests -c Release -- --recipe scripts/InterfaceArt/recipe.json
dotnet run --project ../Groundwork/eng/InterfaceAtlasCooker -c Release -- scripts/InterfaceArt/recipe.json new-directory
```

Then replace `interface.gwui` and `manifest.json` with the new files. Keep both license files beside them. The tests fail while
recipe, atlas and code differ. Leave the line ends of `recipe.json` alone, because the manifest holds its hash.

## Preview pictures

```powershell
dotnet run --project tests/WorldsYetUnseen.Interface.Tests -c Release -- --previews new-directory
dotnet run --project tests/WorldsYetUnseen.Gameplay.Tests -c Release -- --previews new-directory
```

The first one draws every view of `ViewCatalogue`, the second one pack, workbench, waypoints, devices and building with
values of the real rules. Each view appears in the wide and the compact layout, at double size, with high contrast and as
people with protanopia, deuteranopia and tritanopia see it. Both need no graphics card and run on Windows and Linux.
