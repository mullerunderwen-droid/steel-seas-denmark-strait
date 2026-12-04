using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using SteelSeas.Audio;
using SteelSeas.Core;
using SteelSeas.Data;

namespace SteelSeas.UI
{
    /// <summary>
    /// Atlantic Fleet (大西洋舰队) Main Menu:
    /// - Left column: 5 independent WWII historical ship-vs-ship battles with progressive difficulty (1..5 stars)
    /// - Right column: Scenario briefing, dynamic opposing-nation command selector (5 naval powers),
    ///   detailed historical warship roster & armor/gun specs, and launch action.
    /// Responsive on both 1920x1080 Desktop and Android Landscape Touch (SafeAreaLayout).
    /// </summary>
    public class MainMenuUI : MonoBehaviour
    {
        public Texture2D KeyArtTexture;
        public string BattleSceneName = "DenmarkStraitBattle";

        private GameObject _panelGuide;
        private GameObject _panelSettings;

        private List<BattleScenarioSpec> _scenarios;
        private readonly List<Image> _stageBtnBgs = new List<Image>();

        private Image _btnFactionABg;
        private Text _btnFactionALabel;
        private Image _btnFactionBBg;
        private Text _btnFactionBLabel;
        private Text _scenarioBriefText;
        private Text _factionDescText;
        private Text _startBtnLabel;
        private Text _qualityLabel;

        private Font _font;

        private void Start()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Debug.Log("[AtlanticFleet] Code build: " + DemoPlatform.Version);
            SteelSeas.Diagnostics.ScopeRegression.Boot();
            _font = GameSessionSettings.GetChineseFont();
            _scenarios = BattleScenarioCatalog.GetAllScenarios();

            var settings = GameSessionSettings.EnsureInstance();
            var activeScen = BattleScenarioCatalog.GetById(settings.SelectedScenarioId);
            if (settings.PlayerFaction != activeScen.factionA && settings.PlayerFaction != activeScen.factionB)
                settings.PlayerFaction = activeScen.factionA;

            if (NavalAudioManager.Instance != null)
                NavalAudioManager.Instance.PlayBgm(NavalAudioManager.Instance.BgmMainMenu, true);

            BuildMenuCanvas();
            RefreshScenarioAndFactionUI();

            if (settings.IsShowcaseShots)
            {
                Invoke(nameof(StartShowcaseCapture), 1.0f);
            }
            else if (settings.IsAutomatedBenchmark)
            {
                Invoke(nameof(StartBenchmarkBattle), 1.8f);
            }
        }

