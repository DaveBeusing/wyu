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

## Explicit Free Test World interaction

The new source-stamped Client/Gameplay build `0.1.1+943daead9dfa963891db4bf01a133e5c42daf065` was actually launched with `--volume-aurora --free-test-world --preview-night --sky-view --preview-activity 1`. It uses the unchanged exact engine `0.1.0-dev.48902952054.1`. A new Far Horizon world with seed42 was created in the existing separate TestWorlds/v2 namespace.

- [The console accepted Spectate on](ui-03-spectate-command.png), then [the live Spectator overlay appeared](ui-04-spectator.png). Escape [returned to the avatar and displayed the exact build identity](ui-07-spectator-return.png).
- A short rise key pulse and mouse drag did not establish camera movement. Movement and successful terrain edits are not credited. The E action [explicitly refused the current skyward aim](ui-08-terrain-action-refused.png), with guidance to aim at visible terrain3.5–10m away; no edit/publication change was demonstrated.
- F5 [confirmed saved generation1](ui-09-saved-test-world.png). F10 closed with retained exit0.
- A separate actual `--free-test-world --continue 18b00d01b9704c4b8d4e001d6f494873` launch [restored X16.0 Y4104.2 Z16.0 in the same test namespace](ui-10-continued-test-world.png), then F10 closed with retained exit0.

Both sessions reported Legacy fallback with `NoCertifiedRasterTiles`; visible Aurora in this seed/location is not established. This is a different world from the old Continue actor-overlap baseline, so these captures do not establish that the refusal changed because of the new flag. The change makes the existing test controls reachable; it does not waive optical coverage or fix general Aurora visibility. Ordinary/test root separation and wrong-root checkpoint preservation are additionally covered by the portable proof. Shader quality, animation, walking, successful edits, rebase, flight and installed/performance milestone gates remain open.

Raw current-source build/proof/package receipts and actual launch/exit/log files are retained under `artifacts/aurora-free-test-20261212/` in the coordination workspace. The earlier baseline's unavailable exit code remains unavailable; only the two new source-stamped sessions are credited exit0.
