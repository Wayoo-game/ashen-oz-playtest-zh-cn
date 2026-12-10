#requires -Version 5.1
param(
    [switch]$QuickInstall,
    [string]$InstallDirectory
)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions

try {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class DpiHelper {
    [DllImport("user32.dll")]
    public static extern bool SetProcessDPIAware();
}
"@
    [void][DpiHelper]::SetProcessDPIAware()
} catch {}

[System.Windows.Forms.Application]::EnableVisualStyles()

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ParentDir = Split-Path -Parent $ScriptDir

# Release mode has ModFiles next to the release root; workspace mode lives in <GameDir>\ModManager
$ModFilesDir = $null
$ComparisonHtml = $null
foreach ($candidateRoot in @($ScriptDir, $ParentDir)) {
    $mf = Join-Path $candidateRoot "ModFiles"
    if (Test-Path $mf -PathType Container) { $ModFilesDir = $mf }
    $html = Join-Path $candidateRoot "翻译对照表.html"
    if (Test-Path $html -PathType Leaf) { $ComparisonHtml = $html }
}

$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$StateFileName = "AshenOZ.zh-CN.install.json"
$BuildFile = Join-Path $ScriptDir "game-build.json"
$PayloadFile = Join-Path $ScriptDir $StateFileName

$DefaultFonts = @(
    @{ Id = "swei-jay-serif-sc-bold";    Label = "狮尾鸴宋体 SC Bold (swei-jay-serif-sc-bold)" },
    @{ Id = "swei-jay-serif-sc-black";   Label = "狮尾鸴宋体 SC Black (swei-jay-serif-sc-black)" },
    @{ Id = "noto-serif-sc-medium";      Label = "Google Noto 宋体 Medium (noto-serif-sc-medium)" },
    @{ Id = "source-han-serif-sc-bold";  Label = "思源宋体 SC Bold (source-han-serif-sc-bold)" },
    @{ Id = "source-han-serif-sc-heavy"; Label = "思源宋体 SC Heavy (source-han-serif-sc-heavy)" },
    @{ Id = "source-han-serif-sc-medium";Label = "思源宋体 SC Medium (source-han-serif-sc-medium)" },
    @{ Id = "source-han-serif-cn-medium";Label = "思源宋体 CN Medium (source-han-serif-cn-medium)" },
    @{ Id = "gen-ryu-min-tw-bold";       Label = "源流明体 Bold (gen-ryu-min-tw-bold)" },
    @{ Id = "gen-ryu-min-tw-heavy";      Label = "源流明体 Heavy (gen-ryu-min-tw-heavy)" }
)

$ModeItems = @(
    @{ Code = "DualReplace";   Label = "中文双字体直替 (DualReplace - 推荐)" },
    @{ Code = "SingleReplace"; Label = "单字体统一直替 (SingleReplace)" },
    @{ Code = "Fallback";      Label = "原字体 + 中文回退 (Fallback)" }
)

function Get-FileSha256([string]$Path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $fs = [System.IO.File]::OpenRead($Path)
        try {
            $bytes = $sha.ComputeHash($fs)
            return ([System.BitConverter]::ToString($bytes) -replace "-", "").ToLowerInvariant()
        } finally {
            $fs.Dispose()
        }
    } finally {
        $sha.Dispose()
    }
}

function Test-GameRunning {
    return @(Get-Process -Name "AshenOZ" -ErrorAction SilentlyContinue).Count -gt 0
}

