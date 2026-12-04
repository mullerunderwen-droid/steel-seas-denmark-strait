using System.Collections.Generic;
using UnityEngine;
using SteelSeas.Combat;
using SteelSeas.Core;
using SteelSeas.Data;

namespace SteelSeas.Simulation
{
    public class TargetSpottingBaseline
    {
        public float RangeBiasMeters;        // Initial optical rangefinder error (+-700..1350m), unknown to player/AI
        public float InitialBearingJitterDeg; // Slight initial sight misalignment
        public int RoundsTracked;
    }

    /// <summary>
    /// Represents a single playable or AI warship in the 3D battle scene.
    /// Separates LogicalHull (stable Y=0 physics & aiming frame) from VisualRollPitchRoot
    /// (wave roll/pitch, flooding list, and sinking tilt) so waves never cause aim jitter.
    /// Uses realistic manual optical fire-control (NO automatic target lead or exact range cheating!).
    /// </summary>
    public class ShipController : MonoBehaviour
    {
        public ShipSpec Spec;
        public ShipBattleOrder CurrentOrder = new ShipBattleOrder();
        public DamageModel Damage { get; private set; }
        public TurretController[] Turrets { get; private set; }

        public Transform VisualRollPitchRoot;
        public ParticleSystem BowWaveVfx;
        public ParticleSystem SternWakeVfx;
        public ParticleSystem FireSmokeVfx;
        public List<ParticleSystem> FunnelSmokeEmitters = new List<ParticleSystem>();

        public NavalPhysics.ShipKinematicState Kinematics;

        // Tactical maneuver tracking (speed & heading changes break enemy fire-control lock!)
        public float PhaseStartSpeedMps { get; private set; }
        public float PhaseStartHeadingDeg { get; private set; }
        public float LastManeuverEvasionScore { get; private set; }
        public float TurnHeelDeg { get; private set; }

        // Fire control optical tracking solution (0..1) improves each round tracking the same target
        public string TrackedTargetId;
        public float FireControlSolution = 0.35f;
        public float OpticalErrorMultiplier = 1.0f;
        public SalvoFeedback LastSalvoFeedback;

        // v1.1.0/v1.2.0 Torpedo, Recon Plane & Smoke Screen runtime counters
        public int TorpedoSalvosRemaining;
        public int TorpedoCooldownRounds;
        public TorpedoTubeState TorpedoState = TorpedoTubeState.Unarmed;
        public float TorpedoReloadSeconds;
        public int ReconPlanesRemaining;
        public int SmokeChargesRemaining;
        public float CurrentEvasionFactor { get; private set; }

        private LineRenderer _torpAimConeLine;
        private float _evasionSampleTimer;
        private float _rollingRefHeading;
        private float _rollingRefSpeedMps;

        // Per-target imperfect optical rangefinder baseline (shared rule for Player & AI!)
        private readonly Dictionary<string, TargetSpottingBaseline> _spottingByTarget = new Dictionary<string, TargetSpottingBaseline>();

        private float _wavePhaseOffset;
        private float _visualTime;

        public bool IsAlive => Damage != null && !Damage.IsCombatIncapable;
        public float CurrentSpeedKnots => Kinematics.SpeedMps / HistoricalDatabase.KnotsToMps;

