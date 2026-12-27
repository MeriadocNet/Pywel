#requires -Version 7.0
# Build a GitHub source archive from known source directories only. Never
# recurse through a working copy that also contains saves or extracted assets.
[CmdletBinding()]
param([switch]$LocalTest)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$project = [xml](Get-Content -LiteralPath (Join-Path $root 'Editor/Pywel.csproj') -Raw)
$version = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if ($version -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+(?:-pre-release-[1-9][0-9]*)?\z') { throw 'Invalid editor version.' }
if ($LocalTest) { $dist = Join-Path $dist 'local' }
$label = if ($LocalTest) { "$version-mod-manager-local" } else { $version }
$archiveName = "Pywel-$label-source.zip"
$archivePath = Join-Path $dist $archiveName
$patterns = @(
    '.gitignore', 'README.md', 'build.ps1', 'prepare.ps1',
    'docs/images/pywel-map.png', 'docs/images/mod-manager-preview.svg', 'docs/graphics.md',
    'guard/RewardGuard.cpp', 'tools/BuildRewardGuard.ps1', 'tools/ImportGameIcon.ps1', 'tools/PackSource.ps1', 'tools/PackRelease.ps1',
    'Editor/*.cs', 'Editor/Pywel.csproj', 'Editor/Pywel.ico',
    'ui/*.css', 'ui/*.html', 'ui/*.js', 'examples/fog/*.svg',
    'Tests/*.cs', 'Tests/*.mjs', 'Tests/Tests.csproj',
    'world/*.md', 'catalog/*.md',
    'vendor/Directory.Build.props', 'vendor/Directory.Packages.props',
    'vendor/LICENSE', 'vendor/LICENSES.md', 'vendor/licenses/*.txt',
    'vendor/resources/data.sha256', 'vendor/src/CDSE.Core/packages.lock.json',
    'vendor/src/CDSE.Core/Archives/*.cs', 'vendor/src/CDSE.Core/Binary/*.cs',
    'vendor/src/CDSE.Core/Catalogs/*.cs', 'vendor/src/CDSE.Core/Saves/*.cs'
)
foreach ($folder in 'world/tools', 'world/tools-nodes', 'catalog/tools', 'catalog/tools-skills', 'vendor/src/CDSE.Core') {
    $patterns += "$folder/*.cs", "$folder/*.csproj"
}
$files = foreach ($pattern in $patterns) {
    $dir = Join-Path $root (Split-Path -Parent $pattern)
    $matchesInDir = Get-ChildItem -LiteralPath $dir -Filter (Split-Path -Leaf $pattern) -File -Force
    if (!$matchesInDir) { throw "Missing source: $pattern" }
    $matchesInDir
}
[void][IO.Directory]::CreateDirectory($dist)
$tmp = Join-Path $dist ([IO.Path]::GetRandomFileName())
try {
    $zip = [IO.Compression.ZipFile]::Open($tmp, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files | Sort-Object FullName -Unique) {
            $path = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\','/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $path)
        }
    } finally { $zip.Dispose() }
    [IO.File]::Move($tmp, $archivePath, $true)
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp }
}
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $dist -Force
$imageDir = Join-Path $dist 'docs/images'
[void][IO.Directory]::CreateDirectory($imageDir)
Copy-Item -LiteralPath (Join-Path $root 'docs/images/pywel-map.png') -Destination $imageDir -Force
Copy-Item -LiteralPath (Join-Path $root 'docs/images/mod-manager-preview.svg') -Destination $imageDir -Force
Copy-Item -LiteralPath (Join-Path $root 'docs/graphics.md') -Destination (Join-Path $dist 'docs') -Force
Get-FileHash -LiteralPath $archivePath, (Join-Path $dist 'README.md') -Algorithm SHA256 |
    ForEach-Object { '{0}  {1}' -f $_.Hash.ToLowerInvariant(), (Split-Path -Leaf $_.Path) } |
    Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
Get-Item -LiteralPath $archivePath | Select-Object FullName,Length
