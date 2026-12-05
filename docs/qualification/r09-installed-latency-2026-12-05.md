# Installed R09 latency diagnosis · 5 December 2026

Status: **PASSED — targeted installed diagnostic collection; CHANGES REQUIRED — overall qualification**. Groundwork #211 and WYU #42 remain open. No release, production or default activation is approved.

## Verified master package

Groundwork PR #288 merged at `5e33e9f19b6ef69985da920093fe23ffd58941d7`, identical tree to independently reviewed head `75dd99bc832881a9d0daae3d5bcbde56507814b2` against master `915cdde64c62f0c9349320851f7fece8c27ee853`. Required PR CI and independent code/source-UX and security reviews passed without blocking findings.

- [Master producer 47532206000, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/47532206000): successful master push, `.github/workflows/windows-ci.yml`.
- Exact version: `0.1.0-dev.47532206000.1`, all eleven engine modules.
- [Immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47532206000.1-immutable-complete): fourteen exact assets, API immutable=true, actual lightweight tag resolves to the exact merge commit.
- Raw artifact ZIP SHA-256: `6C182277494698D8F8738346A2ED487B47A68CE3C0F53A5F9E6BF1B767201EBB`, checked against independently authenticated artifact API before extracting its manifest.
- Manifest SHA-256: `DA8B8FA7BC7A204418C31A119A193FD56A62405327DE19E56525A18705E1D77F`.
- Archive record SHA-256: `3E6C117F01272861B10B1B32CCF7A5A892360FB242615EECE23C3CE38964E48F`.
- LICENSE SHA-256: `B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7` (exact source Git blob).

All eleven package sizes, SHA-256 values and NuGet IDs/versions matched the trusted original artifact. All fourteen draft assets were downloaded again and matched before publication. Published asset names, state, sizes and digests were checked again, independently corroborated by security review. An initial archive attempt stopped before publication because GitHub's tag API did not resolve the draft; recovery used the canonical release API URL and revalidated every existing byte without changing assets.

## Predeclared installed diagnostic pair

Use the user-accepted Intel Core Ultra 9 285HX / NVIDIA RTX PRO 5000 Blackwell Generation Laptop GPU workstation, device `10DE:2C38`, driver `32.0.15.9653`. Verify live inventory and actual adapter receipts. Reserve the host exclusively with absolute UTC deadlines.

Build one unqualified Twilight Preview installer from the exact clean WYU pin commit with the reviewed .NET SDK 10.0.403 / runtime 10.0.14 / Inno Setup 6.7.3 toolchain. Both arms use the same installer and exact payload; only FullSignScan versus ConservativeProof differs. Cleanly install, verify every manifest payload hash, measure, uninstall and verify restoration of the pre-existing Preview profile for each arm. Do not repeat the already-passed installer repair/lifecycle campaign.

Scope is Stock / Natural / AtHandoff / Retry, control then candidate, one warmup plus five measured flights per arm. Enable the bounded upload-latency probe in both arms. Keep every original parser, terminal/native settlement check and numeric gate, including 50 ms release-to-observed-ready and authorized-receipt endpoints. Preserve failed attempts. The derived installed harness retains historical preservation/cleanup implementation; its build-record hash binds all new coordinates. A separately frozen runner adds only a pre-launch 260-second reservation check before the original process-launch body, leaving measurement endpoints unchanged.

This targeted installed diagnostic is not a repeated full R09 matrix or production qualification. Instrumentation does not establish a production timing improvement. Historical 134.6177 ms and 72.4709 ms failures remain valid. No runtime latency correction is established; density performance remains NO-GO without a general cold-brick CPU-p95 benefit. See [the historical RCA](r09-latency-2026-12-05.md).

## Installed result

The installed pair ran exclusively on the accepted workstation on 5 December 2026: control installation/measurement/restore from `15:12:09.9658354Z` to `15:13:05.2785656Z`; candidate from `15:13:05.8637933Z` to `15:13:55.5780568Z`. Actual NVIDIA adapter receipts match `10DE:2C38` / driver `32.0.15.9653`. Both clean installations verified all **214** manifest payload files, then uninstalled and passed comparison of the original Preview files, typed registry values/ACL and shortcut bytes/metadata. No test installation or native process remained. This does not repeat or replace the separate passed installer repair/lifecycle qualification.

The exact installer source is WYU `8df20bf2fade9d8b674f4f33d946706354319612`:

