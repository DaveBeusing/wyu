# Static GLB cooker: installed WYU / WP16 qualification

Date: 2026-12-03. Refs WYU #44/#67, Groundwork #213/#114/#161/#162 and roadmap #210.

**Overall: BLOCKED.** The offline migration and bounded native-counter evidence below passed. Full installed WP16/PBR acceptance has not passed. The dense executable returns **1** in both modes because its zero-warning gate detects three native warnings; this result is retained, not waived. No cooker-introduced vulnerability or visual regression was confirmed.

## Frozen identities

- Groundwork source `4e133951e73e05cbc353727c95d53ae0663d0c28`, merged PR #276; exact ten-module package `0.1.0-dev.47207925270.1`.
- Successful master producer [47207925270](https://github.com/DaveBeusing/Groundwork/actions/runs/47207925270), attempt 1; artifact ID `15774747481`, `groundwork-packages`.
- The subsequently published [immutable-complete archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47207925270.1-immutable-complete) is now independently verified: immutable=true, exact tag/commit and all ten package bytes match the measured CI artifact. Archive-record SHA-256 `472f4de0df977e4da58bc70d687176336440a0eef42a0b475635c6a44c3549fe`. Its CRLF LICENSE hash `a99da262f66cb0d3881991d9f79d690db18f83f84d22fde5e56ee43eea9151bf` remains distinct from the LF source license used by this frozen installer. No bytes were silently substituted.
- Independently corroborated ZIP SHA-256 `328debd35874eee49ee7b6ad249bcf6fe9c0dd689d6f95631ef1dd1a15648ce2`; manifest SHA-256 `76184dd9d25a57ea23fdd29022c277538479de938a7c40c58b59432ec062a83f`. Downloaded bytes match both, and all ten package IDs, versions, lengths and SHA-256 values passed verification before staging into a separate feed.
- WYU game base `3731f116a1353950b72af2a8cf5b7559f748c670`; ordinary combined-scene runs/old installer `b0ca8ac72cd8a9a4d177650aa4a9f77cfe52fa80`; corrected dense/strict installed candidate `d3394d2ce835c15e381200773c3fbcd2b8453098`. The latter changes only the diagnostic journal/capture path. Ordinary game, assets and package pins are unchanged, so their earlier scoped results remain applicable.
- Final self-contained installer SHA-256 `fda15c05d0554291080a0b68debcf14da539e3e72d8ad318e5258c84fb315fd2`. All 209 installed payload files matched the manifest.
- SDK `10.0.403`, bundled runtime `10.0.14`; reviewed Inno Setup `6.7.3`, compiler SHA-256 `0a8757031b33777e4c9cbffee40f11a5062b36d25cbe144c1db73b6102b80ad7`. Official distribution digest and publisher signature also passed.
- NVIDIA RTX PRO 5000 Blackwell Generation Laptop GPU, `10DE:2C38`, driver `32.0.15.9653` / `596.53`, 24,463 MiB reported memory; Intel Core Ultra 9 285HX. This is workstation evidence, not a newly approved WP11 reference-hardware substitution.

Package provenance is in [static-glb-package.json](static-glb-package.json). Asset/tool/source hashes are in [the asset provenance](../../src/WorldsYetUnseen.Client/Assets/CookedStatic/provenance.json).

## Executed results

| Check | Result | Evidence and scope |
| --- | --- | --- |
| Exact package / fresh cache | PASSED | Verified consumer negative cases reject wrong version, missing package and changed bytes; fresh-cache locked restore and Release builds have zero warnings/errors. |
| Existing gameplay / preview regressions | PASSED | 20 gameplay and five preview checks passed; six-map material residency/off-on/fallback/stale-cut checks passed. Managed texture checks do not replace native mixed-load qualification. All four combined native routes also report identical texture maxima: resident/pending 6,356,992 bytes, native high-water 7,471,104 bytes and cumulative uploaded 6,684,672 bytes; these are not per-prop GPU timings or per-frame upload deltas. |
| Cooker fixture reproducibility | PASSED | Both Boulder LODs and the 25 cm construction block cooked twice in separate clean roots. Complete bundles match. New strict parser POSITION bounds were added to the WYU fixture generator. WORB and material payloads remain unchanged. |
| Installed offline resource loading | PASSED | Both selectors pass strict embedded GWVA/GWMAT/GWTX/resource-fault checks, construction collision and inventory/construction checkpoint proofs. The bundled runtime works with source/feed/SDK environment removed. Runtime deps contain no SharpGLTF; no GLB source is installed. Network access was not physically disconnected. |
| Native two-seed combined route | PASSED, scoped | Same installed binary, legacy/cooked, seeds 42 and 20261111, PBR + Boulder + shadows + E/G. Four exits 0; each has 480 frame rows and actual 1920x1080 renderer output. Placement-block movement, rebase/mixed LOD and camera-only payload reuse checks pass. These measurement-mode routes disable the debug layer and provide only 440 post-warmup samples overall per run. |
| Dense native counters | PASSED, scoped | Final candidate, one legacy/cooked pair, 60 warmups + 2,000 measured frames per selector. All 4,000 rows meet the counts/bounds below. Actual physical 1920x1080 capture verified. |
| Dense process exit / warning gate | CHANGES REQUIRED | Both exits 1 after the complete denominator: three warnings, zero errors/corruption/discarded messages and zero live child objects. Identical counts are not proof of identical message IDs. No introduced cooker defect was established; warning classification remains required. |
| GPU/CPU timing and CPU memory gates | BLOCKED | No qualified per-prop GPU p95/p99, total-GPU delta, render-owner visibility/LOD/recording timings, allocation counter or CPU high-water. Process wall time and renderer receipts are not substitutes. |
| Full paired / pressure / lifecycle acceptance | BLOCKED | No five paired 2,000-frame runs per applicable phase, dense props-disabled baseline, protected mixed load, full support-removal/Save-Continue prop-identity and LOD-hysteresis campaign. Ordinary smoke evidence does not establish these gates. |
| ETW / physical-display timing | BLOCKED | Existing collector reports UNAVAILABLE: administrator token absent. No ETL was started; no physical display timing is claimed. |
| Durable archive | PASSED | The archive appeared during final refresh. Tag, immutable status, 13-asset layout, manifest/archive-record hashes and all ten identical package bytes were independently verified. |
| Qualification-source consumer CI | BLOCKED | The diagnostic branch is local and has no current-head remote CI. Separate PR #132 consumer CI passes with the same package on its control-arm source; this is not a pass for this diagnostic candidate. |

## Dense observed counters

Both selectors produce the same counters on every measured frame:

| Metric | Observed | Existing limit |
| --- | --- | --- |
| Submitted instances after frustum/LOD admission | 50,000 grass + 1,000 near Boulder + 1,000 far Boulder + 1 construction = 52,001 | At least 50,000 grass + 2,000 other props |
| Color-pass draws | 4 total; exactly 2 Boulder | <=96 total; <=2 Boulder |
| Boulder LOD triangles | 2,496 / 496 | <=2,500 / <=500 |
| Peak per-frame prop upload | 1,873,128 bytes = 1.79 MiB | <=2 MiB |
| Camera-only mesh/instance payload | 0 bytes | 0 |
| Live + retained prop GPU backing | 4,259,840 bytes = 4.06 MiB; retained 0 in measured rows | <=64 MiB |

There is 832,016 bytes/frame of camera-dependent metadata upload. It is not mesh/instance payload and remains counted in total upload. This synthetic diagnostic uses a flat quad grass fixture and overlapping Boulder layers, not a completed representative dense-vegetation gameplay scene. Submitted instance counts do not prove every instance has an unoccluded pixel. The terrain cut and environment clock remain unchanged; this does not prove protected-work progress under saturated queues.

## Rendered comparison

- The two dense first-frame BMPs are byte-identical, SHA-256 `0eee8f0e178e7a303ddbb8b504ac20e0b67e8a7895b3f0df7714ce634b6dacb9`. They contain actual physical 1920x1080 client pixels. The child processes use the explicitly recorded `HIGHDPIAWARE` compatibility setting; no global DPI setting or rendering pipeline was changed.
- Four paired twilight PNG views were independently inspected across darkness and twilight. No confirmed new missing/changed Boulder geometry, scale, placement or color was found. Flat colored props are existing supported fallback behavior, not newly textured PBR props.
- All 14 twilight pairs have equal scene/camera metadata. They are **not** byte-identical: maximum pair mean absolute RGB difference is 1.414/255, with localized channel differences up to 243. No approved numeric image threshold is inferred. Render size is 1920x1080 but physical captures are 2880x1620 at the desktop's 150% scaling; these are not labeled native-1080p display measurements.
- The isolated construction block matches in the dense pair but occupies about 12x8 pixels. Its presence/outline are visible; detailed face/material appearance is supported by exact geometry/vertex-color checks, not a strong close-up screenshot qualification. Owner art-direction approval remains open.

[Dense cooked capture](../../artifacts/cooker-qualification/dense-fixed-cooked-capture/cooked-dense-first.png) · [Twilight cooked capture](../../artifacts/cooker-qualification/twilight-cooked/sunrise-072.png)

## Retained failures and corrections

1. The first installer build rejected the CRLF checkout LICENSE digest. Replaced only the supplied artifact license with the exact LF bytes from the pinned Git commit; the strict license check remained unchanged. Text hashes in source/asset provenance refer to the Windows file bytes used, so an LF checkout can have different text hashes.
2. The R09 diagnostic AppId was already installed. The guard stopped before writing; a dedicated cooker-qualification AppId/directory with no shortcuts was added and independently reviewed. Existing game installations were preserved.
3. Initial dense legacy/cooked runs each stopped after 195 measured rows at sequence 258. Each registration occupied the bounded 256-entry terrain journal. The diagnostic now follows the existing empty BeginTick/CommitResults + Drain pattern, with unchanged clock/publication assertions. The original failed logs remain available; the corrected runs complete 2,000 rows each.
4. The corrected runs still fail their zero-warning gate. It was not weakened or relabeled as passed. Source inspection confirms the summary counts messages before the live-object report, so the three warnings cannot simply be attributed to that report.

## Independent review and delivery

- Separate code/CLI and security reviewers passed source review on `d3394d2`, retaining applicable package/assets/installer conclusions. Code review did not discover the initial journal exhaustion; actual execution did. Corrected hardware runs provide the missing bounded-run evidence.
- A separate visual reviewer inspected the paired PNGs and selected source/metadata. This was screenshot inspection, not owner approval or interactive UI testing. Navigation/keyboard GUI review is NOT APPLICABLE: no GUI flow changed.
- Nonblocking limitations: capture creation has a potential concurrent-writer race because the existing saver uses File.Create; these runs used exclusive fresh directories and were serialized. No hostile-local-writer or concurrency safety is claimed.
- The exact source pin and fixes are local commits on `tasks/issue-44-cooker-qualification`; no WYU PR, remote pin adoption, release publication or deployment was performed. The task-only installation was uninstalled after verification; installer/payload manifests and raw evidence remain. The task-only Inno compiler installation was also removed after use; its verified distribution remains available for reproduction.
- At final refresh, both repositories have remote `master`, also their default/integration target. Frozen WYU game base is `3731f116`; current WYU master advanced through #130 to `e99605285efeec9f639637e0cc6ccb9e983fdacb`. Current Groundwork master advanced through #277 to `327c3d905746f512bf112e143cc74cfd1b319225`. The measured package stays deliberately pinned to `4e13395`; results are not transferred to the newer density implementation or current active preview pin.
- PRs checked: Groundwork #276 and WYU #116 merged; WYU #130 overlaps package/lock/bootstrap/installer-pin files and is now merged; #131 prepares a separate density comparison with frozen source; newly opened #132/#133 contain mutually exclusive control/candidate package pins, have passing CI and no unresolved review threads; component-filtered diffs show overlap in package/lock/provenance/bootstrap files, not the cooker fixtures or diagnostic; Groundwork #201 is unrelated diagnostics. WYU #44/#67 and Groundwork #114/#161/#162 remain open. A future consumer PR must reconcile #130/#131/#132/#133 and reuse the now-verified exact durable archive instead of overwriting active pins. The separate comparison arms must not be merged together.

## Required next capability

Before claiming full WP16 qualification: classify native warning IDs; separately coordinate opt-in Groundwork instrumentation for per-prop GPU timing, render-owner CPU phases/allocations and CPU memory; provide a qualified display/profiler capture capability; then execute the required five paired 2,000-frame phase/mixed-load matrix, lifecycle controls and owner visual acceptance on one immutable installed candidate. Shared rendering-contract or native-pipeline changes were not made because the original task requires those to be coordinated separately. The immutable archive requirement is now satisfied; current-head consumer CI remains required before downstream adoption. The separately coordinated instrumentation scope would be: opt-in, bounded timestamp pairs around prop commands in the existing D3D12 owner/query ring; visibility/LOD/draw-recording CPU phase and render-thread allocation counters; prop CPU/live/staging/retiring byte accounting; bounded debug message IDs and severity. Reuse existing fence retirement with asynchronous delayed query reads, keep instrumentation off by default, preserve existing draw/resource contracts unless separately agreed, and reject unavailable measurements instead of zero-filling. Review code/security independently and validate WARP/NVIDIA pixel/draw parity before publishing an exact new package for the five-pair installed campaign. This is a proposed next workpackage, not implemented instrumentation or approval to alter shared rendering contracts.

## Local evidence

Machine-readable summary: [qualification-summary.json](../../artifacts/cooker-qualification/qualification-summary.json). Raw logs, all 28 twilight BMPs, dense captures, package provenance, installer manifests and explicit failure records are retained under `artifacts/cooker-qualification/`. The full acceptance status remains BLOCKED.


## Instrumented follow-up · 4 December 2026

The owner authorized separate Groundwork measurement instrumentation. [Groundwork PR278](https://github.com/DaveBeusing/Groundwork/pull/278) merged as `9111f06c440debbe7faee89854a4aaa824a0129a`, after required CI47223414204 and independent code/security reviews. The exact consumer package is `0.1.0-dev.47223925032.1`, produced by successful master CI47223925032 attempt1. All ten package lengths/digests and thirteen immutable archive assets were checked. [Immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47223925032.1-immutable-complete). The package manifest and archive-record pins are in `static-glb-package.json`; this package supersedes the earlier package only for the new measurements.

New diagnostics expose retired native GPU frame/prop timestamps, CPU visibility/LOD/recording, render-owner allocations and bounded retained memory. They are disabled by default. CPU array payloads, conservative retained upper bounds, caller placement storage and diagnostic overhead are identified separately. Native warning details are preserved without filters. Native targeted tests identify IDs820 and1328; the exact WYU warnings still require the installed rerun.

The new runner `eng/Measure-Wp16Cooker.py` collects five alternating off/legacy/cooked runs per phase and seed, each with60warmup plus2000measured frames. It pins feature settings, verifies actual asset-arm traces, checks every installed payload digest before each run/resume and requires the complete90run/30comparison matrix before declaring matrix completion. Collection continues through numeric/warning acceptance failures and retains them as CHANGES REQUIRED. The separate lifecycle route requires an exclusively owned qualification directory and ordinary Save/Continue in two processes.

Reproduction: build the isolated installer through `eng/Test-VerifiedGroundworkConsumer.ps1 -CookerQualificationInstaller`; then pass the installed executable, its verified `installer-manifest.json` as `--package-receipt`, and a fresh `--evidence` directory to the Python runner. Lifecycle runs use `WYU_WP16_LIFECYCLE_DIR` with the same new directory for the create/continue pair, and `WYU_WP16_QUALIFICATION_SEED` for each seed. Do not mix lifecycle directories across legacy/cooked arms. Native GPU runs must remain serial.

Status at source preparation: implementation and CPU cooker checks PASSED; installed matrix, lifecycle, warning identity, final consumer CI and visual follow-up remain pending. The original measurements and failures above remain historical evidence and do not qualify this new candidate.
