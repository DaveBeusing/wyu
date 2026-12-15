# Bounded Orbit observer diagnostic, 15 December 2026

**PASSED:** bounded source execution, owned cleanup and scoped offline observation checks. **BLOCKED:** R09 acceptance, complete oracle/capture/transport qualification, physical display and production/default activation. No historical failure is replaced.

Source `d66281896a196368bd9a27098e57bc788919a589`, tree `96e1f8d9dd4a68c2f796ed1c0928216235ae6ae7`; unchanged eleven-module package `0.1.0-dev.49172614095.1`, engine `d6a9372b140aedd3b8ddf17b300d792146d95f0c`. Original immutable archive and package identities remain in the binding. Independent source review retained #183 CI49512327860 for unchanged Flight/observer code and separately passed #181/#175 CI49513726448/49513803147 for additions inactive on this route. The combined source built locally with zero warnings/errors; an identical combined remote CI tree is **not claimed**. AGENTS.md scoped-reuse policy applies.

One C/hardware/vertex/raw-timing source flight ran in the confirmed11:00–11:05UTC window. PID32852 exited0 with the original shutdown marker, owned cleanup verified, no timeout/output-limit/cleanup failure/quarantine. The visible960×540 app closed; actual render records use944×501. Original180-second app guard,210-second child cap,15-second cleanup reserve and225-second admission reserve were preserved. The earlier10:50 attempt failed before client/GPU launch on WindowsApps ancestor-directory ACL and is retained.

The corrected runner authenticated actual script/binding and all57 inputs through cleanup. Only the exact bundled PowerShell host uses file-only custody; its protected ancestor identity and loaded runtime/system-module identities are explicitly not attested. Other inputs retain authenticated file/ancestor handles and binding-only inventories. No ACL, UAC, package pin or system settings changed. Hardware was requested; this capture does not independently identify an adapter model/driver or physical display.

## Observed endpoints

The strict offline reader passed11 synthetic controls before use. All eight bounded Orbit episodes are complete, with12 rows each and no overflow; no cancellation-source line occurred. Application submit spans0.0945–1.1063ms; requested8ms delay→resume spans7.9526–9.0808ms. Six sequence-consecutive gaps from prior observer end to next observer start span0.1937–0.3763ms. The first sampled sequence251 to265 is not a consecutive pair and is not pooled with them.

Unique PID/sequence/native-owner/swap-chain/fence joins—not renderer-epoch equality—give these first-eight ranges:

| Endpoint | Range |
|---|---:|
|Native recording→submission|0.2696–0.4724ms|
|Native submission→Present return|0.3170–0.5539ms|
|Present return→observed true poll|1.4801–6.7806ms|
|GPU command-frame duration|0.222176–0.232576ms|

CPU and GPU clock domains remain separate; endpoints are not summed. Across1604 sequence-consecutive captured pairs in the same native owner/swap chain, prior Present return→next recording start is median15.87875ms and maximum78.2133ms. This is not a full-phase/display or R09 readiness metric. The older partial run's roughly251ms median gap was not reproduced in this capture; different source/package/environment were not controlled as a paired correction experiment. No historical cause or fix follows. Source inspection confirms accepted work already signals the renderer's existing AutoResetEvent; adding another wake mechanism would duplicate it. DXGI/Present pacing and active wait-branch attribution remain separate.

## Preserved gaps and concrete recorder defect

Native verification retained1605 frames/1605 unique successful Present joins:1589 OracleKnown,16 Unknown, zero **observed** mismatches and a **null aggregate mismatch count**. Legacy native-capture CPU/GPU fields remain missing for1605 frames. Separate raw timing integrity is VALIDATED:1605 joins from1769 GPU receipts and1769 Present bridges,164 unmatched of each, zero observed ambiguity/duplicates/conflicts/loss. Unmatched records are not relabelled as loss or complete coverage. Full-phase CPU/GPU remains UNAVAILABLE and source UNQUALIFIED.

Timing observation inventory is INCOMPLETE: owners1/2 are stopped but owner3 is not stopped at seal. Source inspection identifies scripted `renderHost.Dispose()` exporting/sealing before final awaited `StopAsync()`/flush. Published zero lateCallbacks refers only to the sealing snapshot; later callbacks cannot repair that immutable report. This does **not** establish a leaked owner: process/native-window/Core cleanup succeeded later. The accompanying patch preserves early session-retention end while moving capture completion to the existing final disposal after renderer settlement. Managed controls distinguish active-owner INCOMPLETE from stopped-owner RETAINED; they do not prove native teardown or retroactively make this baseline complete. No post-fix native run is claimed here.

The unchanged50ms R09 gate and historical134.6177/72.4709ms failures remain CHANGES REQUIRED. Kernel scheduling/driver attribution and installed/full-route quality acceptance are not provided. The complete raw records, geometry, receipts, failed admission, reviewed runner/helper/binding and analysis scripts are retained in `raw-diagnostic.zip`; `joined-observer.json` is the lightweight summary. No installer campaign or production activation occurred.