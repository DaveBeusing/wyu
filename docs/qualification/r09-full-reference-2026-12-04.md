# Installed R09 comparison on the accepted replacement reference

**CHANGES REQUIRED — matrix executed, qualification not accepted.** All 18 cells and their predeclared contamination replacements are complete. Data reconciliation and the full comparison export passed. Two preserved release-to-ready observations exceed the unchanged 50 ms limit. The proposed 10% performance improvement is an investigation hypothesis; these results neither establish a general improvement nor approve a new production boundary. Groundwork #211 and WYU #42 remain open. No default activation is authorized.

## Frozen runtime and reference

The user accepted the existing Ultra 9 285HX / RTX PRO 5000 Blackwell Laptop workstation as the replacement reference on 4 December 2026. Both arms use the **same installed regular unqualified Twilight Preview installer**, WYU client source `6064e839b3ff8a9b09c3074f8e5905d6df7d573f`, and Groundwork package `0.1.0-dev.47304555720.1`, produced from master `0f08229fdf706b3b18efb411d7b873b68b2e11a1` by successful push run47304555720 attempt1. Control uses process-fixed `FullSignScan`; candidate uses `ConservativeProof`. Both contain the same role/identity retention correction. No runtime, density input, resource limit, fence, lease or collision-authority difference is introduced between arms.

| Binding | SHA-256 |
| --- | --- |
| Installer | `28E2794314884FE5E51CA74DCB40E7A7E8537692B3E937DF3660B65DE50137D2` |
| 209-file installer payload manifest | `1465239A6D5872D6FE3032166969C63B4F4B70992C557F478EB3A2952114C0C7` |
| Engine package manifest | `6B39717894A07505EA77EC5A99ADA527A8D03175CF127D685CCF63FF11872FA3` |
| Engine immutable archive record | `5D1E5768D21813D73954AE257E562BBB92DEC006BCCCE884A7355146109EEB02` |
| Accepted reference snapshot | `2DE73BCF2DE5E539304DC1053A5AAC2FD207301E66D924369DF1D472A6DB7036` |
| Predeclared matrix plan | `06B6A0F65FC2D1AA6D45C4DD3A1934571C827B5A4F4C40EDC470903A5B0F0406` |

The [immutable engine archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47304555720.1-immutable-complete) preserves the package set. [Plan](r09-full-reference-2026-12-04/plan.json), [build record](r09-full-reference-2026-12-04/build-record.json), [machine](r09-full-reference-2026-12-04/accepted-reference.json) and [installer manifest](r09-full-reference-2026-12-04/installer-manifest.json) retain the inputs. SDK10.0.403, runtime10.0.14 and Inno Setup6.7.3 were verified. Each installed batch checked payload identity and restored the original Preview registration and shortcut after its own uninstall. Existing installer installation/repair/uninstall evidence in #135 remains a separate PASSED result; it was not routinely repeated.

Actual device selection is established by all **6,768 D3D12 adapter receipts**, each NVIDIA RTX PRO 5000 Blackwell Generation Laptop GPU, vendor/device `10DE:2C38`, driver32.0.15.9653, software=False. This is stronger evidence than the machine inventory alone: the frozen engine selects the first suitable nonsoftware adapter and does not guarantee NVIDIA/high-performance ordering. No LUID was captured. The accepted machine has Ultra9 285HX, 24 cores/logical processors, 68,137,205,760 bytes RAM and Windows10.0.26300.0.

## Coverage and pairing

The Cartesian matrix is Stock / Far Horizon / Orbit Combined × Natural / ForcedEarly / ForcedRecovery × Overlap / AtHandoff. Each of 18 cells has five alternating control/candidate pairs. Each arm retains one warmup plus five measured flights for Normal and separately Retry.

| Coverage | Count |
| --- | ---: |
| Main installed arm batches | 180 |
| Additional predeclared replacement batches | 10 |
| Complete physical flights | 2,256 |
| Retained failed parser warmup, no credit | 1 |
| Effective measured flights | 1,800 |
| Effective warmups | 360 |
| Displaced original flights, retained without comparison credit | 96 |
| Primary pair/arm/cohort groups, N5 each | 360 |
| Cell/arm/cohort groups, N25 coverage only | 72 |

Normal and Retry, all pairs, cells, paths, phases and applicable roles remain separate. N25 describes coverage and is never used for pooled quantiles. Each pair/arm/cohort has five measured flights; role-dependent quantiles include only genuinely offered observations (N≤5), with all five available for publishing. Empirical nearest-rank p95 and p99 both equal the observed group's maximum. These observations do not support high-confidence population-tail estimates. Earlier 96 isolated-installer diagnostic flights receive zero credit in this matrix. Historical PRs #132 and #133 remain frozen, unmerged comparison evidence.

