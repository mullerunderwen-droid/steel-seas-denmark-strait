using UnityEngine;
using UnityEngine.EventSystems;
using SteelSeas.Combat;
using SteelSeas.Core;
using SteelSeas.Data;
using SteelSeas.Simulation;

namespace SteelSeas.CameraSystem
{
    /// <summary>
    /// Smooth 3rd-person naval orbit camera, close-up ship inspection mode,
    /// FREE-MOVING Shift binocular optical fire-control sight (mouse pans bearing & adjusts range!),
    /// and 3-stage cinematic shell-follow camera that centers the enemy warship at terminal plunge & impact linger.
    /// </summary>
    public class NavalCameraRig : MonoBehaviour
    {
        public Camera MainCam;
        public ShipController FocusShip;
        public ShipController AimTargetShip;

        public bool IsBinocularMode { get; private set; }
        public bool IsShellFollowMode { get; private set; }
        public bool IsInImpactObservation => IsShellFollowMode && _inTerminalOrLinger;
        public ShipController ShellFollowTargetShip => _shellTargetShip;
        public bool IsCursorFreeInBinoculars { get; private set; }

        [Header("3rd Person Orbit")]
        public float OrbitYawDeg = 20f;
        public float OrbitPitchDeg = 16f;
        public float OrbitDistance = 310f;
        public float MinDistance = 58f;
        public float MaxDistance = 950f;

        [Header("Binocular")]
        public float ThirdPersonFov = 50f;
        public float BinocularFov = 9.5f;
        public float BinocularPitchOffsetDeg { get; private set; } // Subtle visual elevation feedback (-2.5..+3.0 deg)

        // Shell-follow 3-stage state
        private ActiveShell _followedShell;
        private ShipController _shellTargetShip;
        private Vector3 _lastKnownShellPos;
        private Vector3 _incomingHorizDir = Vector3.forward;
        private float _observationSideYawDeg = 30f;
        private float _shellFollowElapsed;
        private float _impactLingerElapsed;
        private bool _shellLanded;
        private bool _inTerminalOrLinger;
        private const float ImpactLingerDuration = 2.0f;

        private int _ignoreMouseThroughFrame;
        private float _shakeIntensity;
        private Vector3 _smoothPos;
        private Quaternion _smoothRot = Quaternion.identity;

        private void Awake()
        {
            RestoreCursor();
            if (DemoPlatform.TouchControls) gameObject.AddComponent<MobileNavalInput>();
            if (MainCam == null) MainCam = GetComponent<Camera>();
            if (MainCam == null) MainCam = Camera.main;
            if (MainCam != null)
            {
                MainCam.nearClipPlane = 0.8f;
                MainCam.farClipPlane = 38000f;
                MainCam.fieldOfView = ThirdPersonFov;
            }
        }

        private void OnDisable()
        {
            RestoreCursor();
        }

        public static void RestoreCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void FocusOnShip(ShipController ship, bool snap = false)
        {
            FocusShip = ship;
            if (ship != null && snap)
            {
                // Orient initial 3rd-person camera toward the enemy fleet so distant enemy silhouettes & funnel smoke are immediately visible!
                if (AimTargetShip != null)
                {
                    float brgToEnemy = NavalPhysics.DirectionToHeadingDeg(AimTargetShip.Kinematics.Position - ship.Kinematics.Position);
                    OrbitYawDeg = (brgToEnemy + 8f) % 360f;
                }
                else
                {
                    OrbitYawDeg = ship.Kinematics.HeadingDeg + 18f;
                }
                OrbitPitchDeg = 9.5f;
                OrbitDistance = 265f;
            }
        }

        public void SetBinocularMode(bool enabled)
        {
            if (TurnManager.Instance != null && TurnManager.Instance.CurrentPhase == TurnPhase.BattleEnded)
                enabled = false;
            if (enabled && IsShellFollowMode) CancelShellFollow();
            IsBinocularMode = enabled;
            _ignoreMouseThroughFrame = Time.frameCount + 2;

            var settings = GameSessionSettings.EnsureInstance();
            if (enabled && !DemoPlatform.TouchControls && !settings.IsAutomatedBenchmark && Time.timeScale > 0.01f)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                IsCursorFreeInBinoculars = false;
            }
            else
            {
                RestoreCursor();
                IsCursorFreeInBinoculars = true;
            }
        }

        public void ToggleBinocularMode()
        {
            SetBinocularMode(!IsBinocularMode);
        }

