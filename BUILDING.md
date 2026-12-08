# Building KeyLens

## Prerequisites

- Windows 10 or 11, x64.
- Windows PowerShell 5.1 (`powershell.exe`).
- [.NET Framework 4.8 or later](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48), including its C# compiler and Windows desktop assemblies.
- Git if you want to clone the repository; downloading and extracting the source ZIP also works.

The build script invokes:

```text
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
```

The `v4.0.30319` directory name is normal for .NET Framework 4.8. This project uses the Windows .NET Framework compiler directly, without a solution file, a project file, NuGet, or `dotnet build`.

## Compile

From the repository root:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Outputs:

- `bin\KeyLens.exe`: the x64 desktop application, including worker, practice, and test modes.
- `bin\KeyLens.pdb`: optional debugging symbols. These are not needed to run the app and are excluded from the portable ZIP.

Run the app:

```powershell
.\bin\KeyLens.exe
```

Use another output folder:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutputDirectory '.\bin\custom build'
```

A relative output path is resolved against your current PowerShell directory. The default `bin` directory is resolved against the repository root.

The compiler references System, System.Core, System.Drawing, System.Windows.Forms, System.Xml, UIAutomationClient, UIAutomationTypes, and WindowsBase from the installed framework. It embeds `source\KeyLens.ico` and `source\KeyLens.manifest`.

## Build a portable release

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Package
```

For version 0.2.0 this produces:

```text
artifacts\KeyLens-v0.2.0-win-x64.zip
artifacts\KeyLens-v0.2.0-win-x64.zip.sha256
```

The ZIP contains only `KeyLens.exe` and `Read me.txt`. It does not bundle .NET Framework, so the destination computer needs the runtime. The build script does not sign the executable.

Verify an archive's checksum in PowerShell:

```powershell
Get-FileHash .\artifacts\KeyLens-v0.2.0-win-x64.zip -Algorithm SHA256
Get-Content .\artifacts\KeyLens-v0.2.0-win-x64.zip.sha256
```

## Run the self-tests

The executable is a GUI application, so use `Start-Process -Wait` to wait for a test to finish and obtain its exit code:

```powershell
$testRoot = Join-Path (Get-Location) 'test-results'
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
$report = Join-Path $testRoot 'self-test.txt'
$test = Start-Process -FilePath .\bin\KeyLens.exe -ArgumentList ('--self-test "{0}"' -f $report) -WindowStyle Hidden -Wait -PassThru
Get-Content -LiteralPath $report
if ($test.ExitCode -ne 0) { throw 'KeyLens self-tests failed.' }
```

These tests check hint labels, grid geometry, caption-label placement, XML messages, and the native x64 input structure. They do not click controls or reserve the normal app shortcuts.

## Run the interactive integration tests

Quit the regular KeyLens instance first to release its global shortcuts. Use a local, unlocked Windows desktop and leave the keyboard and mouse alone during the test. This test intentionally opens its practice window, changes focus, and sends input to that window. It cannot run reliably in a headless session.

```powershell
$testRoot = Join-Path (Get-Location) 'test-results'
$runFolder = Join-Path $testRoot ('integration-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runFolder -Force | Out-Null
$test = Start-Process -FilePath .\bin\KeyLens.exe -ArgumentList ('--integration-test "{0}"' -f $runFolder) -WindowStyle Hidden -Wait -PassThru
Get-Content -LiteralPath (Join-Path $runFolder 'integration-test.txt')
if ($test.ExitCode -ne 0) { throw 'KeyLens integration tests failed.' }
```

Each run needs a fresh directory. The test writes its report, practice markers, and a screenshot there. See [source/TESTING.txt](source/TESTING.txt) for coverage and verification limits.

## Troubleshooting

| Problem | What to check |
| --- | --- |
| Compiler not found | Check the framework path above and install or repair .NET Framework 4.8 using Microsoft's installer. The modern .NET SDK does not replace this prerequisite. |
| UIAutomation or WindowsBase reference missing | Check the framework's `WPF` subdirectory and repair the .NET Framework installation if needed. |
| Cannot overwrite KeyLens.exe | Quit the copy running from that output directory, or build with a different `-OutputDirectory`. |
| Script execution is disabled | Use the documented `powershell.exe -NoProfile -ExecutionPolicy Bypass -File ...` command. It does not change the persistent execution policy. Organization policies can still apply. |
| Integration test cannot register the shortcut | Quit the regular KeyLens instance and any app using Ctrl + Alt + Space before testing. |
| Integration test loses focus | Leave its practice window active and avoid interacting with other apps until the run ends. |
