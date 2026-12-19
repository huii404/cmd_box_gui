param(
    [string]$Version,
    [string]$Tag,
    [switch]$NoPublish,
    [switch]$SkipBuild,
    [switch]$Draft,
    [switch]$Prerelease,
    [switch]$DryRun,
    [string]$Notes,
    [string]$NotesFile,
    [string]$Target,
    [string]$Token
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

function Get-GitHubRepo {
    $remoteUrl = (git remote get-url origin 2>$null)
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($remoteUrl)) {
        throw "Không tìm thấy git remote 'origin'."
    }
    $remoteUrl = $remoteUrl.Trim()
    if ($remoteUrl -match 'github\.com[:/](?<owner>[^/]+)/(?<repo>[^/.]+?)(?:\.git)?$') {
        return "$($Matches.owner)/$($Matches.repo)"
    }
    throw "Remote 'origin' không phải repository GitHub hợp lệ: $remoteUrl"
}

function Get-PreviousReleaseTag {
    param([string]$ExcludeTag)
    $tags = git tag --sort=-creatordate 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $tags) { return $null }
    foreach ($t in $tags) {
        $name = $t.Trim()
        if ($name -and $name -ne $ExcludeTag -and $name -match '^(?:GUI_)?[vV]?\d+\.\d+\.\d+$') {
            return $name
        }
    }
    return $null
}

function New-ReleaseNotes {
    param(
        [string]$RepoSlug,
        [string]$ReleaseTag,
        [string]$AssetName,
        [double]$ZipSizeMB,
        [string]$Sha256,
        [string]$CustomNotes,
        [string]$CustomNotesFile
    )

    if ($CustomNotesFile) {
        if (-not (Test-Path -LiteralPath $CustomNotesFile)) {
            throw "Không tìm thấy file ghi chú: $CustomNotesFile"
        }
        return (Get-Content -LiteralPath $CustomNotesFile -Raw -Encoding UTF8).Trim()
    }
    if (-not [string]::IsNullOrWhiteSpace($CustomNotes)) {
        return $CustomNotes.Trim()
    }

    $prevTag = Get-PreviousReleaseTag -ExcludeTag $ReleaseTag
    $logArgs = @("log", "--no-merges", "--pretty=format:%s")
    if ($prevTag) {
        $logArgs += "$prevTag..HEAD"
    } else {
        $logArgs += "-n"
        $logArgs += "20"
    }

    $rawCommits = git @logArgs 2>$null
    $groups = [ordered]@{
        "feat"     = @{ Title = "Tính năng mới"; Items = [System.Collections.Generic.List[string]]::new() }
        "fix"      = @{ Title = "Sửa lỗi"; Items = [System.Collections.Generic.List[string]]::new() }
        "ui"       = @{ Title = "Giao diện (UI/UX)"; Items = [System.Collections.Generic.List[string]]::new() }
        "perf"     = @{ Title = "Hiệu năng"; Items = [System.Collections.Generic.List[string]]::new() }
        "refactor" = @{ Title = "Tái cấu trúc"; Items = [System.Collections.Generic.List[string]]::new() }
        "docs"     = @{ Title = "Tài liệu"; Items = [System.Collections.Generic.List[string]]::new() }
        "chore"    = @{ Title = "Bảo trì & Khác"; Items = [System.Collections.Generic.List[string]]::new() }
        "other"    = @{ Title = "Thay đổi khác"; Items = [System.Collections.Generic.List[string]]::new() }
    }

    if ($rawCommits) {
        foreach ($line in $rawCommits) {
            $msg = $line.Trim()
            if (-not $msg) { continue }

            $category = "other"
            $cleanMsg = $msg
            if ($msg -match '^(?:v?\d+\.\d+\.\d+\s+)?\[(?<type>[^\]]+)\]\s*(?<rest>.+)$') {
                $type = $Matches.type.ToLowerInvariant()
                $cleanMsg = $Matches.rest.Trim()
                switch -Regex ($type) {
                    '^(code|feat|feature)$' { $category = "feat" }
                    '^(bug|fix|error|hotfix)$' { $category = "fix" }
                    '^(ui|ux|style)$' { $category = "ui" }
                    '^(perf|performance)$' { $category = "perf" }
                    '^(refactor)$' { $category = "refactor" }
                    '^(docs|doc)$' { $category = "docs" }
                    '^(chore|build|ci|test)$' { $category = "chore" }
                    default { $category = "other" }
                }
            }
            $groups[$category].Items.Add("- $cleanMsg")
        }
    }

    $sb = [System.Text.StringBuilder]::new()
    [void]$sb.AppendLine("## Ghi chú phát hành $ReleaseTag")
    [void]$sb.AppendLine()

    $hasItems = $false
    foreach ($entry in $groups.Values) {
        if ($entry.Items.Count -gt 0) {
            $hasItems = $true
            [void]$sb.AppendLine("### $($entry.Title)")
            foreach ($item in $entry.Items) {
                [void]$sb.AppendLine($item)
            }
            [void]$sb.AppendLine()
        }
    }

    if (-not $hasItems) {
        [void]$sb.AppendLine("- Cập nhật và cải thiện độ ổn định.")
        [void]$sb.AppendLine()
    }

    [void]$sb.AppendLine("### Thông tin gói cài đặt")
    [void]$sb.AppendLine("- Tệp: ``$AssetName`` ($ZipSizeMB MB)")
    if ($Sha256) {
        [void]$sb.AppendLine("- SHA-256: ``$Sha256``")
    }
    if ($prevTag -and $RepoSlug) {
        [void]$sb.AppendLine()
        [void]$sb.AppendLine("**Full Changelog**: https://github.com/$RepoSlug/compare/$prevTag...$ReleaseTag")
    }

    return $sb.ToString().Trim()
}

