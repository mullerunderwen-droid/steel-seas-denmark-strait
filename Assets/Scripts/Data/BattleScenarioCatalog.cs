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
        public string battleScaleTagCN; // e.g. "1v3 非对称破交" / "4v5 九舰大会战"

        // Separate per-faction asymmetric difficulty ratings!
        public int factionADifficultyStars; // 1..5
        public string factionADifficultyLabelCN;
        public int factionBDifficultyStars; // 1..5
        public string factionBDifficultyLabelCN;

        // Legacy summary fields
        public int difficultyStars;
        public string difficultyLabelCN;

        public string briefingCN;
        public string openingLogCN;
        public int maxRounds = 32;
        public int defaultSeed = 19410524;

        public Faction factionA;
        public string factionAFleetTitleCN;
        public List<ShipSpawnPlacement> sideAShips = new List<ShipSpawnPlacement>();

        public Faction factionB;
        public string factionBFleetTitleCN;
        public List<ShipSpawnPlacement> sideBShips = new List<ShipSpawnPlacement>();

        public ScenarioAtmosphere atmosphere;

        public List<ShipSpawnPlacement> GetPlacementsForFaction(Faction f) => f == factionA ? sideAShips : sideBShips;
        public int GetDifficultyStars(Faction f) => f == factionA ? factionADifficultyStars : factionBDifficultyStars;
        public string GetDifficultyLabelCN(Faction f) => f == factionA ? factionADifficultyLabelCN : factionBDifficultyLabelCN;
    }

    /// <summary>
    /// Atlantic Fleet v1.1.0 Catalog: 5 historical large-fleet & asymmetric ship-vs-ship battles
    /// across 5 naval powers (35 named warships total), with independent per-faction difficulty ratings.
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
                titleCN = "拉普拉塔河口追击战",
                shortNameCN = "拉普拉塔河口",
                titleEN = "Battle of the River Plate",
                dateStr = "1939.12.13",
                theaterCN = "南大西洋 · 乌拉圭外海（晴朗晨光）",
                battleScaleTagCN = "1 vs 3 经典非对称破交",
                factionADifficultyStars = 3,
                factionADifficultyLabelCN = "★★★☆☆ 孤舰突围",
                factionBDifficultyStars = 1,
                factionBDifficultyLabelCN = "★☆☆☆☆ 三舰围猎",
                difficultyStars = 1,
                difficultyLabelCN = "德★3 / 英★1",
                briefingCN = "二战首场大型水面非对称破交战！德军「格拉夫·斯佩号」携 6 门 283mm 重炮、舰载侦察机与鱼雷孤舰突围，迎战英军重巡「埃克塞特号」与双轻巡「阿贾克斯号」「阿基里斯号」两路钳形夹击。\n【双边难度差异】英军 3 舰夹击且可施放烟幕与多向雷击（★1 入门）；德军孤舰迎战三面火力，需善用 283mm 射程优势与规避机动逐个击破（★3 硬核）！",
                openingLogCN = "1939年12月13日清晨，拉普拉塔河口外海，德军斯佩号孤舰遭遇皇家海军三艘巡洋舰两路夹击！",
                maxRounds = 30,
                defaultSeed = 19391213,
                factionA = Faction.German,
                factionAFleetTitleCN = "德国海军 · 南大西洋独舰破交群 (1舰)",
                sideAShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "GrafSpee", position = new Vector3(-2800f, 0f, 3400f), headingDeg = 195f, initialThrottle = 3 }
                },
                factionB = Faction.British,
                factionBFleetTitleCN = "英国皇家海军 · G 舰队三巡洋编队 (3舰)",
                sideBShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Exeter",   position = new Vector3(2900f, 0f, -3100f), headingDeg = 285f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Ajax",     position = new Vector3(3650f, 0f, -2100f), headingDeg = 305f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Achilles", position = new Vector3(4150f, 0f, -1450f), headingDeg = 305f, initialThrottle = 3 }
                },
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
                titleCN = "卡拉布里亚地中海大海战",
                shortNameCN = "卡拉布里亚",
                titleEN = "Battle of Calabria (Punta Stilo)",
                dateStr = "1940.07.09",
                theaterCN = "地中海 · 爱奥尼亚海（碧海烈日）",
                battleScaleTagCN = "4 vs 5 九舰主力大会战",
                factionADifficultyStars = 2,
                factionADifficultyLabelCN = "★★☆☆☆ 双战列稳推",
                factionBDifficultyStars = 3,
                factionBDifficultyLabelCN = "★★★☆☆ 机动雷炮协同",
                difficultyStars = 2,
                difficultyLabelCN = "英★2 / 意★3",
                briefingCN = "九舰同场！英军「厌战号」「马来亚号」双 381mm 战列舰携「格洛斯特号」与部族级驱逐舰「努比亚人号」，迎战意军「朱利奥·凯撒号」「加富尔伯爵号」双战列舰、「扎拉号」「波拉号」铁甲重巡与 38 节高速驱逐舰「西北风号」！\n【双边难度差异】英军 381mm 穿深与装甲占优（★2 标准）；意军数量占优且前锋雷击火力凶猛，但主力舰装甲偏薄需借烟幕与侦察机打机动战（★3 进阶）。",
                openingLogCN = "1940年7月9日午后，爱奥尼亚海碧波万顷，英意九艘战舰展开地中海首次大规模主力舰队决战！",
                maxRounds = 32,
                defaultSeed = 19400709,
                factionA = Faction.British,
                factionAFleetTitleCN = "英国皇家海军 · 地中海主力舰队 (4舰)",
                sideAShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Warspite",   position = new Vector3(-3600f, 0f, -4000f), headingDeg = 42f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Malaya",     position = new Vector3(-4350f, 0f, -4650f), headingDeg = 42f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Gloucester", position = new Vector3(-2850f, 0f, -3150f), headingDeg = 45f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Nubian",     position = new Vector3(-2100f, 0f, -2450f), headingDeg = 48f, initialThrottle = 4 }
                },
                factionB = Faction.Italian,
                factionBFleetTitleCN = "意大利皇家海军 · 第 1 舰队主力群 (5舰)",
                sideBShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "GiulioCesare",  position = new Vector3(3900f, 0f, 4100f), headingDeg = 218f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "ConteDiCavour", position = new Vector3(4650f, 0f, 4800f), headingDeg = 218f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Zara",          position = new Vector3(3050f, 0f, 3450f), headingDeg = 215f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Pola",          position = new Vector3(3700f, 0f, 2950f), headingDeg = 215f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Maestrale",     position = new Vector3(2250f, 0f, 2550f), headingDeg = 222f, initialThrottle = 4 }
                },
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
                titleCN = "丹麦海峡截击战",
                shortNameCN = "丹麦海峡",
                titleEN = "Battle of the Denmark Strait",
                dateStr = "1941.05.24",
                theaterCN = "北大西洋 · 冰岛与格陵兰之间（寒海晨雾）",
                battleScaleTagCN = "2 vs 4 非对称突防截击",
                factionADifficultyStars = 4,
                factionADifficultyLabelCN = "★★★★☆ 寡敌众突围",
                factionBDifficultyStars = 2,
                factionBDifficultyLabelCN = "★★☆☆☆ 四舰合围",
                difficultyStars = 3,
                difficultyLabelCN = "德★4 / 英★2",
                briefingCN = "还原丹麦海峡真实态势！德军「俾斯麦号」与「欧根亲王号」试图突破封锁，正面遭遇「胡德号」「威尔士亲王号」，侧翼还有长期雷达盯梢的郡级重巡「诺福克号」「萨福克号」包抄雷击！\n【双边难度差异】德军 2 舰迎战 4 舰（★4 困难），需弹射 Ar 196 侦察机速杀胡德并警惕侧翼巡洋舰鱼雷；英军 4 舰合围（★2 标准），但切记保护胡德号 76mm 薄甲板！",
                openingLogCN = "1941年5月24日清晨，丹麦海峡寒雾弥漫，诺福克与萨福克号引导胡德与威尔士亲王号对俾斯麦编队展开四舰合围！",
                maxRounds = 32,
                defaultSeed = 19410524,
                factionA = Faction.German,
                factionAFleetTitleCN = "德国海军 · 莱茵演习精锐编队 (2舰)",
                sideAShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Bismarck",   position = new Vector3(-3350f, 0f, 4050f), headingDeg = 205f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "PrinzEugen", position = new Vector3(-3680f, 0f, 3380f), headingDeg = 205f, initialThrottle = 3 }
                },
                factionB = Faction.British,
                factionBFleetTitleCN = "英国皇家海军 · 主力截击+雷达巡洋群 (4舰)",
                sideBShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Hood",          position = new Vector3(3750f, 0f, -3850f), headingDeg = 282f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "PrinceOfWales", position = new Vector3(4450f, 0f, -4180f), headingDeg = 282f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Norfolk",       position = new Vector3(2600f, 0f, -2100f), headingDeg = 265f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Suffolk",       position = new Vector3(3250f, 0f, -1550f), headingDeg = 265f, initialThrottle = 3 }
                },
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
                titleCN = "卡萨布兰卡大海战",
                shortNameCN = "卡萨布兰卡",
                titleEN = "Naval Battle of Casablanca",
                dateStr = "1942.11.08",
                theaterCN = "中大西洋 · 摩洛哥外海（金色晨曦）",
                battleScaleTagCN = "4 vs 5 九舰重炮与超级驱逐雷击战",
                factionADifficultyStars = 2,
                factionADifficultyLabelCN = "★★☆☆☆ 巨炮舰队",
                factionBDifficultyStars = 5,
                factionBDifficultyLabelCN = "★★★★★ 绝境雷击反击",
                difficultyStars = 4,
                difficultyLabelCN = "美★2 / 法★5",
                briefingCN = "火炬行动九舰生死搏杀！美军 406mm「马萨诸塞号」携「塔斯卡卢萨号」「威奇塔号」双重巡与驱逐舰「威尔克斯号」，迎战法军全前置四联装「让·巴尔号」、轻巡「普里莫盖号」以及三艘 40 节四烟囱超级驱逐舰「米兰」「信天翁」「布洛涅人」！\n【双边难度差异】美军重炮与侦察机压倒性优势（★2 标准）；法军吨位悬殊（★5 炼狱），唯一胜机是利用 40 节高速机动、烟幕掩护与 550mm 重雷狼群突袭美军战列舰！",
                openingLogCN = "1942年11月8日晨曦，卡萨布兰卡外海，法军三艘 40 节超级驱逐舰冒着 406mm 炮火向美军特遣舰队发起决死雷击冲锋！",
                maxRounds = 32,
                defaultSeed = 19421108,
                factionA = Faction.American,
                factionAFleetTitleCN = "美国海军 · TF34.1 重炮掩护群 (4舰)",
                sideAShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Massachusetts", position = new Vector3(-4300f, 0f, 4100f), headingDeg = 145f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Tuscaloosa",    position = new Vector3(-5000f, 0f, 3550f), headingDeg = 145f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Wichita",       position = new Vector3(-3650f, 0f, 4650f), headingDeg = 145f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Wilkes",        position = new Vector3(-2850f, 0f, 3150f), headingDeg = 140f, initialThrottle = 4 }
                },
                factionB = Faction.French,
                factionBFleetTitleCN = "法国海军 · 卡萨布兰卡反击雷击群 (5舰)",
                sideBShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "JeanBart",   position = new Vector3(4100f, 0f, -4200f), headingDeg = 328f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Primauguet", position = new Vector3(3350f, 0f, -3550f), headingDeg = 325f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Milan",      position = new Vector3(2450f, 0f, -2950f), headingDeg = 320f, initialThrottle = 4 },
                    new ShipSpawnPlacement { shipId = "Albatros",   position = new Vector3(2950f, 0f, -2300f), headingDeg = 318f, initialThrottle = 4 },
                    new ShipSpawnPlacement { shipId = "Boulonnais", position = new Vector3(1950f, 0f, -3450f), headingDeg = 324f, initialThrottle = 4 }
                },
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
                titleCN = "北角极夜围歼战",
                shortNameCN = "北角海战",
                titleEN = "Battle of the North Cape",
                dateStr = "1943.12.26",
                theaterCN = "北冰洋 · 挪威北角外海（极夜寒潮微光）",
                battleScaleTagCN = "3 vs 5 八舰极夜铁钳围歼",
                factionADifficultyStars = 5,
                factionADifficultyLabelCN = "★★★★★ 极夜绝境",
                factionBDifficultyStars = 2,
                factionBDifficultyLabelCN = "★★☆☆☆ 铁钳围歼",
                difficultyStars = 5,
                difficultyLabelCN = "德★5 / 英★2",
                briefingCN = "北极极夜终极围猎！德军「沙恩霍斯特号」携「Z-29」「Z-30」双纳尔维克重驱陷入皇家海军五舰天罗地网——主力「约克公爵号」、巡洋舰「贝尔法斯特号」「诺福克号」与 S 级雷击驱逐舰「索马雷兹号」「野人号」！\n【双边难度差异】德军 3 舰面对 5 舰铁钳合围与极夜雷达（★5 炼狱），必须高频变向规避鱼雷并掩护突围；英军 5 舰协同雷炮合击（★2 标准），体验经典驱逐舰近身雷击战列舰！",
                openingLogCN = "1943年12月26日北极极夜，皇家海军五舰铁钳合围沙恩霍斯特号，照明弹与鱼雷尾迹撕裂冰海！",
                maxRounds = 34,
                defaultSeed = 19431226,
                factionA = Faction.German,
                factionAFleetTitleCN = "德国海军 · 东线突围群 (3舰)",
                sideAShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "Scharnhorst", position = new Vector3(-3700f, 0f, 4100f), headingDeg = 165f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Z29",         position = new Vector3(-2950f, 0f, 3450f), headingDeg = 165f, initialThrottle = 4 },
                    new ShipSpawnPlacement { shipId = "Z30",         position = new Vector3(-4350f, 0f, 3550f), headingDeg = 165f, initialThrottle = 4 }
                },
                factionB = Faction.British,
                factionBFleetTitleCN = "英国皇家海军 · 极地铁钳合围群 (5舰)",
                sideBShips = new List<ShipSpawnPlacement>
                {
                    new ShipSpawnPlacement { shipId = "DukeOfYork", position = new Vector3(4000f, 0f, -4200f), headingDeg = 295f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Belfast",    position = new Vector3(3150f, 0f, -3450f), headingDeg = 292f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Norfolk",    position = new Vector3(4550f, 0f, -3350f), headingDeg = 295f, initialThrottle = 3 },
                    new ShipSpawnPlacement { shipId = "Saumarez",   position = new Vector3(2250f, 0f, -2650f), headingDeg = 305f, initialThrottle = 4 },
                    new ShipSpawnPlacement { shipId = "Savage",     position = new Vector3(2850f, 0f, -2100f), headingDeg = 305f, initialThrottle = 4 }
                },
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
