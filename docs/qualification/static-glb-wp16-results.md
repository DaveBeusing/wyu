# Static GLB / WP16 instrumented qualification · 4 December 2026

**Overall reference acceptance: CHANGES REQUIRED.** The instrumented collection and functional asset/lifecycle checks completed. CPU time, relative GPU cost, warm allocation and native zero-warning gates failed. Full WYU #67 material/Construction close-view and owner acceptance remains BLOCKED.

The [bounded prop performance follow-up](static-glb-prop-performance/README.md) records targeted corrections and 36,000 additional diagnostic frames. It preserves this original campaign and its failed acceptance status; the overlays are not a newly qualified immutable package.

## Exact candidates and integration

| Purpose | Verified identity |
| --- | --- |
| Groundwork implementation | [PR278](https://github.com/DaveBeusing/Groundwork/pull/278), head `bb4b54ab51f7e781d3a506ce249883242454307c`, merged master `9111f06c440debbe7faee89854a4aaa824a0129a`, base `327c3d905746f512bf112e143cc74cfd1b319225` |
| Exact engine package | `0.1.0-dev.47223925032.1`, successful master producer [47223925032](https://github.com/DaveBeusing/Groundwork/actions/runs/47223925032), attempt 1 |
| Durable distribution | [Immutable prerelease](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47223925032.1-immutable-complete); all ten package lengths/hashes and thirteen published assets verified |
| Package manifest / archive record SHA-256 | `276de1650207ba8b48a08c000a40fcbaa325fd40f1d6f6d6cf67c97ecdf5eb22` / `c1e7c1b90f69f3e358d0cea0dde4145996dc2a94cfa9ea54f366c81d90601aab` |
| Renderer performance binary | Installed WYU `77e0962bad77a5ce3d6991373d78a4a44a399e9b` |
| Installed lifecycle / native regression binary | WYU `040eb3b125e0d628f5b7f68052abe270200edcb9` |
| Installed headless proofs | WYU `7cace6a2d5d84ca8b96831413e43792f3bed4751`; later changes affect only the lifecycle diagnostic, not these proof functions |
| Consumer target | `master`, actual default branch, integrated through `a16bdf6e42cb4f3da3dccfb13790b6dce114e399` ([PR135](https://github.com/DaveBeusing/wyu/pull/135)); [qualification PR134](https://github.com/DaveBeusing/wyu/pull/134) |

Every arm within a comparison used the same executable and exact engine package. Later lifecycle corrections use existing atomic relocation and normalize the baseline to the committed player pose. They do not change the synthetic stress path; independent review established applicability of its frozen `77e0962` evidence. Do not relabel those measurements as executions of `040eb3b`.

The self-contained Windows x64 installers were built with SDK 10.0.403 and runtime 10.0.14 using a fresh locked, verified feed. All 209 installed payload digests were checked before each process. Runtime execution cleared SDK/feed/override variables; no runtime GLB parser or GLB source files are shipped. This is not a claim that the machine's network was physically disconnected. Full package provenance is in [static-glb-package.json](static-glb-package.json).

## Cooker and asset contracts — PASSED

The new engine tree was rebuilt headlessly and passed `Test-StaticGlbCooker.py`, `Test-StaticGlbFixtures.py`, and WYU `Test-StaticGlbBoulderCompatibility.py`. Boulder LOD0/LOD1 and the 25 cm Construction fixture cooked in two fresh directories with identical complete outputs. Their files also match the embedded WYU assets byte-for-byte. Incremental, malformed/unsupported input and texture-only-change checks passed; a texture-only change preserves the mesh hash. SharpGLTF.Core remains pinned to 1.0.7 in the offline tool.

| Fixture | Triangles | Geometry SHA-256 |
| --- | ---: | --- |
| Boulder01 LOD0 | 2496 | `c44605fce6fad2f71c8096763ad6222fe40f82e31aeb23edf88210d185b8f948` |
| Boulder01 LOD1 | 496 | `ab9c68d6097c319b8ba103c6f20bdea9766d06d6ad169ce6450f1528a4033192` |
| Construction block | 12 | `248cf4e0afa3461577b0bef84ce61e4b4f567b28d76b2a3e1d86efe8d8b9cae6` |

Six installed headless processes passed: static asset validation, Construction collision, and inventory/checkpoint proof in each asset arm. [Cooker verification](static-glb-instrumented/cooker-verification.json), [byte comparison](static-glb-instrumented/cooked-byte-comparison.json), [installed proofs](static-glb-instrumented/headless-regressions.json).

## Renderer campaign — complete data, CHANGES REQUIRED

**90 runs, 30 three-arm comparisons, 180,000 measured frames.** Seeds 42/20261111; dense, rapid-turn, cell/LOD phases; five alternating repetitions per phase with props-off, legacy and cooked arms. Each process used 60 warmup and 2000 measured frames. The stress workload was 50,000 grass quads, 2000 Boulder instances and one Construction block after culling. It is not a claim of a fully populated mixed tree/scree reference world.

Hardware: NVIDIA RTX PRO 5000 Blackwell Generation Laptop GPU, driver 32.0.15.9653 (596.53), Core Ultra 9 285HX. Native renderer and physical captures were 1920×1080 with `HIGHDPIAWARE`. Windowed DXGI flip-discard presentation uses sync interval1. Package B colors and E/G/WP15 lighting, fog and sky inputs were fixed within pairs. Actual camera inputs were hash-compared across all three arms. GPU durations come from retired direct-queue timestamp queries; they are recorded GPU command work, not process wall time or end-to-end presentation latency. CPU selection uses the documented instrumented two-pass path and includes its diagnostic overhead.

| Check | Observed result | Status |
| --- | --- | --- |
| Prop GPU p95≤2 ms / p99≤3 ms | Per-run p99 0.395–0.914 ms; worst individual sample6.694 ms | PASSED for the required percentiles |
| Combined visibility+LOD+recording CPU p99≤0.50 ms | 13.8005–45.235 ms; all 60 enabled runs fail | CHANGES REQUIRED |
| Relative recorded GPU p95≤+15% / p99≤+20% | Both enabled arms fail all 30 comparisons; p95 +97.63–278.96%, p99 +97.60–281.25% | CHANGES REQUIRED |
| Zero warm render-owner prop allocation | Four runs report up to7856 bytes | CHANGES REQUIRED |
| ≤96 draws, Boulder≤2 draws | At most4 total /2 Boulder draws | PASSED |
| ≤2 MiB uploads/frame | Warmup peak1,873,128 bytes; measured peak864,016 bytes | PASSED |
| Camera-only mesh/instance payload | Zero; metadata traffic is separately832,016 bytes/frame | PASSED |
| Actual cell streaming |19 measured coverage transitions/run; maximum32,000 bytes instance payload per transition | PASSED |
| Installed LOD/hysteresis oracle | Every complete native population matched the independent per-instance threshold calculation | PASSED |
| Recorded retained CPU / native prop backing |10.37 MiB /4.06 MiB | PASSED, scoped accounting |

The CPU bound covers retained engine storage, declared producer inputs and the managed diagnostic ring; it does not establish a complete process/transient/driver-memory peak. Native prop backing and the diagnostic readback are distinct. Texture-specific upload/residency budgets and a complete absolute all-effects frame budget cannot be inferred from these rows.

One run stopped before measured frame one because another window obstructed capture. Its log/hash is preserved as a failed attempt; the exact arm was rerun and fully validated. No failed rows were converted to passing data. [All per-run metrics and comparisons](static-glb-instrumented/renderer-rollup.json), [five-run ranges](static-glb-instrumented/renderer-rollup.md).

## Exact native warning classification

All 255 renderer-campaign warnings are ID1328 `CREATERESOURCE_STATE_IGNORED`: D3D12 ignores requested `GENERIC_READ` and creates the buffers in `COMMON`. Seed 42 reports1/3/3 warnings and seed 20261111 reports2/4/4 for Off/Legacy/Cooked. Both asset paths add the same two prop-buffer warnings. The repeated instrumented three-warning case contains three ID1328 messages, not an ID820 clear-warning combination. Earlier aggregate-only captures did not retain their historical message IDs. ID820 appeared only in separate offscreen diagnostics.

The eight installed lifecycle processes report 9–10 ID1328 warnings per process as terrain buffers are recreated. All 98 strict diagnostic processes report zero errors, corruption, discarded messages and live children. These are existing resource-state configuration warnings, not evidence of corrupted cooked assets. The strict zero-warning gate remains failed; no suppression or native resource-state correction was introduced. [Groundwork classification PR280](https://github.com/DaveBeusing/Groundwork/pull/280).

## Real lifecycle, protected work and producer timing

**Functional checks PASSED in all eight installed processes**: Create/Continue for both seeds and asset arms. Each pair preserved exact accepted placement IDs/transforms and counts across disjoint terrain unload/reload and ordinary Save/Continue. Existing atomic relocation keeps player and collision authority coherent. Before support removal a real native tree group was present; the first changed-revision content had zero old prop draws/instances. The density changed from solid to air and the terrain revision advanced. 128 cells / 1024 instance reservations were saturated while 12 nonzero movement drafts committed. Planned terrain-selection requests remained 64→64. This is the actual configured ReferenceProps capacity; the separate stress fixture supplies52,001 instances. It does not replace full WP11 production pressure/performance acceptance.

Producer telemetry contains 56 actual jobs and 6368 request admissions: 32 completed, 24 cancelled, quota 2048/process, no omissions. Eight missing sampler intervals remain null. Admitted task queue, explicit gate await and actual sampler elapsed use separate QPC intervals. Waiting before admission is not measured; sampler elapsed includes preemption and is not thread CPU time. Seven batches/process are diagnostic job observations, not 2000-frame latency percentiles. Native technical gates remain CHANGES REQUIRED because all eight processes exit1 at the unchanged warning gate. [Exact producer and functional evidence](static-glb-instrumented/producer-placement.json), [separate latency table](static-glb-instrumented/producer-placement.md).

## Installed regression and visual checks

Four 480-tick actual game routes (both seeds/arms) and two Twilight routes exited0. All 14 Legacy/Cooked Twilight image pairs and metadata sidecars are byte-identical at 1920×1080: RGB/alpha differences are zero. The dense pair is also byte-identical. Independent screenshot inspection covered both contact sheets and full-size representative frames, without interaction, and found no introduced Boulder, terrain, sky or lighting regression. [Native route results](static-glb-instrumented/native-regressions.json), [visual review](static-glb-instrumented/twilight-visual-review.json), [image statistics](static-glb-instrumented/twilight-pairs.json).

![Sunrise comparison contact sheet](static-glb-instrumented/sunrise-contact.png)

Full #67 acceptance remains BLOCKED: foreground props remain flat colored, Construction occupies only 12×8 pixels in the dense view and is not uniquely identifiable in the Twilight views; close material/Construction quality and owner approval were not established. Byte parity is migration evidence, not new textured-prop PBR or future weather-feature approval. Ordinary measurement routes do not replace the strict native debug audit above.

## Reviews, builds and delivery

Independent code/architecture/API UX and separate security reviews passed the engine implementation and final lifecycle code `040eb3b`. A separate reviewer recomputed raw campaign and producer statistics, checked the logs/digests, and verified the failure counts. Visual review used actual screenshots; interface interaction/accessibility is NOT APPLICABLE to these diagnostics. Renderer default behavior, native shading, voxel generation and meshlet/geometry-residency implementation were not changed.

Local validation passed 163 Rendering tests, 216 D3D12 tests, four focused measurement cases, four native-message cases including WARP/NVIDIA, 25 gameplay/domain checks, all cooker scripts, and the installed cases above. Four unrelated experimental sky/recording cases require explicit opt-in and were not executed. Focused measurement cases used console results; existing TRXs must not be attributed to them without matching test names. Required engine PR CI 47223414204 and warning-doc CI 47239220715 passed; engine PRs278/280 are merged. Consumer code CI [47242560084](https://github.com/DaveBeusing/wyu/actions/runs/47242560084) passed at 040eb3b; final documentation-head CI and merge are recorded by [PR134](https://github.com/DaveBeusing/wyu/pull/134).

Related open work remains Groundwork#114/#210/#161/#162 and WYU#44/#67. Groundwork#213 is delivered through merged PR276. Groundwork PR201 is conflicting/overlapping prior marker work; PR279 owns separate Direct-retention changes and was not adopted. WYU PRs131/132/133 retain their separate R09 roles; their package arms were not combined with this qualification. Neither the failed WP16 budgets nor missing #67 acceptance are marked resolved or production-qualified.

## Reproduction and retained history

Build the isolated installer through `scripts/Test-VerifiedGroundworkConsumer.ps1 -CookerQualificationInstaller` with the exact pins above. Run `python -B scripts/Measure-Wp16Cooker.py --executable <installed-exe> --package-receipt <installer-manifest.json> --evidence <fresh-directory>`. The runner validates all installed payloads, fixed settings, arm traces and matrix completeness and returns failure for failed acceptance gates.

For lifecycle cases, set the same feature flags plus `WYU_WP16_QUALIFICATION_SEED`, `WYU_STATIC_PROP_ASSETS`, and `WYU_WP16_LIFECYCLE_DIR` to a new, empty, local directory named `v2`, owned exclusively by the fixture. Run `--wp16-cooked-qualification hardware` twice per seed/arm. Use the normal native desktop context: sandbox NTFS handle failures are not product save results. Ownership markers and process locks prevent reuse of ordinary worlds. Failed setup/recovery logs are retained; unsupported bare terrain-cut changes,512m distance overflow, unsettled baseline and recursive resource serialization were corrected in the harness, not in engine rules.

The [machine evidence index](static-glb-instrumented/index.json) hashes committed compact data and screenshots. Full raw logs, capture attempts, scripts, installers and original package bytes remain under `artifacts/cooker-qualification/`. [Pre-instrumentation report](static-glb-wp16-results-before-instrumentation.md) preserves the earlier partial results and proposals as history, not current approval.
