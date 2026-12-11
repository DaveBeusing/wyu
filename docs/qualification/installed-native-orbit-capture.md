# Registered installed EXE Orbit capture

The [11 December installed reference checkpoint](installed-orbit-reference-2026-12-11.md)
records the separate-identity cohort and its actual four-arm 1080 Vertex result.
It establishes 6420 full-known native frames, not full reference/performance acceptance.

Capture-NativeOrbitSmoke.ps1 retains its existing source-DLL mode and four-arm default.
The Installed parameter set instead requires the actual WorldsYetUnseen.Client.exe,
InstallerManifest and ExpectedInstallerManifestSha256. It launches that EXE directly inside
the existing suspended Windows Job, with the install directory as its working directory;
it does not run an installed DLL through an external dotnet runtime.

The approved manifest is read, hashed and parsed from the same bounded byte buffer. Known
installer identity, complete payload hashes, actual client/renderer informational revisions,
bundled-runtime metadata and observed matching HKCU/Inno registration are checked.
Registration is an observed declaration, not proof that installer lifecycle tests ran.
ConsumerMode=RegisteredInstalledExe and Installed=true identify the selected cohort;
InstalledLifecycleQualified=false and Qualification=BLOCKED retain that distinction.

Before launch a bounded lease holds existing authenticated payload files against write/delete
and directory identities against rename/delete. It remains through owned child cleanup and
complete post-cleanup inventory checks. Directory sharing allows unrelated writes. Transient
directory additions and actual loaded module paths are not authenticated by this mechanism.
Acquisition and launch failures release retained handles through bounded cleanup.

Every successful wrapper requires a same-buffer strict receipt with exactly one positive
Int32 ProcessId, then binds every native frame to that launched process. Missing, duplicate,
zero, negative, string or malformed PID declarations fail closed. Native capture runtime and
source identities must match the installed cohort. All prior world, opacity, Oracle, grouping,
reference-extent, environment, deadline, output and fence/resource guards remain.

The focused checks are Test-NativeOrbitInstalledProvenance.ps1 and the existing
Test-NativeOrbitSmokeAdapter.ps1 -ChildCustody. They cover synthetic manifest/payload/
registration declarations and real bounded non-GPU process fixtures. Their source is not an
installation or execution result. Actual installed native capture needs a separately verified
cohort and coordinated run; accepted package/installer availability is not repeated here.

This change supplies an adapter for the remaining installed A/B/A/C reference work. It does
not itself qualify an installed campaign, lifecycle, CPU/GPU/display endpoint or new renderer
revision. In particular, d4cf29e is not admitted to the c037/4580-only supplemental Oracle
proof. Historical R09 overruns, full reference acceptance and #214/#226 remain NO-GO.
## Targeted execution checkpoint · 11 December 2026

Against WYU master b79cb5c, the focused synthetic provenance/lease test passed 45
negative controls. The adapter test also passed strict PID controls, actual direct-EXE
argument/working-directory forwarding, inherited-pipe descendant cleanup and rejection
of an exit-zero worker missing its child receipt. No WYU renderer or installed payload
was executed. Earlier fixture failures are retained locally; the corrected synthetic
nested payload uses the same object-record type as parsed manifest entries. Required
consumer CI already invokes the adapter with -ChildCustody, including these lease controls.
These results establish adapter behavior, not installed reference acceptance.

## Separate unqualified Orbit reference identity

The explicit consumer switch -OrbitReferenceInstaller selects a separate installer,
application directory and Start-menu shortcut named Worlds Yet Unseen Orbit Reference
(Unqualified). Its fixed AppId is {9D0C49F7-4DB9-4FA0-9DBE-3D53B621EB43}; existing
Alpha, R09, isolated R09, Twilight and cooker registrations are not reused. All other
installer modes are mutually exclusive with this switch; default selection is unchanged.

The filename is WYU-Orbit-Reference-Unqualified-<version>-win-x64.exe and its authenticated
manifest must contain diagnosticOrbitReference=true. The installed reader rejects a
missing, false or non-boolean marker, a marker on another installer identity, and
conflicting diagnostic-mode markers. Complete payload, actual source/runtime identity,
observed registration, custody, extent and Oracle checks remain mandatory.

This identity supplies a destination for a separately verified reference cohort. It
does not admit a renderer revision, qualify an installer lifecycle or complete the
installed A/B/A/C reference campaign. Current master package pins and d4cf29e Oracle
restrictions remain unchanged. The focused existing synthetic test also checks the
actual Inno identity/shortcut, mode forwarding and early mutual-exclusion guards;
execution results and an actual installer build must be recorded separately.