        public void BeginShellFollow(ActiveShell shell, bool forceIgnoreSetting = false)
        {
            var settings = GameSessionSettings.EnsureInstance();
            if ((!forceIgnoreSetting && !settings.ShellFollowCameraEnabled) || shell == null) return;

            _followedShell = shell;
            _shellTargetShip = shell.IntendedTarget;
            _lastKnownShellPos = shell.CurrentPos;
            Vector3 refTargetPos = _shellTargetShip != null ? _shellTargetShip.Kinematics.Position : shell.PlannedAimPoint;
            Vector3 horiz = refTargetPos - shell.Origin;
            horiz.y = 0f;
            _incomingHorizDir = horiz.sqrMagnitude > 1f ? horiz.normalized : Vector3.forward;
            _observationSideYawDeg = SelectClearObservationYaw();

            _shellFollowElapsed = 0f;
            _impactLingerElapsed = 0f;
            _shellLanded = false;
            _inTerminalOrLinger = false;

            IsShellFollowMode = true;
            IsBinocularMode = false;
            RestoreCursor();
        }

        /// <summary>
        /// Evaluates candidate flank azimuths around the locked target ship so nearby friendly/enemy ships
        /// in dense 8-9 ship formations NEVER sit between the camera and `_shellTargetShip`.
        /// </summary>
        private float SelectClearObservationYaw()
        {
            if (_shellTargetShip == null || TurnManager.Instance == null) return 30f;

            float[] candidates = { 30f, -30f, 62f, -62f, 96f, -96f, 135f, -135f, 0f };
            Vector3 targetPos = _shellTargetShip.Kinematics.Position;
            float camDist = Mathf.Clamp(_shellTargetShip.Spec.lengthMeters * 1.95f, 350f, 490f);

            float bestYaw = 30f;
            float bestPenalty = float.MaxValue;
            Vector2 p1 = new Vector2(targetPos.x, targetPos.z);

            for (int c = 0; c < candidates.Length; c++)
            {
                float yaw = candidates[c];
                Vector3 sideVec = Quaternion.Euler(0f, yaw, 0f) * (-_incomingHorizDir);
                sideVec.y = 0f;
                if (sideVec.sqrMagnitude < 0.01f) sideVec = Vector3.back;
                sideVec.Normalize();

                Vector3 candPos = targetPos + sideVec * camDist;
                Vector2 p0 = new Vector2(candPos.x, candPos.z);
                Vector2 seg = p1 - p0;
                float segLenSq = Mathf.Max(1f, seg.sqrMagnitude);

                float penalty = c * 1.5f; // tiny tie-breaker preferring natural ±30° flank
                foreach (var other in TurnManager.Instance.AllShips)
                {
                    if (other == null || other == _shellTargetShip || !other.IsAlive) continue;
                    Vector2 q = new Vector2(other.Kinematics.Position.x, other.Kinematics.Position.z);
                    float t = Mathf.Clamp01(Vector2.Dot(q - p0, seg) / segLenSq);
                    Vector2 closest = p0 + seg * t;
                    float dSeg = Vector2.Distance(q, closest);
                    float dCam = Vector2.Distance(q, p0);
                    if (dSeg < 220f) penalty += (220f - dSeg) * 4.5f;
                    if (dCam < 320f) penalty += (320f - dCam) * 3.2f;
                }

                if (penalty < bestPenalty)
                {
                    bestPenalty = penalty;
                    bestYaw = yaw;
                }
            }
            return bestYaw;
        }

        public void CancelShellFollow()
        {
            IsShellFollowMode = false;
            _followedShell = null;
            _shellTargetShip = null;
            _shellLanded = false;
            _inTerminalOrLinger = false;
        }

