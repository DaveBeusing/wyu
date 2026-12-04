# Direct retention adoption and controlled R09 comparison

**Preparation record, not a completed rendering qualification.** Groundwork's role/identity contract is integrated and its new common package is verified and durably archived. WYU CPU build and consumer regressions pass; installed execution and the new paired R09 results are still to be recorded below. [Groundwork #211](https://github.com/DaveBeusing/Groundwork/issues/211) and [WYU #42](https://github.com/DaveBeusing/wyu/issues/42) remain open. No default activation or new performance threshold is approved.

## Integrated engine and exact package

[Groundwork PR #279](https://github.com/DaveBeusing/Groundwork/pull/279) integrated Direct retention roles, identities and lifecycle validation at `67ffad9`. [PR #281](https://github.com/DaveBeusing/Groundwork/pull/281) added the bounded density-comparison option at `0f08229fdf706b3b18efb411d7b873b68b2e11a1`. The latter is the exact common package source for both comparison arms.

| Provenance field | Pinned value |
| --- | --- |
| Groundwork source | `0f08229fdf706b3b18efb411d7b873b68b2e11a1` |
| Complete package set | `0.1.0-dev.47304555720.1` |
| Producer | [47304555720](https://github.com/DaveBeusing/Groundwork/actions/runs/47304555720), attempt `1` |
| Manifest SHA-256 | `6B39717894A07505EA77EC5A99ADA527A8D03175CF127D685CCF63FF11872FA3` |
| Archive-record SHA-256 | `5D1E5768D21813D73954AE257E562BBB92DEC006BCCCE884A7355146109EEB02` |
| Exact archived LICENSE SHA-256 | `A99DA262F66CB0D3881991D9F79D690DB18F83F84D22FDE5E56EE43EEA9151BF` |
| Durable release | [`archive-groundwork-0.1.0-dev.47304555720.1-immutable-complete`](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47304555720.1-immutable-complete) |

**PASSED — package/archive verification:** the published release is `immutable:true`, resolves to the exact source, and its 13 assets were independently freshly downloaded and byte-verified against the approved originals: ten module packages, manifest, archive record and LICENSE. The package bytes were not repacked. This establishes package provenance, not completion of the new WYU build, installed rendering qualification or accepted-reference performance evidence.

WYU adopts the complete exact package set with regenerated locks and the existing strict producer/archive guards. Missing metadata, a different producer/source, altered packages or a stale lock must fail closed; no local engine project reference or source fallback is part of this adoption.

## Native retention contract

The existing implementation remains the single retention mechanism. Direct session handoff calls `D3D12DirectRetentionValidation.IsValid` with `ActiveSessionHandoff` and the identity saved from the actual session instance. It reconciles complete expected ownership with actual native LIVE kind/name observations, opaque object identities and the full raw child count. Root aliases combine their root roles; the ordinary and Sunlit graphics PSOs and optional queue remain distinct identities. Unknown objects cannot pass by fitting a larger numerical allowance.

A session remains active between renderer owners; detachment does not end it. Terminal verification uses `SessionEnded` for that same known session only after session disposal and final-owner drain/release. Prepared variants, expected/observed objects, Preview/queue retention and raw native children must then be empty/zero. Missing, foreign, truncated or incomplete evidence is rejected. COM references, fences and existing budgets are unchanged. Lookup/Atlas keep their separate existing contracts; the declared R09 Twilight pressure comparison is Direct.

Engine native tests demonstrate the mixed Base Direct/Sunlit cause: on the measured adapters one native root is shared while two graphics PSOs remain distinct. In the controlled near-Sunlit to far-Base transition the added object is the Base Direct PSO; reversing preparation order adds the Sunlit PSO. The historical installed logs contain aggregate counts without native identity witnesses, so this is not retrospective proof of their exact third object's identity. Both historical Far-Horizon failures remain preserved and failed.

## Same-binary comparison arms

Both arms must consume the **same complete engine package and same verified WYU/installer bytes**. The only treatment difference is the immutable process/store density mode:

| Arm | `-DensityIntervalMode` | Effective behavior |
| --- | --- | --- |
| Control | `FullSignScan` | Bypass the analytic interval certificate and execute the complete final density-sign scan. |
| Candidate | `ConservativeProof` (default) | Use the conservative interval certificate where proven; otherwise execute the same full sign scan. |

Both modes retain exact canonical density/material row sampling, #202/#203 reuse, existing homogeneous mesh skipping, edit overlays, halo/transition inputs, lease semantics, terrain revisions, save identity and collision authority. The new comparison does not contrast an unfixed renderer against a fixed renderer, replace sampling with intervals or use a sampler wrapper that changes row dispatch.

`WYU_R09_DENSITY_INTERVAL_MODE` is captured once when R09 executes. A versioned `WYU R09 DENSITYMODE v1` receipt must agree with the requested arm and actual coordinator mode. The full-scan diagnostic arm currently fails closed if a restored checkpoint uses the ordinary proof-enabled restore path; use the runner's fresh, marked R09 slots. Ordinary gameplay restore behavior remains unchanged. Do not silently substitute candidate behavior for an unsupported control restore.

## Evidence protocol and unchanged controls

The v12 runner keeps the existing seed `42`, reference recipe, route, trace/receipt endpoints, fixtures, cohorts, warmups, pressure/copy schedules and limits. [The predeclared matrix](density-intervals/r09-plan.json) remains Stock/Far Horizon/Orbit Combined × Natural/ForcedEarly/ForcedRecovery × Overlap/AtHandoff, with five alternating control/candidate pairs and five samples per Normal/Retry cohort per arm batch, plus the retained warmups. This document does not reduce that matrix or treat a preflight as its completion. The linked historical plan retains its old binary identities; only its route/matrix controls carry forward. New package, WYU, installer and run identities must be recorded for this adoption. New output directories preserve every failed, interrupted and incomplete attempt.

Child-process setup clears inherited optional `GROUNDWORK_SKY_*` profiles for declared Direct pressure and sets only the declared mode/fixture switches. No user-, machine- or process-global driver/power settings are changed. Successful Direct Twilight children must retain two correlated `ActiveSessionHandoff` receipts and one final `SessionEnded` receipt for the same known session. Full snapshots are retained in raw stdout and `retention.csv`. The runner audits receipt version, identity, phase, success and final zero; it does not introduce another role validator alongside Groundwork's actual consumer check.

Each path (`Movement`, `FirstEdit`, `Recovery`) and worker role (`publishing`, `private`) emits `WYU R09 CLASSIFICATION v1`. Its measured denominator is newly generated, non-reused inventory bricks:

```text
IntervalProvenBricks + FullSignScanBricks = NewlyGeneratedBricks
SurfaceFreeBricks <= NewlyGeneratedBricks
FullSignScan control: IntervalProvenBricks = 0
```

All six classification groups must match their actual brick inventories. Missing, duplicate, malformed, wrong-version or inconsistent receipts reject the run. `classification.csv` preserves proof, full-scan, surface-free and generated counts per run/path/role. Surface-free classification is not unsampled density work, and reuse counts are not interval-proof counts. Report CPU p50/p95/p99, queue wait, brick/meshing phases and scoped logical/process/GPU memory separately; missing metrics remain unmeasured. The proposed 10% cold-brick improvement remains an investigation hypothesis, not a production boundary.

## Historical evidence and qualification state

[PR #132](https://github.com/DaveBeusing/wyu/pull/132) and [#133](https://github.com/DaveBeusing/wyu/pull/133) are frozen historical source/installer arms and must not be regularly merged or rewritten. Their package identities, hashes, raw attempts and failures remain attached to their original candidates. The new adoption branch incorporates [PR #131](https://github.com/DaveBeusing/wyu/pull/131)'s historical evidence, not either frozen arm as a runtime adoption. Earlier measurements cannot be relabelled as results of this new common package.

**PASSED — existing installer lifecycle:** [WYU PR #135](https://github.com/DaveBeusing/wyu/pull/135) preserves its separate install/start/repair/uninstall/restoration evidence. Its passed lifecycle mechanism is not the same as a new payload or rendering pass. Do not repeat that full lifecycle rehearsal routinely; new payload integrity, the affected rendering route and any relevant lifecycle change still require their own checks.

**BLOCKED — complete rendering qualification:** no complete new installed R09 matrix or performance/default approval is recorded here. The available Ultra 9 / RTX PRO 5000 workstation supplies diagnostic evidence, not the accepted i9-10850K / RTX 5070 reference. Accepted-reference hardware or an explicitly accepted representative replacement protocol remains required for production qualification under ADR-0011. ADR-0012, protected resource/handoff budgets and applicable graphics/physical-display gates remain unchanged.

## Results to append

The coordinator will record the actual WYU head/base and CI/reviews, clean locked consumer builds, installer/payload digests, installed preflight, paired Far-Horizon reproduction, all attempted cell/pair outcomes, classification coverage, timing/memory summaries and raw evidence hashes. At this preparation snapshot those new checks are **NOT RUN / not yet recorded**, not assumed passed. Historical failures, partial results and unperformed gates must stay distinguishable. #211 and #42 remain open through acceptance.

## Consumer preparation checkpoint

On the exact common package, the .NET 10.0.403 solution and Orbit probe Release builds completed with zero warnings/errors. Normal, installer and probe locked restores passed; all six lockfile hashes stayed unchanged across locked restores. All 20 ordinary gameplay and five Preview cases passed.

The actual compiled consumer decision regression passed against the pinned engine: known-session role/identity handoffs and terminal zero, plus missing/foreign/incomplete/unsupported evidence and unchanged Lookup/Atlas gates. The managed measurement-buffer regression passed without constructing a renderer or using a GPU. The actual workflow provenance guard passed all 39 rejection/control cases; the actual R09 protocol/environment helper passed all 30 cases.

Independent review found a Windows environment-name casing defect in the new Direct child sanitization. The prefix comparison now uses `OrdinalIgnoreCase`; lower/mixed-case child keys are explicitly reinserted and checked in the regression. No parent/global environment is modified.

The next local rendering investigation uses the existing **isolated R09 diagnostic installer** path, with the same exact installer for both modes and fresh clean installations. It does not replace the required unqualified Preview/reference-hardware qualification, mutate the original Preview profile, repeat its completed installer lifecycle rehearsal, or reduce the acceptance matrix. Installer build, installed payload, native Far-Horizon execution and new timing summaries remain **NOT RUN** at this checkpoint.
The clean source `599801afff85e139aecfbfa2005199a4fd24b476` produced the shared isolated R09 installer with 209 payload files. [Build identities and checks](r09-direct-retention-2026-12-04/build-results.json) retain the exact installer/manifest digests; [the original manifest](r09-direct-retention-2026-12-04/installer-manifest.json) preserves the complete payload hashes. A fresh-cache verified consumer build, headless/fault smokes and installer toolchain/runtime checks passed. Required [PR CI 47307362504](https://github.com/DaveBeusing/wyu/actions/runs/47307362504) and independent code/security reviews pass for that commit. The actual compiled consumer regression was rechecked after the clean committed build; its bound assembly/source hashes are retained in [the managed result](r09-direct-retention-2026-12-04/managed-consumer-result.json). These are preparation results, not installed/reference rendering acceptance.
## First installed control attempt and parser correction

The first new Far-Horizon control `Normal-0` was installed cleanly; all 209 payload files matched. It completed the native route and both typed active handoffs, then ended with zero retained/native children for the same known session. The second handoff added Base PSO identity `3` while preserving Sunlit PSO `2`, shared root `1` and queue `5`. Warnings were 5/14/23, not zero; errors, corruption, discarded messages and HRESULT were clean. This identifies the additional object in this controlled new run, not retrospectively in the old aggregate-only logs.

The **measurement attempt FAILED**: the runner's legacy generic-record gate rejected `WYU R09 DENSITYMODE` before the new evidence helper could validate it. No completed measured sample or pair is credited. [The original result](r09-direct-retention-2026-12-04/first-control-attempt/result.json) and parser error are preserved. Raw stdout SHA-256 is `EE0361A4B00810C8CFC177A9D800CB1EE39E0237EB0A20C652B4D44C67057D01`; its complete failed-run ZIP is `F800CF750514E23FF25ABDD73DAF79A266688F37D0E4B2073254D89AF82F775E`. The unchanged stdout is the committed full-parser regression fixture.

The correction delegates only the three exact new record families to the existing evidence helper; unknown families remain errors. The full parser reproduced the original failure, then passed all 39 portable checks, including invalid/missing receipts through its actual entry point. New valid pairs use this same corrected runner in both arms. Client, engine packages and the shared installer remain byte-identical to the pinned build; only the external measurement parser/test changed. The previous Preview and pre-existing isolated R09 installations were verified unchanged after cleanup; their app files were never moved or uninstalled.