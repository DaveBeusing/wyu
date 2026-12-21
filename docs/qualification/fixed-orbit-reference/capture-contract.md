# Offline fixed Orbit capture contract

`scripts/Compare-FixedOrbitCaptures.ps1` is an offline preparation tool. It starts no application and does not authorize implementation of #226. Even valid statistics always emit `qualification: BLOCKED` and `runtimeImplementation226: NO-GO`: this repository has no approved capture/provenance verifier, authoritative proof producer or R09-clearance gate. File hashes establish integrity, not capture authenticity or disclosure of every attempted run. User-supplied approval fields cannot clear this restriction.

```powershell
pwsh -NoProfile -File scripts/Compare-FixedOrbitCaptures.ps1 -ManifestPath C:/captures/scenario.json -PlanPath docs/qualification/fixed-orbit-reference/fixture-plan.json -OutputPath C:/captures/statistics.json
pwsh -NoProfile -File scripts/Test-FixedOrbitCaptures.ps1
```

The test uses synthetic CSV and fabricated identity/receipt bytes in a unique local temporary directory, removed after execution. It provides parser, partition and arithmetic regression evidence only; it collects no native or GPU evidence. Output uses `CreateNew` and never overwrites an existing report. Invalid input throws; valid incomplete evidence reports `BLOCKED`; measured regressions report `CHANGES REQUIRED`.

## Scenario manifest

Schema `wyu.fixed-orbit-captures.v1` describes exactly one `fixture`, `phase`, `seed` (42 or 20261111), and `comparison` (`A-B`, `A-C`, or the `A-A` noise control). `planSha256` hashes the exact preparation-plan bytes. The preparation tool first validates the complete plan semantics; fixture/phase must exist in that validated plan. There are exactly five pairs and ten runs; no pooling across scenarios, seeds, phases, pairs, or arms. Arm order alternates A/candidate for odd pairs and candidate/A for even pairs. In `A-A` the candidate arm is named `A2`.

`binding` and every run's repeated `binding` must exactly match all these fields:

| Field | Required declaration |
| --- | --- |
| `engineCommit`, `wyuCommit` | Exact 40-hex source commits |
| `packageVersion` | Exact `0.1.0-dev.<run>.<attempt>` version |
| `packageManifestSha256`, `installerSha256`, `payloadSha256` | Exact verified installed package/installer/payload records |
| `hardwareDriverSettingsSha256`, `collectorSha256` | Exact reference hardware, driver/settings and collector records |
| `cameraSha256`, `materialSha256`, `canonicalGeometrySha256` | Exact fixture-camera, material and canonical geometry records |
| `quality` | `fixed-level-2` |
| `clockUnit` | `nanoseconds` |
| `cpuFrameMetric`, `gpuFrameMetric` | `elapsed-host-frame`, `gpu-timestamp-frame` |

These are hash-bound declarations, not verification that the running application used them. Keep supporting provenance beside the capture campaign. Same-arm and cross-arm binding equality cannot substitute for an externally approved collector.

Every `runs` item contains the scenario's `fixture`, `phase`, `seed`, `comparison`, plus integer `pair` (1-5), `arm`, zero-based `order`, `warmupFrames: 256`, `measuredFrames` (2000-4096), repeated `binding`, `render`, `raw`, and `endpoints`. `raw` is `{ "name": "pair-1-A.csv", "sha256": "<64 hex>" }`. Each measured run uses a distinct raw filename. Preserve every failed/excluded attempt in the bounded `attempts` array, with `outcome: failed|excluded`, nonempty `reason`, and hash-bound `raw`; such data is retained but contributes no statistical credit. The comparator cannot discover omitted files or certify a complete campaign denominator.

`render` records **actual admitted state**, never requested switches:

- A (and A2 in `A-A`): `terrainMeshes: 2`, `frustum: true` preserving the existing two-mesh policy, `horizonAdmitted: false`.
- B: `terrainGroups: 96`, `frustum: false`, `horizonAdmitted: false`.
- C: `terrainGroups: 96`, `frustum: true`, `horizonAdmitted: true`; `proof` contains nonempty GUID `world`, positive `epoch`, equal `currentEpoch`, `revision`, equal `currentRevision`, and boolean `authoritative: true`.

