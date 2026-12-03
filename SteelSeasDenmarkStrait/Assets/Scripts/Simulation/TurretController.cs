using System.Collections.Generic;
using UnityEngine;
using SteelSeas.Data;

namespace SteelSeas.Simulation
{
    /// <summary>
    /// Controls one main battery turret: independent yaw around local +Y, barrel pitch around local X,
    /// firing arc dead-zone & superstructure occlusion checks, reload timer, and damage state.
    /// </summary>
    public class TurretController : MonoBehaviour
    {
        public int TurretIndex;
        public TurretSpec Spec;
        public Transform TurretYawPivot;
        public Transform BarrelPitchPivot;

        public ModuleHealthState HealthState = ModuleHealthState.Operational;
        public float ReloadRemainingSeconds;
        public float CurrentLocalYawDeg;     // 0 = forward (+Z), 180 = aft (-Z)
        public float CurrentElevationDeg;    // 0..35 deg upward
        public bool IsTargetInArc { get; private set; }
        public bool IsAlignedWithTarget { get; private set; }

        private float _restYawDeg;
        private float _traverseDegPerSec;
        private float _reloadDuration;

        public void Initialize(int index, TurretSpec spec, Transform yawPivot, Transform pitchPivot, float traverseDegPerSec, float reloadSeconds)
        {
            TurretIndex = index;
            Spec = spec;
            TurretYawPivot = yawPivot;
            BarrelPitchPivot = pitchPivot;
            _traverseDegPerSec = traverseDegPerSec;
            _reloadDuration = reloadSeconds;
            _restYawDeg = spec.isAftFacing ? 180f : 0f;
            CurrentLocalYawDeg = _restYawDeg;
            CurrentElevationDeg = 2.0f;
            ReloadRemainingSeconds = 0f; // Start battle loaded and ready!
            ApplyTransformRotation();
        }

        public bool CanFireNow =>
            HealthState == ModuleHealthState.Operational &&
            ReloadRemainingSeconds <= 0.05f &&
            IsTargetInArc &&
            IsAlignedWithTarget;

        public int OperationalGunCount => HealthState == ModuleHealthState.Operational ? Spec.gunCount : 0;

        /// <summary>
        /// Checks if a local bearing (degrees, 0 = bow, +-180 = stern) is clear of ship hull & superstructure dead zone.
        /// </summary>
        public bool IsBearingInFiringArc(float localBearingDeg)
        {
            float norm = Mathf.DeltaAngle(0f, localBearingDeg); // [-180, 180]
            if (!Spec.isAftFacing)
            {
                // Forward turret: dead zone is directly aft (around +-180)
                float distFromStern = Mathf.Abs(Mathf.DeltaAngle(180f, norm));
                return distFromStern >= Spec.deadZoneHalfDeg;
            }
            else
            {
                // Aft turret: dead zone is directly forward (around 0)
                float distFromBow = Mathf.Abs(norm);
                return distFromBow >= Spec.deadZoneHalfDeg;
            }
        }

        /// <summary>
        /// Evaluates aim toward a world-space aim point and steps turret traverse + reload by dtSim.
        /// </summary>
        public void StepTurret(Transform logicalHull, Vector3? worldAimPoint, float desiredElevationDeg, float dtSim, float reloadRateMultiplier)
        {
            // Advance reload if operational
            if (HealthState == ModuleHealthState.Operational && ReloadRemainingSeconds > 0f)
            {
                ReloadRemainingSeconds = Mathf.Max(0f, ReloadRemainingSeconds - dtSim * Mathf.Max(0.25f, reloadRateMultiplier));
            }

            if (HealthState != ModuleHealthState.Operational)
            {
                IsTargetInArc = false;
                IsAlignedWithTarget = false;
                // Visually droop barrels on damaged/destroyed turrets
                float droopElev = HealthState == ModuleHealthState.Destroyed ? -5.5f : -2.0f;
                CurrentElevationDeg = Mathf.MoveTowards(CurrentElevationDeg, droopElev, 5.0f * dtSim);
                ApplyTransformRotation();
                return;
            }

            float targetLocalYaw = _restYawDeg;
            float targetElev = 2.0f;

            if (worldAimPoint.HasValue)
            {
                Vector3 turretWorldPos = GetTurretWorldOrigin(logicalHull);
                Vector3 toTargetWorld = worldAimPoint.Value - turretWorldPos;
                Vector3 toTargetLocal = logicalHull.InverseTransformDirection(toTargetWorld);
                float localBearingDeg = Mathf.Atan2(toTargetLocal.x, toTargetLocal.z) * Mathf.Rad2Deg;

                IsTargetInArc = IsBearingInFiringArc(localBearingDeg);
                if (IsTargetInArc)
                {
                    targetLocalYaw = localBearingDeg;
                    targetElev = Mathf.Clamp(desiredElevationDeg, -2f, 34f);
                }
                else
                {
                    // Park near edge of firing arc closest to target
                    float sign = Mathf.Sign(Mathf.DeltaAngle(0f, localBearingDeg));
                    if (sign == 0f) sign = 1f;
                    targetLocalYaw = !Spec.isAftFacing
                        ? sign * (180f - Spec.deadZoneHalfDeg - 2f)
                        : sign * (Spec.deadZoneHalfDeg + 2f);
                    targetElev = 2f;
                }
            }
            else
            {
                IsTargetInArc = false;
            }

            // Traverse around the legal side (never swing barrels through the superstructure dead zone!)
            float yawStep = _traverseDegPerSec * dtSim;
            CurrentLocalYawDeg = MoveYawSafely(CurrentLocalYawDeg, targetLocalYaw, yawStep);
            CurrentElevationDeg = Mathf.MoveTowards(CurrentElevationDeg, targetElev, 6.0f * dtSim);

            float angleErr = Mathf.Abs(Mathf.DeltaAngle(CurrentLocalYawDeg, targetLocalYaw));
            IsAlignedWithTarget = IsTargetInArc && angleErr <= 4.5f;

            ApplyTransformRotation();
        }

