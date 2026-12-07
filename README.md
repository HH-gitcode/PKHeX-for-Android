# PKHeX for Android

基于 **Kaphotics 与 PKHeX 贡献者开发的开源项目 PKHeX** 制作的非官方 Android 移植版。项目使用 PKHeX.Core **26.12.02** 读取和写入存档、生成相遇个体并检查合法性。本仓库开发了中文 Android 触屏界面、编辑流程和系统文件选择器集成。桌面原版和上游贡献者信息见 [kwsch/PKHeX](https://github.com/kwsch/PKHeX)。

## 当前可以做什么

修改存档里的成员：打开存档 → 选择队员或盒子成员 → 编辑 → 应用到当前位置 → 导出存档副本。可以连续修改多只，最后一起导出。

启动即进入《传说 Z-A》的空白存档与个体编辑器。直接编辑当前草稿，或通过“文件”打开存档、打开单只文件、切换游戏或载入相遇模板。点“盒子与存档”查看盒子，再点“个体编辑”可继续草稿。

在编辑页返回会询问是否放弃草稿。在队伍或盒子页按系统返回键会关闭存档并回首页，有尚未导出的修改时会先提示。

- 要改种类，点已有成员 → **编辑** → **资料** → **更改物种** → 选择物种与形态 → **应用到当前位置**。
- 从首页独立创建宝可梦，选择空白个体或相遇模板，也可以直接打开单只文件。编辑时可查看当前草稿的中文合法性报告。
- 检查整个存档，整理盒子，导入导出单只或盒子数据，使用批量编辑、Showdown 文本以及部分训练家、背包与图鉴工具。
- 用 **导出存档副本** 保存结果。Android 10 及以上可以直接保存到下载目录下的 PKHeX 文件夹。

当前为开发测试版。各游戏专用编辑器仍在移植，具体功能及验证范围见[功能对照与实测记录](功能对照.md)。红、水晶、绿宝石、白金、白、X、盾的样本已在 MuMu 中打开并导出，副本已用 Windows 版 PKHeX 回读。

## 构建和安装

需要 .NET 11 SDK、.NET 10 目标框架、Android 工作负载、Android SDK 和 JDK 21。最低系统版本为 Android 7.0。以下命令在仓库根目录执行。

```powershell
dotnet workload install android
# ARM64 手机
dotnet build AndroidApp/AndroidApp.csproj -c Debug -r android-arm64
# x64 安卓模拟器
dotnet build AndroidApp/AndroidApp.csproj -c Debug -r android-x64
```

对应架构的签名测试 APK 位于 `AndroidApp/bin/Debug/net11.0-android/android-arm64/` 或 `android-x64/`。将其中的 `*-Signed.apk` 安装到设备即可。要与原应用并存，可在构建命令末尾加上 `-p:ApplicationId=io.github.pocketeditor.qa`。

## 源码、测试与许可

| 目录 | 内容 |
|---|---|
| AndroidApp | Android 界面、头像资源、文件选择与导出 |
| Editor | 存档会话、草稿、盒子操作和合法性检查 |
| vendor/PKHeX.Core | 随仓库提供的上游 PKHeX 核心源码 |
| Tests | 核心测试、MuMu 界面测试和桌面回读工具 |

用自己的测试存档运行 `dotnet run --project Tests/Smoke.csproj -- "C:/saves/white.sav"`。测试使用的玩家存档不随仓库分发。跨世代测试样本来源包括 [PKSav test saves](https://github.com/ncorgan/pksav-test-saves)、[RoC’s PC](https://github.com/ReignOfComputer/RoCs-PC) 和 [SHRetro 存档集](https://github.com/SHRetro/Pokemon-Home-and-Save-File-Backups)。

本项目沿用 GNU GPL v3，保留上游作者署名及许可证。见[项目许可证](LICENSE)和[上游许可证副本](vendor/LICENSE)。宝可梦头像来自上游 PKHeX.Drawing.PokeSprite 资源，相关美术致谢包括 [pokesprite](https://github.com/msikma/pokesprite) 和 [National Pokédex – Icon Dex](https://www.deviantart.com/pikafan2000/art/National-Pokedex-Version-Delta-Icon-Dex-824897934)。
