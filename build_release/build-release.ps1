param(
    [string]$Version
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

# Keep the asset name in sync with the version embedded in the portable executable.
[xml]$project = Get-Content -LiteralPath (Join-Path $repoRoot "CMD_BOX_GUI.csproj") -Raw
$projectVersion = "v$($project.Project.PropertyGroup.Version)"
if ($Version -and $Version -cne $projectVersion) {
    throw "Version $Version không khớp CMD_BOX_GUI.csproj ($projectVersion)."
}
$Version = $projectVersion

$publishDir = Join-Path $repoRoot "publish"
$outDir = Join-Path $publishDir "win-x64"
$exePath = Join-Path $outDir "CMD_BOX_GUI.exe"
$zipPath = Join-Path $publishDir "CMD_BOX_GUI-win-x64-$Version.zip"

if (Test-Path $publishDir) {
    Remove-Item -Recurse -Force $publishDir
}

Write-Host "==> Đang publish CMD_BOX_GUI ($Version, Release, win-x64)..." -ForegroundColor Cyan
dotnet publish CMD_BOX_GUI.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:IncludeAllContentForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $outDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish thất bại (mã thoát: $LASTEXITCODE)."
}

if (-not (Test-Path $exePath)) {
    throw "Không tìm thấy file đầu ra: $exePath"
}

$extraFiles = Get-ChildItem -Path $outDir | Where-Object { $_.Name -ne "CMD_BOX_GUI.exe" }
if ($extraFiles.Count -gt 0) {
    Write-Warning "Phát hiện tệp phụ trong $($outDir): $($extraFiles.Name -join ', ')"
}

Write-Host "==> Đang nén thành $zipPath..." -ForegroundColor Cyan
Compress-Archive -Path $exePath -DestinationPath $zipPath -Force

$exeMB = [math]::Round((Get-Item $exePath).Length / 1MB, 2)
$zipMB = [math]::Round((Get-Item $zipPath).Length / 1MB, 2)

Write-Host "✅ Hoàn tất!" -ForegroundColor Green
Write-Host "   EXE: $exePath ($exeMB MB)"
Write-Host "   ZIP: $zipPath ($zipMB MB)"