        public void TriggerSalvoShake(float intensity = 1.6f)
        {
            var settings = GameSessionSettings.EnsureInstance();
            if (!settings.CameraShakeEnabled) return;
            _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);
        }

        public void SetShowcaseAngle(ShipController ship, float relYawDeg, float pitchDeg, float distance)
        {
            CancelShellFollow();
            SetBinocularMode(false);
            FocusShip = ship;
            OrbitYawDeg = ship.Kinematics.HeadingDeg + relYawDeg;
            OrbitPitchDeg = pitchDeg;
            OrbitDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);
        }

        private void LateUpdate()
        {
            if (MainCam == null) return;

            bool isPaused = Time.timeScale < 0.01f;
            bool battleEnded = TurnManager.Instance != null && TurnManager.Instance.CurrentPhase == TurnPhase.BattleEnded;
            if (isPaused || battleEnded)
            {
                if (battleEnded)
                {
                    if (IsBinocularMode) IsBinocularMode = false;
                    if (IsShellFollowMode) CancelShellFollow();
                    IsCursorFreeInBinoculars = true;
                }
                RestoreCursor();
                if (isPaused) return;
            }

            var settings = GameSessionSettings.EnsureInstance();
            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            // Manage cursor lock in binocular mode (hold LeftAlt to temporarily free cursor for UI buttons)
            if (IsBinocularMode && !battleEnded && !DemoPlatform.TouchControls && !settings.IsAutomatedBenchmark)
            {
                bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                if (altHeld)
                {
                    if (Cursor.lockState != CursorLockMode.None)
                    {
                        _ignoreMouseThroughFrame = Time.frameCount + 2;
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                    }
                    IsCursorFreeInBinoculars = true;
                }
                else
                {
                    if (Cursor.lockState != CursorLockMode.Locked)
                    {
                        _ignoreMouseThroughFrame = Time.frameCount + 2;
                        Cursor.lockState = CursorLockMode.Locked;
                        Cursor.visible = false;
                    }
                    IsCursorFreeInBinoculars = false;
                }
            }

            // === 1. SHELL FOLLOW LIFECYCLE (NO premature 4.2s cutoff!) ===
            if (IsShellFollowMode)
            {
                _shellFollowElapsed += Time.deltaTime;
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(1))
                {
                    CancelShellFollow();
                }
                else
                {
                    if (_followedShell == null || _followedShell.Finished)
                    {
                        _shellLanded = true;
                    }
                    else
                    {
                        _lastKnownShellPos = _followedShell.CurrentPos;
                    }

                    if (_shellLanded)
                    {
                        _impactLingerElapsed += Time.deltaTime;
                        if (_impactLingerElapsed >= ImpactLingerDuration)
                        {
                            CancelShellFollow();
                        }
                    }
                    else if (_shellFollowElapsed > 12.0f) // Safety cap only
                    {
                        CancelShellFollow();
                    }
                }
            }

            // === 2. INPUT HANDLING ===
            if (!IsShellFollowMode && !DemoPlatform.TouchControls)
            {
                float scroll = Input.mouseScrollDelta.y;
                if (Mathf.Abs(scroll) > 0.01f && (!pointerOverUi || !IsCursorFreeInBinoculars))
                {
                    if (IsBinocularMode)
                        BinocularFov = Mathf.Clamp(BinocularFov - scroll * 1.3f, 4.0f, 18.0f);
                    else
                        OrbitDistance = Mathf.Clamp(OrbitDistance * (1f - scroll * 0.12f), MinDistance, MaxDistance);
                }

                if (IsBinocularMode && FocusShip != null)
                {
                    // FREE BINOCULAR PANNING & RANGE CALIBRATION!
                    // Moves freely with mouse when locked, OR via right-drag when Alt-unlocked
                    bool canFreeAim = !IsCursorFreeInBinoculars || ((Input.GetMouseButton(1) || Input.GetMouseButton(2)) && !pointerOverUi);
                    if (canFreeAim && Time.frameCount > _ignoreMouseThroughFrame && Application.isFocused &&
                        TurnManager.Instance != null && TurnManager.Instance.CurrentPhase != TurnPhase.BattleEnded)
                    {
                        float mx = Mathf.Clamp(Input.GetAxisRaw("Mouse X"), -12f, 12f);
                        float my = Mathf.Clamp(Input.GetAxisRaw("Mouse Y"), -12f, 12f);
                        if (Mathf.Abs(mx) > 0.0001f || Mathf.Abs(my) > 0.0001f)
                        {
                            // Scale sensitivity proportionally to current magnification (FOV)
                            float fovScale = BinocularFov / 10.0f;
                            float yawSens = 0.28f * fovScale;
                            float rangeSens = 52f * fovScale; // Mouse Y up = increase firing range; down = decrease range

                            FocusShip.CurrentOrder.aimBearingOffsetDeg = Mathf.Clamp(
                                FocusShip.CurrentOrder.aimBearingOffsetDeg + mx * yawSens,
                                -12.0f, 12.0f
                            );
                            FocusShip.CurrentOrder.rangeOffsetMeters = Mathf.Clamp(
                                FocusShip.CurrentOrder.rangeOffsetMeters + my * rangeSens,
                                -3000f, 3000f
                            );
                        }
                    }
                }
                else if (Time.frameCount > _ignoreMouseThroughFrame && !pointerOverUi && (Input.GetMouseButton(1) || Input.GetMouseButton(2)))
                {
                    float mx = Mathf.Clamp(Input.GetAxisRaw("Mouse X"), -12f, 12f);
                    float my = Mathf.Clamp(Input.GetAxisRaw("Mouse Y"), -12f, 12f);
                    OrbitYawDeg += mx * 3.2f;
                    OrbitPitchDeg = Mathf.Clamp(OrbitPitchDeg - my * 2.2f, 3.5f, 58f);
                }
            }

            // === 3. COMPUTE DESIRED CAMERA POSE ===
            Vector3 desiredPos = transform.position;
            Quaternion desiredRot = transform.rotation;
            float desiredFov = ThirdPersonFov;
            float lerpSpeed = 7.5f;

            if (IsShellFollowMode)
            {
                ComputeShellFollowPose(out desiredPos, out desiredRot, out desiredFov, out lerpSpeed);
            }
            else if (IsBinocularMode && FocusShip != null)
            {
                // Elevated fire-control director tower view strictly aligned with player's MANUAL aimBearingOffsetDeg & rangeOffsetMeters!
                Vector3 directorPos = FocusShip.Kinematics.Position + Vector3.up * 28f;
                Vector3 toTarget = AimTargetShip != null
                    ? (AimTargetShip.Kinematics.Position - FocusShip.Kinematics.Position)
                    : FocusShip.transform.forward * 14000f;
                toTarget.y = 0f;
                float baseBearing = toTarget.sqrMagnitude > 1f ? NavalPhysics.DirectionToHeadingDeg(toTarget) : FocusShip.Kinematics.HeadingDeg;
                float manualBearing = (baseBearing + FocusShip.CurrentOrder.aimBearingOffsetDeg + 360f) % 360f;

                // Subtle vertical pitch linked to manual rangeOffsetMeters (-2.2° to +2.8°) so player sees sight elevate/depress while horizon stays readable!
                BinocularPitchOffsetDeg = Mathf.Clamp(FocusShip.CurrentOrder.rangeOffsetMeters / 1100f, -2.2f, 2.8f);
                float baseDownPitch = 0.14f; // Slight downward angle from 28m director tower to horizon
                float finalPitch = baseDownPitch - BinocularPitchOffsetDeg;

                desiredPos = directorPos;
                desiredRot = Quaternion.Euler(finalPitch, manualBearing, 0f);
                desiredFov = BinocularFov;
                lerpSpeed = 20f;
            }
            else if (FocusShip != null)
            {
                Vector3 anchor = FocusShip.transform.position + Vector3.up * 15f;
                Quaternion orbitQ = Quaternion.Euler(OrbitPitchDeg, OrbitYawDeg, 0f);
                desiredPos = anchor - (orbitQ * Vector3.forward) * OrbitDistance;
                desiredPos.y = Mathf.Max(6.5f, desiredPos.y);
                desiredRot = Quaternion.LookRotation((anchor - desiredPos).normalized, Vector3.up);
                desiredFov = ThirdPersonFov;
                lerpSpeed = 7.5f;
            }

            // Apply salvo shake decay
            if (_shakeIntensity > 0.01f)
            {
                desiredPos += Random.insideUnitSphere * _shakeIntensity;
                _shakeIntensity = Mathf.MoveTowards(_shakeIntensity, 0f, Time.deltaTime * 3.5f);
            }

            if (_smoothPos == Vector3.zero)
            {
                _smoothPos = desiredPos;
                _smoothRot = desiredRot;
            }
            else
            {
                float t = 1f - Mathf.Exp(-lerpSpeed * Time.deltaTime);
                _smoothPos = Vector3.Lerp(_smoothPos, desiredPos, t);
                _smoothRot = Quaternion.Slerp(_smoothRot, desiredRot, t);
            }

            transform.position = _smoothPos;
            transform.rotation = _smoothRot;
            MainCam.fieldOfView = Mathf.Lerp(MainCam.fieldOfView, desiredFov, 1f - Mathf.Exp(-9f * Time.deltaTime));
        }

        public void DragMobile(Vector2 deltaPixels)
        {
            if (Time.timeScale < 0.01f || IsShellFollowMode || Time.frameCount <= _ignoreMouseThroughFrame) return;
            float scale = 1080f / Mathf.Max(Screen.height, 1);
            Vector2 d = Vector2.ClampMagnitude(deltaPixels * scale, 100f);
            if (IsBinocularMode && FocusShip != null && TurnManager.Instance != null &&
                TurnManager.Instance.CurrentPhase != TurnPhase.BattleEnded)
            {
                float zoom = BinocularFov / 10f;
                FocusShip.CurrentOrder.aimBearingOffsetDeg = Mathf.Clamp(FocusShip.CurrentOrder.aimBearingOffsetDeg + d.x * 0.014f * zoom, -12f, 12f);
                FocusShip.CurrentOrder.rangeOffsetMeters = Mathf.Clamp(FocusShip.CurrentOrder.rangeOffsetMeters + d.y * 2.6f * zoom, -3000f, 3000f);
            }
            else if (!IsBinocularMode)
            {
                OrbitYawDeg += d.x * 0.16f;
                OrbitPitchDeg = Mathf.Clamp(OrbitPitchDeg - d.y * 0.11f, 3.5f, 58f);
            }
        }

        public void ZoomMobile(float deltaPixels)
        {
            if (Time.timeScale < 0.01f) return;
            float delta = deltaPixels * 1080f / Mathf.Max(Screen.height, 1);
            if (IsBinocularMode) BinocularFov = Mathf.Clamp(BinocularFov - delta * 0.018f, 4f, 18f);
            else OrbitDistance = Mathf.Clamp(OrbitDistance * Mathf.Exp(-delta * 0.002f), MinDistance, MaxDistance);
        }

        /// <summary>
        /// 3-Stage Shell-Follow Camera:
        /// - Stage A (Cruise, progress < 0.56): Dynamic behind-shell chase view showing blazing tracer arcs.
        /// - Stage B (Terminal, progress >= 0.56) & Stage C (Impact Linger, 2.0s after splash):
        ///   Frames the ENEMY WARSHIP dead-center on screen from an elevated flanking vantage (380m dist, 135m height)
        ///   so the player clearly observes incoming shells, short/over/fore/aft water splashes, and exact module damage!
        /// </summary>
        private void ComputeShellFollowPose(out Vector3 desiredPos, out Quaternion desiredRot, out float desiredFov, out float lerpSpeed)
        {
            Vector3 enemyCenter = _shellTargetShip != null
                ? _shellTargetShip.transform.position + Vector3.up * 12f
                : _lastKnownShellPos + Vector3.up * 8f;

            float progress = 1.0f;
            if (!_shellLanded && _followedShell != null && _followedShell.EstimatedFlightTime > 0.5f)
            {
                progress = Mathf.Clamp01(_followedShell.ElapsedSimTime / _followedShell.EstimatedFlightTime);
            }

            bool enterTerminal = _shellLanded || progress >= 0.56f;
            if (enterTerminal) _inTerminalOrLinger = true;

            if (!enterTerminal && _followedShell != null)
            {
                // Stage A: Chase airborne shells along flight arc
                Vector3 vel = NavalPhysics.EvaluateShellVelocity(_followedShell.InitialVelocity, _followedShell.ElapsedSimTime);
                Vector3 dir = vel.sqrMagnitude > 1f ? vel.normalized : _incomingHorizDir;
                desiredPos = _followedShell.CurrentPos - dir * 82f + Vector3.up * 26f;
                desiredPos.y = Mathf.Max(10f, desiredPos.y);

                // Look ahead slightly toward both the shell and the distant enemy warship
                Vector3 lookPt = Vector3.Lerp(_followedShell.CurrentPos + dir * 45f, enemyCenter, 0.22f);
                desiredRot = Quaternion.LookRotation((lookPt - desiredPos).normalized, Vector3.up);
                desiredFov = 38f;
                lerpSpeed = 10f;
            }
            else
            {
                // Stage B & C: Strictly Locked Enemy-Centered Impact Observation Vantage (Anti-Occlusion)!
                Vector3 sideVec = Quaternion.Euler(0f, _observationSideYawDeg, 0f) * (-_incomingHorizDir);
                sideVec.y = 0f;
                if (sideVec.sqrMagnitude < 0.01f) sideVec = Vector3.back;
                sideVec.Normalize();

                float camDist = _shellTargetShip != null ? Mathf.Clamp(_shellTargetShip.Spec.lengthMeters * 1.95f, 350f, 490f) : 440f;
                float camHeight = 195f;
                desiredPos = enemyCenter + sideVec * camDist + Vector3.up * camHeight;
                desiredPos.y = Mathf.Max(85f, desiredPos.y);

                // Strictly center `_shellTargetShip` in the middle of the frame!
                desiredRot = Quaternion.LookRotation((enemyCenter - desiredPos).normalized, Vector3.up);
                desiredFov = 38f;
                lerpSpeed = _shellLanded ? 8.5f : 7.5f;
            }
        }
    }
}
