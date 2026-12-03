# 树叶药膏开局

《杀戮尖塔 2》模组。在已解锁涅奥的普通单人对局中，涅奥的第三个选项固定为树叶药膏，另外两个祝福仍由游戏生成。

选中药膏后，左边显示打击将变成的牌，右边显示防御将变成的牌。点击牌面可以放大查看。点 **再摇一次** 会同时重抽两张，次数不限，地图保持原样。点 **就用这组** 后才替换两张基础牌，并一次性扣除药膏的最大生命代价（v0.114.0 为 12 点）。

![铁甲战士的树叶药膏开局，两张候选牌下方是重抽和确认按钮](开局预览.png)

## 安装

1. 从 [Releases](https://github.com/yzsr3/sts2-leafy-start/releases/latest) 下载模组的 ZIP 安装包。
2. 在 Steam 库中右键《杀戮尖塔 2》，选择「管理」→「浏览本地文件」。
3. 将压缩包中的整个 `LeafyStart` 文件夹解压到游戏的 `mods` 目录。解压后应能找到 `mods/LeafyStart/LeafyStart.dll` 和 `mods/LeafyStart/LeafyStart.json`。
4. 启动游戏，在模组列表中确认「树叶药膏开局」已启用，然后开始一局普通单人游戏。

已在 Windows 版 v0.114.0 实测。插件在无自定义修改器的普通单人模式生效。

## 从源码构建

安装 .NET 9 SDK，并将下方的路径改为本机游戏安装目录。在项目目录运行以下 PowerShell 命令。

```powershell
dotnet build -c Release "-p:GameDir=D:\SteamLibrary\steamapps\common\Slay the Spire 2"
```

构建会从本机游戏目录引用游戏程序集。编译后的 DLL 和模组清单位于 `bin/Release/net9.0/`。