The [effective selection](r09-full-reference-2026-12-04/effective-selection.json) has 360 cohort keys, 16 explicit remaps and 190 required physical receipts. Two reported CPU-probe windows affected Stock/Natural/Overlap pairs1/2: replace the complete Normal cohort of both arms, retaining unaffected Retry. The reported Craft desktop/window envelope affected Stock/Natural/AtHandoff pairs2/3/4: replace both cohorts of both arms. Fresh warmups and fixed replacement names were used, without best-of selection or fallback to excluded originals. AtHandoff pair1 is unchanged, so both numeric counterexamples below remain credited. Original overlap reports and complete replaced observations remain archived.

## Results

**PASSED — canonical comparison and reuse.** There are 9,600 equal fingerprint groups, representing 307,200 paired brick records and 38,400 paired mesh records. Another 1,200 rows explicitly report optional-role unavailability; they contain no fabricated zero samples. Density/material/stride and mesh geometry/mask/triangle fingerprints agree in every offered comparison group. Existing portable density, edit, halo, Transvoxel, lease and collision regressions cover unchanged engine code; this installed fingerprint comparison does not independently replay every collision/save outcome.

| Selected measured work | Control | Candidate |
| --- | ---: | ---: |
| Fresh bricks | 135,000 | 135,000 |
| Conservative proof classifications | 0 | 19,200 |
| Final full sign scans | 135,000 | 115,800 |
| Fresh surface-free classifications | 100,800 | 100,800 |
| Reused brick records | 172,200 | 172,200 |
| Fresh mesh records | 22,200 | 22,200 |
| Reused mesh records | 16,200 | 16,200 |

The candidate avoids **19,200 final sign scans (14.22% of fresh bricks)**. Canonical density/material sampling still occurs. Surface-free geometry suppression and reuse exist in both arms; their full counts are not additional savings attributable to the interval proof. Uncertain intervals retain the final full sign scan and exact classification.

**Performance hypothesis not established generally.** Of 540 paired publishing-worker blocks (18 cells ×5 pairs ×2 cohorts ×3 paths), candidate p50 improves by at least10% in90 blocks and p95/p99 in138 blocks. Candidate p50 is slower in293 blocks. These are counts of separate paired summaries, not pooled raw observations or an approval threshold. Exact per-pair results, roles and deltas are in the archived `timing-quantiles.csv`, `timing-comparison.csv` and `brick-stage-quantiles.csv`.

The following table reports **minimum–maximum across the separate pair/cohort quantiles**, in milliseconds, not a pooled percentile. Each path has180 paired blocks. Worker, queue and meshing are QPC wall latency; none is measured thread CPU time, GPU time or display latency. Brick-stage CPU work is also available as QPC elapsed measurements in the archive.

| Phase / path | Control p50 range | Candidate p50 range | Control p95=p99 range | Candidate p95=p99 range |
| --- | ---: | ---: | ---: | ---: |
| Worker / Movement | 75.8001–376.4260 | 76.2488–355.4424 | 83.2932–447.2747 | 87.6167–465.3773 |
| Worker / FirstEdit | 49.5424–245.5363 | 51.3067–217.0769 | 58.4877–321.5809 | 54.6191–327.4758 |
| Worker / Recovery | 41.2899–67.8718 | 41.6151–68.4822 | 46.8463–167.9090 | 45.6791–100.3923 |
| Queue / Movement | 3.5924–8.5476 | 3.5448–9.4555 | 4.0592–21.6516 | 4.0298–14.4760 |
| Queue / FirstEdit | 0.0776–0.2313 | 0.0779–0.1958 | 0.1217–0.4858 | 0.1214–1.2064 |
| Queue / Recovery | 0.0442–0.1194 | 0.0371–0.0962 | 0.0548–0.2431 | 0.0531–0.2165 |
| Meshing / Movement | 35.0632–98.0838 | 35.3615–89.4806 | 39.1968–189.8105 | 41.2648–133.9104 |
| Meshing / FirstEdit | 12.6682–51.9374 | 12.8964–64.1593 | 14.6656–79.6127 | 13.4329–72.3360 |
| Meshing / Recovery | 0.0137–1.3658 | 0.0145–1.3148 | 0.0169–2.5582 | 0.0163–2.4234 |

Memory values below are **observed sampled maxima in bytes**, across selected measured records. Logical CPU charges, process working set/private bytes and engine GPU backing are different metrics. They are not continuously observed peaks or total driver VRAM. Full pair-separated samples/maxima are archived.

| Metric | Control | Candidate |
| --- | ---: | ---: |
| Logical CPU charged | 151,165,728 | 151,165,728 |
| Process working set | 407,949,312 | 407,687,168 |
| Process private | 417,931,264 | 418,381,824 |
| GPU backing | 46,333,952 | 46,333,952 |
| GPU terrain backing | 4,849,664 | 4,849,664 |

