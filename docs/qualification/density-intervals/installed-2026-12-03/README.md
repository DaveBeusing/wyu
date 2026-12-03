# Installed R09 attempts: incomplete qualification

**BLOCKED — the full installed qualification did not pass.** Both exact installers were cleanly installed in turn and their 209 payload files verified before each batch. Stock and Orbit Combined produced successful paired observations. Both Far Horizon warmups failed the unchanged handoff settlement contract. Groundwork #211 and WYU #42 remain open; no production/default approval is granted.

The directory date identifies the UTC measurement date, 3 December 2026; the last batches and reporting occurred on 4 December in Europe/Berlin. Exact source, installer and manifest identities remain in [the build record](../build-2026-12-03/installer-results.json). The unchanged runner SHA-256 is `CBCCCDC7CFC544ACE00146CAEEAE72692374712200CFD5F9A9507EFAE8B0F25D`.

## Actual coverage

| Composition / profile / recovery | Completed pairs | Measured observations per cohort / arm | Result |
| --- | --- | --- | --- |
| Stock / Natural / Overlap | 2, ordered control/candidate then candidate/control | 10 | Completed batches passed their checks and existing numeric limits |
| Orbit Combined / Natural / Overlap | 1, control/candidate | 5 | Completed batches passed their checks, independent copy witnesses and existing numeric limits |
| Far Horizon / Natural / Overlap | 0 | 0 | Both first Normal warmups failed before final settlement |
| Remaining declared cells and pairs | 0 | 0 | Not executed; not passed |

There were **74 attempted flights: 72 completed, including 60 measured observations and 12 warmups, plus two failed warmups**. The predeclared 18-cell, five-pair, 2,160-flight matrix was not completed or reduced into a new acceptance protocol. At these denominators, nearest-rank p95 and p99 are the observed maximum; neither establishes stable tail performance.

Stock pair 2 completed before the shared Preview profile was yielded to another explicitly authorized installer rehearsal. A stop marker prevented the next installation; that wrapper invocation was rejected before installing or starting WYU and is not another flight. Further diagnostic repetitions were not used to replace the missing accepted-reference qualification or the failed Far Horizon prerequisites. No other composition, forced-fallback profile or AtHandoff result is implied.

## Measurements and interpretation

[comparison.csv](comparison.csv) and [quantiles.csv](quantiles.csv) retain CPU-worker elapsed p50/p95/p99/max by composition, profile, recovery mode, cohort and path. Queue wait (`worker-queue` and `prebuild-worker-queue`), brick generation (`worker-bricks`, `prebuild-worker-bricks`), meshing (`worker-mesh`, `prebuild-worker-mesh`), planning, handoff and evidence work remain separate phases. These are QPC elapsed intervals around CPU work, not sampled thread CPU consumption. Warmups are excluded. [attempts.csv](attempts.csv) retains each arm/pair and raw-archive digest; the raw archives also retain per-brick allocation/density/material phase timings.

An example of the observed variability is Stock/Normal/Movement: worker p95 is 156.0797 ms control versus 201.9234 ms candidate; private prebuild-brick p95 is 189.3165 versus 234.7330 ms. Orbit Combined/Normal/Movement prebuild-brick p95 is 159.6081 versus 149.9258 ms. These incomplete local samples do not demonstrate the proposed 10% cold-brick improvement, establish causality for individual regressions, or authorize a new production limit. All pair-level observations remain in the raw archives; no profile/cohort/failed warmup was pooled into a passing comparison.

[all-reuse.csv](all-reuse.csv) records actual reused/rebuilt bricks and meshes per measured flight/path. All measured Natural paths report `ColdFallback=False`; publishing brick reuse/rebuild is Movement 64/0, FirstEdit 63/1 and Recovery 64/0. These runs do not exercise the forced-cold hypothesis. The installed evidence schema does **not** export `IntervalProvenBricks` or `SurfaceFreeBricks`; skipped-brick proof counts are **unmeasured**, not zero and not interchangeable with reuse. A reviewed evidence-schema update and new coherent installer pair would be needed to claim those metrics.

[cross-arm-fingerprints.csv](cross-arm-fingerprints.csv) compares 11,520 corresponding measured brick records (density, material and requested stride) and 1,440 mesh records (geometry, LOD mask and triangle count). All keys match and there are zero mismatches. This confirms equality for the observed fixture records, not all possible edited or transition inputs. The measured runner retained its generation/revision/collision/receipt and resource-settlement checks. Save fixtures were fresh GUID directories with the required marker; ordinary player worlds were not the measurement inputs.

