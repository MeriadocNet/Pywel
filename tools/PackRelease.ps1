#requires -Version 7.0
# Stage only binaries, redistributable notices, the UI and matching source.
# The player builds game-derived maps, icons and tables locally on first run.
[CmdletBinding()]
param([switch]$LocalTest)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$project = [xml](Get-Content -Raw -LiteralPath (Join-Path $root 'Editor/Pywel.csproj'))
$version = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if ($version -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+(?:-pre-release-[1-9][0-9]*)?\z') { throw 'Invalid release version.' }
if ($LocalTest) { $dist = Join-Path $dist 'local' }
$label = if ($LocalTest) { "$version-mod-manager-local" } else { $version }
$icon = Join-Path $root 'ui/CrimsonDesert.ico'
$profile = Join-Path $root 'pywel-assets.json'
if (Test-Path -LiteralPath $profile -PathType Leaf) {
    $game = (Get-Content -LiteralPath $profile -Raw | ConvertFrom-Json).game
    $exe = Join-Path $game 'bin64/CrimsonDesert.exe'
    if (Test-Path -LiteralPath $exe -PathType Leaf) {
        & (Join-Path $PSScriptRoot 'ImportGameIcon.ps1') -Executable $exe
    }
}
if (!(Test-Path -LiteralPath $icon -PathType Leaf)) {
    throw 'Missing game icon. Run prepare.ps1 -GamePath or tools/ImportGameIcon.ps1 -Executable before packaging.'
}
& (Join-Path $root 'prepare.ps1') -CoreOnly
& (Join-Path $PSScriptRoot 'BuildRewardGuard.ps1')
& (Join-Path $PSScriptRoot 'PackSource.ps1') -LocalTest:$LocalTest
$scratch = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('Pywel-release-' + [guid]::NewGuid().ToString('N'))))
try {
    $staging = $scratch.FullName
    $stage = Join-Path $staging 'Pywel'
    foreach ($folder in 'ui','tools','docs/images','vendor/licenses','vendor/src/CDSE.Core/Saves','examples/fog') {
        [void][IO.Directory]::CreateDirectory((Join-Path $stage $folder))
    }
    function Publish-PywelComponent([string]$projectFile, [string]$component, [string[]]$properties = @()) {
        $out = Join-Path $staging $component
        dotnet publish (Join-Path $root $projectFile) -c Release -r win-x64 --self-contained false -p:DebugType=None -o $out @properties
        if ($LASTEXITCODE) { throw "Could not build $component." }
        if ($component -eq 'Editor') {
            Copy-Item -LiteralPath (Join-Path $out 'Pywel.exe') -Destination (Join-Path $stage 'CrimsonDesertEditor.exe')
            return
        }
        foreach ($file in Get-ChildItem -LiteralPath $out -File) {
            if ($file.Extension -notin '.exe','.dll','.json') { continue }
            $dest = Join-Path $stage "tools/$($file.Name)"
            if (Test-Path -LiteralPath $dest) {
                if ((Get-FileHash -LiteralPath $dest).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
                    throw "Mismatched shared library $($file.Name)"
                }
            } else { Copy-Item -LiteralPath $file.FullName -Destination $dest }
        }
    }
    Publish-PywelComponent 'Editor/Pywel.csproj' 'Editor' @('-p:PywelPortable=true')
    Publish-PywelComponent 'catalog/tools/Catalog.csproj' 'Catalog'
    Publish-PywelComponent 'catalog/tools-skills/SkillTree.csproj' 'SkillTree'
    Publish-PywelComponent 'world/tools/GroundTiles.csproj' 'GroundTiles'
    Publish-PywelComponent 'world/tools-nodes/Nodes.csproj' 'Nodes'
    foreach ($pattern in 'tools/PywelRewardGuard.asi','ui/*.html','ui/*.css','ui/*.js','examples/fog/*.svg','vendor/licenses/*.txt','vendor/LICENSE','vendor/LICENSES.md',
        'vendor/src/CDSE.Core/Saves/ParcLayout.cs','vendor/src/CDSE.Core/Saves/SaveContainer.cs','docs/graphics.md',
        'docs/images/mod-manager-preview.svg','README.md') {
        $dir = Join-Path $root (Split-Path -Parent $pattern)
        $files = Get-ChildItem -LiteralPath $dir -Filter (Split-Path -Leaf $pattern) -File
        if (!$files) { throw "Missing release file: $pattern" }
        foreach ($file in $files) {
            Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $stage ([IO.Path]::GetRelativePath($root,$file.FullName)))
        }
    }
    foreach ($required in 'CrimsonDesertEditor.exe','ui/index.html','ui/app.js','ui/mods.js','ui/mods-nexus.js',
        'ui/mods.css','ui/backup-list.js','ui/backup-list.css','tools/Catalog.exe','tools/GroundTiles.exe',
        'tools/SkillTree.exe','tools/Nodes.exe','vendor/licenses/SharpCompress.txt') {
        $item = Get-Item -LiteralPath (Join-Path $stage $required)
        if (!$item.Length) { throw "Invalid release file: $required" }
    }
    $readme = Join-Path $stage 'README.md'
    $remote = "https://github.com/MeriadocNet/Pywel"
    # Local builds need the matching sources. Do not point new files at an older tag.
    $content = [regex]::Replace([IO.File]::ReadAllText($readme), '\[([^\]\r\n]+)\]\(\./([^)\r\n]+)\)', {
        param($link)
        $text = $link.Groups[1].Value
        $relative = $link.Groups[2].Value
        if (Test-Path -LiteralPath (Join-Path $stage $relative)) { return "[$text]($relative)" }
        if ($relative.StartsWith('docs/images/')) { return "[$text]($remote/raw/v$version/$relative)" }
        if ($LocalTest) { return $text }
        return "[$text]($remote/blob/v$version/$relative)"
    })
    [IO.File]::WriteAllText($readme, $content)
    $packages = (Get-Content -Raw -LiteralPath (Join-Path $root 'catalog/tools/obj/project.assets.json') | ConvertFrom-Json).packageFolders.PSObject.Properties.Name
    foreach ($notice in 'magick.net-q8-x64/15.0.0/Notice.txt','magick.net.core/15.0.0/Copyright.txt') {
        $path = $packages | ForEach-Object { Join-Path $_ $notice } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (!$path) { throw "Missing notice $notice" }
        Copy-Item -LiteralPath $path -Destination (Join-Path $stage ('vendor/licenses/Magick.NET-' + (Split-Path -Leaf $notice)))
    }
    $source = Join-Path $dist "Pywel-$label-source.zip"
    $archive = Join-Path $dist "Pywel-$label-win-x64.zip"
    $temp = Join-Path $staging 'binary.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $temp, [IO.Compression.CompressionLevel]::Optimal, $false)
    Copy-Item -LiteralPath $temp -Destination $archive -Force
    Get-FileHash -LiteralPath $archive,$source,(Join-Path $dist 'README.md') -Algorithm SHA256 |
        ForEach-Object { '{0}  {1}' -f $_.Hash.ToLowerInvariant(), (Split-Path -Leaf $_.Path) } |
        Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
    Get-Item -LiteralPath $archive | Select-Object FullName,Length
} finally {
    if ($scratch.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath())) -and
        $scratch.Name.StartsWith('Pywel-release-', [StringComparison]::Ordinal)) {
        $scratch.Delete($true)
    }
}
