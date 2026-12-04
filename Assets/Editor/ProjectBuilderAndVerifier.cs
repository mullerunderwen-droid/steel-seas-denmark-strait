using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using SteelSeas.Audio;
using SteelSeas.CameraSystem;
using SteelSeas.Combat;
using SteelSeas.Core;
using SteelSeas.Data;
using SteelSeas.Environment;
using SteelSeas.Simulation;
using SteelSeas.UI;

namespace SteelSeas.EditorTools
{
    public static class ProjectBuilderAndVerifier
    {
        private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
        private const string BattleScenePath = "Assets/Scenes/DenmarkStraitBattle.unity";

        [MenuItem("SteelSeas/1. Setup Assets, URP, Prefabs & Scenes")]
        public static void SetupAllProjectAssets()
        {
            EnsureFolders();
            ConfigureTextureImporters();
            SetupUrpPipelineAsset();
            GenerateScriptableObjectConfigs();

            var oceanMat = CreateOceanMaterial();
            var smokeMat = CreateParticleMaterial("Assets/Materials/VFX/SmokeParticle.mat", "Assets/Textures/VFX/SoftSmoke.png", false);
            var flashMat = CreateParticleMaterial("Assets/Materials/VFX/FlashParticle.mat", "Assets/Textures/VFX/FlashGlow.png", true);

            var prefabs = new Dictionary<string, GameObject>();
            foreach (var spec in HistoricalDatabase.GetAllShips())
            {
                var p = BuildShipPrefab(spec);
                if (p == null) throw new Exception($"Failed to build ship prefab for {spec.shipId}");
                prefabs[spec.shipId] = p;
            }

            BuildMainMenuScene();
            BuildBattleScene(prefabs, oceanMat, smokeMat, flashMat);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainMenuScenePath, true),
                new EditorBuildSettingsScene(BattleScenePath, true)
            };

