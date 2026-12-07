$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot

dotnet restore (Join-Path $projectRoot "ObsidianDiary.sln")
dotnet build (Join-Path $projectRoot "ObsidianDiary.sln") -c Release
dotnet run --project (Join-Path $projectRoot "tests\ObsidianDiary.Core.Tests") `
    -c Release --no-build
