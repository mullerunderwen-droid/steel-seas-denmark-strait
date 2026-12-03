using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using SteelSeas.Audio;
using SteelSeas.Core;
using SteelSeas.Data;

namespace SteelSeas.UI
{
    /// <summary>
    /// Simplified Chinese Main Menu with key art backdrop, Faction selection (German vs British),
    /// historical ship specifications, concise tactical guide, and audio/graphics settings.
    /// </summary>
    public class MainMenuUI : MonoBehaviour
    {
        public Texture2D KeyArtTexture;
        public string BattleSceneName = "DenmarkStraitBattle";

        private GameObject _panelMain;
        private GameObject _panelGuide;
        private GameObject _panelSettings;

        private Image _btnGermanBg;
        private Image _btnBritishBg;
        private Text _factionDescText;
        private Text _qualityLabel;

        private Font _font;

        private void Start()
        {
            Debug.Log("[SteelSeas] Code build: " + DemoPlatform.Version);
            SteelSeas.Diagnostics.ScopeRegression.Boot();
            _font = GameSessionSettings.GetChineseFont();
            var settings = GameSessionSettings.EnsureInstance();

            if (NavalAudioManager.Instance != null)
            {
                NavalAudioManager.Instance.PlayBgm(NavalAudioManager.Instance.BgmMainMenu, true);
            }

            // In automated benchmark mode, jump directly into the battle scene after 1.5s (capture menu first!)
            BuildMenuCanvas();
            RefreshFactionUI();

            if (settings.IsAutomatedBenchmark)
            {
                Invoke(nameof(StartBenchmarkBattle), 1.8f);
            }
        }

