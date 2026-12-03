using System.Collections.Generic;
using UnityEngine;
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
        public float RangeNoiseMultiplier = 1.0f;
        public float BracketFactor = 0.72f;

        public string PlanFleetOrders(
            List<ShipController> aiShips,
            List<ShipController> enemyShips,
            DeterministicRng rng)
        {
            var aliveEnemies = new List<ShipController>();
            foreach (var e in enemyShips)
                if (e != null && e.IsAlive) aliveEnemies.Add(e);

            if (aliveEnemies.Count == 0) return "敌方无存活目标。";

            var notes = new List<string>();
            foreach (var ship in aiShips)
            {
                if (ship == null || !ship.IsAlive) continue;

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

                // 2. Tactical heading: adapt preferred range & broadside/bow angle by ship class & all-forward layout!
                float preferredRange = ship.Spec.shipClassCN switch
                {
                    "驱逐舰" => 8600f,
                    "轻巡洋舰" => 10400f,
                    "重巡洋舰" => 12600f,
                    "袖珍战列舰" => 12200f,
                    _ => 11800f
                };
                bool allForwardGuns = ship.Spec.turrets != null && ship.Spec.turrets.Count > 0 && ship.Spec.turrets.TrueForAll(t => !t.isAftFacing);
                float angleOff = allForwardGuns ? 38f : 72f;
                if (dist > preferredRange + 2200f) angleOff = allForwardGuns ? 28f : 48f;
                else if (dist < preferredRange - 3500f) angleOff = allForwardGuns ? 55f : 115f;
                if (ship.Damage.CrewPercent < 0.42f) angleOff = allForwardGuns ? 62f : 126f;

                float candA = (bearingToTarget + angleOff) % 360f;
                float candB = (bearingToTarget - angleOff + 360f) % 360f;
                float desiredHeading = Mathf.Abs(Mathf.DeltaAngle(ship.Kinematics.HeadingDeg, candA))
                    <= Mathf.Abs(Mathf.DeltaAngle(ship.Kinematics.HeadingDeg, candB)) ? candA : candB;

                // 3. Friendly collision avoidance repulsion
                foreach (var ally in aiShips)
                {
                    if (ally == null || ally == ship || !ally.IsAlive) continue;
                    Vector3 fromAlly = ship.Kinematics.Position - ally.Kinematics.Position;
                    fromAlly.y = 0f;
                    float dAlly = fromAlly.magnitude;
                    if (dAlly < 650f && dAlly > 1f)
                    {
                        float avoidHeading = NavalPhysics.DirectionToHeadingDeg(fromAlly);
                        desiredHeading = Mathf.LerpAngle(desiredHeading, avoidHeading, Mathf.Clamp01((650f - dAlly) / 500f));
                    }
                }

                ship.CurrentOrder.targetHeadingDeg = (desiredHeading + 360f) % 360f;
                ship.CurrentOrder.throttleStep = ship.Damage.CrewPercent < 0.38f ? 4 : 3;

                // 4. Smart Damage Control activation
                ship.CurrentOrder.activateDamageControl =
                    ship.Damage.CanActivateDamageControl &&
                    (ship.Damage.ActiveFires >= 2 || ship.Damage.FloodingSeverity >= 0.18f || ship.Damage.IsSteeringJammed || ship.Damage.SteeringState == ModuleHealthState.Damaged);

                // 5. Ammo selection
                if (ship.Spec.caliberMm < 250f && chosenTarget.Spec.beltArmorMm > 220f)
                    ship.CurrentOrder.ammoType = AmmoType.HE;
                else
                    ship.CurrentOrder.ammoType = rng.NextFloat01() < 0.82f ? AmmoType.AP : AmmoType.HE;

                // 6. Realistic multi-round splash spotting calibration (identical rules to Player!)
                var fb = ship.LastSalvoFeedback;
                bool hasValidFeedback = !switchedTarget && fb != null && fb.targetName == chosenTarget.Spec.displayNameCN;

                if (!hasValidFeedback)
                {
                    // First ranging salvo against this target: rough visual lead guess with large error (40%-65% off),
                    // and zero knowledge of its own optical rangefinder bias!
                    Vector3 losDir = toTarget.sqrMagnitude > 1f ? toTarget.normalized : ship.transform.forward;
                    Vector3 rightDir = Vector3.Cross(Vector3.up, losDir).normalized;
                    Vector3 tgtVel = NavalPhysics.HeadingToDirection(chosenTarget.Kinematics.HeadingDeg) * chosenTarget.Kinematics.SpeedMps;
                    float roughCrossSpeed = Vector3.Dot(tgtVel, rightDir);
                    float roughFlightT = Mathf.Clamp(dist / 780f, 8f, 22f);
                    float roughLeadDeg = Mathf.Atan2(roughCrossSpeed * roughFlightT * rng.Range(0.25f, 0.65f), Mathf.Max(2000f, dist)) * Mathf.Rad2Deg;

                    ship.CurrentOrder.rangeOffsetMeters = Mathf.Clamp(rng.NextGaussian() * 220f, -600f, 600f);
                    ship.CurrentOrder.aimBearingOffsetDeg = Mathf.Clamp(roughLeadDeg + rng.NextGaussian() * 0.65f, -10f, 10f);
                    ship.CurrentOrder.salvoMode = SalvoMode.HalfSalvo; // Realistic ranging half-salvo on first shot!
                }
                else
                {
                    // Bracket using last salvo's observed water splashes + human observation noise scaled by scenario difficulty
                    float rangeNoise = Mathf.Lerp(210f, 55f, ship.FireControlSolution) * Mathf.Clamp(RangeNoiseMultiplier, 0.4f, 1.8f);
                    float brgNoise = Mathf.Lerp(0.38f, 0.10f, ship.FireControlSolution) * Mathf.Clamp(RangeNoiseMultiplier, 0.4f, 1.8f);
                    float bf = Mathf.Clamp(BracketFactor, 0.40f, 0.92f);

                    if (fb.hits == 0)
                    {
                        // Ladder-bracket observed range & bearing error according to AI skill tier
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
                        // Target hit! Keep tight tracking with slight adjustment for target movement
                        ship.CurrentOrder.rangeOffsetMeters = Mathf.Clamp(
                            ship.CurrentOrder.rangeOffsetMeters - fb.avgRangeErrorMeters * 0.35f + rng.NextGaussian() * (rangeNoise * 0.55f),
                            -2800f, 2800f
                        );
                        ship.CurrentOrder.aimBearingOffsetDeg = Mathf.Clamp(
                            ship.CurrentOrder.aimBearingOffsetDeg - fb.avgBearingErrorDeg * 0.40f + rng.NextGaussian() * (brgNoise * 0.55f),
                            -12f, 12f
                        );
                    }

                    // Once straddling or hitting, switch to Full Salvo!
                    ship.CurrentOrder.salvoMode = (fb.hits > 0 || fb.isStraddle || Mathf.Abs(fb.avgRangeErrorMeters) < 420f)
                        ? SalvoMode.FullSalvo
                        : SalvoMode.HalfSalvo;
                }

                // 7. Authorize fire if at least 1 turret is ready and in firing arc
                Vector3 aimPt = ship.ComputeAimWorldPoint(chosenTarget, out _);
                int readyTurrets = ship.GetReadyTurretCount(aimPt);
                ship.CurrentOrder.fireAuthorized = readyTurrets > 0 && dist <= ship.Spec.maxRangeMeters;

                string modeTag = ship.CurrentOrder.salvoMode == SalvoMode.HalfSalvo ? "半齐射校射" : "全齐射锁定";
                notes.Add($"{ship.Spec.displayNameCN} 转向 {Mathf.RoundToInt(ship.CurrentOrder.targetHeadingDeg)}°" +
                          (ship.CurrentOrder.fireAuthorized ? $"，{modeTag} {chosenTarget.Spec.displayNameCN}" : "，机动装填中"));
            }

            return string.Join("；", notes);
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
