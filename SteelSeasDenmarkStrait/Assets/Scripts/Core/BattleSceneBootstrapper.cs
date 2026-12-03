using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using SteelSeas.Audio;
using SteelSeas.CameraSystem;
using SteelSeas.Combat;
using SteelSeas.Data;
using SteelSeas.Environment;
using SteelSeas.Simulation;
using SteelSeas.UI;

namespace SteelSeas.Core
{
    /// <summary>
    /// Spawns the 4 historical Denmark Strait warships in their May 24, 1941 initial engagement formation,
    /// wires up TurnManager, CameraRig, HUD, Ocean, VFX, and optionally runs automated verification + FPS benchmark.
    /// </summary>
    public class BattleSceneBootstrapper : MonoBehaviour
    {
        public GameObject BismarckPrefab;
        public GameObject PrinzEugenPrefab;
        public GameObject HoodPrefab;
        public GameObject PrinceOfWalesPrefab;

        public Material OceanMaterial;
        public Texture2D BinocularReticleTex;
        public Material SmokeParticleMat;
        public Material FlashParticleMat;

        private TurnManager _tm;
        private NavalCameraRig _camRig;
        private List<ShipController> _spawnedShips = new List<ShipController>();

        private void Start()
        {
            var settings = GameSessionSettings.EnsureInstance();
            ConfigureNorthAtlanticAtmosphere();

            // 1. Ocean
            var oceanGo = new GameObject("NorthAtlanticOcean");
            var ocean = oceanGo.AddComponent<NorthAtlanticOcean>();
            ocean.BuildOceanMesh(OceanMaterial);

            // 2. Managers
            var vfx = gameObject.AddComponent<CombatVfxManager>();
            vfx.SmokeParticleMat = SmokeParticleMat;
            vfx.FlashParticleMat = FlashParticleMat;

            var ballistics = gameObject.AddComponent<BallisticsEngine>();
            ballistics.ShellBaseMaterial = FlashParticleMat;
            _tm = gameObject.AddComponent<TurnManager>();
            _tm.Ballistics = ballistics;
            _tm.VfxManager = vfx;

            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                var cGo = new GameObject("Main Camera");
                cGo.tag = "MainCamera";
                mainCam = cGo.AddComponent<Camera>();
                cGo.AddComponent<AudioListener>();
            }
            _camRig = mainCam.GetComponent<NavalCameraRig>() ?? mainCam.gameObject.AddComponent<NavalCameraRig>();
            _camRig.MainCam = mainCam;
            _tm.CameraRig = _camRig;

            // 3. Spawn 4 historically positioned warships (~11.4 km visual engagement distance so ships & boiler plumes are visible!)
            // German task force (NW, heading SW 205 deg): Prinz Eugen leading, Bismarck astern
            // British intercept force (SE, heading WNW 282 deg): Hood leading, Prince of Wales astern
            _spawnedShips.Clear();
            _spawnedShips.Add(SpawnShip(HistoricalDatabase.CreateBismarck(), BismarckPrefab, new Vector3(-3350f, 0f, 4050f), 205f, 3, vfx));
            _spawnedShips.Add(SpawnShip(HistoricalDatabase.CreatePrinzEugen(), PrinzEugenPrefab, new Vector3(-3680f, 0f, 3380f), 205f, 3, vfx));
            _spawnedShips.Add(SpawnShip(HistoricalDatabase.CreateHood(), HoodPrefab, new Vector3(3750f, 0f, -3850f), 282f, 3, vfx));
            _spawnedShips.Add(SpawnShip(HistoricalDatabase.CreatePrinceOfWales(), PrinceOfWalesPrefab, new Vector3(4450f, 0f, -4180f), 282f, 3, vfx));

            // 4. Initialize TurnManager & HUD
            _tm.InitializeBattle(_spawnedShips, settings.PlayerFaction, settings.RandomSeed);

            var hud = gameObject.AddComponent<BattleHudUI>();
            hud.BinocularReticleTex = BinocularReticleTex;
            hud.Initialize(_tm, _camRig);

            if (settings.IsAutomatedBenchmark)
            {
                StartCoroutine(RunAutomatedWindowsVerification());
            }
        }

