using UnityEngine;
using SteelSeas.Data;

namespace SteelSeas.Simulation
{
    /// <summary>
    /// Unified deterministic naval kinematics and exterior ballistics.
    /// Aiming previews, target lead prediction, ship movement, and shell trajectories
    /// ALL call these exact functions so simulation and aiming are 100% consistent.
    /// World scale: 1 Unity unit = 1 meter.
    /// </summary>
    public static class NavalPhysics
    {
        public const float Gravity = 9.81f;
        public const float AirDragCoeff = 0.000018f; // Realistic heavy naval shell aerodynamic drag

        public struct ShipKinematicState
        {
            public Vector3 Position;
            public float HeadingDeg;      // 0 = +Z (North), 90 = +X (East)
            public float SpeedMps;
            public float TurnRateDegSec;
        }

        public static Vector3 HeadingToDirection(float headingDeg)
        {
            float rad = headingDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
        }

        public static float DirectionToHeadingDeg(Vector3 dir)
        {
            float deg = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            if (deg < 0f) deg += 360f;
            return deg;
        }

        public static float ThrottleStepToSpeedFraction(int throttleStep)
        {
            return Mathf.Clamp(throttleStep, 0, 4) * 0.25f;
        }

        /// <summary>
        /// Steps a ship's horizontal kinematics forward by dtSim seconds.
        /// </summary>
        public static ShipKinematicState StepShipKinematics(
            ShipKinematicState state,
            ShipSpec spec,
            int throttleStep,
            float targetHeadingDeg,
            float speedMultiplier,
            float turnMultiplier,
            float dtSim,
            bool steeringJammed = false,
            float jammedTurnRateDegSec = 0f)
        {
            float maxSpeedMps = spec.maxSpeedKnots * HistoricalDatabase.KnotsToMps * Mathf.Clamp01(speedMultiplier);
            float desiredSpeed = maxSpeedMps * ThrottleStepToSpeedFraction(throttleStep);

            // Responsive acceleration & emergency reverse/crash-stop braking (2.1x decel on sharp throttle drop!)
            float speedDiff = desiredSpeed - state.SpeedMps;
            float accel = speedDiff >= 0f
                ? spec.accelMetersPerSec2
                : spec.accelMetersPerSec2 * (speedDiff < -4.5f ? 2.15f : 1.65f);
            state.SpeedMps = Mathf.MoveTowards(state.SpeedMps, desiredSpeed, accel * dtSim);

            // Rudder turning rate scales with forward headway (high-speed turns carve sharp evasive arcs!)
            float headwayFactor = Mathf.Clamp(state.SpeedMps / Mathf.Max(2f, maxSpeedMps * 0.30f), 0.30f, 1.08f);
            if (steeringJammed)
            {
                float desiredJam = jammedTurnRateDegSec * headwayFactor;
                state.TurnRateDegSec = Mathf.MoveTowards(state.TurnRateDegSec, desiredJam, 0.9f * dtSim);
            }
            else
            {
                float maxTurn = spec.maxTurnRateDegPerSec * Mathf.Clamp(turnMultiplier, 0.05f, 1.0f) * headwayFactor;
                float headingDelta = Mathf.DeltaAngle(state.HeadingDeg, targetHeadingDeg);
                float desiredTurnRate = Mathf.Clamp(headingDelta * 0.45f, -maxTurn, maxTurn);
                state.TurnRateDegSec = Mathf.MoveTowards(state.TurnRateDegSec, desiredTurnRate, maxTurn * 1.15f * dtSim);
            }

            state.HeadingDeg = (state.HeadingDeg + state.TurnRateDegSec * dtSim) % 360f;
            if (state.HeadingDeg < 0f) state.HeadingDeg += 360f;

            Vector3 fwd = HeadingToDirection(state.HeadingDeg);
            state.Position += fwd * (state.SpeedMps * dtSim);
            state.Position.y = 0f;
            return state;
        }