        public void Initialize(ShipSpec spec, Vector3 startPos, float startHeadingDeg, int initialThrottle, Transform visualRoot, TurretController[] turrets)
        {
            Spec = spec;
            Damage = new DamageModel(spec);
            VisualRollPitchRoot = visualRoot;
            Turrets = turrets ?? new TurretController[0];
            _wavePhaseOffset = (spec.shipId.GetHashCode() & 0xFF) * 0.17f;
            _spottingByTarget.Clear();
            TorpedoSalvosRemaining = spec.maxTorpedoSalvos;
            TorpedoCooldownRounds = 0;
            TorpedoState = TorpedoTubeState.Unarmed;
            TorpedoReloadSeconds = 0f;
            ReconPlanesRemaining = spec.reconPlaneCount;
            SmokeChargesRemaining = spec.smokeScreenCharges;
            CurrentEvasionFactor = 0f;
            _evasionSampleTimer = 0f;
            _rollingRefHeading = startHeadingDeg;
            _rollingRefSpeedMps = spec.maxSpeedKnots * HistoricalDatabase.KnotsToMps * NavalPhysics.ThrottleStepToSpeedFraction(initialThrottle);

            Kinematics = new NavalPhysics.ShipKinematicState
            {
                Position = new Vector3(startPos.x, 0f, startPos.z),
                HeadingDeg = startHeadingDeg,
                SpeedMps = spec.maxSpeedKnots * HistoricalDatabase.KnotsToMps * NavalPhysics.ThrottleStepToSpeedFraction(initialThrottle),
                TurnRateDegSec = 0f
            };

            CurrentOrder = new ShipBattleOrder
            {
                throttleStep = initialThrottle,
                targetHeadingDeg = startHeadingDeg,
                ammoType = AmmoType.AP,
                salvoMode = SalvoMode.FullSalvo,
                fireAuthorized = false,
                rangeOffsetMeters = 0f,
                aimBearingOffsetDeg = 0f,
                leadOffsetMeters = 0f,
                aimInitialized = false,
                activateDamageControl = false
            };

            SyncLogicalTransform();
            SetupHullColliders();
            SnapshotPhaseStartKinematics();
        }

        public void SnapshotPhaseStartKinematics()
        {
            PhaseStartSpeedMps = Kinematics.SpeedMps;
            PhaseStartHeadingDeg = Kinematics.HeadingDeg;
        }

        public float EvaluatePhaseManeuverScore()
        {
            float dSpeedKn = Mathf.Abs(Kinematics.SpeedMps - PhaseStartSpeedMps) / HistoricalDatabase.KnotsToMps;
            float dHeading = Mathf.Abs(Mathf.DeltaAngle(PhaseStartHeadingDeg, Kinematics.HeadingDeg));
            float agilityBonus = Spec.shipClassCN == "驱逐舰" ? 1.45f : (Spec.shipClassCN == "轻巡洋舰" ? 1.25f : (Spec.shipClassCN == "重巡洋舰" ? 1.10f : 1.0f));
            // 4+ knots speed change or 15+ deg turn yields strong evasion score!
            float score = Mathf.Clamp01(((dSpeedKn / 7.5f) * 0.68f + (dHeading / 26.0f) * 0.82f) * agilityBonus);
            LastManeuverEvasionScore = score;
            CurrentEvasionFactor = Mathf.Max(score, CurrentEvasionFactor * 0.55f);
            return score;
        }

        public float GetEffectiveEvasionFactor()
        {
            float agility = Spec.shipClassCN == "驱逐舰" ? 1.45f : (Spec.shipClassCN == "轻巡洋舰" ? 1.25f : (Spec.shipClassCN == "重巡洋舰" ? 1.10f : 1.0f));
            float liveTurn = Mathf.Abs(Kinematics.TurnRateDegSec) / Mathf.Max(1.5f, Spec.maxTurnRateDegPerSec);
            float plannedTurn = Mathf.Abs(Mathf.DeltaAngle(Kinematics.HeadingDeg, CurrentOrder.targetHeadingDeg)) / 32f;
            float dSpeedKn = Mathf.Abs(Kinematics.SpeedMps - PhaseStartSpeedMps) / HistoricalDatabase.KnotsToMps;
            float instant = Mathf.Clamp01((Mathf.Max(liveTurn, plannedTurn * 0.75f) * 0.75f + (dSpeedKn / 7f) * 0.55f) * agility);
            return Mathf.Clamp01(Mathf.Max(CurrentEvasionFactor, Mathf.Max(LastManeuverEvasionScore, instant)));
        }

