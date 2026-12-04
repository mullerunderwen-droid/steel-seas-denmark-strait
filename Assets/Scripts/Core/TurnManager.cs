using System;
using System.Collections.Generic;
using UnityEngine;
using SteelSeas.AI;
using SteelSeas.Audio;
using SteelSeas.CameraSystem;
using SteelSeas.Combat;
using SteelSeas.Data;
using SteelSeas.Environment;
using SteelSeas.Simulation;

namespace SteelSeas.Core
{
    /// <summary>
    /// Core alternating turn-based battle coordinator:
    /// PlayerPlanning -> PlayerActionPlayback (20s sim @ 4x) -> AIPlanning -> AIActionPlayback (20s sim @ 4x) -> Next Round.
    /// Guarantees unified simulation clock, simultaneous movement of all ships, authorized-only firing,
    /// deterministic RNG, and complete victory/defeat/retreat/round-limit resolution.
    /// </summary>
    public class TurnManager : MonoBehaviour
    {
        public static TurnManager Instance { get; private set; }

        [Header("Scenario Parameters")]
        public float TurnSimDuration = 20.0f;
        public float PlaybackTimeScale = 4.0f;
        public float FixedSimStep = 0.05f;
        public float MaxBallisticExtension = 12.0f;
        public int MaxRounds = 30;

        [Header("Scene References")]
        public BallisticsEngine Ballistics;
        public CombatVfxManager VfxManager;
        public NavalCameraRig CameraRig;

        public TurnPhase CurrentPhase { get; private set; } = TurnPhase.PlayerPlanning;
        public int CurrentRound { get; private set; } = 1;
        public float TotalSimTime { get; private set; }
        public float PhaseSimElapsed { get; private set; }

        public BattleScenarioSpec ActiveScenario { get; private set; }
        public Faction PlayerFaction { get; private set; }
        public Faction EnemyFaction { get; private set; }
        public Faction WinnerFaction { get; private set; }
        public string VictoryReasonCN { get; private set; } = string.Empty;

        public readonly List<ShipController> AllShips = new List<ShipController>();
        public readonly List<ShipController> PlayerShips = new List<ShipController>();
        public readonly List<ShipController> AiShips = new List<ShipController>();
        public readonly List<string> BattleLog = new List<string>();

        // v1.1.0 Tactical Additions: Friendly Escort Coordinated Fire, Catapult Recon Floatplanes, Smoke Screens
        public bool AutoFriendlyAssistFire = true;

        public class ActiveReconPlane
        {
            public Faction OwnerFaction;
            public ShipController Launcher;
            public ShipController TargetShip;
            public int RemainingRounds;
            public float RemainingSeconds;
            public float OrbitAngleDeg;
            public GameObject VisualGo;
        }

        public class SmokeScreenZone
        {
            public Faction OwnerFaction;
            public Vector3 Center;
            public float RadiusMeters;
            public int RemainingRounds;
            public float RemainingSeconds;
            public GameObject VisualGo;
        }

        public readonly List<ActiveReconPlane> ActiveReconPlanes = new List<ActiveReconPlane>();
        public readonly List<SmokeScreenZone> ActiveSmokeZones = new List<SmokeScreenZone>();

        // v1.2.0 Continuous Real-Time Combat Controls (No firing freeze!)
        private static readonly float[] TimeScalePresets = { 1.35f, 2.70f, 4.50f };
        private static readonly string[] TimeScaleLabels = { "1x", "2x", "3x" };
        public int TimeCompressionIndex { get; private set; }
        public string CurrentTimeScaleLabel => TimeScaleLabels[Mathf.Clamp(TimeCompressionIndex, 0, TimeScaleLabels.Length - 1)];
        public float CurrentSimRate => TimeScalePresets[Mathf.Clamp(TimeCompressionIndex, 0, TimeScalePresets.Length - 1)];
        public bool IsBattleActive => CurrentPhase != TurnPhase.BattleEnded;

        public ShipController SelectedPlayerShip { get; private set; }
        public ShipController SelectedEnemyTarget { get; private set; }

        public DeterministicRng Rng { get; private set; }
        private readonly TacticalAIController _ai = new TacticalAIController();

        private float _simAccumulator;
        private float _aiDecisionTimer;
        private float _evasionBreakTimer;
        private float _roundClockTimer;
        private ActiveShell _lastPlayerTrackedShell;
        private bool _hasEnteredCombatIntense;

        public event Action OnStateChanged;

        private void Awake()
        {
            Instance = this;
        }

