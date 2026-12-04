Atlantic Fleet 大西洋舰队 v1.2.0

- 实时航行、即时射击、炮塔独立装填倒计时和时间倍速。
- 两段式鱼雷：T 装定并显示瞄准扇面，再按 T 发射；Ctrl+T 取消。
- 密集编队中炮弹追踪严格锁定所选齐射，避免串锁。
- AI 每份水花校射反馈仅消费一次，更新桌面与触屏 HUD。
- 保留五大历史非对称战役、35 艘舰艇、27 套舰型及友舰协同等战术系统。

验证：Unity 全量模块、双阵营模拟及五战役验证通过；从用户指定的 ai-sandbox-antigravity 目录运行 Windows 桌面和触屏预览回归，均 ALL PASSED / exit 0。两个 Windows 运行目录与 ZIP 中 163 个文件哈希一致。

Android：ARM64，versionName 1.2.0 / versionCode 1200，minSdk 26 / targetSdk 36；APK v2 签名验证通过。使用 Android Debug 开发测试签名；未在实体 Android 设备上运行。

源码提交：a1fa1b21c3595cda3168c7e54af8d3cbe0f876a5（ai/codex/t-013-v120-realtime）。源码 PR #1 保留待审阅，未合并至 main；本版本标签直接指向该提交。

Windows：下载 ZIP 并解压，运行 AtlanticFleet.exe。
Android：安装 APK。下载后可用 SHA256SUMS.txt 校验。


历史安装包已迁移到[仓库历史分支](https://github.com/mullerunderwen-droid/steel-seas-denmark-strait/tree/archive/release-installers)，Release 安装包附件仅保留当前版本。