        public float GetPlannedEvasionPreview()
        {
            float agility = Spec.shipClassCN == "驱逐舰" ? 1.45f : (Spec.shipClassCN == "轻巡洋舰" ? 1.25f : (Spec.shipClassCN == "重巡洋舰" ? 1.10f : 1.0f));
            float plannedTurn = Mathf.Abs(Mathf.DeltaAngle(Kinematics.HeadingDeg, CurrentOrder.targetHeadingDeg));
            float targetSpdKn = Spec.maxSpeedKnots * NavalPhysics.ThrottleStepToSpeedFraction(CurrentOrder.throttleStep) * Damage.GetSpeedMultiplier();
            float plannedDeltaKn = Mathf.Abs(targetSpdKn - CurrentSpeedKnots);
            return Mathf.Clamp01(((plannedTurn / 28f) * 0.80f + (plannedDeltaKn / 8f) * 0.65f) * agility);
        }

        public void DegradeSolutionFromTargetManeuver(float targetManeuverScore, DeterministicRng rng = null)
        {
            if (targetManeuverScore <= 0.22f) return;
            float t = Mathf.Clamp01((targetManeuverScore - 0.22f) / 0.78f);
            float drop = Mathf.Lerp(0.12f, 0.38f, t);
            FireControlSolution = Mathf.Max(0.24f, FireControlSolution - drop);
            // High-evasion zig-zagging injects fresh optical range-rate drift, breaking enemy straddle ladders!
            if (!string.IsNullOrEmpty(TrackedTargetId) && _spottingByTarget.TryGetValue(TrackedTargetId, out var baseline))
            {
                float u = rng != null ? (rng.NextFloat01() * 2f - 1f) : ((Mathf.Sin(Time.time * 13.7f) >= 0f) ? 0.8f : -0.8f);
                baseline.RangeBiasMeters = Mathf.Clamp(baseline.RangeBiasMeters + u * Mathf.Lerp(220f, 520f, t), -1450f, 1450f);
            }
        }

        public void ApplyReconSpottingBonus(string targetId, DeterministicRng rng = null)
        {
            var baseline = GetOrCreateSpottingBaseline(targetId, rng);
            baseline.RangeBiasMeters *= 0.35f;
            FireControlSolution = Mathf.Clamp(FireControlSolution + 0.22f, 0.30f, 0.96f);
        }

        public void OnNewFullRoundTacticalCooldowns()
        {
            if (TorpedoCooldownRounds > 0) TorpedoCooldownRounds--;
        }

        public bool CanLaunchTorpedoesAt(ShipController target, out float interceptBearingDeg, out string reasonCN)
        {
            return CheckTorpedoLaunchReady(target, out interceptBearingDeg, out _, out _, out reasonCN);
        }

        public bool CheckTorpedoLaunchReady(ShipController target, out float interceptBearingDeg, out bool inArc, out bool inRange, out string reasonCN)
        {
            interceptBearingDeg = Kinematics.HeadingDeg;
            inArc = false;
            inRange = false;
            if (Spec.torpedoTubesPerBroadside <= 0) { reasonCN = "无鱼雷管"; return false; }
            if (TorpedoSalvosRemaining <= 0) { reasonCN = "鱼雷已耗尽"; return false; }
            if (TorpedoReloadSeconds > 0.05f || TorpedoCooldownRounds > 0)
            {
                reasonCN = $"鱼雷装填({Mathf.CeilToInt(Mathf.Max(TorpedoReloadSeconds, TorpedoCooldownRounds * 15f))}s)";
                return false;
            }
            if (target == null || !target.IsAlive) { reasonCN = "无锁定目标"; return false; }

            Vector3 toTgt = target.Kinematics.Position - Kinematics.Position;
            toTgt.y = 0f;
            float dist = toTgt.magnitude;
            inRange = dist <= Spec.torpedoRangeMeters * 1.15f;

            // Compute mechanical torpedo data computer (TDC) intercept bearing (torpSpeed = 58 m/s)
            float torpSpeed = 58f;
            float estT = Mathf.Clamp(dist / torpSpeed, 5f, 180f);
            Vector3 tgtVel = NavalPhysics.HeadingToDirection(target.Kinematics.HeadingDeg) * target.Kinematics.SpeedMps;
            Vector3 interceptPt = target.Kinematics.Position + tgtVel * (estT * 0.88f);
            Vector3 toIntercept = interceptPt - Kinematics.Position;
            toIntercept.y = 0f;
            interceptBearingDeg = (NavalPhysics.DirectionToHeadingDeg(toIntercept) + CurrentOrder.aimBearingOffsetDeg * 0.5f + 360f) % 360f;

            // Check broadside torpedo tube firing sector (25..155 deg Port or Starboard)
            float relDeg = Mathf.Abs(Mathf.DeltaAngle(Kinematics.HeadingDeg, interceptBearingDeg));
            inArc = relDeg >= 25f && relDeg <= 155f;

            if (!inRange)
            {
                reasonCN = $"超鱼雷射程({dist / 1000f:0.1}/{Spec.torpedoRangeMeters / 1000f:0.1}km)";
                return false;
            }
            if (!inArc)
            {
                reasonCN = $"需转舷对敌(当前{relDeg:0}°，需25°~155°)";
                return false;
            }
            reasonCN = "就绪";
            return true;
        }