        private void StartBenchmarkBattle()
        {
            string shotDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Screenshots"));
            System.IO.Directory.CreateDirectory(shotDir);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shotDir, "01_MainMenu.png"));
            Invoke(nameof(LaunchBattle), 0.6f);
        }

        private void BuildMenuCanvas()
        {
            var canvasGo = new GameObject("MainMenuCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // Background Key Art
            var bgGo = CreateUIObject("Backdrop", canvasGo.transform);
            Stretch(bgGo.GetComponent<RectTransform>());
            var raw = bgGo.AddComponent<RawImage>();
            if (KeyArtTexture != null)
            {
                raw.texture = KeyArtTexture;
                raw.color = new Color(0.78f, 0.82f, 0.86f, 1f);
            }
            else
            {
                raw.color = new Color(0.08f, 0.13f, 0.18f, 1f);
            }

            // Dark gradient vignette panel on left side for crisp text legibility
            var shade = CreatePanel("LeftShade", canvasGo.transform, new Color(0.05f, 0.08f, 0.12f, 0.78f));
            var shadeRt = shade.GetComponent<RectTransform>();
            shadeRt.anchorMin = new Vector2(0f, 0f);
            shadeRt.anchorMax = new Vector2(0.46f, 1f);
            shadeRt.offsetMin = Vector2.zero;
            shadeRt.offsetMax = Vector2.zero;

            // Main Menu Panel
            _panelMain = CreateUIObject("MainPanel", shade.transform);
            Stretch(_panelMain.GetComponent<RectTransform>(), 48, 48, 48, 48);

            CreateText("TitleCN", _panelMain.transform, "钢海：丹麦海峡", 56, FontStyle.Bold, new Color(0.93f, 0.95f, 0.98f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -10), new Vector2(0, 74));
            CreateText("TitleEN", _panelMain.transform, "STEEL SEAS : DENMARK STRAIT   |   1941.05.24", 20, FontStyle.Normal, new Color(0.76f, 0.66f, 0.45f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -82), new Vector2(0, 32));
            CreateText("Tagline", _panelMain.transform, "当前最终演示版 | " + DemoPlatform.Version, 20, FontStyle.Normal, new Color(0.74f, 0.80f, 0.86f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -120), new Vector2(0, 30));

            // Faction Selection Header
            CreateText("FacHdr", _panelMain.transform, "选择指挥阵营", 22, FontStyle.Bold, new Color(0.88f, 0.91f, 0.95f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -180), new Vector2(0, 32));

            _btnGermanBg = CreateButton("BtnGerman", _panelMain.transform, "德国海军 (Kriegsmarine)\n俾斯麦号 + 欧根亲王号", 20,
                new Vector2(0, 1), new Vector2(0.48f, 1), new Vector2(0, -222), new Vector2(0, 86),
                () => SelectFaction(Faction.German));

            _btnBritishBg = CreateButton("BtnBritish", _panelMain.transform, "英国皇家海军 (Royal Navy)\n胡德号 + 威尔士亲王号", 20,
                new Vector2(0.52f, 1), new Vector2(1, 1), new Vector2(0, -222), new Vector2(0, 86),
                () => SelectFaction(Faction.British));

            // Faction Ship Specs Box
            var infoBox = CreatePanel("FactionInfoBox", _panelMain.transform, new Color(0.08f, 0.12f, 0.17f, 0.88f));
            var ibRt = infoBox.GetComponent<RectTransform>();
            ibRt.anchorMin = new Vector2(0, 1); ibRt.anchorMax = new Vector2(1, 1);
            ibRt.pivot = new Vector2(0.5f, 1f);
            ibRt.anchoredPosition = new Vector2(0, -326);
            ibRt.sizeDelta = new Vector2(0, 290);

            _factionDescText = CreateText("FactionDesc", infoBox.transform, "", 18, FontStyle.Normal, new Color(0.86f, 0.90f, 0.93f),
                new Vector2(0, 0), new Vector2(1, 1), Vector2.zero, Vector2.zero);
            Stretch(_factionDescText.GetComponent<RectTransform>(), 18, 18, 16, 16);
            _factionDescText.alignment = TextAnchor.UpperLeft;

            // Action Buttons
            var startBg = CreateButton("BtnStart", _panelMain.transform, "▶  出击：进入丹麦海峡海战", 26,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 195), new Vector2(0, 74),
                LaunchBattle);
            startBg.color = new Color(0.68f, 0.44f, 0.14f, 0.96f);

            CreateButton("BtnGuide", _panelMain.transform, "作战与操控说明", 20,
                new Vector2(0, 0), new Vector2(0.48f, 0), new Vector2(0, 108), new Vector2(0, 56),
                () => ShowSubPanel(_panelGuide));

            CreateButton("BtnSettings", _panelMain.transform, "音频与画质设置", 20,
                new Vector2(0.52f, 0), new Vector2(1, 0), new Vector2(0, 108), new Vector2(0, 56),
                () => ShowSubPanel(_panelSettings));

            CreateButton("BtnQuit", _panelMain.transform, "退出游戏", 19,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 32), new Vector2(0, 48),
                () => Application.Quit());

            // Guide Subpanel
            _panelGuide = CreatePanel("GuidePanel", canvasGo.transform, new Color(0.06f, 0.10f, 0.14f, 0.95f));
            Stretch(_panelGuide.GetComponent<RectTransform>(), 240, 240, 120, 120);
            CreateText("GuideTitle", _panelGuide.transform, "作战规则与操控说明", 34, FontStyle.Bold, Color.white,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -24), new Vector2(0, 48));
            string guideBody =
                "【核心回合规则与手动校射】\n" +
                "• 双方交替下达命令：我方规划 → 20秒同步演出 (4倍速播放) → 敌方AI规划 → 20秒同步演出。\n" +
                "• 严禁无脑自动必中！光学测距仪首轮存在初始误差且不自动计算敌舰提前量；敌我双方均需按 Shift 开镜自由移动鼠标预判提前量，并依据水花落点（近弹/远弹/偏前/偏后/跨射）多轮校准！\n\n" +
                "【模块化装甲带与乘员机制】\n" +
                "• 真实历史乘员编制（俾斯麦2092人 / 欧根亲王1382人 / 胡德1418人 / 威尔士亲王1560人）分布于7大舱段，命中不同位置将使对应舱段乘员失能并损毁具体模块：\n" +
                "  - 炮塔/炮座：精确瘫痪或摧毁被命中的具体炮塔   |   舯部轮机舱：航速骤降\n" +
                "  - 舰艉舵机舱：转向迟缓或舵机卡死无法转向         |   舰桥火控：散布恶化\n" +
                "  - 弹药库舱段：大口径AP击穿胡德76mm薄甲板或主装进入弹药库可能引发毁灭性殉爆！\n" +
                "• 全舰可战乘员低于22%（失能超78%）、进水满溢或弹药库殉爆即判定战舰沉没。\n\n" +
                "【快捷键与操控】\n" +
                "• Shift 键：切换望远镜火控（镜内直接移动鼠标校准方位与射距，按住 Alt 可临时呼出指针点按钮）\n" +
                "• 鼠标右键拖拽（第三人称）：环绕观察舰艇   |   滚轮：缩放视角或望远镜倍率\n" +
                "• W/S/A/D：调节航速与航向   |   ↑↓←→（配Ctrl精调）：微调射距与提前角   |   1/2：切舰   |   Tab：切目标\n" +
                "• 左键：授权/取消齐射   |   Enter：确认回合   |   Space/右键：跳过炮弹追踪特写   |   Esc：暂停";
            if (DemoPlatform.TouchControls)
                guideBody = "【触屏操控】\n\n单指在海面区域拖动：环绕观察；开镜后拖动：校准提前角和射距。\n双指在海面区域张合：缩放。按钮区域的手指不会改变瞄准。\n\n下方按钮可切舰、切目标、开镜、调整弹药与齐射模式、启动损管。\n射距与提前角按钮用于精调，左舵/右舵/加速/减速用于规划机动。\n\n先点击“授权开火”，再点击“确认本轮命令”执行本轮。\n点击“返回本舰”可跳过炮弹特写，左上角“暂停”或系统返回键打开暂停菜单。\n\n【手动校射】\n光学测距有初始误差，不自动计算提前量；根据上轮水花多轮校准。\n\n【舰桥语音】\n德军为德语、英军为英语，均保留中文字幕。";
            var gt = CreateText("GuideBody", _panelGuide.transform, guideBody, 20, FontStyle.Normal, new Color(0.88f, 0.92f, 0.95f),
                new Vector2(0, 0), new Vector2(1, 1), Vector2.zero, Vector2.zero);
            Stretch(gt.GetComponent<RectTransform>(), 42, 42, 95, 95);
            gt.alignment = TextAnchor.UpperLeft;
            CreateButton("GuideClose", _panelGuide.transform, "返回主菜单", 22,
                new Vector2(0.35f, 0), new Vector2(0.65f, 0), new Vector2(0, 28), new Vector2(0, 52),
                () => _panelGuide.SetActive(false));
            _panelGuide.SetActive(false);

            // Settings Subpanel
            _panelSettings = CreatePanel("SettingsPanel", canvasGo.transform, new Color(0.06f, 0.10f, 0.14f, 0.95f));
            Stretch(_panelSettings.GetComponent<RectTransform>(), 420, 420, 180, 180);
            CreateText("SetTitle", _panelSettings.transform, "系统设置", 34, FontStyle.Bold, Color.white,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -24), new Vector2(0, 48));

            var s = GameSessionSettings.EnsureInstance();
            CreateSliderRow(_panelSettings.transform, "背景音乐音量 (BGM)", -110, s.MusicVolume, v => s.MusicVolume = v);
            CreateSliderRow(_panelSettings.transform, "战场音效音量 (SFX)", -185, s.SfxVolume, v => s.SfxVolume = v);
            CreateSliderRow(_panelSettings.transform, "战术语音音量 (Voice)", -260, s.VoiceVolume, v => s.VoiceVolume = v);

            _qualityLabel = CreateText("QualTxt", _panelSettings.transform, "", 20, FontStyle.Normal, Color.white,
                new Vector2(0.08f, 1), new Vector2(0.62f, 1), new Vector2(0, -335), new Vector2(0, 36));
            CreateButton("BtnQual", _panelSettings.transform, "切换画质档位", 18,
                new Vector2(0.64f, 1), new Vector2(0.92f, 1), new Vector2(0, -330), new Vector2(0, 42),
                () => { s.QualityTier = (s.QualityTier + 1) % 3; s.ApplyQuality(); RefreshSettingsUI(); });

            CreateButton("BtnFullScreen", _panelSettings.transform, "切换全屏 / 窗口模式 [F11]", 19,
                new Vector2(0.08f, 1), new Vector2(0.92f, 1), new Vector2(0, -390), new Vector2(0, 44),
                () => { s.ToggleFullScreen(); RefreshSettingsUI(); });

            CreateButton("BtnShake", _panelSettings.transform, "切换齐射震屏开关", 18,
                new Vector2(0.08f, 1), new Vector2(0.48f, 1), new Vector2(0, -450), new Vector2(0, 44),
                () => { s.CameraShakeEnabled = !s.CameraShakeEnabled; RefreshSettingsUI(); });

            CreateButton("BtnFollow", _panelSettings.transform, "切换炮弹跟随镜头", 18,
                new Vector2(0.52f, 1), new Vector2(0.92f, 1), new Vector2(0, -450), new Vector2(0, 44),
                () => { s.ShellFollowCameraEnabled = !s.ShellFollowCameraEnabled; RefreshSettingsUI(); });

            CreateButton("SetClose", _panelSettings.transform, "保存并返回", 22,
                new Vector2(0.32f, 0), new Vector2(0.68f, 0), new Vector2(0, 32), new Vector2(0, 52),
                () => _panelSettings.SetActive(false));
            _panelSettings.SetActive(false);
            RefreshSettingsUI();
            if (DemoPlatform.TouchControls)
                _panelSettings.transform.Find("BtnFullScreen").gameObject.SetActive(false);
            DemoPlatform.ApplySafeArea(canvasGo);
        }

        private void SelectFaction(Faction f)
        {
            GameSessionSettings.EnsureInstance().PlayerFaction = f;
            NavalAudioManager.Instance?.PlayUiClick();
            RefreshFactionUI();
        }

        private void RefreshFactionUI()
        {
            var f = GameSessionSettings.EnsureInstance().PlayerFaction;
            _btnGermanBg.color = f == Faction.German ? new Color(0.24f, 0.42f, 0.56f, 0.95f) : new Color(0.14f, 0.19f, 0.25f, 0.85f);
            _btnBritishBg.color = f == Faction.British ? new Color(0.24f, 0.42f, 0.56f, 0.95f) : new Color(0.14f, 0.19f, 0.25f, 0.85f);

            if (f == Faction.German)
            {
                _factionDescText.text =
                    "【德国海军 · 莱茵演习特遣编队】\n\n" +
                    "1. 俾斯麦号战列舰 (KMS Bismarck)\n" +
                    "   251m | 30节 | 8门 380mm 主炮 (4×2) | 320mm主装+穹甲\n" +
                    "   特点：火控精准、装甲防护均衡，近中距抗穿极强。\n\n" +
                    "2. 欧根亲王号重巡洋舰 (KMS Prinz Eugen)\n" +
                    "   212.5m | 32节 | 8门 203mm 速射炮 (14秒装填)\n" +
                    "   特点：每轮皆可开火，HE纵火压制极强，注意保持机动规避敌战列舰主炮。";
            }
            else
            {
                _factionDescText.text =
                    "【英国皇家海军 · 本土舰队截击编队】\n\n" +
                    "1. 胡德号战列巡洋舰 (HMS Hood)\n" +
                    "   262.3m | 31节 | 8门 381mm 重炮 (4×2) | 305mm斜置主装\n" +
                    "   特点：高速重火力，但远距水平甲板较薄(76mm)，建议迅速拉近距离并摆角。\n\n" +
                    "2. 威尔士亲王号战列舰 (HMS Prince of Wales)\n" +
                    "   227.1m | 28.5节 | 10门 356mm 主炮 (前4+2，后4) | 373mm厚重主装\n" +
                    "   特点：全场最厚垂直与水平装甲，十门齐射投射量惊人。";
            }
        }

        private void RefreshSettingsUI()
        {
            var s = GameSessionSettings.EnsureInstance();
            string[] qNames = { "低", "中", "高" };
            string fsTxt = s.IsFullScreen ? "全屏" : "窗口";
            if (_qualityLabel != null)
                _qualityLabel.text = $"显示：{fsTxt}[F11] | 画质：{qNames[Mathf.Clamp(s.QualityTier, 0, 2)]} | 震屏：{(s.CameraShakeEnabled ? "开" : "关")} | 追踪：{(s.ShellFollowCameraEnabled ? "开" : "关")}";
        }

        private void ShowSubPanel(GameObject panel)
        {
            NavalAudioManager.Instance?.PlayUiClick();
            _panelGuide.SetActive(panel == _panelGuide);
            _panelSettings.SetActive(panel == _panelSettings);
            RefreshSettingsUI();
        }

        private void LaunchBattle()
        {
            NavalAudioManager.Instance?.PlayTurnBell();
            SceneManager.LoadScene(BattleSceneName);
        }

        private void CreateSliderRow(Transform parent, string label, float yOffset, float initVal, UnityEngine.Events.UnityAction<float> onVal)
        {
            CreateText("Lbl_" + label, parent, label, 20, FontStyle.Normal, Color.white,
                new Vector2(0.08f, 1), new Vector2(0.48f, 1), new Vector2(0, yOffset), new Vector2(0, 32));

            var sliderGo = CreateUIObject("Slider_" + label, parent);
            var rt = sliderGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.50f, 1); rt.anchorMax = new Vector2(0.92f, 1);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0, yOffset - 4);
            rt.sizeDelta = new Vector2(0, 26);

            var bg = CreatePanel("Bg", sliderGo.transform, new Color(0.20f, 0.25f, 0.30f, 1f));
            Stretch(bg.GetComponent<RectTransform>());
            var fillArea = CreateUIObject("FillArea", sliderGo.transform);
            Stretch(fillArea.GetComponent<RectTransform>());
            var fill = CreatePanel("Fill", fillArea.transform, new Color(0.76f, 0.56f, 0.22f, 1f));
            Stretch(fill.GetComponent<RectTransform>());

            var handleArea = CreateUIObject("HandleArea", sliderGo.transform);
            Stretch(handleArea.GetComponent<RectTransform>());
            var handle = CreatePanel("Handle", handleArea.transform, Color.white);
            handle.GetComponent<RectTransform>().sizeDelta = new Vector2(18, 28);

            var sl = sliderGo.AddComponent<Slider>();
            sl.fillRect = fill.GetComponent<RectTransform>();
            sl.handleRect = handle.GetComponent<RectTransform>();
            sl.minValue = 0f; sl.maxValue = 1f;
            sl.value = initVal;
            sl.onValueChanged.AddListener(onVal);
        }

        private GameObject CreateUIObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private GameObject CreatePanel(string name, Transform parent, Color col)
        {
            var go = CreateUIObject(name, parent);
            var img = go.AddComponent<Image>();
            img.color = col;
            return go;
        }

        private Text CreateText(string name, Transform parent, string text, int size, FontStyle style, Color col,
            Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 sizeDelta)
        {
            var go = CreateUIObject(name, parent);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax;
            rt.pivot = new Vector2(0.5f, aMin.y > 0.5f ? 1f : 0f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            var t = go.AddComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = col;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private Image CreateButton(string name, Transform parent, string label, int fontSize,
            Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 sizeDelta, UnityEngine.Events.UnityAction onClick)
        {
            var go = CreatePanel(name, parent, new Color(0.15f, 0.22f, 0.29f, 0.92f));
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax;
            rt.pivot = new Vector2(0.5f, aMin.y > 0.5f ? 1f : 0f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;

            var btn = go.AddComponent<Button>();
            btn.onClick.AddListener(onClick);

            var txt = CreateText("Txt", go.transform, label, fontSize, FontStyle.Bold, Color.white,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(txt.GetComponent<RectTransform>(), 8, 8, 4, 4);
            txt.alignment = TextAnchor.MiddleCenter;
            return go.GetComponent<Image>();
        }

        private static void Stretch(RectTransform rt, float l = 0, float r = 0, float t = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
        }
    }
}
