# Actual WYU catalogue-preview evidence

Runtime source `2c20742`, Groundwork `0.1.0-dev.47927513680.1` from engine `75ea198`. Later documentation changes do not alter this runtime source. Screenshot SHA-256 values are in [evidence.json](evidence.json).

Actual interactive entry: `--night-sky-preview`, new isolated Far Horizon world, seed 42. Looking upward shows stars and the faint authored galactic band. F3, physical command entry and Tab completion produced `render sky` feedback; `time day` then compared the same camera. F10 saved and left; process exited 0 and its window closed. Blue pointer/halo in interactive captures belongs to automation, not the renderer. These captures are unmodified; no gain, exposure or gamma adjustment was applied.

![Upward night view](wyu-interactive-1-upward-night.png)

![Same camera with day override](wyu-interactive-1-upward-day.png)

![Actual console status](wyu-interactive-1-catalogue-status.png)

The existing automated twilight harness separately completed Far Horizon and UV-enabled Orbit Demo sunrise/sunset sequences: fourteen BMP/metadata pairs each, at 24-frame checkpoints through frame 144 in both directions. Far Horizon native scene size was 944×501, physical client 1416×750. Low-horizon captures alone do not establish upward catalogue visibility; the interactive captures above provide that evidence. An earlier hidden-window Orbit launch failed before capture and is uncredited; its local logs are retained. The successful Orbit rerun used the normal visible launch.

Locked Release bootstrap build passed with zero warnings/errors; active night-sky contract and embedded credits checks passed, as did 24 gameplay and five twilight-preview assertions. Native engine WARP/NVIDIA debug/DRED cases are separately recorded in Groundwork PR #299. Actual WYU interaction and screenshot evidence do not imply those debug settings were enabled in the game.

Development-host runtime was .NET 10.0.15; the unchanged installer pin is 10.0.14. These are framework-dependent source-build correctness captures, not an installed lifecycle, display, flicker, timing, performance, 1080p WYU or production qualification. Earlier accepted package/installer evidence retains its original identity.