        public void UpdateTorpedoAimConeVisual(bool isSelectedPlayerShip, ShipController target)
        {
            bool show = isSelectedPlayerShip && IsAlive && TorpedoState == TorpedoTubeState.ArmedAiming && target != null && target.IsAlive;
            if (!show)
            {
                if (_torpAimConeLine != null && _torpAimConeLine.enabled)
                    _torpAimConeLine.enabled = false;
                return;
            }

            if (_torpAimConeLine == null)
            {
                var go = new GameObject("TorpedoAimCone");
                go.transform.SetParent(transform, false);
                _torpAimConeLine = go.AddComponent<LineRenderer>();
                _torpAimConeLine.useWorldSpace = true;
                _torpAimConeLine.positionCount = 5;
                _torpAimConeLine.startWidth = 6.5f;
                _torpAimConeLine.endWidth = 10f;
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                _torpAimConeLine.material = new Material(sh);
                _torpAimConeLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _torpAimConeLine.receiveShadows = false;
            }

            CheckTorpedoLaunchReady(target, out float brg, out bool inArc, out bool inRange, out _);
            CurrentOrder.torpedoAimBearingDeg = brg;

            float dist = Vector3.Distance(Kinematics.Position, target.Kinematics.Position);
            float coneLen = Mathf.Clamp(Mathf.Min(dist * 1.05f, Spec.torpedoRangeMeters), 600f, Spec.torpedoRangeMeters);
            float halfSpread = Mathf.Max(4.5f, (Spec.torpedoTubesPerBroadside - 1) * 1.9f);

            Vector3 origin = Kinematics.Position + Vector3.up * 1.6f;
            Vector3 leftEnd = origin + NavalPhysics.HeadingToDirection((brg - halfSpread + 360f) % 360f) * coneLen;
            Vector3 midEnd = origin + NavalPhysics.HeadingToDirection(brg) * coneLen;
            Vector3 rightEnd = origin + NavalPhysics.HeadingToDirection((brg + halfSpread) % 360f) * coneLen;

            _torpAimConeLine.enabled = true;
            _torpAimConeLine.SetPosition(0, origin);
            _torpAimConeLine.SetPosition(1, leftEnd);
            _torpAimConeLine.SetPosition(2, midEnd);
            _torpAimConeLine.SetPosition(3, rightEnd);
            _torpAimConeLine.SetPosition(4, origin);

            Color col = (inArc && inRange)
                ? new Color(0.18f, 0.96f, 1.0f, 0.78f)
                : new Color(1.0f, 0.45f, 0.16f, 0.78f);
            _torpAimConeLine.startColor = col;
            _torpAimConeLine.endColor = col;
            if (_torpAimConeLine.material != null) _torpAimConeLine.material.color = col;
        }

