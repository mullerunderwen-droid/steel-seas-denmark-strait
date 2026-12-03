using System;
using System.Collections.Generic;
using UnityEngine;

namespace SteelSeas.Data
{
    [Serializable]
    public class ShipSpawnPlacement
    {
        public string shipId;
        public Vector3 position;
        public float headingDeg;
        public int initialThrottle = 3;
    }

    [Serializable]
    public class ScenarioAtmosphere
    {
        public Color skyFogColor;
        public float fogDensity;
        public Color sunColor;
        public float sunIntensity;
        public Vector3 sunEuler;
        public Color ambientSky;
        public Color ambientEquator;
        public Color ambientGround;
        public Color oceanDeepColor;
        public Color oceanShallowColor;
        public float oceanWaveAmp;
    }

    [Serializable]
    public class BattleScenarioSpec
    {
        public string scenarioId;
        public int stageIndex;
        public string titleCN;
        public string shortNameCN;
        public string titleEN;
        public string dateStr;
        public string theaterCN;
        public int difficultyStars; // 1..5
        public string difficultyLabelCN;
        public string briefingCN;
        public string openingLogCN;
        public int maxRounds = 30;
        public int defaultSeed = 19410524;

        public Faction factionA;
        public string factionAFleetTitleCN;
        public List<ShipSpawnPlacement> sideAShips = new List<ShipSpawnPlacement>();

        public Faction factionB;
        public string factionBFleetTitleCN;
        public List<ShipSpawnPlacement> sideBShips = new List<ShipSpawnPlacement>();

        // Difficulty parameters (Player & AI always obey manual spotting rules; difficulty tunes optical error & AI bracketing skill)
        public float playerOpticalErrorMult = 1.0f;
        public float aiOpticalErrorMult = 1.0f;
        public float aiRangeNoiseMult = 1.0f;
        public float aiBracketFactor = 0.72f;

        public ScenarioAtmosphere atmosphere;

        public List<ShipSpawnPlacement> GetPlacementsForFaction(Faction f)
        {
            return f == factionA ? sideAShips : sideBShips;
        }
    }

    /// <summary>
    /// Catalog of 5 independent WWII historical ship-vs-ship battles for Atlantic Fleet (v1.0.0),
    /// spanning 5 naval powers (Germany, Britain, Italy, USA, France) with progressive difficulty.
    /// </summary>
    public static class BattleScenarioCatalog
    {
        public const string DefaultScenarioId = "RiverPlate_1939";

        public static List<BattleScenarioSpec> GetAllScenarios()
        {
            return new List<BattleScenarioSpec>
            {
                CreateRiverPlate1939(),
                CreateCalabria1940(),
                CreateDenmarkStrait1941(),
                CreateCasablanca1942(),
                CreateNorthCape1943()
            };
        }

        public static BattleScenarioSpec GetById(string id)
        {
            var all = GetAllScenarios();
            if (!string.IsNullOrEmpty(id))
            {
                foreach (var s in all)
                    if (s.scenarioId.Equals(id, StringComparison.OrdinalIgnoreCase))
                        return s;
            }
            return all[0];
        }

