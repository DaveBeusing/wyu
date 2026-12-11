# Installed Orbit reference functional checkpoint

Status: **PASSED native functional integrity only; full qualification BLOCKED.**

WYU #156 and #157 are integrated as d3d82b8 and 0c23964. The separate reference
identity in #158 uses AppId `{9D0C49F7-4DB9-4FA0-9DBE-3D53B621EB43}`. Its source
snapshot 92e2e03 passed separate code/architecture, security and source-only CLI/label
reviews, 68 negative controls and consumer CI 48773708969. Existing identities and
the current master package pin remain unchanged.

## Exact installed cohort

The diagnostic build source is [c6dbd132](https://github.com/DaveBeusing/wyu/commit/c6dbd132d7c2badf91ca7ea9a53da4e12e0005a6),
based on 75623aa with only the three installer-mode changes. Runtime sources are
unchanged from the previously exercised daca12d/756 cohort. This frozen branch is
not a proposed master pin rollback.

- Engine 4580b3dc700a95f2574326a352e9c7f3cd17a8b3; immutable package 0.1.0-dev.48168695620.1.
- Original package-manifest SHA256 `BA924F836A17289BFD4C582035D75562070825459259C3B225A17052DF310348`.
- SDK 10.0.403; self-contained runtime 10.0.14; reviewed Inno 6.7.3.
- Installer 39,382,174 bytes; SHA256 `AD59DCEC81412C9C239108AEA99CCE871DEC8228BEE3FE008F721F663515D38F`.
- Installer-manifest SHA256 `63CDFD9E57368831677F027A54C8441974DB7276A8C490AE969C82554BD3C6D9`.

Independent artifact checks matched all eleven engine DLL declarations to their
authenticated original packages. Actual installation then passed complete 214-file
payload and matching-registration checks. All six legacy registrations remained
unchanged. This observes the new installed cohort; it does not repeat or replace
accepted package/installer availability or establish installer lifecycle acceptance.

## Actual hardware capture

One four-arm seed 42 Vertex route ran on 11 December 2026. The actual
installed EXE was launched directly in its installation directory, inside the
existing suspended Windows Job. Authenticated payload and directory handles were
retained through child cleanup. Every native row was checked at 1920×1080 and bound
to the actual launched process. A hardware adapter was observed; debug layer was disabled and DRED enabled.

| Arm | Groups | Native / known frames | Unknown / mismatches | Unique successful Present |
| --- | ---: | ---: | ---: | ---: |
| A baseline | 2 | 1605 / 1605 | 0 / 0 | 1605 |
| B grouped, unculled | 97 | 1605 / 1605 | 0 / 0 | 1605 |
| A baseline | 2 | 1605 / 1605 | 0 / 0 | 1605 |
| C Horizon | 97 | 1605 / 1605 | 0 / 0 | 1605 |

All 1605 C frames have actual current-world admission. Native metadata reports
client c6dbd13, renderer 4580 and runtime 10.0.14. Loaded module paths were not observed.
The seven-file verifier closure was compared to the prior authenticated proof:
published inventory BA8790FB and source smoke FA222740. The full-known post-check is
stronger than the wrapper's minimum FunctionalSmokePassed result; no unknown frame
is credited here. All eight child jobs exited0 with verified cleanup and empty stderr.
The raw stream has 1769 Present rows per arm; only the 1605 calls joined to actual
captured native frames receive credit. Uncaptured startup/return frames are not
qualified by this result.

Recorded workload totals, not timing gains:

| Arm | Terrain draws | Submitted triangles |
| --- | ---: | ---: |
| A1/A2, each | 3210 | 78892170 |
| B | 155685 | 78892170 |
| C | 26185 | 13151720 |

C records 99493 frustum and 30007 horizon group rejections, with 11–23 draws per
frame. These counters do not establish a CPU/GPU break-even or WP16 improvement;
this vertex terrain route is not the prop-instancing workload.

Missing verifier-bound full-phase CPU and GPU timing frames are 1605 per arm, 6420 each overall. Available record/submit and Present-call
brackets do not establish full-phase CPU/GPU or physical-display observations. Fresh worlds have separate lineage
GUIDs; exact cross-arm camera/material/residency equivalence is not established.
The skyRoute does not execute destructive edits, caves or refill. Return-path rebase
attempts are not a forced-rebase/camera-cut qualification. PBR, >128-group stress,
fused/retained paths and full-phase performance still require their own acceptance.

## R09 remains unresolved

The new same-flight observer/kernel wrapper passed strict receipt controls and
preparation-only validation with no app or trace. Its one actual recorder attempt
was rejected before app launch: the caller deadline exceeded the real recorder
interval. Owned WPR stop then exceeded 90 seconds; cancelling only that instance
succeeded. No usable combined trace or scheduler attribution resulted. The failed
receipts remain retained; there was no blind second recorder attempt.

The first installer build also failed because the producer ZIP omits the separate
immutable LICENSE asset. The corrected build authenticated that exact asset against
the existing B1D2870F digest. Failed build and incorrect sandbox-CIM empty-result
artifacts are retained and explicitly marked; only the corrected actual process
query is valid. Historical 134.6177/72.4709 ms remain above the unchanged 50 ms limit.
No WP16 improvement or historical cause is inferred from this reference flight.

## Evidence and disposition

Raw captures, manifests, process/job receipts and failed attempts remain in a local
byte-exact archive; they are not published because they contain machine paths and
process metadata. It has93 inventoried entries plus its inventory. Archive SHA256
`C67DC79BD432A797D8F65DF49E0FB8962862AD7B116B0ADC306AC957B1197E98`;
inventory SHA256 `4644E32C38BD9D0CAF3183A6DF747975E592F04077384EA65F7F311D1C24FB26`.
The independently checked smoke summary is `987DC167D18DD743A462A201E17D3D7D420B7CBE9156BD7E12125546303726EC`;
full-known integrity summary is `33EFB3837F53597DEDF2B475FB4540964EA2695D52F51C6BB59BC70DD6A996AE`.
Installer/runtime binaries and fixture world/save directories are excluded from that
archive. No trace was salvaged from the failed recorder attempt.

Full installed reference, equal quality, adverse native cases, CPU/GPU/display,
driver memory, protected-work and R09 gates remain open. #214/#226 remain **NO-GO**.
The d4 renderer is not admitted to the c037/4580-only supplemental Oracle proof.