        /// <summary>
        /// Gunnery stability tradeoff:
        /// - Steady helm (< 8 deg planned turn) at 1/4..3/4 speed grants -15% tighter dispersion!
        /// - Hard turn (> 22 deg planned turn or high turn rate) at Full speed incurs +18% heel dispersion penalty!
        /// </summary>
        public float GetGunneryStabilityMultiplier()
        {
            float plannedTurn = Mathf.Abs(Mathf.DeltaAngle(Kinematics.HeadingDeg, CurrentOrder.targetHeadingDeg));
            float curTurn = Mathf.Abs(Kinematics.TurnRateDegSec);
            if ((plannedTurn > 22f || curTurn > 1.35f) && CurrentOrder.throttleStep >= 4)
                return 1.18f;
            if (plannedTurn < 8f && curTurn < 0.45f && CurrentOrder.throttleStep >= 1 && CurrentOrder.throttleStep <= 3)
                return 0.85f;
            return 1.0f;
        }

        /// <summary>
        /// Returns acute aspect angle against `enemy` in degrees: 0 = bow/stern dead-on (max ricochet!), 90 = flat broadside.
        /// </summary>
        public float GetAcuteAspectDegAgainst(ShipController enemy)
        {
            if (enemy == null) return 90f;
            Vector3 toEnemy = enemy.Kinematics.Position - Kinematics.Position;
            toEnemy.y = 0f;
            if (toEnemy.sqrMagnitude < 1f) return 90f;
            float brg = NavalPhysics.DirectionToHeadingDeg(toEnemy);
            float rel = Mathf.Abs(Mathf.DeltaAngle(Kinematics.HeadingDeg, brg)); // 0..180
            return rel > 90f ? 180f - rel : rel; // 0..90
        }

        private void SetupHullColliders()
        {
            if (GetComponent<BoxCollider>() == null)
            {
                var hullCol = gameObject.AddComponent<BoxCollider>();
                hullCol.center = new Vector3(0f, Spec.draftMeters * 0.75f, 0f);
                hullCol.size = new Vector3(Spec.beamMeters * 1.05f, Spec.draftMeters * 1.95f, Spec.lengthMeters * 0.98f);
            }
            var superGo = transform.Find("SuperstructureCollider");
            if (superGo == null)
            {
                var go = new GameObject("SuperstructureCollider");
                go.transform.SetParent(transform, false);
                var sc = go.AddComponent<BoxCollider>();
                sc.center = new Vector3(0f, Spec.draftMeters * 1.85f, 0f);
                sc.size = new Vector3(Spec.beamMeters * 0.65f, Spec.draftMeters * 1.8f, Spec.lengthMeters * 0.48f);
            }
        }

        public void SyncLogicalTransform()
        {
            transform.position = Kinematics.Position;
            transform.rotation = Quaternion.Euler(0f, Kinematics.HeadingDeg, 0f);
        }

