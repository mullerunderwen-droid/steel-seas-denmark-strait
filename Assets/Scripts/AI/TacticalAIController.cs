using System.Collections.Generic;
using UnityEngine;
using SteelSeas.Combat;
using SteelSeas.Core;
using SteelSeas.Data;
using SteelSeas.Simulation;

namespace SteelSeas.AI
{
    /// <summary>
    /// Tactical enemy fleet AI operating under IDENTICAL manual spotting & calibration rules:
    /// - Suffers the exact same initial optical rangefinder bias (+-700..1350m) and rough initial lead estimate
    /// - Round 1 fires a ranging/spotting salvo that typically splashes short/over/astern
    /// - Subsequent rounds iteratively bracket using ONLY its own LastSalvoFeedback splash observations + noise
    /// - Plots broadside-opening headings, avoids friendly collisions, and manages Damage Control Party
    /// </summary>
    public class TacticalAIController
    {
        private readonly Dictionary<string, string> _lastTargetByShip = new Dictionary<string, string>();
        private readonly Dictionary<string, SalvoFeedback> _lastConsumedFeedbackByShip = new Dictionary<string, SalvoFeedback>();
        private readonly HashSet<string> _initialLeadSeeded = new HashSet<string>();
        public float RangeNoiseMultiplier = 1.0f;
        public float BracketFactor = 0.72f;

