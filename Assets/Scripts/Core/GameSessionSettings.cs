using System;
using UnityEngine;
using SteelSeas.Data;

namespace SteelSeas.Core
{
    /// <summary>
    /// Reproducible Xorshift64 PRNG so battle dispersion & AI decisions can be replayed deterministically.
    /// </summary>
    public class DeterministicRng
    {
        private ulong _state;

        public DeterministicRng(int seed)
        {
            _state = (ulong)(uint)seed;
            if (_state == 0) _state = 19410524UL;
            NextUInt64();
        }

        public ulong NextUInt64()
        {
            ulong x = _state;
            x ^= x << 13;
            x ^= x >> 7;
            x ^= x << 17;
            _state = x;
            return x;
        }

        public float NextFloat01()
        {
            return (NextUInt64() & 0xFFFFFFUL) / (float)0x1000000UL;
        }

        public float Range(float min, float max)
        {
            return min + (max - min) * NextFloat01();
        }

        public float NextGaussian()
        {
            float u1 = Mathf.Max(1e-6f, NextFloat01());
            float u2 = NextFloat01();
            return Mathf.Sqrt(-2.0f * Mathf.Log(u1)) * Mathf.Cos(2.0f * Mathf.PI * u2);
        }
    }

    /// <summary>
    /// Cross-scene session settings, display fullscreen management (F11 / Alt+Enter), & audio/graphics preferences.
    /// </summary>
    public class GameSessionSettings : MonoBehaviour
    {
        public static GameSessionSettings Instance { get; private set; }

        public string SelectedScenarioId = BattleScenarioCatalog.DefaultScenarioId;
        public Faction PlayerFaction = Faction.German;
        public int RandomSeed = 19391213;

        // Command-line showcase screenshot mode
        public bool IsShowcaseShots = false;

        [Range(0f, 1f)] public float MusicVolume = 0.55f;
        [Range(0f, 1f)] public float SfxVolume = 0.85f;
        [Range(0f, 1f)] public float VoiceVolume = 0.90f;

        public bool CameraShakeEnabled = true;
        public bool ShellFollowCameraEnabled = true;
        public bool IsFullScreen = true;
        public int QualityTier = 2; // 0=Low, 1=Medium, 2=High

        // Command-line automated benchmark / screenshot verification mode
        public bool IsAutomatedBenchmark = false;

        private static Font _cachedChineseFont;

        public static Font GetChineseFont()
        {
            if (_cachedChineseFont != null) return _cachedChineseFont;
            _cachedChineseFont = Resources.Load<Font>("Fonts/NotoSansSC-Regular");
            if (_cachedChineseFont != null) return _cachedChineseFont;
            string[] candidates = { "Microsoft YaHei", "Microsoft YaHei UI", "SimHei", "SimSun", "Arial" };
            _cachedChineseFont = Font.CreateDynamicFontFromOSFont(candidates, 18);
            if (_cachedChineseFont == null)
                _cachedChineseFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return _cachedChineseFont;
        }

        public static GameSessionSettings EnsureInstance()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("GameSessionSettings");
            Instance = go.AddComponent<GameSessionSettings>();
            if (Application.isPlaying)
            {
                DontDestroyOnLoad(go);
                Instance.ParseCommandLineArgs();
                Instance.ApplyDisplayMode();
            }
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            ParseCommandLineArgs();
            if (Application.isMobilePlatform) { QualityTier = 0; Application.targetFrameRate = 60; Input.simulateMouseWithTouches = false; }
            ApplyQuality();
            ApplyDisplayMode();
        }

        private void Update()
        {
            // Global F11 hotkey to toggle Fullscreen / Windowed anywhere in Main Menu or Battle!
            if (Input.GetKeyDown(KeyCode.F11))
            {
                ToggleFullScreen();
            }
        }

        public void ToggleFullScreen()
        {
            IsFullScreen = !Screen.fullScreen;
            ApplyDisplayMode();
        }

        public void ApplyDisplayMode()
        {
            if (Application.isMobilePlatform)
            {
                Screen.orientation = ScreenOrientation.LandscapeLeft;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
                return;
            }
            if (IsAutomatedBenchmark)
            {
                IsFullScreen = false;
                Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
                return;
            }

            int sysW = Mathf.Max(1280, Display.main != null ? Display.main.systemWidth : Screen.currentResolution.width);
            int sysH = Mathf.Max(720, Display.main != null ? Display.main.systemHeight : Screen.currentResolution.height);

            if (IsFullScreen)
            {
                Screen.SetResolution(sysW, sysH, FullScreenMode.FullScreenWindow);
            }
            else
            {
                int winW = Mathf.Clamp(Mathf.RoundToInt(sysW * 0.84f), 1280, 1920);
                int winH = Mathf.Clamp(Mathf.RoundToInt(sysH * 0.84f), 720, 1080);
                Screen.SetResolution(winW, winH, FullScreenMode.Windowed);
            }
        }

        public void SelectScenario(string scenarioId, bool resetFactionToA = true)
        {
            var scen = BattleScenarioCatalog.GetById(scenarioId);
            SelectedScenarioId = scen.scenarioId;
            RandomSeed = scen.defaultSeed;
            if (resetFactionToA || (PlayerFaction != scen.factionA && PlayerFaction != scen.factionB))
                PlayerFaction = scen.factionA;
        }

        private void ParseCommandLineArgs()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-benchmark" || args[i] == "--benchmark")
                {
                    IsAutomatedBenchmark = true;
                    IsFullScreen = false;
                }
                else if (args[i] == "-showcase-shots")
                {
                    IsShowcaseShots = true;
                    IsFullScreen = false;
                }
                else if (args[i] == "-windowed")
                {
                    IsFullScreen = false;
                }
                else if (args[i] == "-fullscreen")
                {
                    IsFullScreen = true;
                }
                else if (args[i] == "-scenario" && i + 1 < args.Length)
                {
                    SelectScenario(args[i + 1], resetFactionToA: true);
                }
                else if (args[i] == "-faction" && i + 1 < args.Length)
                {
                    string f = args[i + 1];
                    if (f.Equals("British", StringComparison.OrdinalIgnoreCase) || f.Equals("UK", StringComparison.OrdinalIgnoreCase))
                        PlayerFaction = Faction.British;
                    else if (f.Equals("Italian", StringComparison.OrdinalIgnoreCase) || f.Equals("IT", StringComparison.OrdinalIgnoreCase))
                        PlayerFaction = Faction.Italian;
                    else if (f.Equals("American", StringComparison.OrdinalIgnoreCase) || f.Equals("US", StringComparison.OrdinalIgnoreCase))
                        PlayerFaction = Faction.American;
                    else if (f.Equals("French", StringComparison.OrdinalIgnoreCase) || f.Equals("FR", StringComparison.OrdinalIgnoreCase))
                        PlayerFaction = Faction.French;
                    else
                        PlayerFaction = Faction.German;
                }
                else if (args[i] == "-seed" && i + 1 < args.Length && int.TryParse(args[i + 1], out int s))
                    RandomSeed = s;
            }
        }

        public void ApplyQuality()
        {
            int maxIdx = Mathf.Max(0, QualitySettings.names.Length - 1);
            int target = Mathf.Clamp(QualityTier, 0, maxIdx);
            QualitySettings.SetQualityLevel(target, true);
        }
    }
}