        public void StepSimulation(float dtSim, ShipController targetShip, Vector3? aimWorldPoint, float desiredElevationDeg)
        {
            Damage.StepOverTime(dtSim);

            if (CurrentOrder.manualHelmHoldTimer > 0f)
                CurrentOrder.manualHelmHoldTimer = Mathf.Max(0f, CurrentOrder.manualHelmHoldTimer - dtSim);

            if (TorpedoReloadSeconds > 0f)
            {
                TorpedoReloadSeconds = Mathf.Max(0f, TorpedoReloadSeconds - dtSim);
                TorpedoCooldownRounds = Mathf.CeilToInt(TorpedoReloadSeconds / 15f);
                if (TorpedoReloadSeconds <= 0.05f && TorpedoState == TorpedoTubeState.Reloading)
                    TorpedoState = TorpedoTubeState.Unarmed;
            }

            Kinematics = NavalPhysics.StepShipKinematics(
                Kinematics,
                Spec,
                IsAlive ? CurrentOrder.throttleStep : 0,
                CurrentOrder.targetHeadingDeg,
                Damage.GetSpeedMultiplier(),
                Damage.GetTurnMultiplier(),
                dtSim,
                Damage.IsSteeringJammed,
                Damage.JammedRudderTurnRateDegSec
            );
            SyncLogicalTransform();

            // Rolling real-time evasive maneuver sampling (every 4s window)
            _evasionSampleTimer += dtSim;
            if (_evasionSampleTimer >= 4.0f)
            {
                _evasionSampleTimer = 0f;
                float dSpdKn = Mathf.Abs(Kinematics.SpeedMps - _rollingRefSpeedMps) / HistoricalDatabase.KnotsToMps;
                float dHdg = Mathf.Abs(Mathf.DeltaAngle(_rollingRefHeading, Kinematics.HeadingDeg));
                float agility = Spec.shipClassCN == "驱逐舰" ? 1.45f : (Spec.shipClassCN == "轻巡洋舰" ? 1.25f : (Spec.shipClassCN == "重巡洋舰" ? 1.10f : 1.0f));
                float score = Mathf.Clamp01(((dSpdKn / 6.5f) * 0.68f + (dHdg / 18.0f) * 0.85f) * agility);
                LastManeuverEvasionScore = score;
                CurrentEvasionFactor = Mathf.Max(score, CurrentEvasionFactor * 0.62f);
                _rollingRefHeading = Kinematics.HeadingDeg;
                _rollingRefSpeedMps = Kinematics.SpeedMps;
            }

            for (int i = 0; i < Turrets.Length; i++)
            {
                float reloadMult = Damage.GetTurretReloadMultiplier(Turrets[i].Spec.isAftFacing);
                Turrets[i].StepTurret(transform, aimWorldPoint, desiredElevationDeg, dtSim, reloadMult);
            }
        }

        public TargetSpottingBaseline GetOrCreateSpottingBaseline(string targetId, DeterministicRng rng = null)
        {
            if (string.IsNullOrEmpty(targetId)) targetId = "Default";
            if (_spottingByTarget.TryGetValue(targetId, out var existing))
                return existing;

            // Deterministic optical rangefinder error (+-700m to +-1350m) so round 1 is NEVER an automatic hit!
            float u1, u2, u3;
            if (rng != null)
            {
                u1 = rng.NextFloat01();
                u2 = rng.NextFloat01();
                u3 = rng.NextFloat01();
            }
            else
            {
                int hash = (Spec.shipId + "_" + targetId).GetHashCode();
                var localRng = new DeterministicRng(hash ^ 19410524);
                u1 = localRng.NextFloat01();
                u2 = localRng.NextFloat01();
                u3 = localRng.NextFloat01();
            }

            float sign = u1 < 0.5f ? -1f : 1f;
            float mag = Mathf.Lerp(720f, 1320f, u2) * Mathf.Clamp(OpticalErrorMultiplier, 0.45f, 1.6f);
            float bearingJitter = Mathf.Lerp(-0.45f, 0.45f, u3) * Mathf.Clamp(OpticalErrorMultiplier, 0.6f, 1.4f);

            var baseline = new TargetSpottingBaseline
            {
                RangeBiasMeters = sign * mag,
                InitialBearingJitterDeg = bearingJitter,
                RoundsTracked = 0
            };
            _spottingByTarget[targetId] = baseline;
            return baseline;
        }

        public void UpdateFireControlSolution(string targetId, DeterministicRng rng = null)
        {
            if (string.IsNullOrEmpty(targetId))
            {
                FireControlSolution = 0.30f;
                return;
            }

            var baseline = GetOrCreateSpottingBaseline(targetId, rng);

            if (TrackedTargetId == targetId)
            {
                baseline.RoundsTracked++;
                float gain = (Damage.ActiveFires > 0 || Damage.FireControlState != ModuleHealthState.Operational) ? 0.06f : 0.14f;
                FireControlSolution = Mathf.Clamp(FireControlSolution + gain, 0.30f, 0.94f);
                // Optical rangefinder slowly refines baseline bias by ~10% per round (main calibration still requires manual splash spotting!)
                baseline.RangeBiasMeters *= 0.90f;
            }
            else
            {
                TrackedTargetId = targetId;
                FireControlSolution = 0.34f;
                CurrentOrder.aimBearingOffsetDeg = baseline.InitialBearingJitterDeg;
                CurrentOrder.rangeOffsetMeters = 0f;
                CurrentOrder.aimInitialized = true;
            }
        }

