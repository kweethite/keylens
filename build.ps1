param(
    [string]$OutputDirectory = '',
    [switch]$Package
)
$ErrorActionPreference = 'Stop'
if (!$OutputDirectory) { $OutputDirectory = Join-Path $PSScriptRoot 'bin' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
& (Join-Path $PSScriptRoot 'source\build.ps1') -OutputDirectory $OutputDirectory
if ($Package) {
    $artifacts = Join-Path $PSScriptRoot 'artifacts'
    [void][IO.Directory]::CreateDirectory($artifacts)
    $executable = Join-Path $OutputDirectory 'KeyLens.exe'
    $version = [Reflection.AssemblyName]::GetAssemblyName($executable).Version
    $versionText = '{0}.{1}.{2}' -f $version.Major, $version.Minor, $version.Build
    $archive = Join-Path $artifacts ('KeyLens-v' + $versionText + '-win-x64.zip')
    Compress-Archive -LiteralPath @($executable, (Join-Path $PSScriptRoot 'Read me.txt')) -DestinationPath $archive -Force
    $checksum = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath ($archive + '.sha256') -Value ($checksum + '  ' + [IO.Path]::GetFileName($archive)) -Encoding Ascii
    Write-Output ('Packaged ' + $archive)
    Write-Output ('SHA256 ' + $checksum)
}
