# Worlds Yet Unseen

**Explore. Survive. Build your way from an unknown world to the stars.**

A first-person planetary survival and exploration game by **undefined behavior Studios**.

![Status](https://img.shields.io/badge/Status-Alpha-orange)
![Mode](https://img.shields.io/badge/Mode-Singleplayer-blue)
![C# 14](https://img.shields.io/badge/C%23-14-512BD4)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Windows](https://img.shields.io/badge/Windows-11%20x64-0078D4)
[![Groundwork Engine](https://img.shields.io/badge/Engine-Groundwork-0078D4)](https://github.com/DaveBeusing/Groundwork)
[![Windows CI](https://github.com/DaveBeusing/wyu/actions/workflows/verified-groundwork-consumer.yml/badge.svg?branch=master)](https://github.com/DaveBeusing/wyu/actions/workflows/verified-groundwork-consumer.yml)

[Vision](#vision) · [Current gameplay](#current-gameplay) · [Getting started](#getting-started) · [Controls](#controls) · [Architecture](#architecture) · [Documentation](#documentation) · [Development status](#development-status)

> [!NOTE]
> WYU is an actively developed Windows single-player alpha, not a finished survival game. Some features are isolated prototypes or unqualified previews. Implementation and acceptance evidence are tracked separately from the design vision.

## Vision

Humanity reaches beyond its home system to establish new worlds. A colonial expedition fails during its arrival, leaving the player stranded on an unfamiliar planet.

Survival begins with exploration and limited resources. The long-term journey is to establish a foothold, develop technology, build increasingly capable structures and spacecraft, and venture beyond the surface.

The design centers on:

- Procedural planetary exploration and editable terrain.
- Survival, resource gathering, research and technological progression.
- Modular construction, energy networks and physically grounded spacecraft.
- Environmental hazards, discoveries and a gradual unfolding of the world's history.
- Travel between the surface, orbit and other celestial destinations.

These are design goals, not a list of completed features. See the [world vision and gameplay canon](docs/World_Vision_Consolidated.md), [energy systems](docs/Energy_Systems.md) and [planetary physics](docs/Planetary_Physics.md).

## Current gameplay

| Area | Integrated alpha scope |
| --- | --- |
| Exploration | First-person movement, seeded planet worlds, local gravity and streamed volumetric terrain |
| Resources | Stone and ore gathering, inventory and equipment foundations |
| Construction | Block placement and dismantling, paid with stone from the ground or with ore for devices, on a 25 cm grid |
| Mission | Assemble and activate a rescue beacon in the guided test mission |
| Flight | Bounded automatic takeoff, orbit and return route, with launch-site safety checks |
| Environment | Caves, connected relief, biomes, vegetation, day/night, fog and atmosphere in supported profiles |
| Persistence | Save/Continue, terrain edits, inventory and construction checkpoints, interrupted-save recovery |
| Diagnostics | In-game statistics, console, streaming inspection, presentation presets and profiling |

The opt-in [modular craft pilot](docs/issue-112-modular-craft.md) adds manual thrust and rotational control of a prescribed six-module craft. It is not a general vehicle editor or production flight system.

## Getting started

### Run the alpha

Install an available, verified WYU Alpha offline setup and launch **Worlds Yet Unseen** from the Windows Start menu, or run the built client without arguments. The repository provides build and installer tooling; this README does not promise a publicly distributed installer.

| Entry point | Experience |
| --- | --- |
| **Start test mission** | Gather stone, assemble and activate the rescue beacon, then fly to orbit and return. Continue restores a supported checkpoint. |
| **New World** | Open the standard seeded planet world selector. |
| **Free Test World** | Explore a seeded test world or isolated rescue mission; test saves remain separate from normal saves. |

Supported test profiles include Ember Seams, Ember Ridges, Ember Caves and Far Horizon. Far Horizon includes biome-dependent vegetation, sky, fog and time controls; Ember profiles offer ore through the setup menu. See [planet exploration](docs/wp11-exploration.md) and [reference planet](docs/wp11-reference-planet.md).

### Local settings recovery

Local `settings.json` accepts at most **64 KiB of UTF-8 bytes**, including whitespace,
and JSON depth **16**. Reads stop after one overflow-detection byte before parsing;
short reads and a growing file cannot bypass the bound. An invalid value costs only
its own setting, or all keys when it is a key. Oversized, incompatible or unreadable
files use safe defaults. Both show a recovery notice.
Loading never changes the original file.

Saving flushes a same-directory temporary file and atomically replaces an existing
settings file. A rejected displaced original remains as
`settings-rejected-<unique-id>.json` in the same directory; compatible backups are
removed after a bounded validation read. Keep these originals for manual recovery.
No rejected file is copied or parsed beyond the byte limit. A failed replacement
preserves the prior file. If another process creates a previously missing settings
file, saving fails safely instead of overwriting it.

### Build from source

Requirements:

- Windows 11 x64 and a compatible Direct3D 12 hardware adapter
- .NET 10 SDK, Git, PowerShell 7 and GitHub CLI
- The exact verified Groundwork archive required by the current consumer
- Inno Setup for offline installer builds

```powershell
git clone https://github.com/DaveBeusing/wyu.git
cd wyu
```

Follow the [build and verification guide](docs/build-bootstrap.md) for the current archive, expected manifest SHA-256, source commit, package version and executable verification commands. Do not substitute arbitrary engine packages or source-overlay DLLs.

After a successful verified Release build, launch the standard alpha from the repository root:

```powershell
dotnet ./artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll
```

The verified consumer workflow checks package provenance, stages an external feed, restores locked dependencies, builds Release and performs scoped smoke checks. The installer tooling creates a self-contained Windows x64 setup with the bundled runtime; the build guide also documents repair and uninstall verification.

### Preview installations

The **Twilight Preview (Unqualified)** and **Modular Craft Prototype (Unqualified)** have separate installation identities and isolated data roots. They do not replace the ordinary alpha or imply production activation.

See [Twilight build and installer instructions](docs/build-bootstrap.md#twilight-preview-installer) and [modular craft controls](docs/issue-112-modular-craft.md).

### Spatial audio preview (opt-in)

After the verified Release build, launch the isolated exploration preview with a dedicated data directory:

```powershell
dotnet ./artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --spatial-audio-preview "$env:LOCALAPPDATA/WorldsYetUnseen/SpatialAudioPreview"
```

The existing world selector creates or continues preview worlds under `worlds/v2`; persistent audio settings live under `settings` in the same root. Choose Far Horizon or Ember Caves to explore the supported sounds. This mode enables audio explicitly and retains the ordinary save format. Do not combine it with other preview switches. The rescue mission has no playback hooks. Ordinary launches keep audio off; `--preview-spatial-audio` remains available for an existing compatible route. Direct `--new-world --preview-spatial-audio` has no persistent settings directory, so use the isolated launch above for F3 level changes.
For positioned propulsion sound, launch the isolated modular craft pilot:

```powershell
dotnet ./artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --modular-test-craft --preview-spatial-audio
```

Footsteps follow committed grounded travel on published Basalt and Ochre Stone, and on every rock of the cave worlds: both basalts share one step, slate and the ore and coal inside it another; unavailable, stale or refused material queries and constructed support produce no terrain footstep. Digging, filling, placing and dismantling each sound once after the change is confirmed and visible; refused actions stay silent. Exploration includes exterior ambience and a continuous transition to cave ambience in Ember Caves and Ember Ridges, measured from the uncarved ground above the player without terrain requests. Craft propulsion follows accepted actuator activity at the committed craft position. During a flight to orbit the crew hears the main engine: a rumble through the hull that follows the thrust, and a roar that fades with the air. It is silent while the craft coasts. Sounds use original preloaded procedural PCM; the preview uses 32 voices, 48 kHz and blocks of at most 256 frames.

Use the existing **Settings** menu for master/effects/environment levels and mute. In the isolated exploration preview, **F3** opens the console: `audio status`, `audio master 70`, `audio effects 80`, `audio environment 50`, and `audio mute on` / `audio mute off`. Levels are percentages from 0 to 100. Changes persist through the existing settings store; a session without that store reports settings unavailable. The modular craft pilot does not have the exploration F3 console; its levels come from its existing settings store. Device failure keeps gameplay running and is visible in exploration `audio status`.

Actual listening, gameplay and installed qualification remain open. Pause/hold controls share the bounded audio command queue: if it is full during a long host wait, silence remains pending until the next host retry; immediate hard mute is not guaranteed.

## Controls

These are the standard keys. **Settings > Keys** changes every key of the game on foot, while building, in the lists, as a spectator and in the craft pilot. Escape, Enter and the arrow keys in menus stay fixed. **Apply** refuses a key that two actions would react to in the same place, and hints in the game show the chosen keys.

| Input | Action |
| --- | --- |
| W / A / S / D, mouse | Move and look |
| E | Interact |
| F | Scan the ground around you for ore and coal |
| H | Small or large hole, with a dig module |
| M | Set and manage your own waypoints |
| Esc | Pause menu with save, settings and controls; flight has its own menu or exit |
| Arrow keys / Enter | Navigate the rescue mission sidebar |
| F1 | Toggle diagnostics |
| F2 | Setup actions in Free Test World |
| F3 | Developer console on foot |
| F5 / F10 | Save / save and exit in Free Test World |
| F6 | Request automatic flight in a supported world, subject to safety checks |

The [developer console reference](docs/developer-console.md) documents commands for presentation settings, presets, locations, streaming, checkpoint checks and A/B profiling. The [modular craft pilot](docs/issue-112-modular-craft.md) has its own flight controls.

## Architecture

WYU uses [Groundwork Engine](https://github.com/DaveBeusing/Groundwork) as an independently versioned engine dependency.

| Component | Responsibility |
| --- | --- |
| [WorldsYetUnseen.Client](src/WorldsYetUnseen.Client) | Windows application, input, menus, world and mission selection, presentation, engine integration and save flows |
| [WorldsYetUnseen.Gameplay](src/WorldsYetUnseen.Gameplay) | Game rules, resources, inventory, construction and mission progression |
| [WorldsYetUnseen.Interface](src/WorldsYetUnseen.Interface) | Layout, colors, type and icons of the [interface design](docs/ui-design.md), without a renderer. The game does not show it yet. |
| [Gameplay tests](tests/WorldsYetUnseen.Gameplay.Tests) | Gameplay and integration-facing behavior checks |
| Groundwork Engine | Runtime, simulation, terrain, collision, physics, rendering and checkpoint mechanisms |

The [solution](WorldsYetUnseen.slnx) contains three game projects and the gameplay test project. The client consumes eleven Groundwork modules through exact NuGet versions, verified immutable archives and SDK-generated lockfiles. Gameplay rules, content, controls and UI remain in WYU; shared engine mechanisms remain in Groundwork.

See [build and package verification](docs/build-bootstrap.md) and the [engine integration tooling](scripts/README.md).

## Documentation

| Topic | Resources |
| --- | --- |
| Game design | [World vision and lore](docs/World_Vision_Consolidated.md) · [Energy](docs/Energy_Systems.md) · [Physics](docs/Planetary_Physics.md) |
| Exploration | [Procedural worlds](docs/wp11-exploration.md) · [Reference planet](docs/wp11-reference-planet.md) · [Summit Sea](docs/summit-sea.md) · [Caves](docs/wp12-caves.md) · [Connected relief](docs/wp17-connected-relief.md) · [Swimming](docs/swimming.md) |
| Gameplay systems | [Inventory recovery](docs/issue-75-save-fault-evidence.md) · [Construction](docs/issue-76-construction-evidence.md) · [Modular craft](docs/issue-112-modular-craft.md) |
| Flight and saves | [Procedural flight](docs/wp11-flight.md) · [Terrain editing and saves](docs/wp11-volume-save.md) · [Installed playtest](docs/wp11-installed-playtest.md) |
| Visual systems | [Biomes](docs/wp13-biomes.md) · [Climate zones](docs/climate-zones.md) · [Weather and fog](docs/package-e-weather.md) · [Sky](docs/package-g-sky.md) · [Sunlight](docs/wp15-sunlight.md) · [Props](docs/wp16-props.md) · [Outposts](docs/outposts.md) · [Wrecks](docs/wrecks.md) |
| Development tools | [Console and diagnostics](docs/developer-console.md) · [Build guide](docs/build-bootstrap.md) · [Engineering tooling](scripts/README.md) |
| Qualification | [Reference measurement policy](docs/reference-measurement-policy.md) · [Installed R09 measurements](docs/wp11-r09-installed.md) · [Orbital renderer qualification](docs/gpu-driven-orbit-qualification.md) · [Qualification records](docs/qualification) |

## Development status

| Scope | Recorded status |
| --- | --- |
| Windows alpha | Accepted milestone; further installer and product qualification applies |
| Volumetric exploration and flight | Workstation integration verified; reference performance qualification remains open |
| Underground geology | Installed cave route verified; sun and head lamp light the cave worlds, visual approval open |
| Biomes, fog and atmosphere | Workstation integration verified |
| Filtered ground textures | On by default where the ground shows the bundled maps; `WYU_TERRAIN_FILTERING=off` disables it; visual approval and GPU time open |
| Sunlight and shadows | On by default on Far Horizon worlds; `WYU_WP15=off` disables them |
| Sunlit and shaded sides on plants and rocks | On by default with sunlight; `WYU_PROP_SUNLIGHT=off` disables it; visual approval and GPU time open |
| Warm sunlight and blue skylight | On by default with sunlight; `WYU_SUN_COLOR=off` restores gray light; visual approval open |
| Fine structure on ground and cave walls | On by default with sunlight; `WYU_TERRAIN_GRAIN=off` disables it |
| Ribs, ledges and broken faces on rock walls | On by default with the fine structure; `WYU_TERRAIN_CLIFFS=off` disables it |
| Props and vegetation | Integrated; solid trees and rocks, fading and natural plant shapes are on by default; CPU time in the dense scene passed; GPU and streaming qualification open; textured rocks, scree and gravel remain opt-in |
| Mining, building and power | Stone and power supply checked in the game on the reference laptop; coal seams passed the game check; workbench and modules not yet |
| Saving, navigation and settings | Scanner, waypoints, key choice and full screen checked in the game on the reference laptop; copying and deleting worlds not yet |
| Night sky, clouds, aurora, ground fog, distant hills and rain with wet ground | Opt-in previews under **Settings → Sky and hills**; visual approval and GPU qualification open |
| Health, death, temperature and heater | In the game; checked by automated tests, look and play on the reference laptop not yet |
| Summit Sea: seas, lakes, mountains, climate zones and snow | Separately selected, unqualified preview; native runs with one seed passed; climate color preparation is within its CPU limit; waves stay off because they miss their GPU limit; new worlds have mountains of up to 870 m, not yet checked on the reference laptop |
| Interface inside the game picture | Opt-in with `--game-interface`; the earlier text panels stay the standard until acceptance; not yet checked in a real window |
| Abandoned outposts, thunder, wind and engine sound | In the game; checked by automated tests, not yet on the reference laptop |
| Modular craft and Twilight | Isolated, unqualified previews |
| Orbital renderer evolution | Fixed grouped CPU preview and current-world admission foundations; installed acceptance remains blocked |

Evidence applies to its recorded candidate, hardware and scope. The current engine pin does not automatically transfer prior installer or performance qualification. No production performance claim or complete GPU-driven rendering implementation is implied.

Follow the [shared Groundwork and WYU roadmap](https://github.com/DaveBeusing/Groundwork/blob/master/docs/roadmap.md), [game roadmap](docs/Roadmap.html) and [open issues](https://github.com/DaveBeusing/wyu/issues).

## Contributing

Target `master` through focused pull requests. Preserve save safety, game/engine boundaries and exact package provenance; update relevant documentation and verify affected builds and tests. See [development governance](AGENTS.md).

Groundwork has its own [Apache-2.0 license](https://github.com/DaveBeusing/Groundwork/blob/master/LICENSE). That license does not establish a license for WYU game code or assets.

### Isolated walking preview (unqualified)

Launch a separate Far Horizon world catalogue with its own worlds and settings:

```powershell
dotnet ./artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --walking-preview "D:/WYU-Preview/Walking"
```

Choose New Far Horizon World or an existing world in that preview catalogue. Settings live under `<root>/settings`; saves live under `<root>/worlds/v2`. This explicit preview selects the existing certified horizontal collision policy. Ordinary launches keep their existing defaults. Optional `--preview-spatial-audio` enables the existing audio preview; audio is off by default. F3 opens the existing read-only Inspector and console.

This launcher does not establish walking, post-flight Save/Continue, installed or performance qualification for the current package. Earlier walking evidence remains attached to its original build. It changes no physics budgets, save format or package pin.
