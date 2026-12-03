# Density intervals: installed comparison preparation

**BLOCKED — preparation only.** No installed comparison, new installer, complete installed rendering freeze, production qualification or default activation is claimed. [Groundwork #211](https://github.com/DaveBeusing/Groundwork/issues/211) is the terrain change; [WYU #42](https://github.com/DaveBeusing/wyu/issues/42) and [#67](https://github.com/DaveBeusing/wyu/issues/67) retain installed qualification.

## Exact comparison and dormant package pins

Use the same WYU source `3731f116a1353950b72af2a8cf5b7559f748c670` for both arms. [package-plan.json](package-plan.json) records producer identities, all package hashes and remaining provenance gaps.

| Arm | Groundwork source | Exact ten-module package set | Producer |
| --- | --- | --- | --- |
| Control | `4e133951e73e05cbc353727c95d53ae0663d0c28` | `0.1.0-dev.47207925270.1` | [47207925270](https://github.com/DaveBeusing/Groundwork/actions/runs/47207925270) |
| Candidate | `327c3d905746f512bf112e143cc74cfd1b319225` | `0.1.0-dev.47209062583.1` | [47209062583](https://github.com/DaveBeusing/Groundwork/actions/runs/47209062583) |

The two producers passed package integrity: ten package hashes and eight negative tamper cases per arm. Full milestone suites/WARP were skipped by these ordinary producer runs. Both exact immutable archives remain missing; expiring Actions artifacts do not replace them.

[baseline-pin.patch](baseline-pin.patch) and [candidate-pin.patch](candidate-pin.patch) are dormant, mutually exclusive patches. Each updates the project package references, normal/installer/probe lockfiles and Bootstrap pin together. Active package pins, CI provenance policy and installed defaults remain unchanged. After the archive and reference gates below pass, apply one patch per isolated arm, use the existing verified consumer/bootstrap flow and record the resulting consumer commit. Never combine package versions, repack packages or substitute local DLLs.

The existing immutable `251b617` preview archive was also downloaded: tag/source, all 13 assets, all ten original package bytes and explicit opt-in-only flags passed verification. Its archived LICENSE uses CRLF and hash `A99DA262...`; the source LF hash `B1D2870F...` is not interchangeable. This encoding distinction is included in #130's adoption work and must remain in the final provenance checks.

Rendering, D3D12 and Windows-platform source trees match across both arms and `251b6173084ce2155b9daa782904749657930fc2` (opt-in preview package `0.1.0-dev.47207145122.1`). That source equality isolates the terrain delta; it does not prove equal packaged bytes or identify this preview as the accepted X11D rendering freeze.

On **3 December 2026**, the user delegated reference selection ("was sinnvoller ist"). For #211, select the controlled `4e13395` → `327c3d9` pair above as the common current-renderer comparison, with the same WYU source/settings and the existing Direct R09 profile. This is an explicit new comparison selection under that delegation, not a transfer of historical X11D approval or production qualification. Installer and hardware identities still have to complete the installed freeze.

## Reference acceptance and prerequisites

The [owner's X11D acceptance remains recorded](https://github.com/DaveBeusing/wyu/issues/42), separately from open GPU/handoff qualification. The original approval is not unambiguously tied there to one immutable rendering/installer tuple. Do not silently substitute the latest preview or label old visual acceptance as a production performance pass.

The 30-November playable preview records engine `1ba7d064`, package `0.1.0-dev.46305595742.1` and WYU `ea05d46`; its startup correction is WYU `073abd2` with unchanged engine pin, setup SHA-256 `89F234D17E755C66B175A8FF07CA17A345461C455BF2B75F5C3B8E03B16E6A24`. Later previews are different compositions. Comparing that old renderer directly with all current modules would confound #211 with intervening renderer changes.

Before an installed qualification run, resolve and record:

1. Complete the selected installed freeze: retain the chosen source/package pair and Direct profile, add actual consumer/installer hashes, hardware/configuration and decision scope. Preserve the separate historical X11D record.
2. Both exact immutable archives, verified package/manifest/archive-record hashes and successful required consumer provenance checks. Preserve the master-only producer policy.
3. Actual self-contained Windows x64 Release installers built with SDK `10.0.403`, bundled runtime `10.0.14` and Inno Setup `6.7.3`; hash each installer and its full payload manifest independently.
4. Installed hardware evidence on the accepted i9-10850K/RTX 5070 reference, or a separately accepted documented replacement. Record current OS, driver, display, power state, settings, seed and recipe. RTX PRO 5000 diagnostics do not automatically substitute.
5. A coordinated idle measurement window and usable foreground desktop; retain every failed, interrupted and incomplete attempt. No profiler, startup hook or global driver/power adjustment is part of this comparison.

The existing [production runbook](../../dawn-twilight/reference-qualification.md) and [acceptance contract](../../dawn-twilight/final-acceptance.md) retain their separate graphics, physical-display and memory gates. No preparation result closes them.

## Predeclared R09 matrix

The shared [r09-plan.json](r09-plan.json) describes this proposed matrix; none of its planned runs is completed. Use the unchanged [Measure-WyuR09.ps1](../../../eng/Measure-WyuR09.ps1), `-Adapter hardware`, `-OrbitMeshes baseline`, and both `Normal`/`Retry` cohorts. The fixed route uses seed `42`, the V1 `wyu.reference-planet.v1` field and radius `4096 m`; `r09-plan.json` records its canonical recipe digest. Keep route, assets, resolution, presentation and feature inputs identical within each paired cell.

| Dimension | Cells |
| --- | --- |
| Composition | Stock R09; Direct Twilight `far-horizon`; Direct Twilight `orbit-combined` |
| Recovery schedule | `Overlap`; `AtHandoff` |
| Fallback profile | Natural; ForcedEarly; ForcedRecovery |

For every cell, run five alternating arm pairs: control/candidate, candidate/control, control/candidate, candidate/control, control/candidate. Each direct PowerShell script invocation uses `-Samples 5 -Cohort @('Normal','Retry')`; the runner additionally retains one warmup per cohort. This is 25 measured observations per cohort/arm/cell, plus five warmups. The full 18-cell plan is 2,160 flights including warmups. Preserve pair identity and per-cell results; do not pool compositions or recovery schedules into one pass.

Natural adds no fallback switch. ForcedEarly adds `-RequireEarlyColdFallback`. ForcedRecovery adds `-RequireRecoveryColdFallback -RequireRecoveryMeshRebuild`. Retain natural reuse rather than forcing it away in the Natural cell; confirm the requested forced misses/rebuilds actually occurred in the other cells.

Stock uses no Twilight switches. Both Twilight compositions add `-TwilightPressure -IndependentTextureCopy -PressureComposition <composition>`. Orbit Combined requires the independent native copy and its existing PBR/Boulder/shadow witnesses. A local isolated R09 diagnostic installer additionally requires `-DiagnosticR09Installer`; label that evidence diagnostic, not qualification of a delivered Twilight installer.

**Rendering-mode scope:** `-TwilightPressure` explicitly selects Direct Preview, clearing lookup flags and setting the existing Twilight/G/E inputs. This is the chosen common profile for the initial controlled comparison. It cannot silently qualify an Atlas/fused profile or transfer historical X11D acceptance. Run only after the installed freeze is complete and the runner's actual profile matches it; any later Atlas/fused comparison needs its own matched protocol. Do not inject overrides or reinterpret a Direct result as that profile's result.

Example for one future candidate/AtHandoff/ForcedRecovery/Orbit Combined invocation, **not executed**:

```powershell
# Deliberately non-executable placeholders: replace only after all prerequisites pass.
& .\eng\Measure-WyuR09.ps1 `
  -InstalledDirectory '<VERIFIED_CANDIDATE_INSTALL_DIRECTORY>' `
  -OutputDirectory '<NEW_EXTERNAL_EVIDENCE_DIRECTORY_FOR_PAIR_AND_CELL>' `
  -ManifestPath '<VERIFIED_CANDIDATE_INSTALLER_MANIFEST_JSON>' `
  -ExpectedManifestSha256 '<64_HEX_SHA256_OF_THAT_MANIFEST>' `
  -Samples 5 -Cohort @('Normal','Retry') -Adapter hardware -OrbitMeshes baseline `
  -RecoveryMode AtHandoff -TwilightPressure -IndependentTextureCopy `
  -PressureComposition orbit-combined `
  -RequireRecoveryColdFallback -RequireRecoveryMeshRebuild
```

`ExpectedManifestSha256` is the independently verified manifest digest, not the setup EXE digest. The manifest separately records `installerSha256`; verify that actual installer and every installed payload file. Use the corresponding control identities for the opposite arm. Evidence directories must be new and outside the installation.

## Preserved limits and required observations

Retain the [accepted #88 budgets](https://github.com/DaveBeusing/Groundwork/issues/88#issuecomment-6976137453) and [#89 scope/limitations](https://github.com/DaveBeusing/Groundwork/issues/89#issuecomment-6987338217): terrain CPU `302,593,600` bytes; native/upload/retirement `48 MiB` each; density/mesh/queue reservations `4/4/4`; `400` lease and `6` retirement slots; total-attempt caps Movement/FirstEdit/Recovery `3/2/3`; both handoff intervals `50 ms`. Do not modify gates to obtain a pass.

The historical [installed R09 matrix](https://github.com/DaveBeusing/Groundwork/issues/112#issuecomment-7223329247) used engine `c5424aa5`, package `0.1.0-dev.46005081696.1`, WYU `95f04bd9` and setup SHA-256 `58695704E2D141A4837524018E29E3A15209376EF13E55473FFA910A967D39C8`. Its 40 measured flights/8 warmups passed all 460 limited values within the recorded scope. It is a regression reference, not evidence for the new pair or combined Twilight qualification.

Keep worker Movement/FirstEdit/Recovery limits `1500/1550/2000 ms` and route-to-BeginTick `3000/3250/4000 ms` as applied by the existing runner. Recovery's no-flight bound applies to AtHandoff; report flight overlap, renderer switch and return handoff separately. Require matched generation/revision/collision state, reuse fingerprints, causal native copy/worker overlap, authorized receipt/consuming tick and final resource settlement.

Archive raw stdout/stderr, runner/input hashes, machine metadata, identities, observations, pressure, resource samples, GPU-owner inventories, brick/mesh inventories, timings, overlap and reuse CSVs, independent-copy records and the generated evidence ZIP. Report CPU p50/p95/p99/max, queue wait and mesh work separately per cell/path/arm/pair, with sample denominators and warmups. Report logical reserved bytes separately from sampled process/native/GPU backing; sparse checkpoint peaks are not continuous driver-backed peak proofs.

Report proven homogeneous classifications, exact-sampling fallbacks and reused bricks/meshes separately where measured. The existing installed runner does not export the new interval-proof counter: do not infer skipped geometry/brick counts from reuse or call homogeneous bricks unsampled. Requested densities remain exact; missing metrics remain unmeasured unless separately instrumented and validated.

Investigate the proposed **10% lower cold-brick CPU p95** as a hypothesis only. It is not an approved production boundary; small installed per-cell samples and portable benchmarks do not independently qualify tail performance. Preserve previous failures, incomplete physical inventories and endpoint distinctions (renderer receipt, DXGI Present, physical scanout). Full graphics qualification still uses its own paired 2,000-frame protocol and handoff counts.

## Delivery state

`package-plan.json`, `r09-plan.json`, the dormant patch pair and this runbook are reviewable preparation. Both arm consumer builds, headless/fault smokes and the ten-file dormant patches' apply checks passed; `verification-results.json` records the actual preparation checks. They do not establish installed evidence. SDK `10.0.404` is available locally, but the specified `10.0.403` is unavailable; no installer was built. Immutable control/candidate archives, completion of the selected installed freeze, verified installers and installed paired hardware evidence remain **BLOCKED**. No production pin, CI gate, launcher default or native renderer code is changed here.

## Coordination with the active preview pin

[WYU PR #130](https://github.com/DaveBeusing/wyu/pull/130) independently adopts the durable `47207145122.1` preview and changes the active package/installer provenance policy. This preparation changes none of those active files. The dormant patches are deliberately anchored to the frozen `3731f116` game source, not a promise that they apply after another pin is merged. Replay them in checkouts of that exact source for the controlled pair; before downstream adoption, reconcile #130, regenerate all six lockfiles, update its verified archive contract with actual new archive-record hashes, and renew affected consumer/installer checks. Never fill missing archive hashes with a placeholder or weaken its fail-closed checks.
