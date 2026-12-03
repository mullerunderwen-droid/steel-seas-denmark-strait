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

        public ShipController SelectedPlayerShip { get; private set; }
        public ShipController SelectedEnemyTarget { get; private set; }

        public DeterministicRng Rng { get; private set; }
        private readonly TacticalAIController _ai = new TacticalAIController();

        private float _simAccumulator;
        private bool _salvoFiredThisPhase;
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

            _ai.RangeNoiseMultiplier = ActiveScenario.aiRangeNoiseMult;
            _ai.BracketFactor = ActiveScenario.aiBracketFactor;

            foreach (var s in ships)
            {
                AllShips.Add(s);
                if (s.Spec.faction == playerFaction)
                {
                    s.OpticalErrorMultiplier = ActiveScenario.playerOpticalErrorMult;
                    PlayerShips.Add(s);
                }
                else
                {
                    s.OpticalErrorMultiplier = ActiveScenario.aiOpticalErrorMult;
                    AiShips.Add(s);
                    EnemyFaction = s.Spec.faction;
                }
            }

            if (Ballistics != null)
            {
                Ballistics.OnShellImpact -= HandleShellImpact;
                Ballistics.OnSalvoComplete -= HandleSalvoComplete;
                Ballistics.OnShellImpact += HandleShellImpact;
                Ballistics.OnSalvoComplete += HandleSalvoComplete;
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
        /// </summary>
        public void ConfirmPlayerTurn()
        {
            if (CurrentPhase != TurnPhase.PlayerPlanning) return;

            foreach (var s in PlayerShips)
            {
                if (!s.IsAlive) continue;
                if (s.CurrentOrder.activateDamageControl && s.Damage.CanActivateDamageControl)
                {
                    s.Damage.ActivateDamageControl(s.Turrets);
                    s.CurrentOrder.activateDamageControl = false;
                    AddLog($"{s.Spec.displayNameCN} 启动损管作业，扑灭火情并紧急抢修！");
                }
            }

            NavalAudioManager.Instance?.PlayTurnBell();
            StartPlaybackPhase(isPlayerTurn: true);
        }

        public void TriggerPlayerRetreat()
        {
            if (CurrentPhase == TurnPhase.BattleEnded) return;
            CurrentPhase = TurnPhase.BattleEnded;
            WinnerFaction = PlayerFaction == Faction.German ? Faction.British : Faction.German;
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
            _anySalvoLaunchedThisPhase = false;
            _postSplashSimTimer = 0f;
            foreach (var s in AllShips)
                if (s != null && s.IsAlive) s.SnapshotPhaseStartKinematics();
            OnStateChanged?.Invoke();
        }

        private void Update()
        {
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

            // 3. Step all airborne shells on the exact same dtSim clock
            if (Ballistics != null)
            {
                Ballistics.StepShells(dtSim, AllShips, Rng);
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
                    if (isPlayerShip)
                    {
                        CameraRig?.TriggerSalvoShake(ship.Spec.caliberMm >= 340f ? 2.2f : 1.1f);
                        NavalAudioManager.Instance?.PlayVoiceEvent("SalvoFire", PlayerFaction, $"{ship.Spec.displayNameCN}：全主炮齐射！开火！", priority: 2, cooldownSeconds: 4f);
                    }
                    AddLog($"{ship.Spec.displayNameCN} 向 {target.Spec.displayNameCN} 发射 {fired} 发 {(ship.CurrentOrder.ammoType == AmmoType.AP ? "AP穿甲弹" : "HE高爆弹")}！");
                }
            }

            if (Ballistics != null)
            {
                followCandidate = Ballistics.GetPrimaryTrackedShell(_isPlayerPlayback ? PlayerFaction : (PlayerFaction == Faction.German ? Faction.British : Faction.German));
                if (followCandidate != null && _isPlayerPlayback && CameraRig != null)
                {
                    CameraRig.BeginShellFollow(followCandidate);
                }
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
                if (evScore >= 0.42f)
                {
                    foreach (var other in AllShips)
                    {
                        if (other != null && other.IsAlive && other.Spec.faction != ship.Spec.faction && other.TrackedTargetId == ship.Spec.shipId)
                        {
                            other.DegradeSolutionFromTargetManeuver(evScore);
                        }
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
                string aiPlan = _ai.PlanFleetOrders(AiShips, PlayerShips, Rng);
                foreach (var aiShip in AiShips)
                {
                    if (aiShip.IsAlive && aiShip.CurrentOrder.activateDamageControl && aiShip.Damage.CanActivateDamageControl)
                    {
                        aiShip.Damage.ActivateDamageControl(aiShip.Turrets);
                        aiShip.CurrentOrder.activateDamageControl = false;
                        AddLog($"[敌情] {aiShip.Spec.displayNameCN} 启动损管抢修。");
                    }
                }
                AddLog($"[敌方行动] {aiPlan}");
                StartPlaybackPhase(isPlayerTurn: false);
            }
            else
            {
                // Completed full round (Player + AI)
                CurrentRound++;
                foreach (var s in AllShips)
                    if (s != null && s.IsAlive) s.Damage.OnNewFullRound();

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

                // Update player ships' optical fire-control tracking each new round
                foreach (var ps in PlayerShips)
                {
                    if (ps != null && ps.IsAlive && !string.IsNullOrEmpty(ps.CurrentOrder.targetShipId))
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
