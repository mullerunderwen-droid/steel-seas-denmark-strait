using System.Collections.Generic;
using UnityEngine;
using SteelSeas.Core;
using SteelSeas.Data;
using SteelSeas.Simulation;

namespace SteelSeas.Combat
{
    public class ActiveShell
    {
        public int SalvoId;
        public ShipController Shooter;
        public ShipController IntendedTarget;
        public AmmoType Ammo;
        public Vector3 Origin;
        public Vector3 InitialVelocity;
        public Vector3 CurrentPos;
        public Vector3 PrevPos;
        public float ElapsedSimTime;
        public float EstimatedFlightTime;
        public float PlannedRangeMeters;
        public Vector3 PlannedAimPoint;
        public bool Finished;
        public GameObject VisualGo;
    }

    public class SalvoTracker
    {
        public int SalvoId;
        public int RoundNumber;
        public ShipController Shooter;
        public ShipController Target;
        public int TotalShells;
        public int ResolvedShells;
        public int Hits;
        public int Citadels;
        public int Ricochets;
        public int TotalCrewCasualties;
        public int ShortCount;
        public int OverCount;
        public float SumRangeError;
        public float SumLateralError;
        public float SumAlongCourseError;
        public float SumBearingErrorDeg;
    }

    /// <summary>
    /// Manages all airborne naval shells, stepped strictly on the unified simulation clock `dtSim`.
    /// </summary>
    public class BallisticsEngine : MonoBehaviour
    {
        public delegate void ShellImpactDelegate(ActiveShell shell, ShipController hitShip, Vector3 hitPos, ImpactOutcome? outcome);
        public delegate void SalvoCompleteDelegate(SalvoFeedback feedback, ShipController shooter);

        public event ShellImpactDelegate OnShellImpact;
        public event SalvoCompleteDelegate OnSalvoComplete;

        public readonly List<ActiveShell> ActiveShells = new List<ActiveShell>();
        private readonly Dictionary<int, SalvoTracker> _trackers = new Dictionary<int, SalvoTracker>();
        private int _nextSalvoId = 1;
        public Material ShellBaseMaterial;
        private Material _apShellMat;
        private Material _heShellMat;

        public bool HasAirborneShells => ActiveShells.Count > 0;

        public ActiveShell GetPrimaryTrackedShell(Faction preferredFaction)
        {
            for (int i = 0; i < ActiveShells.Count; i++)
                if (!ActiveShells[i].Finished && ActiveShells[i].Shooter.Spec.faction == preferredFaction)
                    return ActiveShells[i];
            return ActiveShells.Count > 0 ? ActiveShells[0] : null;
        }

        private void EnsureShellMaterials()
        {
            if (_apShellMat != null) return;
            if (ShellBaseMaterial != null)
            {
                _apShellMat = new Material(ShellBaseMaterial) { color = new Color(1.0f, 0.90f, 0.52f, 1f) };
                _heShellMat = new Material(ShellBaseMaterial) { color = new Color(1.0f, 0.50f, 0.16f, 1f) };
                return;
            }
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/InternalErrorShader");
            _apShellMat = new Material(unlit) { color = new Color(1.0f, 0.88f, 0.55f) };
            _heShellMat = new Material(unlit) { color = new Color(1.0f, 0.52f, 0.18f) };
        }