**PASSED — Direct retention/handoff.** All1,440 Direct flights have2 active and1 ended receipts (4,320 total), correlated to the same actual session GUID with complete, valid, Direct-only typed inventory. The active role/identity contract accepts permitted session-owned native objects; all1,440 final settlements report the required zero live children. Stock's816 flights offer no Direct retention receipts. No scalar limit was raised. Far Horizon and Orbit Combined complete all declared matrix cells without the former aggregate-retention blocker. This does not identify a historical unlabelled third COM object by inference from its count; current identities and roles provide the evidence.

**CHANGES REQUIRED — existing timing gate.** Stock/Natural/AtHandoff pair1 candidate, Retry flight4, has Movement held-upload-release-to-ready **134.6177ms** and FirstEdit **72.4709ms**, both exceeding50ms. Independent raw QPC/CSV/summary reconciliation confirms both. This interval includes scheduling and polling; no GPU or CPU-stack cause is established. The first collection stop, subsequent collection-only continuation and all failed observations are retained. No replacement removed them, no numeric waiver was applied, and no new violation occurred in the replacements. The next acceptance decision requires investigation/correction of these two latency events; rerunning for a better result would not resolve their evidence.

## Decoder, controller and audit lineage

The measured runtime was never rebuilt during collection. The original external decoder (`BCE03F0587227E4C9044C300335819AFCB47E8CFCE14A58D32309B2BC35EBE1F`) remains bound to main batches1–20 and replacements. Corrected decoder `BE172BF8E77157686D0297D2D682C91AB17B722A7AB991C92D04F3C277ADCCAA`, source commit `586536b875bb3b40e6a8a504c8b906077bd21483`, serves both arms from main batch21 onward. Build records differ only in runner path/hash. Exact controllers, plans, records and both decoder sources are archived.

* The old controller suffered an atomic-checkpoint access denial after launching its own batch19 child. The child completed twelve flights and restoration, but its outer harness exit code was not observed: **UNKNOWN_NOT_OBSERVED**, never synthesized as0. Full runner receipts and all36 bound outputs were independently adopted without a rerun. The recovery controller starts/drains both pipes and joins its own child before unlocking; retries are bounded to Windows errors5/32/33 for two seconds. Focused fault/large-pipe/lock/retry/timeout/scalar-exit tests and actual no-launch preflight passed. Universal mid-copy I/O-failure recovery is not claimed.
* First Stock/ForcedEarly/Overlap pair1 control Normal warmup0 finished in the app but failed the decoder's unconditional Movement/private classification requirement. Authoritative Pending/generation0 offered no private work. The correction derives the exact required groups from already validated offered roles; publishing and Recovery/private remain mandatory, missing offered groups and phantom absent groups fail closed. All64 portable cases pass. The authentic failed warmup remains FAILED/no credit. Both arms of this pair restart once under explicit `decoder-v2` output names. Offline old/new replay of240 earlier flights produced identical returned row multisets and rechecked720 original bindings. No native rerun was used for this decoder proof.
* Offline audit initially rejected an output location inside the immutable raw root, then stopped on null Scope versus an empty CSV cell. The bounded correction only normalizes that empty representation, preserving all nonempty distinctions. All65 portable checks and authentic first-batch Summary reconciliation passed before the full successful audit; both attempts remain recorded.
* The full comparison exporter was slow because it repeatedly scanned whole tables. A separately reviewed index/LRU implementation preserves ordinal keys, ordered duplicate rows, null handling, per-pair statistics and selection. Its336 bounded equivalence checks passed. All11 already completed original CSVs are byte-identical to the completed indexed output. Only the identified own slow CPU exporter was then stopped; its partial attempt is retained. The complete indexed export exited0. No native timing was rerun for export performance.

## Verification and delivery evidence

**PASSED — full raw reconciliation:** audit `93250761568D0D59378CF81A5C28EAB6C5FBFFF860A7F670EF28FFFCA7563145` replayed all190 receipts /2,256 complete raw flights, checking3,237 output bindings (254,565,912bytes),8,475 input bindings, CSVs, summaries, role availability, source schedule, numeric failures and adapter/native receipts. Independent code/security review inspected the actual data/bindings without claiming a second full parser replay. The full indexed comparison reports `PASSED_COMPARISON_RECONCILIATION`; its exporter SHA is `8C8F11B8D0778460B1F7FF4C7F0B700DC57171E1954A7D3A585AEBBA330C0D82`.

**NOT APPLICABLE — new UI/security boundary:** no game UI, default activation, native resource policy or runtime trust boundary changes in this evidence/parser PR. Source-based UX review covers accurate statuses, explicit optional roles and retained failures. Native smoke was executed; no new manual gameplay/UI acceptance is claimed. Code and security reviews are separate from implementation; privacy review covers the explicit archive list and excludes original Preview files, registry/shortcut backups, private worlds and package/installer/toolchain binaries.

