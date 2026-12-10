# The Ashen OZ Playtest 简体中文汉化

> 本mod的翻译和制作依靠Antigravity完成，如有纰漏或者bug，以及修改意见，敬请指出！
> [提交反馈](https://github.com/Wayoo-game/ashen-oz-playtest-zh-cn/issues)

[English version](#english)

适配 **2026 年 12 月 10 日 Windows Steam Playtest**，含 1,601 条简中译文和 **9 套可选的开源字体预设**。补丁加载后可在 **Settings → Language** 选择简体中文。

## 游戏官方链接

- [Discord](https://discord.com/channels/1442881877558956148)
- [Twitter（X）](https://x.com/OzAshborne)

## 玩家安装

从 [Release v0.4.0-r3](https://github.com/Wayoo-game/ashen-oz-playtest-zh-cn/releases/tag/v0.4.0-r3) 下载附件 **AshenOZ-Playtest-ZH-CN-v0.4.0-r3.zip**。退出游戏，完整解压后双击 **安装汉化.bat**，再从 Steam 启动游戏。自动查找失败时，打开 **汉化设置与安装器.bat**，手动选择包含 AshenOZ.exe 的目录。 [完整玩家说明](docs/Player-README.md)

**百度网盘备用下载**（提取码 `c57b`）。 [百度网盘](https://pan.baidu.com/s/1HIYCI0u-705Gz2zC54r1Qw?pwd=c57b)

## 翻译对照表

仓库根目录的 `翻译对照表.html` 收录全部 **1,601 条**文本，可逐条查看英文原文、日文参考与简体中文译文，也可按关键词查找。在 GitHub 打开文件后，点击 **Download raw file** 下载，再用浏览器打开即可离线查看。 [翻译对照表.html](./翻译对照表.html)

## 字体

- **标题**默认使用狮尾简中宋体 SC Bold，字重较粗，适合标题和栏目名。
- **正文**默认使用 Noto Serif SC Medium，用于对话、道具说明和菜单正文。
- 补丁共有 **9 套宋体预设**，还可选思源宋体 SC/CN 和源流明体 TW。默认模式下可在游戏内按 **F8** 实时调整标题和正文字体，也可以在 **汉化设置与安装器.bat** 里设置。字体采用 SIL Open Font License 1.1，许可文件随安装包附带。 [完整预设列表](assets/runtime-fonts.json)

**开源字体项目**

- [狮尾简中宋体](https://github.com/max32002/swei-jay-serif)
- [Noto Serif SC](https://fonts.google.com/noto/specimen/Noto+Serif+SC)
- [思源宋体 SC / CN](https://github.com/adobe-fonts/source-han-serif/releases/tag/2.003R)
- [源流明体 TW](https://github.com/ButTaiwan/genryu-font/releases/tag/v2.100)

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

---

## English

The Ashen OZ Playtest Simplified Chinese Patch targets the **December 10, 2026 Windows Steam Playtest build** and includes 1,601 Simplified Chinese translations and **nine selectable presets using open-source fonts**. Once the patch is loaded, select **简体中文** under **Settings → Language**.

> This mod was translated and built with the help of Antigravity. Please let us know if you find a translation error or bug, or have suggestions for improvement. [Submit feedback](https://github.com/Wayoo-game/ashen-oz-playtest-zh-cn/issues)

### Official game links

- [Discord](https://discord.com/channels/1442881877558956148)
- [Twitter (X)](https://x.com/OzAshborne)

### Installation

Download **AshenOZ-Playtest-ZH-CN-v0.4.0-r3.zip** from the release page. Close the game, extract the entire ZIP, then double-click **安装汉化.bat** (Install Patch). Launch the game from Steam. If the installer cannot find the game automatically, run **汉化设置与安装器.bat** (Patch Settings and Installer) and select the folder containing **AshenOZ.exe**. [Release v0.4.0-r3](https://github.com/Wayoo-game/ashen-oz-playtest-zh-cn/releases/tag/v0.4.0-r3) · [Full player guide in Chinese](docs/Player-README.md)

**Baidu Netdisk mirror** (extraction code `c57b`). [Baidu Netdisk](https://pan.baidu.com/s/1HIYCI0u-705Gz2zC54r1Qw?pwd=c57b)

### Translation comparison

The `翻译对照表.html` file in the repository root contains **all 1,601 entries**, with searchable columns for the original English text, Japanese reference text, and Simplified Chinese translations. Open the file on GitHub, select **Download raw file**, then open the downloaded HTML in your browser for offline use. [Translation comparison table](./翻译对照表.html)

### Fonts

- **Headings** use Swei Jay Serif CJK SC Bold by default, a heavier weight for titles and section headings.
- **Body text** uses Noto Serif SC Medium by default for dialogue, item descriptions, and menu text.
- The patch includes **nine serif presets**, including Source Han Serif SC/CN and GenRyuMin2 TW. In the default mode, press **F8** in-game to adjust heading and body fonts, or use **汉化设置与安装器.bat**. Font license files are included with the patch under the SIL Open Font License 1.1. [Full preset list](assets/runtime-fonts.json)

**Open-source font projects**

- [Swei Jay Serif](https://github.com/max32002/swei-jay-serif)
- [Noto Serif SC](https://fonts.google.com/noto/specimen/Noto+Serif+SC)
- [Source Han Serif SC / CN](https://github.com/adobe-fonts/source-han-serif/releases/tag/2.003R)
- [GenRyuMin2 TW](https://github.com/ButTaiwan/genryu-font/releases/tag/v2.100)

### Build and install from source

1. Clone the repository or choose **Code → Download ZIP** on GitHub and extract it. Install a .NET SDK that can target `net6.0`.
2. If your game folder has no `BepInEx/interop` directory, install **BepInEx 6.0.0-be.793 (Windows x64 IL2CPP)** into it. Start the game once through Steam, then quit. If you have already installed the r2 patch from this repository and launched the game, you can usually go straight to the next step. [BepInEx builds](https://builds.bepinex.dev/projects/bepinex_be)
3. Open PowerShell in the repository root. Run the command below with the path to your Steam game folder.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build-FromSource.ps1 -GameDirectory "D:\SteamLibrary\steamapps\common\The Ashen OZ Playtest" -Install
```

The script rebuilds `AshenOZ.Chinese.dll` from this source, uses the repository's Simplified Chinese language and typography files, and installs the result. The r2 download provides the verified loader, fonts, and installer assets. If you already have the r2 ZIP, add `-ReleaseZip "D:\Downloads\AshenOZ-r2.zip"`.

Omit `-Install` to build without installing. Add `-Pack` to generate a distributable ZIP. The script prints the output path, which defaults to a subfolder of `.build`.

### Repository contents

- `src/AshenOZ.Chinese` contains the C# localization plugin and project file.
- `assets` contains the Simplified Chinese language file, font configuration, typography rules, and game build checksums.
- `tools/ModSettingsUI.ps1` provides installation, uninstallation, and font settings.
- `Build-FromSource.ps1` compiles the plugin and assembles the installer package.

BepInEx and the fonts retain their respective upstream licenses. [Corresponding BepInEx source](https://github.com/BepInEx/BepInEx/tree/dbc82f05b8ea34833de5b6a723eb60dd8398e0b1)