            PlayerSettings.companyName = "AtlanticFleetStudio";
            PlayerSettings.productName = "Atlantic Fleet";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.runInBackground = true;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[SteelSeas] SetupAllProjectAssets completed cleanly.");
        }

        [MenuItem("SteelSeas/2. Run 12-Round Dual-Faction Verification")]
        public static void RunHeadless12RoundVerification()
        {
            SetupAllProjectAssets();
            var sb = new StringBuilder();
            sb.AppendLine("=== Steel Seas: Denmark Strait — Automated 12-Round Dual-Faction & Modular Systems Verification ===");
            bool allPassed = true;

            sb.AppendLine("\n--- Modular Armor, Crew Casualties & Manual Spotting Unit Checks ---");
            if (!RunModularDamageAndSpottingChecks(sb)) allPassed = false;
            if (!VerifyV121Balance(sb)) allPassed = false;

            foreach (var faction in new[] { Faction.German, Faction.British })
            {
                sb.AppendLine($"\n--- Testing Player Faction: {faction} (Denmark Strait 12-Round) ---");
                bool ok = SimulateFactionBattle(faction, 12, sb);
                if (!ok) allPassed = false;
            }

            sb.AppendLine("\n--- Testing All 5 Atlantic Fleet Asymmetric Large-Fleet Scenarios (5 Nations, 35 Ships) ---");
            if (!VerifyAllFiveHistoricalScenarios(sb)) allPassed = false;

            sb.AppendLine("\n--- Testing v1.1.0 Tactical Systems (Escort Coordinated Fire, Torpedoes, Recon, Smoke, Evasion) ---");
            if (!VerifyV11TacticalSystems(sb)) allPassed = false;

            string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "VerificationReport_12Rounds.txt"));
            File.WriteAllText(outPath, sb.ToString());
            Debug.Log(sb.ToString());
            if (!allPassed)
            {
                Debug.LogError("[SteelSeas] Automated verification FAILED!");
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
            else
            {
                Debug.Log($"[SteelSeas] Automated verification PASSED! Report: {outPath}");
            }
        }

        private static bool RunModularDamageAndSpottingChecks(StringBuilder sb)
        {
            var bismarckSpec = HistoricalDatabase.CreateBismarck();
            var hoodSpec = HistoricalDatabase.CreateHood();
            var rng = new DeterministicRng(20261203);

            // 1. Verify Crew Complement initialization (Bismarck 2092, Hood 1418)
            var hoodDmg = new DamageModel(hoodSpec);
            bool crewInitOk = hoodDmg.TotalCrew == 1418 && hoodDmg.ActiveCrew == 1418;

            // 2. Verify specific turret hit damages the nearest turret (Aft turret X/Y at zNorm ~ -0.3)
            var tmpRoot = new GameObject("UnitCheckTemp");
            var turrets = new List<TurretController>();
            for (int i = 0; i < hoodSpec.turrets.Count; i++)
            {
                var tGo = new GameObject($"T_{i}");
                tGo.transform.SetParent(tmpRoot.transform);
                var tc = tGo.AddComponent<TurretController>();
                tc.Initialize(i, hoodSpec.turrets[i], tGo.transform, tGo.transform, hoodSpec.turretTraverseDegPerSec, hoodSpec.reloadSeconds);
                turrets.Add(tc);
            }
            // Hit turret height at aft zone (z = -0.30 * halfLen)
            var turretHit = hoodDmg.ApplyShellImpact(
                bismarckSpec, AmmoType.AP,
                new Vector3(0f, hoodSpec.draftMeters * 0.95f, -hoodSpec.lengthMeters * 0.5f * 0.30f),
                new Vector3(1f, -0.15f, 0f).normalized,
                10f, 12000f, turrets.ToArray(), rng);
            bool turretHitOk = turretHit.AffectedTurretIndex >= 2 && turrets[turretHit.AffectedTurretIndex].HealthState != ModuleHealthState.Operational;

            // 3. Verify stern steering gear hit degrades or jams steering
            var bisDmg = new DamageModel(bismarckSpec);
            bool steeringAffected = false;
            for (int k = 0; k < 4; k++)
            {
                bisDmg.ApplyShellImpact(
                    hoodSpec, AmmoType.AP,
                    new Vector3(0f, 4f, -bismarckSpec.lengthMeters * 0.5f * 0.80f),
                    new Vector3(1f, -0.25f, 0f).normalized,
                    15f, 13000f, null, rng);
                if (bisDmg.SteeringState != ModuleHealthState.Operational || bisDmg.IsSteeringJammed)
                {
                    steeringAffected = true;
                    break;
                }
            }

            // 4. Verify midship machinery hit reduces speed multiplier
            var machDmg = new DamageModel(bismarckSpec);
            for (int k = 0; k < 5; k++)
            {
                machDmg.ApplyShellImpact(
                    hoodSpec, AmmoType.AP,
                    new Vector3(0f, 3f, 0f),
                    new Vector3(1f, -0.2f, 0f).normalized,
                    14f, 11000f, null, rng);
            }
            bool speedReducedOk = machDmg.GetSpeedMultiplier() < 0.85f && machDmg.Casualties > 100;

            // 5. Verify Hood plunging fire magazine penetration can trigger catastrophic detonation
            bool magDetonated = false;
            for (int trial = 0; trial < 15; trial++)
            {
                var hTest = new DamageModel(hoodSpec);
                var res = hTest.ApplyShellImpact(
                    bismarckSpec, AmmoType.AP,
                    new Vector3(0f, hoodSpec.draftMeters * 0.9f, -hoodSpec.lengthMeters * 0.5f * 0.34f),
                    new Vector3(0.75f, -0.65f, 0f).normalized,
                    26f, 15500f, null, rng);
                if (res.CausedMagazineDetonation && hTest.IsSunk)
                {
                    magDetonated = true;
                    break;
                }
            }

            // 6. Verify crew loss threshold sinks ship when active crew < 22%
            var sinkDmg = new DamageModel(HistoricalDatabase.CreatePrinzEugen());
            for (int k = 0; k < 30 && !sinkDmg.IsSunk; k++)
            {
                float z = ((k % 5) - 2) * 0.35f * (sinkDmg.Spec.lengthMeters * 0.5f);
                sinkDmg.ApplyShellImpact(bismarckSpec, AmmoType.AP, new Vector3(0f, 3f, z), new Vector3(1f, -0.2f, 0f).normalized, 16f, 12000f, null, rng);
            }
            bool crewSinkOk = sinkDmg.IsSunk && sinkDmg.IsCombatIncapable;

            // 7. Verify armor angling ricochet (steep 62 deg angle against Bismarck 320mm belt bounces 381mm AP!)
            var angleDmg = new DamageModel(bismarckSpec);
            var ricoRes = angleDmg.ApplyShellImpact(
                hoodSpec, AmmoType.AP,
                new Vector3(0f, 3f, 0f),
                new Vector3(Mathf.Cos(63f * Mathf.Deg2Rad), -0.1f, Mathf.Sin(63f * Mathf.Deg2Rad)).normalized,
                8f, 11500f, null, rng);
            bool anglingRicoOk = ricoRes.ResultType == HitResultType.Ricochet && ricoRes.CrewLost == 0;

            bool fullScreenCfgOk = PlayerSettings.fullScreenMode == FullScreenMode.FullScreenWindow && PlayerSettings.resizableWindow;

            UnityEngine.Object.DestroyImmediate(tmpRoot);

            sb.AppendLine($"  CrewInit={crewInitOk}, SpecificTurretHit={turretHitOk} (Idx={turretHit.AffectedTurretIndex}), SteeringAffected={steeringAffected}, SpeedReduced={speedReducedOk} (Mult={machDmg.GetSpeedMultiplier():0.00}), HoodPlungingMagDetonation={magDetonated}, CrewThresholdSink={crewSinkOk}, ArmorAnglingRicochet={anglingRicoOk}, FullScreenDefault={fullScreenCfgOk}");
            return crewInitOk && turretHitOk && steeringAffected && speedReducedOk && magDetonated && crewSinkOk && anglingRicoOk && fullScreenCfgOk;
        }

        [MenuItem("SteelSeas/3. Build Windows 64-bit Standalone")]
        public static void BuildWindows64Standalone()
        {
            SetupAllProjectAssets();

            PlayerSettings.bundleVersion = DemoPlatform.Version;
            string buildDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Builds", "Windows"));
            if (Directory.Exists(buildDir))
            {
                foreach (var oldExe in new[] { "SteelSeasDenmarkStrait.exe" })
                {
                    string p = Path.Combine(buildDir, oldExe);
                    if (File.Exists(p)) File.Delete(p);
                }
                string oldData = Path.Combine(buildDir, "SteelSeasDenmarkStrait_Data");
                if (Directory.Exists(oldData)) Directory.Delete(oldData, true);
            }
            Directory.CreateDirectory(buildDir);
            string exePath = Path.Combine(buildDir, "AtlanticFleet.exe");

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { MainMenuScenePath, BattleScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary summary = report.summary;
            Debug.Log($"[AtlanticFleet] Build result: {summary.result}, size: {summary.totalSize / (1024 * 1024)} MB, errors: {summary.totalErrors}, time: {summary.totalTime}");
            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("[AtlanticFleet] Windows 64-bit build FAILED!");
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
            else File.WriteAllText(Path.Combine(buildDir, "BUILD_VERSION.txt"), DemoPlatform.Version + " | Atlantic Fleet Windows x64 (5 Asymmetric Large-Fleet Battles, 35 Ships / 27 Hulls) | " + DateTime.UtcNow.ToString("u"));
        }

        private static bool SimulateFactionBattle(Faction playerFaction, int targetRounds, StringBuilder sb)
        {
            var root = new GameObject("VerifyHarness");
            var ballistics = root.AddComponent<BallisticsEngine>();
            var tm = root.AddComponent<TurnManager>();
            tm.Ballistics = ballistics;

            var ships = new List<ShipController>();
            var specs = HistoricalDatabase.GetAllDenmarkStraitShips();
            Vector3[] positions =
            {
                new Vector3(-4200f, 0f,  5200f),
                new Vector3(-4550f, 0f,  4450f),
                new Vector3( 4800f, 0f, -4900f),
                new Vector3( 5550f, 0f, -5250f)
            };
            float[] headings = { 205f, 205f, 282f, 282f };

            for (int i = 0; i < specs.Count; i++)
            {
                var spec = specs[i];
                var sGo = new GameObject("Sim_" + spec.shipId);
                sGo.transform.SetParent(root.transform);
                var sc = sGo.AddComponent<ShipController>();

                var turrets = new List<TurretController>();
                for (int ti = 0; ti < spec.turrets.Count; ti++)
                {
                    var tGo = new GameObject($"Turret_{ti}");
                    tGo.transform.SetParent(sGo.transform, false);
                    var bGo = new GameObject($"Barrels_{ti}");
                    bGo.transform.SetParent(tGo.transform, false);
                    var tc = tGo.AddComponent<TurretController>();
                    tc.Initialize(ti, spec.turrets[ti], tGo.transform, bGo.transform, spec.turretTraverseDegPerSec, spec.reloadSeconds);
                    turrets.Add(tc);
                }
                sc.Initialize(spec, positions[i], headings[i], 3, sGo.transform, turrets.ToArray());
                ships.Add(sc);
            }

            // Verify turret firing arc constraint on Bismarck before battle
            var bismarck = ships[0];
            bool bowArcValid = bismarck.Turrets[0].IsBearingInFiringArc(20f);
            bool bowAftDeadzoneBlocked = !bismarck.Turrets[0].IsBearingInFiringArc(178f);
            bool aftBowDeadzoneBlocked = !bismarck.Turrets[3].IsBearingInFiringArc(2f);
            sb.AppendLine($"  Turret Arc Check: bowValid={bowArcValid}, bowAftBlocked={bowAftDeadzoneBlocked}, aftBowBlocked={aftBowDeadzoneBlocked}");

            tm.InitializeBattle(ships, playerFaction, 19410524);
            tm.AutoFriendlyAssistFire = false;

            Vector3 initPos = ships[0].Kinematics.Position;
            int totalSalvoEvents = 0;
            int totalHits = 0;
            int round1PlayerHits = 0;
            var seenFirstPlayerSalvo = new HashSet<string>();
            ballistics.OnSalvoComplete += (fb, shooter) =>
            {
                totalSalvoEvents++;
                totalHits += fb.hits;
                if (shooter.Spec.faction == playerFaction && seenFirstPlayerSalvo.Add(shooter.Spec.shipId))
                    round1PlayerHits += fb.hits;
            };

            int safetyTicks = 0;
            float nextPlayerCheckTime = 0f;
            float maxSimSec = targetRounds * 20f;
            var consumedFb = new Dictionary<string, SalvoFeedback>();
            while (tm.TotalSimTime < maxSimSec && tm.CurrentPhase != TurnPhase.BattleEnded && safetyTicks < 12000)
            {
                if (tm.TotalSimTime >= nextPlayerCheckTime)
                {
                    nextPlayerCheckTime = tm.TotalSimTime + 2.0f;
                    foreach (var ps in tm.PlayerShips)
                    {
                        if (!ps.IsAlive) continue;
                        var tgt = tm.GetFirstAlive(tm.AiShips);
                        if (tgt != null)
                        {
                            ps.CurrentOrder.targetShipId = tgt.Spec.shipId;
                            var fb = ps.LastSalvoFeedback;
                            if (fb != null && fb.targetName == tgt.Spec.displayNameCN &&
                                (!consumedFb.TryGetValue(ps.Spec.shipId, out var prev) || !ReferenceEquals(prev, fb)))
                            {
                                consumedFb[ps.Spec.shipId] = fb;
                                ps.CurrentOrder.rangeOffsetMeters = Mathf.Clamp(
                                    ps.CurrentOrder.rangeOffsetMeters - fb.avgRangeErrorMeters * 0.85f,
                                    -2800f, 2800f);
                                ps.CurrentOrder.aimBearingOffsetDeg = Mathf.Clamp(
                                    ps.CurrentOrder.aimBearingOffsetDeg - fb.avgBearingErrorDeg * 0.85f,
                                    -12f, 12f);
                            }

                            float brg = NavalPhysics.DirectionToHeadingDeg(tgt.Kinematics.Position - ps.Kinematics.Position);
                            ps.CurrentOrder.targetHeadingDeg = (brg + 70f) % 360f;
                            ps.CurrentOrder.ammoType = (tm.CurrentRound % 3 == 0) ? AmmoType.HE : AmmoType.AP;
                            if (ps.Damage.CanActivateDamageControl) ps.Damage.ActivateDamageControl(ps.Turrets);
                            if (!ballistics.HasAirborneSalvoFrom(ps) && ps.GetReadyTurretCount() > 0)
                                tm.FirePlayerShipMainGuns(ps);
                        }
                    }
                }
                tm.StepFixedSimulation(tm.FixedSimStep);
                safetyTicks++;
            }

            float distMoved = Vector3.Distance(initPos, ships[0].Kinematics.Position);
            sb.AppendLine($"  Completed Rounds: {tm.CurrentRound - 1} (Phase={tm.CurrentPhase}, SimTime={tm.TotalSimTime:0.0}s)");
            sb.AppendLine($"  Round-1 Uncalibrated Player Hits: {round1PlayerHits} (expected 0 — proves NO auto-aim!)");
            sb.AppendLine($"  Bismarck Distance Traveled: {distMoved:0.0}m | Salvos Resolved: {totalSalvoEvents} | Total Calibrated Hits: {totalHits}");
            foreach (var s in ships)
            {
                sb.AppendLine($"    - {s.Spec.shipId}: Crew={s.Damage.ActiveCrew}/{s.Damage.TotalCrew} ({s.Damage.CrewPercent * 100f:0.0}%), Fires={s.Damage.ActiveFires}, Flood={s.Damage.FloodingSeverity * 100f:0}%, Steer={s.Damage.SteeringState}, Prop={s.Damage.PropulsionState}, Sunk={s.Damage.IsSunk} ({s.Damage.LossReasonCN})");
            }

            bool passed = bowArcValid && bowAftDeadzoneBlocked && aftBowDeadzoneBlocked
                          && round1PlayerHits == 0
                          && (tm.CurrentRound >= targetRounds || tm.CurrentPhase == TurnPhase.BattleEnded)
                          && distMoved > 300f && totalSalvoEvents >= 6 && totalHits >= 4;

            UnityEngine.Object.DestroyImmediate(root);
            return passed;
        }

        private static bool VerifyAllFiveHistoricalScenarios(StringBuilder sb)
        {
            bool allOk = true;
            foreach (var scen in BattleScenarioCatalog.GetAllScenarios())
            {
                var root = new GameObject("VerifyScen_" + scen.scenarioId);
                var ballistics = root.AddComponent<BallisticsEngine>();
                var tm = root.AddComponent<TurnManager>();
                tm.Ballistics = ballistics;

                var ships = new List<ShipController>();
                var allPlacements = new List<ShipSpawnPlacement>();
                allPlacements.AddRange(scen.sideAShips);
                allPlacements.AddRange(scen.sideBShips);

                foreach (var p in allPlacements)
                {
                    var spec = HistoricalDatabase.GetById(p.shipId);
                    var sGo = new GameObject("Sim_" + spec.shipId);
                    sGo.transform.SetParent(root.transform);
                    var sc = sGo.AddComponent<ShipController>();
                    var turrets = new List<TurretController>();
                    for (int ti = 0; ti < spec.turrets.Count; ti++)
                    {
                        var tGo = new GameObject($"Turret_{ti}");
                        tGo.transform.SetParent(sGo.transform, false);
                        var bGo = new GameObject($"Barrels_{ti}");
                        bGo.transform.SetParent(tGo.transform, false);
                        var tc = tGo.AddComponent<TurretController>();
                        tc.Initialize(ti, spec.turrets[ti], tGo.transform, bGo.transform, spec.turretTraverseDegPerSec, spec.reloadSeconds);
                        turrets.Add(tc);
                    }
                    sc.Initialize(spec, p.position, p.headingDeg, p.initialThrottle, sGo.transform, turrets.ToArray());
                    ships.Add(sc);
                }

                tm.InitializeBattle(ships, scen.factionA, scen.defaultSeed, scen);
                int salvos = 0;
                ballistics.OnSalvoComplete += (fb, shooter) => { salvos++; };

                int safety = 0;
                float nextFireCheck = 0f;
                while (tm.TotalSimTime < 75f && tm.CurrentPhase != TurnPhase.BattleEnded && safety < 4000)
                {
                    if (tm.TotalSimTime >= nextFireCheck)
                    {
                        nextFireCheck = tm.TotalSimTime + 2.5f;
                        if (tm.SelectedPlayerShip != null && tm.SelectedPlayerShip.IsAlive)
                        {
                            var tgt = tm.GetFirstAlive(tm.AiShips);
                            if (tgt != null)
                            {
                                float brg = NavalPhysics.DirectionToHeadingDeg(tgt.Kinematics.Position - tm.SelectedPlayerShip.Kinematics.Position);
                                bool allFwd = tm.SelectedPlayerShip.Spec.turrets.TrueForAll(t => !t.isAftFacing);
                                tm.SelectedPlayerShip.CurrentOrder.targetHeadingDeg = (brg + (allFwd ? 30f : 70f)) % 360f;
                                tm.FirePlayerShipMainGuns(tm.SelectedPlayerShip);
                            }
                        }
                    }
                    tm.StepFixedSimulation(tm.FixedSimStep);
                    safety++;
                }

                bool ok = (tm.TotalSimTime >= 70f || tm.CurrentPhase == TurnPhase.BattleEnded) && salvos >= 2;
                sb.AppendLine($"  Stage {scen.stageIndex} [{scen.scenarioId}] ({scen.battleScaleTagCN} | {scen.factionADifficultyLabelCN} vs {scen.factionBDifficultyLabelCN}): Ships={ships.Count}, Factions={scen.factionA} vs {scen.factionB}, SimTime={tm.TotalSimTime:0}s, Salvos={salvos} => {(ok ? "PASS" : "FAIL")}");
                if (!ok) allOk = false;
                UnityEngine.Object.DestroyImmediate(root);
            }
            return allOk;
        }

        private static bool VerifyV121Balance(StringBuilder sb)
        {
            var dd = HistoricalDatabase.GetById("Nubian");
            var bb = HistoricalDatabase.GetById("Bismarck");
            var light = HistoricalDatabase.GetById("Maestrale");
            int heavyCrew = 0, lightCrew = 0, heavyFires = 0, lightFires = 0;
            bool armorOk = true;
            for (int seed = 1; seed <= 200; seed++)
            {
                var heavyHe = new DamageModel(bb).ApplyShellImpact(dd, AmmoType.HE,
                    new Vector3(bb.beamMeters * 0.5f, 1f, 0f), Vector3.right, 10f, 10000f, null, new DeterministicRng(seed));
                var lightHe = new DamageModel(light).ApplyShellImpact(dd, AmmoType.HE,
                    new Vector3(light.beamMeters * 0.5f, 1f, 0f), Vector3.right, 10f, 10000f, null, new DeterministicRng(seed));
                heavyCrew += heavyHe.CrewLost; lightCrew += lightHe.CrewLost;
                if (heavyHe.StartedFire) heavyFires++;
                if (lightHe.StartedFire) lightFires++;
                var ap = new DamageModel(bb).ApplyShellImpact(dd, AmmoType.AP,
                    new Vector3(bb.beamMeters * 0.5f, 1f, 0f), Vector3.right, 10f, 1000f, null, new DeterministicRng(seed));
                armorOk &= ap.ResultType == HitResultType.Shatter && !ap.CausedMagazineDetonation;
            }
            bool equipmentOk = true;
            foreach (var spec in HistoricalDatabase.GetAllShips())
            {
                if (spec.shipClassCN == "驱逐舰")
                    equipmentOk &= spec.maxTorpedoSalvos == 2 && spec.apPenetrationAt15kmMm < 65f && spec.heFireChance < 0.08f;
                else equipmentOk &= spec.maxTorpedoSalvos <= 1;
            }
            bool heOk = lightCrew > 0 && heavyCrew < lightCrew * 0.20f && heavyFires < lightFires;
            sb.AppendLine($"  V121Balance: DD_AP_vs_BB={armorOk}, HE_ProtectedCrew={heavyCrew}/LightCrew={lightCrew}, ProtectedFires={heavyFires}/LightFires={lightFires}, Equipment={equipmentOk} => {(armorOk && heOk && equipmentOk ? "PASS" : "FAIL")}");
            return armorOk && heOk && equipmentOk;
        }

        private static bool VerifyV11TacticalSystems(StringBuilder sb)
        {
            var scen = BattleScenarioCatalog.CreateCalabria1940(); // 4v5 = 9-ship large fleet
            var root = new GameObject("VerifyV12RealtimeTactical");
            var ballistics = root.AddComponent<BallisticsEngine>();
            var camGo = new GameObject("TestCam");
            camGo.transform.SetParent(root.transform);
            camGo.AddComponent<Camera>();
            var camRig = camGo.AddComponent<NavalCameraRig>();
            var tm = root.AddComponent<TurnManager>();
            tm.Ballistics = ballistics;
            tm.CameraRig = camRig;

            var ships = new List<ShipController>();
            var allPlacements = new List<ShipSpawnPlacement>();
            allPlacements.AddRange(scen.sideAShips);
            allPlacements.AddRange(scen.sideBShips);
            foreach (var p in allPlacements)
            {
                var spec = HistoricalDatabase.GetById(p.shipId);
                var sGo = new GameObject("V12_" + spec.shipId);
                sGo.transform.SetParent(root.transform);
                var sc = sGo.AddComponent<ShipController>();
                var turrets = new List<TurretController>();
                for (int ti = 0; ti < spec.turrets.Count; ti++)
                {
                    var tGo = new GameObject($"T_{ti}");
                    tGo.transform.SetParent(sGo.transform, false);
                    var bGo = new GameObject($"B_{ti}");
                    bGo.transform.SetParent(tGo.transform, false);
                    var tc = tGo.AddComponent<TurretController>();
                    tc.Initialize(ti, spec.turrets[ti], tGo.transform, bGo.transform, spec.turretTraverseDegPerSec, spec.reloadSeconds);
                    turrets.Add(tc);
                }
                sc.Initialize(spec, p.position, p.headingDeg, p.initialThrottle, sGo.transform, turrets.ToArray());
                ships.Add(sc);
            }

            tm.InitializeBattle(ships, scen.factionA, 19400709, scen);
            tm.AutoFriendlyAssistFire = true;

            // 1. Real-Time Main Gun Reload Gate + Dense-Fleet Shell-Follow Target Lock Accuracy!
            // Have PlayerShips[0] (Warspite) fire at AiShips[0] (GiulioCesare), THEN select PlayerShips[2] (Gloucester)
            // targeting AiShips[3] (Pola, in dense 5-ship Italian screen) and verify ShellFollow strictly locks onto Pola!
            var flagship = tm.PlayerShips[0];
            int f0 = tm.FirePlayerShipMainGuns(flagship);
            int f0ImmediateSecond = tm.FirePlayerShipMainGuns(flagship); // MUST be 0 while reloading!
            bool anyReloading = false;
            foreach (var t in flagship.Turrets) if (t.ReloadRemainingSeconds > 10f) anyReloading = true;
            bool reloadGateOk = f0 > 0 && f0ImmediateSecond == 0 && anyReloading;

            var gloucester = tm.PlayerShips[2];
            var pola = tm.AiShips[3];
            tm.SelectPlayerShip(2);
            tm.SelectEnemyTarget(pola);
            int fGlouc = tm.FirePlayerShipMainGuns(gloucester);
            bool shellFollowLockOk = fGlouc > 0 && camRig.IsShellFollowMode && camRig.ShellFollowTargetShip == pola;
            camRig.CancelShellFollow();

            // 2. Real-Time Recon Plane & Smoke Screen
            float trueDist = Vector3.Distance(gloucester.Kinematics.Position, pola.Kinematics.Position);
            float biasBeforeRecon = Mathf.Abs(gloucester.GetObservedDistanceMeters(pola) - trueDist);
            tm.ActivatePlayerReconPlane();
            float biasAfterRecon = Mathf.Abs(gloucester.GetObservedDistanceMeters(pola) - trueDist);
            bool reconOk = tm.ActiveReconPlanes.Count >= 1 && tm.IsTargetAerialSpottedFor(scen.factionA, pola) && biasAfterRecon <= biasBeforeRecon * 0.45f + 5f;

            var dd = tm.PlayerShips[tm.PlayerShips.Count - 1]; // Nubian
            tm.SelectPlayerShip(tm.PlayerShips.Count - 1);
            tm.ActivatePlayerSmokeScreen();
            bool smokeOk = tm.ActiveSmokeZones.Count >= 1 && tm.IsLineScreenedBySmoke(dd.Kinematics.Position - Vector3.forward * 800f, dd.Kinematics.Position + Vector3.forward * 800f);

            // 3. Two-Stage Torpedo Launch ([T] 1st press = Arm, 2nd press = Fire!)
            // Position dd in torpedo range & broadside to Pola to verify clean 2-stage Arm -> Launch
            dd.Kinematics.Position = pola.Kinematics.Position + new Vector3(-4200f, 0f, 0f);
            dd.Kinematics.HeadingDeg = 0f; // Broadside (90 deg) to Pola at +X
            dd.SyncLogicalTransform();
            tm.SelectEnemyTarget(pola);
            string stage1 = tm.TriggerOrLaunchPlayerTorpedoes();
            bool torpArmOk = dd.TorpedoState == TorpedoTubeState.ArmedAiming && ballistics.ActiveTorpedoes.Count == 0;
            string stage2 = tm.TriggerOrLaunchPlayerTorpedoes();
            bool torpLaunchOk = dd.TorpedoState == TorpedoTubeState.Reloading && ballistics.ActiveTorpedoes.Count >= 4 && dd.TorpedoReloadSeconds >= 149f && dd.TorpedoSalvosRemaining == 1;

            // 4. Real-Time Friendly Escort Coordinated Fire (step 12s -> escorts fire automatically!)
            var friendlyShooters = new HashSet<string>();
            ballistics.OnSalvoComplete += (fb, shooter) =>
            {
                if (shooter != null && shooter.Spec.faction == scen.factionA)
                    friendlyShooters.Add(shooter.Spec.shipId);
            };
            for (int t = 0; t < 480; t++) tm.StepFixedSimulation(tm.FixedSimStep); // 24s sim time
            bool escortAssistOk = friendlyShooters.Count >= 2;
            bool torpedoCooldownOk = dd.TorpedoReloadSeconds > 120f && !dd.CanLaunchTorpedoesAt(pola, out _, out _);

            // 5. Torpedo Flooding & Evasion Break
            var torpVictim = new DamageModel(HistoricalDatabase.CreateGiulioCesare());
            var torpRes = torpVictim.ApplyTorpedoImpact(dd.Spec, Vector3.zero, new DeterministicRng(777));
            bool torpFloodOk = torpRes.CausedFlooding && torpVictim.FloodingSeverity >= 0.20f && torpRes.CrewLost >= 150;

            var enemyBB = tm.AiShips[0];
            enemyBB.UpdateFireControlSolution(flagship.Spec.shipId, tm.Rng);
            enemyBB.ApplyReconSpottingBonus(flagship.Spec.shipId, tm.Rng);
            float solHigh = enemyBB.FireControlSolution;
            enemyBB.DegradeSolutionFromTargetManeuver(0.88f, tm.Rng);
            bool evasionBreakOk = (solHigh - enemyBB.FireControlSolution) >= 0.20f;

            sb.AppendLine($"  TorpedoCooldown150s={torpedoCooldownOk}, RealtimeReloadGate={reloadGateOk}, ShellFollowStrictLock={shellFollowLockOk} (Locked={camRig.ShellFollowTargetShip?.Spec.shipId}), TwoStageTorpArm={torpArmOk} ({stage1}), TwoStageTorpFire={torpLaunchOk} ({stage2}, Active={ballistics.ActiveTorpedoes.Count}), EscortAssistFire={escortAssistOk} (Shooters={friendlyShooters.Count}), ReconSpot={reconOk}, SmokeScreen={smokeOk}, TorpedoFlood={torpFloodOk}, EvasionBreak={evasionBreakOk}");

            UnityEngine.Object.DestroyImmediate(root);
            return reloadGateOk && shellFollowLockOk && torpArmOk && torpLaunchOk && torpedoCooldownOk && escortAssistOk && reconOk && smokeOk && torpFloodOk && evasionBreakOk;
        }

        private static void EnsureFolders()
        {
            string[] dirs =
            {
                "Assets/Scenes",
                "Assets/Materials",
                "Assets/Materials/Ships",
                "Assets/Materials/VFX",
                "Assets/Prefabs",
                "Assets/Prefabs/Ships",
                "Assets/ScriptableObjects",
                "Assets/Settings"
            };
            foreach (var d in dirs)
            {
                if (!AssetDatabase.IsValidFolder(d))
                {
                    string parent = Path.GetDirectoryName(d).Replace("\\", "/");
                    string name = Path.GetFileName(d);
                    AssetDatabase.CreateFolder(parent, name);
                }
            }
        }

        private static void ConfigureTextureImporters()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Textures" });
            foreach (var g in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;

                bool changed = false;
                if (path.Contains("Normal"))
                {
                    if (imp.textureType != TextureImporterType.NormalMap)
                    {
                        imp.textureType = TextureImporterType.NormalMap;
                        changed = true;
                    }
                }
                else if (path.Contains("/UI/"))
                {
                    if (imp.mipmapEnabled || imp.npotScale != TextureImporterNPOTScale.None)
                    {
                        imp.mipmapEnabled = false;
                        imp.npotScale = TextureImporterNPOTScale.None;
                        imp.maxTextureSize = 2048;
                        changed = true;
                    }
                }

                if (path.Contains("/Ships/") && (imp.maxTextureSize != 1024 || !imp.crunchedCompression))
                {
                    imp.maxTextureSize = 1024;
                    imp.crunchedCompression = true;
                    imp.compressionQuality = 75;
                    changed = true;
                }

                if (changed) imp.SaveAndReimport();
            }
        }

        private static void SetupUrpPipelineAsset()
        {
            string rendererPath = "Assets/Settings/SteelSeasUniversalRenderer.asset";
            string urpPath = "Assets/Settings/SteelSeasURPAsset.asset";

            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, rendererPath);
            }

            var urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(urpPath);
            if (urpAsset == null)
            {
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                urpAsset.supportsCameraDepthTexture = true;
                urpAsset.supportsCameraOpaqueTexture = true;
                urpAsset.msaaSampleCount = 4;
                urpAsset.shadowDistance = 1200f;
                urpAsset.shadowCascadeCount = 3;
                AssetDatabase.CreateAsset(urpAsset, urpPath);
            }

            GraphicsSettings.defaultRenderPipeline = urpAsset;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urpAsset;
            }
            QualitySettings.SetQualityLevel(Mathf.Min(2, QualitySettings.names.Length - 1), true);
        }

        private static void GenerateScriptableObjectConfigs()
        {
            foreach (var spec in HistoricalDatabase.GetAllShips())
            {
                string path = $"Assets/ScriptableObjects/Ship_{spec.shipId}.asset";
                var so = AssetDatabase.LoadAssetAtPath<ShipDefinitionSO>(path);
                if (so == null)
                {
                    so = ScriptableObject.CreateInstance<ShipDefinitionSO>();
                    AssetDatabase.CreateAsset(so, path);
                }
                so.spec = spec;
                if (MonoScript.FromScriptableObject(so) == null) throw new Exception("Ship definition has no serializable script asset: " + path);
                EditorUtility.SetDirty(so);
            }

            foreach (var scSpec in BattleScenarioCatalog.GetAllScenarios())
            {
                string scenPath = $"Assets/ScriptableObjects/Scenario_{scSpec.scenarioId}.asset";
                var scen = AssetDatabase.LoadAssetAtPath<ScenarioConfigSO>(scenPath);
                if (scen == null)
                {
                    scen = ScriptableObject.CreateInstance<ScenarioConfigSO>();
                    AssetDatabase.CreateAsset(scen, scenPath);
                }
                scen.scenarioNameCN = $"{scSpec.titleCN} ({scSpec.dateStr})";
                scen.maxRounds = scSpec.maxRounds;
                scen.defaultRandomSeed = scSpec.defaultSeed;
                EditorUtility.SetDirty(scen);
            }
        }

        private static Material CreateOceanMaterial()
        {
            string path = "Assets/Materials/NorthAtlanticOcean.mat";
            var shader = Shader.Find("SteelSeas/NorthAtlanticOcean");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetTexture("_NormalMapA", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Ocean/OceanWave_Normal_1.png"));
            mat.SetTexture("_NormalMapB", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Ocean/OceanWave_Normal_2.png"));
            mat.SetTexture("_FoamTex", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Ocean/OceanFoam.png"));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateParticleMaterial(string matPath, string texPath, bool additive)
        {
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = sh;
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateLitMaterial(string matPath, Color baseCol, Texture2D albedo, Texture2D normal, Texture2D metalSmooth, float metallic, float smoothness, Vector2 tiling)
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = sh;
            }

            mat.SetColor("_BaseColor", baseCol);
            if (albedo != null) mat.SetTexture("_BaseMap", albedo);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (metalSmooth != null)
            {
                mat.SetTexture("_MetallicGlossMap", metalSmooth);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetTextureScale("_BaseMap", tiling);
            mat.SetTextureScale("_BumpMap", tiling);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildShipPrefab(ShipSpec spec)
        {
            string id = spec.shipId;
            string modelId = string.IsNullOrEmpty(spec.modelShipId) ? id : spec.modelShipId;
            string texId = string.IsNullOrEmpty(spec.textureShipId) ? id : spec.textureShipId;
            string fbxPath = $"Assets/Models/Ships/{modelId}.fbx";
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null)
            {
                Debug.LogError($"[SteelSeas] Missing FBX model at {fbxPath}!");
                return null;
            }

            var hullAlb = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/Ships/{texId}/{texId}_Hull_Albedo.png");
            var hullNrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/Ships/{texId}/{texId}_Hull_Normal.png");
            var hullMs = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/Ships/{texId}/{texId}_Hull_MetallicSmoothness.png");

            var deckAlb = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Ships/Shared/TeakDeck_Albedo.png");
            var deckNrm = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Ships/Shared/TeakDeck_Normal.png");
            var steelAlb = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Ships/Shared/ArmorSteel_Albedo.png");
            var steelNrm = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Ships/Shared/ArmorSteel_Normal.png");

            Color superTint = spec.faction switch
            {
                Faction.German => new Color(0.76f, 0.79f, 0.82f),
                Faction.Italian => new Color(0.82f, 0.84f, 0.86f),
                Faction.American => new Color(0.64f, 0.70f, 0.77f),
                Faction.French => new Color(0.68f, 0.73f, 0.79f),
                _ => id == "Hood" ? new Color(0.54f, 0.58f, 0.62f) : new Color(0.66f, 0.70f, 0.74f)
            };
            Color turretTint = superTint * 0.82f;

            var matHull = CreateLitMaterial($"Assets/Materials/Ships/{id}_Hull.mat", Color.white, hullAlb, hullNrm, hullMs, 0.35f, 0.42f, Vector2.one);
            var matDeck = CreateLitMaterial($"Assets/Materials/Ships/{id}_Deck.mat", Color.white, deckAlb, deckNrm, null, 0.04f, 0.25f, new Vector2(2f, 1f));
            var matSuper = CreateLitMaterial($"Assets/Materials/Ships/{id}_Super.mat", superTint, steelAlb, steelNrm, null, 0.28f, 0.38f, new Vector2(4f, 4f));
            var matTurret = CreateLitMaterial($"Assets/Materials/Ships/{id}_Turret.mat", turretTint, steelAlb, steelNrm, null, 0.40f, 0.46f, new Vector2(2f, 2f));
            var matMetal = CreateLitMaterial($"Assets/Materials/Ships/{id}_Metal.mat", new Color(0.28f, 0.31f, 0.35f), steelAlb, steelNrm, null, 0.62f, 0.52f, Vector2.one);
            var matDark = CreateLitMaterial($"Assets/Materials/Ships/{id}_Dark.mat", new Color(0.09f, 0.10f, 0.12f), null, null, null, 0.22f, 0.30f, Vector2.one);
            var matCanvas = CreateLitMaterial($"Assets/Materials/Ships/{id}_Canvas.mat", new Color(0.86f, 0.84f, 0.78f), null, null, null, 0.02f, 0.18f, Vector2.one);

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            inst.name = id + "_ModelPrefab";
            foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = mr.gameObject.name;
                if (n == "Hull") mr.sharedMaterial = matHull;
                else if (n == "Deck") mr.sharedMaterial = matDeck;
                else if (n == "Superstructure") mr.sharedMaterial = matSuper;
                else if (n == "DarkAccents" || n.StartsWith("Muzzles_")) mr.sharedMaterial = matDark;
                else if (n == "BoatsAndCanvas" || n.StartsWith("BlastBags_")) mr.sharedMaterial = matCanvas;
                else if (n.StartsWith("Turret_") || n == "Barbettes") mr.sharedMaterial = matTurret;
                else mr.sharedMaterial = matMetal;
            }

            string prefabPath = $"Assets/Prefabs/Ships/{id}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, prefabPath);
            UnityEngine.Object.DestroyImmediate(inst);
            return prefab;
        }

        private static NavalAudioManager CreateAudioManagerInScene()
        {
            var go = new GameObject("NavalAudioManager");
            var am = go.AddComponent<NavalAudioManager>();

            am.BgmMainMenu = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BGM/BGM_MainMenu.wav");
            am.BgmBattleCalm = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BGM/BGM_BattleCalm.wav");
            am.BgmBattleIntense = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BGM/BGM_BattleIntense.wav");
            am.BgmVictory = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BGM/BGM_Victory.wav");
            am.BgmDefeat = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BGM/BGM_Defeat.wav");

            am.SfxCannon380 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Cannon_380mm.wav");
            am.SfxCannon356 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Cannon_356mm.wav");
            am.SfxCannon203 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Cannon_203mm.wav");
            am.SfxCannonDistant = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Cannon_Distant.wav");
            am.SfxTurretTraverse = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Turret_Traverse.wav");
            am.SfxShellFlyby = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Shell_Flyby.wav");
            am.SfxSplashHeavy = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Splash_Heavy.wav");
            am.SfxHitAP = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Hit_AP_Explosion.wav");
            am.SfxHitHE = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Hit_HE_Blast.wav");
            am.SfxHitRicochet = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Hit_Ricochet.wav");
            am.SfxAmbienceOcean = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Ambience_NorthAtlantic.wav");
            am.SfxAlarmDamage = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Alarm_Damage.wav");
            am.SfxUiClick = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/UI_Click.wav");
            am.SfxTurnBell = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/UI_TurnBell.wav");

            string[] voiceGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio/Voices" });
            var voices = new List<AudioClip>();
            foreach (var g in voiceGuids)
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(g));
                if (c != null) voices.Add(c);
            }
            am.VoiceClips = voices.ToArray();
            return am;
        }

        private static void CreateEventSystem()
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        private static void BuildMainMenuScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.10f, 0.14f);
            camGo.AddComponent<AudioListener>();

            CreateEventSystem();
            CreateAudioManagerInScene();

            var menuGo = new GameObject("MainMenuController");
            var ui = menuGo.AddComponent<MainMenuUI>();
            ui.KeyArtTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/UI/MenuKeyArt.jpg");
            ui.BattleSceneName = "DenmarkStraitBattle";

            EditorSceneManager.SaveScene(scene, MainMenuScenePath);
        }

        private static void BuildBattleScene(Dictionary<string, GameObject> prefabs, Material oceanMat, Material smokeMat, Material flashMat)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Chilly North Atlantic Dawn Directional Sun breaking low through overcast clouds
            var lightGo = new GameObject("NorthAtlanticSun");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.95f, 0.89f, 0.80f);
            light.intensity = 1.65f;
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(24f, 118f, 0f);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.54f, 0.61f, 0.67f);
            cam.nearClipPlane = 0.8f;
            cam.farClipPlane = 38000f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<NavalCameraRig>();

            CreateEventSystem();
            CreateAudioManagerInScene();

            var bootGo = new GameObject("BattleSceneBootstrapper");
            var boot = bootGo.AddComponent<BattleSceneBootstrapper>();
            var entries = new List<ShipPrefabEntry>();
            foreach (var kv in prefabs)
                entries.Add(new ShipPrefabEntry { shipId = kv.Key, prefab = kv.Value });
            boot.ShipPrefabs = entries.ToArray();
            boot.BismarckPrefab = prefabs["Bismarck"];
            boot.PrinzEugenPrefab = prefabs["PrinzEugen"];
            boot.HoodPrefab = prefabs["Hood"];
            boot.PrinceOfWalesPrefab = prefabs["PrinceOfWales"];
            boot.OceanMaterial = oceanMat;
            boot.SmokeParticleMat = smokeMat;
            boot.FlashParticleMat = flashMat;
            boot.BinocularReticleTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/UI/BinocularReticle.png");

            EditorSceneManager.SaveScene(scene, BattleScenePath);
        }
    }
}

