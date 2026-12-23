#requires -Version 7

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    dotnet run --project tools/PewPewBoomBoom.Release -- release @args
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