        public int FireSalvo(
            ShipController shooter,
            ShipController target,
            Vector3 aimWorldPoint,
            int roundNumber,
            DeterministicRng rng,
            out List<Vector3> firedMuzzles)
        {
            EnsureShellMaterials();
            firedMuzzles = new List<Vector3>();

            var readyTurrets = new List<TurretController>();
            foreach (var t in shooter.Turrets)
            {
                if (t.HealthState != ModuleHealthState.Operational) continue;
                if (t.ReloadRemainingSeconds > 0.05f) continue;
                if (!t.CheckWorldPointInArc(shooter.transform, aimWorldPoint)) continue;
                readyTurrets.Add(t);
            }

            if (readyTurrets.Count == 0) return 0;

            int turretsToFire = shooter.CurrentOrder.salvoMode == SalvoMode.HalfSalvo
                ? Mathf.Max(1, readyTurrets.Count / 2)
                : readyTurrets.Count;

            int salvoId = _nextSalvoId++;
            var tracker = new SalvoTracker
            {
                SalvoId = salvoId,
                RoundNumber = roundNumber,
                Shooter = shooter,
                Target = target
            };

            float rangeMeters = Vector3.Distance(shooter.Kinematics.Position, aimWorldPoint);
            float rangeScale = Mathf.Clamp(rangeMeters / 15000f, 0.45f, 1.35f);
            float solMult = Mathf.Lerp(1.30f, 0.76f, shooter.FireControlSolution);
            float dmgPenalty = shooter.Damage.GetDispersionPenaltyMultiplier();
            float stabilityMult = shooter.GetGunneryStabilityMultiplier();
            float dispRadius = shooter.Spec.baseDispersionMetersAt15km * rangeScale * solMult * dmgPenalty * stabilityMult;

            Vector3 toAim = aimWorldPoint - shooter.Kinematics.Position;
            toAim.y = 0f;
            Vector3 losDir = toAim.sqrMagnitude > 1f ? toAim.normalized : shooter.transform.forward;
            Vector3 rightDir = Vector3.Cross(Vector3.up, losDir).normalized;

            int totalShells = 0;
            for (int ti = 0; ti < turretsToFire; ti++)
            {
                var turret = readyTurrets[ti];
                var muzzles = turret.GetMuzzleWorldPositions(shooter.transform);
                turret.ConsumeSalvoReload();

                for (int gi = 0; gi < muzzles.Count; gi++)
                {
                    Vector3 muzzle = muzzles[gi];
                    firedMuzzles.Add(muzzle);

                    // Realistic naval dispersion ellipse (wider along range, tighter laterally)
                    float errRange = Mathf.Clamp(rng.NextGaussian() * dispRadius * 0.65f, -dispRadius * 1.75f, dispRadius * 1.75f);
                    float errLat = Mathf.Clamp(rng.NextGaussian() * dispRadius * 0.36f, -dispRadius * 1.25f, dispRadius * 1.25f);
                    Vector3 shellTarget = aimWorldPoint + losDir * errRange + rightDir * errLat;
                    shellTarget.y = 0f;

                    var sol = NavalPhysics.SolveBallistics(muzzle, shellTarget, shooter.Spec.muzzleVelocityMps);
                    if (!sol.Valid) continue;

                    var shell = new ActiveShell
                    {
                        SalvoId = salvoId,
                        Shooter = shooter,
                        IntendedTarget = target,
                        Ammo = shooter.CurrentOrder.ammoType,
                        Origin = muzzle,
                        InitialVelocity = sol.InitialVelocity,
                        CurrentPos = muzzle,
                        PrevPos = muzzle,
                        ElapsedSimTime = 0f,
                        EstimatedFlightTime = sol.FlightTimeSeconds,
                        PlannedRangeMeters = Vector3.Distance(muzzle, shellTarget),
                        PlannedAimPoint = aimWorldPoint,
                        VisualGo = CreateShellVisual(shooter.CurrentOrder.ammoType, shooter.Spec.caliberMm)
                    };
                    shell.VisualGo.transform.position = muzzle;
                    ActiveShells.Add(shell);
                    totalShells++;
                }
            }

            if (totalShells > 0)
            {
                tracker.TotalShells = totalShells;
                _trackers[salvoId] = tracker;
            }
            return totalShells;
        }

        private GameObject CreateShellVisual(AmmoType ammo, float caliberMm)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = ammo == AmmoType.AP ? "Shell_AP" : "Shell_HE";
            Destroy(go.GetComponent<Collider>());
            float scale = caliberMm >= 340f ? 2.6f : 1.85f;
            go.transform.localScale = new Vector3(scale * 0.65f, scale * 2.3f, scale * 0.65f);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = ammo == AmmoType.AP ? _apShellMat : _heShellMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.72f;
            tr.startWidth = scale * 0.95f;
            tr.endWidth = 0.18f;
            tr.sharedMaterial = mr.sharedMaterial;
            tr.startColor = ammo == AmmoType.AP ? new Color(1f, 0.92f, 0.65f, 0.95f) : new Color(1f, 0.60f, 0.25f, 0.95f);
            tr.endColor = new Color(0.8f, 0.8f, 0.85f, 0.0f);
            return go;
        }

