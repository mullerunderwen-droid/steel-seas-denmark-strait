## Atlantic Fleet（大西洋舰队）v1.1.1 热修复

### 修复内容
- **修复战斗结束界面鼠标未解锁、点不动“再次挑战本关 / 返回主菜单”的 Bug**：
  - NavalCameraRig 在 TurnPhase.BattleEnded 期间自动退出望远镜与炮弹追踪模式并每帧保持光标解锁可见，不再重新锁死鼠标；
  - EndPanel 结算标题与战报文本关闭 aycastTarget、按 8~9 舰大舰队自动缩放字号防溢出，按钮改为底部居中锚点，并新增 [R] 再次挑战 / [Esc] 返回主菜单快捷键；
  - MainMenuUI.Start() 与场景切换前显式重置 Time.timeScale = 1f 与鼠标光标状态；
  - 新增桌面与触屏双端 END_PANEL_REGRESSION 自动化射线点击校验并全部通过。

### 双端下载
- **Windows x64**: `AtlanticFleet_v1.1.1_Win64.zip`
- **Android ARM64 (API 26+)**: `AtlanticFleet_v1.1.1_Android_arm64.apk` (ersionCode 1101, APK v2 签名)
- **SHA-256**: `SHA256SUMS.txt`
