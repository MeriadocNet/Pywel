#requires -Version 7.0
# Build the optional x64 backup plugin without any game or loader dependencies.
param([string]$Output = (Join-Path $PSScriptRoot 'PywelRewardGuard.asi'))
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Visual Studio with x64 C++ build tools and a Windows SDK is required to build Reward Guard.' }
$work = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('Pywel-guard-' + [guid]::NewGuid().ToString('N'))))
try {
    Copy-Item -LiteralPath (Join-Path $root 'guard/RewardGuard.cpp') -Destination $work.FullName
    Push-Location -LiteralPath $work.FullName
    try {
        $setup = Join-Path $vs 'Common7/Tools/VsDevCmd.bat'
        $build = 'call "' + $setup + '" -no_logo -arch=x64 -host_arch=x64 && cl.exe /nologo /std:c++20 /utf-8 /EHsc /O2 /W4 /MT /LD RewardGuard.cpp /link /Brepro /OUT:PywelRewardGuard.asi'
        & $env:ComSpec /d /c $build
        if ($LASTEXITCODE) { throw 'Reward Guard compile failed.' }
    } finally { Pop-Location }
    Copy-Item -LiteralPath (Join-Path $work.FullName 'PywelRewardGuard.asi') -Destination $Output -Force
} finally {
    if ($work.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath())) -and
        $work.Name.StartsWith('Pywel-guard-', [StringComparison]::Ordinal)) { $work.Delete($true) }
}