function Get-GitHubToken {
    param([string]$ExplicitToken)
    if (-not [string]::IsNullOrWhiteSpace($ExplicitToken)) { return $ExplicitToken.Trim() }
    if (-not [string]::IsNullOrWhiteSpace($env:GITHUB_TOKEN)) { return $env:GITHUB_TOKEN.Trim() }
    if (-not [string]::IsNullOrWhiteSpace($env:GH_TOKEN)) { return $env:GH_TOKEN.Trim() }

    $secure = Read-Host -Prompt "Nhập GitHub Personal Access Token (quyền repo/contents:write)" -AsSecureString
    if (-not $secure -or $secure.Length -eq 0) {
        throw "Cần GitHub Token (hoặc cài đặt GitHub CLI 'gh' và đăng nhập) để đẩy release."
    }
    $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        return [System.Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr)
    } finally {
        [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
}

function Publish-WithGhCli {
    param(
        [string]$RepoSlug,
        [string]$ReleaseTag,
        [string]$ZipPath,
        [string]$Body,
        [string]$TargetBranch,
        [bool]$IsDraft,
        [bool]$IsPrerelease
    )

    $tempNotes = [System.IO.Path]::GetTempFileName()
    try {
        [System.IO.File]::WriteAllText($tempNotes, $Body, (New-Object System.Text.UTF8Encoding($false)))

        & gh release view $ReleaseTag --repo $RepoSlug *> $null
        if ($LASTEXITCODE -eq 0) {
            Write-Host "==> Release $ReleaseTag đã tồn tại, đang cập nhật ghi chú và ghi đè file zip..." -ForegroundColor Cyan
            $editArgs = @("release", "edit", $ReleaseTag, "--repo", $RepoSlug, "--title", $ReleaseTag, "--notes-file", $tempNotes)
            if ($IsDraft) { $editArgs += "--draft" } else { $editArgs += "--draft=false" }
            if ($IsPrerelease) { $editArgs += "--prerelease" } else { $editArgs += "--prerelease=false" }
            & gh @editArgs
            if ($LASTEXITCODE -ne 0) { throw "gh release edit thất bại (mã thoát: $LASTEXITCODE)." }

            & gh release upload $ReleaseTag $ZipPath --repo $RepoSlug --clobber
            if ($LASTEXITCODE -ne 0) { throw "gh release upload thất bại (mã thoát: $LASTEXITCODE)." }
        } else {
            Write-Host "==> Đang tạo release $ReleaseTag bằng GitHub CLI..." -ForegroundColor Cyan
            $createArgs = @("release", "create", $ReleaseTag, $ZipPath, "--repo", $RepoSlug, "--title", $ReleaseTag, "--notes-file", $tempNotes)
            if ($TargetBranch) { $createArgs += @("--target", $TargetBranch) }
            if ($IsDraft) { $createArgs += "--draft" }
            if ($IsPrerelease) { $createArgs += "--prerelease" }
            & gh @createArgs
            if ($LASTEXITCODE -ne 0) { throw "gh release create thất bại (mã thoát: $LASTEXITCODE)." }
        }
    } finally {
        Remove-Item -LiteralPath $tempNotes -Force -ErrorAction SilentlyContinue
    }
}

function Publish-WithRestApi {
    param(
        [string]$RepoSlug,
        [string]$ReleaseTag,
        [string]$ZipPath,
        [string]$Body,
        [string]$TargetBranch,
        [bool]$IsDraft,
        [bool]$IsPrerelease,
        [string]$ApiToken
    )

    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $headers = @{
        "Authorization"        = "Bearer $ApiToken"
        "Accept"               = "application/vnd.github+json"
        "X-GitHub-Api-Version" = "2022-11-28"
        "User-Agent"           = "CMD-BOX-GUI-ReleaseScript"
    }

    $assetName = [System.IO.Path]::GetFileName($ZipPath)
    $baseApi = "https://api.github.com/repos/$RepoSlug"
    $release = $null

    try {
        $release = Invoke-RestMethod -Method Get -Uri "$baseApi/releases/tags/$ReleaseTag" -Headers $headers -ErrorAction Stop
    } catch {
        $statusCode = $null
        if ($_.Exception.Response -and $_.Exception.Response.StatusCode) {
            $statusCode = [int]$_.Exception.Response.StatusCode
        }
        if ($statusCode -ne 404) {
            throw "Không thể kiểm tra release $ReleaseTag trên GitHub: $($_.Exception.Message)"
        }
    }

    $payloadObj = @{
        tag_name   = $ReleaseTag
        name       = $ReleaseTag
        body       = $Body
        draft      = $IsDraft
        prerelease = $IsPrerelease
    }
    if (-not $release -and $TargetBranch) {
        $payloadObj.target_commitish = $TargetBranch
    }
    $payloadBytes = [System.Text.Encoding]::UTF8.GetBytes(($payloadObj | ConvertTo-Json -Depth 5))

    if ($release) {
        Write-Host "==> Release $ReleaseTag đã tồn tại, đang cập nhật ghi chú..." -ForegroundColor Cyan
        $release = Invoke-RestMethod -Method Patch -Uri "$baseApi/releases/$($release.id)" -Headers $headers `
            -ContentType "application/json; charset=utf-8" -Body $payloadBytes

        $existingAsset = $release.assets | Where-Object { $_.name -eq $assetName }
        foreach ($asset in $existingAsset) {
            Write-Host "==> Xóa asset cũ: $($asset.name)" -ForegroundColor Yellow
            Invoke-RestMethod -Method Delete -Uri "$baseApi/releases/assets/$($asset.id)" -Headers $headers | Out-Null
        }
    } else {
        Write-Host "==> Đang tạo release $ReleaseTag qua GitHub REST API..." -ForegroundColor Cyan
        $release = Invoke-RestMethod -Method Post -Uri "$baseApi/releases" -Headers $headers `
            -ContentType "application/json; charset=utf-8" -Body $payloadBytes
    }

    $encodedName = [System.Uri]::EscapeDataString($assetName)
    $uploadUrl = "https://uploads.github.com/repos/$RepoSlug/releases/$($release.id)/assets?name=$encodedName"
    Write-Host "==> Đang tải lên $assetName..." -ForegroundColor Cyan
    $uploaded = Invoke-RestMethod -Method Post -Uri $uploadUrl -Headers $headers `
        -ContentType "application/zip" -InFile $ZipPath

    Write-Host "   Release URL: $($release.html_url)" -ForegroundColor Green
    Write-Host "   Asset URL:   $($uploaded.browser_download_url)" -ForegroundColor Green
}

# Đồng bộ phiên bản từ CMD_BOX_GUI.csproj
[xml]$project = Get-Content -LiteralPath (Join-Path $repoRoot "CMD_BOX_GUI.csproj") -Raw
$rawVersion = "$($project.Project.PropertyGroup.Version)".Trim()
$projectVersion = "v$rawVersion"
if ($Version -and $Version -cne $projectVersion) {
    throw "Version $Version không khớp CMD_BOX_GUI.csproj ($projectVersion)."
}
$Version = $projectVersion
if ([string]::IsNullOrWhiteSpace($Tag)) {
    $Tag = "GUI_V$rawVersion"
}

$publishDir = Join-Path $repoRoot "publish"
$outDir = Join-Path $publishDir "win-x64"
$exePath = Join-Path $outDir "CMD_BOX_GUI.exe"
$assetName = "CMD_BOX_GUI-win-x64-$Version.zip"
$zipPath = Join-Path $publishDir $assetName

if (-not $SkipBuild) {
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
} else {
    if (-not (Test-Path -LiteralPath $zipPath)) {
        throw "Không tìm thấy file zip để bỏ qua bước build: $zipPath"
    }
    Write-Host "==> Bỏ qua build, dùng file zip sẵn có: $zipPath" -ForegroundColor Yellow
}

$exeMB = if (Test-Path -LiteralPath $exePath) { [math]::Round((Get-Item $exePath).Length / 1MB, 2) } else { $null }
$zipMB = [math]::Round((Get-Item $zipPath).Length / 1MB, 2)
$zipSha256 = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()

Write-Host "==> Hoàn tất đóng gói!" -ForegroundColor Green
if ($null -ne $exeMB) { Write-Host "   EXE: $exePath ($exeMB MB)" }
Write-Host "   ZIP: $zipPath ($zipMB MB)"
Write-Host "   TAG: $Tag"
Write-Host "   SHA-256: $zipSha256"

if (-not $NoPublish -or $DryRun) {
    $repoSlug = Get-GitHubRepo

    # Đồng bộ tag từ origin để tính đúng khoảng commit cho ghi chú phát hành
    if (-not $DryRun) {
        git fetch --tags --quiet 2>$null | Out-Null
    }

    $dirty = git status --porcelain 2>$null
    if ($dirty) {
        Write-Warning "Working tree đang có thay đổi chưa commit. Ghi chú phát hành chỉ lấy từ các commit đã có trong HEAD."
    }

    if ([string]::IsNullOrWhiteSpace($Target)) {
        $branch = (git rev-parse --abbrev-ref HEAD 2>$null)
        if ($branch -and $branch.Trim() -ne "HEAD") {
            $Target = $branch.Trim()
        }
    }

    $releaseNotes = New-ReleaseNotes -RepoSlug $repoSlug -ReleaseTag $Tag -AssetName $assetName `
        -ZipSizeMB $zipMB -Sha256 $zipSha256 -CustomNotes $Notes -CustomNotesFile $NotesFile

    if ($DryRun) {
        Write-Host ""
        Write-Host "========== DRY RUN (không push lên GitHub) ==========" -ForegroundColor Magenta
        Write-Host "Repo:   $repoSlug"
        Write-Host "Tag:    $Tag"
        Write-Host "Target: $Target"
        Write-Host "Asset:  $assetName ($zipMB MB)"
        Write-Host "Draft:  $($Draft.IsPresent) | Prerelease: $($Prerelease.IsPresent)"
        Write-Host "--- Release Notes ---" -ForegroundColor Cyan
        Write-Host $releaseNotes
        Write-Host "=====================================================" -ForegroundColor Magenta
        return
    }

    $ghCmd = Get-Command gh -ErrorAction SilentlyContinue
    $useGh = $false
    if ($ghCmd -and [string]::IsNullOrWhiteSpace($Token)) {
        & gh auth status *> $null
        if ($LASTEXITCODE -eq 0) {
            $useGh = $true
        }
    }

    if ($useGh) {
        Publish-WithGhCli -RepoSlug $repoSlug -ReleaseTag $Tag -ZipPath $zipPath -Body $releaseNotes `
            -TargetBranch $Target -IsDraft $Draft.IsPresent -IsPrerelease $Prerelease.IsPresent
    } else {
        $apiToken = Get-GitHubToken -ExplicitToken $Token
        Publish-WithRestApi -RepoSlug $repoSlug -ReleaseTag $Tag -ZipPath $zipPath -Body $releaseNotes `
            -TargetBranch $Target -IsDraft $Draft.IsPresent -IsPrerelease $Prerelease.IsPresent -ApiToken $apiToken
    }

    Write-Host "==> Đã phát hành $Tag lên GitHub Releases ($repoSlug)!" -ForegroundColor Green
}