        /// <summary>
        /// Predicts where a ship will be after `timeSeconds` assuming its current speed and heading.
        /// Used for fire-control optical lead calculation (does NOT peek at player's hidden future turns).
        /// </summary>
        public static Vector3 PredictLinearPosition(Vector3 currentPos, float headingDeg, float speedMps, float timeSeconds)
        {
            Vector3 fwd = HeadingToDirection(headingDeg);
            Vector3 pos = currentPos + fwd * (speedMps * timeSeconds);
            pos.y = 0f;
            return pos;
        }

        public struct BallisticSolution
        {
            public bool Valid;
            public Vector3 InitialVelocity;
            public float ElevationDeg;
            public float FlightTimeSeconds;
            public float ImpactAngleDeg;
            public float ImpactSpeedMps;
        }

        /// <summary>
        /// Computes launch velocity & flight time from `origin` to `aimPoint` using consistent naval ballistics
        /// (slightly compressed gravity arc at 1.45x g for crisp visual readability at 12-18km while staying 100% self-consistent).
        /// </summary>
        public static BallisticSolution SolveBallistics(Vector3 origin, Vector3 aimPoint, float muzzleVelocityMps)
        {
            Vector3 diff = aimPoint - origin;
            Vector3 horiz = new Vector3(diff.x, 0f, diff.z);
            float range = horiz.magnitude;
            if (range < 50f)
            {
                return new BallisticSolution { Valid = false };
            }

            // Effective gravity tuned for realistic ~15-24s flight times at 13-16km with clear plunging trajectories
            const float gEff = 14.5f;
            float v = Mathf.Max(450f, muzzleVelocityMps);

            // Solve standard ballistic elevation: sin(2*theta) = range * g / v^2
            float sin2Theta = (range * gEff) / (v * v);
            if (sin2Theta >= 0.98f)
            {
                // Clamp at max ballistic range (~42 deg elevation)
                sin2Theta = 0.98f;
            }
            float theta = 0.5f * Mathf.Asin(sin2Theta);
            float vHoriz = v * Mathf.Cos(theta);
            float vVert = v * Mathf.Sin(theta);

            // Exact flight time to y = aimPoint.y
            float dy = origin.y - aimPoint.y;
            float disc = vVert * vVert + 2f * gEff * dy;
            float flightTime = (vVert + Mathf.Sqrt(Mathf.Max(0f, disc))) / gEff;

            // Adjust horizontal speed so shell hits exact `range` at `flightTime`
            float reqHorizSpeed = range / Mathf.Max(0.1f, flightTime);
            Vector3 horizDir = horiz / range;
            Vector3 vel0 = horizDir * reqHorizSpeed + Vector3.up * vVert;

            float impactVy = vVert - gEff * flightTime;
            float impactAngleDeg = Mathf.Atan2(Mathf.Abs(impactVy), reqHorizSpeed) * Mathf.Rad2Deg;
            float impactSpeed = Mathf.Sqrt(reqHorizSpeed * reqHorizSpeed + impactVy * impactVy) * Mathf.Exp(-AirDragCoeff * range * 0.35f);

            return new BallisticSolution
            {
                Valid = true,
                InitialVelocity = vel0,
                ElevationDeg = theta * Mathf.Rad2Deg,
                FlightTimeSeconds = flightTime,
                ImpactAngleDeg = impactAngleDeg,
                ImpactSpeedMps = impactSpeed
            };
        }

        /// <summary>
        /// Evaluates exact shell position at simulation time `t` since launch.
        /// Guaranteed to match SolveBallistics with zero integration drift.
        /// </summary>
        public static Vector3 EvaluateShellPosition(Vector3 origin, Vector3 initialVelocity, float t)
        {
            const float gEff = 14.5f;
            return new Vector3(
                origin.x + initialVelocity.x * t,
                origin.y + initialVelocity.y * t - 0.5f * gEff * t * t,
                origin.z + initialVelocity.z * t
            );
        }

        public static Vector3 EvaluateShellVelocity(Vector3 initialVelocity, float t)
        {
            const float gEff = 14.5f;
            return new Vector3(initialVelocity.x, initialVelocity.y - gEff * t, initialVelocity.z);
        }
    }
}