        public void StepShells(float dtSim, List<ShipController> allShips, DeterministicRng rng)
        {
            for (int i = ActiveShells.Count - 1; i >= 0; i--)
            {
                var sh = ActiveShells[i];
                sh.PrevPos = sh.CurrentPos;
                sh.ElapsedSimTime += dtSim;
                sh.CurrentPos = NavalPhysics.EvaluateShellPosition(sh.Origin, sh.InitialVelocity, sh.ElapsedSimTime);

                Vector3 seg = sh.CurrentPos - sh.PrevPos;
                float segLen = seg.magnitude;
                if (sh.VisualGo != null && segLen > 0.01f)
                {
                    sh.VisualGo.transform.position = sh.CurrentPos;
                    sh.VisualGo.transform.up = seg / segLen;
                }

                // 1. Check collision against any enemy ship's oriented hull + superstructure boxes
                ShipController hitShip = null;
                Vector3 hitPoint = sh.CurrentPos;
                if (sh.ElapsedSimTime > 0.8f && segLen > 0.01f)
                {
                    foreach (var ship in allShips)
                    {
                        if (ship == null || ship == sh.Shooter || !ship.IsAlive) continue;
                        if (ship.Spec.faction == sh.Shooter.Spec.faction) continue;
                        float maxRad = ship.Spec.lengthMeters * 0.65f;
                        if ((ship.Kinematics.Position - sh.CurrentPos).sqrMagnitude > (maxRad + segLen) * (maxRad + segLen))
                            continue;

                        Vector3 lp0 = ship.transform.InverseTransformPoint(sh.PrevPos);
                        Vector3 lp1 = ship.transform.InverseTransformPoint(sh.CurrentPos);

                        // Hull box
                        Vector3 halfHull = new Vector3(ship.Spec.beamMeters * 0.54f, ship.Spec.draftMeters * 1.25f, ship.Spec.lengthMeters * 0.50f);
                        Vector3 centerHull = new Vector3(0f, ship.Spec.draftMeters * 0.95f, 0f);
                        // Superstructure box
                        Vector3 halfSuper = new Vector3(ship.Spec.beamMeters * 0.34f, ship.Spec.draftMeters * 0.95f, ship.Spec.lengthMeters * 0.24f);
                        Vector3 centerSuper = new Vector3(0f, ship.Spec.draftMeters * 1.95f, 0f);

                        float bestT = 2f;
                        if (SegmentIntersectsLocalBox(lp0 - centerHull, lp1 - centerHull, halfHull, out float tHull))
                            bestT = Mathf.Min(bestT, tHull);
                        if (SegmentIntersectsLocalBox(lp0 - centerSuper, lp1 - centerSuper, halfSuper, out float tSuper))
                            bestT = Mathf.Min(bestT, tSuper);

                        if (bestT <= 1f)
                        {
                            hitShip = ship;
                            hitPoint = Vector3.Lerp(sh.PrevPos, sh.CurrentPos, bestT);
                            break;
                        }
                    }
                }

                if (hitShip != null)
                {
                    Vector3 vel = NavalPhysics.EvaluateShellVelocity(sh.InitialVelocity, sh.ElapsedSimTime);
                    float impactAngleDeg = Mathf.Atan2(Mathf.Abs(vel.y), new Vector2(vel.x, vel.z).magnitude) * Mathf.Rad2Deg;
                    Vector3 localPos = hitShip.transform.InverseTransformPoint(hitPoint);
                    Vector3 localDir = hitShip.transform.InverseTransformDirection(vel.normalized);

                    ImpactOutcome outcome = hitShip.Damage.ApplyShellImpact(
                        sh.Shooter.Spec,
                        sh.Ammo,
                        localPos,
                        localDir,
                        impactAngleDeg,
                        sh.PlannedRangeMeters,
                        hitShip.Turrets,
                        rng
                    );

                    RecordSalvoResolution(sh, true, outcome, hitPoint);
                    OnShellImpact?.Invoke(sh, hitShip, hitPoint, outcome);
                    CleanupShellAt(i);
                    continue;
                }

                // 2. Sea surface splash (Y <= 0)
                if (sh.CurrentPos.y <= 0f)
                {
                    float tFrac = Mathf.Clamp01(sh.PrevPos.y / Mathf.Max(0.001f, sh.PrevPos.y - sh.CurrentPos.y));
                    Vector3 splashPos = Vector3.Lerp(sh.PrevPos, sh.CurrentPos, tFrac);
                    splashPos.y = 0f;

                    RecordSalvoResolution(sh, false, default, splashPos);
                    OnShellImpact?.Invoke(sh, null, splashPos, null);
                    CleanupShellAt(i);
                }
            }
        }