- Installer SHA-256: `9E364CCD576FEA061FF9B14ADB9DFDEC00417B7976B61605EDF7674414C39E08`.
- Installer manifest SHA-256: `7540D2AF5CB2E815FE6CF97C81EEF9E48140A07366DE165F1C72AB55099DBF96`.
- Original execution record SHA-256: `10F49E02621AB66AB4F7F1923B25D0C6A9DD573AFCCF661AC5C6DC445E052CA7`.
- The eleven published engine DLLs independently match the exact verified original NuGet DLL bytes. The SDK/runtime/compiler and runtime archive digest passed their existing checks.

Six lockfiles were regenerated through the verified mapped feed and checked with fresh locked restores using SDK10.0.403. Independent code and security reviews verified all31 Groundwork lock entries against original NuGet SHA512 values; third-party dependencies did not drift. The installer notice extraction hash was updated to the verified solver package without changing physics code.

The initial [consumer CI 47534036272](https://github.com/DaveBeusing/wyu/actions/runs/47534036272) **FAILED** because `Verify-Bootstrap.ps1` still expected the old package version. Commit `925c689612a9c6ce1bd83db89c7c53aef891f81c` changed only that verifier literal. Its [required consumer CI 47534393700](https://github.com/DaveBeusing/wyu/actions/runs/47534393700) **PASSED** before native measurement. Independent follow-up confirmed no assertion weakening and no payload-source change; the installer remains accurately identified as8df20bf and was not needlessly rebuilt. Later evidence-only commits require their own final CI while retaining the same payload identity.

All12 flights exited0, passed landing, full strict parsing, native final-zero and Retry terrain/reader/generation settlement, with empty stderr. All36 upload traces conserve the original QPC interval. The actual runner ceilings and summaries were reapplied to every flight, including warmups: **144 numeric sample checks, zero failures**. Separately recomputed N5 summaries agree with the runner's stored summaries. Corresponding inventories match for **2,304 brick and288 mesh pairs**, including warmups.

Each cell below is p50/p95/p99 in milliseconds from five measured flights of that arm/path; p95=p99=max. These are elapsed release-to-observed-ready values, not CPU measurements or population-tail estimates. Paths and arms are not pooled.

| Path | Control | Candidate |
| --- | ---: | ---: |
| Movement | 7.9753 / 9.2566 / 9.2566 | 8.1637 / 8.4821 / 8.4821 |
| FirstEdit | 8.2136 / 8.3205 / 8.3205 | 8.2924 / 8.5185 / 8.5185 |
| Recovery | 7.6342 / 8.4505 / 8.4505 | 8.1355 / 8.7618 / 8.7618 |

Across all36 observations, including warmups, release-to-observed-ready max is9.2566ms, owner wake-up max0.1737ms, native preparation max3.7523ms, confirmation-lock wait max0.0007ms and observation lag max7.6588ms. Process-wide GC-pause and collection-count checkpoint deltas are zero in all36 windows. These finite observations neither measure OS context switches/thread CPU nor establish absence of between-checkpoint scheduling effects.

**NO-GO remains:** neither historical134.6177/72.4709ms episode recurred, so its root cause is still **UNRESOLVED**. This capture supports no scheduler, GC, lock, polling or density runtime correction. Both original50ms gates and both old failures remain unchanged. The source-overlay evidence and the full historical matrix remain attached to their original source/package identities; this installed pair does not replace them. The general10% cold-brick CPU-p95 hypothesis remains unproven, so the independent density-performance recommendation remains NO-GO. A full R09 matrix, release/display acceptance and default activation were **NOT RUN** in this follow-up. Groundwork #211 and WYU #42 remain open; historical comparison PRs #132/#133 remain frozen.

## Evidence and retained failures

[Technical archive](r09-installed-latency-2026-12-05/r09-installed-latency-2026-12-05-evidence.zip):65 entries,751,125 ZIP bytes, SHA-256 `F6232C6DA93F96AA4DCD6012D90B598CC230A4C04801CA902C1E842187F82676`. [Entry manifest](r09-installed-latency-2026-12-05/evidence-manifest.json) SHA-256 `5EA2B1EC98388CFCE0A17170F9CDDE72CEAF4C63A01B872BEFCB061C31876D42`. Sources, both installed arm results, exact payload hashes, adapter receipts, all successful raw/parsed flights, pair-separated quantiles, actual gate checks and package provenance are preserved. The public execution binding omits private absolute paths and records the unchanged original private execution-record hash. Profile backups, world slots, binaries and ETL are excluded.

Retained unsuccessful preparatory attempts: the unpublished-draft API lookup described above; an AST guard-test launcher error before any application/test execution, then four passing corrected guard cases; and the initial failed pin CI above. Review caught and corrected missing parser context, insufficient warmup gate coverage and a case-insensitive PowerShell receipt-variable collision before the actual installed analysis. No failed native flight was discarded or credited in this follow-up. Historical exclusions and failed source-overlay attempts remain unchanged in their earlier evidence.