        public void InitializeBattle(List<ShipController> ships, Faction playerFaction, int randomSeed, BattleScenarioSpec scenario = null)
        {
            AllShips.Clear();
            PlayerShips.Clear();
            AiShips.Clear();
            BattleLog.Clear();

            ActiveScenario = scenario ?? BattleScenarioCatalog.CreateDenmarkStrait1941();
            MaxRounds = ActiveScenario.maxRounds;
            PlayerFaction = playerFaction;
            EnemyFaction = (playerFaction == ActiveScenario.factionA) ? ActiveScenario.factionB : ActiveScenario.factionA;
            Rng = new DeterministicRng(randomSeed);
            CurrentRound = 1;
            TotalSimTime = 0f;
            PhaseSimElapsed = 0f;
            _simAccumulator = 0f;
            _aiDecisionTimer = 0.8f;
            _evasionBreakTimer = 0f;
            _roundClockTimer = 0f;
            _lastPlayerTrackedShell = null;
            TimeCompressionIndex = 0;
            CurrentPhase = TurnPhase.RealtimeCombat;
            VictoryReasonCN = string.Empty;
            _hasEnteredCombatIntense = false;

            ClearTacticalEntities();

            // Dynamically tune optical/AI parameters by the chosen faction's asymmetric difficulty stars (1..5)!
            int pStars = Mathf.Clamp(ActiveScenario.GetDifficultyStars(playerFaction), 1, 5);
            float playerOptMult = Mathf.Lerp(0.84f, 1.18f, (pStars - 1) / 4f);
            float aiOptMult = Mathf.Lerp(1.22f, 0.78f, (pStars - 1) / 4f);
            _ai.RangeNoiseMultiplier = Mathf.Lerp(1.24f, 0.72f, (pStars - 1) / 4f);
            _ai.BracketFactor = Mathf.Lerp(0.62f, 0.85f, (pStars - 1) / 4f);

            foreach (var s in ships)
            {
                AllShips.Add(s);
                if (s.Spec.faction == playerFaction)
                {
                    s.OpticalErrorMultiplier = playerOptMult;
                    PlayerShips.Add(s);
                }
                else
                {
                    s.OpticalErrorMultiplier = aiOptMult;
                    AiShips.Add(s);
                    EnemyFaction = s.Spec.faction;
                }
            }

            if (Ballistics != null)
            {
                Ballistics.OnShellImpact -= HandleShellImpact;
                Ballistics.OnSalvoComplete -= HandleSalvoComplete;
                Ballistics.OnTorpedoImpact -= HandleTorpedoImpact;
                Ballistics.OnShellImpact += HandleShellImpact;
                Ballistics.OnSalvoComplete += HandleSalvoComplete;
                Ballistics.OnTorpedoImpact += HandleTorpedoImpact;
            }

            // Default ship and target selection
            SelectedPlayerShip = PlayerShips.Count > 0 ? PlayerShips[0] : null;
            SelectedEnemyTarget = AiShips.Count > 0 ? AiShips[0] : null;
            foreach (var ps in PlayerShips)
            {
                if (SelectedEnemyTarget != null)
                {
                    ps.CurrentOrder.targetShipId = SelectedEnemyTarget.Spec.shipId;
                    ps.UpdateFireControlSolution(SelectedEnemyTarget.Spec.shipId, Rng);
                }
            }

            if (CameraRig != null && SelectedPlayerShip != null)
            {
                CameraRig.AimTargetShip = SelectedEnemyTarget;
                CameraRig.FocusOnShip(SelectedPlayerShip, snap: true);
            }

            AddLog($"第 1 轮开始 — {ActiveScenario.openingLogCN}");
            var audio = NavalAudioManager.Instance;
            if (audio != null)
            {
                audio.StartOceanAmbience();
                audio.PlayBgm(audio.BgmBattleCalm, true);
                audio.PlayVoiceEvent("EnemySpotted", playerFaction, "瞭望哨：前方海平线发现敌方主力舰编队！", priority: 2);
            }
            OnStateChanged?.Invoke();
        }

        public void SelectPlayerShip(int index)
        {
            if (index < 0 || index >= PlayerShips.Count) return;
            var ship = PlayerShips[index];
            if (ship == null || !ship.IsAlive) return;
            SelectedPlayerShip = ship;
            SelectedEnemyTarget = FindShipById(ship.CurrentOrder.targetShipId) ?? GetFirstAlive(AiShips);
            if (CameraRig != null)
            {
                CameraRig.FocusOnShip(ship, snap: false);
                CameraRig.AimTargetShip = SelectedEnemyTarget;
            }
            NavalAudioManager.Instance?.PlayUiClick();
            OnStateChanged?.Invoke();
        }

        public void CyclePlayerShip(int delta)
        {
            if (PlayerShips.Count == 0) return;
            int curIdx = SelectedPlayerShip != null ? PlayerShips.IndexOf(SelectedPlayerShip) : 0;
            if (curIdx < 0) curIdx = 0;
            for (int step = 1; step <= PlayerShips.Count; step++)
            {
                int cand = ((curIdx + delta * step) % PlayerShips.Count + PlayerShips.Count) % PlayerShips.Count;
                if (PlayerShips[cand] != null && PlayerShips[cand].IsAlive)
                {
                    SelectPlayerShip(cand);
                    return;
                }
            }
        }

        public void SelectEnemyTarget(ShipController enemy)
        {
            if (enemy == null || !enemy.IsAlive) return;
            SelectedEnemyTarget = enemy;
            if (SelectedPlayerShip != null)
            {
                SelectedPlayerShip.CurrentOrder.targetShipId = enemy.Spec.shipId;
                SelectedPlayerShip.UpdateFireControlSolution(enemy.Spec.shipId, Rng);
            }
            if (CameraRig != null) CameraRig.AimTargetShip = enemy;
            NavalAudioManager.Instance?.PlayUiClick();
            OnStateChanged?.Invoke();
        }

        public ShipController FindShipById(string shipId)
        {
            foreach (var s in AllShips)
                if (s != null && s.Spec.shipId == shipId) return s;
            return null;
        }

        public ShipController GetFirstAlive(List<ShipController> list)
        {
            foreach (var s in list)
                if (s != null && s.IsAlive) return s;
            return null;
        }

        public void CycleTimeCompression()
        {
            TimeCompressionIndex = (TimeCompressionIndex + 1) % TimeScalePresets.Length;
            AddLog($"[时间倍速] 切换为 {CurrentTimeScaleLabel} 实时航行速率。");
            NavalAudioManager.Instance?.PlayUiClick();
            OnStateChanged?.Invoke();
        }

        /// <summary>
        /// Immediately fires main battery guns on the selected player ship (or specified ship) in real time.
        /// No turn stop or pause! Turrets enter individual reload countdowns immediately.
        /// </summary>
        public int FirePlayerShipMainGuns(ShipController ship = null)
        {
            if (CurrentPhase == TurnPhase.BattleEnded || Ballistics == null) return 0;
            ship = ship ?? SelectedPlayerShip;
            if (ship == null || !ship.IsAlive) return 0;

            var target = (ship == SelectedPlayerShip ? SelectedEnemyTarget : FindShipById(ship.CurrentOrder.targetShipId))
                ?? GetFirstAlive(AiShips);
            if (target == null) return 0;

            ship.CurrentOrder.targetShipId = target.Spec.shipId;
            Vector3 aimPt = ship.ComputeAimWorldPoint(target, out _);
            int readyTurrets = ship.GetReadyTurretCount(aimPt);
            if (readyTurrets <= 0)
            {
                if (ship == SelectedPlayerShip)
                {
                    float minRel = ship.GetMinReloadRemaining();
                    AddLog(minRel > 0.05f
                        ? $"{ship.Spec.displayNameCN} 主炮正在装填中（剩余 {minRel:0.0}s）..."
                        : $"{ship.Spec.displayNameCN} 当前无在射界内的可用主炮塔，请适当转向。");
                }
                return 0;
            }

            int fired = ExecuteSingleShipSalvo(ship, target, isSelectedPlayerDirectFire: ship == SelectedPlayerShip);
            OnStateChanged?.Invoke();
            return fired;
        }

