# Playable Aurora baseline — 12 December 2026

Refs #80. These actual desktop captures use the previously audited PR #159 payload, not the new Free Test World option. Source: `18d8577bab68c64755cce3c0780e0534d8790032`; engine: `7d4b72bc10f380d04b539b48446f7b6e2b725a49`; exact package: `0.1.0-dev.48902952054.1`.

The existing compatible Far Horizon test save was backed up before launch. The command used `--volume-aurora --continue 1379cbcf8f8c4bea87bb2cf37f5d5517 --preview-night --sky-view --preview-activity 1`.

| Observation | Evidence | Acceptance scope |
| --- | --- | --- |
| Continue loads the saved location | [Actual diagnostic view](baseline-continue-fallback.png) | Position X50.0 Y4126.5 Z48.1, origin2. The renderer reports `ActorInitialCameraBoundsOverlap` and Legacy fallback. Visible Aurora after reload is **not established**. |
| F6 starts flight | [Actual flight start](baseline-flight-fallback.png) | The flight overlay appears; optical status is `UnsupportedProfile`/Legacy. This does not qualify visible Aurora during flight or the complete route. |
| Escape opens pause; Return resumes | [Actual pause menu](baseline-paused.png) | Menu transition and return to the running view were observed. Aurora animation was unavailable, so its pause fidelity is not established by this capture. |
| F5 saves | [Actual save confirmation](baseline-saved.png) | The HUD confirms saved generation10. F10 was then invoked, and subsequent process/window observations confirmed closure. The original process handle was not retained: exit code is unavailable and is not reported as zero. |

A short W key pulse did not establish visible movement. The normal-world Aurora launch does not register Free Test World commands: source inspection confirms the test-mode flag is false. Clipboard typing is unsupported by this old game console; a keyboard prefix `sp` did not complete and was reported unknown. That partial command alone is not proof of a full Spectator command result. The explicit test-world integration is qualified separately.

These captures establish the actual baseline refusal and supported interactions, not a passing animation, terrain-edit, rebase, performance, installed-build or milestone matrix. Conservative camera-bound overlap is not proof of a physical collision. All actor, opacity, publication, coverage and fence guards remain required. Raw launch/log files and before/after save backups are retained in the coordination workspace under `artifacts/aurora-playable-20261212-continue/`.
