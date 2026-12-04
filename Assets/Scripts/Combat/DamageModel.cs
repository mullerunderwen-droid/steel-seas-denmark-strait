using System;
using UnityEngine;
using SteelSeas.Core;
using SteelSeas.Data;
using SteelSeas.Simulation;

namespace SteelSeas.Combat
{
    public struct ImpactOutcome
    {
        public HitResultType ResultType;
        public ArmorZoneType ArmorZone;
        public ShipCompartment HitCompartment;
        public int CrewLost;
        public float DamageDealt; // Structural equivalent for logs/legacy
        public ModuleType AffectedModule;
        public int AffectedTurretIndex; // -1 if none
        public string AffectedTurretName;
        public bool StartedFire;
        public bool CausedFlooding;
        public bool ModuleDamagedOrDestroyed;
        public bool CausedMagazineDetonation;
        public string LogTextCN;
    }

    /// <summary>
    /// Modular Armor-Belt & Compartment Crew-Casualty Naval Damage Model:
    /// - Crew complement divided across 7 ship compartments (Bow, Fore Turrets/Mag, Bridge/Superstructure,
    ///   Machinery/Citadel, Aft Turrets/Mag, Stern/Steering, Damage Control Reserve).
    /// - Zone-accurate armor checks (Main Belt, Extremity Plating, Armored Deck, Magazine Deck, Turret/Barbette, Steering).
    /// - Specific module hits: individual turrets (matched by Z coordinate), propulsion speed loss,
    ///   steering gear damage/jamming (unable to steer until DCP repairs!), fire-control degradation, and
    ///   historical magazine penetration detonation (e.g., HMS Hood's thin 76mm deck at plunging angles).
    /// - Ship is lost when active crew drops below 22% (78%+ incapacitated), flooding >= 98%, or magazine detonates.
    /// </summary>
    public class DamageModel
    {
        public const float MinOperationalCrewFraction = 0.22f;

        public ShipSpec Spec { get; private set; }

        // Compartment crew tracking (7 compartments)
        public readonly int[] CompartmentMaxCrew = new int[7];
        public readonly int[] CompartmentActiveCrew = new int[7];
        private readonly float[] _compartmentFracAccum = new float[7];

