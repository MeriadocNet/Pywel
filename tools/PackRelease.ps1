#requires -Version 7.0
# Stage only binaries, redistributable notices, the UI and matching source.
# The player builds game-derived maps, icons and tables locally on first run.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$project = [xml](Get-Content -Raw -LiteralPath (Join-Path $root 'Editor/Pywel.csproj'))
$version = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid release version.' }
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
& (Join-Path $PSScriptRoot 'PackSource.ps1')
$scratch = [IO.Directory]::CreateTempSubdirectory('Pywel-release-')
try {
    $staging = $scratch.FullName
    $stage = Join-Path $staging 'Pywel'
    foreach ($folder in 'ui','tools','docs','vendor/licenses','vendor/src/CDSE.Core/Saves') {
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
    foreach ($pattern in 'tools/PywelRewardGuard.asi','ui/*.html','ui/*.css','ui/*.js','vendor/licenses/*.txt','vendor/LICENSE','vendor/LICENSES.md',
        'vendor/src/CDSE.Core/Saves/ParcLayout.cs','vendor/src/CDSE.Core/Saves/SaveContainer.cs','docs/graphics.md','README.md') {
        foreach ($file in Get-ChildItem -Path (Join-Path $root $pattern) -File) {
            Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $stage ([IO.Path]::GetRelativePath($root,$file.FullName)))
        }
    }
    $readme = Join-Path $stage 'README.md'
    $remote = "https://github.com/MeriadocNet/Pywel"
    [IO.File]::WriteAllText($readme, [IO.File]::ReadAllText($readme).
        Replace('](./docs/graphics.md)', '](docs/graphics.md)').
        Replace('](./docs/images/', "]($remote/raw/v$version/docs/images/").
        Replace('](./', "]($remote/blob/v$version/"))
    $packages = (Get-Content -Raw -LiteralPath (Join-Path $root 'catalog/tools/obj/project.assets.json') | ConvertFrom-Json).packageFolders.PSObject.Properties.Name
    foreach ($notice in 'magick.net-q8-x64/15.0.0/Notice.txt','magick.net.core/15.0.0/Copyright.txt') {
        $path = $packages | ForEach-Object { Join-Path $_ $notice } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (!$path) { throw "Missing notice $notice" }
        Copy-Item -LiteralPath $path -Destination (Join-Path $stage ('vendor/licenses/Magick.NET-' + (Split-Path -Leaf $notice)))
    }
    $source = Join-Path $dist "Pywel-$version-source.zip"
    $archive = Join-Path $dist "Pywel-$version-win-x64.zip"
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
