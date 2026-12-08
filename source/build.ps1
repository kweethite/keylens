param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
$destination = Join-Path (Split-Path -Parent $source) 'bin'
if ($OutputDirectory) { $destination = [IO.Path]::GetFullPath($OutputDirectory) }
[void][IO.Directory]::CreateDirectory($destination)
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
if (!(Test-Path -LiteralPath $compiler)) { throw '.NET Framework 4.x C# compiler was not found.' }
$arguments = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/debug:pdbonly', '/warn:4',
    ('/out:' + (Join-Path $destination 'KeyLens.exe')),
    ('/win32manifest:' + (Join-Path $source 'KeyLens.manifest')),
    ('/win32icon:' + (Join-Path $source 'KeyLens.ico')),
    '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll', '/reference:System.Xml.dll',
    ('/reference:' + (Join-Path $wpf 'UIAutomationClient.dll')),
    ('/reference:' + (Join-Path $wpf 'UIAutomationTypes.dll')),
    ('/reference:' + (Join-Path $wpf 'WindowsBase.dll')))
$arguments += @(Get-ChildItem -LiteralPath $source -Filter '*.cs' | ForEach-Object FullName)
& $compiler $arguments
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
Write-Output ('Built ' + (Join-Path $destination 'KeyLens.exe'))
