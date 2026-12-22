#requires -Version 5.1
[CmdletBinding()]
param([switch]$Publish, [switch]$SkipBuild, [switch]$Draft, [switch]$Overwrite)

$ErrorActionPreference = 'Stop'
if (!$Publish -and ($Draft -or $Overwrite)) { throw 'Cần -Publish khi dùng -Draft hoặc -Overwrite.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
$root = Split-Path -Parent $PSScriptRoot
$timer = [Diagnostics.Stopwatch]::StartNew()
$flags = @{}
if ($PSBoundParameters.ContainsKey('Draft')) { $flags.draft = [bool]$Draft }

function Invoke-GitChecked {
    $result = & git @args
    if ($LASTEXITCODE) { throw "Git failed: git $args" }
    return $result
}

function Get-ReleaseToken {
    foreach ($value in $env:GH_TOKEN,$env:GITHUB_TOKEN) {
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
    $secret = Read-Host 'GitHub token' -AsSecureString
    $value = [Net.NetworkCredential]::new('', $secret).Password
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
    if ((Invoke-GitChecked rev-parse HEAD) -ne $sha) { throw 'HEAD đã thay đổi.' }
    $refs = @(Invoke-GitChecked ls-remote origin "refs/heads/$branch" "refs/tags/$Tag" "refs/tags/$Tag^{}")
    $remote = @{}
    foreach ($line in $refs) {
        $hash,$ref = $line -split '\s+',2
        $remote[$ref] = $hash
    }
    if ($remote["refs/heads/$branch"] -ne $sha) { throw "origin/$branch chưa trùng HEAD $sha." }
    $tagHash = $remote["refs/tags/$Tag^{}"]
    if (!$tagHash) { $tagHash = $remote["refs/tags/$Tag"] }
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
        $names = @($archive.Entries | ForEach-Object { $_.FullName.Replace('\','/') })
        if ($names.Count -ne $expected.Count -or (Compare-Object $expected $names -CaseSensitive) -or
            ($archive.Entries | Where-Object { $_.Length -le 0 }) -or
            ($archive.Entries | Measure-Object Length -Sum).Sum -gt 256MB) {
            throw 'ZIP không tương thích với AppUpdateService.'
        }
        $stream = $entry.Open()
        try { return (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
    } finally { $archive.Dispose() }
}

function Get-ReleaseNotes([string]$Version, [switch]$Required) {
    $notesPath = Join-Path $root "docs/notes/v$Version.md"
    $text = if (Test-Path -LiteralPath $notesPath -PathType Leaf) {
        Get-Content -LiteralPath $notesPath -Raw -Encoding utf8
    }
    if ([string]::IsNullOrWhiteSpace($text)) {
        if ($Required) { throw "Thiếu hoặc trống ghi chú phát hành: $notesPath" }
        $text = "Local GUI_V$Version"
    }
    return $text
}

function Invoke-Release {
    $project = 'CMD_BOX_GUI.csproj'
    $raw = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version.Trim()
    if ($raw -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') { throw "Version không hợp lệ: $raw" }
    $Tag = "GUI_V$raw"
    $assetName = "CMD_BOX_GUI-win-x64-v$raw.zip"
    $base = Join-Path $root "publish/v$raw"
    $zipPath = Join-Path $base $assetName
    $manifest = Join-Path $base 'package.json'
    $expected = @('CMD_BOX_GUI.exe', "Models/v$raw/NAFNet-SIDD-width32.onnx",
        "Models/v$raw/AdaptiveLUT/srgb.onnx", "Models/v$raw/AdaptiveLUT/LICENSE",
        "Models/v$raw/RealESRGAN/general.onnx", "Models/v$raw/RealESRGAN/LICENSE")
    $sha = ''
    $dirty = $true
    $text = Get-ReleaseNotes -Version $raw -Required:$Publish
    if (Get-Command git -ErrorAction SilentlyContinue) {
        try {
            $sha = Invoke-GitChecked rev-parse HEAD
            $dirty = [bool](Invoke-GitChecked status --porcelain)
        } catch { if ($Publish) { throw } }
    }
    if ($Publish) {
        $branch = Invoke-GitChecked branch --show-current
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
    $build = [Diagnostics.Stopwatch]::StartNew()
    if (!$SkipBuild) {
        foreach ($name in $expected[1..($expected.Count - 1)]) {
            $source = $name.Replace("Models/v$raw/", "Models/")
            if (!(Test-Path -LiteralPath $source -PathType Leaf)) { throw "Thiếu $source" }
        }
        $stage = Join-Path $base ([guid]::NewGuid().ToString('N'))
        $out = Join-Path $stage 'win-x64'
        $exe = Join-Path $out 'CMD_BOX_GUI.exe'
        $package = Join-Path $stage $assetName
        try {
            dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=false -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o $out
            if ($LASTEXITCODE) { throw 'dotnet publish thất bại.' }
            $v = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
            if ("$($v.FileMajorPart).$($v.FileMinorPart).$($v.FileBuildPart)" -ne $raw) { throw 'Sai phiên bản EXE.' }
            $archive = [IO.Compression.ZipFile]::Open($package, [IO.Compression.ZipArchiveMode]::Create)
            try {
                foreach ($name in $expected) {
                    $path = Join-Path $out $name
                    $level = [IO.Compression.CompressionLevel]::Optimal
                    if ($name -eq 'CMD_BOX_GUI.exe') { $level = [IO.Compression.CompressionLevel]::NoCompression }
                    $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $path, $name, $level)
                }
            } finally { $archive.Dispose() }
            $exeHash = Test-Package $package
            if ($exeHash -ne (Get-FileHash -LiteralPath $exe).Hash) { throw 'EXE trong ZIP không khớp.' }
            $hash = (Get-FileHash -LiteralPath $package).Hash
            $record = @{ sha = $sha; dirty = $dirty; digest = $hash; exe = $exeHash; tag = $Tag }
            $record | ConvertTo-Json | Set-Content -LiteralPath "$stage/package.json" -Encoding utf8
            Move-Item -LiteralPath $package -Destination $zipPath -Force
            Move-Item -LiteralPath "$stage/package.json" -Destination $manifest -Force
        } finally {
            if ((Test-Path -LiteralPath $stage) -and
                ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($stage)) -eq [IO.Path]::GetFullPath($base)) -and
                ([IO.Path]::GetFileName($stage) -match '^[a-f0-9]{32}$')) {
                Remove-Item -LiteralPath $stage -Recurse -Force
            }
        }
    } else {
        $record = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
        if (($Publish -and $record.sha -ne $sha) -or $record.tag -cne $Tag -or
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
        "- Commit gốc: $($record.sha)"
    ) -join [Environment]::NewLine
    if ($record.dirty) { $body += [Environment]::NewLine + '- Gói được build từ thư mục có thay đổi chưa commit.' }
    $body | Set-Content -LiteralPath "$base/release.md" -Encoding utf8
    Write-Host "$zipPath | $bytes bytes | SHA-256 $digest"
    Write-Host "Build/package: $($build.Elapsed)"
    if ($Publish) {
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
