# Catalogue night-sky preview

Refs #79 and DaveBeusing/Groundwork#189. Opt-in preview; production and installed composition qualification remain open.

Launch `WorldsYetUnseen.Client.exe --night-sky-preview`. It uses a separate `NightSkyPreview` world/settings directory under local application data and the existing twilight setup. Select the Far Horizon world and look upward. It starts with the existing night-lighting presentation override; the world clock remains authoritative and saves are unaffected. Open F3 and use `time night` / `time day` / `time live`. `render sky` reports the catalogue preview; `render sky off` provides the disabled comparison. Existing supported saves need no schema change: the celestial profile is presentation-only and derives its phase from the saved reference clock.

The profile `wyu.reference-night-sky.v4` deliberately uses an Earth-reference J2000 sky on a fictional planet. It is not target-system astrometry at the colony destination. The reference celestial axes are +X at right ascension zero, +Y north and +Z at eighteen hours. A declared fictional 23-degree celestial-pole tilt and one turn per 36,000 reference ticks relate the catalogue to each preset's existing solar rotation: negative rotation about +X in Far Horizon, the existing solar-axis/phase in Orbit Demo. Both preserve star/sun angular separation over a reference day; this is not an annual astrometry model. Camera position/rebase and renderer frame rate cannot randomize it. Groundwork owns catalogue data, relative stellar magnitudes, colour and the oriented extended background; WYU owns this observer approximation and clock mapping.

Celestial radiance controls do not change terrain ambient light or global exposure. The existing daylight profile still controls lower night terrain illumination. The catalogue enters the existing atmosphere's radiance/transmittance calculation before its single sky tone map. The celestial policy adds no new HDR target or optical pipeline; current-world cloud/fog/Aurora composition retains its existing admission and depth guards. The default game sky remains unchanged without this command or `WYU_NIGHT_SKY=1`.

Run `--night-sky-contract-proof` for deterministic pause/save phase, large-tick precision, day-boundary continuity and invalid time rejection. Native images, measured costs and exact package provenance are recorded with the delivered preview.

Data attribution: HYG v4.1 by David Nash / Astronexus and contributors, adapted under CC BY-SA 4.0. Run `--night-sky-credits` to read the renderer's embedded attribution, immutable source revision and reproduction recipe. The complete licence and selected rows accompany the exact renderer package; the galactic model is separately authored, not an observational panorama.

The original catalogue delivery used Groundwork `0.1.0-dev.47927513680.1`, original successful master producer [47927513680](https://github.com/DaveBeusing/Groundwork/actions/runs/47927513680), source `75ea198d061fc08451624a16276edacf8ffdf020` ([Groundwork PR #299](https://github.com/DaveBeusing/Groundwork/pull/299)). The existing installer runtime remains 10.0.14; development-host runtime evidence is separate.

Actual interactive images, sunrise/sunset scope and limitations: [WYU validation record](validation/night-sky-preview-20261207/README.md).

## Detailed Milky Way

Profile v3 selected the engine's `BrightStarsJ2000V2` sky (Groundwork #431): star clouds, dust lanes, nebulae, the Magellanic Clouds, more faint stars and a glare around bright stars. Constellations keep their real positions. The aurora preview uses the same sky.

Set `WYU_NIGHT_SKY_CATALOGUE=1` before the start to see the sky before profile v3 for a comparison. The sky was tuned for the default scene color output; `WYU_SCENE_COLOR=0` shows it darker. On the reference laptop it adds about 0.2 ms GPU time on the surface ([measurement](scene-color-preview.md#hardware-comparison-of-sky-and-effects-26-december-2026)). In the owner review of 26 December 2026 it was better than the previous sky. The images above show the previous sky.

Profile v4 selects `BrightStarsJ2000V3` (Groundwork #484). It adds 26 nebulae and galaxies at their real positions. Set `WYU_NIGHT_SKY_CATALOGUE=2` before the start to see the sky without them. On the reference laptop at 1920x1080, at night on the surface and without clouds, the sky pass takes 0.395 ms (median) instead of 0.385 ms. This is one run with and two runs without the nebulae. The owner selected this sky on 30 December 2026.

`scripts/Measure-SceneColor.ps1 -NightSky` measures the GPU cost: alternating pairs of the sky before profile v3 (off) and the current sky (on), at night with scene color output. The surface camera looks at the galactic band 25 degrees above the horizon. Add `-Effects` for clouds, aurora and ground fog in both arms.


## Continuous twilight visibility

The presentation policy uses Groundwork `CelestialTwilight.Astronomical` on
fresh full-night radiances: both catalogue stars and the galactic background fade
from zero at solar elevation -6 degrees to full radiance at -18 degrees. Their
relative brightness and existing J2000 orientation remain unchanged. The actual
canonical eye and presented sun determine elevation; camera roll, rebase origin
and scene exposure do not. Ambient/terrain lighting and save formats are unchanged.
The Aurora catalogue fallback uses the same factory and preserves an existing
profile, so visibility is not multiplied twice. Invalid elevations emit no
celestial radiance. Nebula content and cave/installed/performance acceptance
remain separate; this policy adds no catalogue, shader or optical resources.

This source requires an exact verified package containing Groundwork #392.
Source-only preparation is not package compatibility or rendered acceptance.