        /// <summary>
        /// Returns the optical rangefinder's current estimated distance (includes uncalibrated bias so UI doesn't cheat exact range).
        /// </summary>
        public float GetObservedDistanceMeters(ShipController targetShip)
        {
            if (targetShip == null) return 14000f;
            float trueDist = Vector3.Distance(Kinematics.Position, targetShip.Kinematics.Position);
            var baseline = GetOrCreateSpottingBaseline(targetShip.Spec.shipId);
            return Mathf.Clamp(trueDist + baseline.RangeBiasMeters, 2000f, Spec.maxRangeMeters);
        }

        /// <summary>
        /// Returns the player/AI's currently dialed firing range (Observed Range + Manual Range Correction).
        /// </summary>
        public float GetDialedFiringRangeMeters(ShipController targetShip)
        {
            float obs = GetObservedDistanceMeters(targetShip);
            return Mathf.Clamp(obs + CurrentOrder.rangeOffsetMeters, 2000f, Spec.maxRangeMeters);
        }

        public int GetReadyTurretCount(Vector3? aimPoint = null)
        {
            int count = 0;
            foreach (var t in Turrets)
            {
                if (t.HealthState != ModuleHealthState.Operational) continue;
                if (t.ReloadRemainingSeconds > 0.05f) continue;
                if (aimPoint.HasValue && !t.CheckWorldPointInArc(transform, aimPoint.Value)) continue;
                count++;
            }
            return count;
        }

        public int GetAvailableGunCount(Vector3? aimPoint = null)
        {
            int guns = 0;
            foreach (var t in Turrets)
            {
                if (t.HealthState != ModuleHealthState.Operational) continue;
                if (t.ReloadRemainingSeconds > 0.05f) continue;
                if (aimPoint.HasValue && !t.CheckWorldPointInArc(transform, aimPoint.Value)) continue;
                guns += t.Spec.gunCount;
            }
            return guns;
        }

        public int GetTotalOperationalGuns()
        {
            int guns = 0;
            foreach (var t in Turrets)
                guns += t.OperationalGunCount;
            return guns;
        }

        public float GetMinReloadRemaining()
        {
            float minR = 999f;
            bool any = false;
            foreach (var t in Turrets)
            {
                if (t.HealthState != ModuleHealthState.Operational) continue;
                any = true;
                if (t.ReloadRemainingSeconds < minR) minR = t.ReloadRemainingSeconds;
            }
            return any ? minR : -1f;
        }

        /// <summary>
        /// Computes the world-space aim point purely from manual optical fire-control:
        /// - Bearing = current line-of-sight bearing to target + manual aimBearingOffsetDeg (NO auto-lead!)
        /// - Range = optical rangefinder distance (with unknown initial bias) + manual rangeOffsetMeters
        /// Both Player and AI use this exact same function!
        /// </summary>
        public Vector3 ComputeAimWorldPoint(ShipController targetShip, out NavalPhysics.BallisticSolution solution)
        {
            Vector3 origin = transform.position + Vector3.up * 10f;
            if (targetShip == null)
            {
                Vector3 fallback = transform.position + transform.forward * 12000f;
                solution = NavalPhysics.SolveBallistics(origin, fallback, Spec.muzzleVelocityMps);
                return fallback;
            }

            Vector3 toTarget = targetShip.Kinematics.Position - Kinematics.Position;
            toTarget.y = 0f;
            float trueBearingDeg = toTarget.sqrMagnitude > 1f
                ? NavalPhysics.DirectionToHeadingDeg(toTarget)
                : Kinematics.HeadingDeg;

            float aimBearingDeg = (trueBearingDeg + CurrentOrder.aimBearingOffsetDeg + 360f) % 360f;
            float dialedRange = GetDialedFiringRangeMeters(targetShip);

            // Sync derived lateral meters for HUD reference
            CurrentOrder.leadOffsetMeters = Mathf.Tan(CurrentOrder.aimBearingOffsetDeg * Mathf.Deg2Rad) * dialedRange;

            Vector3 aimDir = NavalPhysics.HeadingToDirection(aimBearingDeg);
            Vector3 finalAim = Kinematics.Position + aimDir * dialedRange;
            finalAim.y = 1.5f;

            solution = NavalPhysics.SolveBallistics(origin, finalAim, Spec.muzzleVelocityMps);
            return finalAim;
        }

