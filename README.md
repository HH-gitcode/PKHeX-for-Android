# PKHeX for Android

> 把口袋里的「大木博士研究所」装进手机——随时随地给你的宝可梦体检、整队、换球、调性格，不再为了改一只精灵专门开电脑。

基于 **Kaphotics 与 PKHeX 贡献者开发的开源项目 [kwsch/PKHeX](https://github.com/kwsch/PKHeX)** 制作的非官方 Android 移植版。底层直连 **PKHeX.Core 26.12.02**，支持从初代红绿到《宝可梦传说 Z-A》全世代存档读写、相遇模板生成与中文合法性检查；前端采用零第三方 UI 框架的纯原生 Android 界面，专为单手触屏打磨。

---

## 这台「掌上电脑」现在能干嘛？

### 双面沉浸式界面（和而不同）
- **联盟训练家护照（存档主页）**：打开任意世代存档，顶栏自动切换为对应游戏主题色的深邃训练家护照，展示**历代 27 位官方主角原生立绘**（赤红、小遥、小光、斗子、芽衣、莎莉娜、小优、小照、小青直到 Z-A 主角，按版本与性别自动匹配），以及队伍 / 盒子精灵数 / 持有金钱一览条。空白工作区直接点卡片就能拉起本地存档导入，也能一键切换任意世代游戏。
- **双属性生态舞台（宝可梦编辑页）**：点进任何一只宝可梦，顶部瞬间展开专属双属性融合渐变舞台，无框悬浮立绘 + 磨砂玻璃属性徽章 + 顶部合法性实时胶囊；浅色/深色模式自动跟随系统切换。

### 真正懂玩家的精细编辑
- **资料与性格**：Gen 8+ 独立区分**原始性格**与**薄荷能力性格**；特性按**槽位 1 / 槽位 2 / 隐藏特性**清晰展示，不再把同 ID 特性糊成一团。
- **招式与 PP**：点击招式弹出带**绿色可学高亮**的搜索列表，每条招式支持一键循环调整 `PP↑ 0–3`，调换招式顺序也不会误清你的 PP 提升。
- **能力与王冠**：实时计算 6 项最终能力实数与动态彩色条、**性格红升蓝降（▲ / ▼）**、努力值总计进度条（`0 / 510`）、一键「满个体 / 清零努力值」，以及 Gen 7+ **6 项王冠特训可视化开关**。
- **来源与道具**：相遇地点与蛋地点升级为**中文可搜索列表**（随来源游戏实时联动），接入全套 **37 种官方精灵球图标**及携带道具/闪光/头目原生小图标，世代专有字段也配齐了中文标签。

### 更聪明的「一键合法」
拒绝一上来就把你辛辛苦苦练的 Lv.60 精灵重置成白板：
1. **优先原地精准修复**：缺《传说 Z-A》加强招式标志、招式记录/精通标志、回忆招式、PP、不合法奖章/球种/个别招式或超长初训家名？原地只改出错的那几项，等级、能力、训练家与合法招式原封不动。
2. **退化链自动进化**：像赛富豪（索财灵 999 硬币进化）这类野外抓不到的进化物种，自动从退化形态合法进化并补齐形态参数。
3. **保留项确认 + 冲突诊断**：确实需要按相遇模板重建时，弹出「保留项确认」面板让你自选锁定闪光、来源游戏、等级、对战配置或招式；如果遇到锁闪神兽或跨世代 HOME 追踪冲突，直接告诉你究竟哪一项卡住了，支持一键放宽重试。

### 全套存档工具箱
- 全存档合法性扫描、存档校验和检查、撤销 / 重做、原始存档 `.bak` 备份；
- 盒子 `‹ / ›` 快速翻页、整理盒子、单盒 / 全盒 `.bin` 导入导出、盒子 TSV 报告、支持「仅盒子 / 盒子与队伍」的 PKHeX 批量指令编辑；
- 训练家资料（含 Gen 3+ `SID16`）、背包、图鉴、事件标记、神秘礼物数据库、本地精灵文件夹数据库与 Showdown 文本导入导出；
- 导出存档副本不覆盖原档，Android 10+ 支持一键保存到 `下载/PKHeX/` 目录；切后台被系统回收也能自动恢复编辑中的草稿。

> 当前为持续迭代中的开发版，各世代专属冷门小编辑器仍在陆续移植，详细进度与真机/模拟器实测记录见 [功能对照与实测记录](功能对照.md)。红、水晶、绿宝石、白金、白、X、盾等跨世代样本均已在 MuMu 模拟器实测导出并用 Windows 原版 PKHeX 回读校验通过。

---

## 直接安装体验

前往 [Releases](https://github.com/HH-gitcode/PKHeX-for-Android/releases) 下载对应架构的 APK：
- **绝大多数手机**：安装 `*-arm64.apk`（Android 7.0+）
- **PC 安卓模拟器（如 MuMu）**：安装 `*-x64.apk`

---

## 本地构建与测试

需要 **.NET 11 SDK**、**.NET 10 目标框架**、`android` 工作负载、Android SDK 与 **JDK 21**。在仓库根目录执行：

```powershell
dotnet workload install android

# ARM64 手机包
dotnet build AndroidApp/AndroidApp.csproj -c Debug -r android-arm64

# x64 模拟器包
dotnet build AndroidApp/AndroidApp.csproj -c Debug -r android-x64
```

签名测试包位于 `AndroidApp/bin/Debug/net11.0-android/android-arm64/` 或 `android-x64/` 下的 `*-Signed.apk`。如需与正式版并存安装，可在命令末尾加上 `-p:ApplicationId=io.github.pocketeditor.qa`。

运行自动化测试：

```powershell
# 无需外部存档，直接跑 13 项核心编辑与一键合法单元测试
dotnet run --project Tests/Smoke.csproj -- --unit

# 使用自己的本地存档跑完整读写回环冒烟测试
dotnet run --project Tests/Smoke.csproj -- "C:/saves/white.sav"
```

---

## 仓库结构

| 目录 | 说明 |
|---|---|
| `AndroidApp` | 零依赖原生 Android 界面、双模式主题、主角立绘/球种/头像资源、文件选择与导出 |
| `Editor` | 平台无关的存档会话、成员草稿、退化链与原地一键合法引擎 |
| `vendor/PKHeX.Core` | 随仓库提供的上游 PKHeX 核心源码（26.12.02） |
| `Tests` | 独立单元测试（`--unit`）、存档冒烟测试、MuMu 模拟器脚本与桌面回读工具 |

---

## 开源许可与致谢

本项目沿用 **GNU GPL v3**，保留上游作者署名与许可证，详见 [LICENSE](LICENSE) 与 [vendor/LICENSE](vendor/LICENSE)。

- 核心引擎与球种/道具叠加图来自 [kwsch/PKHeX](https://github.com/kwsch/PKHeX)
- 宝可梦头像来自 PKHeX.Drawing.PokeSprite（致谢 [pokesprite](https://github.com/msikma/pokesprite) 与 [National Pokédex – Icon Dex](https://www.deviantart.com/pikafan2000/art/National-Pokedex-Version-Delta-Icon-Dex-824897934)）
- 历代主角原生训练家立绘来自 [Pokémon Showdown](https://play.pokemonshowdown.com/sprites/trainers/) 公共精灵资源
- 跨世代测试样本参考 [PKSav test saves](https://github.com/ncorgan/pksav-test-saves)、[RoC’s PC](https://github.com/ReignOfComputer/RoCs-PC) 与 [SHRetro 存档集](https://github.com/SHRetro/Pokemon-Home-and-Save-File-Backups)（玩家存档不随仓库分发）