        private void StartShowcaseCapture()
        {
            string shotDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Screenshots"));
            System.IO.Directory.CreateDirectory(shotDir);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shotDir, "11_AtlanticFleet_MainMenu.png"));
            Invoke(nameof(LaunchBattle), 0.5f);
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
                raw.color = new Color(0.55f, 0.60f, 0.66f, 1f);
            }
            else
            {
                raw.color = new Color(0.06f, 0.11f, 0.16f, 1f);
            }

            // Full dark naval war-room veil
            var veil = CreatePanel("Veil", canvasGo.transform, new Color(0.04f, 0.07f, 0.11f, 0.72f));
            Stretch(veil.GetComponent<RectTransform>());

            // ==================== TOP HEADER BAR ====================
            var header = CreatePanel("TopHeader", canvasGo.transform, new Color(0.05f, 0.09f, 0.14f, 0.90f));
            var hRt = header.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f); hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = Vector2.zero;
            hRt.sizeDelta = new Vector2(0f, 114f);

            CreateText("TitleEN", header.transform, DemoPlatform.GameTitleEN, 48, FontStyle.Bold, new Color(0.96f, 0.87f, 0.62f),
                new Vector2(0.025f, 0.34f), new Vector2(0.55f, 0.95f), Vector2.zero, Vector2.zero);
            CreateText("TitleCN", header.transform, $"{DemoPlatform.GameTitleCN}  |  二战五大实时非对称大舰队海战 · 独立装填/两段鱼雷/侦察机/协同齐射  |  v{DemoPlatform.Version}", 20, FontStyle.Normal, new Color(0.80f, 0.87f, 0.93f),
                new Vector2(0.025f, 0.06f), new Vector2(0.68f, 0.38f), Vector2.zero, Vector2.zero);

            CreateButton("BtnGuide", header.transform, "作战与操控说明", 19,
                new Vector2(0.66f, 0.22f), new Vector2(0.775f, 0.78f), Vector2.zero, Vector2.zero,
                () => ShowSubPanel(_panelGuide));
            CreateButton("BtnSettings", header.transform, "音频与画质设置", 19,
                new Vector2(0.785f, 0.22f), new Vector2(0.90f, 0.78f), Vector2.zero, Vector2.zero,
                () => ShowSubPanel(_panelSettings));
            var quitBg = CreateButton("BtnQuit", header.transform, "退出", 19,
                new Vector2(0.91f, 0.22f), new Vector2(0.975f, 0.78f), Vector2.zero, Vector2.zero,
                () => Application.Quit());
            quitBg.color = new Color(0.36f, 0.16f, 0.16f, 0.92f);

            // ==================== LEFT COLUMN: 5 HISTORICAL BATTLE STAGES ====================
            var leftCol = CreatePanel("StageListPanel", canvasGo.transform, new Color(0.05f, 0.09f, 0.13f, 0.86f));
            var lRt = leftCol.GetComponent<RectTransform>();
            lRt.anchorMin = new Vector2(0.022f, 0.03f);
            lRt.anchorMax = new Vector2(0.455f, 0.872f);
            lRt.offsetMin = Vector2.zero; lRt.offsetMax = Vector2.zero;

            CreateText("StageListHdr", leftCol.transform, "五大历史大舰队与非对称海战（双方独立难度评级）", 21, FontStyle.Bold, new Color(0.93f, 0.85f, 0.62f),
                new Vector2(0.03f, 0.935f), new Vector2(0.97f, 0.985f), Vector2.zero, Vector2.zero);

            _stageBtnBgs.Clear();
            for (int i = 0; i < _scenarios.Count; i++)
            {
                var sc = _scenarios[i];
                float yTop = 0.915f - i * 0.178f;
                float yBot = yTop - 0.164f;

                string sideANames = BuildShortShipNames(sc.sideAShips);
                string sideBNames = BuildShortShipNames(sc.sideBShips);
                string tagA = HistoricalDatabase.GetFactionShortTagCN(sc.factionA);
                string tagB = HistoricalDatabase.GetFactionShortTagCN(sc.factionB);

                string cardLabel =
                    $"第 {sc.stageIndex} 关 · {sc.titleCN} ({sc.dateStr})   [{sc.battleScaleTagCN}]\n" +
                    $"{tagA} {sc.factionADifficultyLabelCN} ({sideANames})   VS   {tagB} {sc.factionBDifficultyLabelCN} ({sideBNames})\n" +
                    $"{sc.theaterCN}";

                int capturedIdx = i;
                var bg = CreateButton($"StageBtn_{sc.stageIndex}", leftCol.transform, cardLabel, 16,
                    new Vector2(0.028f, yBot), new Vector2(0.972f, yTop), Vector2.zero, Vector2.zero,
                    () => SelectScenario(_scenarios[capturedIdx].scenarioId), out Text btnTxt);
                btnTxt.alignment = TextAnchor.MiddleLeft;
                Stretch(btnTxt.GetComponent<RectTransform>(), 16, 14, 6, 6);
                _stageBtnBgs.Add(bg);
            }

            // ==================== RIGHT COLUMN: BRIEFING, FACTION PICKER, ROSTER & LAUNCH ====================
            var rightCol = CreatePanel("DetailPanel", canvasGo.transform, new Color(0.05f, 0.09f, 0.13f, 0.86f));
            var rRt = rightCol.GetComponent<RectTransform>();
            rRt.anchorMin = new Vector2(0.472f, 0.03f);
            rRt.anchorMax = new Vector2(0.978f, 0.872f);
            rRt.offsetMin = Vector2.zero; rRt.offsetMax = Vector2.zero;

            // Briefing Card
            var briefBox = CreatePanel("BriefingBox", rightCol.transform, new Color(0.08f, 0.13f, 0.19f, 0.90f));
            var bRt = briefBox.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0.025f, 0.725f); bRt.anchorMax = new Vector2(0.975f, 0.975f);
            bRt.offsetMin = Vector2.zero; bRt.offsetMax = Vector2.zero;
            _scenarioBriefText = CreateText("BriefText", briefBox.transform, "", 15, FontStyle.Normal, new Color(0.90f, 0.93f, 0.96f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(_scenarioBriefText.GetComponent<RectTransform>(), 16, 16, 10, 10);
            _scenarioBriefText.alignment = TextAnchor.UpperLeft;

            // Faction Command Selector
            CreateText("FacHdr", rightCol.transform, "选择指挥国家阵营（支持扮演本关任意一方）", 20, FontStyle.Bold, new Color(0.93f, 0.85f, 0.62f),
                new Vector2(0.025f, 0.675f), new Vector2(0.975f, 0.715f), Vector2.zero, Vector2.zero);

            _btnFactionABg = CreateButton("BtnFactionA", rightCol.transform, "", 19,
                new Vector2(0.025f, 0.565f), new Vector2(0.488f, 0.670f), Vector2.zero, Vector2.zero,
                () => SelectActiveScenarioFaction(true), out _btnFactionALabel);
            _btnFactionBBg = CreateButton("BtnFactionB", rightCol.transform, "", 19,
                new Vector2(0.512f, 0.565f), new Vector2(0.975f, 0.670f), Vector2.zero, Vector2.zero,
                () => SelectActiveScenarioFaction(false), out _btnFactionBLabel);

            // Fleet Specs Card
            var infoBox = CreatePanel("FactionInfoBox", rightCol.transform, new Color(0.08f, 0.12f, 0.17f, 0.90f));
            var ibRt = infoBox.GetComponent<RectTransform>();
            ibRt.anchorMin = new Vector2(0.025f, 0.145f); ibRt.anchorMax = new Vector2(0.975f, 0.548f);
            ibRt.offsetMin = Vector2.zero; ibRt.offsetMax = Vector2.zero;

            _factionDescText = CreateText("FactionDesc", infoBox.transform, "", 18, FontStyle.Normal, new Color(0.88f, 0.92f, 0.95f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(_factionDescText.GetComponent<RectTransform>(), 18, 18, 14, 14);
            _factionDescText.alignment = TextAnchor.UpperLeft;

            // Launch Button
            var startBg = CreateButton("BtnStart", rightCol.transform, "▶  出击", 26,
                new Vector2(0.025f, 0.025f), new Vector2(0.975f, 0.125f), Vector2.zero, Vector2.zero,
                LaunchBattle, out _startBtnLabel);
            startBg.color = new Color(0.70f, 0.45f, 0.13f, 0.96f);

            // ==================== GUIDE SUBPANEL ====================
            _panelGuide = CreatePanel("GuidePanel", canvasGo.transform, new Color(0.05f, 0.09f, 0.13f, 0.96f));
            Stretch(_panelGuide.GetComponent<RectTransform>(), 200, 200, 100, 100);
            CreateText("GuideTitle", _panelGuide.transform, "Atlantic Fleet · 作战规则与操控说明", 32, FontStyle.Bold, new Color(0.96f, 0.87f, 0.62f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -24), new Vector2(0, 48)).alignment = TextAnchor.MiddleCenter;

            string guideBody = DemoPlatform.TouchControls
                ? "【触屏操控】\n\n" +
                  "• 单指在海面拖动：环绕观察；开镜后拖动：自由校准方位提前角与射距。\n" +
                  "• 双指张合：缩放镜头 / 望远镜变倍。点击底部战术按钮不会误触瞄准。\n" +
                  "• 下方触控栏可切换 1/2 号舰、切换目标、开镜、切换 AP/HE 弹药与齐射模式、损管、舵角、航速及微调射距/提前角。\n" +
                  "• 先点「授权开火」，再点「确认本轮命令」结算 20 秒同步炮战。\n\n" +
                  "【五大历史战役与难度梯度】\n" +
                  "• 第 1 关 拉普拉塔河口 (★入门) → 第 2 关 卡拉布里亚 (★★标准) → 第 3 关 丹麦海峡 (★★★经典) → 第 4 关 卡萨布兰卡 (★★★★困难) → 第 5 关 北角海战 (★★★★★炼狱)。\n" +
                  "• 严禁自动必中！敌我双方均受光学测距误差约束，需依据水花反馈多轮校准并结合摆角跳弹与机动规避。"
                : "【Atlantic Fleet · 核心回合规则与手动校射】\n" +
                  "• 双方交替规划与同步结算：我方规划 → 20秒同步炮战(4倍速) → 敌方AI规划 → 20秒同步炮战。\n" +
                  "• 敌我同规手动校射：光学测距仪存在初始误差且不自动计算提前量，按 Shift 开镜自由移动鼠标预判敌舰走位，依据水柱反馈（近/远/偏前/偏后/跨射）多轮修正！\n\n" +
                  "【模块化分区装甲与历史乘员】\n" +
                  "• 涵盖德、英、意、美、法五国 19 艘历史名舰：单炮塔精准损毁、轮机降速、舵机卡死、48°~60°+摆角跳弹、胡德薄甲板弹药库殉爆、全舰可战乘员低于 22% 失能沉没。\n\n" +
                  "【键鼠快捷键】\n" +
                  "• Shift：开镜/收镜（按住 Alt 临时呼出指针点按钮）  |  鼠标右键拖拽：环绕视角  |  滚轮：缩放\n" +
                  "• W/S/A/D：加减速与左右舵  |  ↑↓←→（配Ctrl精调）：修距与提前角  |  1/2：切舰  |  Tab：切目标\n" +
                  "• 左键：授权齐射  |  Enter：确认回合  |  Space/右键：跳过炮弹特写  |  F11：全屏切换  |  Esc：暂停";

            var gt = CreateText("GuideBody", _panelGuide.transform, guideBody, 20, FontStyle.Normal, new Color(0.88f, 0.92f, 0.95f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(gt.GetComponent<RectTransform>(), 44, 44, 92, 96);
            gt.alignment = TextAnchor.UpperLeft;
            CreateButton("GuideClose", _panelGuide.transform, "返回主菜单", 22,
                new Vector2(0.35f, 0.03f), new Vector2(0.65f, 0.105f), Vector2.zero, Vector2.zero,
                () => _panelGuide.SetActive(false));
            _panelGuide.SetActive(false);

            // ==================== SETTINGS SUBPANEL ====================
            _panelSettings = CreatePanel("SettingsPanel", canvasGo.transform, new Color(0.05f, 0.09f, 0.13f, 0.96f));
            Stretch(_panelSettings.GetComponent<RectTransform>(), 420, 420, 170, 170);
            CreateText("SetTitle", _panelSettings.transform, "系统设置", 32, FontStyle.Bold, Color.white,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -24), new Vector2(0, 48)).alignment = TextAnchor.MiddleCenter;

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
                new Vector2(0.32f, 0.04f), new Vector2(0.68f, 0.12f), Vector2.zero, Vector2.zero,
                () => _panelSettings.SetActive(false));
            _panelSettings.SetActive(false);
            RefreshSettingsUI();
            if (DemoPlatform.TouchControls)
                _panelSettings.transform.Find("BtnFullScreen").gameObject.SetActive(false);

            DemoPlatform.ApplySafeArea(canvasGo);
        }

        private static string BuildShortShipNames(List<ShipSpawnPlacement> placements)
        {
            var names = new List<string>();
            int limit = Mathf.Min(placements.Count, 3);
            for (int i = 0; i < limit; i++)
            {
                var spec = HistoricalDatabase.GetById(placements[i].shipId);
                names.Add(spec.displayNameCN.Split(' ')[0]);
            }
            string joined = string.Join("+", names);
            if (placements.Count > 3) joined += $" 等{placements.Count}舰";
            return joined;
        }

        private void SelectScenario(string scenarioId)
        {
            GameSessionSettings.EnsureInstance().SelectScenario(scenarioId, resetFactionToA: true);
            NavalAudioManager.Instance?.PlayUiClick();
            RefreshScenarioAndFactionUI();
        }

        private void SelectActiveScenarioFaction(bool pickA)
        {
            var s = GameSessionSettings.EnsureInstance();
            var scen = BattleScenarioCatalog.GetById(s.SelectedScenarioId);
            s.PlayerFaction = pickA ? scen.factionA : scen.factionB;
            NavalAudioManager.Instance?.PlayUiClick();
            RefreshScenarioAndFactionUI();
        }

        private void RefreshScenarioAndFactionUI()
        {
            var s = GameSessionSettings.EnsureInstance();
            var scen = BattleScenarioCatalog.GetById(s.SelectedScenarioId);
            if (s.PlayerFaction != scen.factionA && s.PlayerFaction != scen.factionB)
                s.PlayerFaction = scen.factionA;

            for (int i = 0; i < _scenarios.Count && i < _stageBtnBgs.Count; i++)
            {
                bool active = _scenarios[i].scenarioId == scen.scenarioId;
                _stageBtnBgs[i].color = active
                    ? new Color(0.22f, 0.39f, 0.54f, 0.96f)
                    : new Color(0.11f, 0.16f, 0.22f, 0.88f);
            }

            string tagA = HistoricalDatabase.GetFactionShortTagCN(scen.factionA);
            string tagB = HistoricalDatabase.GetFactionShortTagCN(scen.factionB);
            _scenarioBriefText.text =
                $"【第 {scen.stageIndex} 关 · {scen.titleCN}】 ({scen.battleScaleTagCN} · {scen.dateStr})\n" +
                $"双边独立难度：{tagA} {scen.factionADifficultyLabelCN}  |  {tagB} {scen.factionBDifficultyLabelCN}  |  {scen.theaterCN}\n" +
                scen.briefingCN;

            string nameA = HistoricalDatabase.GetFactionNameCN(scen.factionA);
            string nameB = HistoricalDatabase.GetFactionNameCN(scen.factionB);

            _btnFactionALabel.text = $"{nameA} ({scen.sideAShips.Count}舰)  {scen.factionADifficultyLabelCN}\n{BuildShortShipNames(scen.sideAShips)}";
            _btnFactionBLabel.text = $"{nameB} ({scen.sideBShips.Count}舰)  {scen.factionBDifficultyLabelCN}\n{BuildShortShipNames(scen.sideBShips)}";

            bool isA = s.PlayerFaction == scen.factionA;
            _btnFactionABg.color = isA ? new Color(0.24f, 0.44f, 0.58f, 0.96f) : new Color(0.13f, 0.18f, 0.24f, 0.86f);
            _btnFactionBBg.color = !isA ? new Color(0.24f, 0.44f, 0.58f, 0.96f) : new Color(0.13f, 0.18f, 0.24f, 0.86f);

            var chosenPlacements = isA ? scen.sideAShips : scen.sideBShips;
            string fleetTitle = isA ? scen.factionAFleetTitleCN : scen.factionBFleetTitleCN;
            string myDiff = scen.GetDifficultyLabelCN(s.PlayerFaction);
            var sb = new StringBuilder();
            sb.AppendLine($"【{fleetTitle}】  当前阵营难度：{myDiff}");
            bool compact = chosenPlacements.Count >= 3;
            _factionDescText.fontSize = compact ? 15 : 17;
            if (!compact) sb.AppendLine();

            for (int i = 0; i < chosenPlacements.Count; i++)
            {
                var spec = HistoricalDatabase.GetById(chosenPlacements[i].shipId);
                int totalGuns = 0;
                foreach (var t in spec.turrets) totalGuns += t.gunCount;

                var gear = new List<string>();
                if (spec.torpedoTubesPerBroadside > 0 && spec.maxTorpedoSalvos > 0)
                    gear.Add($"鱼雷{spec.torpedoTubesPerBroadside}联×{spec.maxTorpedoSalvos}");
                if (spec.reconPlaneCount > 0) gear.Add($"侦察机×{spec.reconPlaneCount}");
                if (spec.smokeScreenCharges > 0) gear.Add($"烟幕×{spec.smokeScreenCharges}");
                string gearStr = gear.Count > 0 ? " | " + string.Join(" ", gear) : "";

                sb.AppendLine($"{i + 1}. {spec.displayNameCN} ({spec.shipClassCN}) — {totalGuns}门{spec.caliberMm:0}mm主炮 | 极速{spec.maxSpeedKnots:0}kn | 主装{spec.beltArmorMm:0}mm{gearStr}");
                if (!compact)
                {
                    sb.AppendLine($"   舰长{spec.lengthMeters:0}m | 装填{spec.reloadSeconds:0.#}s | 甲板{spec.deckArmorMm:0}mm | 乘员{spec.totalCrew}人 — {spec.historicalNoteCN}");
                }
            }
            _factionDescText.text = sb.ToString().TrimEnd();
            _startBtnLabel.text = $"▶  立即出击：进入【{scen.titleCN}】 ({HistoricalDatabase.GetFactionNameCN(s.PlayerFaction)} · {myDiff})";
        }

        private void RefreshSettingsUI()
        {
            var s = GameSessionSettings.EnsureInstance();
            string[] qNames = { "低", "中", "高" };
            string fsTxt = s.IsFullScreen ? "全屏" : "窗口";
            if (_qualityLabel != null)
                _qualityLabel.text = $"当前画质：{qNames[Mathf.Clamp(s.QualityTier, 0, 2)]}  |  显示：{fsTxt}  |  震屏：{(s.CameraShakeEnabled ? "开" : "关")}  |  追踪：{(s.ShellFollowCameraEnabled ? "开" : "关")}";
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
            NavalAudioManager.Instance?.PlayUiClick();
            SceneManager.LoadScene(BattleSceneName);
        }

        // ==================== UI Helper Factories ====================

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
            rt.pivot = new Vector2(0.5f, aMin.y > 0.5f ? 1f : 0.5f);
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
            return CreateButton(name, parent, label, fontSize, aMin, aMax, pos, sizeDelta, onClick, out _);
        }

        private Image CreateButton(string name, Transform parent, string label, int fontSize,
            Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 sizeDelta, UnityEngine.Events.UnityAction onClick, out Text labelRef)
        {
            var go = CreatePanel(name, parent, new Color(0.16f, 0.22f, 0.29f, 0.92f));
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax;
            rt.pivot = new Vector2(0.5f, aMin.y > 0.5f && sizeDelta != Vector2.zero ? 1f : 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;

            var btn = go.AddComponent<Button>();
            btn.onClick.AddListener(onClick);
            var img = go.GetComponent<Image>();

            labelRef = CreateText("Label", go.transform, label, fontSize, FontStyle.Bold, Color.white,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(labelRef.GetComponent<RectTransform>(), 10, 10, 4, 4);
            labelRef.alignment = TextAnchor.MiddleCenter;
            return img;
        }

        private void CreateSliderRow(Transform parent, string label, float yOffset, float initVal, UnityEngine.Events.UnityAction<float> onChanged)
        {
            CreateText(label + "_Lbl", parent, label, 20, FontStyle.Normal, Color.white,
                new Vector2(0.08f, 1), new Vector2(0.48f, 1), new Vector2(0, yOffset), new Vector2(0, 36));

            var sliderGo = CreateUIObject(label + "_Slider", parent);
            var srt = sliderGo.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0.50f, 1); srt.anchorMax = new Vector2(0.92f, 1);
            srt.pivot = new Vector2(0.5f, 1);
            srt.anchoredPosition = new Vector2(0, yOffset - 6);
            srt.sizeDelta = new Vector2(0, 26);

            var bg = CreatePanel("Bg", sliderGo.transform, new Color(0.18f, 0.24f, 0.30f, 1f));
            Stretch(bg.GetComponent<RectTransform>(), 0, 0, 8, 8);

            var fillArea = CreateUIObject("FillArea", sliderGo.transform);
            Stretch(fillArea.GetComponent<RectTransform>(), 0, 0, 8, 8);
            var fill = CreatePanel("Fill", fillArea.transform, new Color(0.75f, 0.56f, 0.24f, 1f));
            Stretch(fill.GetComponent<RectTransform>());

            var handleArea = CreateUIObject("HandleArea", sliderGo.transform);
            Stretch(handleArea.GetComponent<RectTransform>());
            var handle = CreatePanel("Handle", handleArea.transform, Color.white);
            var hrt = handle.GetComponent<RectTransform>();
            hrt.sizeDelta = new Vector2(18, 26);

            var sl = sliderGo.AddComponent<Slider>();
            sl.fillRect = fill.GetComponent<RectTransform>();
            sl.handleRect = hrt;
            sl.minValue = 0f; sl.maxValue = 1f;
            sl.value = initVal;
            sl.onValueChanged.AddListener(onChanged);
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