        /// <summary>
        /// Two-stage independent Torpedo Tube control ([T] or MobileTorp):
        /// - 1st press: Arm & swing out torpedo tubes (ArmedAiming) + show live 3D ocean spread cone!
        /// - 2nd press: Immediately fire 533mm torpedo spread into the sea and start 45s reload!
        /// </summary>
        public string TriggerOrLaunchPlayerTorpedoes()
        {
            if (CurrentPhase == TurnPhase.BattleEnded) return "战斗已结束";
            var ship = SelectedPlayerShip;
            if (ship == null || !ship.IsAlive) return "无操控舰";

            if (ship.Spec.torpedoTubesPerBroadside <= 0 || ship.Spec.maxTorpedoSalvos <= 0)
            {
                AddLog($"{ship.Spec.displayNameCN} 未装备鱼雷发射管。");
                return "无鱼雷管";
            }
            if (ship.TorpedoSalvosRemaining <= 0)
            {
                AddLog($"{ship.Spec.displayNameCN} 鱼雷已全部打空。");
                return "鱼雷耗尽";
            }
            if (ship.TorpedoReloadSeconds > 0.05f)
            {
                AddLog($"{ship.Spec.displayNameCN} 鱼雷管正在再装填（剩余 {ship.TorpedoReloadSeconds:0}s）。");
                return "鱼雷装填中";
            }

            var target = SelectedEnemyTarget ?? GetFirstAlive(AiShips);
            if (ship.TorpedoState == TorpedoTubeState.Unarmed)
            {
                ship.TorpedoState = TorpedoTubeState.ArmedAiming;
                ship.CheckTorpedoLaunchReady(target, out float brg, out bool inArc, out bool inRange, out string reason);
                ship.CurrentOrder.torpedoAimBearingDeg = brg;
                string readyHint = (inArc && inRange)
                    ? "已在侧舷射界内，再按 [T] 立即发射！"
                    : $"当前状态：{reason}（转入侧舷后按 [T] 发射）";
                AddLog($"[鱼雷预装定] {ship.Spec.displayNameCN} 鱼雷发射管已旋出瞄准（方位 {Mathf.RoundToInt(brg):000}°）— {readyHint}");
                NavalAudioManager.Instance?.PlayUiClick();
                OnStateChanged?.Invoke();
                return "已装定";
            }

            if (ship.TorpedoState == TorpedoTubeState.ArmedAiming)
            {
                if (!ship.CheckTorpedoLaunchReady(target, out float brg, out bool inArc, out bool inRange, out string reason))
                {
                    AddLog($"{ship.Spec.displayNameCN} 鱼雷暂无法发射：{reason}（保持预装定状态）");
                    NavalAudioManager.Instance?.PlayUiClick();
                    return reason;
                }

                ship.CurrentOrder.torpedoAimBearingDeg = brg;
                LaunchShipTorpedoSpreadNow(ship, brg);
                NavalAudioManager.Instance?.PlayTurnBell();
                OnStateChanged?.Invoke();
                return "已发射";
            }

            return "装填中";
        }

        public void CancelPlayerTorpedoArming()
        {
            var ship = SelectedPlayerShip;
            if (ship != null && ship.TorpedoState == TorpedoTubeState.ArmedAiming)
            {
                ship.TorpedoState = TorpedoTubeState.Unarmed;
                AddLog($"[鱼雷取消] {ship.Spec.displayNameCN} 鱼雷发射管已收回待命。");
                NavalAudioManager.Instance?.PlayUiClick();
                OnStateChanged?.Invoke();
            }
        }

        public bool ActivatePlayerReconPlane()
        {
            if (CurrentPhase == TurnPhase.BattleEnded) return false;
            var ship = SelectedPlayerShip;
            if (ship == null || !ship.IsAlive) return false;
            if (ship.ReconPlanesRemaining <= 0)
            {
                AddLog($"{ship.Spec.displayNameCN} 无可用弹射水上侦察机。");
                return false;
            }
            ship.CurrentOrder.launchReconAuthorized = true;
            ExecuteTacticalUtilityOrders(ship, AiShips);
            NavalAudioManager.Instance?.PlayUiClick();
            OnStateChanged?.Invoke();
            return true;
        }

        public bool ActivatePlayerSmokeScreen()
        {
            if (CurrentPhase == TurnPhase.BattleEnded) return false;
            var ship = SelectedPlayerShip;
            if (ship == null || !ship.IsAlive) return false;
            if (ship.SmokeChargesRemaining <= 0)
            {
                AddLog($"{ship.Spec.displayNameCN} 无可用发烟幕装置。");
                return false;
            }
            ship.CurrentOrder.deploySmokeAuthorized = true;
            ExecuteTacticalUtilityOrders(ship, AiShips);
            NavalAudioManager.Instance?.PlayUiClick();
            OnStateChanged?.Invoke();
            return true;
        }

        public bool ActivatePlayerDamageControl()
        {
            if (CurrentPhase == TurnPhase.BattleEnded) return false;
            var ship = SelectedPlayerShip;
            if (ship == null || !ship.IsAlive || !ship.Damage.CanActivateDamageControl) return false;
            ship.Damage.ActivateDamageControl(ship.Turrets);
            ship.CurrentOrder.activateDamageControl = false;
            AddLog($"{ship.Spec.displayNameCN} 立即启动损管作业，扑灭火情并紧急抢修（冷却 50s）！");
            NavalAudioManager.Instance?.PlayUiClick();
            OnStateChanged?.Invoke();
            return true;
        }

