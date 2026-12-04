param(
    [string]$Repo = "FunnyGold/MacroForge",
    [string]$Version = "",
    [string]$Notes = "",
    [string]$NotesFile = ""
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $root 'MacroForge'
$exe = Join-Path $publishDir 'MacroForge.exe'

if ([string]::IsNullOrWhiteSpace($Version)) {
    $csproj = Join-Path $root 'MacroForge.csproj'
    $Version = ([regex]::Match([IO.File]::ReadAllText($csproj), '<Version>([^<]+)</Version>')).Groups[1].Value
}
if ([string]::IsNullOrWhiteSpace($Version)) { throw '拿不到版本号' }
if (!(Test-Path $exe)) { throw "找不到 $exe（先跑 dotnet publish -o MacroForge）" }

# 从 Windows 凭据管理器取 GitHub token（不打印）
$cred = ("protocol=https`nhost=github.com`n`n" | & git credential fill 2>$null)
$token = (($cred -split "`n") | Where-Object { $_ -like 'password=*' }) | ForEach-Object { $_.Substring(9).Trim() } | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($token)) { throw '没有找到 GitHub 凭据（git credential fill 为空）' }

$headers = @{
    Authorization = "Bearer $token"
    'User-Agent'  = 'MacroForge-Release'
    Accept        = 'application/vnd.github+json'
}

$tag = "v$Version"
$sha = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant()
$size = (Get-Item $exe).Length
$url = "https://github.com/$Repo/releases/download/$tag/MacroForge.exe"

# 命令行传中文会被控制台代码页弄乱，因此支持从 UTF-8 文件读
if (![string]::IsNullOrWhiteSpace($NotesFile) -and (Test-Path $NotesFile)) {
    $Notes = [IO.File]::ReadAllText((Resolve-Path $NotesFile), [Text.Encoding]::UTF8)
}
if ([string]::IsNullOrWhiteSpace($Notes)) { $Notes = "MacroForge $Version" }

# 更新清单（每个 release 都叫 macroforge-update.json，latest/download 永远指向最新一份）
$manifestPath = Join-Path $publishDir 'macroforge-update.json'
$manifest = [ordered]@{
    version = $Version
    url     = $url
    sha256  = $sha
    size    = $size
    notes   = $Notes
}
[IO.File]::WriteAllText($manifestPath, (($manifest | ConvertTo-Json) -replace "`r?`n", "`n"), (New-Object Text.UTF8Encoding($false)))

# 已存在的 release 就复用，否则新建
$release = $null
try {
    $release = Invoke-RestMethod "https://api.github.com/repos/$Repo/releases/tags/$tag" -Headers $headers -TimeoutSec 60
} catch {
    $body = @{
        tag_name   = $tag
        name       = "MacroForge $Version"
        body       = $Notes
        draft      = $false
        prerelease = $false
    } | ConvertTo-Json
    $bytes = [Text.Encoding]::UTF8.GetBytes($body)
    $release = Invoke-RestMethod "https://api.github.com/repos/$Repo/releases" -Method Post -Headers $headers -Body $bytes -ContentType 'application/json; charset=utf-8' -TimeoutSec 120
}

"release: " + $release.html_url + "  id=" + $release.id

$existing = @()
if ($release.assets) { $existing = @($release.assets | ForEach-Object { $_.name }) }

foreach ($item in @(
    @{ Path = $exe; Name = 'MacroForge.exe' },
    @{ Path = $manifestPath; Name = 'macroforge-update.json' },
    @{ Path = (Join-Path $root '使用说明.md'); Name = 'manual-zh.md' }
)) {
    if (!(Test-Path $item.Path)) { "跳过（不存在）: " + $item.Name; continue }
    if ($existing -contains $item.Name) { "跳过已存在: " + $item.Name; continue }

    "上传 " + $item.Name + " (" + [math]::Round((Get-Item $item.Path).Length / 1KB, 1) + " KB)…"
    $upload = "https://uploads.github.com/repos/$Repo/releases/$($release.id)/assets?name=" + [uri]::EscapeDataString($item.Name)
    try {
        $asset = Invoke-RestMethod $upload -Method Post -Headers $headers -ContentType 'application/octet-stream' -InFile $item.Path -TimeoutSec 1800
        "  完成，state=" + $asset.state + " size=" + $asset.size
    } catch {
        if ($_.ErrorDetails.Message -like '*already_exists*') { "  已存在，跳过" }
        else { throw }
    }
}

"清单地址: https://github.com/$Repo/releases/latest/download/macroforge-update.json"
"sha256: $sha"
