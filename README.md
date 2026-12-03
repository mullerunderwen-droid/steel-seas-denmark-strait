# 钢海：丹麦海峡 (Steel Seas: Denmark Strait)

[![Release](https://img.shields.io/github/v/release/mullerunderwen-droid/steel-seas-denmark-strait)](https://github.com/mullerunderwen-droid/steel-seas-denmark-strait/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Unity](https://img.shields.io/badge/Unity-6000.0.85f2%20URP-black)](https://unity.com/)
[![Platforms](https://img.shields.io/badge/Platforms-Windows%20x64%20%7C%20Android%20ARM64-brightgreen)](https://github.com/mullerunderwen-droid/steel-seas-denmark-strait/releases/tag/v0.4.0)

一款基于 **Unity 6 (`6000.0.85f2`, URP)** 开发的二战 3D 回合制海战火炮与装甲模拟游戏，还原 1941 年 5 月 24 日丹麦海峡海战中 **俾斯麦号 (KMS Bismarck)**、**欧根亲王号 (KMS Prinz Eugen)** 对决 **胡德号 (HMS Hood)** 与 **威尔士亲王号 (HMS Prince of Wales)** 的经典战局。支持 **Windows 64 位** 与 **Android ARM64** 手机横屏游玩。

---

## 立即下载 / Download (`v0.4.0`)

前往 **[Releases (`v0.4.0`)](https://github.com/mullerunderwen-droid/steel-seas-denmark-strait/releases/tag/v0.4.0)** 下载预编译安装包：

| 平台 | 文件名 | 大小 | 说明 |
| --- | --- | --- | --- |
| **Windows x64** | `SteelSeas_DenmarkStrait_v0.4.0_Win64.zip` | 55.15 MB | 免安装绿色版，解压后双击 `SteelSeasDenmarkStrait.exe` 运行 |
| **Android ARM64** | `SteelSeas_DenmarkStrait_v0.4.0_Android_arm64.apk` | 36.09 MB | Android 8.0+ (API 26–36) ARM64 横屏触控版（Debug 签名，安装时允许未知来源即可） |
| **校验文件** | `SHA256SUMS.txt` | — | 双端安装包 SHA-256 校验值 |

---

## 游戏实机截图 / Screenshots

| 俾斯麦号 v2 高精度舰体建模 | 望远镜手动瞄准与水花校射 |
| :---: | :---: |
| ![Bismarck Close-Up](Screenshots/02_Bismarck_CloseUp.png) | ![Binocular Aiming](Screenshots/06_Binocular_Aiming.png) |

| 三段式炮弹追踪与敌舰居中落点特写 | 移动端横屏触控 HUD (`0.4.0`) |
| :---: | :---: |
| ![Shell Follow Impact](Screenshots/07b_ShellFollow_EnemyCentered.png) | ![Android Mobile Touch HUD](Screenshots/09_Android_MobileTouchHUD.png) |

---

## 核心特性 / Key Features

1. **手动自由炮镜与多轮水花校射（敌我同规）**
   - 取消自动必中提前量，加入光学测距初始误差；开镜后可自由摇镜调整方位提前角与装定射距，依据水柱远近/前后反馈多轮跨射修正。
2. **模块化分区装甲带 + 7 舱段历史乘员机制**
   - 还原 1941 年 5 月 24 日四舰真实编制乘员（俾斯麦 2,092 / 欧根亲王 1,382 / 胡德 1,418 / 威尔士亲王 1,560）。
   - 精准判定主装甲带、甲板装甲、单座炮塔损毁、轮机降速、舵机卡死无法转向、胡德号 76mm 薄甲板大落角弹药库殉爆，以及有效乘员 `< 22%` 失能沉没。
3. **三段式炮弹追踪与敌舰正中央落点观测**
   - 齐射后镜头平顺切入炮弹飞行轨迹，并在末段与落水后 `2.0s` 将目标敌舰稳定置于画面正中央，清晰检视水柱分布与装甲毁伤。
4. **机动战术与摆角跳弹**
   - 强化加减速/紧急制动与舵效，高速急转带舰体外倾与敌方火控解算冲刷；支持 `48°~60°+` 摆角跳弹区间与稳舵齐射 `-15%` 散布加成。
5. **德军原生德语 (`de-DE`) 舰桥语音 + 中文字体完整内嵌**
   - 内置 8 条德语舰桥实战语音及 `NotoSansSC-Regular` 字体，避免 Android/Windows 缺字方块。
6. **Windows 全屏键鼠 + Android 横屏触控双端适配**
   - 桌面端默认原生全屏并支持 `F11` 一键切换；移动端自动启用安全区适配（SafeArea）、大号底部触控栏、单指拖镜瞄准与双指捏合变倍。

---

## 操作说明 / Controls

### Windows 键鼠
- `Shift`：开镜 / 收镜（望远镜火控模式）
- 鼠标移动 / 滚轮：开镜时自由移动准星调整提前角与射距（按住 `Alt` 呼出鼠标点击 HUD 按钮）；第三人称下旋转与缩放镜头
- `W` / `S`：加减速（全速 / 巡航 / 慢车 / 紧急制动）
- `A` / `D`：左舵 / 右舵转向
- `Tab` / `1` / `2`：切换目标与己方军舰
- `Space` / 点击「确认本轮命令」：结算本回合机动与齐射
- `F11`：全屏 / 窗口化切换；`Esc`：暂停菜单

### Android 横屏触控
- **单指拖动**：旋转观察视角；开镜状态下直接拖动准星微调方位提前角与射距
- **双指张合**：缩放视角 / 调整望远镜倍率
- **底部战术触控栏**：一键切换 1/2 号舰、目标、开镜/收镜、AP/HE 弹种、全齐射/半齐射、损管、加减速、左右舵、精细修距/提前角、授权开火与确认本轮命令

---

## 从源码构建 / Build from Source

需要 **Unity `6000.0.85f2`**（含 Windows Build Support 与 Android Build Support / IL2CPP / NDK / OpenJDK）。

```powershell
# 构建 Windows 64 位独立版（含资产校验 + 12 回合双阵营自动验证）
Unity.exe -batchmode -nographics -quit -buildTarget Win64 `
  -projectPath "./SteelSeasDenmarkStrait" `
  -executeMethod SteelSeas.EditorTools.FinalDemoBuilder.BuildWindowsDemo

# 构建 Android ARM64 APK（需设置 STEELSEAS_ANDROID_TOOLS 指向包含 OpenJDK/SDK/NDK 的目录）
$env:STEELSEAS_ANDROID_TOOLS = "R:\"
Unity.exe -batchmode -nographics -quit -buildTarget Android `
  -projectPath "./SteelSeasDenmarkStrait" `
  -executeMethod SteelSeas.EditorTools.FinalDemoBuilder.BuildAndroidDemo
```

更多架构与设计文档请见 [DOCS_架构与回合规则说明.md](DOCS_架构与回合规则说明.md) 与 [ASSETS_资产来源与许可证清单.md](ASSETS_资产来源与许可证清单.md)。

---

## 开源许可 / License

- 源代码与原创模型/贴图/音频采用 **[MIT License](LICENSE)** 开源。
- 内嵌中文字体 `NotoSansSC-Regular.ttf` 遵循 **SIL Open Font License 1.1**，详见 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt)。