        public string PlanFleetOrders(
            List<ShipController> aiShips,
            List<ShipController> enemyShips,
            DeterministicRng rng,
            int currentRound = 1,
            bool hasAirborneRecon = false,
            BallisticsEngine ballistics = null)
        {
            var aliveEnemies = new List<ShipController>();
            foreach (var e in enemyShips)
                if (e != null && e.IsAlive) aliveEnemies.Add(e);

            if (aliveEnemies.Count == 0) return "敌方无存活目标。";

            var notes = new List<string>();
            bool reconOrderedThisRound = hasAirborneRecon;
            int shipIdx = 0;

            foreach (var ship in aiShips)
            {
                if (ship == null || !ship.IsAlive) continue;
                shipIdx++;

                // 1. Target selection
                ShipController chosenTarget = SelectTarget(ship, aliveEnemies);
                bool switchedTarget = !_lastTargetByShip.TryGetValue(ship.Spec.shipId, out var prevTgt) || prevTgt != chosenTarget.Spec.shipId;
                _lastTargetByShip[ship.Spec.shipId] = chosenTarget.Spec.shipId;

                ship.CurrentOrder.targetShipId = chosenTarget.Spec.shipId;
                ship.UpdateFireControlSolution(chosenTarget.Spec.shipId, rng);

                Vector3 toTarget = chosenTarget.Kinematics.Position - ship.Kinematics.Position;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;
                float bearingToTarget = NavalPhysics.DirectionToHeadingDeg(toTarget);

                // 2. Tactical heading: DD aggressive zig-zag torpedo run, cruisers/BB broadside or all-forward angle
                bool isDestroyer = ship.Spec.shipClassCN == "驱逐舰";
                float preferredRange = ship.Spec.shipClassCN switch
                {
                    "驱逐舰" => 6800f,
                    "轻巡洋舰" => 10200f,
                    "重巡洋舰" => 12400f,
                    "袖珍战列舰" => 12200f,
                    _ => 11800f
                };
                bool allForwardGuns = ship.Spec.turrets != null && ship.Spec.turrets.Count > 0 && ship.Spec.turrets.TrueForAll(t => !t.isAftFacing);
                float angleOff = allForwardGuns ? 38f : 72f;
                if (isDestroyer)
                {
                    // Destroyers weave sharply (±26°) while closing for a torpedo spread
                    float zigSign = ((currentRound + shipIdx) % 2 == 0) ? 1f : -1f;
                    angleOff = dist > preferredRange ? (26f * zigSign) : (78f * zigSign);
                    if (ship.Damage.CrewPercent < 0.55f) angleOff = 135f * zigSign;
                }
                else
                {
                    if (dist > preferredRange + 2200f) angleOff = allForwardGuns ? 28f : 48f;
                    else if (dist < preferredRange - 3500f) angleOff = allForwardGuns ? 55f : 115f;
                    if (ship.Damage.CrewPercent < 0.42f) angleOff = allForwardGuns ? 62f : 126f;
                }

                float desiredHeading;
                if (isDestroyer)
                {
                    desiredHeading = (bearingToTarget + angleOff + 360f) % 360f;
                }
                else
                {
                    float candA = (bearingToTarget + angleOff) % 360f;
                    float candB = (bearingToTarget - angleOff + 360f) % 360f;
                    desiredHeading = Mathf.Abs(Mathf.DeltaAngle(ship.Kinematics.HeadingDeg, candA))
                        <= Mathf.Abs(Mathf.DeltaAngle(ship.Kinematics.HeadingDeg, candB)) ? candA : candB;
                }

                // 3. Friendly collision avoidance repulsion
                foreach (var ally in aiShips)
                {
                    if (ally == null || ally == ship || !ally.IsAlive) continue;
                    Vector3 fromAlly = ship.Kinematics.Position - ally.Kinematics.Position;
                    fromAlly.y = 0f;
                    float dAlly = fromAlly.magnitude;
                    if (dAlly < 680f && dAlly > 1f)
                    {
                        float avoidHeading = NavalPhysics.DirectionToHeadingDeg(fromAlly);
                        desiredHeading = Mathf.LerpAngle(desiredHeading, avoidHeading, Mathf.Clamp01((680f - dAlly) / 520f));
                    }
                }

                ship.CurrentOrder.targetHeadingDeg = (desiredHeading + 360f) % 360f;
                ship.CurrentOrder.throttleStep = (isDestroyer || ship.Damage.CrewPercent < 0.45f) ? 4 : 3;

                // 4. Smart Damage Control activation
                ship.CurrentOrder.activateDamageControl =
                    ship.Damage.CanActivateDamageControl &&
                    (ship.Damage.ActiveFires >= 2 || ship.Damage.FloodingSeverity >= 0.18f || ship.Damage.IsSteeringJammed || ship.Damage.SteeringState == ModuleHealthState.Damaged);

                // 5. Tactical consumables: Torpedoes, Catapult Recon Plane, Smoke Screen
                ship.CurrentOrder.launchTorpedoAuthorized = false;
                ship.CurrentOrder.launchReconAuthorized = false;
                ship.CurrentOrder.deploySmokeAuthorized = false;

                if (dist <= 6500f && ship.CanLaunchTorpedoesAt(chosenTarget, out float torpBrg, out _))
                {
                    ship.CurrentOrder.launchTorpedoAuthorized = true;
                    ship.CurrentOrder.torpedoAimBearingDeg = torpBrg;
                }

                if (!reconOrderedThisRound && currentRound <= 2 && ship.ReconPlanesRemaining > 0)
                {
                    ship.CurrentOrder.launchReconAuthorized = true;
                    reconOrderedThisRound = true;
                }

                if (ship.SmokeChargesRemaining > 0 &&
                    (ship.Damage.CrewPercent < 0.75f || (isDestroyer && ship.TorpedoCooldownRounds >= 2)))
                {
                    ship.CurrentOrder.deploySmokeAuthorized = true;
                }

                // 6. Ammo selection & splash-spotting calibration
                ConfigureAmmoAndFireControl(ship, chosenTarget, toTarget, dist, switchedTarget, rng);

                // 7. Authorize fire if at least 1 turret is ready, in firing arc, and no ranging salvo is still airborne
                Vector3 aimPt = ship.ComputeAimWorldPoint(chosenTarget, out _);
                int readyTurrets = ship.GetReadyTurretCount(aimPt);
                bool waitForSplash = ballistics != null && ballistics.HasAirborneSalvoFrom(ship);
                ship.CurrentOrder.fireAuthorized = !waitForSplash && readyTurrets > 0 && dist <= ship.Spec.maxRangeMeters;

                string modeTag = ship.CurrentOrder.salvoMode == SalvoMode.HalfSalvo ? "半齐射校射" : "全齐射锁定";
                string extra = "";
                if (ship.CurrentOrder.launchTorpedoAuthorized) extra += "+鱼雷齐射";
                if (ship.CurrentOrder.launchReconAuthorized) extra += "+弹射侦察机";
                if (ship.CurrentOrder.deploySmokeAuthorized) extra += "+施放烟幕";

                notes.Add($"{ship.Spec.displayNameCN} 转向 {Mathf.RoundToInt(ship.CurrentOrder.targetHeadingDeg)}°" +
                          (ship.CurrentOrder.fireAuthorized ? $"，{modeTag} {chosenTarget.Spec.displayNameCN}" : "，机动装填中") + extra);
            }

            return string.Join("；", notes);
        }