        public bool FollowLatestPlayerShell()
        {
            if (CameraRig == null || CurrentPhase == TurnPhase.BattleEnded) return false;
            if (CameraRig.IsShellFollowMode)
            {
                CameraRig.CancelShellFollow();
                return true;
            }
            ActiveShell cand = (_lastPlayerTrackedShell != null && !_lastPlayerTrackedShell.Finished)
                ? _lastPlayerTrackedShell
                : null;
            if (cand == null && Ballistics != null && SelectedPlayerShip != null)
            {
                for (int i = Ballistics.ActiveShells.Count - 1; i >= 0; i--)
                {
                    var sh = Ballistics.ActiveShells[i];
                    if (!sh.Finished && sh.Shooter == SelectedPlayerShip) { cand = sh; break; }
                }
            }
            if (cand != null)
            {
                CameraRig.BeginShellFollow(cand, forceIgnoreSetting: true);
                return true;
            }
            AddLog("当前没有正在飞行的本舰主炮弹可追踪。");
            return false;
        }

        /// <summary>Legacy compatibility entry — in real-time combat, fires guns if authorized.</summary>
        public void ConfirmPlayerTurn()
        {
            if (CurrentPhase == TurnPhase.BattleEnded) return;
            if (SelectedPlayerShip != null && SelectedPlayerShip.CurrentOrder.fireAuthorized)
            {
                SelectedPlayerShip.CurrentOrder.fireAuthorized = false;
                FirePlayerShipMainGuns(SelectedPlayerShip);
            }
        }

        private void LaunchShipTorpedoSpreadNow(ShipController ship, float bearingDeg)
        {
            if (Ballistics == null || ship == null || !ship.IsAlive) return;
            if (ship.TorpedoSalvosRemaining <= 0 || ship.TorpedoReloadSeconds > 0.05f || ship.Spec.torpedoTubesPerBroadside <= 0)
                return;

            ship.TorpedoSalvosRemaining--;
            ship.TorpedoReloadSeconds = 150.0f;
            ship.TorpedoCooldownRounds = 10;
            ship.TorpedoState = TorpedoTubeState.Reloading;
            int count = Mathf.Clamp(ship.Spec.torpedoTubesPerBroadside, 2, 5);
            Ballistics.LaunchTorpedoSpread(ship, bearingDeg, count, ship.Spec.torpedoRangeMeters);
            string tag = ship.Spec.faction == PlayerFaction ? "[鱼雷齐射]" : "[敌方鱼雷警报]";
            AddLog($"{tag} {ship.Spec.displayNameCN} 沿方位 {Mathf.RoundToInt(bearingDeg):000}° 发射 {count} 枚533mm重型鱼雷扇面！");
        }

        private void ExecuteTacticalUtilityOrders(ShipController ship, List<ShipController> opposingFleet)
        {
            if (ship == null || !ship.IsAlive) return;

            if (ship.CurrentOrder.launchReconAuthorized)
            {
                ship.CurrentOrder.launchReconAuthorized = false;
                if (ship.ReconPlanesRemaining > 0)
                {
                    ship.ReconPlanesRemaining--;
                    var tgt = FindShipById(ship.CurrentOrder.targetShipId) ?? GetFirstAlive(opposingFleet);
                    if (tgt != null)
                    {
                        var plane = new ActiveReconPlane
                        {
                            OwnerFaction = ship.Spec.faction,
                            Launcher = ship,
                            TargetShip = tgt,
                            RemainingRounds = 4,
                            RemainingSeconds = 80f,
                            OrbitAngleDeg = Rng != null ? Rng.Range(0f, 360f) : 0f,
                            VisualGo = CreateReconPlaneVisual(tgt.Kinematics.Position + Vector3.up * 200f, ship.Spec.faction)
                        };
                        ActiveReconPlanes.Add(plane);

                        var friendlyFleet = ship.Spec.faction == PlayerFaction ? PlayerShips : AiShips;
                        foreach (var ally in friendlyFleet)
                            if (ally != null && ally.IsAlive) ally.ApplyReconSpottingBonus(tgt.Spec.shipId, Rng);

                        string prefix = ship.Spec.faction == PlayerFaction ? "[侦察机]" : "[敌方侦察机]";
                        AddLog($"{prefix} {ship.Spec.displayNameCN} 弹射水上侦察机抵近校射 {tgt.Spec.displayNameCN}（持续80秒，光学误差-65% & 散布-18%）！");
                    }
                }
            }

            if (ship.CurrentOrder.deploySmokeAuthorized)
            {
                ship.CurrentOrder.deploySmokeAuthorized = false;
                if (ship.SmokeChargesRemaining > 0)
                {
                    ship.SmokeChargesRemaining--;
                    Vector3 center = ship.Kinematics.Position - ship.transform.forward * 65f;
                    center.y = 0f;
                    var zone = new SmokeScreenZone
                    {
                        OwnerFaction = ship.Spec.faction,
                        Center = center,
                        RadiusMeters = 650f,
                        RemainingRounds = 2,
                        RemainingSeconds = 45f,
                        VisualGo = VfxManager != null ? VfxManager.SpawnSmokeScreenCloud(center, 650f) : null
                    };
                    ActiveSmokeZones.Add(zone);
                    string prefix = ship.Spec.faction == PlayerFaction ? "[烟幕掩护]" : "[敌方烟幕]";
                    AddLog($"{prefix} {ship.Spec.displayNameCN} 施放厚重发烟幕（半径650m，持续45秒，穿越烟幕敌火散布+48%）！");
                }
            }
        }

