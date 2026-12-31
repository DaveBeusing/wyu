# WP17 V3 workstation route

> New World now opens **Ember Seams** (generator V4, profile 4 in the `WYUVOL05` manifest). It has the ground of Ember Ridges, so everything below also describes its relief. Coal replaces about a twentieth of its slate. Saved worlds keep their own generator.

Select New V3 World in Planet worlds to open Ember Ridges, seed 42. Its WYUVOL03 manifest dispatches to the connected geology recipe. The existing V1 and Ember Caves V2 selections retain their own manifests and recipes. F6 checks the current published terrain for an exterior launch surface. The first contact from exterior air must be at the feet, face outward, and have clearance for the player capsule. Underground or unresolved coverage blocks takeoff. The slope under the player does not, because the craft starts from its own level pad within five metres, which is checked separately. A blocked takeoff names the reason and the next step. V3 saves the cave inventory, depletion, terrain edits and player pose. It does not store the separate V1 craft-touchdown receipt.

WYU pins all ten packages to 0.1.0-dev.44118138137.1 from Groundwork master 0d77be0c5da2b9f3ff075a916ead7fa73ac3593f. [Immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.44118138137.1-immutable-complete)

Run scripts/Test-ConnectedRelief.ps1 after a verified Windows Release build. The two-process route rejects takeoff under the cave roof and qualifies takeoff after the climb. It compares radial heights in the published near collision mesh and the actual orbital render mesh at three matching directions. The near fixture publishes unedited terrain away from the cave route. The tolerance is 0.12 m at each point.

| Feature | Near mesh | Orbit mesh | Absolute difference |
| --- | ---: | ---: | ---: |
| Ridge | +1.9950 m | +2.0001 m | 0.0051 m |
| Main valley | -1.4816 m | -1.5001 m | 0.0185 m |
| Tributary | -0.9901 m | -0.9961 m | 0.0060 m |

On NVIDIA RTX PRO 5000 Blackwell Generation Laptop GPU (driver 32.0.15.9653), the route descended and mined four ore, then reopened revision 2 with matching player pose and overlay digest in a fresh process. It climbed to supported surface, completed the orbital route and returned to the rebuilt near terrain. The edit revision and inventory survived landing at tick 20755. Debug Layer and DRED were enabled, and final shutdown reported zero errors, corruption or live native child objects.

Visual comparison of fixed ground/orbit transects and the reference-class performance gates remain open. WP15 default activation and Groundwork #89 remain open.

The [reference measurement policy](reference-measurement-policy.md) governs
current merge, preview and production decisions. The published-route and
save-compatibility checks still apply to the relevant candidate.


## Cave mouth

The ramp ends at the same place in every seed, but the connected relief raises the ground there by up to 2 m. From about 1.5 m on, a ridge closes the mouth: 47 of 1,000 surveyed seeds (4.7 %) had no way in for a walking player. `CavePlanet.IsMouthOpen` finds them by looking for one column of air from the ramp to the sky, which agreed with the walk in every surveyed seed.

A new world without a typed seed draws again until its mouth is open. A typed seed and a saved world keep their terrain. If their mouth is closed, the display shows the distance to the thinnest rock over the ramp and the key to dig there. It reads the published terrain, so the usual text returns once the hole reaches the ramp. Until the mouth is loaded for the first time, for example after Continue far away, only the distance is shown. `CaveMouthTests` in `--connected-only` walks through open mouths, dug holes and drawn seeds.

## Remaining R7 route controls

`Test-ConnectedRelief.ps1 -Seed 42` runs the existing mining/underground
Continue and orbit-return route, saves generation 2 after the committed return to the avatar surface position,
then starts
a third process to Continue that landed checkpoint. The saved and restored
witnesses must match seed/recipe, revision, ore, overlay/game digests, position,
125 published density samples and three material-bearing collision contacts.
Committed members are held under read leases denying write/delete during the
final Continue, and their before/after hashes must match. This covers the avatar
checkpoint; V3 still has no separate persisted craft-touchdown receipt.
The existing script also accepts the frozen seeds `20261111` and
`18446744073709551615`; each invocation owns a fresh isolated fixture.
The fixed entrance/exit route is deliberately retained: a failing seed remains
a failing route and does not change terrain, walking or collision limits.
Players are not bound to it: **Space** searches a way to the surface from any place
in the cave. `--connected-only` in the gameplay tests walks into the deep shaft
and climbs back out for V2 and three V3 seeds.

These are executable acceptance controls, not evidence that every seed or an
installed candidate passed. Use a coordinated exclusive native window and the
existing owned-child custody/deadlines. Keep exact source, package and installer
identities with raw results. Full WP12 portal/sealed-chamber, visual transects
and the original V2/V3 CPU/GPU/memory performance gates remain separate.


### Registered installed route

The same runner can launch a registered reference apphost directly:

```powershell
./scripts/Test-ConnectedRelief.ps1 -InstalledExecutable <absolute-client-exe> `
    -InstallerManifest <absolute-installer-manifest> `
    -ExpectedInstallerManifestSha256 <verified-sha256> -Seed 42
```

This mode reuses `Read-NativeOrbitInstalledProvenance.ps1` without changing its
manifest, registration, source/version or complete-payload checks. It holds the
existing `NativeOrbitPayloadLease` over all three client processes and final
inventory validation. The fixture stays outside the installation. Failure never
falls back to `dotnet` or an unverified source build. The default source-DLL mode
is unchanged.

Installed GUI apphosts are started with explicit redirected stdout/stderr and
waited through `Process.ExitCode`, independent of PowerShell's `LASTEXITCODE`.
Each phase retains its raw `.native.stdout` and `.native.stderr` beside the route
logs, decoding headless Windows output with the configured OEM codepage and
retaining file BOM detection. No system codepage is changed. The existing
8 MiB stdout/1 MiB stderr bounds remain. Nonzero exit, stderr,
unsettled pipes or cleanup errors fail the route. Run this script within the
existing owned seed job: its 210-second deadline still bounds all three phases,
and the original 180-second client cancellation is unchanged.

Use a new exclusive window with the exact installed cohort; this interface does
not assert that a candidate passed. Registration/payload binding is not an
installer-lifecycle result or an observation of loaded module paths or runtime.
The original performance, visual and WP12 acceptance gates remain in force.