[memory-peaks.csv](memory-peaks.csv) retains maxima per cell/arm/cohort/path for charged terrain CPU bytes, sampled process working set/private bytes and sampled GPU backing/terrain backing. Logical pressure reservations remain separately recorded in each raw `pressure.csv`; they are not physical process/GPU memory. Sparse checkpoint peaks do not prove continuous driver-backed maxima. Completed batches have no rows above the existing limits. Failed Far Horizon attempts have no completed final-zero proof and cannot be counted as memory/settlement passes.

## Confirmed Far Horizon rejection

Both `Normal-0` attempts exit 1 at `DesktopSmoke.VerifyAdapterSettlement`, called by `ProceduralRenderHost.StopAsync` during the flight handoff. Both report:

```text
warnings=14, errors=0, corruption=0, discarded=0, HRESULT=0x00000000,
live child objects=4, retained session queue=True; retained preview objects=3.
```

This handoff permits one retained session queue plus at most **two** named Direct preview objects. Object accounting is consistent (1 + 3 = 4), but **3 exceeds 2**. The warning count is not the rejecting predicate; final zero-object shutdown was not reached/proven. Do not call this a demonstrated unclassified leak or silently raise the maximum.

Independent source diagnosis found identical DirectSunlit session pipeline caching in both Groundwork revisions. A common renderer/consumer retention-contract mismatch is plausible; the exact third object is not identified by these logs. The failure occurs in both arms and does not establish a density-interval regression. The other composition's successful flights do not dismiss it. Repeating the remaining Far Horizon cells with this unchanged substrate would not repair the missing prerequisite.

Next work is a separately reviewed diagnosis of the named retained objects, their bounded lifetime and final settlement against the intended Direct contract. Preserve the existing guard. Any correction affecting the consumer/renderer requires a newly verified coherent installer pair and renewed applicable comparisons; these pinned binaries must remain unchanged.

## Hardware and shared-profile safety

Actual hardware was Ultra 9 285HX / RTX PRO 5000 Blackwell Laptop, driver `32.0.15.9653`, Windows 11 Enterprise `10.0.26300`, balanced power plan. Display inventory was 5120×2160/60 Hz and 3840×2400/120 Hz. This is **local diagnostic evidence**, not the accepted i9-10850K/RTX 5070 reference. No documented replacement-hardware suitability decision was supplied. The reference-measurement policy, physical-display/graphics gates and separate historical X11D acceptance remain applicable. Unavoidable desktop/agent activity and the subsequent installer rehearsal prevent treating the machine as an exclusive reference bench.

Installations used a new absolute measurement directory with the original AppId, no icon request, no automatic application closing/restarting and a fresh full payload verification. After each batch, its own absolute uninstaller ran; the original Preview registration and shortcut were restored and app-file hashes checked. A review found a local harness failure-path gap; it was corrected before the later batches so restoration also executes after uninstall failure, and exact registry/shortcut comparisons were added. No gate or native source was changed. The earlier first Stock pair's restoration was independently checked afterward.

At the **23:02:33 UTC yield checkpoint**, no own WYU process or temporary installation remained, all 211 original app-file hashes matched, and registry/shortcut bytes matched their backups. This is a checkpoint claim; the other authorized rehearsal subsequently owned and modified/restored that profile. Its evidence is separate. This task starts no further installer while the shared-profile stop marker is present.

## Retained evidence and readiness

[results.json](results.json) records status, identities, denominators, gaps and the local evidence bundle name/hash. `artifacts/WYU-R09-installed-incomplete-2026-12-03.zip` retains all eight raw attempt archives (including both failures), installation/uninstallation logs, verified payload hashes, machine preflight, local orchestration/analysis sources, result records and a per-file hash inventory. Original user registry/shortcut backups are kept locally outside that handoff bundle.

**PASSED:** installed payload verification; six completed measurement batches and their unchanged checks/limits; observed cross-arm fingerprints; own installation cleanup and restoration checkpoint. **CHANGES REQUIRED:** common Far Horizon handoff contract. **BLOCKED:** complete installed matrix, accepted-reference/replacement qualification, proof-counter export and production/default acceptance. UI/UX approval is **NOT APPLICABLE** to this evidence-only change; no visual acceptance is claimed. Issues #211/#42 remain open.

After that separate rehearsal reported full restoration, a final read-only check again confirmed our 211 original app-file hashes, exact shortcut bytes, the original registry key and all 20 typed values, no own WYU process and no temporary installation. The raw registry export hash differs only because values were reordered: sorted complete nonblank export lines, including key and value types/encodings, are identical. No registry correction was necessary or performed. The local stop marker remains; no further installer was started. This does not replace the other rehearsal's separate world-data/ACL audit.

Final remote refresh: WYU master remains `e996052`. Groundwork master advanced to `9111f06` through rendering PR #278 after these runs. The exact requested candidate remains `327c3d9`; neither the pinned pair nor these results were silently moved to the new renderer/package.