        private void RecordSalvoResolution(ActiveShell sh, bool isHit, ImpactOutcome outcome, Vector3 impactPos)
        {
            if (!_trackers.TryGetValue(sh.SalvoId, out var tr)) return;
            tr.ResolvedShells++;

            if (isHit)
            {
                tr.Hits++;
                tr.TotalCrewCasualties += outcome.CrewLost;
                if (outcome.ResultType == HitResultType.CitadelPenetration || outcome.ResultType == HitResultType.MagazineDetonation)
                    tr.Citadels++;
                if (outcome.ResultType == HitResultType.Ricochet) tr.Ricochets++;
            }
            else if (tr.Target != null)
            {
                // Range & bearing errors relative to target's ACTUAL position at splash time!
                Vector3 shooterPos = sh.Shooter.Kinematics.Position;
                Vector3 tgtPos = tr.Target.Kinematics.Position;
                Vector3 toTarget = tgtPos - shooterPos;
                toTarget.y = 0f;
                float dShooterToTarget = Mathf.Max(1f, toTarget.magnitude);
                Vector3 losDir = toTarget / dShooterToTarget;
                Vector3 rightDir = Vector3.Cross(Vector3.up, losDir).normalized;

                Vector3 splashRelTarget = impactPos - tgtPos;
                splashRelTarget.y = 0f;

                float rErr = Vector3.Dot(splashRelTarget, losDir);     // + = Over (远弹), - = Short (近弹)
                float latErr = Vector3.Dot(splashRelTarget, rightDir); // + = Right of target in binoculars, - = Left
                float brgSplash = NavalPhysics.DirectionToHeadingDeg(impactPos - shooterPos);
                float brgTarget = NavalPhysics.DirectionToHeadingDeg(toTarget);
                float brgErr = Mathf.DeltaAngle(brgTarget, brgSplash);

                // Along-course error: + = ahead of bow (提前量过大), - = behind stern (提前量不足)
                Vector3 tgtFwd = NavalPhysics.HeadingToDirection(tr.Target.Kinematics.HeadingDeg);
                float alongCourseErr = Vector3.Dot(splashRelTarget, tgtFwd);

                tr.SumRangeError += rErr;
                tr.SumLateralError += latErr;
                tr.SumAlongCourseError += alongCourseErr;
                tr.SumBearingErrorDeg += brgErr;

                if (rErr < -28f) tr.ShortCount++;
                else if (rErr > 28f) tr.OverCount++;
            }

            if (tr.ResolvedShells >= tr.TotalShells)
            {
                int missCount = Mathf.Max(1, tr.TotalShells - tr.Hits);
                float avgRangeErr = tr.Hits == tr.TotalShells ? 0f : tr.SumRangeError / missCount;
                float avgLatErr = tr.Hits == tr.TotalShells ? 0f : tr.SumLateralError / missCount;
                float avgCourseErr = tr.Hits == tr.TotalShells ? 0f : tr.SumAlongCourseError / missCount;
                float avgBrgErr = tr.Hits == tr.TotalShells ? 0f : tr.SumBearingErrorDeg / missCount;
                bool straddle = tr.Hits > 0 || (tr.ShortCount > 0 && tr.OverCount > 0 && Mathf.Abs(avgLatErr) < 220f);

                // Qualitative naval spotter report (realistic, no exact-meter cheat!)
                string rangeAdvice;
                if (tr.Hits > 0)
                    rangeAdvice = $"命中 {tr.Hits}/{tr.TotalShells} 发 (致敌伤亡 {tr.TotalCrewCasualties} 人)" + (tr.Citadels > 0 ? $" [重创核心x{tr.Citadels}!]" : "");
                else if (straddle)
                    rangeAdvice = "形成跨射！(水柱夹叉敌舰，保持射距微调方位)";
                else if (avgRangeErr < -550f)
                    rangeAdvice = "全部近弹 (落水明显偏近，建议大幅增距)";
                else if (avgRangeErr < -140f)
                    rangeAdvice = "近弹 (水柱落在敌舰前方，建议适当增距)";
                else if (avgRangeErr > 550f)
                    rangeAdvice = "全部远弹 (落水明显偏远，建议大幅减距)";
                else if (avgRangeErr > 140f)
                    rangeAdvice = "远弹 (水柱位于敌舰后方，建议适当减距)";
                else
                    rangeAdvice = "射距接近 (仅差微调)";

                string latAdvice = "";
                if (tr.Hits == 0)
                {
                    if (avgCourseErr < -110f)
                        latAdvice = " | 落点偏后(船尾后方)，需加大提前量！";
                    else if (avgCourseErr > 110f)
                        latAdvice = " | 落点偏前(船头前方)，提前量过大！";
                    else if (Mathf.Abs(avgLatErr) > 95f)
                        latAdvice = avgLatErr > 0 ? " | 方位偏右，请向左微移炮镜" : " | 方位偏左，请向右微移炮镜";
                }

                var fb = new SalvoFeedback
                {
                    roundNumber = tr.RoundNumber,
                    shooterName = tr.Shooter.Spec.displayNameCN,
                    targetName = tr.Target != null ? tr.Target.Spec.displayNameCN : "海面",
                    shellsFired = tr.TotalShells,
                    hits = tr.Hits,
                    citadels = tr.Citadels,
                    ricochets = tr.Ricochets,
                    totalCrewCasualties = tr.TotalCrewCasualties,
                    avgRangeErrorMeters = avgRangeErr,
                    avgLateralErrorMeters = avgLatErr,
                    avgAlongCourseErrorMeters = avgCourseErr,
                    avgBearingErrorDeg = avgBrgErr,
                    isStraddle = straddle,
                    spottingAdviceCN = rangeAdvice + latAdvice,
                    summaryCN = $"{tr.Shooter.Spec.displayNameCN} 齐射 {tr.TotalShells} 发 → {rangeAdvice}{latAdvice}"
                };
                tr.Shooter.LastSalvoFeedback = fb;
                _trackers.Remove(sh.SalvoId);
                OnSalvoComplete?.Invoke(fb, tr.Shooter);
            }
        }