        private void ConfigureNorthAtlanticAtmosphere()
        {
            // Crisp sub-arctic North Atlantic dawn: light horizon haze that preserves 11-18km warship silhouettes & smoke plumes!
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.56f, 0.63f, 0.70f, 1f);
            RenderSettings.fogDensity = 0.000015f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.50f, 0.58f, 0.66f);
            RenderSettings.ambientEquatorColor = new Color(0.36f, 0.42f, 0.48f);
            RenderSettings.ambientGroundColor = new Color(0.16f, 0.21f, 0.26f);

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = RenderSettings.fogColor;
            }
        }

        private ShipController SpawnShip(ShipSpec spec, GameObject modelPrefab, Vector3 pos, float headingDeg, int throttle, CombatVfxManager vfx)
        {
            var rootGo = new GameObject($"Ship_{spec.shipId}");
            var controller = rootGo.AddComponent<ShipController>();

            var visualRoot = new GameObject("VisualRollPitchRoot");
            visualRoot.transform.SetParent(rootGo.transform, false);

            GameObject modelInst;
            if (modelPrefab != null)
            {
                modelInst = Instantiate(modelPrefab, visualRoot.transform);
                modelInst.name = spec.shipId + "_Model";
                modelInst.transform.localPosition = Vector3.zero;
                modelInst.transform.localRotation = Quaternion.identity;
            }
            else
            {
                modelInst = GameObject.CreatePrimitive(PrimitiveType.Cube);
                modelInst.transform.SetParent(visualRoot.transform, false);
                modelInst.transform.localScale = new Vector3(spec.beamMeters, spec.draftMeters, spec.lengthMeters);
            }

            // Wire up main battery turrets by matching Turret_0..N and Barrels_0..N
            var turretList = new List<TurretController>();
            for (int i = 0; i < spec.turrets.Count; i++)
            {
                Transform tPivot = FindDeepChild(modelInst.transform, $"Turret_{i}");
                Transform bPivot = tPivot != null ? FindDeepChild(tPivot, $"Barrels_{i}") : null;
                var tcGo = tPivot != null ? tPivot.gameObject : new GameObject($"Turret_{i}_Logic");
                if (tPivot == null) tcGo.transform.SetParent(visualRoot.transform, false);

                var tc = tcGo.AddComponent<TurretController>();
                tc.Initialize(i, spec.turrets[i], tPivot, bPivot, spec.turretTraverseDegPerSec, spec.reloadSeconds);
                turretList.Add(tc);
            }

            controller.Initialize(spec, pos, headingDeg, throttle, visualRoot.transform, turretList.ToArray());

            // Attach wake, bow wave, battle fire/smoke, and towering boiler funnel exhaust plumes!
            controller.BowWaveVfx = vfx.AttachShipWakeEmitter(rootGo.transform, new Vector3(0f, 0.8f, spec.lengthMeters * 0.48f), true);
            controller.SternWakeVfx = vfx.AttachShipWakeEmitter(rootGo.transform, new Vector3(0f, 0.6f, -spec.lengthMeters * 0.49f), false);
            controller.FireSmokeVfx = vfx.AttachShipFireSmokeEmitter(visualRoot.transform, new Vector3(0f, spec.draftMeters * 0.9f, 0f));

            Vector3[] funnelTops = spec.shipId switch
            {
                "Bismarck" => new[] { new Vector3(0f, 28.0f, -5.5f) },
                "PrinzEugen" => new[] { new Vector3(0f, 23.6f, -2.5f) },
                "Hood" => new[] { new Vector3(0f, 26.6f, 5.2f), new Vector3(0f, 26.2f, -23.6f) },
                "PrinceOfWales" => new[] { new Vector3(0f, 26.5f, 2.3f), new Vector3(0f, 26.1f, -27.2f) },
                _ => new[] { new Vector3(0f, 25.0f, 0f) }
            };
            foreach (var fp in funnelTops)
            {
                controller.FunnelSmokeEmitters.Add(vfx.AttachFunnelSmokeEmitter(visualRoot.transform, fp));
            }

            return controller;
        }

        private static Transform FindDeepChild(Transform parent, string targetName)
        {
            foreach (Transform child in parent)
            {
                if (child.name == targetName) return child;
                var found = FindDeepChild(child, targetName);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>
        /// Automated Windows player verification & performance measurement routine (-benchmark).
        /// Captures screenshots of all 4 ships close-up, 3rd-person salvo, binocular view, and records REAL FPS.
        /// </summary>
        private IEnumerator RunAutomatedWindowsVerification()
        {
            string shotDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots"));
            Directory.CreateDirectory(shotDir);

            // Measure real FPS during gameplay
            float fpsTimer = 0f;
            int frames = 0;
            float minFps = 9999f;
            float sumFps = 0f;
            int fpsSamples = 0;

            void SampleFps()
            {
                frames++;
                fpsTimer += Time.unscaledDeltaTime;
                if (fpsTimer >= 0.5f)
                {
                    float fps = frames / fpsTimer;
                    if (fps < minFps) minFps = fps;
                    sumFps += fps;
                    fpsSamples++;
                    frames = 0;
                    fpsTimer = 0f;
                }
            }

            // 1. Close-up of KMS Bismarck (hero visual template)
            var bismarck = _tm.FindShipById("Bismarck");
            var eugen = _tm.FindShipById("PrinzEugen");
            var hood = _tm.FindShipById("Hood");
            var pow = _tm.FindShipById("PrinceOfWales");

            _camRig.SetShowcaseAngle(bismarck, 38f, 12f, 205f);
            for (float t = 0; t < 1.2f; t += Time.unscaledDeltaTime) { SampleFps(); yield return null; }
            ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, "02_Bismarck_CloseUp.png"));
            yield return new WaitForSecondsRealtime(0.4f);

            // 2. Close-up of HMS Hood & HMS Prince of Wales
            _camRig.SetShowcaseAngle(hood, -40f, 12f, 215f);
            for (float t = 0; t < 1.0f; t += Time.unscaledDeltaTime) { SampleFps(); yield return null; }
            ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, "03_HMS_Hood_CloseUp.png"));
            yield return new WaitForSecondsRealtime(0.4f);

            _camRig.SetShowcaseAngle(pow, 35f, 13f, 200f);
            for (float t = 0; t < 1.0f; t += Time.unscaledDeltaTime) { SampleFps(); yield return null; }
            ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, "04_HMS_PrinceOfWales_CloseUp.png"));
            yield return new WaitForSecondsRealtime(0.4f);

            _camRig.SetShowcaseAngle(eugen, -36f, 12f, 185f);
            for (float t = 0; t < 1.0f; t += Time.unscaledDeltaTime) { SampleFps(); yield return null; }
            ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, "05_PrinzEugen_CloseUp.png"));
            yield return new WaitForSecondsRealtime(0.4f);

            // 3. Binocular aiming mode from Bismarck toward Hood (demonstrating manual sight calibration offset!)
            _camRig.FocusOnShip(bismarck, snap: true);
            _camRig.AimTargetShip = hood;
            bismarck.CurrentOrder.aimBearingOffsetDeg = 0.85f;
            bismarck.CurrentOrder.rangeOffsetMeters = -450f;
            _camRig.SetBinocularMode(true);
            for (float t = 0; t < 0.9f; t += Time.unscaledDeltaTime) { SampleFps(); yield return null; }
            ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, "06_Binocular_Aiming.png"));
            yield return new WaitForSecondsRealtime(0.4f);

            // 4. Third-person combat & live full salvo firing + enemy-centered shell-follow observation!
            _camRig.SetBinocularMode(false);
            _camRig.SetShowcaseAngle(bismarck, 132f, 15f, 275f);
            foreach (var ps in _tm.PlayerShips)
            {
                ps.CurrentOrder.fireAuthorized = true;
                ps.CurrentOrder.targetHeadingDeg = (ps.Kinematics.HeadingDeg + 20f) % 360f;
            }
            _tm.ConfirmPlayerTurn();

            // Capture mid-salvo shell follow cruise
            for (float t = 0; t < 1.1f; t += Time.unscaledDeltaTime) { SampleFps(); yield return null; }
            ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, "07_ThirdPerson_Salvo_Combat.png"));

            // Wait for shells to impact around centered enemy ship & capture rising water plumes + observation banner!
            bool capturedImpact = false;
            float waitMax = 22f;
            float elapsed = 0f;
            while (elapsed < waitMax && _tm.CurrentRound < 2)
            {
                SampleFps();
                if (!capturedImpact && _camRig.IsInImpactObservation && !_tm.Ballistics.HasAirborneShells && _tm.PhaseSimElapsed >= 10.0f)
                {
                    for (float w = 0; w < 0.38f; w += Time.unscaledDeltaTime) { SampleFps(); yield return null; }
                    ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, "07b_ShellFollow_EnemyCentered.png"));
                    capturedImpact = true;
                }
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            // Face enemy fleet in Round 2 to verify visual horizon spotting (funnel smoke + 3D lookout markers)!
            _camRig.AimTargetShip = hood;
            _camRig.FocusOnShip(bismarck, snap: true);
            for (float w = 0; w < 0.65f; w += Time.unscaledDeltaTime) { SampleFps(); yield return null; }
            ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, "08_Round2_TacticalHUD.png"));
            yield return new WaitForSecondsRealtime(0.5f);

            float avgFps = fpsSamples > 0 ? sumFps / fpsSamples : 0f;
            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "BenchmarkReport.txt"));
            string report =
                $"Steel Seas: Denmark Strait — Windows Standalone Runtime Verification\n" +
                $"Resolution: {Screen.width}x{Screen.height} (Fullscreen={Screen.fullScreen})\n" +
                $"Quality Level: {QualitySettings.names[QualitySettings.GetQualityLevel()]}\n" +
                $"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType})\n" +
                $"CPU: {SystemInfo.processorType} ({SystemInfo.processorCount} threads)\n" +
                $"Measured Avg FPS: {avgFps:F1}\n" +
                $"Measured Min FPS: {(minFps < 9000f ? minFps : avgFps):F1}\n" +
                $"Round Reached: {_tm.CurrentRound}\n" +
                $"Battle Log Entries: {_tm.BattleLog.Count}\n";
            File.WriteAllText(reportPath, report);
            Debug.Log(report);
            Application.Quit(0);
        }
    }
}
