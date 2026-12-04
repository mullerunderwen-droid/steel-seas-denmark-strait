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
            public float OrbitAngleDeg;
            public GameObject VisualGo;
        }

        public class SmokeScreenZone
        {
            public Faction OwnerFaction;
            public Vector3 Center;
            public float RadiusMeters;
            public int RemainingRounds;
            public GameObject VisualGo;
        }

        public readonly List<ActiveReconPlane> ActiveReconPlanes = new List<ActiveReconPlane>();
        public readonly List<SmokeScreenZone> ActiveSmokeZones = new List<SmokeScreenZone>();

        public ShipController SelectedPlayerShip { get; private set; }
        public ShipController SelectedEnemyTarget { get; private set; }

        public DeterministicRng Rng { get; private set; }
        private readonly TacticalAIController _ai = new TacticalAIController();

        private float _simAccumulator;
        private bool _salvoFiredThisPhase;
        private bool _torpedoesFiredThisPhase;
        private bool _anySalvoLaunchedThisPhase;
        private float _postSplashSimTimer;
        private bool _isPlayerPlayback;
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
            CurrentPhase = TurnPhase.PlayerPlanning;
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

        /// <summary>
        /// Commits all player ship orders and begins the 20s synchronized playback phase.
        /// When AutoFriendlyAssistFire is enabled, non-selected friendly escorts automatically
        /// calibrate and open coordinated fire instead of remaining idle.
        /// </summary>
        public void ConfirmPlayerTurn()
        {
            if (CurrentPhase != TurnPhase.PlayerPlanning) return;

            if (AutoFriendlyAssistFire)
                CoordinateFriendlyEscorts();

            foreach (var s in PlayerShips)
            {
                if (!s.IsAlive) continue;
                if (s.CurrentOrder.activateDamageControl && s.Damage.CanActivateDamageControl)
                {
                    s.Damage.ActivateDamageControl(s.Turrets);
                    s.CurrentOrder.activateDamageControl = false;
                    AddLog($"{s.Spec.displayNameCN} 启动损管作业，扑灭火情并紧急抢修！");
                }
                ExecuteTacticalUtilityOrders(s, AiShips);
            }

            NavalAudioManager.Instance?.PlayTurnBell();
            StartPlaybackPhase(isPlayerTurn: true);
        }

        private void CoordinateFriendlyEscorts()
        {
            if (PlayerShips.Count <= 1) return;
            var assistNotes = new List<string>();
            foreach (var escort in PlayerShips)
            {
                if (escort == null || !escort.IsAlive || escort == SelectedPlayerShip) continue;
                string note = _ai.PlanFriendlyEscortAssist(escort, SelectedPlayerShip, SelectedEnemyTarget, PlayerShips, AiShips, Rng);
                if (!string.IsNullOrEmpty(note)) assistNotes.Add(note);
            }
            if (assistNotes.Count > 0)
            {
                AddLog($"[友舰协同] {string.Join("；", assistNotes)}");
            }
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
                            OrbitAngleDeg = Rng != null ? Rng.Range(0f, 360f) : 0f,
                            VisualGo = CreateReconPlaneVisual(tgt.Kinematics.Position + Vector3.up * 200f, ship.Spec.faction)
                        };
                        ActiveReconPlanes.Add(plane);

                        // Immediately grant aerial spotting bonus to all friendly ships!
                        var friendlyFleet = ship.Spec.faction == PlayerFaction ? PlayerShips : AiShips;
                        foreach (var ally in friendlyFleet)
                            if (ally != null && ally.IsAlive) ally.ApplyReconSpottingBonus(tgt.Spec.shipId, Rng);

                        string prefix = ship.Spec.faction == PlayerFaction ? "[侦察机]" : "[敌方侦察机]";
                        AddLog($"{prefix} {ship.Spec.displayNameCN} 弹射水上侦察机抵近校射 {tgt.Spec.displayNameCN}（持续4轮，光学误差-65% & 散布-18%）！");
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
                        VisualGo = VfxManager != null ? VfxManager.SpawnSmokeScreenCloud(center, 650f) : null
                    };
                    ActiveSmokeZones.Add(zone);
                    string prefix = ship.Spec.faction == PlayerFaction ? "[烟幕掩护]" : "[敌方烟幕]";
                    AddLog($"{prefix} {ship.Spec.displayNameCN} 施放厚重发烟幕（半径650m，持续2轮，穿越烟幕敌火散布+48%）！");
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

        private void StartPlaybackPhase(bool isPlayerTurn)
        {
            _isPlayerPlayback = isPlayerTurn;
            CurrentPhase = isPlayerTurn ? TurnPhase.PlayerActionPlayback : TurnPhase.AIActionPlayback;
            PhaseSimElapsed = 0f;
            _simAccumulator = 0f;
            _salvoFiredThisPhase = false;
            _torpedoesFiredThisPhase = false;
            _anySalvoLaunchedThisPhase = false;
            _postSplashSimTimer = 0f;
            foreach (var s in AllShips)
                if (s != null && s.IsAlive) s.SnapshotPhaseStartKinematics();
            OnStateChanged?.Invoke();
        }

        private void Update()
        {
            UpdateReconPlanesVisual(Time.deltaTime);

            if (CurrentPhase != TurnPhase.PlayerActionPlayback && CurrentPhase != TurnPhase.AIActionPlayback)
                return;

            // Advance unified simulation clock at PlaybackTimeScale
            _simAccumulator += Time.deltaTime * PlaybackTimeScale;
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
        /// Deterministic fixed-step simulation tick — also directly callable by headless automated tests!
        /// </summary>
        public void StepFixedSimulation(float dtSim)
        {
            PhaseSimElapsed += dtSim;
            TotalSimTime += dtSim;

            // 1. Step ALL ships simultaneously (both factions move on committed/retained orders!)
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

            // 2. Execute authorized main battery salvos at sim t = 1.5s into the acting side's playback
            if (!_salvoFiredThisPhase && PhaseSimElapsed >= 1.5f)
            {
                _salvoFiredThisPhase = true;
                ExecuteAuthorizedSalvos(_isPlayerPlayback ? PlayerShips : AiShips);
            }

            // 2b. Execute authorized torpedo spreads at sim t = 2.0s
            if (!_torpedoesFiredThisPhase && PhaseSimElapsed >= 2.0f)
            {
                _torpedoesFiredThisPhase = true;
                ExecuteAuthorizedTorpedoes(_isPlayerPlayback ? PlayerShips : AiShips);
            }

            // 3. Step all airborne shells & running torpedoes on the exact same dtSim clock
            if (Ballistics != null)
            {
                Ballistics.StepShells(dtSim, AllShips, Rng);
                Ballistics.StepTorpedoes(dtSim, AllShips, Rng);
            }

            // 4. End playback once 20s sim slice elapsed AND all airborne shells have landed
            //    PLUS brief impact-observation linger when player salvo just splashed!
            bool timeDone = PhaseSimElapsed >= TurnSimDuration;
            bool shellsDone = Ballistics == null || !Ballistics.HasAirborneShells;
            bool extLimit = PhaseSimElapsed >= (TurnSimDuration + MaxBallisticExtension);

            if (_anySalvoLaunchedThisPhase && shellsDone)
            {
                _postSplashSimTimer += dtSim;
            }
            bool lingerDone = !_isPlayerPlayback || !_anySalvoLaunchedThisPhase || _postSplashSimTimer >= 4.0f;

            if (timeDone && ((shellsDone && lingerDone) || extLimit))
            {
                FinishPlaybackPhase();
            }
        }

        private void ExecuteAuthorizedSalvos(List<ShipController> actingShips)
        {
            ActiveShell followCandidate = null;

            foreach (var ship in actingShips)
            {
                if (ship == null || !ship.IsAlive || !ship.CurrentOrder.fireAuthorized) continue;
                ship.CurrentOrder.fireAuthorized = false; // Consume fire authorization

                var target = FindShipById(ship.CurrentOrder.targetShipId)
                    ?? GetFirstAlive(ship.Spec.faction == PlayerFaction ? AiShips : PlayerShips);
                if (target == null) continue;

                Vector3 aimPt = ship.ComputeAimWorldPoint(target, out _);
                int fired = Ballistics.FireSalvo(ship, target, aimPt, CurrentRound, Rng, out var muzzles);
                if (fired > 0)
                {
                    _anySalvoLaunchedThisPhase = true;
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
                    if (isPlayerShip && ship == SelectedPlayerShip)
                    {
                        CameraRig?.TriggerSalvoShake(ship.Spec.caliberMm >= 340f ? 2.2f : 1.1f);
                        NavalAudioManager.Instance?.PlayVoiceEvent("SalvoFire", PlayerFaction, $"{ship.Spec.displayNameCN}：全主炮齐射！开火！", priority: 2, cooldownSeconds: 4f);
                    }
                    AddLog($"{ship.Spec.displayNameCN} 向 {target.Spec.displayNameCN} 发射 {fired} 发 {(ship.CurrentOrder.ammoType == AmmoType.AP ? "AP穿甲弹" : "HE高爆弹")}！");
                }
            }

            if (Ballistics != null)
            {
                followCandidate = Ballistics.GetPrimaryTrackedShell(_isPlayerPlayback ? PlayerFaction : EnemyFaction);
                if (followCandidate != null && _isPlayerPlayback && CameraRig != null)
                {
                    CameraRig.BeginShellFollow(followCandidate);
                }
            }
        }

        private void ExecuteAuthorizedTorpedoes(List<ShipController> actingShips)
        {
            if (Ballistics == null) return;
            foreach (var ship in actingShips)
            {
                if (ship == null || !ship.IsAlive || !ship.CurrentOrder.launchTorpedoAuthorized) continue;
                ship.CurrentOrder.launchTorpedoAuthorized = false;
                if (ship.TorpedoSalvosRemaining <= 0 || ship.TorpedoCooldownRounds > 0 || ship.Spec.torpedoTubesPerBroadside <= 0)
                    continue;

                ship.TorpedoSalvosRemaining--;
                ship.TorpedoCooldownRounds = 3;
                int count = Mathf.Clamp(ship.Spec.torpedoTubesPerBroadside, 2, 5);
                Ballistics.LaunchTorpedoSpread(ship, ship.CurrentOrder.torpedoAimBearingDeg, count, ship.Spec.torpedoRangeMeters);
                string tag = ship.Spec.faction == PlayerFaction ? "[鱼雷齐射]" : "[敌方鱼雷警报]";
                AddLog($"{tag} {ship.Spec.displayNameCN} 沿方位 {Mathf.RoundToInt(ship.CurrentOrder.torpedoAimBearingDeg):000}° 发射 {count} 枚533mm重型鱼雷扇面！");
            }
        }

        private void FinishPlaybackPhase()
        {
            CameraRig?.CancelShellFollow();

            // Evaluate evasive maneuvers (sharp throttle/heading changes degrade enemy optical tracking lock!)
            foreach (var ship in AllShips)
            {
                if (ship == null || !ship.IsAlive) continue;
                float evScore = ship.EvaluatePhaseManeuverScore();
                if (evScore >= 0.35f)
                {
                    foreach (var other in AllShips)
                    {
                        if (other != null && other.IsAlive && other.Spec.faction != ship.Spec.faction && other.TrackedTargetId == ship.Spec.shipId)
                        {
                            other.DegradeSolutionFromTargetManeuver(evScore, Rng);
                        }
                    }
                    if (ship.Spec.faction == PlayerFaction && evScore >= 0.58f)
                    {
                        AddLog($"[规避生效] {ship.Spec.displayNameCN} 剧烈转向机动，成功扰乱敌舰光学测距与跨射锁定！");
                    }
                }
            }

            if (CheckVictoryConditions())
            {
                OnStateChanged?.Invoke();
                return;
            }

            if (_isPlayerPlayback)
            {
                // Transition to AI planning & immediate AI playback
                CurrentPhase = TurnPhase.AIPlanning;
                string aiPlan = _ai.PlanFleetOrders(AiShips, PlayerShips, Rng, CurrentRound, HasActiveReconFor(EnemyFaction));
                foreach (var aiShip in AiShips)
                {
                    if (!aiShip.IsAlive) continue;
                    if (aiShip.CurrentOrder.activateDamageControl && aiShip.Damage.CanActivateDamageControl)
                    {
                        aiShip.Damage.ActivateDamageControl(aiShip.Turrets);
                        aiShip.CurrentOrder.activateDamageControl = false;
                        AddLog($"[敌情] {aiShip.Spec.displayNameCN} 启动损管抢修。");
                    }
                    ExecuteTacticalUtilityOrders(aiShip, PlayerShips);
                }
                AddLog($"[敌方行动] {aiPlan}");
                StartPlaybackPhase(isPlayerTurn: false);
            }
            else
            {
                // Completed full round (Player + AI)
                CurrentRound++;
                foreach (var s in AllShips)
                {
                    if (s != null && s.IsAlive)
                    {
                        s.Damage.OnNewFullRound();
                        s.OnNewFullRoundTacticalCooldowns();
                    }
                }
                TickTacticalEntitiesNewRound();

                if (CurrentRound > MaxRounds)
                {
                    ResolveByRoundLimit();
                    OnStateChanged?.Invoke();
                    return;
                }

                // Ensure selected player ship & enemy target are still alive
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

                // Update player ships' optical fire-control tracking & reset per-turn manual overrides
                foreach (var ps in PlayerShips)
                {
                    if (ps == null || !ps.IsAlive) continue;
                    ps.CurrentOrder.manuallyAimedOrFiredThisTurn = false;
                    ps.CurrentOrder.manuallySteeredThisTurn = false;
                    if (!string.IsNullOrEmpty(ps.CurrentOrder.targetShipId))
                        ps.UpdateFireControlSolution(ps.CurrentOrder.targetShipId, Rng);
                }

                CurrentPhase = TurnPhase.PlayerPlanning;
                AddLog($"--- 第 {CurrentRound} 战斗轮：我方行动阶段 ---");
                if (SelectedPlayerShip != null && SelectedPlayerShip.GetReadyTurretCount() > 0)
                {
                    NavalAudioManager.Instance?.PlayVoiceEvent("GunsReady", PlayerFaction, "炮术长：主炮装填完毕，请下达射击指令。", priority: 1, cooldownSeconds: 18f);
                }
                OnStateChanged?.Invoke();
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