        /// <summary>
        /// Preview check (does not move turret): checks if a bearing is inside legal firing arc.
        /// </summary>
        public bool CheckWorldPointInArc(Transform logicalHull, Vector3 worldAimPoint)
        {
            if (HealthState != ModuleHealthState.Operational) return false;
            Vector3 turretWorldPos = GetTurretWorldOrigin(logicalHull);
            Vector3 toTargetLocal = logicalHull.InverseTransformDirection(worldAimPoint - turretWorldPos);
            float localBearingDeg = Mathf.Atan2(toTargetLocal.x, toTargetLocal.z) * Mathf.Rad2Deg;
            return IsBearingInFiringArc(localBearingDeg);
        }

        private float MoveYawSafely(float currentDeg, float targetDeg, float maxDelta)
        {
            // Express relative to rest centerline (0 for bow turret, 180 for aft turret)
            // so legal arc is a continuous interval [-limit, +limit] around rest centerline!
            float curRel = Mathf.DeltaAngle(_restYawDeg, currentDeg);
            float tgtRel = Mathf.DeltaAngle(_restYawDeg, targetDeg);
            float nextRel = Mathf.MoveTowards(curRel, tgtRel, maxDelta);
            float result = (_restYawDeg + nextRel) % 360f;
            if (result < 0f) result += 360f;
            return result;
        }

        public void ConsumeSalvoReload()
        {
            ReloadRemainingSeconds = _reloadDuration;
        }

        public void ApplyTransformRotation()
        {
            if (TurretYawPivot == null) return;
            // Blender mesh for aft turrets was built facing aft (-Z in Unity), so offset by _restYawDeg
            float meshYawOffset = Mathf.DeltaAngle(_restYawDeg, CurrentLocalYawDeg);
            TurretYawPivot.localRotation = Quaternion.Euler(0f, meshYawOffset, 0f);

            if (BarrelPitchPivot != null)
            {
                // Forward turrets pitch up with negative local X; aft turrets (facing -Z) pitch up with positive local X
                float pitchSign = Spec.isAftFacing ? 1f : -1f;
                BarrelPitchPivot.localRotation = Quaternion.Euler(pitchSign * CurrentElevationDeg, 0f, 0f);
            }
        }

        public Vector3 GetTurretWorldOrigin(Transform logicalHull)
        {
            if (TurretYawPivot != null)
                return TurretYawPivot.position;
            return logicalHull.TransformPoint(new Vector3(0f, Spec.heightAboveWater, Spec.yFracFromCenter * 240f));
        }

        public List<Vector3> GetMuzzleWorldPositions(Transform logicalHull)
        {
            var list = new List<Vector3>(Spec.gunCount);
            Vector3 origin = BarrelPitchPivot != null ? BarrelPitchPivot.position : GetTurretWorldOrigin(logicalHull);
            Vector3 fwd = logicalHull.TransformDirection(NavalPhysics.HeadingToDirection(CurrentLocalYawDeg));
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            float spacing = Spec.gunCount == 4 ? 2.4f : 3.2f;
            float halfSpan = (Spec.gunCount - 1) * 0.5f * spacing;
            for (int i = 0; i < Spec.gunCount; i++)
            {
                float lat = -halfSpan + i * spacing;
                Vector3 muzzle = origin + fwd * Spec.barrelLength + right * lat + Vector3.up * (Mathf.Sin(CurrentElevationDeg * Mathf.Deg2Rad) * Spec.barrelLength);
                list.Add(muzzle);
            }
            return list;
        }
    }
}
