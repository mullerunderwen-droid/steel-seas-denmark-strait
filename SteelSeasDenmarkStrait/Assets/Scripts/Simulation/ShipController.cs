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
            // 6+ knots speed change or 22+ deg turn yields strong evasion score!
            float score = Mathf.Clamp01((dSpeedKn / 9.0f) * 0.65f + (dHeading / 34.0f) * 0.75f);
            LastManeuverEvasionScore = score;
            return score;
        }

        public void DegradeSolutionFromTargetManeuver(float targetManeuverScore)
        {
            if (targetManeuverScore <= 0.30f) return;
            float drop = Mathf.Lerp(0.06f, 0.24f, (targetManeuverScore - 0.30f) / 0.70f);
            FireControlSolution = Mathf.Max(0.28f, FireControlSolution - drop);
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
