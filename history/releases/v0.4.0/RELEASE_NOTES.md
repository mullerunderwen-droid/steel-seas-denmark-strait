## 钢海：丹麦海峡 (Steel Seas: Denmark Strait) v0.4.0 — Windows x64 & Android ARM64

基于 **Unity 6 (6000.0.85f2 URP)** 的二战 3D 回合制海战火炮与装甲模拟游戏，本次发布同时提供 **Windows 64 位免安装版** 与 **Android ARM64 横屏触控 APK**。

### 核心玩法与更新亮点
- **手动自由炮镜与多轮水花校射（敌我同规）**：去除自动必中提前量，加入光学初测误差；支持手动调整提前角与射距，依据水花反馈跨射修正。
- **模块化分区装甲带 + 7 舱段历史乘员机制**：还原四舰 1941.5.24 真实编制乘员（俾斯麦 2,092 / 欧根亲王 1,382 / 胡德 1,418 / 威尔士亲王 1,560），实装单炮塔受损、轮机降速、舵机卡死、胡德薄甲板弹药库殉爆与乘员失能沉没。
- **三段式炮弹追踪与敌舰正中央落点特写**：齐射末段与落水后 2.0s 将目标敌舰稳定置于画面正中央。
- **高精度 v2 船体建模 + 机动摆角跳弹**：四舰 Blender 4.2 重制建模，加减速/急转冲刷火控、48°~60°+ 摆角跳弹与稳舵 -15% 散布加成。
- **德语原生舰桥语音 (de-DE) + 完整中文字体 (NotoSansSC-Regular)**：8 条德语语音与无缺字中文字体全量内置。
- **双端操作适配**：
  - **Windows x64**：默认原生全屏 + F11 一键切换，完整键鼠操作。
  - **Android ARM64**：minSdk 26 / 	argetSdk 36 / OpenGLES3 / 横屏安全区自适应，完整底部触控战术栏、单指拖镜瞄准与双指捏合变倍。

### 安装与运行说明
- **Windows x64**：下载 SteelSeas_DenmarkStrait_v0.4.0_Win64.zip，解压后运行 SteelSeasDenmarkStrait.exe。
- **Android ARM64**：下载 SteelSeas_DenmarkStrait_v0.4.0_Android_arm64.apk 至 Android 8.0+ (ARM64) 手机安装（为开源 Debug 签名包，首次安装需允许未知来源应用）。

### 自动化验证与测试边界说明
- ^Gpksigner v2 签名与 ^Gapt2 清单/原生 ^Grm64-v8a SO 核验全部通过。
- Unity 6000.0.85f2 双阵营 12 回合自动验证、桌面端 -scope-regression、移动端触控 -mobile-preview -scope-regression 全部通过（0 错误），GPU 移动端触控预览实测平均 **237.5 FPS**。
- *说明：发布环境中未接入实体 Android 手机，真机触控手感与长时间发热续航待实机安装体验反馈。*

### SHA-256 校验值
```text
cc69c8dc0df8991d6707bade083a9f00bf0a0dc701bafe088e6f16c610d41abf  SteelSeas_DenmarkStrait_v0.4.0_Win64.zip
a6924eec6f7f1024e4dd95a703ea79620b31e100b33dbf8bf0079a54831feeee  SteelSeas_DenmarkStrait_v0.4.0_Android_arm64.apk
```