        /// <summary>
        /// Friendly escort coordinated fire & formation assist for non-selected player ships.
        /// Uses the exact same fair manual splash-spotting rules as Player & Enemy AI,
        /// respects any manual steering/aiming the player already did for that ship this turn,
        /// and ensures friendly escorts actively support the flagship instead of sitting idle.
        /// </summary>
        public string PlanFriendlyEscortAssist(
            ShipController escort,
            ShipController flagship,
            ShipController preferredTarget,
            List<ShipController> friendlyFleet,
            List<ShipController> enemyFleet,
            DeterministicRng rng,
            BallisticsEngine ballistics = null)
        {
            if (escort == null || !escort.IsAlive || escort == flagship) return null;

            var aliveEnemies = new List<ShipController>();
            foreach (var e in enemyFleet)
                if (e != null && e.IsAlive) aliveEnemies.Add(e);
            if (aliveEnemies.Count == 0) return null;

            // Choose target: honor preferred flagship target if alive & in range, else pick best enemy
            ShipController chosenTarget = null;
            if (escort.CurrentOrder.manuallyAimedOrFiredThisTurn && !string.IsNullOrEmpty(escort.CurrentOrder.targetShipId))
            {
                foreach (var e in aliveEnemies)
                    if (e.Spec.shipId == escort.CurrentOrder.targetShipId) { chosenTarget = e; break; }
            }
            if (chosenTarget == null && preferredTarget != null && preferredTarget.IsAlive)
            {
                float dPref = Vector3.Distance(escort.Kinematics.Position, preferredTarget.Kinematics.Position);
                if (dPref <= escort.Spec.maxRangeMeters * 1.05f)
                    chosenTarget = preferredTarget;
            }
            if (chosenTarget == null)
                chosenTarget = SelectTarget(escort, aliveEnemies);

            bool switchedTarget = !_lastTargetByShip.TryGetValue(escort.Spec.shipId, out var prevTgt) || prevTgt != chosenTarget.Spec.shipId;
            _lastTargetByShip[escort.Spec.shipId] = chosenTarget.Spec.shipId;

            Vector3 toTarget = chosenTarget.Kinematics.Position - escort.Kinematics.Position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            float bearingToTarget = NavalPhysics.DirectionToHeadingDeg(toTarget);

            // 1. Escort steering (respects recent manual player helm orders for 18s!)
            if (!escort.CurrentOrder.manuallySteeredThisTurn && escort.CurrentOrder.manualHelmHoldTimer <= 0.05f)
            {
                bool isDD = escort.Spec.shipClassCN == "驱逐舰";
                float prefRange = isDD ? 7000f : (escort.Spec.caliberMm >= 280f ? 11800f : 10200f);
                bool allForward = escort.Spec.turrets != null && escort.Spec.turrets.Count > 0 && escort.Spec.turrets.TrueForAll(t => !t.isAftFacing);
                float angleOff = allForward ? 36f : (isDD && dist > prefRange ? 30f : 70f);
                if (!isDD && dist > prefRange + 2200f) angleOff = allForward ? 26f : 48f;
                else if (dist < prefRange - 3200f) angleOff = allForward ? 55f : 112f;

                float candA = (bearingToTarget + angleOff) % 360f;
                float candB = (bearingToTarget - angleOff + 360f) % 360f;
                float desiredHeading = Mathf.Abs(Mathf.DeltaAngle(escort.Kinematics.HeadingDeg, candA))
                    <= Mathf.Abs(Mathf.DeltaAngle(escort.Kinematics.HeadingDeg, candB)) ? candA : candB;

                foreach (var ally in friendlyFleet)
                {
                    if (ally == null || ally == escort || !ally.IsAlive) continue;
                    Vector3 fromAlly = escort.Kinematics.Position - ally.Kinematics.Position;
                    fromAlly.y = 0f;
                    float dAlly = fromAlly.magnitude;
                    if (dAlly < 680f && dAlly > 1f)
                    {
                        float avoidHdg = NavalPhysics.DirectionToHeadingDeg(fromAlly);
                        desiredHeading = Mathf.LerpAngle(desiredHeading, avoidHdg, Mathf.Clamp01((680f - dAlly) / 500f));
                    }
                }
                escort.CurrentOrder.targetHeadingDeg = (desiredHeading + 360f) % 360f;
                escort.CurrentOrder.throttleStep = isDD ? 4 : 3;
            }

            // 2. Smart Damage Control for escort
            if (escort.Damage.CanActivateDamageControl &&
                (escort.Damage.ActiveFires >= 2 || escort.Damage.FloodingSeverity >= 0.20f || escort.Damage.IsSteeringJammed))
            {
                escort.CurrentOrder.activateDamageControl = true;
            }

            // 3. Coordinated firing (only if player didn't manually aim/authorize this escort this turn)
            if (!escort.CurrentOrder.manuallyAimedOrFiredThisTurn)
            {
                escort.CurrentOrder.targetShipId = chosenTarget.Spec.shipId;
                escort.UpdateFireControlSolution(chosenTarget.Spec.shipId, rng);
                ConfigureAmmoAndFireControl(escort, chosenTarget, toTarget, dist, switchedTarget, rng);

                Vector3 aimPt = escort.ComputeAimWorldPoint(chosenTarget, out _);
                int readyTurrets = escort.GetReadyTurretCount(aimPt);
                bool waitForSplash = ballistics != null && ballistics.HasAirborneSalvoFrom(escort);
                escort.CurrentOrder.fireAuthorized = !waitForSplash && readyTurrets > 0 && dist <= escort.Spec.maxRangeMeters;

                if (!escort.CurrentOrder.launchTorpedoAuthorized && dist <= 6500f &&
                    escort.CanLaunchTorpedoesAt(chosenTarget, out float torpBrg, out _))
                {
                    escort.CurrentOrder.launchTorpedoAuthorized = true;
                    escort.CurrentOrder.torpedoAimBearingDeg = torpBrg;
                }
            }

            if (escort.CurrentOrder.fireAuthorized || escort.CurrentOrder.launchTorpedoAuthorized)
            {
                string act = escort.CurrentOrder.fireAuthorized ? "协同主炮齐射" : "";
                if (escort.CurrentOrder.launchTorpedoAuthorized)
                    act = string.IsNullOrEmpty(act) ? "协同鱼雷齐射" : act + "+鱼雷";
                return $"{escort.Spec.displayNameCN} {act} → {chosenTarget.Spec.displayNameCN}";
            }
            return null;
        }