        private void Update()
        {
            _visualTime += Time.deltaTime;
            float maxSpd = Mathf.Max(1f, Spec.maxSpeedKnots * HistoricalDatabase.KnotsToMps);
            float speedRatio = Mathf.Clamp01(Kinematics.SpeedMps / maxSpd);

            if (VisualRollPitchRoot != null && Damage != null)
            {
                float waveRoll = Mathf.Sin(_visualTime * 0.72f + _wavePhaseOffset) * 1.45f;
                float wavePitch = Mathf.Cos(_visualTime * 0.54f + _wavePhaseOffset * 1.3f) * 0.65f;
                float heaveY = Mathf.Sin(_visualTime * 0.85f + _wavePhaseOffset) * 0.28f;

                // Outward tactical heel when turning at high speed!
                float targetTurnHeel = IsAlive
                    ? Mathf.Clamp(Kinematics.TurnRateDegSec * speedRatio * 2.15f, -5.8f, 5.8f)
                    : 0f;
                TurnHeelDeg = Mathf.MoveTowards(TurnHeelDeg, targetTurnHeel, Time.deltaTime * 4.5f);

                if (Damage.IsSunk)
                {
                    waveRoll *= 0.25f;
                    wavePitch *= 0.25f;
                }

                VisualRollPitchRoot.localPosition = new Vector3(0f, heaveY - Damage.SinkDepthMeters, 0f);
                VisualRollPitchRoot.localRotation = Quaternion.Euler(
                    wavePitch + Damage.TrimPitchDeg,
                    0f,
                    waveRoll + Damage.ListRollDeg + TurnHeelDeg
                );
            }

            if (BowWaveVfx != null)
            {
                var em = BowWaveVfx.emission;
                em.rateOverTime = IsAlive ? Mathf.Lerp(2f, 32f, speedRatio) : 0f;
            }
            if (SternWakeVfx != null)
            {
                var em = SternWakeVfx.emission;
                em.rateOverTime = IsAlive ? Mathf.Lerp(4f, 44f, speedRatio) : 0f;
            }
            if (FunnelSmokeEmitters != null)
            {
                float throttleFrac = NavalPhysics.ThrottleStepToSpeedFraction(CurrentOrder.throttleStep);
                float boilerRate = IsAlive ? Mathf.Lerp(4f, 24f, Mathf.Max(speedRatio, throttleFrac)) : 0f;
                for (int i = 0; i < FunnelSmokeEmitters.Count; i++)
                {
                    if (FunnelSmokeEmitters[i] == null) continue;
                    var em = FunnelSmokeEmitters[i].emission;
                    em.rateOverTime = boilerRate;
                }
            }
            if (FireSmokeVfx != null && Damage != null)
            {
                var em = FireSmokeVfx.emission;
                bool burning = Damage.ActiveFires > 0 || (Damage.CrewPercent < 0.45f && !Damage.IsSunk);
                em.rateOverTime = burning ? (14f + Damage.ActiveFires * 16f) : (Damage.IsSunk && Damage.SinkDepthMeters < 20f ? 22f : 0f);
            }
        }
    }
}