function Find-GameDirectories {
    $candidates = New-Object System.Collections.Generic.List[string]
    if (Test-Path (Join-Path $ParentDir "AshenOZ.exe")) { $candidates.Add($ParentDir) }
    if (Test-Path (Join-Path $ScriptDir "AshenOZ.exe")) { $candidates.Add($ScriptDir) }

    try {
        $steamReg = Get-ItemProperty -Path "HKCU:\Software\Valve\Steam" -ErrorAction SilentlyContinue
        if ($steamReg -and $steamReg.SteamPath) {
            $steamRoot = $steamReg.SteamPath -replace "/", "\"
            $candidates.Add((Join-Path $steamRoot "steamapps\common\The Ashen OZ Playtest"))
            $vdf = Join-Path $steamRoot "steamapps\libraryfolders.vdf"
            if (Test-Path $vdf) {
                $content = [System.IO.File]::ReadAllText($vdf, $Utf8NoBom)
                foreach ($m in [regex]::Matches($content, '"path"\s+"([^"]+)"')) {
                    $lib = $m.Groups[1].Value.Replace('\\', '\')
                    $candidates.Add((Join-Path $lib "steamapps\common\The Ashen OZ Playtest"))
                }
            }
        }
    } catch {}

    $candidates | Where-Object {
        Test-Path -LiteralPath (Join-Path $_ "AshenOZ.exe") -PathType Leaf
    } | ForEach-Object { (Resolve-Path -LiteralPath $_).ProviderPath } | Select-Object -Unique
}

function Find-GameDirectory {
    $found = @(Find-GameDirectories)
    if ($found.Count -gt 0) { return $found[0] }
    return $ParentDir
}

function Read-BepInExCfg([string]$Path) {
    $map = @{}
    if (-not (Test-Path $Path)) { return $map }
    $sec = ""
    foreach ($raw in [System.IO.File]::ReadAllLines($Path, $Utf8NoBom)) {
        $line = $raw.Trim()
        if (-not $line -or $line.StartsWith("#") -or $line.StartsWith(";")) { continue }
        if ($line.StartsWith("[") -and $line.EndsWith("]")) {
            $sec = $line.Substring(1, $line.Length - 2).Trim()
            continue
        }
        $idx = $line.IndexOf("=")
        if ($idx -gt 0) {
            $k = $line.Substring(0, $idx).Trim()
            $v = $line.Substring($idx + 1).Trim()
            $map["$sec|$k"] = $v
        }
    }
    return $map
}

function Write-BepInExCfg([string]$Path, [hashtable]$Updates) {
    $dir = Split-Path -Parent $Path
    if (-not (Test-Path $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    $lines = if (Test-Path $Path) { [System.IO.File]::ReadAllLines($Path, $Utf8NoBom) } else { @() }
    $remaining = @{}
    foreach ($k in $Updates.Keys) { $remaining[$k] = $Updates[$k] }

    $out = New-Object System.Collections.Generic.List[string]
    $sec = ""

    foreach ($raw in $lines) {
        $trimmed = $raw.Trim()
        if ($trimmed.StartsWith("[") -and $trimmed.EndsWith("]")) {
            if ($sec) {
                $toFlush = @($remaining.Keys | Where-Object { $_ -like "$sec|*" })
                foreach ($fk in $toFlush) {
                    $keyName = $fk.Substring($sec.Length + 1)
                    $out.Add("$keyName = $($remaining[$fk])")
                    $remaining.Remove($fk)
                }
            }
            $sec = $trimmed.Substring(1, $trimmed.Length - 2).Trim()
            $out.Add($raw)
            continue
        }
        if ($trimmed -and -not $trimmed.StartsWith("#") -and -not $trimmed.StartsWith(";") -and $trimmed.Contains("=")) {
            $k = $trimmed.Substring(0, $trimmed.IndexOf("=")).Trim()
            $composite = "$sec|$k"
            if ($remaining.ContainsKey($composite)) {
                $out.Add("$k = $($remaining[$composite])")
                $remaining.Remove($composite)
                continue
            }
        }
        $out.Add($raw)
    }

    if ($sec) {
        $toFlush = @($remaining.Keys | Where-Object { $_ -like "$sec|*" })
        foreach ($fk in $toFlush) {
            $keyName = $fk.Substring($sec.Length + 1)
            $out.Add("$keyName = $($remaining[$fk])")
            $remaining.Remove($fk)
        }
    }

    $grouped = @{}
    foreach ($fk in $remaining.Keys) {
        $parts = $fk -split "\|", 2
        if (-not $grouped.ContainsKey($parts[0])) { $grouped[$parts[0]] = New-Object System.Collections.Generic.List[string] }
        $grouped[$parts[0]].Add("$($parts[1]) = $($remaining[$fk])")
    }
    foreach ($gSec in $grouped.Keys) {
        if ($out.Count -gt 0 -and $out[$out.Count - 1].Trim() -ne "") { $out.Add("") }
        $out.Add("[$gSec]")
        foreach ($item in $grouped[$gSec]) { $out.Add($item) }
    }

    [System.IO.File]::WriteAllText($Path, ($out -join "`r`n") + "`r`n", $Utf8NoBom)
}

function Load-FontList([string]$GameDir) {
    $candidates = @(
        (Join-Path $GameDir "BepInEx\plugins\AshenOZ.Chinese\runtime-fonts.json")
    )
    if ($ModFilesDir) {
        $candidates += (Join-Path $ModFilesDir "BepInEx\plugins\AshenOZ.Chinese\runtime-fonts.json")
    }
    foreach ($p in $candidates) {
        if (Test-Path $p) {
            try {
                $ser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
                $arr = $ser.DeserializeObject([System.IO.File]::ReadAllText($p, $Utf8NoBom))
                $list = @()
                foreach ($entry in $arr) {
                    if ($entry["Id"] -and $entry["Title"]) {
                        $known = $DefaultFonts | Where-Object { $_.Id -eq $entry["Id"] } | Select-Object -First 1
                        $lbl = if ($known) { $known.Label } else { "$($entry['Title']) ($($entry['Id']))" }
                        $list += @{ Id = [string]$entry["Id"]; Label = $lbl }
                    }
                }
                if ($list.Count -gt 0) { return $list }
            } catch {}
        }
    }
    return $DefaultFonts
}

function Read-JsonDict([string]$Path) {
    if (-not (Test-Path $Path)) { return $null }
    try {
        $ser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
        return $ser.DeserializeObject([System.IO.File]::ReadAllText($Path, $Utf8NoBom))
    } catch {
        return $null
    }
}

function Format-Json([object]$Obj) {
    $ser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $raw = $ser.Serialize($Obj)
    # Pretty-print cleanly in .NET Framework without external deps
    $indent = 0
    $sb = New-Object System.Text.StringBuilder
    $inStr = $false
    for ($i = 0; $i -lt $raw.Length; $i++) {
        $c = $raw[$i]
        if ($c -eq '"' -and ($i -eq 0 -or $raw[$i - 1] -ne '\')) {
            $inStr = -not $inStr
            [void]$sb.Append($c)
            continue
        }
        if ($inStr) {
            [void]$sb.Append($c)
            continue
        }
        if ($c -eq '{' -or $c -eq '[') {
            [void]$sb.Append($c)
            $indent++
            [void]$sb.Append("`r`n" + ("  " * $indent))
        } elseif ($c -eq '}' -or $c -eq ']') {
            $indent = [Math]::Max(0, $indent - 1)
            [void]$sb.Append("`r`n" + ("  " * $indent) + $c)
        } elseif ($c -eq ',') {
            [void]$sb.Append(",`r`n" + ("  " * $indent))
        } elseif ($c -eq ':') {
            [void]$sb.Append(": ")
        } else {
            [void]$sb.Append($c)
        }
    }
    return $sb.ToString() + "`r`n"
}

function Invoke-ModOperation([scriptblock]$Action) {
    $mutex = [System.Threading.Mutex]::new($false, 'Local\AshenOZZhCNInstaller')
    $locked = $false
    try {
        try { $locked = $mutex.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $locked = $true }
        if (-not $locked) { throw "另一个汉化安装窗口正在处理文件，请稍候。" }
        & $Action
    } finally {
        if ($locked) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
}

function Get-ModTarget([string]$GameDir, [string]$Relative) {
    if ([IO.Path]::IsPathRooted($Relative) -or $Relative -match '(^|[/\\])\.\.([/\\]|$)') {
        throw "安装记录中的路径无效：$Relative"
    }
    $candidate = [IO.Path]::GetFullPath((Join-Path $GameDir $Relative))
    if (-not $candidate.StartsWith($GameDir.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "安装记录中的路径不在游戏目录中：$Relative"
    }
    $current = $candidate
    while ($current.TrimEnd('\') -ne $GameDir.TrimEnd('\')) {
        $item = Get-Item -LiteralPath $current -Force -ErrorAction SilentlyContinue
        if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "路径指向链接或重定向目录，请改用独立的游戏目录：$Relative"
        }
        $current = Split-Path -Parent $current
    }
    return $candidate
}

function Install-Mod([string]$GameDir) {
    if (-not $ModFilesDir) { throw "请完整解压补丁，再运行安装器。" }
    if (-not (Test-Path -LiteralPath (Join-Path $GameDir "AshenOZ.exe") -PathType Leaf)) {
        throw "所选目录中没有找到 AshenOZ.exe：$GameDir"
    }
    if (Test-GameRunning) { throw "请先退出游戏，然后重新运行安装器。" }

    $GameDir = (Resolve-Path -LiteralPath $GameDir).ProviderPath
    $build = Read-JsonDict $BuildFile
    if ($null -eq $build -or -not $build.Count) { throw "缺少版本校验文件，请重新解压补丁。" }
    foreach ($rel in $build.Keys) {
        $file = Get-ModTarget $GameDir $rel
        if (-not (Test-Path -LiteralPath $file -PathType Leaf) -or (Get-FileSha256 $file) -ne $build[$rel]) {
            throw "游戏版本与本补丁不匹配：$rel。请检查是否选中了 The Ashen OZ Playtest 的对应版本。"
        }
    }

    $statePath = Get-ModTarget $GameDir $StateFileName
    $hasState = Test-Path -LiteralPath $statePath
    $previous = @{}
    if ($hasState) {
        $previous = Read-JsonDict $statePath
        if ($null -eq $previous) { throw "无法读取旧安装记录：$statePath" }
    }
    $files = Read-JsonDict $PayloadFile
    if ($null -eq $files -or -not $files.Count) { throw "缺少补丁文件清单，请重新解压补丁。" }
    foreach ($rel in $previous.Keys) {
        if (-not $files.ContainsKey($rel)) { throw "旧版安装包含本包之外的文件，请先用旧版安装器卸载：$rel" }
    }

    $manifest = [ordered]@{}
    $toCopy = @()
    foreach ($rel in $files.Keys) {
        $src = Get-ModTarget $ModFilesDir $rel
        $dest = Get-ModTarget $GameDir $rel
        $hash = $files[$rel]
        if (-not (Test-Path -LiteralPath $src -PathType Leaf) -or (Get-FileSha256 $src) -ne $hash) {
            throw "补丁文件缺失或已损坏，请重新解压：$rel"
        }
        $exists = Test-Path -LiteralPath $dest
        $owned = $previous.ContainsKey($rel)
        if ($exists) {
            $currentHash = Get-FileSha256 $dest
            if ($currentHash -eq $hash) {
                if ($owned) { $manifest[$rel] = $hash }
                continue
            }
            if (-not $owned -or $currentHash -ne $previous[$rel]) {
                throw "目标文件与本补丁及旧安装记录不一致，请先备份并处理冲突文件：$rel"
            }
        }
        $manifest[$rel] = $hash
        $toCopy += @{ Source = $src; Target = $dest; HasOriginal = $exists }
    }

    $applied = @()
    try {
        foreach ($item in $toCopy) {
            $parent = Split-Path -Parent $item.Target
            if (-not (Test-Path -LiteralPath $parent)) {
                [void](New-Item -ItemType Directory -Path $parent -Force -ErrorAction Stop)
            }
            $stagedFile = $item.Target + "." + [guid]::NewGuid()
            try {
                [IO.File]::Copy($item.Source, $stagedFile)
                if ($item.HasOriginal) {
                    $item.Backup = $stagedFile + ".bak"
                    [IO.File]::Replace($stagedFile, $item.Target, $item.Backup)
                } else {
                    [IO.File]::Move($stagedFile, $item.Target)
                }
                $applied += $item
            } finally {
                Remove-Item -LiteralPath $stagedFile -Force -ErrorAction SilentlyContinue
            }
        }
        $newState = Join-Path $GameDir ("." + $StateFileName + "." + [guid]::NewGuid())
        $oldState = $newState + ".bak"
        try {
            [IO.File]::WriteAllText($newState, (Format-Json $manifest), $Utf8NoBom)
            if ($hasState) {
                [IO.File]::Replace($newState, $statePath, $oldState)
            } else {
                [IO.File]::Move($newState, $statePath)
            }
        } finally {
            Remove-Item -LiteralPath $newState, $oldState -Force -ErrorAction SilentlyContinue
        }
    } catch {
        $installError = $_
        $rollbackFailures = @()
        [array]::Reverse($applied)
        foreach ($item in $applied) {
            try {
                if ($item.Backup) {
                    $failedVersion = $item.Backup + ".new"
                    [IO.File]::Replace($item.Backup, $item.Target, $failedVersion)
                    Remove-Item -LiteralPath $failedVersion -Force -ErrorAction SilentlyContinue
                } else {
                    [IO.File]::Delete($item.Target)
                }
            } catch {
                $preserved = if ($item.Backup) { $item.Backup } else { $item.Target }
                $rollbackFailures += $preserved
            }
        }
        if ($rollbackFailures.Count) {
            throw "安装失败，部分文件需要手工恢复。保留的文件：$($rollbackFailures -join ', ')"
        }
        throw $installError
    }
    foreach ($item in $applied) {
        if ($item.Backup) { Remove-Item -LiteralPath $item.Backup -Force -ErrorAction SilentlyContinue }
    }
    return $toCopy.Count
}

function Restore-Mod([string]$GameDir) {
    if (Test-GameRunning) { throw "检测到 AshenOZ.exe 正在运行，请先关闭游戏再卸载。" }
    $GameDir = (Resolve-Path -LiteralPath $GameDir).ProviderPath
    $statePath = Get-ModTarget $GameDir $StateFileName
    if (-not (Test-Path $statePath)) { throw "该游戏目录未找到安装记录（$StateFileName）。" }
    $manifest = Read-JsonDict $statePath
    if ($null -eq $manifest) { throw "安装记录损坏：$statePath" }

    $keys = @($manifest.Keys)
    $shipped = Read-JsonDict $PayloadFile
    if ($ModFilesDir -and ($null -eq $shipped -or -not $shipped.Count)) {
        throw "缺少补丁文件清单，请重新解压补丁。"
    }
    foreach ($rel in $keys) {
        if ($ModFilesDir -and -not $shipped.ContainsKey($rel)) {
            throw "安装记录包含本包之外的文件，请用该版本的安装器卸载：$rel"
        }
        $p = Get-ModTarget $GameDir $rel
        if ((Test-Path -LiteralPath $p -PathType Leaf) -and ((Get-FileSha256 $p) -ne [string]$manifest[$rel])) {
            # The workbench can replace the locale independently of the installer.
            if ($rel -ne "BepInEx/plugins/AshenOZ.Chinese/Locale_zh-CN.txt") {
                throw "已安装文件被修改过，为保护文件已停止卸载：$p"
            }
        }
    }

    [Array]::Reverse($keys)
    foreach ($rel in $keys) {
        $p = Get-ModTarget $GameDir $rel
        if (Test-Path -LiteralPath $p -PathType Leaf) { Remove-Item -LiteralPath $p -Force -ErrorAction Stop }
        $curr = Split-Path -Parent $p
        while ($curr -and ($curr.TrimEnd('\') -ne $GameDir.TrimEnd('\'))) {
            if ((Test-Path -LiteralPath $curr) -and (@(Get-ChildItem -LiteralPath $curr -Force).Count -eq 0)) {
                Remove-Item -LiteralPath $curr -Force
                $curr = Split-Path -Parent $curr
            } else {
                break
            }
        }
    }
    Remove-Item -LiteralPath $statePath -Force -ErrorAction Stop
}

if ($InstallDirectory) {
    $ErrorActionPreference = "Stop"
    $count = Invoke-ModOperation { Install-Mod $InstallDirectory }
    Write-Output "Installed or updated $count files in $InstallDirectory."
    return
}

if ($QuickInstall) {
    try {
        $dirs = @(Find-GameDirectories)
        if ($dirs.Count -eq 1) {
            $target = $dirs[0]
        } else {
            $pick = New-Object System.Windows.Forms.FolderBrowserDialog
            $pick.Description = "请选择包含 AshenOZ.exe 的《The Ashen OZ Playtest》文件夹"
            if ($dirs.Count -gt 0) { $pick.SelectedPath = $dirs[0] }
            if ($pick.ShowDialog() -ne "OK") { return }
            $target = $pick.SelectedPath
        }
        [void](Invoke-ModOperation { Install-Mod $target })
        $message = "已安装到 $target" + [Environment]::NewLine + "从 Steam 启动游戏，在 Settings → Language 选择「简体中文」。"
        [void][System.Windows.Forms.MessageBox]::Show($message, "汉化安装完成", "OK", "Information")
    } catch {
        [void][System.Windows.Forms.MessageBox]::Show($_.Exception.Message, "汉化安装失败", "OK", "Error")
    }
    return
}

# === Build WinForms Window ===
$Form = New-Object System.Windows.Forms.Form
$Form.Text = "《The Ashen OZ Playtest》简体中文汉化设置与安装器 (v0.4.0)"
$Form.Size = New-Object System.Drawing.Size(920, 720)
$Form.MinimumSize = New-Object System.Drawing.Size(860, 660)
$Form.StartPosition = "CenterScreen"
$Form.Font = New-Object System.Drawing.Font("Microsoft YaHei UI", 9.5)
$Form.BackColor = [System.Drawing.Color]::FromArgb(245, 246, 250)

$CurrentOverrides = New-Object System.Collections.Hashtable
$CurrentFontList = $DefaultFonts

# --- Top Group: Game Path & Install Actions ---
$GrpInstall = New-Object System.Windows.Forms.GroupBox
$GrpInstall.Text = "游戏目录与安装管理"
$GrpInstall.Location = New-Object System.Drawing.Point(14, 12)
$GrpInstall.Size = New-Object System.Drawing.Size(876, 122)
$GrpInstall.Anchor = "Top,Left,Right"
$Form.Controls.Add($GrpInstall)

$LblDir = New-Object System.Windows.Forms.Label
$LblDir.Text = "游戏根目录："
$LblDir.Location = New-Object System.Drawing.Point(14, 28)
$LblDir.Size = New-Object System.Drawing.Size(95, 24)
$GrpInstall.Controls.Add($LblDir)

$TxtGameDir = New-Object System.Windows.Forms.TextBox
$TxtGameDir.Location = New-Object System.Drawing.Point(110, 25)
$TxtGameDir.Size = New-Object System.Drawing.Size(556, 26)
$TxtGameDir.Anchor = "Top,Left,Right"
$TxtGameDir.Text = Find-GameDirectory
$GrpInstall.Controls.Add($TxtGameDir)

$BtnBrowse = New-Object System.Windows.Forms.Button
$BtnBrowse.Text = "浏览..."
$BtnBrowse.Location = New-Object System.Drawing.Point(674, 24)
$BtnBrowse.Size = New-Object System.Drawing.Size(86, 28)
$BtnBrowse.Anchor = "Top,Right"
$GrpInstall.Controls.Add($BtnBrowse)

$BtnAutoFind = New-Object System.Windows.Forms.Button
$BtnAutoFind.Text = "自动识别"
$BtnAutoFind.Location = New-Object System.Drawing.Point(768, 24)
$BtnAutoFind.Size = New-Object System.Drawing.Size(92, 28)
$BtnAutoFind.Anchor = "Top,Right"
$GrpInstall.Controls.Add($BtnAutoFind)

$LblInstallState = New-Object System.Windows.Forms.Label
$LblInstallState.Location = New-Object System.Drawing.Point(14, 60)
$LblInstallState.Size = New-Object System.Drawing.Size(846, 20)
$LblInstallState.Font = New-Object System.Drawing.Font("Microsoft YaHei UI", 9, [System.Drawing.FontStyle]::Bold)
$GrpInstall.Controls.Add($LblInstallState)

$BtnInstall = New-Object System.Windows.Forms.Button
$BtnInstall.Text = "一键安装 / 更新汉化"
$BtnInstall.Location = New-Object System.Drawing.Point(14, 84)
$BtnInstall.Size = New-Object System.Drawing.Size(172, 29)
$BtnInstall.BackColor = [System.Drawing.Color]::FromArgb(22, 163, 74)
$BtnInstall.ForeColor = [System.Drawing.Color]::White
$BtnInstall.FlatStyle = "Flat"
$GrpInstall.Controls.Add($BtnInstall)

$BtnUninstall = New-Object System.Windows.Forms.Button
$BtnUninstall.Text = "卸载并还原游戏"
$BtnUninstall.Location = New-Object System.Drawing.Point(196, 84)
$BtnUninstall.Size = New-Object System.Drawing.Size(140, 29)
$GrpInstall.Controls.Add($BtnUninstall)

$BtnLaunch = New-Object System.Windows.Forms.Button
$BtnLaunch.Text = "启动游戏"
$BtnLaunch.Location = New-Object System.Drawing.Point(346, 84)
$BtnLaunch.Size = New-Object System.Drawing.Size(110, 29)
$GrpInstall.Controls.Add($BtnLaunch)

$BtnOpenHtml = New-Object System.Windows.Forms.Button
$BtnOpenHtml.Text = "打开翻译对照表.html"
$BtnOpenHtml.Location = New-Object System.Drawing.Point(466, 84)
$BtnOpenHtml.Size = New-Object System.Drawing.Size(164, 29)
$GrpInstall.Controls.Add($BtnOpenHtml)

$BtnReload = New-Object System.Windows.Forms.Button
$BtnReload.Text = "刷新读取配置"
$BtnReload.Location = New-Object System.Drawing.Point(746, 84)
$BtnReload.Size = New-Object System.Drawing.Size(114, 29)
$BtnReload.Anchor = "Top,Right"
$GrpInstall.Controls.Add($BtnReload)

# --- Middle Left: Mode & Switches ---
$GrpBehavior = New-Object System.Windows.Forms.GroupBox
$GrpBehavior.Text = "运行模式与自适应开关"
$GrpBehavior.Location = New-Object System.Drawing.Point(14, 144)
$GrpBehavior.Size = New-Object System.Drawing.Size(430, 224)
$Form.Controls.Add($GrpBehavior)

$ChkSimpleMode = New-Object System.Windows.Forms.CheckBox
$ChkSimpleMode.Text = "轻量简单模式 (SimpleMode)"
$ChkSimpleMode.Location = New-Object System.Drawing.Point(14, 28)
$ChkSimpleMode.Size = New-Object System.Drawing.Size(390, 24)
$GrpBehavior.Controls.Add($ChkSimpleMode)

$LblSimpleTip = New-Object System.Windows.Forms.Label
$LblSimpleTip.Text = "关闭游戏内 F8 调试面板与 0.1s 定时扫描，仅按需加载 2 套字体，适合纯游玩省资源"
$LblSimpleTip.Location = New-Object System.Drawing.Point(34, 52)
$LblSimpleTip.Size = New-Object System.Drawing.Size(382, 34)
$LblSimpleTip.ForeColor = [System.Drawing.Color]::DimGray
$LblSimpleTip.Font = New-Object System.Drawing.Font("Microsoft YaHei UI", 8.5)
$GrpBehavior.Controls.Add($LblSimpleTip)

$ChkUseRules = New-Object System.Windows.Forms.CheckBox
$ChkUseRules.Text = "启用 180 条逐节点字号规则 (UseNodeRules)"
$ChkUseRules.Location = New-Object System.Drawing.Point(14, 92)
$ChkUseRules.Size = New-Object System.Drawing.Size(390, 24)
$GrpBehavior.Controls.Add($ChkUseRules)

$ChkAutoShrink = New-Object System.Windows.Forms.CheckBox
$ChkAutoShrink.Text = "超框文本溢出自动缩字 (AutoShrinkOnOverflow)"
$ChkAutoShrink.Location = New-Object System.Drawing.Point(14, 120)
$ChkAutoShrink.Size = New-Object System.Drawing.Size(396, 24)
$GrpBehavior.Controls.Add($ChkAutoShrink)

$LblShrinkTip = New-Object System.Windows.Forms.Label
$LblShrinkTip.Text = "仅在文字超出固定框时缩小字号防截断（已保护十字键/纯图标槽位不变小）"
$LblShrinkTip.Location = New-Object System.Drawing.Point(34, 144)
$LblShrinkTip.Size = New-Object System.Drawing.Size(382, 32)
$LblShrinkTip.ForeColor = [System.Drawing.Color]::DimGray
$LblShrinkTip.Font = New-Object System.Drawing.Font("Microsoft YaHei UI", 8.5)
$GrpBehavior.Controls.Add($LblShrinkTip)

$LblMode = New-Object System.Windows.Forms.Label
$LblMode.Text = "字体模式："
$LblMode.Location = New-Object System.Drawing.Point(14, 184)
$LblMode.Size = New-Object System.Drawing.Size(80, 24)
$GrpBehavior.Controls.Add($LblMode)

$CmbMode = New-Object System.Windows.Forms.ComboBox
$CmbMode.DropDownStyle = "DropDownList"
$CmbMode.Location = New-Object System.Drawing.Point(96, 181)
$CmbMode.Size = New-Object System.Drawing.Size(316, 26)
foreach ($m in $ModeItems) { [void]$CmbMode.Items.Add($m.Label) }
$GrpBehavior.Controls.Add($CmbMode)

# --- Middle Right: Fonts & Scale ---
$GrpFonts = New-Object System.Windows.Forms.GroupBox
$GrpFonts.Text = "字体预设与字号缩放"
$GrpFonts.Location = New-Object System.Drawing.Point(456, 144)
$GrpFonts.Size = New-Object System.Drawing.Size(434, 224)
$GrpFonts.Anchor = "Top,Left,Right"
$Form.Controls.Add($GrpFonts)

$LblHFont = New-Object System.Windows.Forms.Label
$LblHFont.Text = "标题字体："
$LblHFont.Location = New-Object System.Drawing.Point(14, 30)
$LblHFont.Size = New-Object System.Drawing.Size(80, 24)
$GrpFonts.Controls.Add($LblHFont)

$CmbHeadingFont = New-Object System.Windows.Forms.ComboBox
$CmbHeadingFont.DropDownStyle = "DropDownList"
$CmbHeadingFont.Location = New-Object System.Drawing.Point(96, 27)
$CmbHeadingFont.Size = New-Object System.Drawing.Size(322, 26)
$CmbHeadingFont.Anchor = "Top,Left,Right"
$GrpFonts.Controls.Add($CmbHeadingFont)

$LblBFont = New-Object System.Windows.Forms.Label
$LblBFont.Text = "正文字体："
$LblBFont.Location = New-Object System.Drawing.Point(14, 66)
$LblBFont.Size = New-Object System.Drawing.Size(80, 24)
$GrpFonts.Controls.Add($LblBFont)

$CmbBodyFont = New-Object System.Windows.Forms.ComboBox
$CmbBodyFont.DropDownStyle = "DropDownList"
$CmbBodyFont.Location = New-Object System.Drawing.Point(96, 63)
$CmbBodyFont.Size = New-Object System.Drawing.Size(322, 26)
$CmbBodyFont.Anchor = "Top,Left,Right"
$GrpFonts.Controls.Add($CmbBodyFont)

$LblHScale = New-Object System.Windows.Forms.Label
$LblHScale.Text = "标题缩放："
$LblHScale.Location = New-Object System.Drawing.Point(14, 106)
$LblHScale.Size = New-Object System.Drawing.Size(80, 24)
$GrpFonts.Controls.Add($LblHScale)

$TrkHeadingScale = New-Object System.Windows.Forms.TrackBar
$TrkHeadingScale.Minimum = 10; $TrkHeadingScale.Maximum = 32; $TrkHeadingScale.Value = 20
$TrkHeadingScale.TickFrequency = 2
$TrkHeadingScale.Location = New-Object System.Drawing.Point(94, 100)
$TrkHeadingScale.Size = New-Object System.Drawing.Size(262, 36)
$TrkHeadingScale.Anchor = "Top,Left,Right"
$GrpFonts.Controls.Add($TrkHeadingScale)

$LblHScaleVal = New-Object System.Windows.Forms.Label
$LblHScaleVal.Text = "100%"
$LblHScaleVal.Location = New-Object System.Drawing.Point(362, 106)
$LblHScaleVal.Size = New-Object System.Drawing.Size(56, 24)
$LblHScaleVal.Anchor = "Top,Right"
$GrpFonts.Controls.Add($LblHScaleVal)

$LblBScale = New-Object System.Windows.Forms.Label
$LblBScale.Text = "正文缩放："
$LblBScale.Location = New-Object System.Drawing.Point(14, 144)
$LblBScale.Size = New-Object System.Drawing.Size(80, 24)
$GrpFonts.Controls.Add($LblBScale)

$TrkBodyScale = New-Object System.Windows.Forms.TrackBar
$TrkBodyScale.Minimum = 10; $TrkBodyScale.Maximum = 32; $TrkBodyScale.Value = 20
$TrkBodyScale.TickFrequency = 2
$TrkBodyScale.Location = New-Object System.Drawing.Point(94, 138)
$TrkBodyScale.Size = New-Object System.Drawing.Size(262, 36)
$TrkBodyScale.Anchor = "Top,Left,Right"
$GrpFonts.Controls.Add($TrkBodyScale)

$LblBScaleVal = New-Object System.Windows.Forms.Label
$LblBScaleVal.Text = "100%"
$LblBScaleVal.Location = New-Object System.Drawing.Point(362, 144)
$LblBScaleVal.Size = New-Object System.Drawing.Size(56, 24)
$LblBScaleVal.Anchor = "Top,Right"
$GrpFonts.Controls.Add($LblBScaleVal)

$BtnSaveCfg = New-Object System.Windows.Forms.Button
$BtnSaveCfg.Text = "保存当前汉化设置"
$BtnSaveCfg.Location = New-Object System.Drawing.Point(14, 182)
$BtnSaveCfg.Size = New-Object System.Drawing.Size(172, 30)
$BtnSaveCfg.BackColor = [System.Drawing.Color]::FromArgb(37, 99, 235)
$BtnSaveCfg.ForeColor = [System.Drawing.Color]::White
$BtnSaveCfg.FlatStyle = "Flat"
$GrpFonts.Controls.Add($BtnSaveCfg)

$BtnResetCfg = New-Object System.Windows.Forms.Button
$BtnResetCfg.Text = "恢复默认配置"
$BtnResetCfg.Location = New-Object System.Drawing.Point(198, 182)
$BtnResetCfg.Size = New-Object System.Drawing.Size(130, 30)
$GrpFonts.Controls.Add($BtnResetCfg)

# --- Bottom: NodeOverrides List ---
$GrpOverrides = New-Object System.Windows.Forms.GroupBox
$GrpOverrides.Text = "单节点微调记录 (来自游戏内 F8 -> Save 生成的 typography-user.json)"
$GrpOverrides.Location = New-Object System.Drawing.Point(14, 378)
$GrpOverrides.Size = New-Object System.Drawing.Size(876, 256)
$GrpOverrides.Anchor = "Top,Bottom,Left,Right"
$Form.Controls.Add($GrpOverrides)

$LvOverrides = New-Object System.Windows.Forms.ListView
$LvOverrides.View = "Details"
$LvOverrides.FullRowSelect = $true
$LvOverrides.GridLines = $true
$LvOverrides.Location = New-Object System.Drawing.Point(14, 24)
$LvOverrides.Size = New-Object System.Drawing.Size(848, 182)
$LvOverrides.Anchor = "Top,Bottom,Left,Right"
[void]$LvOverrides.Columns.Add("节点路径", 380)
[void]$LvOverrides.Columns.Add("字体覆盖", 210)
[void]$LvOverrides.Columns.Add("AutoSize", 80)
[void]$LvOverrides.Columns.Add("Size", 58)
[void]$LvOverrides.Columns.Add("Min", 58)
[void]$LvOverrides.Columns.Add("Max", 58)
$GrpOverrides.Controls.Add($LvOverrides)

$BtnDelOverride = New-Object System.Windows.Forms.Button
$BtnDelOverride.Text = "删除选中节点覆写"
$BtnDelOverride.Location = New-Object System.Drawing.Point(14, 214)
$BtnDelOverride.Size = New-Object System.Drawing.Size(156, 30)
$BtnDelOverride.Anchor = "Bottom,Left"
$GrpOverrides.Controls.Add($BtnDelOverride)

$BtnClearOverrides = New-Object System.Windows.Forms.Button
$BtnClearOverrides.Text = "清空全部节点覆写"
$BtnClearOverrides.Location = New-Object System.Drawing.Point(180, 214)
$BtnClearOverrides.Size = New-Object System.Drawing.Size(156, 30)
$BtnClearOverrides.Anchor = "Bottom,Left"
$GrpOverrides.Controls.Add($BtnClearOverrides)

$LblStatus = New-Object System.Windows.Forms.Label
$LblStatus.Text = "就绪"
$LblStatus.Location = New-Object System.Drawing.Point(16, 646)
$LblStatus.Size = New-Object System.Drawing.Size(870, 24)
$LblStatus.Anchor = "Bottom,Left,Right"
$Form.Controls.Add($LblStatus)

function Populate-FontCombos([string]$GameDir) {
    $script:CurrentFontList = Load-FontList $GameDir
    $CmbHeadingFont.Items.Clear()
    $CmbBodyFont.Items.Clear()
    foreach ($f in $script:CurrentFontList) {
        [void]$CmbHeadingFont.Items.Add($f.Label)
        [void]$CmbBodyFont.Items.Add($f.Label)
    }
}

function Select-ComboById($Combo, $List, [string]$Id, [int]$FallbackIdx = 0) {
    for ($i = 0; $i -lt $List.Count; $i++) {
        if ($List[$i].Id -eq $Id) { $Combo.SelectedIndex = $i; return }
    }
    if ($Combo.Items.Count -gt 0) {
        $Combo.SelectedIndex = [Math]::Min($FallbackIdx, $Combo.Items.Count - 1)
    }
}

function Refresh-OverrideList {
    $LvOverrides.Items.Clear()
    foreach ($key in ($script:CurrentOverrides.Keys | Sort-Object)) {
        $ov = $script:CurrentOverrides[$key]
        $fid = [string]$ov["FontId"]
        $fontMatch = $script:CurrentFontList | Where-Object { $_.Id -eq $fid } | Select-Object -First 1
        $fontDisp = if ($fontMatch) { $fontMatch.Label } elseif ($fid) { $fid } else { "跟随全局" }
        $autoDisp = if ($ov["AutoSize"] -eq $true) { "ON" } elseif ($ov["AutoSize"] -eq $false) { "OFF" } else { "规则" }
        $lvi = New-Object System.Windows.Forms.ListViewItem([string]$key)
        [void]$lvi.SubItems.Add($fontDisp)
        [void]$lvi.SubItems.Add($autoDisp)
        [void]$lvi.SubItems.Add($(if ($null -ne $ov["Size"]) { [string]$ov["Size"] } else { "-" }))
        [void]$lvi.SubItems.Add($(if ($null -ne $ov["Min"])  { [string]$ov["Min"]  } else { "-" }))
        [void]$lvi.SubItems.Add($(if ($null -ne $ov["Max"])  { [string]$ov["Max"]  } else { "-" }))
        [void]$LvOverrides.Items.Add($lvi)
    }
}

function Refresh-AllUI {
    $dir = $TxtGameDir.Text.Trim()
    $hasExe = $dir -and (Test-Path (Join-Path $dir "AshenOZ.exe"))
    $pluginDll = if ($dir) { Join-Path $dir "BepInEx\plugins\AshenOZ.Chinese\AshenOZ.Chinese.dll" } else { "" }
    $hasMod = $pluginDll -and (Test-Path $pluginDll)
    $hasManifest = $dir -and (Test-Path (Join-Path $dir $StateFileName))
    $running = Test-GameRunning

    $BtnInstall.Enabled = [bool]($ModFilesDir -and $hasExe)
    $BtnUninstall.Enabled = [bool]$hasManifest
    $BtnLaunch.Enabled = [bool]$hasExe
    $BtnOpenHtml.Enabled = [bool]$ComparisonHtml

    if (-not $hasExe) {
        $LblInstallState.Text = "当前目录未找到 AshenOZ.exe，请先点击「浏览...」选择游戏目录"
        $LblInstallState.ForeColor = [System.Drawing.Color]::Crimson
    } elseif ($hasMod) {
        $runText = if ($running) { "游戏运行中（保存修改后请重启游戏生效）" } else { "游戏未运行（修改配置后即可启动游戏）" }
        $LblInstallState.Text = "汉化已安装：$runText"
        $LblInstallState.ForeColor = if ($running) { [System.Drawing.Color]::DarkGoldenrod } else { [System.Drawing.Color]::SeaGreen }
    } else {
        $LblInstallState.Text = "已定位游戏目录，但尚未安装简体中文汉化补丁"
        $LblInstallState.ForeColor = [System.Drawing.Color]::DarkOrange
    }

    Populate-FontCombos $dir
    $cfgPath = Join-Path $dir "BepInEx\config\local.ashenoZ.zh-cn.cfg"
    $userPath = Join-Path $dir "BepInEx\plugins\AshenOZ.Chinese\typography-user.json"
    $cfg = Read-BepInExCfg $cfgPath
    $user = Read-JsonDict $userPath

    $simple = ($cfg["General|SimpleMode"] -eq "true")
    $useRules = if ($cfg.ContainsKey("SimpleMode|UseNodeRules")) { $cfg["SimpleMode|UseNodeRules"] -ne "false" } else { $true }
    $autoShrink = if ($user -and $null -ne $user["AutoShrinkOnOverflow"]) { [bool]$user["AutoShrinkOnOverflow"] } elseif ($cfg.ContainsKey("SimpleMode|AutoShrinkOnOverflow")) { $cfg["SimpleMode|AutoShrinkOnOverflow"] -ne "false" } else { $true }

    $ChkSimpleMode.Checked = $simple
    $ChkUseRules.Checked = $useRules
    $ChkAutoShrink.Checked = $autoShrink

    $modeCode = if ($user -and $user["Mode"]) { [string]$user["Mode"] } else { "DualReplace" }
    $modeIdx = 0
    for ($i = 0; $i -lt $ModeItems.Count; $i++) { if ($ModeItems[$i].Code -eq $modeCode) { $modeIdx = $i } }
    $CmbMode.SelectedIndex = $modeIdx

    $hFont = if ($user -and $user["HeadingFontId"]) { [string]$user["HeadingFontId"] } elseif ($cfg["SimpleMode|HeadingFontId"]) { $cfg["SimpleMode|HeadingFontId"] } else { "swei-jay-serif-sc-bold" }
    $bFont = if ($user -and $user["BodyFontId"]) { [string]$user["BodyFontId"] } elseif ($cfg["SimpleMode|BodyFontId"]) { $cfg["SimpleMode|BodyFontId"] } else { "noto-serif-sc-medium" }
    Select-ComboById $CmbHeadingFont $script:CurrentFontList $hFont 0
    Select-ComboById $CmbBodyFont $script:CurrentFontList $bFont 2

    $hScale = if ($user -and $null -ne $user["HeadingScale"]) { [double]$user["HeadingScale"] } else { 1.0 }
    $bScale = if ($user -and $null -ne $user["BodyScale"]) { [double]$user["BodyScale"] } else { 1.0 }
    $TrkHeadingScale.Value = [Math]::Max(10, [Math]::Min(32, [int][Math]::Round($hScale * 20)))
    $TrkBodyScale.Value = [Math]::Max(10, [Math]::Min(32, [int][Math]::Round($bScale * 20)))
    $LblHScaleVal.Text = "$([int]($TrkHeadingScale.Value * 5))%"
    $LblBScaleVal.Text = "$([int]($TrkBodyScale.Value * 5))%"

    $script:CurrentOverrides = New-Object System.Collections.Hashtable
    if ($user -and $user["NodeOverrides"]) {
        foreach ($k in $user["NodeOverrides"].Keys) { $script:CurrentOverrides[$k] = $user["NodeOverrides"][$k] }
    }
    Refresh-OverrideList
}

function Save-Settings([bool]$WriteUserJson = $true) {
    $dir = $TxtGameDir.Text.Trim()
    if (-not $dir -or -not (Test-Path (Join-Path $dir "AshenOZ.exe"))) {
        [System.Windows.Forms.MessageBox]::Show("请先选择有效的游戏根目录（包含 AshenOZ.exe）。", "提示", "OK", "Warning") | Out-Null
        return
    }
    $hFontId = if ($CmbHeadingFont.SelectedIndex -ge 0) { $script:CurrentFontList[$CmbHeadingFont.SelectedIndex].Id } else { "swei-jay-serif-sc-bold" }
    $bFontId = if ($CmbBodyFont.SelectedIndex -ge 0) { $script:CurrentFontList[$CmbBodyFont.SelectedIndex].Id } else { "noto-serif-sc-medium" }
    $modeCode = if ($CmbMode.SelectedIndex -ge 0) { $ModeItems[$CmbMode.SelectedIndex].Code } else { "DualReplace" }

    $cfgPath = Join-Path $dir "BepInEx\config\local.ashenoZ.zh-cn.cfg"
    Write-BepInExCfg $cfgPath @{
        "General|SimpleMode"               = $(if ($ChkSimpleMode.Checked) { "true" } else { "false" })
        "SimpleMode|HeadingFontId"         = $hFontId
        "SimpleMode|BodyFontId"            = $bFontId
        "SimpleMode|AutoShrinkOnOverflow"  = $(if ($ChkAutoShrink.Checked) { "true" } else { "false" })
        "SimpleMode|UseNodeRules"          = $(if ($ChkUseRules.Checked) { "true" } else { "false" })
    }

    $userPath = Join-Path $dir "BepInEx\plugins\AshenOZ.Chinese\typography-user.json"
    if ($WriteUserJson) {
        $userObj = [ordered]@{
            Mode                 = $modeCode
            HeadingFontId        = $hFontId
            BodyFontId           = $bFontId
            HeadingScale         = [Math]::Round($TrkHeadingScale.Value * 0.05, 2)
            BodyScale            = [Math]::Round($TrkBodyScale.Value * 0.05, 2)
            AutoShrinkOnOverflow = $ChkAutoShrink.Checked
        }
        if ($script:CurrentOverrides.Count -gt 0) {
            $userObj["NodeOverrides"] = $script:CurrentOverrides
        }
        $userDir = Split-Path -Parent $userPath
        if (-not (Test-Path $userDir)) { [void](New-Item -ItemType Directory -Path $userDir -Force) }
        [System.IO.File]::WriteAllText($userPath, (Format-Json $userObj), $Utf8NoBom)
    }

    Refresh-AllUI
    $LblStatus.Text = "设置已保存。" + $(if (Test-GameRunning) { "（请重启游戏使其完全生效）" } else { "" })
}

# === Events ===
$TrkHeadingScale.Add_ValueChanged({ $LblHScaleVal.Text = "$([int]($TrkHeadingScale.Value * 5))%" })
$TrkBodyScale.Add_ValueChanged({ $LblBScaleVal.Text = "$([int]($TrkBodyScale.Value * 5))%" })

$BtnBrowse.Add_Click({
    $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
    $dlg.Description = "请选择包含 AshenOZ.exe 的游戏目录"
    if ($TxtGameDir.Text -and (Test-Path $TxtGameDir.Text)) { $dlg.SelectedPath = $TxtGameDir.Text }
    if ($dlg.ShowDialog() -eq "OK") {
        $TxtGameDir.Text = $dlg.SelectedPath
        Refresh-AllUI
    }
})

$BtnAutoFind.Add_Click({
    $TxtGameDir.Text = Find-GameDirectory
    Refresh-AllUI
    $LblStatus.Text = "已完成自动查找。"
})

$BtnReload.Add_Click({
    Refresh-AllUI
    $LblStatus.Text = "已重新读取当前配置。"
})

$BtnInstall.Add_Click({
    try {
        $LblStatus.Text = "正在安装汉化文件，请稍候..."
        $Form.Refresh()
        $count = Invoke-ModOperation { Install-Mod $TxtGameDir.Text.Trim() }
        Refresh-AllUI
        $LblStatus.Text = "安装完成！共写入 $count 个文件，可在游戏设置中选择「简体中文」。"
        [System.Windows.Forms.MessageBox]::Show("简体中文汉化补丁安装成功！（写入 $count 个文件）`r`n启动游戏后，在 Settings -> Language 中选择「简体中文」即可。", "安装成功", "OK", "Information") | Out-Null
    } catch {
        [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, "安装失败", "OK", "Error") | Out-Null
        $LblStatus.Text = "安装失败：$($_.Exception.Message)"
    }
})

$BtnUninstall.Add_Click({
    if ([System.Windows.Forms.MessageBox]::Show("确定卸载简体中文汉化插件并还原原始游戏文件吗？（玩家存档不会被删除）", "确认卸载", "YesNo", "Question") -ne "Yes") { return }
    try {
        Invoke-ModOperation { Restore-Mod $TxtGameDir.Text.Trim() }
        Refresh-AllUI
        $LblStatus.Text = "已卸载汉化插件并还原游戏目录。"
        [System.Windows.Forms.MessageBox]::Show("卸载还原完成。", "提示", "OK", "Information") | Out-Null
    } catch {
        [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, "卸载失败", "OK", "Error") | Out-Null
        $LblStatus.Text = "卸载失败：$($_.Exception.Message)"
    }
})

$BtnLaunch.Add_Click({
    $exe = Join-Path $TxtGameDir.Text.Trim() "AshenOZ.exe"
    if (-not (Test-Path $exe)) {
        [System.Windows.Forms.MessageBox]::Show("未找到 AshenOZ.exe", "提示", "OK", "Warning") | Out-Null
        return
    }
    Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe)
    $LblStatus.Text = "正在启动 AshenOZ.exe ..."
})

$BtnOpenHtml.Add_Click({
    if ($ComparisonHtml -and (Test-Path $ComparisonHtml)) {
        Start-Process $ComparisonHtml
    }
})

$BtnSaveCfg.Add_Click({ Save-Settings $true })

$BtnResetCfg.Add_Click({
    if ([System.Windows.Forms.MessageBox]::Show("确定恢复所有汉化字体与排版参数为默认值，并清除自定义单节点覆写吗？", "确认重置", "YesNo", "Question") -ne "Yes") { return }
    $dir = $TxtGameDir.Text.Trim()
    $userPath = Join-Path $dir "BepInEx\plugins\AshenOZ.Chinese\typography-user.json"
    if (Test-Path $userPath) { Remove-Item $userPath -Force }
    $ChkSimpleMode.Checked = $false
    $ChkUseRules.Checked = $true
    $ChkAutoShrink.Checked = $true
    $CmbMode.SelectedIndex = 0
    Select-ComboById $CmbHeadingFont $script:CurrentFontList "swei-jay-serif-sc-bold" 0
    Select-ComboById $CmbBodyFont $script:CurrentFontList "noto-serif-sc-medium" 2
    $TrkHeadingScale.Value = 20
    $TrkBodyScale.Value = 20
    $script:CurrentOverrides = New-Object System.Collections.Hashtable
    Save-Settings $false
    $LblStatus.Text = "已恢复默认配置。"
})

$BtnDelOverride.Add_Click({
    if ($LvOverrides.SelectedItems.Count -eq 0) { return }
    $key = $LvOverrides.SelectedItems[0].Text
    $script:CurrentOverrides.Remove($key)
    Save-Settings $true
    $LblStatus.Text = "已删除节点覆写：$key"
})

$BtnClearOverrides.Add_Click({
    if ($script:CurrentOverrides.Count -eq 0) { return }
    if ([System.Windows.Forms.MessageBox]::Show("确定清空全部单节点微调记录吗？", "确认清空", "YesNo", "Question") -ne "Yes") { return }
    $script:CurrentOverrides = New-Object System.Collections.Hashtable
    Save-Settings $true
    $LblStatus.Text = "已清空全部单节点覆写。"
})

Refresh-AllUI
[void]$Form.ShowDialog()
