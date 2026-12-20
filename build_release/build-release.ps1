#requires -Version 7.2
[CmdletBinding()]
param(
    [string]$Version, [string]$Tag, [string]$Target,
    [switch]$NoPublish, [switch]$SkipBuild, [switch]$SkipTests,
    [switch]$DryRun, [switch]$Overwrite, [switch]$Draft, [switch]$Prerelease,
    [string]$Notes, [string]$NotesFile, [string]$Token
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$timer = [Diagnostics.Stopwatch]::StartNew()
$flags = @{}
foreach ($key in 'Draft','Prerelease') {
    if ($PSBoundParameters.ContainsKey($key)) { $flags[$key.ToLowerInvariant()] = [bool]$PSBoundParameters[$key] }
}

function Invoke-GitChecked {
    $result = & git @args
    if ($LASTEXITCODE) { throw "Git failed: git $args" }
    return $result
}

function Get-ReleaseToken {
    foreach ($value in $Token,$env:GH_TOKEN,$env:GITHUB_TOKEN) {
        if ($value -and $value.Trim()) { return $value.Trim() }
    }
    if (Get-Command gh -ErrorAction SilentlyContinue) {
        $value = gh auth token --hostname github.com 2>$null
        if (!$LASTEXITCODE -and $value) { return $value.Trim() }
    }
    if (Test-Path -LiteralPath .env) {
        foreach ($line in Get-Content -LiteralPath .env) {
            if ($line -match '^\s*(?:export\s+)?(?:GH_TOKEN|GITHUB_TOKEN)\s*=\s*(.+)$') {
                $value = $Matches[1].Trim().Trim('"',"'")
                if ($value) { return $value }
            }
        }
    }
    $value = Read-Host 'GitHub token' -MaskInput
    if (!$value) { throw 'Thiếu GitHub token.' }
    return $value
}

function Invoke-ReleaseApi($Method, $Route, $Payload, $File) {
    $options = @{
        Method = $Method
        Headers = @{ Authorization = "Bearer $apiToken"; Accept = 'application/vnd.github+json' }
        Uri = "https://api.github.com/repos/$repo$Route"
        ErrorAction = 'Stop'
        TimeoutSec = 300
    }
    if ($File) {
        $options.Uri = "https://uploads.github.com/repos/$repo$Route"
        $options.InFile = $File
        $options.ContentType = 'application/zip'
    } elseif ($Payload) {
        $options.Body = [Text.Encoding]::UTF8.GetBytes(($Payload | ConvertTo-Json -Depth 6))
        $options.ContentType = 'application/json; charset=utf-8'
    }
    Invoke-RestMethod @options
}

function Find-Release {
    # Include drafts, which may have no Git tag yet.
    for ($page = 1; ; $page++) {
        $batch = Invoke-ReleaseApi GET "/releases?per_page=100&page=$page"
        $found = @($batch | Where-Object tag_name -CEQ $Tag)
        if ($found.Count -gt 1) { throw "Nhiều release cùng tag $Tag." }
        if ($found.Count) { return $found[0] }
        if ($batch.Count -lt 100) { return }
    }
}

function Assert-Source {
    if (Invoke-GitChecked status --porcelain) { throw 'Còn thay đổi chưa commit. Dùng -NoPublish để build local.' }
    if ((Invoke-GitChecked rev-parse HEAD) -ne $sha) { throw 'HEAD đã thay đổi.' }
    $refs = @(Invoke-GitChecked ls-remote origin "refs/heads/$branch" "refs/tags/$Tag" "refs/tags/$Tag^{}")
    $remote = @{}
    foreach ($line in $refs) {
        $hash,$ref = $line -split '\s+',2
        $remote[$ref] = $hash
    }
    if ($remote["refs/heads/$branch"] -ne $sha) { throw "origin/$branch chưa trùng HEAD $sha." }
    $tagHash = $remote["refs/tags/$Tag^{}"] ?? $remote["refs/tags/$Tag"]
    if ($tagHash -and $tagHash -ne $sha) { throw "$Tag trỏ đến commit khác." }
}

function Publish-Package($release, $body) {
    $metadata = @{ name = $Tag; body = $body }
    foreach ($k in $flags.Keys) { $metadata[$k] = $flags[$k] }
    if (!$release) {
        $release = Invoke-ReleaseApi POST '/releases' @{
            tag_name = $Tag; name = $Tag; draft = $true; target_commitish = $sha
        }
        $metadata.draft = [bool]$Draft
    } elseif ($release.draft) {
        $metadata.target_commitish = $sha
    }
    $route = "/releases/$($release.id)"
    $old = $release.assets | Where-Object name -CEQ $assetName
    $id = [guid]::NewGuid().ToString('N')
    $pending = "pending-$id.zip"
    $new = Invoke-ReleaseApi POST "$route/assets?name=$pending" -File $zipPath
    if (!$new.id -or $new.state -ne 'uploaded' -or $new.size -ne $bytes -or $new.digest -ne "sha256:$digest") {
        throw "Upload chưa xác minh được. Kiểm tra $pending trên GitHub."
    }
    $saved = $false
    $renamed = $false
    try {
        if ($old) {
            $null = Invoke-ReleaseApi PATCH "/releases/assets/$($old.id)" @{ name = "backup-$id.zip" }
            $saved = $true
        }
        $null = Invoke-ReleaseApi PATCH "/releases/assets/$($new.id)" @{ name = $assetName }
        $renamed = $true
        $result = Invoke-ReleaseApi PATCH $route $metadata
    } catch {
        $failure = $_
        # Never delete either copy if the server response is ambiguous.
        try {
            if ($renamed) { $null = Invoke-ReleaseApi PATCH "/releases/assets/$($new.id)" @{ name = $pending } }
            if ($saved) { $null = Invoke-ReleaseApi PATCH "/releases/assets/$($old.id)" @{ name = $assetName } }
        } catch { Write-Warning "Kiểm tra hai asset của $Tag trên GitHub: $_" }
        throw $failure
    }
    if ($saved) {
        try { $null = Invoke-ReleaseApi DELETE "/releases/assets/$($old.id)" }
        catch { Write-Warning "Đã phát hành, còn backup-$id.zip trên GitHub." }
    }
    Write-Host "GitHub: $($result.html_url)"
}

function Test-Package($path) {
    if ((Get-Item -LiteralPath $path).Length -gt 256MB) { throw 'ZIP vượt 256 MiB.' }
    $archive = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        $entry = $archive.GetEntry('CMD_BOX_GUI.exe')
        if ($archive.Entries.Count -ne 1 -or !$entry -or $entry.Length -le 0 -or $entry.Length -gt 256MB) {
            throw 'ZIP không tương thích với AppUpdateService.'
        }
        $stream = $entry.Open()
        try { return (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
    } finally { $archive.Dispose() }
}

function Invoke-Release {
    $project = 'CMD_BOX_GUI.csproj'
    $raw = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version.Trim()
    if ($raw -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') { throw "Version không hợp lệ: $raw" }
    if ($Version -and $Version -cne "v$raw") { throw 'Version không khớp csproj.' }
    if ($Tag -and $Tag -cne "GUI_V$raw") { throw 'Tag không khớp csproj.' }
    $Tag = "GUI_V$raw"
    $assetName = "CMD_BOX_GUI-win-x64-v$raw.zip"
    $base = Join-Path $root "publish/v$raw"
    $zipPath = Join-Path $base $assetName
    $manifest = Join-Path $base 'package.json'
    if ($Notes -and $NotesFile) { throw 'Chỉ chọn -Notes hoặc -NotesFile.' }
    $text = $Notes
    if (!$text) {
        $file = $NotesFile ? $NotesFile : "build_release/notes/v$raw.md"
        $text = Get-Content -LiteralPath $file -Raw -Encoding utf8
    }
    if ([string]::IsNullOrWhiteSpace($text)) { throw 'Ghi chú phát hành trống.' }
    $sha = Invoke-GitChecked rev-parse HEAD
    $branch = Invoke-GitChecked branch --show-current
    if ($Target -and $Target -cne $branch -and $Target -cne $sha) { throw 'Target phải là nhánh hiện tại hoặc SHA của HEAD.' }
    $dirty = [bool](Invoke-GitChecked status --porcelain)
    Write-Host "$Tag | $branch | $sha | dirty=$dirty"
    if ($DryRun) {
        Write-Host "DRY RUN | $zipPath | Draft=$Draft | Prerelease=$Prerelease"
        Write-Host $text
        Write-Host 'Dung lượng và SHA-256 được thêm sau khi đóng gói.'
        return
    }
    $null = Get-Command dotnet
    $sdk = dotnet --version
    if ($LASTEXITCODE -or [int]($sdk.Split('.')[0]) -lt 10) { throw 'Cần .NET SDK 10 trở lên.' }
    if (!$SkipTests) { $ffmpeg = (Get-Command ffmpeg -CommandType Application).Source }
    if (!$NoPublish) {
        if (!$branch) { throw 'Cần checkout một nhánh trước khi phát hành.' }
        $origin = Invoke-GitChecked remote get-url origin
        if ($origin -notmatch '^(?:https://github\.com/|git@github\.com:|ssh://git@github\.com/)([\w.-]+/[\w.-]+?)(?:\.git)?/?$') {
            throw 'Origin GitHub không hợp lệ.'
        }
        $repo = $Matches[1]
        Assert-Source
        $apiToken = Get-ReleaseToken
        $info = Invoke-ReleaseApi GET ''
        if (!$info.permissions.push) { throw "Thiếu quyền ghi $repo." }
        $release = Find-Release
        if ($release -and !$Overwrite) { throw "$Tag đã tồn tại. Dùng -Overwrite để thay gói cùng commit." }
    }
    if ($SkipTests) { Write-Warning 'Đã bỏ qua kiểm thử.' }
    else {
        dotnet run --project tests/Regression -c Release -- $ffmpeg
        if ($LASTEXITCODE) { throw 'Regression thất bại.' }
        Write-Host 'Regression PASS'
    }
    $build = [Diagnostics.Stopwatch]::StartNew()
    if (!$SkipBuild) {
        $stage = Join-Path $base ([guid]::NewGuid().ToString('N'))
        $out = Join-Path $stage 'win-x64'
        $exe = Join-Path $out 'CMD_BOX_GUI.exe'
        $package = Join-Path $stage $assetName
        dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=false -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o $out
        if ($LASTEXITCODE) { throw 'dotnet publish thất bại.' }
        $files = @(Get-ChildItem -LiteralPath $out -Force)
        if ($files.Count -ne 1 -or !(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Kiểm tra tệp phụ trong $out." }
        $v = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
        if ("$($v.FileMajorPart).$($v.FileMinorPart).$($v.FileBuildPart)" -ne $raw) { throw 'Sai phiên bản EXE.' }
        Compress-Archive -LiteralPath $exe -DestinationPath $package -CompressionLevel Optimal
        $exeHash = Test-Package $package
        if ($exeHash -ne (Get-FileHash -LiteralPath $exe).Hash) { throw 'EXE trong ZIP không khớp.' }
        $hash = (Get-FileHash -LiteralPath $package).Hash
        $record = @{ sha = $sha; dirty = $dirty; digest = $hash; exe = $exeHash; tag = $Tag }
        $record | ConvertTo-Json | Set-Content -LiteralPath "$stage/package.json" -Encoding utf8
        [IO.File]::Move($package,$zipPath,$true)
        [IO.File]::Move("$stage/package.json",$manifest,$true)
        [IO.File]::Delete($exe)
        [IO.Directory]::Delete($out)
        [IO.Directory]::Delete($stage)
    } else {
        $record = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
        if ($record.sha -ne $sha -or $record.tag -cne $Tag -or (!$NoPublish -and $record.dirty -ne $false) -or
            (Test-Package $zipPath) -ne $record.exe) { throw 'Gói cũ không khớp mã nguồn. Hãy build lại.' }
    }
    $digest = (Get-FileHash -LiteralPath $zipPath).Hash.ToLowerInvariant()
    if ($digest -ne $record.digest) { throw 'SHA-256 của ZIP không khớp.' }
    $bytes = (Get-Item -LiteralPath $zipPath).Length
    $build.Stop()
    $body = @(
        $text.Trim()
        ''
        '### Thông tin gói tải về'
        "- $assetName ($([math]::Round($bytes / 1MB,2)) MiB)"
        "- SHA-256: $digest"
        "- Commit: $sha"
    ) -join [Environment]::NewLine
    if ($dirty -or $record.dirty) { $body += [Environment]::NewLine + '- Bản local có thay đổi chưa commit.' }
    $body | Set-Content -LiteralPath "$base/release.md" -Encoding utf8
    Write-Host "$zipPath | $bytes bytes | SHA-256 $digest"
    Write-Host "Build/package: $($build.Elapsed)"
    if (!$NoPublish) {
        Assert-Source
        $current = Find-Release
        if ($current.id -ne $release.id -or $current.updated_at -ne $release.updated_at) { throw 'Release đã thay đổi. Chạy lại.' }
        $upload = [Diagnostics.Stopwatch]::StartNew()
        Publish-Package $current $body
        Write-Host "Upload: $($upload.Elapsed)"
    }
    Write-Host "Total: $($timer.Elapsed)"
}

if ($MyInvocation.InvocationName -ne '.') {
    Push-Location -LiteralPath $root
    try { Invoke-Release }
    finally { Pop-Location }
}
