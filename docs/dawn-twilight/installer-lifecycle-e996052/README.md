# Published Preview installer lifecycle — completed

Status: **PASSED, closed as an independent qualification record**. This record
applies to the exact published [e996052 prerelease](https://github.com/DaveBeusing/wyu/releases/tag/twilight-preview-0.1.1-e996052),
not a subsequent package, rendering candidate or production/default activation.
See [result.json](result.json) for source identities, digests and measured counts,
and [lifecycle.stdout.log](lifecycle.stdout.log) for the actual tester output.

## Installation

**PASSED.** All 209 payload files matched the manifest. The per-user Atlas
Preview shortcut opened the expected New World menu with the bundled runtime
and closed cleanly. The installer and manifest SHA-256 digests are respectively
`DF087D97A86B9C3A6349FA5330171BCE003A739F320B86FBDED916F6FA8E6F77`
and `5DCFE7FDC928329872E9531CB123FDDF14D0D6FE5087B39ED0377D934C4CB286`.

## Repair

**PASSED.** Removing the installed runtime configuration and reinstalling the
same published installer restored the full payload. Settings/save sentinels
remained byte-identical.

## Uninstallation

**PASSED.** Candidate program files, shortcut and uninstall registration were
removed; settings/save sentinels remained intact. The original installation was
then restored; the candidate was not left installed as an upgrade.

## Original-state preservation and recovery

**PASSED.** The user authorized testing in the current interactive, non-elevated
profile after temporary same-volume holding of the existing Preview and data.
Independent live read-only verification confirmed all 272 original files and
backups, 313 file/directory metadata and ACL entries, original shortcut, and
20 typed registry values plus ACL. All 36 recorded persistent activation values
were unchanged and unset. Generated test data remained separate from worlds.

There was one lifecycle tester execution: initial installation, one repair
reinstallation, and uninstallation. The first orchestration exited 1 when its
final registry `Set-Acl` reported that the key did not exist, after original file
restoration. A read-only check found the original registry values and exact ACL
already present. The same reviewed wrapper completed recovery-only mode with
exit 0 and full preservation verification, without replaying the installer test.
Both outcomes remain part of the evidence. The cause of the `Set-Acl` error and
a correction of that code path are not qualified by this successful recovery.

The private preservation inventory, profile-bound wrapper and journal are
retained locally; their relevant hashes are recorded without publishing user
paths, registry exports or world filenames. The public stdout redacts the local
profile prefix and normalizes CRLF to LF, as declared in `result.json`; other
content is unchanged. Windows bookkeeping outside
the named preservation scopes and crash/power-loss recovery are not qualified.

## Supporting rendering smoke and reviews

**PASSED, scoped smoke only.** The installed Direct far-horizon hardware route
produced seven sunrise and seven sunset checkpoints. Debug/DRED were enabled;
native shutdown reported one warning, zero errors/corruption/live children and
zero retained Preview objects. Stderr was empty. These measurements do not
establish frame-time, display, pixel-quality or installed flight qualification.

Independent code, tested menu/maintenance UX, security and original-state
preservation reviews passed. Source CI for PR #130 passed
[verified-groundwork-consumer](https://github.com/DaveBeusing/wyu/actions/runs/47212051346).
The later documentation PR's CI is separate from this historical runtime proof.

## Repeat policy and next development priority

Do not routinely reopen or repeat the complete installer lifecycle for unrelated
rendering analysis or documentation. Repeat it when a relevant change affects
the qualified installer/payload or lifecycle contract: packaging/runtime,
installation paths/AppID, shortcut/registration, repair/uninstall behavior or
data preservation. Repeat it when needed to qualify a correction of the registry
path above. A new rendering payload does not inherit this exact-binary proof;
assess its affected validation scope explicitly. Rendering-only work still needs
its rendering/provenance checks, but does not automatically require another full
install/repair/uninstall cycle when the lifecycle contract is unaffected.

Further development targets the **rendering handoff/retention blockade** recorded
in [WYU PR #131](https://github.com/DaveBeusing/wyu/pull/131), evidence head
`68fdd182a027195570261d7edae735fd157a018b`: both separate R09 arms fail the
unchanged Direct handoff guard with three retained Preview objects where the
maximum is two. The third object's identity and final zero settlement remain
unproven; this is not evidence of a GPU leak or a density-interval regression.
Preserve the guard, ownership, revision/resource and fence contracts while
diagnosing the owners and adding a deterministic handoff/final-settlement
regression. The existing parallel rendering work owns that implementation.

Installer lifecycle **PASSED** and rendering qualification **BLOCKED** are
independent statuses. The full #114/#42/#67 installed reference campaign remains
open; Groundwork #226 / WYU #121 dependencies remain intact. No default activation
or architectural switch follows from this record.