**NOT RUN — separate acceptance gates:** physical display/visual acceptance, a2,000-frame Package G qualification, default activation and formal #211/#42 acceptance. Passing data validation or retention receipts does not grant these approvals. The installed canonical comparison complements existing portable save/collision tests rather than claiming new installed coverage of every outcome.

The current integration target is WYU master `4ce2ce9c25792f9fb8254e40f8e9bc2fcdd99a05`, merged conflict-free into this evidence branch; parser bytes are unchanged. Required [consumer CI on integrated head f6eba7b](https://github.com/DaveBeusing/wyu/actions/runs/47399730122/job/145274599682) passed before the final evidence-only update. Groundwork master was checked at `dabddbbe35cb520e17c6e99902ad2dabd5c99331`; measured package0f remains frozen. Both repositories' default and target branches are `master`. Open Groundwork #285 is independent WP16 work and #201 is historical diagnostic overlap; neither changes these frozen inputs. Final PR-head CI/review and archive manifests are recorded with the delivered snapshot.

## Auditable archive

The [archive manifest](r09-full-reference-2026-12-04/archive-manifest.json), SHA-256 `4E124385CE124B13BB29456219B716B3ABB60209130B55A39ADE79DDEA7287A6`, binds every ZIP entry to its original path, byte count and SHA-256. The four parts contain11,744 entries /89,659,496 compressed bytes. The separately reviewed archiver (`80409C2A92882CCAEC2196648358038DC072415B62F7BF33C7BA35FC617E234C`) rechecked every source after writing and completed with Exit0 / `PASSED_ARCHIVE_BYTE_PRESERVATION_ONLY`. Byte preservation grants no qualification approval.

| Archive | Bytes | SHA-256 |
| --- | ---: | --- |
| [Stock](r09-full-reference-2026-12-04/r09-stock-part001.zip) | 20,957,601 | `78F59419F23403CEAD2D70F1A2E582A7620EC47C22D21CD0AC682851CB0A9B3D` |
| [Far Horizon](r09-full-reference-2026-12-04/r09-far-horizon-part001.zip) | 19,370,921 | `F5A816C535553A0F653F580B3444232F0309F700BB63D1EF01E54023CAA0452F` |
| [Orbit Combined](r09-full-reference-2026-12-04/r09-orbit-combined-part001.zip) | 19,924,948 | `EA20B5685BDDD58DDFED71F5BB7FB456460AB12872591CA2452F3D906C71872E` |
| [Metadata, audit and comparison](r09-full-reference-2026-12-04/r09-metadata-part001.zip) | 29,406,026 | `4837EDB81046214EF7040CC9E13037021C1F7AB1035B1E9CBD5616237B42B073` |

The three composition archives retain all190 required batches, including excluded originals, and the separate failed warmup without credit. Metadata includes the effective selector, all3,237 bound audit outputs, all17 full comparison files, frozen decoders/controllers and their records, package provenance, carryover/equivalence proofs and failed offline-attempt records. The explicit77-file [metadata input list](r09-full-reference-2026-12-04/archive-metadata-inputs.json) has SHA-256 `F0A2A62E2183F87189ADC3591DE5D6BB486BE42BD04904099E9179664B181E64`. Exact bytes are preserved without Git text normalization. The original C: sources and failed attempts remain intact; no historical evidence was deleted to make disk space.

For inspection, verify each ZIP hash, then its entry hashes against the manifest; reject duplicate/traversing entries. Extract to a fresh directory. `raw/` and `results/` retain original batch names, `failed-uncredited/` is separate, and the metadata ZIP provides `selection/`, `audit/` and numbered `metadata/` files. Original absolute paths in binding records identify lineage; the archive manifest maps them to portable ZIP entries. Full statistics remain pair-separated CSVs. Compact [audit](r09-full-reference-2026-12-04/audit-report.json), [comparison](r09-full-reference-2026-12-04/comparison-report.json), [headline](r09-full-reference-2026-12-04/headline-results.json), [quantile ranges](r09-full-reference-2026-12-04/pair-quantile-ranges.json) and [reuse totals](r09-full-reference-2026-12-04/reuse-totals.json) are also directly accessible.

Independent final code review recomputed142,200 QPC observations,85,320 quantile values and42,660 comparison checks, checked all paired canonical records and memory maxima, and found no discrepancies. Independent security review rehashed all3,240 comparison input bindings, checked every explicit metadata input for privacy and confirmed all11 original/indexed golden CSVs match byte-for-byte. These are data/evidence reviews, not a second native campaign or a waiver of the two failed timing observations. Final ZIP-content verification and PR-head CI are recorded in the PR delivery evidence.
