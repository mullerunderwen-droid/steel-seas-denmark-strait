# Atlantic Fleet (大西洋舰队) — v1.0.0

[![Release](https://img.shields.io/github/v/release/mullerunderwen-droid/steel-seas-denmark-strait)](https://github.com/mullerunderwen-droid/steel-seas-denmark-strait/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Unity](https://img.shields.io/badge/Unity-6000.0.85f2%20URP-black)](https://unity.com/)
[![Platforms](https://img.shields.io/badge/Platforms-Windows%20x64%20%7C%20Android%20ARM64-brightgreen)](https://github.com/mullerunderwen-droid/steel-seas-denmark-strait/releases/tag/v1.0.0)

基于 **Unity 6 (`6000.0.85f2`, URP)** 打造的经典二战 3D 回合制海战火炮与装甲模拟游戏 **Atlantic Fleet（大西洋舰队）**，完整收录 **5 场二战真实历史舰对舰战役（独立关卡、难度逐关递增）**、**5 大海军势力（德国、英国、意大利、美国、法国）** 与 **19 艘独立 Blender 4.2 差异化 3D 建模的历史名舰**，同步支持 **Windows 64 位** 与 **Android ARM64 手机横屏触控**！

---

## 立即下载 / Download (`v1.0.0`)

前往 **[GitHub Releases (`v1.0.0`)](https://github.com/mullerunderwen-droid/steel-seas-denmark-strait/releases/tag/v1.0.0)** 下载双端免安装版本：

| 平台 | 文件名 | 说明 |
| --- | --- | --- |
| **Windows x64** | `AtlanticFleet_v1.0.0_Win64.zip` | 解压后直接运行 `AtlanticFleet.exe`（默认原生全屏，`F11` 切换） |
| **Android ARM64** | `AtlanticFleet_v1.0.0_Android_arm64.apk` | Android 8.0+ (API 26–36) ARM64 横屏触控版（包名 `com.atlanticfleet.naval`，应用名 `Atlantic Fleet`） |
| **校验文件** | `SHA256SUMS.txt` | 双端安装包 SHA-256 校验值 |

---

## 五大历史战役与 19 艘独立建模名舰

| 关卡 | 历史战役与日期 | 参战国家 | 登场历史舰艇（每舰独立 3D 建模 + 历史迷彩） | 难度与海况 |
| :---: | --- | --- | --- | --- |
| **01** | **拉普拉塔河口海战** *(1939.12.13)* | 德国 vs 英国 | **格拉夫·斯佩号** (`2×3 283mm` 袖珍战列舰) vs **埃克塞特号** (`3×2 203mm`) + **阿贾克斯号** (`4×2 152mm`) | **★☆☆☆☆ 入门** · 南大西洋晴朗晨光 |
| **02** | **卡拉布里亚海战** *(1940.07.09)* | 英国 vs 意大利 | **厌战号** (`4×2 381mm`) + **格洛斯特号** (`4×3 152mm`) vs **朱利奥·凯撒号** (`2×3+2×2 320mm` 红白条纹舰艏) + **扎拉号** (`4×2 203mm` 150mm铁甲重巡) | **★★☆☆☆ 标准** · 地中海碧海烈日 |
| **03** | **丹麦海峡海战** *(1941.05.24)* | 德国 vs 英国 | **俾斯麦号** (`4×2 380mm`) + **欧根亲王号** (`4×2 203mm`) vs **胡德号** (`4×2 381mm`) + **威尔士亲王号** (`2×4+1×2 356mm`) | **★★★☆☆ 经典** · 北大西洋冰岛晨雾 |
| **04** | **卡萨布兰卡海战** *(1942.11.08)* | 美国 vs 法国 | **马萨诸塞号** (`3×3 406mm` 南达科他级) + **塔斯卡卢萨号** (`3×3 203mm`) vs **让·巴尔号** (`2×4 380mm` 全前置四联装) + **普里莫盖号** (`4×2 155mm`) | **★★★★☆ 困难** · 摩洛哥大西洋金晨 |
| **05** | **北角海战** *(1943.12.26)* | 德国 vs 英国 | **沙恩霍斯特号** (`3×3 283mm` 350mm主装) + **Z-29 驱逐舰** (`1×2+2×1 150mm` 36节极速) vs **约克公爵号** (`2×4+1×2 356mm`) + **贝尔法斯特号** (`4×3 152mm`) | **★★★★★ 炼狱** · 北冰洋极夜寒潮微光 |

---

## 实机截图 / Screenshots

| Atlantic Fleet 五大历史战役主菜单 | 卡拉布里亚海战 · 意军朱利奥·凯撒号 |
| :---: | :---: |
| ![Atlantic Fleet Main Menu](Screenshots/11_AtlanticFleet_MainMenu.png) | ![Calabria Regia Marina](Screenshots/12_Calabria_RegiaMarina.png) |

| 卡萨布兰卡海战 · 法军让·巴尔号全前置四联装 | 北角海战 · 德军沙恩霍斯特号极夜迷彩 |
| :---: | :---: |
| ![Casablanca Jean Bart](Screenshots/13_Casablanca_USN_vs_MN.png) | ![North Cape Scharnhorst](Screenshots/14_NorthCape_ArcticBattle.png) |

| Android 横屏触控 HUD · 美军马萨诸塞号 (406mm) | 三段式炮弹追踪与敌舰居中落点特写 |
| :---: | :---: |
| ![Atlantic Fleet Mobile HUD](Screenshots/15_AtlanticFleet_MobileHUD.png) | ![Shell Follow Impact](Screenshots/07b_ShellFollow_EnemyCentered.png) |

---

## 核心模拟特性
- **手动自由炮镜与多轮水花校射（敌我同规）**：无自动必中提前量，敌我均受光学测距初测误差约束，需依据水花反馈多轮跨射校准；不同关卡逐级递进我方视野/初测误差与敌军火控水平。
- **模块化分区装甲带 + 7 舱段历史乘员机制**：还原 19 艘战舰真实编制乘员与装甲带/甲板厚度，精确判定单炮塔受损、轮机降速、舵机卡死、胡德薄甲板弹药库殉爆与乘员失能沉没。
- **机动规避与摆角跳弹**：加减速/急转冲刷敌方火控解算，`48°~60°+` 摆角跳弹区间（特别适合让·巴尔号全前置炮塔舰艏摆角！），稳舵齐射 `-15%` 散布加成。
- **双端无缝体验**：Windows 键鼠全屏 + Android 横屏触控（安全区自适应、单指拖镜瞄准、双指捏合变倍、大号战术触控栏）。

---

## 开源许可 / License
- 源代码与原创模型/贴图/音频采用 **[MIT License](LICENSE)** 开源。
- 内嵌中文字体 `NotoSansSC-Regular` 遵循 **SIL Open Font License 1.1**，详见 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt)。
