# Restore the matching CDSE data, then rebuild private game assets if requested.
[CmdletBinding(DefaultParameterSetName = 'Game')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Game')][string]$GamePath,
    [Parameter(Mandatory, ParameterSetName = 'Core')][switch]$CoreOnly,
    [string]$DataPath
)
$ErrorActionPreference = 'Stop'
$ref = '4d82239e88740faf481f9e5dd9ded4aa24c6e26f'
$baseUrl = "https://raw.githubusercontent.com/geonuz/crimson-desert-save-editor/$ref/resources/data"
$resources = Join-Path $PSScriptRoot 'vendor\resources'
$data = Join-Path $resources 'data'
if ($DataPath) { $DataPath = (Resolve-Path -LiteralPath $DataPath).Path }
if (!$CoreOnly) {
    $game = (Resolve-Path -LiteralPath $GamePath).Path
    if (!(Test-Path -LiteralPath (Join-Path $game '0008\0.pamt') -PathType Leaf)) {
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

function Invoke-AssetGenerator([string]$Project, [string]$OutputPath) {
    Write-Host "Building local assets with $Project"
    dotnet run --project (Join-Path $PSScriptRoot $Project) -c Release -- $game $OutputPath
    if ($LASTEXITCODE -ne 0) { throw "$Project failed." }
}

Invoke-AssetGenerator 'catalog\tools\Catalog.csproj' (Join-Path $PSScriptRoot 'catalog')
Invoke-AssetGenerator 'catalog\tools-skills\SkillTree.csproj' $PSScriptRoot
Invoke-AssetGenerator 'world\tools\GroundTiles.csproj' (Join-Path $PSScriptRoot 'world')
Invoke-AssetGenerator 'world\tools-nodes\Nodes.csproj' (Join-Path $PSScriptRoot 'world')
$exe = Join-Path $game 'bin64\CrimsonDesert.exe'
if (Test-Path -LiteralPath $exe -PathType Leaf) {
    try { & (Join-Path $PSScriptRoot 'tools\ImportGameIcon.ps1') -Executable $exe }
    catch { Write-Warning "Game icon unavailable. The fallback icon can be used. $_" }
}
Write-Host 'Local game assets prepared. Run .\build.ps1 to publish.'
