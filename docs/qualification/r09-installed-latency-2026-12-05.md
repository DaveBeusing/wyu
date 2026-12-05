# Installed R09 latency diagnosis · 5 December 2026

Status: PREPARED; installed measurements NOT RUN at this source checkpoint. Groundwork #211 and WYU #42 remain open. No release, production or default activation is approved.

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
