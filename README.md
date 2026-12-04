# Atlantic Fleet（大西洋舰队）v1.2.1

Unity 6 6000.0.85f2 / URP 17.0.4 实时海战演示版，支持 Windows x64 与 Android ARM64（Android 8.0+）。包含五场历史战役、35 艘舰艇与 27 套舰型。

## v1.2.1 数值修复

- 鱼雷再装填由 45 秒延长至 150 秒；驱逐舰备用齐射由 3 次减为 2 次，其他搭载鱼雷的舰艇由 2 次减为 1 次。
- 敌舰和自动协同友舰在 6.5 公里内才主动发射鱼雷；玩家仍可在鱼雷本身射程内手动装定、发射。
- 驱逐舰 AP 穿甲值下调 45%，直接乘员伤害系数下调 35%，HE 基础点火率下调 70%。
- 驱逐舰 HE 的直接伤害、点火与模块损伤概率随命中部位装甲厚度衰减，避免小口径炮隔着厚装甲造成过强伤害；对薄装甲目标仍有效。
- 针对上述数值补充验证，并保留原有战斗、桌面及触屏回归。

## v1.2.0 主要功能

- 实时航行、射击与炮塔独立装填；HUD 显示战时、装填倒计时及时间倍速。
- 两段式鱼雷：第一次按 T 旋出鱼雷管并显示海面瞄准扇面，第二次按 T 发射；Ctrl+T 取消装定。
- 炮弹追踪绑定所选齐射，防止密集编队中切换到其他舰艇的炮弹。
- AI 每份水花校射反馈只消费一次，避免实时循环重复修正。
- 更新桌面与触屏 HUD，保留五大非对称战役、侦察机、烟幕、友舰协同与结算界面修复。

## 下载与运行

[下载 v1.2.1](https://github.com/mullerunderwen-droid/steel-seas-denmark-strait/releases/tag/v1.2.1)

- Windows：解压 AtlanticFleet_v1.2.1_Win64.zip，运行 AtlanticFleet.exe，保持数据文件夹与程序同目录。
- Android：安装 AtlanticFleet_v1.2.1_Android_arm64.apk。包名 com.atlanticfleet.naval，versionCode 1201，minSdk 26，targetSdk 36，arm64-v8a；使用 Android Debug 开发签名，APK v2 签名验证通过。
- SHA256SUMS.txt 提供安装包校验值。

## 操作

- Shift 开关望远镜；鼠标瞄准；按住 Alt 显示光标操作按钮。
- 1–5 切换友舰，Tab 切换目标；W/S 调速，A/D 转向，Q/E 满舵规避。
- 方向键修正射距与提前角，Ctrl 精调；左键或 Space 立即开炮（追踪时 Space 用于跳过）。
- T 装定/发射鱼雷，Ctrl+T 取消；R 弹射侦察机，G 烟幕，F 损管，X 时间倍速，V 追踪最近齐射。
- Esc 暂停，F11 全屏；战斗结束后 R 重开、Esc 返回主菜单。
- Android 横屏：拖动观察/瞄准、双指缩放，使用屏幕上的航行、射击与战术按钮。

## 验证

- Unity 全量验证：双阵营模拟、五场战役、装甲与乘员模块、实时装填门控、鱼雷装定/发射、追踪锁定、友舰协同、侦察/烟幕/规避通过，详见 VerificationReport_12Rounds.txt。
- Windows 桌面与 -mobile-preview 触屏模式的 -scope-regression 均通过，包含结算界面点击与鼠标释放。
- Android ARM64 APK 构建成功且签名、版本和架构已核验；未在实体 Android 设备上运行。

## 构建

使用 Unity 6000.0.85f2 打开项目。Tools/Build-Demos.ps1 接收 -UnityExe 与 -AndroidTools；Android 工具目录包含 OpenJDK、SDK 与 NDK。入口为 SteelSeas.EditorTools.FinalDemoBuilder.BuildWindowsDemo / BuildAndroidDemo。

![实时海战 HUD](Screenshots/19_v12_RealtimeCombatHUD.png)