        public void TriggerPlayerRetreat()
        {
            if (CurrentPhase == TurnPhase.BattleEnded) return;
            CurrentPhase = TurnPhase.BattleEnded;
            WinnerFaction = EnemyFaction;
            VictoryReasonCN = "我方舰队选择脱离战场撤退。";
            AddLog(VictoryReasonCN);
            NavalAudioManager.Instance?.PlayBgm(NavalAudioManager.Instance.BgmDefeat, false);
            OnStateChanged?.Invoke();
        }

        private void Update()
        {
            UpdateReconPlanesVisual(Time.deltaTime);

            if (CurrentPhase == TurnPhase.BattleEnded || Time.timeScale < 0.01f)
                return;

            // Continuous real-time simulation clock (no turn freeze!)
            _simAccumulator += Time.deltaTime * CurrentSimRate;
            int safetySteps = 0;
            while (_simAccumulator >= FixedSimStep && safetySteps < 20)
            {
                _simAccumulator -= FixedSimStep;
                StepFixedSimulation(FixedSimStep);
                safetySteps++;
            }
        }

        private void UpdateReconPlanesVisual(float dt)
        {
            for (int i = ActiveReconPlanes.Count - 1; i >= 0; i--)
            {
                var p = ActiveReconPlanes[i];
                if (p.TargetShip == null || !p.TargetShip.IsAlive)
                {
                    var opp = p.OwnerFaction == PlayerFaction ? AiShips : PlayerShips;
                    p.TargetShip = GetFirstAlive(opp);
                }
                if (p.TargetShip == null || p.VisualGo == null) continue;

                p.OrbitAngleDeg = (p.OrbitAngleDeg + dt * 26f) % 360f;
                float rad = p.OrbitAngleDeg * Mathf.Deg2Rad;
                Vector3 center = p.TargetShip.Kinematics.Position;
                Vector3 pos = center + new Vector3(Mathf.Cos(rad) * 340f, 205f, Mathf.Sin(rad) * 340f);
                Vector3 tangent = new Vector3(-Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                p.VisualGo.transform.position = pos;
                p.VisualGo.transform.rotation = Quaternion.LookRotation(tangent, Vector3.up) * Quaternion.Euler(0f, 0f, -18f);
            }
        }

        /// <summary>
        /// Deterministic real-time fixed-step simulation tick — directly callable by headless tests!
        /// </summary>
        public void StepFixedSimulation(float dtSim)
        {
            if (CurrentPhase == TurnPhase.BattleEnded) return;

            PhaseSimElapsed += dtSim;
            TotalSimTime += dtSim;

            // 1. Step ALL ships continuously (kinematics, turret traverse, live gun & torpedo reload, DCP)
            foreach (var ship in AllShips)
            {
                if (ship == null) continue;
                ShipController tgt = FindShipById(ship.CurrentOrder.targetShipId);
                if (tgt == null || !tgt.IsAlive)
                    tgt = GetFirstAlive(ship.Spec.faction == PlayerFaction ? AiShips : PlayerShips);

                Vector3? aimPt = null;
                float elev = 2f;
                if (ship.IsAlive && tgt != null)
                {
                    aimPt = ship.ComputeAimWorldPoint(tgt, out var sol);
                    elev = sol.Valid ? sol.ElevationDeg : 6f;
                }
                ship.StepSimulation(dtSim, tgt, aimPt, elev);
            }

            // 2. Step all airborne shells & running torpedoes continuously
            if (Ballistics != null)
            {
                Ballistics.StepShells(dtSim, AllShips, Rng);
                Ballistics.StepTorpedoes(dtSim, AllShips, Rng);
            }

            // 3. Tick real-time Recon Plane & Smoke Screen durations
            TickTacticalEntitiesRealtime(dtSim);

            // 4. Keep SelectedPlayerShip & SelectedEnemyTarget valid if a ship sinks
            if (SelectedPlayerShip == null || !SelectedPlayerShip.IsAlive)
            {
                SelectedPlayerShip = GetFirstAlive(PlayerShips);
                if (SelectedPlayerShip != null && CameraRig != null)
                    CameraRig.FocusOnShip(SelectedPlayerShip, snap: false);
            }
            if (SelectedEnemyTarget == null || !SelectedEnemyTarget.IsAlive)
            {
                SelectedEnemyTarget = GetFirstAlive(AiShips);
                if (CameraRig != null) CameraRig.AimTargetShip = SelectedEnemyTarget;
            }

            // 5. Periodic real-time battle clock (every 20s increments CurrentRound for logs/limits)
            _roundClockTimer += dtSim;
            if (_roundClockTimer >= 20.0f)
            {
                _roundClockTimer -= 20.0f;
                CurrentRound++;
                foreach (var ps in PlayerShips)
                {
                    if (ps != null && ps.IsAlive && !string.IsNullOrEmpty(ps.CurrentOrder.targetShipId))
                        ps.UpdateFireControlSolution(ps.CurrentOrder.targetShipId, Rng);
                }
            }

            // 6. Periodic evasive-maneuver lock-breaking check (every 8s)
            _evasionBreakTimer += dtSim;
            if (_evasionBreakTimer >= 8.0f)
            {
                _evasionBreakTimer = 0f;
                foreach (var ship in AllShips)
                {
                    if (ship == null || !ship.IsAlive) continue;
                    float ev = ship.GetEffectiveEvasionFactor();
                    if (ev >= 0.50f)
                    {
                        foreach (var other in AllShips)
                        {
                            if (other != null && other.IsAlive && other.Spec.faction != ship.Spec.faction && other.TrackedTargetId == ship.Spec.shipId)
                                other.DegradeSolutionFromTargetManeuver(ev, Rng);
                        }
                    }
                }
            }

            // 7. Real-time AI Fleet & Friendly Escort Coordinator tick (every 2.2s)
            _aiDecisionTimer += dtSim;
            if (_aiDecisionTimer >= 2.2f)
            {
                _aiDecisionTimer = 0f;
                StepRealtimeEnemyAI();
                if (AutoFriendlyAssistFire)
                    StepRealtimeFriendlyEscorts();
            }

            // 8. Check victory / battle time limit
            if (CheckVictoryConditions())
            {
                OnStateChanged?.Invoke();
                return;
            }
            if (TotalSimTime >= MaxRounds * 25.0f)
            {
                ResolveByRoundLimit();
                OnStateChanged?.Invoke();
            }
        }

        private void StepRealtimeEnemyAI()
        {
            _ai.PlanFleetOrders(AiShips, PlayerShips, Rng, CurrentRound, HasActiveReconFor(EnemyFaction), Ballistics);
            foreach (var aiShip in AiShips)
            {
                if (aiShip == null || !aiShip.IsAlive) continue;
                if (aiShip.CurrentOrder.activateDamageControl && aiShip.Damage.CanActivateDamageControl)
                {
                    aiShip.Damage.ActivateDamageControl(aiShip.Turrets);
                    aiShip.CurrentOrder.activateDamageControl = false;
                    AddLog($"[敌情] {aiShip.Spec.displayNameCN} 启动损管抢修。");
                }
                ExecuteTacticalUtilityOrders(aiShip, PlayerShips);
                if (aiShip.CurrentOrder.fireAuthorized)
                {
                    aiShip.CurrentOrder.fireAuthorized = false;
                    var tgt = FindShipById(aiShip.CurrentOrder.targetShipId) ?? GetFirstAlive(PlayerShips);
                    if (tgt != null) ExecuteSingleShipSalvo(aiShip, tgt, isSelectedPlayerDirectFire: false);
                }
                if (aiShip.CurrentOrder.launchTorpedoAuthorized)
                {
                    aiShip.CurrentOrder.launchTorpedoAuthorized = false;
                    LaunchShipTorpedoSpreadNow(aiShip, aiShip.CurrentOrder.torpedoAimBearingDeg);
                }
            }
        }

        private void StepRealtimeFriendlyEscorts()
        {
            if (PlayerShips.Count <= 1) return;
            foreach (var escort in PlayerShips)
            {
                if (escort == null || !escort.IsAlive || escort == SelectedPlayerShip) continue;
                escort.CurrentOrder.manuallyAimedOrFiredThisTurn = false;
                escort.CurrentOrder.manuallySteeredThisTurn = false;
                _ai.PlanFriendlyEscortAssist(escort, SelectedPlayerShip, SelectedEnemyTarget, PlayerShips, AiShips, Rng, Ballistics);

                if (escort.CurrentOrder.activateDamageControl && escort.Damage.CanActivateDamageControl)
                {
                    escort.Damage.ActivateDamageControl(escort.Turrets);
                    escort.CurrentOrder.activateDamageControl = false;
                    AddLog($"[友舰损管] {escort.Spec.displayNameCN} 启动损管抢修。");
                }
                if (escort.CurrentOrder.fireAuthorized)
                {
                    escort.CurrentOrder.fireAuthorized = false;
                    var tgt = FindShipById(escort.CurrentOrder.targetShipId) ?? GetFirstAlive(AiShips);
                    if (tgt != null) ExecuteSingleShipSalvo(escort, tgt, isSelectedPlayerDirectFire: false);
                }
                if (escort.CurrentOrder.launchTorpedoAuthorized)
                {
                    escort.CurrentOrder.launchTorpedoAuthorized = false;
                    LaunchShipTorpedoSpreadNow(escort, escort.CurrentOrder.torpedoAimBearingDeg);
                }
            }
        }

        private int ExecuteSingleShipSalvo(ShipController ship, ShipController target, bool isSelectedPlayerDirectFire)
        {
            if (Ballistics == null || ship == null || target == null || !ship.IsAlive || !target.IsAlive) return 0;

            Vector3 aimPt = ship.ComputeAimWorldPoint(target, out _);
            int fired = Ballistics.FireSalvo(ship, target, aimPt, CurrentRound, Rng, out var muzzles, out var centerShell);
            if (fired <= 0) return 0;

            if (!_hasEnteredCombatIntense)
            {
                _hasEnteredCombatIntense = true;
                var audio = NavalAudioManager.Instance;
                if (audio != null) audio.PlayBgm(audio.BgmBattleIntense, true);
            }

            Vector3 fireDir = (aimPt - ship.transform.position).normalized;
            if (VfxManager != null)
            {
                foreach (var m in muzzles)
                    VfxManager.SpawnMuzzleBlast(m, fireDir, ship.Spec.caliberMm);
            }

            bool isPlayerShip = ship.Spec.faction == PlayerFaction;
            NavalAudioManager.Instance?.PlayCannonSalvo(ship.Spec.caliberMm, !isPlayerShip);
            if (isSelectedPlayerDirectFire)
            {
                CameraRig?.TriggerSalvoShake(ship.Spec.caliberMm >= 340f ? 2.2f : 1.1f);
                NavalAudioManager.Instance?.PlayVoiceEvent("SalvoFire", PlayerFaction, $"{ship.Spec.displayNameCN}：主炮齐射！开火！", priority: 2, cooldownSeconds: 4f);
                _lastPlayerTrackedShell = centerShell;

                // Strictly lock shell-follow camera ONLY to SelectedPlayerShip's exact salvo & target!
                if (centerShell != null && CameraRig != null && ship.Spec.reloadSeconds >= 10f)
                {
                    CameraRig.BeginShellFollow(centerShell);
                }
            }
            AddLog($"{ship.Spec.displayNameCN} 向 {target.Spec.displayNameCN} 发射 {fired} 发 {(ship.CurrentOrder.ammoType == AmmoType.AP ? "AP穿甲弹" : "HE高爆弹")}！");
            return fired;
        }

        private void TickTacticalEntitiesRealtime(float dtSim)
        {
            for (int i = ActiveReconPlanes.Count - 1; i >= 0; i--)
            {
                ActiveReconPlanes[i].RemainingSeconds -= dtSim;
                ActiveReconPlanes[i].RemainingRounds = Mathf.CeilToInt(ActiveReconPlanes[i].RemainingSeconds / 20f);
                if (ActiveReconPlanes[i].RemainingSeconds <= 0f)
                {
                    if (ActiveReconPlanes[i].VisualGo != null) Destroy(ActiveReconPlanes[i].VisualGo);
                    ActiveReconPlanes.RemoveAt(i);
                }
            }
            for (int i = ActiveSmokeZones.Count - 1; i >= 0; i--)
            {
                ActiveSmokeZones[i].RemainingSeconds -= dtSim;
                ActiveSmokeZones[i].RemainingRounds = Mathf.CeilToInt(ActiveSmokeZones[i].RemainingSeconds / 20f);
                if (ActiveSmokeZones[i].RemainingSeconds <= 0f)
                {
                    if (ActiveSmokeZones[i].VisualGo != null) Destroy(ActiveSmokeZones[i].VisualGo);
                    ActiveSmokeZones.RemoveAt(i);
                }
            }
        }

        private void HandleTorpedoImpact(ActiveTorpedo torp, ShipController hitShip, Vector3 pos, ImpactOutcome outcome)
        {
            if (hitShip == null) return;
            VfxManager?.SpawnTorpedoHitWaterColumn(pos);
            CameraRig?.TriggerSalvoShake(3.2f);
            NavalAudioManager.Instance?.PlayHitSfx(HitResultType.CitadelPenetration);
            AddLog(outcome.LogTextCN);

            bool hitPlayer = hitShip.Spec.faction == PlayerFaction;
            if (hitPlayer)
            {
                NavalAudioManager.Instance?.PlayDamageAlarm();
                NavalAudioManager.Instance?.PlayVoiceEvent("Flooding", PlayerFaction, $"紧急警报：{hitShip.Spec.displayNameCN} 遭鱼雷命中水线，大量进水！", priority: 4);
            }
            else if (hitShip.Damage.IsSunk)
            {
                NavalAudioManager.Instance?.PlayVoiceEvent("EnemySunk", PlayerFaction, $"战果确认：鱼雷重创并击沉 {hitShip.Spec.displayNameCN}！", priority: 4, cooldownSeconds: 2f);
            }
            else
            {
                NavalAudioManager.Instance?.PlayVoiceEvent("TargetHit", PlayerFaction, $"战报：鱼雷命中 {hitShip.Spec.displayNameCN} 水线装甲！", priority: 3, cooldownSeconds: 4f);
            }
        }

        public bool IsLineScreenedBySmoke(Vector3 a, Vector3 b)
        {
            if (ActiveSmokeZones.Count == 0) return false;
            Vector2 p0 = new Vector2(a.x, a.z);
            Vector2 p1 = new Vector2(b.x, b.z);
            Vector2 seg = p1 - p0;
            float segLenSq = seg.sqrMagnitude;
            if (segLenSq < 1f) return false;

            foreach (var z in ActiveSmokeZones)
            {
                Vector2 c = new Vector2(z.Center.x, z.Center.z);
                float t = Mathf.Clamp01(Vector2.Dot(c - p0, seg) / segLenSq);
                Vector2 closest = p0 + seg * t;
                if (Vector2.Distance(closest, c) <= z.RadiusMeters) return true;
            }
            return false;
        }

        public bool IsTargetAerialSpottedFor(Faction shooterFaction, ShipController target)
        {
            if (target == null) return false;
            foreach (var p in ActiveReconPlanes)
            {
                if (p.OwnerFaction == shooterFaction && p.RemainingRounds > 0 &&
                    (p.TargetShip == target || (p.TargetShip != null && Vector3.Distance(p.TargetShip.Kinematics.Position, target.Kinematics.Position) < 3500f)))
                    return true;
            }
            return false;
        }

        public bool HasActiveReconFor(Faction faction)
        {
            foreach (var p in ActiveReconPlanes)
                if (p.OwnerFaction == faction && p.RemainingRounds > 0) return true;
            return false;
        }

        private void TickTacticalEntitiesNewRound()
        {
            for (int i = ActiveReconPlanes.Count - 1; i >= 0; i--)
            {
                ActiveReconPlanes[i].RemainingRounds--;
                if (ActiveReconPlanes[i].RemainingRounds <= 0)
                {
                    if (ActiveReconPlanes[i].VisualGo != null) Destroy(ActiveReconPlanes[i].VisualGo);
                    ActiveReconPlanes.RemoveAt(i);
                }
            }
            for (int i = ActiveSmokeZones.Count - 1; i >= 0; i--)
            {
                ActiveSmokeZones[i].RemainingRounds--;
                if (ActiveSmokeZones[i].RemainingRounds <= 0)
                {
                    if (ActiveSmokeZones[i].VisualGo != null) Destroy(ActiveSmokeZones[i].VisualGo);
                    ActiveSmokeZones.RemoveAt(i);
                }
            }
        }

        private void ClearTacticalEntities()
        {
            foreach (var p in ActiveReconPlanes)
                if (p.VisualGo != null) Destroy(p.VisualGo);
            ActiveReconPlanes.Clear();
            foreach (var z in ActiveSmokeZones)
                if (z.VisualGo != null) Destroy(z.VisualGo);
            ActiveSmokeZones.Clear();
        }

        private GameObject CreateReconPlaneVisual(Vector3 pos, Faction owner)
        {
            var root = new GameObject("ReconFloatplane");
            root.transform.position = pos;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(sh);
            mat.color = owner == PlayerFaction ? new Color(0.76f, 0.90f, 1f) : new Color(1f, 0.72f, 0.56f);

            var fuselage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(fuselage.GetComponent<Collider>());
            fuselage.transform.SetParent(root.transform, false);
            fuselage.transform.localScale = new Vector3(4.2f, 3.2f, 22f);
            fuselage.GetComponent<MeshRenderer>().sharedMaterial = mat;

            var wing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(wing.GetComponent<Collider>());
            wing.transform.SetParent(root.transform, false);
            wing.transform.localPosition = new Vector3(0f, 1.2f, 2f);
            wing.transform.localScale = new Vector3(28f, 0.9f, 5.5f);
            wing.GetComponent<MeshRenderer>().sharedMaterial = mat;

            var tail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(tail.GetComponent<Collider>());
            tail.transform.SetParent(root.transform, false);
            tail.transform.localPosition = new Vector3(0f, 2.2f, -9.5f);
            tail.transform.localScale = new Vector3(9.5f, 3.6f, 2.2f);
            tail.GetComponent<MeshRenderer>().sharedMaterial = mat;

            return root;
        }

        private void HandleShellImpact(ActiveShell shell, ShipController hitShip, Vector3 pos, ImpactOutcome? outcome)
        {
            if (hitShip == null)
            {
                VfxManager?.SpawnWaterSplash(pos, shell.Shooter.Spec.caliberMm);
                NavalAudioManager.Instance?.PlayHitSfx(HitResultType.WaterSplash);
                return;
            }

            var res = outcome.Value;
            if (res.CausedMagazineDetonation)
            {
                VfxManager?.SpawnMagazineDetonation(pos);
                CameraRig?.TriggerSalvoShake(3.8f);
            }
            else
            {
                VfxManager?.SpawnShipHitExplosion(pos, res.ResultType);
            }
            NavalAudioManager.Instance?.PlayHitSfx(res.ResultType);
            AddLog(res.LogTextCN);

            bool hitPlayer = hitShip.Spec.faction == PlayerFaction;
            if (hitPlayer)
            {
                if (res.StartedFire)
                {
                    NavalAudioManager.Instance?.PlayDamageAlarm();
                    NavalAudioManager.Instance?.PlayVoiceEvent("FireAboard", PlayerFaction, $"警报：{hitShip.Spec.displayNameCN} 甲板起火！", priority: 3);
                }
                else if (res.CausedFlooding)
                {
                    NavalAudioManager.Instance?.PlayDamageAlarm();
                    NavalAudioManager.Instance?.PlayVoiceEvent("Flooding", PlayerFaction, $"警报：{hitShip.Spec.displayNameCN} 水线破损进水！", priority: 3);
                }
            }
            else
            {
                if (res.CausedMagazineDetonation)
                {
                    NavalAudioManager.Instance?.PlayVoiceEvent("EnemySunk", PlayerFaction, $"震撼战果：{hitShip.Spec.displayNameCN} 弹药库发生剧烈殉爆，舰体折断沉没！", priority: 5, cooldownSeconds: 2f);
                }
                else if (hitShip.Damage.IsSunk)
                {
                    NavalAudioManager.Instance?.PlayVoiceEvent("EnemySunk", PlayerFaction, $"战果确认：{hitShip.Spec.displayNameCN} 丧失战斗力，正在下沉！", priority: 4, cooldownSeconds: 3f);
                }
                else if (res.ResultType == HitResultType.CitadelPenetration || res.ResultType == HitResultType.Penetration)
                {
                    NavalAudioManager.Instance?.PlayVoiceEvent("TargetHit", PlayerFaction, $"观测报告：命中 {hitShip.Spec.displayNameCN}！", priority: 2, cooldownSeconds: 5f);
                }
            }
        }

        private void HandleSalvoComplete(SalvoFeedback fb, ShipController shooter)
        {
            AddLog(fb.summaryCN);
            if (shooter.Spec.faction == PlayerFaction && fb.isStraddle && fb.hits == 0)
            {
                NavalAudioManager.Instance?.PlayVoiceEvent("Straddle", PlayerFaction, "观测哨：形成跨射！保持测距参数！", priority: 2, cooldownSeconds: 6f);
            }
        }

        private bool CheckVictoryConditions()
        {
            bool anyPlayerAlive = GetFirstAlive(PlayerShips) != null;
            bool anyAiAlive = GetFirstAlive(AiShips) != null;

            if (!anyAiAlive)
            {
                CurrentPhase = TurnPhase.BattleEnded;
                WinnerFaction = PlayerFaction;
                string battleTitle = ActiveScenario != null ? ActiveScenario.shortNameCN : "大西洋海战";
                VictoryReasonCN = $"敌方舰队全部丧失战斗力或沉没 — 我方赢得{battleTitle}大捷！";
                AddLog(VictoryReasonCN);
                NavalAudioManager.Instance?.PlayBgm(NavalAudioManager.Instance.BgmVictory, false);
                return true;
            }
            if (!anyPlayerAlive)
            {
                CurrentPhase = TurnPhase.BattleEnded;
                WinnerFaction = EnemyFaction;
                VictoryReasonCN = "我方舰队全部丧失战斗力 — 战斗失利。";
                AddLog(VictoryReasonCN);
                NavalAudioManager.Instance?.PlayBgm(NavalAudioManager.Instance.BgmDefeat, false);
                return true;
            }
            return false;
        }

        private void ResolveByRoundLimit()
        {
            CurrentPhase = TurnPhase.BattleEnded;
            float playerHp = 0f, aiHp = 0f;
            foreach (var s in PlayerShips) playerHp += s.Damage.HullPercent;
            foreach (var s in AiShips) aiHp += s.Damage.HullPercent;

            if (playerHp >= aiHp)
            {
                WinnerFaction = PlayerFaction;
                VictoryReasonCN = $"达到 {MaxRounds} 回合上限，我方舰队战力保存更优，判定战术胜利！";
                NavalAudioManager.Instance?.PlayBgm(NavalAudioManager.Instance.BgmVictory, false);
            }
            else
            {
                WinnerFaction = EnemyFaction;
                VictoryReasonCN = $"达到 {MaxRounds} 回合上限，敌方舰队战力占优，我方被迫脱离接触。";
                NavalAudioManager.Instance?.PlayBgm(NavalAudioManager.Instance.BgmDefeat, false);
            }
            AddLog(VictoryReasonCN);
        }

        public void AddLog(string msg)
        {
            BattleLog.Add($"[R{CurrentRound}] {msg}");
            if (BattleLog.Count > 60) BattleLog.RemoveAt(0);
        }
    }
}
