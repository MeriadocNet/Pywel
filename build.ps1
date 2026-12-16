$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    & .\prepare.ps1 -CoreOnly
    dotnet publish .\Editor\Pywel.csproj -c Release -r win-x64 -p:PywelPortable=true -o .\Editor\bin\portable
    if ($LASTEXITCODE -ne 0) { throw "Build failed" }
    Copy-Item -LiteralPath .\Editor\bin\portable\Pywel.exe -Destination .\CrimsonDesertEditor.exe -Force
    Get-Item -LiteralPath .\CrimsonDesertEditor.exe | Select-Object FullName,Length
} finally { Pop-Location }