A current proof declaration is necessary for parsing C, but cannot establish actual authoritative admission. Existing fail-open captures are not C evidence. The pinned package now exposes the uncullable-B API and the explicit grouped-unculled policy is portably verified. The absent authoritative C proof producer, known R09 failure, exact approved installed capture provenance and held collector's inadequate sample/view coverage remain external blockers.

`endpoints.present` is `{ "kind": "DXGI-Present", "receipt": <file reference> }`; `endpoints.physicalDisplay` separately uses `kind: physical-display`. Missing receipts are unavailable. A receipt is only a bound external declaration: it is not a CPU/GPU sample or proof of displayed pixels. Present and physical-display latency must remain separate qualifications.

## Raw CSV

UTF-8, strict decoding; header and order are exact:

```csv
frame,kind,cpuFrameNs,gpuFrameNs,submittedTriangles,visibleGroups,rejectedGroups,drawCalls,cpuVisibilityNs,cpuSubmissionNs,uploadedBytes,residentBytes,retainedBytes,movementHolds,falseRejections,visualRegressions
```

`frame` is contiguous zero-based across the file. The first 256 rows have `kind=warmup`, all following rows `kind=measured`. All warmup numeric fields are validated, but warmups are never included in quantiles or comparison counters. Missing warmup-only counters do not make measured statistics unavailable. Retain them in the source file. Each CPU/GPU frame duration is a positive finite nanosecond value, or empty for unavailable. Zero, negative, NaN and infinity are rejected. Other numeric fields are finite nonnegative values or empty for unavailable; zero is meaningful only where the counter actually measured zero. Timing fields must not be estimated from FPS, Present or physical-display evidence. All numeric values are capped at 10^15.

Counter columns remain separate. Per-arm output includes their observed measured maxima, mean submitted triangles and summed per-frame movement holds. `movementHolds`, `falseRejections`, and `visualRegressions` are per-frame event counts, not cumulative snapshots. No counter is inferred from another, no missing measurement becomes zero, and no partial CPU/GPU sample population receives a quantile. Missing required fields or endpoint evidence blocks statistical acceptance. Any counter with missing measured values is emitted as null and listed as unavailable rather than replaced by an observed zero. An observed positive false-rejection or visual-regression event still fails even when another measured value of that counter is missing.

The parser permits no quoted/multiline fields, blank rows or extra columns. Limits before CSV conversion: 1 MiB per plan/manifest; 4 MiB per raw/receipt artifact; 4352 data rows, 512 characters per CSV line; ten measured runs and at most 64 failed/excluded references. Only simple relative artifact filenames (101 characters maximum) are accepted; traversal, directory components and reparse points are rejected. Files are read once under shared-read locking with strict UTF-8 and verified SHA-256. These bounds cover this one-scenario utility, not an unrestricted campaign framework.

## Recomputed comparison

Nearest-rank quantiles sort each complete measured arm independently and select `ceil(p*n)-1` for p50, p95 and p99. Each pair yields candidate/baseline ratios of CPU and GPU p95 and p99. Owner decisions (21 December 2026): both tails are decided on the median of the five pair ratios, for CPU **and** GPU separately: the p95 median must be at most 1.00 and the p99 median at most 1.02. A single pair therefore cannot decide either verdict through run-to-run noise; the A-A control of 21 December measured CPU p99 pair ratios of 0.936 to 1.034 for identical arms. The limits themselves are unchanged; faster medians or averages of frame times cannot compensate for a failing tail, and there is no best-of selection. The output reports `medianRatios` and `decisionRule`.

`A-A` repeats the unchanged A path in both arms of every pair on the same machine and package. It reports the measured paired ratios and their medians as the noise band of that campaign. It has no ratio verdict, is never candidate evidence and cannot relax a candidate limit; integrity, counters, false rejections and visual regressions are still checked.

Only Orbit A-C has the additional submitted-triangle reduction criterion: candidate mean at most 0.8 times A mean, i.e. at least 20% reduction. A-B measures uncullable grouping overhead and has no reduction requirement. Any measured false rejection or visual regression fails; additional summed movement holds in a normal route phase fail. A statistically passing result is arithmetic preparation evidence and remains overall `BLOCKED` until separately approved capture and qualification gates exist.