        public static BattleScenarioSpec CreateRiverPlate1939()
        {
            return new BattleScenarioSpec
            {
                scenarioId = "RiverPlate_1939",
                stageIndex = 1,
                titleCN = "拉普拉塔河口海战",
                shortNameCN = "拉普拉塔河口",
                titleEN = "Battle of the River Plate",
                dateStr = "1939.12.13",
                theaterCN = "南大西洋 · 乌拉圭外海（晴朗晨光）",
                difficultyStars = 1,
                difficultyLabelCN = "★☆☆☆☆ 入门",
                briefingCN = "二战首场大型水面舰艇炮战！德国袖珍战列舰「格拉夫·斯佩号」携 6 门 283mm 重炮孤舰破交，遭遇英国重巡「埃克塞特号」与轻巡「阿贾克斯号」双面夹击。\n【难度特性】南大西洋能见度极佳，我方光学初测误差较小、敌方校射较慢，最适合熟悉手动开镜校射与走位！",
                openingLogCN = "1939年12月13日清晨，南大西洋拉普拉塔河口外海，破交舰格拉夫·斯佩号与皇家海军巡洋舰编队遭遇！",
                maxRounds = 28,
                defaultSeed = 19391213,
                factionA = Faction.German,
                factionAFleetTitleCN = "德国海军 · 南大西洋破交舰",
                sideAShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "GrafSpee", position = new Vector3(-2900f, 0f, 3400f), headingDeg = 195f, initialThrottle = 3 }
                },
                factionB = Faction.British,
                factionBFleetTitleCN = "英国皇家海军 · G 舰队巡洋编队",
                sideBShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Exeter", position = new Vector3(3100f, 0f, -3200f), headingDeg = 290f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Ajax", position = new Vector3(3850f, 0f, -2650f), headingDeg = 300f, initialThrottle = 3 }
                },
                playerOpticalErrorMult = 0.65f,
                aiOpticalErrorMult = 1.25f,
                aiRangeNoiseMult = 1.45f,
                aiBracketFactor = 0.52f,
                atmosphere = new ScenarioAtmosphere
                {
                    skyFogColor = new Color(0.66f, 0.78f, 0.88f, 1f),
                    fogDensity = 0.000009f,
                    sunColor = new Color(1.00f, 0.96f, 0.88f),
                    sunIntensity = 1.85f,
                    sunEuler = new Vector3(36f, 108f, 0f),
                    ambientSky = new Color(0.58f, 0.69f, 0.80f),
                    ambientEquator = new Color(0.42f, 0.50f, 0.58f),
                    ambientGround = new Color(0.18f, 0.25f, 0.32f),
                    oceanDeepColor = new Color(0.04f, 0.16f, 0.24f, 1f),
                    oceanShallowColor = new Color(0.12f, 0.30f, 0.38f, 1f),
                    oceanWaveAmp = 0.55f
                }
            };
        }

        public static BattleScenarioSpec CreateCalabria1940()
        {
            return new BattleScenarioSpec
            {
                scenarioId = "Calabria_1940",
                stageIndex = 2,
                titleCN = "卡拉布里亚海战",
                shortNameCN = "卡拉布里亚",
                titleEN = "Battle of Calabria (Punta Stilo)",
                dateStr = "1940.07.09",
                theaterCN = "地中海 · 爱奥尼亚海（碧海烈日）",
                difficultyStars = 2,
                difficultyLabelCN = "★★☆☆☆ 标准",
                briefingCN = "地中海主力舰首次正面交锋！英国传奇老舰「厌战号」与「格洛斯特号」迎战意大利皇家海军「朱利奥·凯撒号」（10 门高初速 320mm 主炮）及铁甲重巡「扎拉号」。\n【难度特性】地中海烈日视野通透，意军舰艇高速高初速、红白条纹舰艏辨识度极高，需善用摆角与精准跨射。",
                openingLogCN = "1940年7月9日午后，地中海卡拉布里亚外海，英国地中海舰队与意大利皇家海军主力爆发远程炮战！",
                maxRounds = 30,
                defaultSeed = 19400709,
                factionA = Faction.British,
                factionAFleetTitleCN = "英国皇家海军 · 地中海主力编队",
                sideAShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Warspite", position = new Vector3(-3600f, 0f, -4100f), headingDeg = 42f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Gloucester", position = new Vector3(-4300f, 0f, -3550f), headingDeg = 42f, initialThrottle = 3 }
                },
                factionB = Faction.Italian,
                factionBFleetTitleCN = "意大利皇家海军 · 第 1 战列分舰队",
                sideBShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "GiulioCesare", position = new Vector3(3900f, 0f, 4200f), headingDeg = 218f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Zara", position = new Vector3(3250f, 0f, 4750f), headingDeg = 218f, initialThrottle = 3 }
                },
                playerOpticalErrorMult = 0.85f,
                aiOpticalErrorMult = 1.10f,
                aiRangeNoiseMult = 1.15f,
                aiBracketFactor = 0.65f,
                atmosphere = new ScenarioAtmosphere
                {
                    skyFogColor = new Color(0.62f, 0.78f, 0.94f, 1f),
                    fogDensity = 0.000008f,
                    sunColor = new Color(1.00f, 0.97f, 0.90f),
                    sunIntensity = 2.00f,
                    sunEuler = new Vector3(52f, 138f, 0f),
                    ambientSky = new Color(0.56f, 0.70f, 0.86f),
                    ambientEquator = new Color(0.40f, 0.52f, 0.64f),
                    ambientGround = new Color(0.16f, 0.24f, 0.36f),
                    oceanDeepColor = new Color(0.03f, 0.14f, 0.30f, 1f),
                    oceanShallowColor = new Color(0.08f, 0.28f, 0.44f, 1f),
                    oceanWaveAmp = 0.48f
                }
            };
        }

        public static BattleScenarioSpec CreateDenmarkStrait1941()
        {
            return new BattleScenarioSpec
            {
                scenarioId = "DenmarkStrait_1941",
                stageIndex = 3,
                titleCN = "丹麦海峡海战",
                shortNameCN = "丹麦海峡",
                titleEN = "Battle of the Denmark Strait",
                dateStr = "1941.05.24",
                theaterCN = "北大西洋 · 冰岛与格陵兰之间（寒海晨雾）",
                difficultyStars = 3,
                difficultyLabelCN = "★★★☆☆ 经典",
                briefingCN = "大西洋最著名的巨舰对决！德军「俾斯麦号」与「欧根亲王号」试图突破丹麦海峡，皇家海军「胡德号」与「威尔士亲王号」高速拦截。\n【难度特性】标准硬核基准，胡德号 76mm 薄甲板面临远距大落角穿甲殉爆风险，双方火力与装甲博弈极度激烈。",
                openingLogCN = "1941年5月24日清晨，丹麦海峡寒雾弥漫，莱茵演习编队与皇家海军截击舰队爆发世纪海战！",
                maxRounds = 30,
                defaultSeed = 19410524,
                factionA = Faction.German,
                factionAFleetTitleCN = "德国海军 · 莱茵演习特遣编队",
                sideAShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Bismarck", position = new Vector3(-3350f, 0f, 4050f), headingDeg = 205f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "PrinzEugen", position = new Vector3(-3680f, 0f, 3380f), headingDeg = 205f, initialThrottle = 3 }
                },
                factionB = Faction.British,
                factionBFleetTitleCN = "英国皇家海军 · 本土舰队截击编队",
                sideBShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Hood", position = new Vector3(3750f, 0f, -3850f), headingDeg = 282f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "PrinceOfWales", position = new Vector3(4450f, 0f, -4180f), headingDeg = 282f, initialThrottle = 3 }
                },
                playerOpticalErrorMult = 1.00f,
                aiOpticalErrorMult = 1.00f,
                aiRangeNoiseMult = 1.00f,
                aiBracketFactor = 0.72f,
                atmosphere = new ScenarioAtmosphere
                {
                    skyFogColor = new Color(0.56f, 0.63f, 0.70f, 1f),
                    fogDensity = 0.000015f,
                    sunColor = new Color(0.95f, 0.89f, 0.80f),
                    sunIntensity = 1.65f,
                    sunEuler = new Vector3(24f, 118f, 0f),
                    ambientSky = new Color(0.50f, 0.58f, 0.66f),
                    ambientEquator = new Color(0.36f, 0.42f, 0.48f),
                    ambientGround = new Color(0.16f, 0.21f, 0.26f),
                    oceanDeepColor = new Color(0.04f, 0.11f, 0.16f, 1f),
                    oceanShallowColor = new Color(0.10f, 0.22f, 0.28f, 1f),
                    oceanWaveAmp = 0.72f
                }
            };
        }

        public static BattleScenarioSpec CreateCasablanca1942()
        {
            return new BattleScenarioSpec
            {
                scenarioId = "Casablanca_1942",
                stageIndex = 4,
                titleCN = "卡萨布兰卡海战",
                shortNameCN = "卡萨布兰卡",
                titleEN = "Naval Battle of Casablanca",
                dateStr = "1942.11.08",
                theaterCN = "中大西洋 · 摩洛哥外海（金色晨曦）",
                difficultyStars = 4,
                difficultyLabelCN = "★★★★☆ 困难",
                briefingCN = "火炬行动跨洋重炮对决！美国海军新锐战列舰「马萨诸塞号」（9 门 406mm 超重型穿甲弹）与重巡「塔斯卡卢萨号」，激战法国海军全主炮前置高速战列舰「让·巴尔号」（8 门前置 380mm 四联炮塔）与轻巡「普里莫盖号」。\n【难度特性】开战距离更远、敌方老练火控修正迅猛，美军 406mm 巨炮穿深恐怖，法军全前置四联装舰艏摆角极难啃动！",
                openingLogCN = "1942年11月8日晨曦，摩洛哥卡萨布兰卡外海，美国海军特遣舰队与法国海军主力爆发 406mm 与 380mm 重炮对决！",
                maxRounds = 30,
                defaultSeed = 19421108,
                factionA = Faction.American,
                factionAFleetTitleCN = "美国海军 · TF34.1 掩护舰队",
                sideAShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Massachusetts", position = new Vector3(-4500f, 0f, 4200f), headingDeg = 145f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Tuscaloosa", position = new Vector3(-5150f, 0f, 3650f), headingDeg = 145f, initialThrottle = 3 }
                },
                factionB = Faction.French,
                factionBFleetTitleCN = "法国海军 · 卡萨布兰卡防御舰队",
                sideBShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "JeanBart", position = new Vector3(4300f, 0f, -4400f), headingDeg = 328f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Primauguet", position = new Vector3(3650f, 0f, -4850f), headingDeg = 335f, initialThrottle = 3 }
                },
                playerOpticalErrorMult = 1.10f,
                aiOpticalErrorMult = 0.85f,
                aiRangeNoiseMult = 0.72f,
                aiBracketFactor = 0.82f,
                atmosphere = new ScenarioAtmosphere
                {
                    skyFogColor = new Color(0.76f, 0.68f, 0.58f, 1f),
                    fogDensity = 0.000013f,
                    sunColor = new Color(1.00f, 0.84f, 0.62f),
                    sunIntensity = 1.78f,
                    sunEuler = new Vector3(17f, 96f, 0f),
                    ambientSky = new Color(0.62f, 0.58f, 0.56f),
                    ambientEquator = new Color(0.46f, 0.42f, 0.39f),
                    ambientGround = new Color(0.18f, 0.20f, 0.24f),
                    oceanDeepColor = new Color(0.05f, 0.13f, 0.22f, 1f),
                    oceanShallowColor = new Color(0.14f, 0.26f, 0.34f, 1f),
                    oceanWaveAmp = 0.68f
                }
            };
        }

        public static BattleScenarioSpec CreateNorthCape1943()
        {
            return new BattleScenarioSpec
            {
                scenarioId = "NorthCape_1943",
                stageIndex = 5,
                titleCN = "北角海战",
                shortNameCN = "北角",
                titleEN = "Battle of the North Cape",
                dateStr = "1943.12.26",
                theaterCN = "北冰洋 · 挪威北角外海（极夜寒潮微光）",
                difficultyStars = 5,
                difficultyLabelCN = "★★★★★ 炼狱",
                briefingCN = "大西洋战区最后的战列舰大炮对决！德国高速战列舰「沙恩霍斯特号」（350mm 铁甲与 17 秒速射三联 283mm 主炮）携「Z-29 驱逐舰」，在北极极夜风雪中迎战皇家海军「约克公爵号」与十二门速射炮巡洋舰「贝尔法斯特号」。\n【难度特性】极夜大风浪视野受限、我方初测误差加大，敌军配备 1943 雷达王牌火控，每轮规避与摆角都决定生死！",
                openingLogCN = "1943年12月26日北极极夜，照明弹划破风雪，沙恩霍斯特号与约克公爵号在北角外海展开惨烈死斗！",
                maxRounds = 32,
                defaultSeed = 19431226,
                factionA = Faction.German,
                factionAFleetTitleCN = "德国海军 · 东线作战群",
                sideAShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Scharnhorst", position = new Vector3(-3900f, 0f, 4300f), headingDeg = 165f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Z29", position = new Vector3(-3350f, 0f, 3750f), headingDeg = 165f, initialThrottle = 4 }
                },
                factionB = Faction.British,
                factionBFleetTitleCN = "英国皇家海军 · 第 2 掩护舰队",
                sideBShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "DukeOfYork", position = new Vector3(4100f, 0f, -4300f), headingDeg = 295f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Belfast", position = new Vector3(3450f, 0f, -3700f), headingDeg = 295f, initialThrottle = 3 }
                },
                playerOpticalErrorMult = 1.22f,
                aiOpticalErrorMult = 0.72f,
                aiRangeNoiseMult = 0.55f,
                aiBracketFactor = 0.88f,
                atmosphere = new ScenarioAtmosphere
                {
                    skyFogColor = new Color(0.24f, 0.32f, 0.44f, 1f),
                    fogDensity = 0.000022f,
                    sunColor = new Color(0.76f, 0.86f, 1.00f),
                    sunIntensity = 1.28f,
                    sunEuler = new Vector3(22f, 152f, 0f),
                    ambientSky = new Color(0.36f, 0.44f, 0.56f),
                    ambientEquator = new Color(0.26f, 0.33f, 0.42f),
                    ambientGround = new Color(0.10f, 0.15f, 0.22f),
                    oceanDeepColor = new Color(0.02f, 0.06f, 0.12f, 1f),
                    oceanShallowColor = new Color(0.06f, 0.14f, 0.22f, 1f),
                    oceanWaveAmp = 1.05f
                }
            };
        }
    }
}
