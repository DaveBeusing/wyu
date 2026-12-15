# World cloud weather preview

Use the verified Release client with the existing Far Horizon preview and its additional cloud opt-in:

```powershell
WorldsYetUnseen.Client.exe --volume-aurora-contract-proof
WorldsYetUnseen.Client.exe --volume-aurora --preview-clouds --sky-view
WorldsYetUnseen.Client.exe --volume-aurora --preview-clouds --preview-cloud-shape-only --sky-view
WorldsYetUnseen.Client.exe --volume-aurora --preview-clouds --preview-night --preview-activity 1 --sky-view
```

Cloud illumination uses four bounded light samples. Full light density is the default; `--preview-cloud-shape-only` selects the measured coarse light-density option and requires `--preview-clouds`. View density retains both noise octaves.

The existing world selector, save namespaces, ordinary controls and explicit `--preview-certified-walking` policy still apply. `--free-test-world` selects the existing separate test-world namespace. The cloud option is startup-only and is not saved. Omitting it preserves the Aurora-only preview. See [the world preview guide](volume-aurora-preview.md) for movement, flight, Save/Continue and presentation-time controls.

The recipe uses the saved world seed and exact tick/fraction, existing regional cloudiness and biome blend. Cumulus, stratus, cirrus and cumulonimbus weights morph one bounded procedural field; this is a visual recipe rather than a climate simulation. Layer bases are authored at2%,2.8%,4% and2% of planet radius, with formation-dependent thickness and feature size. Coverage approaches exact zero smoothly for clear weather. An exact integer-tick phase reduction supplies bounded periodic advection independently of the weather weights and large floating-point clocks. Presentation lighting uses the same canonical sun direction as the existing sky; changing a lighting preview does not replace saved weather time.

The existing renderer admits clouds only on actual clear-depth pixels in certified sky tiles, with the eye and all admitted opaque geometry below the requested layer. Terrain, objects and uncertified pixels retain their original color/depth. Streaming, edits, nearby actors, unsupported camera domains and resource failures can select the complete legacy frame. The observed status reports certification or fallback; requesting clouds does not certify their rendering. The fixed fine-brick window can certify only part of the view.

Below-layer sky clouds share one bounded atmosphere/cloud/Aurora integration and tone map. Foreground terrain-relative fog, clouds around an inside-layer or above-layer camera, general surface-to-orbit continuity, terrain cloud shadows and multiple scattering remain outside this preview. Existing distance fog retains its original path. This opt-in does not establish art quality, installed lifecycle, combined performance budgets or default activation.

The consumer requires the regular verified Groundwork package that includes world-cloud admission and formation/advection inputs. Builds must use the repository's exact package lock and verified feed; a source overlay is not a substitute. The old491726 common walking/Aurora reference retains its separate identity and evidence.
