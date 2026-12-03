using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using SteelSeas.Audio;
using SteelSeas.CameraSystem;
using SteelSeas.Core;
using SteelSeas.Data;
using SteelSeas.Simulation;

namespace SteelSeas.UI
{
    /// <summary>
    /// Non-obstructive Simplified Chinese Tactical Naval HUD:
    /// - Top bar: Round, Phase, Target optical rangefinder estimate, Enemy crew & armor belt info
    /// - Bottom-left: Ship selector (1/2), Crew complement & casualties, Speed/Heading, Individual Turrets/Propulsion/Steering/FireControl, DCP
    /// - Bottom-right: Dialed firing range & lead bearing, Turret readiness, AP/HE, Salvo mode, Authorize Fire, Confirm Turn, Binoculars
    /// - Top-right: Synchronized 2D Tactical Minimap
    /// - Binocular free-aim reticle overlay with dynamic range elevation cursor & last-salvo splash indicator
    /// - Enemy-centered shell-follow impact observation banner
    /// </summary>
    public partial class BattleHudUI : MonoBehaviour
    {
        public Texture2D BinocularReticleTex;

        private Font _font;
        private TurnManager _tm;
        private NavalCameraRig _camRig;

        // HUD Text refs
        private Text _topPhaseText;
        private Text _topTargetText;
        private Text _shipStatusText;
        private Text _moduleStatusText;
        private Text _gunneryStatusText;
        private Text _salvoFeedbackText;
        private Text _subtitleText;
        private Text _combatLogText;

        // Interactive Button visuals
        private Image _btnFireBg;
        private Text _btnFireLabel;
        private Image _btnEndTurnBg;
        private Image _btnDcpBg;
        private Text _btnDcpLabel;
        private Text _btnAmmoLabel;
        private Text _btnSalvoLabel;

        // Overlays & Panels
        private GameObject _binocularOverlay;
        private Text _binoReadoutText;
        private Text _binoHintText;
        private RectTransform _binoRangeTick;
        private Text _binoRangeTickLabel;
        private Text _binoSplashMarkerText;

        private GameObject _impactBannerPanel;
        private Text _impactBannerText;

        private GameObject _pausePanel;
        private GameObject _endPanel;
        private Text _endTitleText;
        private Text _endDetailText;

        // Minimap & 3D Horizon Lookout Markers
        private RectTransform _minimapContainer;
        private readonly Dictionary<string, RectTransform> _mapIcons = new Dictionary<string, RectTransform>();
        private readonly Dictionary<string, Text> _mapLabels = new Dictionary<string, Text>();

        private RectTransform _lookoutLayer;
        private readonly Dictionary<string, RectTransform> _lookoutBoxes = new Dictionary<string, RectTransform>();
        private readonly Dictionary<string, Text> _lookoutLabels = new Dictionary<string, Text>();
        private Text _offscreenEnemyHintText;
        private Text _tacticalPostureText;

        private bool _isPaused;
        private float _uiRefreshTimer;

        public void Initialize(TurnManager tm, NavalCameraRig camRig)
        {
            _tm = tm;
            _camRig = camRig;
            _font = GameSessionSettings.GetChineseFont();

            BuildHudCanvas();
            if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = false;

            _tm.OnStateChanged += RefreshAllHud;
            if (NavalAudioManager.Instance != null)
                NavalAudioManager.Instance.OnSubtitleChanged += HandleSubtitle;

            RefreshAllHud();
        }

        private void OnDestroy()
        {
            if (_tm != null) _tm.OnStateChanged -= RefreshAllHud;
            if (NavalAudioManager.Instance != null)
                NavalAudioManager.Instance.OnSubtitleChanged -= HandleSubtitle;
            NavalCameraRig.RestoreCursor();
        }

        private void HandleSubtitle(string text)
        {
            if (_subtitleText != null)
            {
                string callsign = _tm != null ? HistoricalDatabase.GetFactionBridgeCallsignCN(_tm.PlayerFaction) : "舰桥通联";
                _subtitleText.text = string.IsNullOrEmpty(text) ? "" : $"[{callsign}] {text}";
            }
        }

        private void Update()
        {
            if (_tm == null) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_tm.CurrentPhase != TurnPhase.BattleEnded)
                {
                    SetPaused(!_isPaused);
                }
            }

            if (!_isPaused && _tm.CurrentPhase != TurnPhase.BattleEnded)
            {
                HandleHotkeys();
            }

