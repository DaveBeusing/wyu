# Density intervals: delivered comparison installers

**PASSED — both immutable package archives and both comparison installers are delivered. BLOCKED — installed R09 qualification is incomplete: both Far Horizon warmups fail the unchanged handoff contract.** The installed [attempt report](installed-2026-12-03/README.md) records 74 attempted flights, 72 completed (60 measured plus 12 warmups), and both failures; no production qualification or default activation is claimed. [Groundwork #211](https://github.com/DaveBeusing/Groundwork/issues/211) and [WYU #42](https://github.com/DaveBeusing/wyu/issues/42) remain open for installed evidence; [#67](https://github.com/DaveBeusing/wyu/issues/67) retains its separate composition gates.

## Exact delivered comparison

Both arms use common build/provenance scaffolding `e99605285efeec9f639637e0cc6ccb9e983fdacb` from merged [PR #130](https://github.com/DaveBeusing/wyu/pull/130). Game and R09 C# sources are unchanged from `3731f116a1353950b72af2a8cf5b7559f748c670`; retained source-equivalence evidence distinguishes that game source from the actual build commits. [package-plan.json](package-plan.json) records producer/package identities.

| Arm | Groundwork source | Exact ten-module package set | Producer |
| --- | --- | --- | --- |
| Control | `4e133951e73e05cbc353727c95d53ae0663d0c28` | `0.1.0-dev.47207925270.1` | [47207925270](https://github.com/DaveBeusing/Groundwork/actions/runs/47207925270) |
| Candidate | `327c3d905746f512bf112e143cc74cfd1b319225` | `0.1.0-dev.47209062583.1` | [47209062583](https://github.com/DaveBeusing/Groundwork/actions/runs/47209062583) |

The [control archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47207925270.1-immutable-complete) and [candidate archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47209062583.1-immutable-complete) are published prereleases with GitHub `immutable:true`. All 13 assets per arm (ten original packages, manifest, archive record and LICENSE) were independently downloaded and byte-verified. No package was rebuilt/repacked. Producer package identity/integrity, ten hashes, eight tamper cases and isolated consumers passed. Full milestone suites/WARP were skipped by these ordinary producer runs.

Actual control WYU source is `9132baf8d0dc0386f1503015fda2f924484bb11e`; candidate is `2a126abbf4aec0fc872eac585f5613d7bb7a1787`. Required consumer CI passed: [control 47216468647](https://github.com/DaveBeusing/wyu/actions/runs/47216468647), [candidate 47216479526](https://github.com/DaveBeusing/wyu/actions/runs/47216479526). [PR #132](https://github.com/DaveBeusing/wyu/pull/132) and [#133](https://github.com/DaveBeusing/wyu/pull/133) are draft comparison-source records, not alternative changes to merge into master. The main master preview pin remains `0.1.0-dev.47207145122.1` (`251b617`). Historical [baseline-pin.patch](baseline-pin.patch) and [candidate-pin.patch](candidate-pin.patch) stay dormant and anchored to `3731f116`; they are not the actual built source and must not be blindly applied to current head.

The immutable `251b617` preview archive also passed tag/source, all 13 assets, all ten original package bytes and opt-in-only flag verification. The current builder strictly verifies archived CRLF LICENSE SHA-256 `A99DA262F66CB0D3881991D9F79D690DB18F83F84D22FDE5E56EE43EEA9151BF`; source LF hash `B1D2870F...` is a distinct byte identity. No license, package or installer gate was weakened.

Rendering, D3D12 and Windows-platform source trees match across both arms and `251b6173084ce2155b9daa782904749657930fc2` (opt-in preview package `0.1.0-dev.47207145122.1`). That source equality isolates the terrain delta; it does not prove equal packaged bytes or identify this preview as the accepted X11D rendering freeze.

On **3 December 2026**, the user delegated reference selection ("was sinnvoller ist"). For #211, the controlled `4e13395` → `327c3d9` pair is the common current-renderer comparison, with identical game source/settings and the existing Direct R09 profile. This selection does not transfer historical X11D approval or production qualification. Actual installer identities are now recorded below; machine/configuration and installed preflight/settlement evidence still have to complete the installed freeze.

## Built installers and remaining prerequisites

Both self-contained Windows x64 Release Twilight Preview installers were built through the verified consumer flow with isolated SDK `10.0.403`, bundled runtime `10.0.14` and reviewed Inno Setup `6.7.3`. Each payload contains **209 files**. Fresh consumer builds and headless/fault smokes passed. Each arm also passed all 20 gameplay and five Preview integration tests, with zero failures. Both EXEs are named `WYU-Twilight-Preview-Unqualified-0.1.1-win-x64.exe`, retained in separate arm directories.

| Arm | Installer SHA-256 | Installer manifest SHA-256 |
| --- | --- | --- |
| Control | `D2CC2F8F7129B2E636ABD50BBAF9BFB7F8361D2A121DAF593EDE285B24954B7A` | `5B533BC202ECAECE75BD9217B7BABA6EC64335588B125C6E7796701C38B87672` |
| Candidate | `2D9474582CFD7E6D566189C0477F5B4EBB0D8AB0E86CD4D90A254BE3AA91DBC9` | `9FBAE3888C5D01DEB8AA9E9B0BAFF74C922E2BEA206C1130054C261200AAA362` |

Local bundles are `WYU-R09-control-9132baf.zip` (SHA-256 `3DEDF26736EE0040CD2D783C2E53DE7FD0D1CB725C954BFACE654E7F37B3731D`) and `WYU-R09-candidate-2a126ab.zip` (`B1FDF997431F909E887963107D950F05337FEDF81C62AA99CF7BAEC59DD094DB`). Full identities/local paths are in `artifacts/density-interval-installers/installer-results.json` and the retained evidence copy. [build-2026-12-03/](build-2026-12-03/) retains archive publications, both actual manifests, toolchain summary, installer results and source C# equivalence.

**Both installers were installed, their 209-file payloads verified and initial paired measurements performed; the full matrix remains incomplete.** See the [actual installed report](installed-2026-12-03/README.md). They share the normal Twilight Preview AppId. Future qualification must use a controlled clean profile and one installed arm at a time, checking the full payload after each arm change and preserving/isolating existing saves/settings. These are not side-by-side isolated AppIds.

The [owner's X11D acceptance remains recorded](https://github.com/DaveBeusing/wyu/issues/42), separately from open GPU/handoff qualification. The original approval is not unambiguously tied there to one immutable rendering/installer tuple. Do not silently substitute the latest preview or label old visual acceptance as a production performance pass.

The 30-November playable preview records engine `1ba7d064`, package `0.1.0-dev.46305595742.1` and WYU `ea05d46`; its startup correction is WYU `073abd2` with unchanged engine pin, setup SHA-256 `89F234D17E755C66B175A8FF07CA17A345461C455BF2B75F5C3B8E03B16E6A24`. Later previews are different compositions. Comparing that old renderer directly with all current modules would confound #211 with intervening renderer changes.

Before an installed qualification run, resolve and record:

1. Complete the selected installed freeze using the delivered source/package/installer identities: record actual machine/configuration, decision scope and installed preflight/settlement. Preserve the separate historical X11D record.
2. Obtain installed hardware evidence on the accepted i9-10850K/RTX 5070 reference, or a separately accepted documented replacement. Record current OS, driver, display, power state, settings, seed and recipe. RTX PRO 5000 diagnostics do not automatically substitute.
3. Coordinate an idle measurement window and usable foreground desktop; retain every failed, interrupted and incomplete attempt. No profiler, startup hook or global driver/power adjustment is part of this comparison.

The existing [production runbook](../../dawn-twilight/reference-qualification.md) and [acceptance contract](../../dawn-twilight/final-acceptance.md) retain their separate graphics, physical-display and memory gates. No preparation result closes them.

## Predeclared R09 matrix

The shared [r09-plan.json](r09-plan.json) describes this proposed matrix; its complete 18-cell protocol remains incomplete; actual partial coverage and failed attempts are recorded in the installed report. Use the unchanged [Measure-WyuR09.ps1](../../../scripts/Measure-WyuR09.ps1), `-Adapter hardware`, `-OrbitMeshes baseline`, and both `Normal`/`Retry` cohorts. The fixed route uses seed `42`, the V1 `wyu.reference-planet.v1` field and radius `4096 m`; `r09-plan.json` records its canonical recipe digest. Keep route, assets, resolution, presentation and feature inputs identical within each paired cell.

| Dimension | Cells |
| --- | --- |
| Composition | Stock R09; Direct Twilight `far-horizon`; Direct Twilight `orbit-combined` |
| Recovery schedule | `Overlap`; `AtHandoff` |
| Fallback profile | Natural; ForcedEarly; ForcedRecovery |

For every cell, run five alternating arm pairs: control/candidate, candidate/control, control/candidate, candidate/control, control/candidate. Each direct PowerShell script invocation uses `-Samples 5 -Cohort @('Normal','Retry')`; the runner additionally retains one warmup per cohort. This is 25 measured observations per cohort/arm/cell, plus five warmups. The full 18-cell plan is 2,160 flights including warmups. Preserve pair identity and per-cell results; do not pool compositions or recovery schedules into one pass.

Natural adds no fallback switch. ForcedEarly adds `-RequireEarlyColdFallback`. ForcedRecovery adds `-RequireRecoveryColdFallback -RequireRecoveryMeshRebuild`. Retain natural reuse rather than forcing it away in the Natural cell; confirm the requested forced misses/rebuilds actually occurred in the other cells.

Stock uses no Twilight switches. Both Twilight compositions add `-TwilightPressure -IndependentTextureCopy -PressureComposition <composition>`. Orbit Combined requires the independent native copy and its existing PBR/Boulder/shadow witnesses. The delivered normal Twilight Preview installers do **not** use `-DiagnosticR09Installer`.

**Rendering-mode scope:** `-TwilightPressure` explicitly selects Direct Preview, clearing lookup flags and setting the existing Twilight/G/E inputs. This is the chosen common profile for the initial controlled comparison. It cannot silently qualify an Atlas/fused profile or transfer historical X11D acceptance. Run only after the installed freeze is complete and the runner's actual profile matches it; any later Atlas/fused comparison needs its own matched protocol. Do not inject overrides or reinterpret a Direct result as that profile's result.

Example for one future candidate/AtHandoff/ForcedRecovery/Orbit Combined invocation, **not executed**:

```powershell
# Replace the three local path placeholders after installed preflight; not executed.
& .\scripts\Measure-WyuR09.ps1 `
  -InstalledDirectory '<VERIFIED_CANDIDATE_INSTALL_DIRECTORY>' `
  -OutputDirectory '<NEW_EXTERNAL_EVIDENCE_DIRECTORY_FOR_PAIR_AND_CELL>' `
  -ManifestPath '<VERIFIED_CANDIDATE_INSTALLER_MANIFEST_JSON>' `
  -ExpectedManifestSha256 '9FBAE3888C5D01DEB8AA9E9B0BAFF74C922E2BEA206C1130054C261200AAA362' `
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

**PASSED:** both immutable archives, isolated toolchain, both actual consumer builds/CI/headless/fault smokes and both 209-file installers. `verification-results.json` and `build-2026-12-03/` record actual checks. **BLOCKED:** complete installed R09 qualification following the common Far Horizon handoff failure, accepted-reference/replacement-machine qualification, reviewed interval-counter export and applicable graphics/physical-display/pressure qualification. Partial local installed runs are recorded; no performance/default-activation approval is claimed. The main master preview pin, CI safeguards and native rendering infrastructure are unchanged by this comparison preparation; #211/#42 remain open.

## Coordination with the active preview pin

Merged [WYU PR #130](https://github.com/DaveBeusing/wyu/pull/130) adopts durable `47207145122.1` on master. The actual comparison arms share its scaffolding and separately pin their complete verified archive sets with SDK-generated locks. Draft #132/#133 preserve those actual source states for reproducibility; do not merge both or treat the historical dormant patches as the built commits. Further adoption requires its own coherent consumer/payload decision and renewed affected checks, without placeholder archive hashes or weakened fail-closed policy.
