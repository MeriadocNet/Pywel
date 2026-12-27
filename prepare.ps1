# Restore the matching CDSE data, then rebuild private game assets if requested.
[CmdletBinding(DefaultParameterSetName = 'Game')]
param(
    [Parameter(ParameterSetName = 'Game')][string]$GamePath,
    [Parameter(Mandatory, ParameterSetName = 'Core')][switch]$CoreOnly,
    [string]$DataPath
)
$ErrorActionPreference = 'Stop'
$ref = '4d82239e88740faf481f9e5dd9ded4aa24c6e26f'
$baseUrl = "https://raw.githubusercontent.com/geonuz/crimson-desert-save-editor/$ref/resources/data"
$resources = Join-Path $PSScriptRoot 'vendor\resources'
$data = Join-Path $resources 'data'
if ($DataPath) { $DataPath = (Resolve-Path -LiteralPath $DataPath).Path }
if (!$CoreOnly -and $GamePath) {
    $game = (Resolve-Path -LiteralPath $GamePath).Path
    if ((Split-Path -Leaf $game) -in '0008','bin64') { $game = Split-Path -Parent $game }
    $tables = [IO.FileInfo]::new((Join-Path $game '0008\0.pamt'))
    if (!$tables.Exists -or $tables.Length -eq 0) {
        throw 'GamePath must point to the Crimson Desert installation folder containing 0008\0.pamt.'
    }
}

function Get-DataDigest([string]$File) {
    # Git may check out this JSON with CRLF. Hash its UTF-8 content with LF.
    $text = [IO.File]::ReadAllText($File).Replace([Environment]::NewLine, [string][char]10)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $hash = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))
        return [BitConverter]::ToString($hash).Replace('-', '')
    } finally { $sha.Dispose() }
}

function Restore-CoreFile([string]$Name, [string]$Expected) {
    $target = Join-Path $data $Name
    if (Test-Path -LiteralPath $target) {
        if ((Get-DataDigest $target) -ne $Expected) {
            throw "Different file already present: $target. Move it aside before restoring the pinned data."
        }
        return
    }
    $tmp = Join-Path $data ('.' + [guid]::NewGuid().ToString('N') + '.tmp')
    try {
        Write-Host "Restoring $Name"
        if ($DataPath) {
            Copy-Item -LiteralPath (Join-Path $DataPath $Name) -Destination $tmp
        } else {
            for ($attempt = 1; $attempt -le 3; $attempt++) {
                try {
                    Invoke-WebRequest -Uri "$baseUrl/$Name" -OutFile $tmp -UseBasicParsing -TimeoutSec 90
                    break
                } catch {
                    if ($attempt -eq 3) { throw }
                    Start-Sleep -Seconds $attempt
                }
            }
        }
        if ((Get-DataDigest $tmp) -ne $Expected) { throw "SHA-256 mismatch for $Name." }
        [IO.File]::Move($tmp, $target)
    } finally {
        if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp }
    }
}

[void][IO.Directory]::CreateDirectory($data)
foreach ($line in Get-Content -LiteralPath (Join-Path $resources 'data.sha256')) {
    if ($line -notmatch '^([a-f0-9]{64})  ([a-z_]+\.json)$') { throw "Invalid data manifest entry: $line" }
    Restore-CoreFile $Matches[2] $Matches[1]
}
Write-Host 'CDSE data verified.'
if ($CoreOnly) { return }

if (!$GamePath) {
    Write-Host 'Looking for Crimson Desert installations...'
    $lookup = & dotnet run --project (Join-Path $PSScriptRoot 'catalog/tools/Catalog.csproj') -c Release -- --find-game
    if ($LASTEXITCODE -ne 0) { throw "Game folder detection failed. Specify -GamePath to select a folder manually." }
    # Convert first, then enumerate the decoded array. In some PowerShell versions
    # wrapping the pipeline directly creates a single element containing every path.
    $decoded = ConvertFrom-Json -InputObject ([string]($lookup | Select-Object -Last 1))
    $locations = @(foreach ($location in $decoded) {
        if ($location -is [string] -and $location.Trim()) { $location }
    })
    if ($locations.Count -eq 0) {
        throw 'Crimson Desert was not found. Run .\prepare.ps1 -GamePath "D:\path\to\Crimson Desert" to select your installation.'
    }
    if ($locations.Count -gt 1) {
        $locations | ForEach-Object { Write-Host "  $_" }
        throw 'Multiple installations found. Use -GamePath with one of the folders shown above.'
    }
    $game = $locations[0]
    Write-Host "Using $game"
}

