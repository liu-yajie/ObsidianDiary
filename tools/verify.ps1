$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot

dotnet restore (Join-Path $projectRoot "ObsidianDiary.sln")
dotnet build (Join-Path $projectRoot "ObsidianDiary.sln") -c Release
dotnet format (Join-Path $projectRoot "ObsidianDiary.sln") `
    --verify-no-changes `
    --no-restore `
    --severity warn
dotnet run --project (Join-Path $projectRoot "tests\ObsidianDiary.Core.Tests") `
    -c Release --no-build