        public int TotalCrew => Spec.totalCrew;
        public int ActiveCrew
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < 7; i++) sum += CompartmentActiveCrew[i];
                return sum;
            }
        }
        public int Casualties => Mathf.Max(0, TotalCrew - ActiveCrew);
        public float CrewPercent => Mathf.Clamp01(ActiveCrew / Mathf.Max(1f, (float)TotalCrew));

        // Legacy compatibility properties mapped to crew combat readiness
        public float CurrentHullHp => ActiveCrew;
        public float HullPercent => CrewPercent;

        public ModuleHealthState PropulsionState { get; private set; } = ModuleHealthState.Operational;
        public ModuleHealthState SteeringState { get; private set; } = ModuleHealthState.Operational;
        public ModuleHealthState FireControlState { get; private set; } = ModuleHealthState.Operational;

        /// <summary>True when rudder/steering gear is jammed or destroyed (cannot change heading until DCP repairs!).</summary>
        public bool IsSteeringJammed => SteeringState == ModuleHealthState.Destroyed || _steeringJamTurns > 0;
        public float JammedRudderTurnRateDegSec { get; private set; }
        private int _steeringJamTurns;

        public int ActiveFires { get; private set; }         // 0..3
        public float FloodingSeverity { get; private set; }  // 0..1 (progressively slows, lists, and sinks)

        // Damage Control Party (DCP)
        public int DcpCooldownRounds { get; private set; }     // Legacy rounded display
        public float DcpCooldownSeconds { get; private set; }  // Real-time cooldown seconds (0 = Ready)
        private float _dcpActiveSeconds;
        private float _periodicTickAccum;
        public bool DcpActiveThisTurn { get; private set; }    // Tradeoff: -15% reload speed during active DCP work

        // Visual buoyancy / sinking state
        public bool IsSunk { get; private set; }
        public bool WasMagazineDetonated { get; private set; }
        public string LossReasonCN { get; private set; } = string.Empty;
        public float ListRollDeg { get; private set; }
        public float TrimPitchDeg { get; private set; }
        public float SinkDepthMeters { get; private set; }
        private float _listSign = 1f;

        public bool IsCombatIncapable => IsSunk || CrewPercent < MinOperationalCrewFraction;

        public DamageModel(ShipSpec spec)
        {
            Spec = spec;
            _listSign = (spec.faction == Faction.German) ? 1f : -1f;
            InitializeCrewCompartments(spec.totalCrew);
        }

        private void InitializeCrewCompartments(int total)
        {
            if (total <= 0) total = 1400;
            float[] weights =
            {
                0.08f, // Bow
                0.18f, // ForeTurretMag
                0.16f, // BridgeSuper
                0.26f, // Machinery
                0.18f, // AftTurretMag
                0.08f, // SternSteering
                0.06f  // DamageControlRes
            };
            int assigned = 0;
            for (int i = 0; i < 7; i++)
            {
                int cnt = (i == 6) ? Mathf.Max(1, total - assigned) : Mathf.RoundToInt(total * weights[i]);
                CompartmentMaxCrew[i] = cnt;
                CompartmentActiveCrew[i] = cnt;
                assigned += cnt;
            }
        }

        public float GetCompartmentCrewRatio(ShipCompartment comp)
        {
            int idx = (int)comp;
            if (CompartmentMaxCrew[idx] <= 0) return 0f;
            return Mathf.Clamp01(CompartmentActiveCrew[idx] / (float)CompartmentMaxCrew[idx]);
        }

        public static string GetCompartmentNameCN(ShipCompartment comp) => comp switch
        {
            ShipCompartment.Bow => "舰艏水密舱",
            ShipCompartment.ForeTurretMag => "前主炮/前弹药舱",
            ShipCompartment.BridgeSuper => "舰桥与火控上层",
            ShipCompartment.Machinery => "舯部轮机锅炉舱",
            ShipCompartment.AftTurretMag => "后主炮/后弹药舱",
            ShipCompartment.SternSteering => "舰艉与舵机舱",
            ShipCompartment.DamageControlRes => "损管预备队",
            _ => "舰体舱段"
        };

        public static string GetArmorZoneNameCN(ArmorZoneType zone) => zone switch
        {
            ArmorZoneType.MainBelt => "主装甲带",
            ArmorZoneType.ExtremityBelt => "首尾水线装甲",
            ArmorZoneType.ArmoredDeck => "水平装甲甲板",
            ArmorZoneType.TurretBarbette => "炮塔/炮座装甲",
            ArmorZoneType.Superstructure => "上层建筑",
            ArmorZoneType.MagazineDeck => "弹药舱装甲",
            ArmorZoneType.SteeringGear => "舰艉舵机舱",
            _ => "舰体装甲"
        };

        public float GetSpeedMultiplier()
        {
            if (IsSunk) return 0f;
            float m = 1.0f;
            if (PropulsionState == ModuleHealthState.Damaged) m *= 0.60f;
            else if (PropulsionState == ModuleHealthState.Destroyed) m *= 0.25f;

            // Machinery crew loss directly degrades boiler/engine output
            float machCrew = GetCompartmentCrewRatio(ShipCompartment.Machinery);
            m *= Mathf.Lerp(0.35f, 1.0f, machCrew);

            m *= Mathf.Lerp(1.0f, 0.50f, FloodingSeverity);
            return Mathf.Clamp(m, 0.08f, 1.0f);
        }

        public float GetTurnMultiplier()
        {
            if (IsSunk) return 0f;
            if (IsSteeringJammed) return 0.0f; // Rudder jammed / unable to steer!
            float m = 1.0f;
            if (SteeringState == ModuleHealthState.Damaged) m *= 0.42f;
            float sternCrew = GetCompartmentCrewRatio(ShipCompartment.SternSteering);
            m *= Mathf.Lerp(0.45f, 1.0f, sternCrew);
            return m;
        }

        public float GetReloadRateMultiplier()
        {
            float m = DcpActiveThisTurn ? 0.85f : 1.0f;
            float gunCrewAvg = 0.5f * (GetCompartmentCrewRatio(ShipCompartment.ForeTurretMag) + GetCompartmentCrewRatio(ShipCompartment.AftTurretMag));
            m *= Mathf.Lerp(0.45f, 1.0f, gunCrewAvg);
            return m;
        }

        public float GetTurretReloadMultiplier(bool isAftTurret)
        {
            float baseMult = DcpActiveThisTurn ? 0.85f : 1.0f;
            float crewRatio = GetCompartmentCrewRatio(isAftTurret ? ShipCompartment.AftTurretMag : ShipCompartment.ForeTurretMag);
            // If compartment crew is wiped out, turret cannot load effectively
            if (crewRatio <= 0.05f) return 0.08f;
            return baseMult * Mathf.Lerp(0.35f, 1.0f, crewRatio);
        }

        public float GetDispersionPenaltyMultiplier()
        {
            float pen = 1.0f;
            if (FireControlState == ModuleHealthState.Damaged) pen *= 1.22f;
            else if (FireControlState == ModuleHealthState.Destroyed) pen *= 1.42f;
            if (ActiveFires > 0) pen *= (1f + 0.08f * ActiveFires);
            float bridgeCrew = GetCompartmentCrewRatio(ShipCompartment.BridgeSuper);
            pen *= Mathf.Lerp(1.22f, 1.0f, bridgeCrew);
            return pen;
        }

        public bool CanActivateDamageControl => !IsSunk && DcpCooldownSeconds <= 0.05f && DcpCooldownRounds <= 0 &&
            (ActiveFires > 0 || FloodingSeverity > 0.02f ||
             PropulsionState == ModuleHealthState.Damaged ||
             SteeringState != ModuleHealthState.Operational ||
             FireControlState == ModuleHealthState.Damaged ||
             _steeringJamTurns > 0);

        public void ActivateDamageControl(TurretController[] turrets)
        {
            if (IsSunk || DcpCooldownSeconds > 0.05f || DcpCooldownRounds > 0) return;
            float dcpEff = Mathf.Lerp(0.65f, 1.0f, GetCompartmentCrewRatio(ShipCompartment.DamageControlRes));

            ActiveFires = 0;
            FloodingSeverity = Mathf.Max(0f, FloodingSeverity * (1f - 0.82f * dcpEff));
            if (PropulsionState == ModuleHealthState.Damaged) PropulsionState = ModuleHealthState.Operational;
            if (FireControlState == ModuleHealthState.Damaged) FireControlState = ModuleHealthState.Operational;

            // Emergency steering repair restores jammed/destroyed rudder to Damaged (limping steerageway) or Operational
            if (SteeringState == ModuleHealthState.Destroyed)
                SteeringState = ModuleHealthState.Damaged;
            else if (SteeringState == ModuleHealthState.Damaged)
                SteeringState = ModuleHealthState.Operational;
            _steeringJamTurns = 0;
            JammedRudderTurnRateDegSec = 0f;

            if (turrets != null)
            {
                foreach (var t in turrets)
                    if (t != null && t.HealthState == ModuleHealthState.Damaged)
                        t.HealthState = ModuleHealthState.Operational;
            }
            DcpActiveThisTurn = true;
            _dcpActiveSeconds = 18.0f;
            DcpCooldownSeconds = 50.0f;
            DcpCooldownRounds = 3;
        }

        public void OnNewFullRound()
        {
            DcpActiveThisTurn = false;
            if (DcpCooldownRounds > 0) DcpCooldownRounds--;
            if (_steeringJamTurns > 0)
            {
                _steeringJamTurns--;
                if (_steeringJamTurns <= 0 && SteeringState != ModuleHealthState.Destroyed)
                    JammedRudderTurnRateDegSec = 0f;
            }
        }

        private int InflictCrewCasualties(ShipCompartment primaryComp, float rawCasualties)
        {
            if (rawCasualties <= 0f || IsSunk) return 0;
            int idx = (int)primaryComp;
            int actualLost = 0;

            // Primary compartment absorbs casualties first; once saturated (0 active crew),
            // only 20% spillover reaches adjacent compartments (prevents farming empty superstructure infinitely).
            int avail = CompartmentActiveCrew[idx];
            int wantPrimary = Mathf.RoundToInt(rawCasualties);
            int takenPrimary = Mathf.Min(avail, wantPrimary);
            CompartmentActiveCrew[idx] -= takenPrimary;
            actualLost += takenPrimary;

            float overflow = rawCasualties - takenPrimary;
            if (overflow > 1f)
            {
                float spillover = overflow * 0.22f;
                // Spread to nearest surviving compartment
                int[] adj = GetAdjacentCompartments(primaryComp);
                foreach (int a in adj)
                {
                    if (spillover < 1f) break;
                    int take = Mathf.Min(CompartmentActiveCrew[a], Mathf.RoundToInt(spillover));
                    CompartmentActiveCrew[a] -= take;
                    actualLost += take;
                    spillover -= take;
                }
            }

            CheckLossConditions();
            return actualLost;
        }

        private static int[] GetAdjacentCompartments(ShipCompartment comp) => comp switch
        {
            ShipCompartment.Bow => new[] { (int)ShipCompartment.ForeTurretMag, (int)ShipCompartment.DamageControlRes },
            ShipCompartment.ForeTurretMag => new[] { (int)ShipCompartment.Machinery, (int)ShipCompartment.BridgeSuper, (int)ShipCompartment.Bow },
            ShipCompartment.BridgeSuper => new[] { (int)ShipCompartment.ForeTurretMag, (int)ShipCompartment.Machinery, (int)ShipCompartment.DamageControlRes },
            ShipCompartment.Machinery => new[] { (int)ShipCompartment.ForeTurretMag, (int)ShipCompartment.AftTurretMag, (int)ShipCompartment.DamageControlRes },
            ShipCompartment.AftTurretMag => new[] { (int)ShipCompartment.Machinery, (int)ShipCompartment.SternSteering, (int)ShipCompartment.DamageControlRes },
            ShipCompartment.SternSteering => new[] { (int)ShipCompartment.AftTurretMag, (int)ShipCompartment.DamageControlRes },
            _ => new[] { (int)ShipCompartment.Machinery, (int)ShipCompartment.BridgeSuper }
        };

        private void InflictContinuousCrewLoss(ShipCompartment comp, float lossAmount)
        {
            int idx = (int)comp;
            _compartmentFracAccum[idx] += lossAmount;
            if (_compartmentFracAccum[idx] >= 1f)
            {
                int whole = Mathf.FloorToInt(_compartmentFracAccum[idx]);
                _compartmentFracAccum[idx] -= whole;
                InflictCrewCasualties(comp, whole);
            }
        }

        public void CheckLossConditionsPublic() => CheckLossConditions();

        /// <summary>
        /// Underwater torpedo warhead detonation below the armored belt:
        /// Bypasses upper belt armor, mitigated partially by capital-ship anti-torpedo bulges,
        /// inflicting severe instant flooding, heavy crew casualties, and high propulsion/steering damage risk!
        /// </summary>
        public ImpactOutcome ApplyTorpedoImpact(ShipSpec attacker, Vector3 hitLocalPos, DeterministicRng rng)
        {
            var outcome = new ImpactOutcome
            {
                ResultType = HitResultType.CitadelPenetration,
                ArmorZone = ArmorZoneType.MainBelt,
                AffectedTurretIndex = -1,
                CausedFlooding = true
            };
            if (IsSunk) return outcome;

            float zNorm = Mathf.Clamp(hitLocalPos.z / Mathf.Max(1f, Spec.lengthMeters * 0.5f), -1f, 1f);
            ShipCompartment comp = zNorm < -0.55f ? ShipCompartment.SternSteering
                : (zNorm > 0.55f ? ShipCompartment.Bow : ShipCompartment.Machinery);
            outcome.HitCompartment = comp;

            // Capital ships have underwater torpedo bulges (0.68x); cruisers/DDs suffer full underwater blast (1.0..1.25x)
            float bulgeMitigation = Spec.displacementTons >= 28000f ? 0.68f : (Spec.displacementTons >= 9000f ? 0.95f : 1.25f);
            float floodAdd = Mathf.Lerp(0.32f, 0.52f, rng.NextFloat01()) * bulgeMitigation;
            FloodingSeverity = Mathf.Clamp01(FloodingSeverity + floodAdd);

            float rawCrew = Mathf.Lerp(185f, 340f, rng.NextFloat01()) * bulgeMitigation;
            int lost = InflictCrewCasualties(comp, rawCrew);
            outcome.CrewLost = lost;
            outcome.DamageDealt = rawCrew * 12f;

            string modNote = "";
            if (comp == ShipCompartment.SternSteering && rng.NextFloat01() < 0.65f)
            {
                SteeringState = ModuleHealthState.Damaged;
                _steeringJamTurns = Mathf.Max(_steeringJamTurns, 2);
                JammedRudderTurnRateDegSec = (rng.NextFloat01() < 0.5f ? -1f : 1f) * 1.4f;
                outcome.AffectedModule = ModuleType.Steering;
                outcome.ModuleDamagedOrDestroyed = true;
                modNote = "、舵机受创卡死!";
            }
            else if (comp == ShipCompartment.Machinery && rng.NextFloat01() < 0.60f)
            {
                PropulsionState = PropulsionState == ModuleHealthState.Operational ? ModuleHealthState.Damaged : ModuleHealthState.Destroyed;
                outcome.AffectedModule = ModuleType.Propulsion;
                outcome.ModuleDamagedOrDestroyed = true;
                modNote = "、水下轮机舱进水降速!";
            }

            CheckLossConditions();
            string sunkTag = IsSunk ? $" 【{LossReasonCN}!!】" : "";
            outcome.LogTextCN = $"[鱼雷命中!] {attacker.displayNameCN} 鱼雷击中 {Spec.displayNameCN} {GetCompartmentNameCN(comp)}，进水+{Mathf.RoundToInt(floodAdd * 100)}%、乘员-{lost}人{modNote}{sunkTag}";
            return outcome;
        }

        private void CheckLossConditions()
        {
            if (IsSunk) return;
            if (FloodingSeverity >= 0.98f)
            {
                IsSunk = true;
                LossReasonCN = "严重进水倾覆沉没";
            }
            else if (CrewPercent < MinOperationalCrewFraction)
            {
                IsSunk = true;
                LossReasonCN = $"乘员伤亡过重 ({Casualties}/{TotalCrew} 无法战斗)，弃舰沉没";
            }
        }

        public void StepOverTime(float dtSim)
        {
            if (DcpCooldownSeconds > 0f)
            {
                DcpCooldownSeconds = Mathf.Max(0f, DcpCooldownSeconds - dtSim);
                DcpCooldownRounds = Mathf.CeilToInt(DcpCooldownSeconds / 18f);
            }
            if (_dcpActiveSeconds > 0f)
            {
                _dcpActiveSeconds = Mathf.Max(0f, _dcpActiveSeconds - dtSim);
                DcpActiveThisTurn = _dcpActiveSeconds > 0f;
            }
            _periodicTickAccum += dtSim;
            if (_periodicTickAccum >= 20.0f)
            {
                _periodicTickAccum -= 20.0f;
                if (_steeringJamTurns > 0)
                {
                    _steeringJamTurns--;
                    if (_steeringJamTurns <= 0 && SteeringState != ModuleHealthState.Destroyed)
                        JammedRudderTurnRateDegSec = 0f;
                }
            }

            if (!IsSunk)
            {
                if (ActiveFires > 0)
                {
                    // Fires steadily incapacitate bridge/superstructure & DCP crew
                    float crewLossPerSec = (TotalCrew * 0.0014f) * ActiveFires;
                    InflictContinuousCrewLoss(ShipCompartment.BridgeSuper, crewLossPerSec * 0.65f * dtSim);
                    InflictContinuousCrewLoss(ShipCompartment.DamageControlRes, crewLossPerSec * 0.35f * dtSim);
                }
                if (FloodingSeverity > 0.01f)
                {
                    float floodCrewLoss = (TotalCrew * 0.0020f) * FloodingSeverity;
                    InflictContinuousCrewLoss(ShipCompartment.Machinery, floodCrewLoss * 0.6f * dtSim);
                    InflictContinuousCrewLoss(ShipCompartment.Bow, floodCrewLoss * 0.4f * dtSim);
                }

                float targetList = _listSign * FloodingSeverity * 18.0f;
                float targetSink = FloodingSeverity * (Spec.draftMeters * 0.38f);
                ListRollDeg = Mathf.MoveTowards(ListRollDeg, targetList, 2.2f * dtSim);
                SinkDepthMeters = Mathf.MoveTowards(SinkDepthMeters, targetSink, 0.35f * dtSim);

                CheckLossConditions();
            }
            else
            {
                // Progressive capsizing and sinking animation (faster if magazine detonated!)
                float capSpeed = WasMagazineDetonated ? 9.5f : 4.2f;
                float sinkSpeed = WasMagazineDetonated ? 1.85f : 0.85f;
                float targetCapsize = _listSign * (WasMagazineDetonated ? 82f : 68f);
                ListRollDeg = Mathf.MoveTowards(ListRollDeg, targetCapsize, capSpeed * dtSim);
                TrimPitchDeg = Mathf.MoveTowards(TrimPitchDeg, WasMagazineDetonated ? 28f : 18f, 2.2f * dtSim);
                SinkDepthMeters = Mathf.MoveTowards(SinkDepthMeters, Spec.draftMeters * 2.9f, sinkSpeed * dtSim);
            }
        }

        private static TurretController FindNearestTurret(TurretController[] turrets, float zFrac, out int turretIdx)
        {
            turretIdx = -1;
            if (turrets == null || turrets.Length == 0) return null;
            TurretController best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < turrets.Length; i++)
            {
                if (turrets[i] == null) continue;
                float d = Mathf.Abs(zFrac - turrets[i].Spec.yFracFromCenter);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = turrets[i];
                    turretIdx = i;
                }
            }
            return best;
        }

        /// <summary>
        /// Evaluates shell impact against specific armor zones and ship compartments,
        /// resolving AP penetration/ricochet/overpen, HE blast/fire, individual turret/propulsion/steering/fire-control
        /// module damage, compartment crew casualties, and magazine detonation.
        /// </summary>
        public ImpactOutcome ApplyShellImpact(
            ShipSpec shooterSpec,
            AmmoType ammoType,
            Vector3 localHitPos,
            Vector3 localVelocityDir,
            float impactAngleDeg,
            float rangeMeters,
            TurretController[] targetTurrets,
            DeterministicRng rng)
        {
            var outcome = new ImpactOutcome
            {
                AffectedModule = ModuleType.Hull,
                AffectedTurretIndex = -1
            };

            if (IsSunk)
            {
                outcome.ResultType = HitResultType.Overpenetration;
                outcome.LogTextCN = $"{Spec.displayNameCN} 已丧失战斗力";
                return outcome;
            }

            // 1. Determine precise hit compartment & armor zone from local 3D hit coordinates
            float halfLen = Mathf.Max(1f, Spec.lengthMeters * 0.5f);
            float zNorm = Mathf.Clamp(localHitPos.z / halfLen, -1f, 1f); // +1 = Bow, -1 = Stern
            float yHeight = localHitPos.y;

            bool isHighSuper = yHeight > Spec.draftMeters * 1.15f && Mathf.Abs(zNorm) < 0.42f;
            bool isBow = zNorm > 0.62f;
            bool isStern = zNorm < -0.62f;
            bool isForeMagZone = zNorm >= 0.22f && zNorm <= 0.62f;
            bool isAftMagZone = zNorm <= -0.22f && zNorm >= -0.62f;
            bool isMachineryZone = Mathf.Abs(zNorm) < 0.22f;
            bool isDeckPlunging = impactAngleDeg > 18.5f || yHeight > Spec.draftMeters * 0.85f;

            ShipCompartment hitComp;
            ArmorZoneType armorZone;
            float baseArmorMm;

            if (isHighSuper)
            {
                hitComp = ShipCompartment.BridgeSuper;
                armorZone = ArmorZoneType.Superstructure;
                baseArmorMm = Spec.superstructureArmorMm;
            }
            else if (isBow)
            {
                hitComp = ShipCompartment.Bow;
                armorZone = ArmorZoneType.ExtremityBelt;
                baseArmorMm = Spec.extremityBeltArmorMm;
            }
            else if (isStern)
            {
                hitComp = ShipCompartment.SternSteering;
                armorZone = ArmorZoneType.SteeringGear;
                baseArmorMm = Spec.extremityBeltArmorMm;
            }
            else if (isForeMagZone || isAftMagZone)
            {
                hitComp = isForeMagZone ? ShipCompartment.ForeTurretMag : ShipCompartment.AftTurretMag;
                // Check if hit directly on turret/barbette height vs magazine deck/belt
                bool hitTurretHeight = yHeight >= Spec.draftMeters * 0.70f && yHeight <= Spec.draftMeters * 1.35f && !isDeckPlunging;
                if (hitTurretHeight)
                {
                    armorZone = ArmorZoneType.TurretBarbette;
                    baseArmorMm = Spec.turretArmorMm;
                }
                else if (isDeckPlunging)
                {
                    armorZone = ArmorZoneType.MagazineDeck;
                    baseArmorMm = Spec.citadelDeckArmorMm;
                }
                else
                {
                    armorZone = ArmorZoneType.MainBelt;
                    baseArmorMm = Spec.beltArmorMm;
                }
            }
            else
            {
                hitComp = ShipCompartment.Machinery;
                armorZone = isDeckPlunging ? ArmorZoneType.ArmoredDeck : ArmorZoneType.MainBelt;
                baseArmorMm = isDeckPlunging ? Spec.deckArmorMm : Spec.beltArmorMm;
            }

            outcome.HitCompartment = hitComp;
            outcome.ArmorZone = armorZone;

            string compCN = GetCompartmentNameCN(hitComp);
            string armorCN = GetArmorZoneNameCN(armorZone);

            // Base crew-casualty scale from shell caliber (380mm ~ 110-210 crew on heavy pen, 203mm ~ 35-65 crew)
            float caliberFactor = Mathf.Pow(shooterSpec.caliberMm / 356f, 1.85f);
            if (shooterSpec.shipClassCN == "驱逐舰") caliberFactor *= 0.65f;

            if (ammoType == AmmoType.HE)
            {
                outcome.ResultType = HitResultType.HEExplosion;
                // HE excels against superstructure & thin extremities, mitigated heavily by main belt/turrets
                float zoneMult = armorZone switch
                {
                    ArmorZoneType.Superstructure => 1.35f,
                    ArmorZoneType.ExtremityBelt => 1.0f,
                    ArmorZoneType.SteeringGear => 0.95f,
                    ArmorZoneType.ArmoredDeck => 0.72f,
                    ArmorZoneType.MagazineDeck => 0.65f,
                    _ => 0.52f
                };
                float armorMit = Mathf.Lerp(1.0f, 0.58f, Mathf.Clamp01(baseArmorMm / 360f));
                // Small HE blast and fragments cannot cause full effects behind heavy armor.
                float lightHeArmorEffect = shooterSpec.shipClassCN == "驱逐舰"
                    ? Mathf.Clamp01(shooterSpec.caliberMm / (6f * Mathf.Max(1f, baseArmorMm))) : 1f;
                float rawCrewLoss = 62f * caliberFactor * zoneMult * armorMit * lightHeArmorEffect * rng.Range(0.75f, 1.25f);
                outcome.CrewLost = InflictCrewCasualties(hitComp, rawCrewLoss);
                outcome.DamageDealt = outcome.CrewLost;

                if (ActiveFires < 3 && rng.NextFloat01() < shooterSpec.heFireChance * lightHeArmorEffect)
                {
                    ActiveFires++;
                    outcome.StartedFire = true;
                }

                string modTag = "";
                if (hitComp == ShipCompartment.SternSteering && rng.NextFloat01() < 0.24f * lightHeArmorEffect)
                {
                    modTag = ApplySteeringHit(rng, ref outcome, allowJam: false);
                }
                else if (hitComp == ShipCompartment.BridgeSuper && rng.NextFloat01() < 0.26f * lightHeArmorEffect)
                {
                    modTag = ApplyFireControlHit(ref outcome);
                }
                else if ((isForeMagZone || isAftMagZone) && rng.NextFloat01() < 0.14f * lightHeArmorEffect)
                {
                    modTag = ApplySpecificTurretHit(targetTurrets, zNorm * 0.5f, rng, ref outcome, allowDestroy: false);
                }

                outcome.LogTextCN = $"{Spec.displayNameCN} {compCN} 遭HE命中，{outcome.CrewLost}名乘员失能" +
                                    (outcome.StartedFire ? " [起火!]" : "") + modTag;
                return outcome;
            }

            // === AP ARMOR PENETRATION PHYSICS ===
            float rangeFactor = Mathf.Clamp(1.24f - (rangeMeters / 30000f) * 0.40f, 0.56f, 1.26f);
            float penMm = shooterSpec.apPenetrationAt15kmMm * rangeFactor;

            float broadsideSin = Mathf.Abs(localVelocityDir.x); // 1 = flat broadside, 0 = bow/stern on
            float obliquityDeg = Mathf.Acos(Mathf.Clamp(broadsideSin, 0.05f, 1f)) * Mathf.Rad2Deg;

            // Steep angling against vertical armor causes ricochet unless overmatching (1.43x rule):
            // - > 60 deg obliquity (bow/stern < 30 deg off LOS): guaranteed ricochet!
            // - 48..60 deg obliquity (tactical angling zone): progressive 35%..90% ricochet chance!
            bool isVerticalArmor = armorZone == ArmorZoneType.MainBelt || armorZone == ArmorZoneType.TurretBarbette || armorZone == ArmorZoneType.ExtremityBelt;
            bool canRicochet = isVerticalArmor && !isDeckPlunging && shooterSpec.caliberMm < baseArmorMm * 1.43f;
            if (canRicochet && obliquityDeg >= 48f)
            {
                float ricoProb = obliquityDeg >= 60f ? 1.0f : Mathf.Lerp(0.35f, 0.90f, (obliquityDeg - 48f) / 12f);
                if (rng.NextFloat01() < ricoProb)
                {
                    outcome.ResultType = HitResultType.Ricochet;
                    outcome.CrewLost = 0;
                    outcome.DamageDealt = 0f;
                    outcome.LogTextCN = $"{Spec.displayNameCN} 摆角防护生效！{armorCN}({Mathf.RoundToInt(baseArmorMm)}mm) 跳弹！(0伤亡)";
                    return outcome;
                }
            }

            float effectiveArmor = isDeckPlunging
                ? baseArmorMm / Mathf.Max(0.24f, Mathf.Sin(impactAngleDeg * Mathf.Deg2Rad))
                : baseArmorMm / Mathf.Max(0.32f, broadsideSin);

            // Shatter / Non-penetration
            if (penMm < effectiveArmor * 0.88f)
            {
                outcome.ResultType = HitResultType.Shatter;
                // Minor spalling casualties only
                int spallLoss = InflictCrewCasualties(hitComp, 6f * caliberFactor * rng.Range(0.4f, 1.1f));
                outcome.CrewLost = spallLoss;
                outcome.DamageDealt = spallLoss;
                outcome.LogTextCN = $"{Spec.displayNameCN} {armorCN}({Mathf.RoundToInt(baseArmorMm)}mm) 未击穿/碎弹 (震伤{spallLoss}人)";
                return outcome;
            }

            // Overpenetration on thin superstructure or thin bow/stern plating
            if ((armorZone == ArmorZoneType.Superstructure || armorZone == ArmorZoneType.ExtremityBelt) &&
                baseArmorMm < 85f && shooterSpec.caliberMm >= 340f)
            {
                outcome.ResultType = HitResultType.Overpenetration;
                outcome.CrewLost = InflictCrewCasualties(hitComp, 26f * caliberFactor * rng.Range(0.75f, 1.2f));
                outcome.DamageDealt = outcome.CrewLost;
                string extra = "";
                if (isBow && yHeight < 4.5f && rng.NextFloat01() < 0.25f)
                {
                    FloodingSeverity = Mathf.Clamp01(FloodingSeverity + 0.12f);
                    outcome.CausedFlooding = true;
                    extra = " [舰艏进水!]";
                }
                else if (hitComp == ShipCompartment.BridgeSuper && rng.NextFloat01() < 0.20f)
                {
                    extra = ApplyFireControlHit(ref outcome);
                }
                outcome.LogTextCN = $"{Spec.displayNameCN} {compCN} 过穿，{outcome.CrewLost}名乘员失能{extra}";
                return outcome;
            }

            // === FULL PENETRATION / CITADEL / MAGAZINE / MODULE HITS ===
            // A. Magazine zone deep penetration (Fore or Aft Magazine)
            if ((isForeMagZone || isAftMagZone) && (armorZone == ArmorZoneType.MagazineDeck || armorZone == ArmorZoneType.MainBelt) && penMm >= effectiveArmor * 1.05f)
            {
                // Historical magazine detonation check!
                // Higher risk when plunging fire penetrates thin magazine deck (e.g. HMS Hood 76mm deck at >13.5km)
                float detChance = Spec.magazineVulnerability;
                if (isDeckPlunging && Spec.citadelDeckArmorMm <= 90f && shooterSpec.caliberMm >= 350f)
                    detChance *= 1.45f; // Plunging AP straight into Hood's magazine
                else if (!isDeckPlunging)
                    detChance *= 0.45f; // Flat belt hits less likely to detonate deep magazine immediately

                if (shooterSpec.caliberMm < 300f) detChance *= 0.20f; // 203mm cruiser shells rarely detonate BB magazines

                if (rng.NextFloat01() < detChance)
                {
                    outcome.ResultType = HitResultType.MagazineDetonation;
                    outcome.AffectedModule = ModuleType.Magazine;
                    outcome.ModuleDamagedOrDestroyed = true;
                    outcome.CausedMagazineDetonation = true;
                    WasMagazineDetonated = true;

                    // Catastrophic crew loss (~92-98% of remaining crew)
                    int before = ActiveCrew;
                    for (int c = 0; c < 7; c++)
                    {
                        float surviveFrac = (c == (int)ShipCompartment.Bow) ? 0.08f : 0.02f;
                        CompartmentActiveCrew[c] = Mathf.FloorToInt(CompartmentActiveCrew[c] * surviveFrac);
                    }
                    outcome.CrewLost = before - ActiveCrew;
                    outcome.DamageDealt = outcome.CrewLost;
                    IsSunk = true;
                    LossReasonCN = $"{compCN}弹药库殉爆！舰体折断沉没";
                    outcome.LogTextCN = $"★★★ {Spec.displayNameCN} {compCN}({Mathf.RoundToInt(baseArmorMm)}mm)被击穿引发弹药库殉爆！！{outcome.CrewLost}名乘员失能，战舰断折沉没！";
                    return outcome;
                }

                // Non-detonating magazine/citadel penetration: heavy casualties + nearby turret hit + flooding/fire
                outcome.ResultType = HitResultType.CitadelPenetration;
                float rawLoss = 165f * caliberFactor * rng.Range(0.85f, 1.20f);
                outcome.CrewLost = InflictCrewCasualties(hitComp, rawLoss);
                outcome.DamageDealt = outcome.CrewLost;

                string modTag = "";
                if (rng.NextFloat01() < 0.55f)
                    modTag += ApplySpecificTurretHit(targetTurrets, zNorm * 0.5f, rng, ref outcome, allowDestroy: true);
                if (ActiveFires < 3 && rng.NextFloat01() < 0.30f)
                {
                    ActiveFires++;
                    outcome.StartedFire = true;
                    modTag += " [弹药舱起火!]";
                }
                if (rng.NextFloat01() < 0.32f)
                {
                    FloodingSeverity = Mathf.Clamp01(FloodingSeverity + 0.18f);
                    outcome.CausedFlooding = true;
                    modTag += " [水线进水!]";
                }
                outcome.LogTextCN = $"{Spec.displayNameCN} {compCN}核心区击穿！{outcome.CrewLost}名乘员失能{modTag}";
                return outcome;
            }

            // B. Direct Turret / Barbette Penetration
            if (armorZone == ArmorZoneType.TurretBarbette)
            {
                outcome.ResultType = HitResultType.Penetration;
                outcome.CrewLost = InflictCrewCasualties(hitComp, 95f * caliberFactor * rng.Range(0.80f, 1.20f));
                outcome.DamageDealt = outcome.CrewLost;
                string modTag = ApplySpecificTurretHit(targetTurrets, zNorm * 0.5f, rng, ref outcome, allowDestroy: true);
                outcome.LogTextCN = $"{Spec.displayNameCN} 炮塔装甲({Mathf.RoundToInt(baseArmorMm)}mm)被击穿！{outcome.CrewLost}名乘员失能{modTag}";
                return outcome;
            }

            // C. Machinery / Citadel Core Penetration (Midship)
            if (isMachineryZone && penMm >= effectiveArmor * 1.02f)
            {
                outcome.ResultType = HitResultType.CitadelPenetration;
                float deckBonus = (isDeckPlunging && Spec.deckArmorMm < 95f && shooterSpec.caliberMm >= 350f) ? 1.25f : 1.0f;
                outcome.CrewLost = InflictCrewCasualties(ShipCompartment.Machinery, 155f * caliberFactor * deckBonus * rng.Range(0.85f, 1.18f));
                outcome.DamageDealt = outcome.CrewLost;

                string modTag = "";
                if (rng.NextFloat01() < 0.52f && PropulsionState != ModuleHealthState.Destroyed)
                {
                    PropulsionState = PropulsionState == ModuleHealthState.Operational ? ModuleHealthState.Damaged : ModuleHealthState.Destroyed;
                    outcome.AffectedModule = ModuleType.Propulsion;
                    outcome.ModuleDamagedOrDestroyed = true;
                    modTag += PropulsionState == ModuleHealthState.Destroyed ? " [轮机重创，航速骤降!]" : " [轮机舱受损，航速降低!]";
                }
                if (rng.NextFloat01() < 0.36f)
                {
                    FloodingSeverity = Mathf.Clamp01(FloodingSeverity + 0.20f);
                    outcome.CausedFlooding = true;
                    modTag += " [轮机舱进水!]";
                }
                outcome.LogTextCN = $"{Spec.displayNameCN} 舯部轮机核心区击穿！{outcome.CrewLost}名乘员失能{modTag}";
                return outcome;
            }

            // D. Stern Steering Gear Penetration
            if (hitComp == ShipCompartment.SternSteering)
            {
                outcome.ResultType = HitResultType.Penetration;
                outcome.CrewLost = InflictCrewCasualties(ShipCompartment.SternSteering, 65f * caliberFactor * rng.Range(0.80f, 1.20f));
                outcome.DamageDealt = outcome.CrewLost;
                string modTag = ApplySteeringHit(rng, ref outcome, allowJam: true);
                if (yHeight < 4.5f && rng.NextFloat01() < 0.34f)
                {
                    FloodingSeverity = Mathf.Clamp01(FloodingSeverity + 0.16f);
                    outcome.CausedFlooding = true;
                    modTag += " [舰艉进水!]";
                }
                outcome.LogTextCN = $"{Spec.displayNameCN} 舰艉舵机舱击穿！{outcome.CrewLost}名乘员失能{modTag}";
                return outcome;
            }

            // E. Standard Armor Penetration
            outcome.ResultType = HitResultType.Penetration;
            outcome.CrewLost = InflictCrewCasualties(hitComp, 88f * caliberFactor * rng.Range(0.80f, 1.18f));
            outcome.DamageDealt = outcome.CrewLost;
            string extraTag = "";
            if (yHeight < 4.0f && rng.NextFloat01() < 0.30f)
            {
                FloodingSeverity = Mathf.Clamp01(FloodingSeverity + 0.15f);
                outcome.CausedFlooding = true;
                extraTag += " [水线进水!]";
            }
            outcome.LogTextCN = $"{Spec.displayNameCN} {compCN} 装甲击穿，{outcome.CrewLost}名乘员失能{extraTag}";
            return outcome;
        }

        private string ApplySpecificTurretHit(TurretController[] targetTurrets, float hitZFrac, DeterministicRng rng, ref ImpactOutcome outcome, bool allowDestroy)
        {
            var t = FindNearestTurret(targetTurrets, hitZFrac, out int tIdx);
            if (t == null || t.HealthState == ModuleHealthState.Destroyed) return "";

            bool destroy = allowDestroy && (t.HealthState == ModuleHealthState.Damaged || rng.NextFloat01() < (0.30f + Spec.reliabilityPenalty));
            t.HealthState = destroy ? ModuleHealthState.Destroyed : ModuleHealthState.Damaged;
            outcome.AffectedModule = ModuleType.Turret;
            outcome.AffectedTurretIndex = tIdx;
            outcome.AffectedTurretName = t.Spec.turretName;
            outcome.ModuleDamagedOrDestroyed = true;
            return destroy ? $" [{t.Spec.turretName} 彻底击毁!!]" : $" [{t.Spec.turretName} 受损瘫痪!]";
        }

        private string ApplySteeringHit(DeterministicRng rng, ref ImpactOutcome outcome, bool allowJam)
        {
            if (SteeringState == ModuleHealthState.Destroyed) return "";
            bool jamNow = allowJam && (SteeringState == ModuleHealthState.Damaged || rng.NextFloat01() < 0.45f);
            if (jamNow)
            {
                SteeringState = ModuleHealthState.Destroyed;
                _steeringJamTurns = 2;
                JammedRudderTurnRateDegSec = (rng.NextFloat01() < 0.5f ? 1f : -1f) * 0.45f;
                outcome.AffectedModule = ModuleType.Steering;
                outcome.ModuleDamagedOrDestroyed = true;
                return " [舵机卡死，无法转向!!]";
            }
            else
            {
                SteeringState = ModuleHealthState.Damaged;
                outcome.AffectedModule = ModuleType.Steering;
                outcome.ModuleDamagedOrDestroyed = true;
                return " [舵机受损，转向迟缓!]";
            }
        }

        private string ApplyFireControlHit(ref ImpactOutcome outcome)
        {
            if (FireControlState == ModuleHealthState.Destroyed) return "";
            FireControlState = FireControlState == ModuleHealthState.Operational ? ModuleHealthState.Damaged : ModuleHealthState.Destroyed;
            outcome.AffectedModule = ModuleType.FireControl;
            outcome.ModuleDamagedOrDestroyed = true;
            return FireControlState == ModuleHealthState.Destroyed ? " [火控指挥仪毁坏，散布大增!]" : " [火控测距受损!]";
        }
    }
}
