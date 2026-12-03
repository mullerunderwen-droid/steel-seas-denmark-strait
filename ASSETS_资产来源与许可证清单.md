# 资产来源与许可证清单 (Asset Manifest & Licenses)

本项目所有代码、三维模型、PBR 贴图、着色器、界面插画、背景音乐、战场音效及战术语音均为本项目独立原创制作或使用明确授权工具合法生成，**未使用任何从商业游戏提取或未经授权的第三方资产**。

| 资产类别 | 文件路径 | 制作方式 / 来源 | 许可协议 | 修改与说明 |
| :--- | :--- | :--- | :--- | :--- |
| **四艘历史舰艇 3D 模型** | `Assets/Models/Ships/Bismarck.fbx`<br>`PrinzEugen.fbx`, `Hood.fbx`, `PrinceOfWales.fbx` | 使用 Blender 4.2.4 LTS + 原创参数化建模脚本 `Tools/build_warships_blender.py` 独立构建 | 项目原创 (MIT / CC0) | 44 站位放样剪形船壳、独立甲板、差异化舰桥/烟囱/桅杆/索具/副炮与精确枢轴主炮塔及炮管 |
| **舰体与甲板 PBR 贴图** | `Assets/Textures/Ships/*/*.png` | 原创 Python 脚本 `Tools/generate_textures_and_ui.py` (numpy + Pillow) 程序化生成 | 项目原创 (CC0) | 2048×2048 舰体 Albedo/Normal/MetallicSmoothness（含钢板焊缝、舷窗、锈蚀、四舰历史迷彩）与 1024×1024 柚木甲板/装甲钢贴图 |
| **海面法线与泡沫贴图** | `Assets/Textures/Ocean/*.png` | 原创 Python 脚本 `Tools/generate_textures_and_ui.py` 生成 | 项目原创 (CC0) | 无缝周期双层海浪法线贴图与浪峰白沫遮罩 |
| **特效粒子与望远镜分划板** | `Assets/Textures/VFX/*.png`<br>`Assets/Textures/UI/BinocularReticle.png` | 原创 Python 脚本 `Tools/generate_textures_and_ui.py` 生成 | 项目原创 (CC0) | 软烟雾、炮焰光晕及 1920×1080 光学望远镜双目密位分划板 |
| **主菜单概念插画** | `Assets/Textures/UI/MenuKeyArt.jpg` | 使用内置 `image-generator` 工具根据 1941 丹麦海峡海战提示词原创生成 | 项目原创生成素材 | 无文字、无水印，仅用于主菜单背景氛围展示 |
| **北大西洋海面 Shader** | `Assets/Shaders/NorthAtlanticOcean.shader` | 原创手写 Unity URP HLSL 着色器 | 项目原创 (MIT) | 四向 Gerstner 波顶点起伏、双层法线、菲涅尔反射与指数雾混合 |
| **背景音乐 (BGM)** | `Assets/Audio/BGM/*.wav` (5首) | 原创 Python 脚本 `Tools/generate_audio_and_voices.py` (numpy 物理与和声合成) | 项目原创 (CC0) | 主菜单、巡航紧张、接敌激战、胜利、失败曲目 |
| **战场与界面音效 (SFX)** | `Assets/Audio/SFX/*.wav` (14个) | 原创 Python 脚本 `Tools/generate_audio_and_voices.py` (numpy 合成) | 项目原创 (CC0) | 380/356/203mm 分口径齐射、远距炮声、水柱、AP/HE/跳弹命中、海风海浪循环、损伤警报、UI 钟声 |
| **战术事件语音** | `Assets/Audio/Voices/*.wav` (16条) | 德军 8 条：Microsoft Edge 在线语音 `de-DE-ConradNeural`，通过 edge-tts 生成；英军 8 条保留原 Microsoft Zira 英语。FFmpeg 舰内无线电带通与响度处理 | 合成语音，未模仿特定真实人物；edge-tts 代码许可 LGPLv3 不代表语音服务素材为 CC0 | 德语文本、时长与 SHA-256 见 `Tools/german_voice_manifest.json`；游戏运行时离线播放，保留中文字幕 |
| **简体中文字体** | `Assets/Resources/Fonts/NotoSansSC-Regular.otf` | [Noto CJK 官方字体库](https://github.com/notofonts/noto-cjk/tree/main/Sans/SubsetOTF/SC) | SIL Open Font License 1.1；随附 `Assets/Resources/Fonts/OFL.txt` | Windows 与 Android 共用内置中文字体，避免依赖手机系统字体 |
