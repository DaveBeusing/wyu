# Console observation checks

Run `node --test scripts/console-observer/console-ax-observation.test.mjs` for the pure parser regressions. The module has no UI or input access.

Pass the window title, AX tree and AX document text separately. Only `Absent` establishes console absence; `Consistent` supplies an exact prompt. Missing channels, malformed data, truncation and conflicting prompts fail closed. A title cannot substitute for either AX channel. Capture timing and source labels do not establish atomic screenshot/AX synchronization.

The client publication regressions run without native calls using `dotnet artifacts/bin/WorldsYetUnseen.Ui.Tests/release/WorldsYetUnseen.Ui.Tests.dll --console-publication-only` after building that project. Neither check constitutes live keyboard, AX freshness or mute playback acceptance.
