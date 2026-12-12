# Resumed Aurora Continue evidence — 12 December 2026

Refs #80 and DaveBeusing/Groundwork#190. This is a bounded real interaction checkpoint, not full M01 acceptance.

The executable is WYU source `1aaab0ce6169edbede34f6bc8f548e06962fdf21`, ProductVersion `0.1.1+1aaab0ce6169edbede34f6bc8f548e06962fdf21`, EXE SHA256 `E47E59735305D462DD88ADFB3BDAD3F20EB0456F11353D2BCA95809CDEF1845B`. Its tree `8f81aecf3d2e8323eb3f2dc5bd90c37ba6222a00` is identical to delivered WYU #165 merge `40b010d3fbbcc0291e3c20644ba71582b7f07365` and the tested CI merge. All eleven output engine DLLs match original immutable package `0.1.0-dev.48975902964.1`, engine source `c7bcb26b09387df668b7acb07af34e88add785b2`. See [build provenance](../../build-bootstrap.md). No source overlay or newer engine-master qualification is implied.

The actual process ran 15:16:13.9588113–15:18:00.7491975 UTC and exited **0** after real F10. Launch used the same isolated SDK 10.0.403/runtime-root configuration as the verified consumer build; module-version enumeration was not repeated for this run. Arguments were `--volume-aurora --continue 1379cbcf8f8c4bea87bb2cf37f5d5517 --preview-night --sky-view --preview-activity 1`. The five existing save files were backed up before launch; files after the requested F5/F10 saves were retained separately. No prior aborted run is relabelled as a normal exit.

Observed controls and captures:

1. [Continue fallback](01-actual-continue-fallback.jpg): real application capture, explicit Legacy/UnsupportedCoverage and ActorInitialCameraBoundsOverlap.
2. [F1 restored pose](02-restored-pose.jpg): seed 17505700847362515340, displayed player X50.0/Y4126.5/Z48.1, origin2.
3. [Short W](03-after-short-w.jpg): displayed pose remains unchanged at shown precision; this does **not** establish walking.
4. [Escape pause](04-paused.jpg): actual paused session menu.
5. [Return resume](05-resumed.jpg): actual return to the same world and fallback.
6. [F5 save](06-saved-generation-12.jpg): actual Saved generation12 notice. F10 then saved/left; [process-exit.json](process-exit.json) records normal exit0 and the app window disappeared.

The existing bounded log reports registered model key **3 (Tree)** at the first finite actor-bound overlap. [Retained diagnostic samples](diagnostic-samples.log) are sampled records, not frame totals. They do not identify the refused actor instance or prove physical geometry collision. Host epoch/publication fields retain their existing non-authoritative scope.

No Aurora is visibly admitted in this route. Walking, successful editing, full flight, cuts/rebase, changed-publication acceptance, installed/performance qualification and full M01 remain open. The HUD frame-time numbers are not a benchmark. No bounds, opacity, publication, fence or admission guard changed. These successful captures supersede the earlier unavailable-window limitation only for this later run.
The original capture payloads are JPEG/JFIF and use matching .jpg extensions; their bytes are preserved without conversion.