            _uiRefreshTimer += Time.unscaledDeltaTime;
            if (_uiRefreshTimer >= 0.05f)
            {
                _uiRefreshTimer = 0f;
                UpdateDynamicHud();
                if (DemoPlatform.TouchControls) UpdateMobileHud();
            }
        }

        private void HandleHotkeys()
        {
            // Binocular toggle (Shift)
            if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift))
            {
                _camRig?.ToggleBinocularMode();
                NavalAudioManager.Instance?.PlayUiClick();
            }

            // Switch player ship (1 / 2)
            if (Input.GetKeyDown(KeyCode.Alpha1)) _tm.SelectPlayerShip(0);
            if (Input.GetKeyDown(KeyCode.Alpha2)) _tm.SelectPlayerShip(1);

            // Cycle enemy target (Tab)
            if (Input.GetKeyDown(KeyCode.Tab)) CycleEnemyTarget();

            if (_tm.CurrentPhase != TurnPhase.PlayerPlanning) return;

            var ship = _tm.SelectedPlayerShip;
            if (ship == null || !ship.IsAlive) return;

            // W/S throttle step
            if (Input.GetKeyDown(KeyCode.W)) AdjustThrottle(1);
            if (Input.GetKeyDown(KeyCode.S)) AdjustThrottle(-1);

            // A/D planned heading
            if (Input.GetKeyDown(KeyCode.A)) AdjustHeading(-10f);
            if (Input.GetKeyDown(KeyCode.D)) AdjustHeading(10f);

            // Arrow keys: precise range & bearing lead calibration (hold Ctrl for ultra-fine step)
            bool fine = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            float rngStep = fine ? 25f : 100f;
            float brgStep = fine ? 0.05f : 0.22f;

            if (Input.GetKeyDown(KeyCode.UpArrow)) AdjustRangeOffset(rngStep);
            if (Input.GetKeyDown(KeyCode.DownArrow)) AdjustRangeOffset(-rngStep);
            if (Input.GetKeyDown(KeyCode.LeftArrow)) AdjustBearingOffset(-brgStep);
            if (Input.GetKeyDown(KeyCode.RightArrow)) AdjustBearingOffset(brgStep);

            // Left click toggles fire authorization (locked binocular mode ignores hidden cursor UI overlap!)
            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool blockForUi = pointerOverUi && (_camRig == null || !_camRig.IsBinocularMode || _camRig.IsCursorFreeInBinoculars);
            if (!DemoPlatform.TouchControls && Input.GetMouseButtonDown(0) && !blockForUi)
            {
                ToggleFireAuthorization();
            }

            // Enter confirms player turn
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                _camRig?.SetBinocularMode(false);
                _tm.ConfirmPlayerTurn();
            }
        }

        private void AdjustThrottle(int delta)
        {
            var s = _tm.SelectedPlayerShip;
            if (s == null || _tm.CurrentPhase != TurnPhase.PlayerPlanning) return;
            s.CurrentOrder.throttleStep = Mathf.Clamp(s.CurrentOrder.throttleStep + delta, 0, 4);
            NavalAudioManager.Instance?.PlayUiClick();
            RefreshAllHud();
        }

        private void AdjustHeading(float deltaDeg)
        {
            var s = _tm.SelectedPlayerShip;
            if (s == null || _tm.CurrentPhase != TurnPhase.PlayerPlanning) return;
            s.CurrentOrder.targetHeadingDeg = (s.CurrentOrder.targetHeadingDeg + deltaDeg + 360f) % 360f;
            NavalAudioManager.Instance?.PlayUiClick();
            RefreshAllHud();
        }

        private void AdjustRangeOffset(float deltaMeters)
        {
            var s = _tm.SelectedPlayerShip;
            if (s == null || _tm.CurrentPhase != TurnPhase.PlayerPlanning) return;
            s.CurrentOrder.rangeOffsetMeters = Mathf.Clamp(s.CurrentOrder.rangeOffsetMeters + deltaMeters, -3000f, 3000f);
            NavalAudioManager.Instance?.PlayUiClick();
            RefreshAllHud();
        }

        private void AdjustBearingOffset(float deltaDeg)
        {
            var s = _tm.SelectedPlayerShip;
            if (s == null || _tm.CurrentPhase != TurnPhase.PlayerPlanning) return;
            s.CurrentOrder.aimBearingOffsetDeg = Mathf.Clamp(s.CurrentOrder.aimBearingOffsetDeg + deltaDeg, -12.0f, 12.0f);
            NavalAudioManager.Instance?.PlayUiClick();
            RefreshAllHud();
        }

        private void ToggleFireAuthorization()
        {
            var s = _tm.SelectedPlayerShip;
            if (s == null || !s.IsAlive || _tm.CurrentPhase != TurnPhase.PlayerPlanning) return;
            var tgt = _tm.SelectedEnemyTarget;
            Vector3? aimPt = tgt != null ? s.ComputeAimWorldPoint(tgt, out _) : (Vector3?)null;
            if (!s.CurrentOrder.fireAuthorized && s.GetReadyTurretCount(aimPt) <= 0)
            {
                _tm.AddLog($"{s.Spec.displayNameCN} 当前无就绪或在射界内的主炮塔（请转向或等待装填）。");
                RefreshAllHud();
                return;
            }
            s.CurrentOrder.fireAuthorized = !s.CurrentOrder.fireAuthorized;
            NavalAudioManager.Instance?.PlayUiClick();
            RefreshAllHud();
        }

        private void CycleEnemyTarget()
        {
            var alive = new List<ShipController>();
            foreach (var e in _tm.AiShips) if (e != null && e.IsAlive) alive.Add(e);
            if (alive.Count == 0) return;
            int idx = alive.IndexOf(_tm.SelectedEnemyTarget);
            _tm.SelectEnemyTarget(alive[(idx + 1) % alive.Count]);
        }

        private void RefreshAllHud()
        {
            if (_tm == null) return;
            UpdateDynamicHud();

            if (_endPanel != null)
            {
                bool ended = _tm.CurrentPhase == TurnPhase.BattleEnded;
                _endPanel.SetActive(ended);
                if (ended)
                {
                    NavalCameraRig.RestoreCursor();
                    PopulateEndSummary();
                }
            }
        }

        private void UpdateDynamicHud()
        {
            if (_tm == null) return;

            bool bino = _camRig != null && _camRig.IsBinocularMode;
            if (_binocularOverlay != null) _binocularOverlay.SetActive(bino);

            // Top Phase Banner
            string phaseCN = _tm.CurrentPhase switch
            {
                TurnPhase.PlayerPlanning => "我方规划阶段 — 手动开镜校准航行与射击",
                TurnPhase.PlayerActionPlayback => $"我方回合演出中 ({_tm.PhaseSimElapsed:0.0}s / {_tm.TurnSimDuration:0}s)",
                TurnPhase.AIPlanning => "敌方舰队研判态势与校射中...",
                TurnPhase.AIActionPlayback => $"敌方回合演出中 ({_tm.PhaseSimElapsed:0.0}s / {_tm.TurnSimDuration:0}s)",
                TurnPhase.BattleEnded => "战斗结束",
                _ => ""
            };
            if (_topPhaseText != null)
                _topPhaseText.text = $"第 {_tm.CurrentRound} / {_tm.MaxRounds} 轮   |   {phaseCN}   |   模拟时刻 {_tm.TotalSimTime:0}s";

            var ship = _tm.SelectedPlayerShip;
            var tgt = _tm.SelectedEnemyTarget;

            // Target Info & Binocular Readout
            if (ship != null && tgt != null && _topTargetText != null)
            {
                float obsDistKm = ship.GetObservedDistanceMeters(tgt) / 1000f;
                float dialedDistKm = ship.GetDialedFiringRangeMeters(tgt) / 1000f;
                float brg = NavalPhysics.DirectionToHeadingDeg(tgt.Kinematics.Position - ship.Kinematics.Position);
                int solPct = Mathf.RoundToInt(ship.FireControlSolution * 100f);

                _topTargetText.text =
                    $"锁定目标：{tgt.Spec.displayNameCN}   光学测距：≈{obsDistKm:0.00} km   方位：{brg:000}°   " +
                    $"敌舰乘员：{tgt.Damage.ActiveCrew}/{tgt.Damage.TotalCrew} ({Mathf.RoundToInt(tgt.Damage.CrewPercent * 100)}%)   " +
                    $"装甲：{Mathf.RoundToInt(tgt.Spec.beltArmorMm)}/{Mathf.RoundToInt(tgt.Spec.deckArmorMm)}mm   解算：{solPct}%";

                if (bino && _binoReadoutText != null)
                {
                    ship.ComputeAimWorldPoint(tgt, out var sol);
                    float leadDeg = ship.CurrentOrder.aimBearingOffsetDeg;
                    string leadDir = leadDeg > 0.04f ? "偏右" : (leadDeg < -0.04f ? "偏左" : "正中");
                    _binoReadoutText.text =
                        $"望远镜火控  |  目标：{tgt.Spec.displayNameCN} (测距≈{obsDistKm:0.00}km)  |  装定射距：{dialedDistKm:0.00} km (修正 {ship.CurrentOrder.rangeOffsetMeters:+0;-0;0}m)  |  提前角：{leadDeg:+0.00;-0.00;0.00}° ({leadDir})  |  飞行：{sol.FlightTimeSeconds:0.0}s";

                    // Update dynamic elevation/range tick on right side of reticle
                    if (_binoRangeTick != null)
                    {
                        float normY = Mathf.Clamp(ship.CurrentOrder.rangeOffsetMeters / 3000f, -1f, 1f);
                        _binoRangeTick.anchoredPosition = new Vector2(148f, normY * 185f);
                        if (_binoRangeTickLabel != null)
                            _binoRangeTickLabel.text = $"◄ 射距 {ship.CurrentOrder.rangeOffsetMeters:+0;-0;0}m";
                    }

                    // Show last salvo splash spotting report inside binoculars
                    if (_binoSplashMarkerText != null)
                    {
                        if (ship.LastSalvoFeedback != null)
                            _binoSplashMarkerText.text = $"【上轮水花观测】{ship.LastSalvoFeedback.spottingAdviceCN}";
                        else
                            _binoSplashMarkerText.text = "【初测提示】光学测距存在初始误差且无自动提前量！请移动鼠标将准星移至敌舰船头前方试射，再按水花多轮校准。";
                    }
                }
            }

            // Enemy-centered Shell-Follow Impact Observation Banner
            bool showImpactBanner = _camRig != null && _camRig.IsInImpactObservation && _camRig.ShellFollowTargetShip != null;
            if (_impactBannerPanel != null)
            {
                _impactBannerPanel.SetActive(showImpactBanner);
                if (showImpactBanner)
                {
                    var obsTgt = _camRig.ShellFollowTargetShip;
                    string fbStr = (ship != null && ship.LastSalvoFeedback != null && ship.LastSalvoFeedback.roundNumber == _tm.CurrentRound)
                        ? ship.LastSalvoFeedback.spottingAdviceCN
                        : "正在追踪齐射落点与装甲毁伤...";
                    string tgtState = obsTgt.Damage.IsSunk
                        ? $"已沉没 ({obsTgt.Damage.LossReasonCN})"
                        : $"可战乘员 {obsTgt.Damage.ActiveCrew}/{obsTgt.Damage.TotalCrew} ({Mathf.RoundToInt(obsTgt.Damage.CrewPercent * 100)}%) | 起火×{obsTgt.Damage.ActiveFires} | 进水{Mathf.RoundToInt(obsTgt.Damage.FloodingSeverity * 100)}%";
                    _impactBannerText.text = $"【炮弹落点观测 — {obsTgt.Spec.displayNameCN}】  {tgtState}\n{fbStr}   [按 Space / 右键返回本舰]";
                }
            }

            // Selected Ship Crew & Modular Status
            if (ship != null)
            {
                string[] throttleNames = { "停车", "1/4速", "半速", "3/4速", "全速" };
                string steerWarn = ship.Damage.IsSteeringJammed ? " [舵机卡死!]" : "";
                _shipStatusText.text =
                    $"当前操控：{ship.Spec.displayNameCN} ({ship.Spec.shipClassCN})  |  主装{Mathf.RoundToInt(ship.Spec.beltArmorMm)}mm / 甲板{Mathf.RoundToInt(ship.Spec.deckArmorMm)}mm\n" +
                    $"战斗乘员：{ship.Damage.ActiveCrew} / {ship.Damage.TotalCrew} ({Mathf.RoundToInt(ship.Damage.CrewPercent * 100)}% 可战 | 失能 {ship.Damage.Casualties} 人)\n" +
                    $"航速：{ship.CurrentSpeedKnots:0.0} kn [{throttleNames[ship.CurrentOrder.throttleStep]}]   航向：{ship.Kinematics.HeadingDeg:000}° → {ship.CurrentOrder.targetHeadingDeg:000}°{steerWarn}";

                // Build per-turret status string (e.g., A✓ B✓ C损 D毁)
                var tSb = new StringBuilder("炮塔:");
                foreach (var t in ship.Turrets)
                {
                    string code = string.IsNullOrEmpty(t.Spec.shortCode) ? (t.TurretIndex + 1).ToString() : t.Spec.shortCode;
                    string sym = t.HealthState switch
                    {
                        ModuleHealthState.Operational => "✓",
                        ModuleHealthState.Damaged => "损",
                        _ => "毁"
                    };
                    tSb.Append($" {code}{sym}");
                }

                string propTxt = FormatMod(ship.Damage.PropulsionState);
                string steerTxt = ship.Damage.IsSteeringJammed ? "卡死!!" : FormatMod(ship.Damage.SteeringState);
                string fcTxt = FormatMod(ship.Damage.FireControlState);
                string statusFlags = (ship.Damage.ActiveFires > 0 ? $" [火×{ship.Damage.ActiveFires}]" : "") +
                                     (ship.Damage.FloodingSeverity > 0.02f ? $" [进水{Mathf.RoundToInt(ship.Damage.FloodingSeverity * 100)}%]" : "");
                _moduleStatusText.text = $"{tSb} | 轮机:{propTxt} | 舵机:{steerTxt} | 火控:{fcTxt}{statusFlags}";

                if (_tacticalPostureText != null)
                {
                    float aspect = ship.GetAcuteAspectDegAgainst(tgt);
                    string angleAdvice = aspect <= 36f
                        ? $"对敌摆角 {aspect:0}° [高跳弹防护!]"
                        : (aspect <= 58f ? $"对敌摆角 {aspect:0}° [斜侧均衡]" : $"横船侧面 {aspect:0}° [全射界/易被穿!]");

                    float stab = ship.GetGunneryStabilityMultiplier();
                    string gunStab = stab < 0.92f
                        ? "稳舵平台(散布-15%)"
                        : (stab > 1.08f ? "全速急转规避(敌失锁/自散布+18%)" : "机动巡航");
                    _tacticalPostureText.text = $"机动态势：{angleAdvice}  |  {gunStab}";
                }

                // DCP button
                if (ship.Damage.DcpCooldownRounds > 0)
                {
                    _btnDcpLabel.text = $"损管冷却 ({ship.Damage.DcpCooldownRounds}轮)";
                    _btnDcpBg.color = new Color(0.22f, 0.24f, 0.27f, 0.85f);
                }
                else if (ship.CurrentOrder.activateDamageControl)
                {
                    _btnDcpLabel.text = "损管已排程 ✓";
                    _btnDcpBg.color = new Color(0.22f, 0.56f, 0.32f, 0.95f);
                }
                else
                {
                    _btnDcpLabel.text = ship.Damage.CanActivateDamageControl ? "启动损管 (DCP)" : "损管就绪";
                    _btnDcpBg.color = ship.Damage.CanActivateDamageControl ? new Color(0.75f, 0.35f, 0.14f, 0.95f) : new Color(0.18f, 0.24f, 0.30f, 0.85f);
                }

                // Gunnery status
                Vector3? aimPt = tgt != null ? ship.ComputeAimWorldPoint(tgt, out _) : (Vector3?)null;
                int rdyTurrets = ship.GetReadyTurretCount(aimPt);
                int rdyGuns = ship.GetAvailableGunCount(aimPt);
                float minRel = ship.GetMinReloadRemaining();
                string relStr = minRel <= 0.05f ? "装填就绪" : (minRel < 0 ? "无可用炮塔" : $"装填 {minRel:0.0}s");
                _gunneryStatusText.text =
                    $"射界炮塔：{rdyTurrets}/{ship.Turrets.Length}（{rdyGuns}门）| {relStr} | 射距修:{ship.CurrentOrder.rangeOffsetMeters:+0;-0;0}m | 提前角:{ship.CurrentOrder.aimBearingOffsetDeg:+0.0;-0.0;0.0}°";

                _btnAmmoLabel.text = ship.CurrentOrder.ammoType == AmmoType.AP ? "弹药：AP 穿甲" : "弹药：HE 高爆";
                _btnSalvoLabel.text = ship.CurrentOrder.salvoMode == SalvoMode.FullSalvo ? "模式：全齐射" : "模式：半齐射";

                if (ship.CurrentOrder.fireAuthorized)
                {
                    _btnFireLabel.text = "已授权开火 ✓ (左键取消)";
                    _btnFireBg.color = new Color(0.76f, 0.22f, 0.14f, 0.96f);
                }
                else
                {
                    _btnFireLabel.text = rdyTurrets > 0 ? "授权主炮齐射 (左键)" : "无射界/装填中";
                    _btnFireBg.color = rdyTurrets > 0 ? new Color(0.24f, 0.36f, 0.48f, 0.95f) : new Color(0.20f, 0.22f, 0.25f, 0.80f);
                }

                if (ship.LastSalvoFeedback != null)
                    _salvoFeedbackText.text = $"上轮校射：{ship.LastSalvoFeedback.spottingAdviceCN}";
                else
                    _salvoFeedbackText.text = "上轮校射：尚未试射（按 Shift 开镜自由移动准星校准提前量与射距）";
            }

            if (_btnEndTurnBg != null)
                _btnEndTurnBg.color = _tm.CurrentPhase == TurnPhase.PlayerPlanning
                    ? new Color(0.72f, 0.48f, 0.14f, 0.96f)
                    : new Color(0.24f, 0.26f, 0.29f, 0.78f);

            // Combat Log (last 5 lines, cleanly bounded inside box)
            if (_combatLogText != null)
            {
                int start = Mathf.Max(0, _tm.BattleLog.Count - 5);
                var lines = new List<string>();
                for (int i = start; i < _tm.BattleLog.Count; i++) lines.Add(_tm.BattleLog[i]);
                _combatLogText.text = string.Join("\n", lines);
            }

            UpdateMinimap();
            UpdateHorizonLookoutMarkers();
        }

        /// <summary>
        /// Projects 3D world ship positions onto the screen in 3rd-person view so distant warships (10-18km)
        /// are unmistakably spotted by the player's lookout crew, plus off-screen edge arrows when enemy is behind camera!
        /// Hidden automatically in Binocular mode so manual crosshair aiming stays pure.
        /// </summary>
        private void UpdateHorizonLookoutMarkers()
        {
            if (_lookoutLayer == null || _camRig == null || _camRig.MainCam == null) return;

            bool showLookout = !_camRig.IsBinocularMode && !_camRig.IsInImpactObservation && _tm.CurrentPhase != TurnPhase.BattleEnded;
            _lookoutLayer.gameObject.SetActive(showLookout);
            if (!showLookout) return;

            Camera cam = _camRig.MainCam;
            var playerShip = _tm.SelectedPlayerShip;
            var lockedTarget = _tm.SelectedEnemyTarget;
            bool lockedTargetOnScreen = false;

            var placedPositions = new List<Vector2>();
            foreach (var s in _tm.AllShips)
            {
                if (s == null) continue;
                bool isSelf = (s == playerShip || s == _camRig.FocusShip);

                if (!_lookoutBoxes.TryGetValue(s.Spec.shipId, out var markerRt))
                {
                    var mGo = CreateUIObject("Lookout_" + s.Spec.shipId, _lookoutLayer);
                    markerRt = mGo.GetComponent<RectTransform>();
                    markerRt.anchorMin = Vector2.zero;
                    markerRt.anchorMax = Vector2.zero;
                    markerRt.sizeDelta = new Vector2(180, 42);

                    var diamond = CreatePanel("Diamond", mGo.transform, Color.white);
                    var dRt = diamond.GetComponent<RectTransform>();
                    dRt.anchorMin = new Vector2(0.5f, 0f);
                    dRt.anchorMax = new Vector2(0.5f, 0f);
                    dRt.anchoredPosition = new Vector2(0, 6);
                    dRt.sizeDelta = new Vector2(10, 10);
                    dRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    diamond.GetComponent<Image>().raycastTarget = false;

                    var lbl = CreateText("Lbl", mGo.transform, "", 13, FontStyle.Bold, Color.white,
                        new Vector2(0, 0.35f), new Vector2(1, 1f), Vector2.zero, Vector2.zero);
                    lbl.alignment = TextAnchor.LowerCenter;
                    lbl.raycastTarget = false;
                    var shadow = lbl.gameObject.AddComponent<Shadow>();
                    shadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
                    shadow.effectDistance = new Vector2(1.2f, -1.2f);

                    _lookoutBoxes[s.Spec.shipId] = markerRt;
                    _lookoutLabels[s.Spec.shipId] = lbl;
                }

                if (isSelf || !s.IsAlive)
                {
                    markerRt.gameObject.SetActive(false);
                    continue;
                }

                Vector3 worldMast = s.transform.position + Vector3.up * 34f;
                Vector3 vp = cam.WorldToViewportPoint(worldMast);
                bool inFront = vp.z > 20f && vp.x >= -0.04f && vp.x <= 1.04f && vp.y >= 0.05f && vp.y <= 0.96f;

                if (!inFront)
                {
                    markerRt.gameObject.SetActive(false);
                    continue;
                }

                if (s == lockedTarget) lockedTargetOnScreen = true;
                markerRt.gameObject.SetActive(true);

                // Convert viewport (0..1) to 1920x1080 reference canvas coordinates & de-overlap adjacent horizon labels!
                Rect canvasRect = _lookoutLayer.rect;
                Vector2 basePos = new Vector2(vp.x * canvasRect.width, vp.y * canvasRect.height + 16f);
                foreach (var prev in placedPositions)
                {
                    if (Mathf.Abs(basePos.x - prev.x) < 155f && Mathf.Abs(basePos.y - prev.y) < 26f)
                        basePos.y = prev.y + 26f;
                }
                placedPositions.Add(basePos);
                markerRt.anchoredPosition = basePos;

                bool isFriendly = s.Spec.faction == _tm.PlayerFaction;
                bool isLocked = (s == lockedTarget);
                Color col = isFriendly
                    ? new Color(0.45f, 0.88f, 1.0f, 0.88f)
                    : (isLocked ? new Color(1.0f, 0.78f, 0.28f, 0.98f) : new Color(1.0f, 0.45f, 0.38f, 0.85f));

                var dImg = markerRt.Find("Diamond")?.GetComponent<Image>();
                if (dImg != null)
                {
                    dImg.color = col;
                    dImg.rectTransform.localScale = isLocked ? Vector3.one * 1.35f : Vector3.one;
                }

                float distKm = playerShip != null
                    ? (isFriendly ? Vector3.Distance(playerShip.Kinematics.Position, s.Kinematics.Position) : playerShip.GetObservedDistanceMeters(s)) / 1000f
                    : 12f;
                string shortName = s.Spec.displayNameCN.Split(' ')[0];
                var txt = _lookoutLabels[s.Spec.shipId];
                txt.color = col;
                txt.fontSize = isLocked ? 15 : 13;
                txt.text = isLocked ? $"▼ [锁定] {shortName} ≈{distKm:0.0}km" : $"{shortName} ≈{distKm:0.0}km";
            }

            // Off-screen directional bearing arrow if locked enemy target is outside camera view!
            if (_offscreenEnemyHintText != null)
            {
                if (!lockedTargetOnScreen && lockedTarget != null && lockedTarget.IsAlive && playerShip != null)
                {
                    _offscreenEnemyHintText.gameObject.SetActive(true);
                    Vector3 toEnemy = lockedTarget.Kinematics.Position - cam.transform.position;
                    toEnemy.y = 0f;
                    Vector3 camRight = cam.transform.right;
                    camRight.y = 0f;
                    bool onRight = Vector3.Dot(toEnemy, camRight) >= 0f;
                    float brg = NavalPhysics.DirectionToHeadingDeg(lockedTarget.Kinematics.Position - playerShip.Kinematics.Position);
                    float distKm = playerShip.GetObservedDistanceMeters(lockedTarget) / 1000f;
                    string shortName = lockedTarget.Spec.displayNameCN.Split(' ')[0];

                    var rt = _offscreenEnemyHintText.rectTransform;
                    rt.anchorMin = new Vector2(onRight ? 1f : 0f, 0.54f);
                    rt.anchorMax = new Vector2(onRight ? 1f : 0f, 0.54f);
                    rt.pivot = new Vector2(onRight ? 1f : 0f, 0.5f);
                    rt.anchoredPosition = new Vector2(onRight ? -24f : 24f, 0f);
                    _offscreenEnemyHintText.alignment = onRight ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                    _offscreenEnemyHintText.text = onRight
                        ? $"[瞭望哨] 敌舰 {shortName} 方位 {brg:000}° (≈{distKm:0.0}km) — 右键向右转视角 ►"
                        : $"◄ 右键向左转视角 — [瞭望哨] 敌舰 {shortName} 方位 {brg:000}° (≈{distKm:0.0}km)";
                }
                else
                {
                    _offscreenEnemyHintText.gameObject.SetActive(false);
                }
            }
        }

        private void UpdateMinimap()
        {
            if (_minimapContainer == null || _tm.AllShips.Count == 0) return;

            Vector3 center = Vector3.zero;
            int aliveCnt = 0;
            foreach (var s in _tm.AllShips)
            {
                if (s == null) continue;
                center += s.Kinematics.Position;
                aliveCnt++;
            }
            if (aliveCnt > 0) center /= aliveCnt;

            float maxSpan = 10000f;
            foreach (var s in _tm.AllShips)
            {
                if (s == null) continue;
                float dx = Mathf.Abs(s.Kinematics.Position.x - center.x);
                float dz = Mathf.Abs(s.Kinematics.Position.z - center.z);
                maxSpan = Mathf.Max(maxSpan, Mathf.Max(dx, dz) * 1.25f);
            }

            float halfMapPx = _minimapContainer.rect.width * 0.44f;
            foreach (var s in _tm.AllShips)
            {
                if (s == null) continue;
                if (!_mapIcons.TryGetValue(s.Spec.shipId, out var iconRt))
                {
                    bool isFriendly = s.Spec.faction == _tm.PlayerFaction;
                    var go = CreatePanel("MapIcon_" + s.Spec.shipId, _minimapContainer,
                        isFriendly ? new Color(0.25f, 0.78f, 0.95f, 1f) : new Color(0.95f, 0.32f, 0.26f, 1f));
                    iconRt = go.GetComponent<RectTransform>();
                    iconRt.sizeDelta = new Vector2(8, 18);
                    _mapIcons[s.Spec.shipId] = iconRt;

                    var lbl = CreateText("MapLbl_" + s.Spec.shipId, _minimapContainer, s.Spec.shipId, 11, FontStyle.Bold,
                        isFriendly ? new Color(0.75f, 0.94f, 1f) : new Color(1f, 0.72f, 0.68f),
                        new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(96, 16));
                    lbl.alignment = TextAnchor.MiddleCenter;
                    _mapLabels[s.Spec.shipId] = lbl;
                }

                Vector3 rel = s.Kinematics.Position - center;
                float px = Mathf.Clamp((rel.x / maxSpan) * halfMapPx, -halfMapPx, halfMapPx);
                float py = Mathf.Clamp((rel.z / maxSpan) * halfMapPx, -halfMapPx, halfMapPx);
                iconRt.anchoredPosition = new Vector2(px, py);
                iconRt.localRotation = Quaternion.Euler(0f, 0f, -s.Kinematics.HeadingDeg);
                iconRt.GetComponent<Image>().color = !s.IsAlive
                    ? new Color(0.45f, 0.45f, 0.45f, 0.65f)
                    : (s.Spec.faction == _tm.PlayerFaction ? new Color(0.26f, 0.80f, 0.96f, 1f) : new Color(0.95f, 0.32f, 0.26f, 1f));

                var lb = _mapLabels[s.Spec.shipId];
                int sIdx = _tm.AllShips.IndexOf(s);
                float labelYOff = (sIdx % 2 == 0) ? 16f : -16f;
                lb.rectTransform.anchoredPosition = new Vector2(px, py + labelYOff);
                lb.text = s.IsAlive ? s.Spec.displayNameCN.Split(' ')[0] : $"{s.Spec.displayNameCN.Split(' ')[0]}(沉)";
            }
        }

        private void PopulateEndSummary()
        {
            bool playerWon = _tm.WinnerFaction == _tm.PlayerFaction;
            string scenShort = _tm.ActiveScenario != null ? _tm.ActiveScenario.shortNameCN : "大西洋海战";
            _endTitleText.text = playerWon ? $"{scenShort}大捷 — 战斗胜利" : $"{scenShort}受挫 — 战斗失利";
            _endTitleText.color = playerWon ? new Color(0.96f, 0.80f, 0.36f) : new Color(0.94f, 0.42f, 0.36f);

            var sb = new StringBuilder();
            sb.AppendLine(_tm.VictoryReasonCN);
            sb.AppendLine($"总战斗轮数：{_tm.CurrentRound} 轮   |   总模拟耗时：{_tm.TotalSimTime:0} 秒\n");
            sb.AppendLine("【参战舰艇乘员与模块战损报告】");
            foreach (var s in _tm.AllShips)
            {
                string side = s.Spec.faction == _tm.PlayerFaction ? "[我方]" : "[敌方]";
                string st = s.Damage.IsSunk
                    ? $"沉没 — {s.Damage.LossReasonCN} (失能 {s.Damage.Casualties}/{s.Damage.TotalCrew} 人)"
                    : $"存活 — 可战乘员 {s.Damage.ActiveCrew}/{s.Damage.TotalCrew} ({Mathf.RoundToInt(s.Damage.CrewPercent * 100)}%，失能 {s.Damage.Casualties} 人)";
                sb.AppendLine($"{side} {s.Spec.displayNameCN}：{st}");
            }
            _endDetailText.text = sb.ToString();
        }

        private static string FormatMod(ModuleHealthState s) => s switch
        {
            ModuleHealthState.Operational => "正常",
            ModuleHealthState.Damaged => "受损!",
            ModuleHealthState.Destroyed => "毁坏!!",
            _ => "正常"
        };

        private void BuildHudCanvas()
        {
            var canvasGo = new GameObject("BattleHudCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // 0. 3D Horizon Lookout Marker Layer (behind HUD panels, non-raycast!)
            var loGo = CreateUIObject("HorizonLookoutLayer", canvasGo.transform);
            _lookoutLayer = loGo.GetComponent<RectTransform>();
            Stretch(_lookoutLayer);
            _offscreenEnemyHintText = CreateText("OffscreenEnemyHint", _lookoutLayer, "", 16, FontStyle.Bold, new Color(1.0f, 0.80f, 0.32f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 34));
            _offscreenEnemyHintText.raycastTarget = false;
            var hintShadow = _offscreenEnemyHintText.gameObject.AddComponent<Shadow>();
            hintShadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
            hintShadow.effectDistance = new Vector2(1.5f, -1.5f);
            _offscreenEnemyHintText.gameObject.SetActive(false);

            // 1. Binocular Reticle Overlay (behind HUD buttons, raycastTarget=false)
            _binocularOverlay = CreateUIObject("BinocularOverlay", canvasGo.transform);
            Stretch(_binocularOverlay.GetComponent<RectTransform>());
            var binoImg = _binocularOverlay.AddComponent<RawImage>();
            binoImg.texture = BinocularReticleTex;
            binoImg.raycastTarget = false;

            _binoReadoutText = CreateText("BinoReadout", _binocularOverlay.transform, "", 19, FontStyle.Bold, new Color(0.96f, 0.89f, 0.62f),
                new Vector2(0.10f, 0.865f), new Vector2(0.90f, 0.905f), Vector2.zero, Vector2.zero);
            _binoReadoutText.alignment = TextAnchor.MiddleCenter;
            _binoReadoutText.raycastTarget = false;

            _binoHintText = CreateText("BinoHint", _binocularOverlay.transform,
                "[鼠标自由移动] 校准方位与射距  |  [左键] 授权开火  |  [↑↓←→] 精调  |  [滚轮] 变倍  |  [按住Alt] 呼出鼠标点按钮  |  [Shift] 退出望远镜",
                15, FontStyle.Normal, new Color(0.82f, 0.90f, 0.94f, 0.92f),
                new Vector2(0.12f, 0.83f), new Vector2(0.88f, 0.86f), Vector2.zero, Vector2.zero);
            _binoHintText.alignment = TextAnchor.MiddleCenter;
            _binoHintText.raycastTarget = false;

            // Dynamic range elevation cursor on right of reticle
            var tickGo = CreateUIObject("BinoRangeTick", _binocularOverlay.transform);
            _binoRangeTick = tickGo.GetComponent<RectTransform>();
            _binoRangeTick.anchorMin = new Vector2(0.5f, 0.5f);
            _binoRangeTick.anchorMax = new Vector2(0.5f, 0.5f);
            _binoRangeTick.sizeDelta = new Vector2(180, 26);
            _binoRangeTickLabel = CreateText("TickLbl", tickGo.transform, "◄ 射距 0m", 16, FontStyle.Bold, new Color(1f, 0.78f, 0.30f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _binoRangeTickLabel.alignment = TextAnchor.MiddleLeft;
            _binoRangeTickLabel.raycastTarget = false;

            // Last salvo splash spotting banner inside binoculars (lower-center)
            _binoSplashMarkerText = CreateText("BinoSplashHint", _binocularOverlay.transform, "", 17, FontStyle.Bold, new Color(0.80f, 0.95f, 0.78f),
                new Vector2(0.16f, 0.22f), new Vector2(0.84f, 0.26f), Vector2.zero, Vector2.zero);
            _binoSplashMarkerText.alignment = TextAnchor.MiddleCenter;
            _binoSplashMarkerText.raycastTarget = false;

            _binocularOverlay.SetActive(false);

            // 1b. Enemy-Centered Shell-Follow Impact Observation Banner
            _impactBannerPanel = CreatePanel("ImpactBanner", canvasGo.transform, new Color(0.05f, 0.08f, 0.12f, 0.84f));
            var ibRt = _impactBannerPanel.GetComponent<RectTransform>();
            ibRt.anchorMin = new Vector2(0.24f, 0f); ibRt.anchorMax = new Vector2(0.76f, 0f);
            ibRt.pivot = new Vector2(0.5f, 0f);
            ibRt.anchoredPosition = new Vector2(0, 228);
            ibRt.sizeDelta = new Vector2(0, 62);
            _impactBannerText = CreateText("ImpactBannerTxt", _impactBannerPanel.transform, "", 18, FontStyle.Bold, new Color(1.0f, 0.88f, 0.52f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(_impactBannerText.GetComponent<RectTransform>(), 14, 14, 4, 4);
            _impactBannerText.alignment = TextAnchor.MiddleCenter;
            _impactBannerText.raycastTarget = false;
            _impactBannerPanel.SetActive(false);

            // 2. Top Status Bar
            var topBar = CreatePanel("TopBar", canvasGo.transform, new Color(0.05f, 0.09f, 0.13f, 0.78f));
            var tbRt = topBar.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0.18f, 1f); tbRt.anchorMax = new Vector2(0.82f, 1f);
            tbRt.pivot = new Vector2(0.5f, 1f);
            tbRt.anchoredPosition = new Vector2(0, -8);
            tbRt.sizeDelta = new Vector2(0, 62);

            _topPhaseText = CreateText("PhaseTxt", topBar.transform, "", 19, FontStyle.Bold, new Color(0.96f, 0.84f, 0.50f),
                new Vector2(0, 0.5f), new Vector2(1, 1f), Vector2.zero, Vector2.zero);
            _topPhaseText.alignment = TextAnchor.MiddleCenter;

            _topTargetText = CreateText("TargetTxt", topBar.transform, "", 15, FontStyle.Normal, new Color(0.86f, 0.91f, 0.95f),
                new Vector2(0, 0f), new Vector2(1, 0.5f), Vector2.zero, Vector2.zero);
            _topTargetText.alignment = TextAnchor.MiddleCenter;

            // 3. Top-Left Combat Log
            var logBox = CreatePanel("CombatLog", canvasGo.transform, new Color(0.05f, 0.08f, 0.12f, 0.74f));
            var logRt = logBox.GetComponent<RectTransform>();
            logRt.anchorMin = new Vector2(0, 1); logRt.anchorMax = new Vector2(0, 1);
            logRt.pivot = new Vector2(0, 1);
            logRt.anchoredPosition = new Vector2(14, -14);
            logRt.sizeDelta = new Vector2(365, 204);
            _combatLogText = CreateText("LogTxt", logBox.transform, "", 13, FontStyle.Normal, new Color(0.85f, 0.90f, 0.94f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(_combatLogText.GetComponent<RectTransform>(), 8, 8, 6, 6);
            _combatLogText.alignment = TextAnchor.UpperLeft;
            _combatLogText.verticalOverflow = VerticalWrapMode.Truncate;
            _combatLogText.raycastTarget = false;

            // 4. Top-Right Synchronized Tactical Minimap
            var mapPanel = CreatePanel("MinimapPanel", canvasGo.transform, new Color(0.04f, 0.10f, 0.14f, 0.82f));
            var mapRt = mapPanel.GetComponent<RectTransform>();
            mapRt.anchorMin = new Vector2(1, 1); mapRt.anchorMax = new Vector2(1, 1);
            mapRt.pivot = new Vector2(1, 1);
            mapRt.anchoredPosition = new Vector2(-14, -14);
            mapRt.sizeDelta = new Vector2(226, 246);

            string mapTitleStr = _tm.ActiveScenario != null ? $"{_tm.ActiveScenario.shortNameCN}海图 (N↑)" : "大西洋实时海图 (N↑)";
            CreateText("MapTitle", mapPanel.transform, mapTitleStr, 14, FontStyle.Bold, new Color(0.75f, 0.85f, 0.92f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -4), new Vector2(0, 22)).alignment = TextAnchor.MiddleCenter;

            var grid = CreatePanel("MapGrid", mapPanel.transform, new Color(0.07f, 0.16f, 0.22f, 0.90f));
            _minimapContainer = grid.GetComponent<RectTransform>();
            _minimapContainer.anchorMin = new Vector2(0.5f, 0f); _minimapContainer.anchorMax = new Vector2(0.5f, 0f);
            _minimapContainer.pivot = new Vector2(0.5f, 0f);
            _minimapContainer.anchoredPosition = new Vector2(0, 8);
            _minimapContainer.sizeDelta = new Vector2(210, 210);

            // 5. Bottom-Left Ship Crew & Modules Panel
            var leftPanel = CreatePanel("ShipPanel", canvasGo.transform, new Color(0.05f, 0.09f, 0.13f, 0.86f));
            var lpRt = leftPanel.GetComponent<RectTransform>();
            lpRt.anchorMin = new Vector2(0, 0); lpRt.anchorMax = new Vector2(0, 0);
            lpRt.pivot = new Vector2(0, 0);
            lpRt.anchoredPosition = new Vector2(14, 14);
            lpRt.sizeDelta = new Vector2(595, 206);

            CreateSmallBtn("Ship1", leftPanel.transform, "1号舰 [1]", new Vector2(10, -8), new Vector2(108, 30), () => _tm.SelectPlayerShip(0));
            var ship2Bg = CreateSmallBtn("Ship2", leftPanel.transform, _tm.PlayerShips.Count > 1 ? "2号舰 [2]" : "单舰出击", new Vector2(124, -8), new Vector2(108, 30), () => _tm.SelectPlayerShip(1));
            if (_tm.PlayerShips.Count < 2)
            {
                ship2Bg.color = new Color(0.14f, 0.16f, 0.19f, 0.65f);
                ship2Bg.GetComponent<Button>().interactable = false;
            }
            CreateSmallBtn("NextTgt", leftPanel.transform, "切换目标 [Tab]", new Vector2(238, -8), new Vector2(134, 30), CycleEnemyTarget);
            _btnDcpBg = CreateSmallBtn("BtnDCP", leftPanel.transform, "损管 (DCP)", new Vector2(380, -8), new Vector2(204, 30), () =>
            {
                var s = _tm.SelectedPlayerShip;
                if (s != null && _tm.CurrentPhase == TurnPhase.PlayerPlanning && s.Damage.CanActivateDamageControl)
                {
                    s.CurrentOrder.activateDamageControl = !s.CurrentOrder.activateDamageControl;
                    NavalAudioManager.Instance?.PlayUiClick();
                    RefreshAllHud();
                }
            }, out _btnDcpLabel);

            _shipStatusText = CreateText("ShipStat", leftPanel.transform, "", 15, FontStyle.Normal, Color.white,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -42), new Vector2(-20, 66));
            _shipStatusText.alignment = TextAnchor.UpperLeft;

            _moduleStatusText = CreateText("ModStat", leftPanel.transform, "", 14, FontStyle.Bold, new Color(0.95f, 0.78f, 0.42f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -112), new Vector2(-20, 22));
            _moduleStatusText.alignment = TextAnchor.UpperLeft;

            _tacticalPostureText = CreateText("PostureStat", leftPanel.transform, "", 13, FontStyle.Bold, new Color(0.68f, 0.92f, 0.88f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -138), new Vector2(-20, 22));
            _tacticalPostureText.alignment = TextAnchor.UpperLeft;

            CreateSmallBtn("Port", leftPanel.transform, "左舵 -10° [A]", new Vector2(10, -168), new Vector2(126, 28), () => AdjustHeading(-10f));
            CreateSmallBtn("Stbd", leftPanel.transform, "右舵 +10° [D]", new Vector2(142, -168), new Vector2(126, 28), () => AdjustHeading(10f));
            CreateSmallBtn("Slow", leftPanel.transform, "减速 [S]", new Vector2(276, -168), new Vector2(102, 28), () => AdjustThrottle(-1));
            CreateSmallBtn("Fast", leftPanel.transform, "加速 [W]", new Vector2(384, -168), new Vector2(102, 28), () => AdjustThrottle(1));

            // 6. Bottom-Right Gunnery & Turn Confirmation Panel
            var rightPanel = CreatePanel("GunneryPanel", canvasGo.transform, new Color(0.05f, 0.09f, 0.13f, 0.86f));
            var rpRt = rightPanel.GetComponent<RectTransform>();
            rpRt.anchorMin = new Vector2(1, 0); rpRt.anchorMax = new Vector2(1, 0);
            rpRt.pivot = new Vector2(1, 0);
            rpRt.anchoredPosition = new Vector2(-14, 14);
            rpRt.sizeDelta = new Vector2(656, 182);

            _gunneryStatusText = CreateText("GunStat", rightPanel.transform, "", 14, FontStyle.Bold, new Color(0.90f, 0.94f, 0.98f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -8), new Vector2(-20, 24));
            _gunneryStatusText.alignment = TextAnchor.UpperLeft;

            _salvoFeedbackText = CreateText("SalvoFb", rightPanel.transform, "", 14, FontStyle.Normal, new Color(0.76f, 0.90f, 0.72f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -34), new Vector2(-20, 22));
            _salvoFeedbackText.alignment = TextAnchor.UpperLeft;

            CreateSmallBtn("BtnAmmo", rightPanel.transform, "弹药：AP", new Vector2(10, -64), new Vector2(138, 34), () =>
            {
                var s = _tm.SelectedPlayerShip;
                if (s != null && _tm.CurrentPhase == TurnPhase.PlayerPlanning)
                {
                    s.CurrentOrder.ammoType = s.CurrentOrder.ammoType == AmmoType.AP ? AmmoType.HE : AmmoType.AP;
                    NavalAudioManager.Instance?.PlayUiClick();
                    RefreshAllHud();
                }
            }, out _btnAmmoLabel);

            CreateSmallBtn("BtnSalvo", rightPanel.transform, "模式：全齐射", new Vector2(154, -64), new Vector2(138, 34), () =>
            {
                var s = _tm.SelectedPlayerShip;
                if (s != null && _tm.CurrentPhase == TurnPhase.PlayerPlanning)
                {
                    s.CurrentOrder.salvoMode = s.CurrentOrder.salvoMode == SalvoMode.FullSalvo ? SalvoMode.HalfSalvo : SalvoMode.FullSalvo;
                    NavalAudioManager.Instance?.PlayUiClick();
                    RefreshAllHud();
                }
            }, out _btnSalvoLabel);

            CreateSmallBtn("BtnBino", rightPanel.transform, "望远镜 [Shift]", new Vector2(298, -64), new Vector2(140, 34), () =>
            {
                _camRig?.ToggleBinocularMode();
                NavalAudioManager.Instance?.PlayUiClick();
            });

            CreateSmallBtn("BtnRngM", rightPanel.transform, "减距-100", new Vector2(444, -64), new Vector2(98, 34), () => AdjustRangeOffset(-100f));
            CreateSmallBtn("BtnRngP", rightPanel.transform, "增距+100", new Vector2(548, -64), new Vector2(98, 34), () => AdjustRangeOffset(100f));

            _btnFireBg = CreateSmallBtn("BtnFire", rightPanel.transform, "授权主炮齐射 (左键)", new Vector2(10, -112), new Vector2(296, 56),
                ToggleFireAuthorization, out _btnFireLabel);

            _btnEndTurnBg = CreateSmallBtn("BtnEndTurn", rightPanel.transform, "▶ 结束本方行动 [Enter]", new Vector2(314, -112), new Vector2(332, 56),
                () => { _camRig?.SetBinocularMode(false); _tm.ConfirmPlayerTurn(); }, out _);

            // 7. Voiceover Subtitle Strip
            _subtitleText = CreateText("Subtitle", canvasGo.transform, "", 20, FontStyle.Bold, new Color(0.98f, 0.94f, 0.72f),
                new Vector2(0.22f, 0f), new Vector2(0.78f, 0f), new Vector2(0, 298), new Vector2(0, 32));
            _subtitleText.alignment = TextAnchor.MiddleCenter;
            _subtitleText.raycastTarget = false;

            // 8. Pause Menu Panel (Esc)
            _pausePanel = CreatePanel("PausePanel", canvasGo.transform, new Color(0.05f, 0.08f, 0.12f, 0.94f));
            Stretch(_pausePanel.GetComponent<RectTransform>(), 620, 620, 210, 210);
            CreateText("PauseHdr", _pausePanel.transform, "战术暂停 [Esc]", 32, FontStyle.Bold, Color.white,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -24), new Vector2(0, 44)).alignment = TextAnchor.MiddleCenter;

            CreateSmallBtn("Resume", _pausePanel.transform, "继续战斗", new Vector2(140, -88), new Vector2(400, 46), () =>
            {
                SetPaused(false);
            });
            CreateSmallBtn("ToggleFS", _pausePanel.transform, "切换全屏 / 窗口模式 [F11]", new Vector2(140, -146), new Vector2(400, 46), () =>
            {
                GameSessionSettings.EnsureInstance().ToggleFullScreen();
                NavalAudioManager.Instance?.PlayUiClick();
            });
            CreateSmallBtn("Retreat", _pausePanel.transform, "脱离战场撤退", new Vector2(140, -204), new Vector2(400, 46), () =>
            {
                _isPaused = false; _pausePanel.SetActive(false); Time.timeScale = 1f; _tm.TriggerPlayerRetreat();
            });
            CreateSmallBtn("Restart", _pausePanel.transform, "重新开始本场战斗", new Vector2(140, -262), new Vector2(400, 46), () =>
            {
                Time.timeScale = 1f; SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            });
            CreateSmallBtn("ToMenu", _pausePanel.transform, "返回主菜单", new Vector2(140, -320), new Vector2(400, 46), () =>
            {
                Time.timeScale = 1f; SceneManager.LoadScene("MainMenu");
            });
            CreateSmallBtn("QuitGame", _pausePanel.transform, "退出游戏", new Vector2(140, -378), new Vector2(400, 46), () => Application.Quit());
            _pausePanel.SetActive(false);

            // 9. Victory / Defeat Summary Panel
            _endPanel = CreatePanel("EndPanel", canvasGo.transform, new Color(0.05f, 0.08f, 0.12f, 0.94f));
            Stretch(_endPanel.GetComponent<RectTransform>(), 400, 400, 170, 170);
            _endTitleText = CreateText("EndTitle", _endPanel.transform, "", 38, FontStyle.Bold, Color.white,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -30), new Vector2(0, 52));
            _endTitleText.alignment = TextAnchor.MiddleCenter;

            _endDetailText = CreateText("EndDetail", _endPanel.transform, "", 19, FontStyle.Normal, new Color(0.90f, 0.93f, 0.96f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(_endDetailText.GetComponent<RectTransform>(), 48, 48, 108, 110);
            _endDetailText.alignment = TextAnchor.UpperLeft;

            CreateSmallBtn("EndRestart", _endPanel.transform, "再次挑战本关", new Vector2(140, -580), new Vector2(360, 54), () =>
            {
                Time.timeScale = 1f; SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            });
            CreateSmallBtn("EndMenu", _endPanel.transform, "返回主菜单", new Vector2(560, -580), new Vector2(360, 54), () =>
            {
                Time.timeScale = 1f; SceneManager.LoadScene("MainMenu");
            });
            _endPanel.SetActive(false);
            if (DemoPlatform.TouchControls) BuildMobileHud(canvasGo);
            DemoPlatform.ApplySafeArea(canvasGo);
        }

        private Image CreateSmallBtn(string name, Transform parent, string label, Vector2 topLeftPos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            return CreateSmallBtn(name, parent, label, topLeftPos, size, onClick, out _);
        }

        private Image CreateSmallBtn(string name, Transform parent, string label, Vector2 topLeftPos, Vector2 size, UnityEngine.Events.UnityAction onClick, out Text labelRef)
        {
            var go = CreatePanel(name, parent, new Color(0.16f, 0.23f, 0.30f, 0.94f));
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = topLeftPos;
            rt.sizeDelta = size;
            var btn = go.AddComponent<Button>();
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(onClick);
            labelRef = CreateText("Txt", go.transform, label, 15, FontStyle.Bold, Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(labelRef.GetComponent<RectTransform>(), 4, 4, 2, 2);
            labelRef.alignment = TextAnchor.MiddleCenter;
            return go.GetComponent<Image>();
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

        private static void Stretch(RectTransform rt, float l = 0, float r = 0, float t = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
        }
    }
}