        private static bool SegmentIntersectsLocalBox(Vector3 p0, Vector3 p1, Vector3 halfExtents, out float tHit)
        {
            tHit = 0f;
            float tMin = 0f;
            float tMax = 1f;
            Vector3 d = p1 - p0;

            for (int axis = 0; axis < 3; axis++)
            {
                float o = p0[axis];
                float dir = d[axis];
                float ext = halfExtents[axis];
                if (Mathf.Abs(dir) < 1e-6f)
                {
                    if (o < -ext || o > ext) return false;
                }
                else
                {
                    float invD = 1f / dir;
                    float t1 = (-ext - o) * invD;
                    float t2 = (ext - o) * invD;
                    if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                    tMin = Mathf.Max(tMin, t1);
                    tMax = Mathf.Min(tMax, t2);
                    if (tMin > tMax) return false;
                }
            }
            tHit = tMin;
            return true;
        }

        private void CleanupShellAt(int index)
        {
            var sh = ActiveShells[index];
            sh.Finished = true;
            if (sh.VisualGo != null) Destroy(sh.VisualGo);
            ActiveShells.RemoveAt(index);
        }

        public void ClearAllShells()
        {
            for (int i = ActiveShells.Count - 1; i >= 0; i--)
                CleanupShellAt(i);
            _trackers.Clear();
        }
    }
}