        private void ConfigureAmmoAndFireControl(
            ShipController ship,
            ShipController chosenTarget,
            Vector3 toTarget,
            float dist,
            bool switchedTarget,
            DeterministicRng rng)
        {
            if (ship.Spec.caliberMm < 250f && chosenTarget.Spec.beltArmorMm > 220f)
                ship.CurrentOrder.ammoType = AmmoType.HE;
            else
                ship.CurrentOrder.ammoType = rng.NextFloat01() < 0.82f ? AmmoType.AP : AmmoType.HE;

            var fb = ship.LastSalvoFeedback;
            bool hasValidFeedback = !switchedTarget && fb != null && fb.targetName == chosenTarget.Spec.displayNameCN;

            if (switchedTarget)
            {
                _initialLeadSeeded.Remove(ship.Spec.shipId);
                _lastConsumedFeedbackByShip.Remove(ship.Spec.shipId);
            }

            if (!hasValidFeedback)
            {
                // Seed initial rough lead only ONCE per target engagement (never overwrite every 2.2s real-time tick!)
                if (!_initialLeadSeeded.Contains(ship.Spec.shipId))
                {
                    _initialLeadSeeded.Add(ship.Spec.shipId);
                    Vector3 losDir = toTarget.sqrMagnitude > 1f ? toTarget.normalized : ship.transform.forward;
                    Vector3 rightDir = Vector3.Cross(Vector3.up, losDir).normalized;
                    Vector3 tgtVel = NavalPhysics.HeadingToDirection(chosenTarget.Kinematics.HeadingDeg) * chosenTarget.Kinematics.SpeedMps;
                    float roughCrossSpeed = Vector3.Dot(tgtVel, rightDir);
                    float roughFlightT = Mathf.Clamp(dist / 780f, 8f, 22f);
                    float roughLeadDeg = Mathf.Atan2(roughCrossSpeed * roughFlightT * rng.Range(0.25f, 0.65f), Mathf.Max(2000f, dist)) * Mathf.Rad2Deg;

                    ship.CurrentOrder.rangeOffsetMeters = Mathf.Clamp(rng.NextGaussian() * 220f, -600f, 600f);
                    ship.CurrentOrder.aimBearingOffsetDeg = Mathf.Clamp(roughLeadDeg + rng.NextGaussian() * 0.65f, -10f, 10f);
                    ship.CurrentOrder.salvoMode = SalvoMode.HalfSalvo;
                }
            }
            else if (!_lastConsumedFeedbackByShip.TryGetValue(ship.Spec.shipId, out var prevFb) || !ReferenceEquals(prevFb, fb))
            {
                // Consume each splash-spotting report EXACTLY ONCE in real-time combat!
                _lastConsumedFeedbackByShip[ship.Spec.shipId] = fb;

                float rangeNoise = Mathf.Lerp(210f, 55f, ship.FireControlSolution) * Mathf.Clamp(RangeNoiseMultiplier, 0.4f, 1.8f);
                float brgNoise = Mathf.Lerp(0.38f, 0.10f, ship.FireControlSolution) * Mathf.Clamp(RangeNoiseMultiplier, 0.4f, 1.8f);
                float bf = Mathf.Clamp(BracketFactor, 0.40f, 0.92f);

                if (fb.hits == 0)
                {
                    ship.CurrentOrder.rangeOffsetMeters = Mathf.Clamp(
                        ship.CurrentOrder.rangeOffsetMeters - fb.avgRangeErrorMeters * bf + rng.NextGaussian() * rangeNoise,
                        -2800f, 2800f
                    );
                    ship.CurrentOrder.aimBearingOffsetDeg = Mathf.Clamp(
                        ship.CurrentOrder.aimBearingOffsetDeg - fb.avgBearingErrorDeg * Mathf.Min(0.92f, bf + 0.03f) + rng.NextGaussian() * brgNoise,
                        -12f, 12f
                    );
                }
                else
                {
                    ship.CurrentOrder.rangeOffsetMeters = Mathf.Clamp(
                        ship.CurrentOrder.rangeOffsetMeters - fb.avgRangeErrorMeters * 0.35f + rng.NextGaussian() * (rangeNoise * 0.55f),
                        -2800f, 2800f
                    );
                    ship.CurrentOrder.aimBearingOffsetDeg = Mathf.Clamp(
                        ship.CurrentOrder.aimBearingOffsetDeg - fb.avgBearingErrorDeg * 0.40f + rng.NextGaussian() * (brgNoise * 0.55f),
                        -12f, 12f
                    );
                }

                ship.CurrentOrder.salvoMode = (fb.hits > 0 || fb.isStraddle || Mathf.Abs(fb.avgRangeErrorMeters) < 420f)
                    ? SalvoMode.FullSalvo
                    : SalvoMode.HalfSalvo;
            }
        }

        private ShipController SelectTarget(ShipController aiShip, List<ShipController> aliveEnemies)
        {
            ShipController best = aliveEnemies[0];
            float bestScore = float.MinValue;
            foreach (var e in aliveEnemies)
            {
                float dist = Vector3.Distance(aiShip.Kinematics.Position, e.Kinematics.Position);
                float score = (25000f - dist) * 0.001f;
                score += (1f - e.Damage.CrewPercent) * 4.0f;
                if (aiShip.Spec.caliberMm >= 340f && e.Spec.caliberMm >= 340f) score += 2.2f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = e;
                }
            }
            return best;
        }
    }
}