function Invoke-AssetGenerator([string]$Project, [string]$OutputPath) {
    Write-Host "Building local assets with $Project"
    dotnet run --project (Join-Path $PSScriptRoot $Project) -c Release -- $game $OutputPath
    if ($LASTEXITCODE -ne 0) { throw "$Project failed." }
}

function Get-GameTimestamp([string]$File) {
    $info = [IO.FileInfo]::new((Join-Path $game $File))
    if ($info.Exists -and $info.Length -gt 0) { return $info.LastWriteTimeUtc.Ticks }
    return 0
}
function Get-GameProfile {
    [ordered]@{
        game = $game
        tables = Get-GameTimestamp '0008/0.pamt'
        expansion = Get-GameTimestamp 'dlc/dlc_01/0008/0.pamt'
        client = Get-GameTimestamp 'bin64/CrimsonDesert.exe'
    } | ConvertTo-Json -Compress
}
if (!(Get-GameTimestamp '0008/0.pamt')) { throw 'Missing or empty game data file 0008/0.pamt.' }
$profileJson = Get-GameProfile
$setupId = [guid]::NewGuid().ToString('N')
$root = [IO.Path]::GetFullPath($PSScriptRoot)
$work = [IO.Path]::GetFullPath((Join-Path $root ('.pywel-setup-' + $setupId)))
if ((Test-Path -LiteralPath $work) -or [IO.Path]::GetDirectoryName($work) -ne $root) {
    throw 'Could not allocate an isolated preparation directory.'
}
$staging = Join-Path $work 'new'
[void][IO.Directory]::CreateDirectory($staging)
$prior = $env:PYWEL_BASE_ONLY
try {
    [IO.File]::WriteAllText((Join-Path $work 'profile.json'), $profileJson)
    foreach ($mode in 'base','expansion') {
        if ($mode -eq 'base') {
            $env:PYWEL_BASE_ONLY = '1'
            $target = $staging
        } else {
            if (!(Get-GameTimestamp 'dlc/dlc_01/0008/0.pamt')) { break }
            $env:PYWEL_BASE_ONLY = '0'
            $target = Join-Path $staging 'expansion'
            [void][IO.Directory]::CreateDirectory($target)
        }
        Write-Host "Preparing $mode"
        Invoke-AssetGenerator 'catalog\tools\Catalog.csproj' (Join-Path $target 'catalog')
        Invoke-AssetGenerator 'catalog\tools-skills\SkillTree.csproj' $target
        Invoke-AssetGenerator 'world\tools\GroundTiles.csproj' (Join-Path $target 'world')
        Invoke-AssetGenerator 'world\tools-nodes\Nodes.csproj' (Join-Path $target 'world')
    }
    if ($profileJson -ne (Get-GameProfile)) { throw 'Game files changed during setup. Run prepare.ps1 again.' }
    Write-Host 'Verifying and publishing generated assets...'
    Push-Location -LiteralPath $root
    try {
        & dotnet run --project (Join-Path $root 'catalog/tools/Catalog.csproj') -c Release -- --publish-assets $setupId
        if ($LASTEXITCODE -ne 0) { throw 'The generated game assets could not be published.' }
    } finally { Pop-Location }
} finally {
    $env:PYWEL_BASE_ONLY = $prior
    # Never remove a partial recovery or follow an unexpected directory link.
    if (Test-Path -LiteralPath $work) {
        $folder = Get-Item -LiteralPath $work -Force
        if (!$folder.PSIsContainer -or $folder.FullName -ne $work -or $folder.Parent.FullName -ne $root -or
            $folder.Name -ne ('.pywel-setup-' + $setupId) -or
            ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Test-Path -LiteralPath (Join-Path $work 'old'))) {
            Write-Warning "Keeping the recovery directory $work"
        } else {
            try { Remove-Item -LiteralPath $folder.FullName -Recurse -Force }
            catch { Write-Warning "Could not remove the staging directory $work. $_" }
        }
    }
}
$exe = Join-Path $game 'bin64\CrimsonDesert.exe'
if (Test-Path -LiteralPath $exe -PathType Leaf) {
    try { & (Join-Path $PSScriptRoot 'tools\ImportGameIcon.ps1') -Executable $exe }
    catch { Write-Warning "Game icon unavailable. The fallback icon can be used. $_" }
}
Write-Host 'Local game assets prepared. Run .\build.ps1 to publish.'
