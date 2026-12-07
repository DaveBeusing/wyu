# Catalogue night-sky preview

Refs #79 and DaveBeusing/Groundwork#189. Opt-in preview; production and installed composition qualification remain open.

Launch `WorldsYetUnseen.Client.exe --night-sky-preview`. It uses a separate `NightSkyPreview` world/settings directory under local application data and the existing twilight setup. Select the Far Horizon world and look upward. It starts with the existing night-lighting presentation override; the world clock remains authoritative and saves are unaffected. Open F3 and use `time night` / `time day` / `time live`. `render sky` reports the catalogue preview; `render sky off` provides the disabled comparison. Existing supported saves need no schema change: the celestial profile is presentation-only and derives its phase from the saved reference clock.

The profile `wyu.reference-night-sky.v1` deliberately uses an Earth-reference J2000 sky on a fictional planet. It is not target-system astrometry at the colony destination. The reference celestial axes are +X at right ascension zero, +Y north and +Z at eighteen hours. A declared fictional 23-degree celestial-pole tilt and one turn per 36,000 reference ticks relate the catalogue to each preset's existing solar rotation: negative rotation about +X in Far Horizon, the existing solar-axis/phase in Orbit Demo. Both preserve star/sun angular separation over a reference day; this is not an annual astrometry model. Camera position/rebase and renderer frame rate cannot randomize it. Groundwork owns catalogue data, relative stellar magnitudes, colour and the oriented extended background; WYU owns this observer approximation and clock mapping.

Celestial radiance controls do not change terrain ambient light or global exposure. The existing daylight profile still controls lower night terrain illumination. The catalogue enters the existing atmosphere's radiance/transmittance calculation before its single sky tone map. This first preview does not implement a common HDR opaque-scene target, clouds, fog volumes or aurora. The default game sky remains unchanged without this command or `WYU_NIGHT_SKY=1`.

Run `--night-sky-contract-proof` for deterministic pause/save phase, large-tick precision, day-boundary continuity and invalid time rejection. Native images, measured costs and exact package provenance are recorded with the delivered preview.

Data attribution: HYG v4.1 by David Nash / Astronexus and contributors, adapted under CC BY-SA 4.0. Run `--night-sky-credits` to read the renderer's embedded attribution, immutable source revision and reproduction recipe. The complete licence and selected rows accompany the exact renderer package; the galactic model is separately authored, not an observational panorama.

The consumer pins Groundwork `0.1.0-dev.47927513680.1`, original successful master producer [47927513680](https://github.com/DaveBeusing/Groundwork/actions/runs/47927513680), source `75ea198d061fc08451624a16276edacf8ffdf020` ([Groundwork PR #299](https://github.com/DaveBeusing/Groundwork/pull/299)). The existing installer runtime remains 10.0.14; development-host runtime evidence is separate.

Actual interactive images, sunrise/sunset scope and limitations: [WYU validation record](validation/night-sky-preview-20261207/README.md).
