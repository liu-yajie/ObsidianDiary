$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
$output = Join-Path $projectRoot "dist\ObsidianDiary"

dotnet build (Join-Path $projectRoot "ObsidianDiary.sln") -c Release
dotnet run --project (Join-Path $projectRoot "tests\ObsidianDiary.Core.Tests") `
    -c Release --no-build
dotnet publish (Join-Path $projectRoot "src\ObsidianDiary.App\ObsidianDiary.App.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained false `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $output

Get-ChildItem -LiteralPath $output -Filter "*.pdb" -File |
    Remove-Item -Force
Get-ChildItem -LiteralPath $output -Filter "ObsidianDiary.*.exe" -File |
    Remove-Item -Force -ErrorAction SilentlyContinue

Write-Host "发布完成：$output\ObsidianDiary.exe"
