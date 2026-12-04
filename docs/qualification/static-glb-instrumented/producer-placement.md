# Actual producer placement timings

Functional lifecycle: **PASSED**. Timing data: **PASSED**. Technical gates: **CHANGES REQUIRED**.

Eight real ReferenceProps lifecycle processes; request-batch intervals in microseconds, nearest-rank percentiles. Task queue begins after admission; waiting before admission is not covered. Deliberate gate await is separate. Sample elapsed includes worker preemption, not thread CPU time. Missing intervals remain null; ungated jobs have no gate interval. Request counts are sums across jobs, not distinct prop instance counts.

All times below are microseconds. Percentiles use nearest rank; omitted intervals never become zero.

| Seed | Arm | Process | Jobs / requests | Queue p50 / p95 / p99 / max | Sampler p50 / p95 / p99 / max | Gate p50 / p95 / p99 / max | Native gate |
|---|---|---|---|---|---|---|---|
| 42 | legacy | create | 7 / 797 | 45.800 / 636.800 / 636.800 / 636.800 | 428796.200 / 858715.200 / 858715.200 / 858715.200 | 133982.200 / 274006.400 / 274006.400 / 274006.400 | CHANGES REQUIRED |
| 42 | legacy | continue | 7 / 797 | 39.100 / 650.200 / 650.200 / 650.200 | 501445.900 / 774339.600 / 774339.600 / 774339.600 | 111465.700 / 140892.700 / 140892.700 / 140892.700 | CHANGES REQUIRED |
| 42 | cooked | create | 7 / 797 | 29.800 / 1209.000 / 1209.000 / 1209.000 | 399647.500 / 743343.200 / 743343.200 / 743343.200 | 120983.800 / 136066.100 / 136066.100 / 136066.100 | CHANGES REQUIRED |
| 42 | cooked | continue | 7 / 797 | 39.300 / 1353.900 / 1353.900 / 1353.900 | 460799.600 / 1308650.200 / 1308650.200 / 1308650.200 | 120029.600 / 179871.600 / 179871.600 / 179871.600 | CHANGES REQUIRED |
| 20261111 | legacy | create | 7 / 795 | 38.000 / 767.500 / 767.500 / 767.500 | 477701.900 / 1273170.800 / 1273170.800 / 1273170.800 | 189818.000 / 372021.500 / 372021.500 / 372021.500 | CHANGES REQUIRED |
| 20261111 | legacy | continue | 7 / 795 | 31.300 / 909.900 / 909.900 / 909.900 | 670274.600 / 1107719.500 / 1107719.500 / 1107719.500 | 163646.600 / 263079.200 / 263079.200 / 263079.200 | CHANGES REQUIRED |
| 20261111 | cooked | create | 7 / 795 | 33.000 / 1619.800 / 1619.800 / 1619.800 | 398777.300 / 853105.600 / 853105.600 / 853105.600 | 140254.900 / 233182.200 / 233182.200 / 233182.200 | CHANGES REQUIRED |
| 20261111 | cooked | continue | 7 / 795 | 34.400 / 709.900 / 709.900 / 709.900 | 482540.400 / 1198150.800 / 1198150.800 / 1198150.800 | 140135.300 / 236414.700 / 236414.700 / 236414.700 | CHANGES REQUIRED |

Each seed/arm pair compared identical actual saved/continued placement digests and counts. All eight routes verified disjoint coverage unload/reload, an actual checkpoint save, 128 cell / 1,024 instance reservations with 12 protected movement commits, equal terrain-request counts, and tree removal on first changed-revision content (positive prior tree instances, zero instances/draws after revision advance).

Per-process outcomes, missing-interval counts, original QPCs, request identity hashes and seed/arm percentile groups are retained in the JSON rollup. Raw request identities remain in the hash-bound source logs/results.

90-run renderer performance campaign uses app 77e0962, same exact engine package; its applicability and release gates are assessed separately, not replaced by this lifecycle timing data.

Lifecycle app `040eb3b125e0d628f5b7f68052abe270200edcb9`; engine `9111f06c440debbe7faee89854a4aaa824a0129a`; package `0.1.0-dev.47223925032.1`.
