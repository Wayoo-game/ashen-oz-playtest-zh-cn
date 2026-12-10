# The Ashen OZ Playtest 简体中文汉化

适配 **2026 年 12 月 10 日 Windows Steam Playtest**，含 1,601 条简中译文。补丁加载后可在 **Settings → Language** 选择简体中文。

## 玩家安装

从 [Release v0.4.0-r3](https://github.com/Wayoo-game/ashen-oz-playtest-zh-cn/releases/tag/v0.4.0-r3) 下载附件 **AshenOZ-Playtest-ZH-CN-v0.4.0-r3.zip**。退出游戏，完整解压后双击 **安装汉化.bat**，再从 Steam 启动游戏。自动查找失败时，打开 **汉化设置与安装器.bat**，手动选择包含 AshenOZ.exe 的目录。 [完整玩家说明](docs/Player-README.md)

## 字体

- **标题**默认使用狮尾鸴宋体 SC Bold，字重较粗，适合标题和栏目名。
- **正文**默认使用 Noto Serif SC Medium，用于对话、道具说明和菜单正文。
- 补丁共有 **9 套宋体预设**，还可选思源宋体 SC/CN 和源流明体 TW。默认模式下可在游戏内按 **F8** 实时调整标题和正文字体，也可以在 **汉化设置与安装器.bat** 里设置。字体采用 SIL Open Font License 1.1，许可文件随安装包附带。 [完整预设列表](assets/runtime-fonts.json)

## 从源码构建和安装

1. 克隆仓库，或者在 GitHub 点击 **Code → Download ZIP** 后解压。安装可构建 `net6.0` 的 .NET SDK。
2. 如果游戏目录还没有 `BepInEx/interop`，安装 **6.0.0-be.793（Windows x64 IL2CPP）** 的 BepInEx 到游戏目录，通过 Steam 启动游戏一次，再退出。若已经装过本仓库的 r2 补丁并启动过游戏，通常可直接走下一步。 [BepInEx 对应构建](https://builds.bepinex.dev/projects/bepinex_be)
3. 在仓库根目录打开 PowerShell 并运行下面的命令，把路径换成你电脑上的 Steam 游戏目录。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build-FromSource.ps1 -GameDirectory "D:\SteamLibrary\steamapps\common\The Ashen OZ Playtest" -Install
```

脚本使用这份源码重新编译 `AshenOZ.Chinese.dll`，读取仓库内的简中语言表和排版配置，并安装构建结果。r2 下载包提供已校验的加载器、字体和安装资源。如果你已经下载了 r2 ZIP，可以加 `-ReleaseZip "D:\Downloads\AshenOZ-r2.zip"`。

只想构建时，省略 `-Install`。加 `-Pack` 会同时生成一个可分发的 ZIP。产物路径显示在终端，默认位于 `.build` 下。

## 仓库内容

- `src/AshenOZ.Chinese` 内含 C# 汉化插件和项目文件。
- `assets` 内含简中语言表、字体配置、排版规则和游戏构建校验值。
- `tools/ModSettingsUI.ps1` 用于安装、卸载和字体设置。
- `Build-FromSource.ps1` 从源码编译并组合安装包。

BepInEx 和字体沿用各自的上游许可。 [BepInEx 对应源码](https://github.com/BepInEx/BepInEx/tree/dbc82f05b8ea34833de5b6a723eb60dd8398e0b1)
