[Setup]
#if defined(OrbitReferenceInstaller)
AppId={{9D0C49F7-4DB9-4FA0-9DBE-3D53B621EB43}
AppName=Worlds Yet Unseen Orbit Reference (Unqualified)
DefaultDirName={localappdata}\Programs\Worlds Yet Unseen Orbit Reference
DisableDirPage=yes
UsePreviousAppDir=no
OutputBaseFilename=WYU-Orbit-Reference-Unqualified-{#AppVersion}-win-x64
#elif defined(ModularCraftInstaller)
AppId={{BFB6C278-3FA5-493D-97C4-802DBBF3E24A}
AppName=WYU Modular Craft Prototype (Unqualified)
DefaultDirName={localappdata}\Programs\WYU Modular Craft Prototype
DisableDirPage=yes
UsePreviousAppDir=no
OutputBaseFilename=WYU-Modular-Craft-Unqualified-{#AppVersion}-win-x64
#elif defined(CookerQualificationInstaller)
AppId={{40CE197E-95D2-4F91-A3C4-8E00669643AF}
AppName=Worlds Yet Unseen Cooker Qualification
DefaultDirName={localappdata}\Programs\Worlds Yet Unseen Cooker Qualification
DisableDirPage=yes
UsePreviousAppDir=no
OutputBaseFilename=WYU-Cooker-Qualification-{#AppVersion}-win-x64
#elif defined(TwilightPreviewInstaller)
AppId={{0B385596-53E4-42F5-ACAD-279BFA78D5A1}
AppName=Worlds Yet Unseen Twilight Preview (Unqualified)
DefaultDirName={localappdata}\Programs\Worlds Yet Unseen Twilight Preview
DisableDirPage=yes
OutputBaseFilename=WYU-Twilight-Preview-Unqualified-{#AppVersion}-win-x64
#elif defined(R09Installer)
#if defined(IsolatedR09Installer)
AppId={{2E83075D-201F-4CFB-83F6-B2947F834E63}
AppName=Worlds Yet Unseen R09 Diagnostics
DefaultDirName={localappdata}\Programs\Worlds Yet Unseen R09 Diagnostics
#else
AppId={{1546F5A8-74AF-4D69-B06A-BEA3E8433DAE}
AppName=Worlds Yet Unseen R09
DefaultDirName={localappdata}\Programs\Worlds Yet Unseen R09
#endif
UsePreviousAppDir=no
OutputBaseFilename=WYU-R09-{#AppVersion}-win-x64
#else
AppId={{E7123057-A9B2-46C8-A611-40C1D5504964}
AppName=Worlds Yet Unseen Alpha
DefaultDirName={localappdata}\Programs\Worlds Yet Unseen Alpha
DefaultGroupName=Worlds Yet Unseen Alpha
OutputBaseFilename=WYU-Alpha-{#AppVersion}-win-x64
#endif
AppVersion={#AppVersion}
AppPublisher=Worlds Yet Unseen
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
OutputDir={#InstallerOutput}
UninstallDisplayIcon={app}\WorldsYetUnseen.Client.exe
SolidCompression=yes
Compression=lzma2
RestartApplications=no

[Files]
Source: "{#PayloadDirectory}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

#if defined(OrbitReferenceInstaller)
[Icons]
Name: "{userprograms}\Worlds Yet Unseen Orbit Reference (Unqualified)"; Filename: "{app}\WorldsYetUnseen.Client.exe"; WorkingDir: "{app}"
#elif defined(TwilightPreviewInstaller)
[Icons]
Name: "{userprograms}\Worlds Yet Unseen Twilight Preview (Unqualified)"; Filename: "{app}\WorldsYetUnseen.Client.exe"; Parameters: "--twilight-atlas-preview"; WorkingDir: "{app}"
#elif !defined(R09Installer) && !defined(CookerQualificationInstaller) && !defined(ModularCraftInstaller)
[Icons]
Name: "{userprograms}\Worlds Yet Unseen Alpha"; Filename: "{app}\WorldsYetUnseen.Client.exe"; WorkingDir: "{app}"
#endif
