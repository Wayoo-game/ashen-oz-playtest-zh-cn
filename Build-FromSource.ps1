#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$GameDirectory,
    [string]$ReleaseZip,
    [string]$OutputDirectory,
    [switch]$Install,
    [switch]$Pack
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameDirectory).ProviderPath
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root '.build' }
[void](New-Item -ItemType Directory -Path $OutputDirectory -Force)
$output = (Resolve-Path -LiteralPath $OutputDirectory).ProviderPath
$assets = Join-Path $root 'assets'
$buildManifest = Join-Path $assets 'game-build.json'
$expectedGame = Get-Content -LiteralPath $buildManifest -Raw -Encoding utf8 | ConvertFrom-Json
$runtime = Join-Path $game 'BepInEx'
$project = Join-Path $root 'src/AshenOZ.Chinese/AshenOZ.Chinese.csproj'

foreach ($item in $expectedGame.PSObject.Properties) {
    $path = Join-Path $game $item.Name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $item.Value) {
        throw "游戏构建与此源码版本不匹配：$($item.Name)"
    }
}
foreach ($ref in @('core/BepInEx.Unity.IL2CPP.dll', 'interop/Assembly-CSharp.dll', 'interop/Unity.TextMeshPro.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $runtime $ref) -PathType Leaf)) {
        throw "缺少 $ref。请先安装对应的 BepInEx 6.0.0-be.793，通过 Steam 启动此游戏一次并退出。"
    }
}
if ($Install -and (Get-Process -Name AshenOZ -ErrorAction SilentlyContinue)) {
    throw '请先退出游戏，再安装源码构建。'
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw '未找到 dotnet，请先安装可构建 net6.0 的 .NET SDK。'
}

# The original r2 artifact supplies the already tested loader, font files and GUI launchers.
$dependencyUrl = 'https://github.com/Wayoo-game/ashen-oz-playtest-zh-cn/releases/download/v0.4.0-r2/AshenOZ-Playtest-ZH-CN-v0.4.0-r2.zip'
$dependencyHash = 'f19f489ac0585f2b369ccd15697de56bbbd944f840c6d9f5aa95606025983c46'
if (-not $ReleaseZip) {
    $ReleaseZip = Join-Path $output 'dependencies-v0.4.0-r2.zip'
    if (-not (Test-Path -LiteralPath $ReleaseZip -PathType Leaf)) {
        $partial = $ReleaseZip + '.' + [guid]::NewGuid()
        try {
            Write-Host '正在下载已验证的 BepInEx、字体和安装器资源。'
            Invoke-WebRequest -Uri $dependencyUrl -OutFile $partial -UseBasicParsing
            if ((Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash -ne $dependencyHash) {
                throw '依赖 ZIP 校验失败，请重试或使用 -ReleaseZip 指定原版 r2 ZIP。'
            }
            [IO.File]::Move($partial, $ReleaseZip)
        } finally {
            [IO.File]::Delete($partial)
        }
    }
}
$archive = (Resolve-Path -LiteralPath $ReleaseZip).ProviderPath
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $dependencyHash) {
    throw '依赖 ZIP 校验失败，请使用仓库 v0.4.0-r2 附件。'
}

$run = Join-Path $output ('build-' + [guid]::NewGuid().ToString('N'))
$expanded = Join-Path $run 'expanded'
$compiled = Join-Path $run 'compiled'
[void](New-Item -ItemType Directory -Path $expanded -Force)
& dotnet build $project -c Release -o $compiled "-p:BepInExRoot=$runtime"
if ($LASTEXITCODE -ne 0) { throw "插件编译失败，dotnet 退出码为 $LASTEXITCODE。" }
$dll = Join-Path $compiled 'AshenOZ.Chinese.dll'

# Build succeeds before unpacking and replacing the prebuilt plugin in the staging copy.
Expand-Archive -LiteralPath $archive -DestinationPath $expanded
$template = @(Get-ChildItem -LiteralPath $expanded -Directory)
if ($template.Count -ne 1) { throw 'r2 ZIP 的目录结构与预期不符。' }
$package = Join-Path $run 'AshenOZ-Playtest-ZH-CN-v0.4.0-r3'
Move-Item -LiteralPath $template[0].FullName -Destination $package
$payloadRoot = Join-Path $package 'ModFiles'
$plugin = Join-Path $payloadRoot 'BepInEx/plugins/AshenOZ.Chinese'
$tools = Join-Path $package 'ModTool'
Copy-Item -LiteralPath $dll -Destination (Join-Path $plugin 'AshenOZ.Chinese.dll') -Force
foreach ($name in @('Locale_zh-CN.txt', 'runtime-fonts.json', 'typography.zh-CN.json')) {
    Copy-Item -LiteralPath (Join-Path $assets $name) -Destination (Join-Path $plugin $name) -Force
}
Copy-Item -LiteralPath (Join-Path $root 'tools/ModSettingsUI.ps1') -Destination (Join-Path $tools 'ModSettingsUI.ps1') -Force
Copy-Item -LiteralPath $buildManifest -Destination (Join-Path $tools 'game-build.json') -Force
Copy-Item -LiteralPath (Join-Path $root 'docs/Player-README.md') -Destination (Join-Path $package 'README.md') -Force

$receipt = [ordered]@{}
foreach ($file in (Get-ChildItem -LiteralPath $payloadRoot -Recurse -File -Force | Sort-Object FullName)) {
    $relative = $file.FullName.Substring($payloadRoot.Length).TrimStart('\','/').Replace('\','/')
    $receipt[$relative] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}
$manifestPath = Join-Path $tools 'AshenOZ.zh-CN.install.json'
[IO.File]::WriteAllText($manifestPath, ($receipt | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
if ($Pack) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = $package + '.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($package, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
    Write-Host "ZIP: $zip"
}
Write-Host "Package: $package"
if ($Install) {
    & powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File (Join-Path $tools 'ModSettingsUI.ps1') -InstallDirectory $game
    if ($LASTEXITCODE -ne 0) { throw "安装失败。已生成的包仍位于 $package。" }
}
