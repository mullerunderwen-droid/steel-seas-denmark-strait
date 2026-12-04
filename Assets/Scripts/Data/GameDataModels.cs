using System;
using System.Collections.Generic;
using UnityEngine;

namespace SteelSeas.Data
{
    public enum Faction
    {
        German = 0,   // 德国海军 (Kriegsmarine)
        British = 1,  // 英国皇家海军 (Royal Navy)
        Italian = 2,  // 意大利皇家海军 (Regia Marina)
        American = 3, // 美国海军 (US Navy)
        French = 4    // 法国海军 (Marine Nationale)
    }

    public enum AmmoType
    {
        AP = 0, // Armor-Piercing
        HE = 1  // High-Explosive
    }

    public enum SalvoMode
    {
        FullSalvo = 0, // All ready, in-arc turrets fire together
        HalfSalvo = 1  // Up to half of ready turrets (spotting / ranging salvo)
    }

    public enum TurnPhase
    {
        PlayerPlanning = 0,
        PlayerActionPlayback = 1,
        AIPlanning = 2,
        AIActionPlayback = 3,
        BattleEnded = 4,
        RealtimeCombat = 5
    }

    public enum TorpedoTubeState
    {
        Unarmed = 0,
        ArmedAiming = 1,
        Reloading = 2
    }

    public enum ModuleType
    {
        Hull = 0,
        Turret = 1,
        Propulsion = 2,
        Steering = 3,
        FireControl = 4,
        Magazine = 5,
        ForeTurrets = 6,
        AftTurrets = 7
    }

    public enum ShipCompartment
    {
        Bow = 0,               // 舰艏水密舱段 (~8%)
        ForeTurretMag = 1,     // 前主炮与前弹药库 (~18%)
        BridgeSuper = 2,       // 舰桥与上层火控 (~16%)
        Machinery = 3,         // 舯部轮机与锅炉舱 (~26%)
        AftTurretMag = 4,      // 后主炮与后弹药库 (~18%)
        SternSteering = 5,     // 舰艉与舵机舱段 (~8%)
        DamageControlRes = 6   // 机动损管与预备队 (~6%)
    }

    public enum ArmorZoneType
    {
        MainBelt = 0,          // 舯部主装甲带
        ExtremityBelt = 1,     // 首尾端水线装甲
        ArmoredDeck = 2,       // 水平装甲甲板
        TurretBarbette = 3,    // 炮塔正面/炮座装甲
        Superstructure = 4,    // 上层建筑与舰桥
        MagazineDeck = 5,      // 弹药库顶/侧防护
        SteeringGear = 6       // 舰艉舵机舱
    }

    public enum HitResultType
    {
        WaterSplash = 0,
        Overpenetration = 1,
        Penetration = 2,
        CitadelPenetration = 3,
        Ricochet = 4,
        Shatter = 5,
        HEExplosion = 6,
        MagazineDetonation = 7
    }

    public enum ModuleHealthState
    {
        Operational = 0,
        Damaged = 1,    // Temporary disable / reduced capability (repairable by DCP)
        Destroyed = 2   // Permanently lost (or jammed until DCP for steering)
    }

    [Serializable]
    public class TurretSpec
    {
        public string turretName;      // e.g. "Anton (A)", "Bruno (B)", "A 炮塔", "Y 炮塔"
        public string shortCode;       // e.g. "A", "B", "C", "D", "X", "Y"
        public int gunCount;           // 2 or 4
        public float yFracFromCenter;  // Positive = toward Bow (+Z in Unity)
        public float heightAboveWater; // Meters
        public float barrelLength;     // Meters
        public bool isAftFacing;       // Default rest angle 180 deg
        public float minArcDeg;        // Relative to ship forward (0 = bow, +90 = stbd, -90 = port, +-180 = stern)
        public float maxArcDeg;        // Valid firing sector (for aft turrets, dead zone is around 0 deg)
        public float deadZoneHalfDeg;  // Dead zone blocked by superstructure (bow or stern)
    }

    [Serializable]
    public class ShipSpec
    {
        public string shipId;          // Unique historical ship ID
        public string modelShipId;     // Optional shared sister-class FBX ID (defaults to shipId)
        public string textureShipId;   // Optional shared sister-class texture ID (defaults to shipId)
        public string displayNameCN;
        public string displayNameEN;
        public string shipClassCN;
        public Faction faction;

        // Dimensions (meters)
        public float lengthMeters;
        public float beamMeters;
        public float draftMeters;
        public float displacementTons;

        // Mobility
        public float maxSpeedKnots;          // 1 kn = 0.514444 m/s
        public float accelMetersPerSec2;
        public float maxTurnRateDegPerSec;   // Realistic capital ship / cruiser turning rate

        // Main Battery
        public float caliberMm;
        public float muzzleVelocityMps;
        public float maxRangeMeters;
        public float reloadSeconds;
        public float turretTraverseDegPerSec;
        public float baseDispersionMetersAt15km;
        public float apDamage;
        public float heDamage;
        public float heFireChance;           // 0..1 per HE hit
        public float apPenetrationAt15kmMm;  // Base armor pen at 15km

        // Crew & Modular Armor Survivability
        public int totalCrew;                // Historical May 1941 complement
        public float maxHullHp;              // Legacy structural scale reference
        public float beltArmorMm;            // Main midship vertical belt
        public float extremityBeltArmorMm;   // Bow & stern waterline plating
        public float deckArmorMm;            // Main horizontal armored deck
        public float citadelDeckArmorMm;     // Magazine / citadel deck protection
        public float turretArmorMm;          // Turret face armor
        public float barbetteArmorMm;        // Turret barbette armor
        public float superstructureArmorMm;  // Bridge / superstructure splinter armor
        public float magazineVulnerability;  // Historical susceptibility to plunging magazine detonation (e.g. Hood)
        public float reliabilityPenalty;     // e.g. Prince of Wales new quad turret minor jam risk on heavy hit

        public string historicalNoteCN;
        public List<TurretSpec> turrets = new List<TurretSpec>();

        // v1.1.0 Tactical Light-Ship & Fleet Support Equipment
        public int torpedoTubesPerBroadside; // 0 = none, 3..6 = broadside torpedo fan tubes
        public int maxTorpedoSalvos;         // Total broadside salvos carried
        public float torpedoRangeMeters;     // Effective torpedo run range (9500..11500m)
        public int reconPlaneCount;          // Catapult reconnaissance floatplanes (0..2)
        public int smokeScreenCharges;       // Chemical smoke screen charges (DD/CL = 2)
    }

    [Serializable]
    public class ShipBattleOrder
    {
        public int throttleStep = 3;      // 0=Stop, 1=1/4, 2=1/2, 3=3/4, 4=Full
        public float targetHeadingDeg;    // Desired compass heading (0=+Z North, 90=+X East)
        public string targetShipId;
        public AmmoType ammoType = AmmoType.AP;
        public SalvoMode salvoMode = SalvoMode.FullSalvo;
        public bool fireAuthorized;

        // Manual Fire-Control Calibration (Player & AI share identical rules!)
        public float rangeOffsetMeters;     // Manual range correction (-3000..+3000m)
        public float aimBearingOffsetDeg;   // Manual horizontal bearing lead offset (-12..+12 deg) relative to current target LOS
        public float leadOffsetMeters;      // Derived lateral equivalent (meters) for HUD/legacy reference
        public bool aimInitialized;

        public bool activateDamageControl;

        // v1.1.0 Torpedoes, Catapult Recon Plane & Smoke Screen Orders
        public bool launchTorpedoAuthorized;
        public float torpedoAimBearingDeg;
        public bool launchReconAuthorized;
        public bool deploySmokeAuthorized;
        public bool manuallyAimedOrFiredThisTurn;
        public bool manuallySteeredThisTurn;
        public float manualHelmHoldTimer;
    }

    [Serializable]
    public class SalvoFeedback
    {
        public int roundNumber;
        public string shooterName;
        public string targetName;
        public int shellsFired;
        public int hits;
        public int citadels;
        public int ricochets;
        public int totalCrewCasualties;
        public float avgRangeErrorMeters;    // Negative = short (近弹), Positive = over (远弹)
        public float avgLateralErrorMeters;  // Positive = right of LOS (顺时针偏右), Negative = left of LOS (逆时针偏左)
        public float avgAlongCourseErrorMeters; // Positive = ahead of target bow (偏前/提前量过大), Negative = behind stern (偏后/提前量不足)
        public float avgBearingErrorDeg;     // Angular error relative to target center (deg)
        public bool isStraddle;              // Shells landed both short and over, or direct hit
        public string summaryCN;
        public string spottingAdviceCN;      // Realistic spotter qualitative report (no exact-meter cheat)
    }

    public static class HistoricalDatabase
    {
        public const float KnotsToMps = 0.514444f;

        public static string GetFactionNameCN(Faction f) => f switch
        {
            Faction.German => "德国海军",
            Faction.British => "英国皇家海军",
            Faction.Italian => "意大利皇家海军",
            Faction.American => "美国海军",
            Faction.French => "法国海军",
            _ => "未知舰队"
        };

        public static string GetFactionNameEN(Faction f) => f switch
        {
            Faction.German => "Kriegsmarine",
            Faction.British => "Royal Navy",
            Faction.Italian => "Regia Marina",
            Faction.American => "US Navy",
            Faction.French => "Marine Nationale",
            _ => "Fleet"
        };

        public static string GetFactionShortTagCN(Faction f) => f switch
        {
            Faction.German => "[德军]",
            Faction.British => "[英军]",
            Faction.Italian => "[意军]",
            Faction.American => "[美军]",
            Faction.French => "[法军]",
            _ => "[舰队]"
        };

        public static string GetFactionBridgeCallsignCN(Faction f) => f switch
        {
            Faction.German => "德军舰桥",
            Faction.British => "皇家海军舰桥",
            Faction.Italian => "意军舰桥",
            Faction.American => "美军舰桥",
            Faction.French => "法军舰桥",
            _ => "舰桥通联"
        };

        public static List<ShipSpec> GetAllDenmarkStraitShips()
        {
            return new List<ShipSpec>
            {
                CreateBismarck(),
                CreatePrinzEugen(),
                CreateHood(),
                CreatePrinceOfWales()
            };
        }

        public static List<ShipSpec> GetAllShips()
        {
            var list = new List<ShipSpec>
            {
                // Stage 3: Denmark Strait (1941)
                CreateBismarck(), CreatePrinzEugen(), CreateHood(), CreatePrinceOfWales(),
                CreateNorfolk(), CreateSuffolk(),
                // Stage 1: River Plate (1939)
                CreateGrafSpee(), CreateExeter(), CreateAjax(), CreateAchilles(),
                // Stage 2: Calabria (1940)
                CreateWarspite(), CreateMalaya(), CreateGloucester(), CreateNubian(),
                CreateGiulioCesare(), CreateConteDiCavour(), CreateZara(), CreatePola(), CreateMaestrale(),
                // Stage 4: Casablanca (1942)
                CreateMassachusetts(), CreateTuscaloosa(), CreateWichita(), CreateWilkes(),
                CreateJeanBart(), CreatePrimauguet(), CreateMilan(), CreateAlbatros(), CreateBoulonnais(),
                // Stage 5: North Cape (1943)
                CreateScharnhorst(), CreateZ29(), CreateZ30(),
                CreateDukeOfYork(), CreateBelfast(), CreateSaumarez(), CreateSavage()
            };
            foreach (var s in list) ApplyTacticalEquipment(s);
            return list;
        }

        private static void ApplyTacticalEquipment(ShipSpec s)
        {
            if (s.shipClassCN == "驱逐舰")
            {
                s.maxTurnRateDegPerSec = Mathf.Max(s.maxTurnRateDegPerSec, 6.2f);
                s.accelMetersPerSec2 = Mathf.Max(s.accelMetersPerSec2, 1.30f);
                s.smokeScreenCharges = 2;
                s.maxTorpedoSalvos = 2;
                s.torpedoRangeMeters = s.faction == Faction.French ? 11000f : 10200f;
                if (s.torpedoTubesPerBroadside <= 0)
                    s.torpedoTubesPerBroadside = s.faction == Faction.American ? 5 : (s.faction == Faction.French || s.faction == Faction.Italian ? 6 : 4);
            }
            else if (s.shipClassCN == "轻巡洋舰")
            {
                s.maxTurnRateDegPerSec = Mathf.Max(s.maxTurnRateDegPerSec, 4.4f);
                s.accelMetersPerSec2 = Mathf.Max(s.accelMetersPerSec2, 0.88f);
                s.smokeScreenCharges = 2;
                s.maxTorpedoSalvos = 1;
                s.torpedoRangeMeters = 10000f;
                if (s.torpedoTubesPerBroadside <= 0)
                    s.torpedoTubesPerBroadside = s.faction == Faction.French ? 6 : (s.shipId == "Gloucester" || s.shipId == "Belfast" ? 3 : 4);
                if (s.reconPlaneCount <= 0) s.reconPlaneCount = 1;
            }
            else if (s.shipClassCN == "重巡洋舰")
            {
                s.maxTurnRateDegPerSec = Mathf.Max(s.maxTurnRateDegPerSec, 3.85f);
                s.accelMetersPerSec2 = Mathf.Max(s.accelMetersPerSec2, 0.78f);
                if (s.reconPlaneCount <= 0) s.reconPlaneCount = (s.faction == Faction.American || s.shipId == "PrinzEugen") ? 2 : 1;
                if (s.shipId == "PrinzEugen") { s.torpedoTubesPerBroadside = 6; s.maxTorpedoSalvos = 1; s.torpedoRangeMeters = 10500f; }
                else if (s.shipId == "Exeter") { s.torpedoTubesPerBroadside = 3; s.maxTorpedoSalvos = 1; s.torpedoRangeMeters = 10000f; }
                else if (s.shipId == "Norfolk" || s.shipId == "Suffolk") { s.torpedoTubesPerBroadside = 4; s.maxTorpedoSalvos = 1; s.torpedoRangeMeters = 10000f; }
            }
            else if (s.shipClassCN == "袖珍战列舰")
            {
                s.torpedoTubesPerBroadside = 4; s.maxTorpedoSalvos = 1; s.torpedoRangeMeters = 10500f;
                s.reconPlaneCount = 1;
            }
            else
            {
                // Battleships / Battlecruisers with historical catapults or torpedo tubes
                if (s.shipId == "Bismarck" || s.shipId == "Warspite" || s.shipId == "Massachusetts") s.reconPlaneCount = 2;
                else if (s.shipId == "PrinceOfWales" || s.shipId == "Malaya" || s.shipId == "JeanBart" || s.shipId == "Scharnhorst") s.reconPlaneCount = 1;
                if (s.shipId == "Scharnhorst") { s.torpedoTubesPerBroadside = 3; s.maxTorpedoSalvos = 1; s.torpedoRangeMeters = 10200f; }
            }
        }

        public static ShipSpec GetById(string id)
        {
            foreach (var s in GetAllShips())
                if (s.shipId == id) return s;
            return CreateBismarck();
        }

        public static ShipSpec CreateBismarck()
        {
            return new ShipSpec
            {
                shipId = "Bismarck",
                displayNameCN = "俾斯麦号 (Bismarck)",
                displayNameEN = "KMS Bismarck",
                shipClassCN = "战列舰",
                faction = Faction.German,
                lengthMeters = 251.0f,
                beamMeters = 36.0f,
                draftMeters = 9.3f,
                displacementTons = 50300f,
                maxSpeedKnots = 30.0f,
                accelMetersPerSec2 = 0.46f,
                maxTurnRateDegPerSec = 2.40f,
                caliberMm = 380f,
                muzzleVelocityMps = 820f,
                maxRangeMeters = 26000f,
                reloadSeconds = 26.0f,
                turretTraverseDegPerSec = 5.0f,
                baseDispersionMetersAt15km = 135f,
                apDamage = 1450f,
                heDamage = 720f,
                heFireChance = 0.16f,
                apPenetrationAt15kmMm = 475f,
                totalCrew = 2092,
                maxHullHp = 12500f,
                beltArmorMm = 320f,
                extremityBeltArmorMm = 60f,
                deckArmorMm = 120f,
                citadelDeckArmorMm = 130f, // Turtleback + armored deck
                turretArmorMm = 360f,
                barbetteArmorMm = 340f,
                superstructureArmorMm = 35f,
                magazineVulnerability = 0.08f,
                reliabilityPenalty = 0.0f,
                historicalNoteCN = "1941年5月莱茵演习涂装，编制乘员2092人。4座双联380mm主炮，320mm主装与穹甲防护极佳，但舰艉舵机舱仍为薄弱点。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="Anton (A)",  shortCode="A", gunCount=2, yFracFromCenter= 0.30f, heightAboveWater=8.0f,  barrelLength=16.5f, isAftFacing=false, deadZoneHalfDeg=38f },
                    new TurretSpec { turretName="Bruno (B)",  shortCode="B", gunCount=2, yFracFromCenter= 0.22f, heightAboveWater=11.6f, barrelLength=16.5f, isAftFacing=false, deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Caesar (C)", shortCode="C", gunCount=2, yFracFromCenter=-0.24f, heightAboveWater=11.2f, barrelLength=16.5f, isAftFacing=true,  deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="Dora (D)",   shortCode="D", gunCount=2, yFracFromCenter=-0.32f, heightAboveWater=7.9f,  barrelLength=16.5f, isAftFacing=true,  deadZoneHalfDeg=40f },
                }
            };
        }

        public static ShipSpec CreatePrinzEugen()
        {
            return new ShipSpec
            {
                shipId = "PrinzEugen",
                displayNameCN = "欧根亲王号 (Prinz Eugen)",
                displayNameEN = "KMS Prinz Eugen",
                shipClassCN = "重巡洋舰",
                faction = Faction.German,
                lengthMeters = 212.5f,
                beamMeters = 21.8f,
                draftMeters = 7.2f,
                displacementTons = 19050f,
                maxSpeedKnots = 32.0f,
                accelMetersPerSec2 = 0.68f,
                maxTurnRateDegPerSec = 3.45f,
                caliberMm = 203f,
                muzzleVelocityMps = 925f,
                maxRangeMeters = 22500f,
                reloadSeconds = 14.0f, // Fires every turn!
                turretTraverseDegPerSec = 7.5f,
                baseDispersionMetersAt15km = 112f,
                apDamage = 480f,
                heDamage = 390f,
                heFireChance = 0.22f,
                apPenetrationAt15kmMm = 185f,
                totalCrew = 1382,
                maxHullHp = 6400f,
                beltArmorMm = 80f,
                extremityBeltArmorMm = 40f,
                deckArmorMm = 50f,
                citadelDeckArmorMm = 50f,
                turretArmorMm = 105f,
                barbetteArmorMm = 80f,
                superstructureArmorMm = 20f,
                magazineVulnerability = 0.14f,
                reliabilityPenalty = 0.0f,
                historicalNoteCN = "希佩尔海军上将级重巡洋舰，编制乘员1382人。高速高射速，HE纵火杀伤上层乘员出众，但80mm装甲切忌硬抗战列舰主炮。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="Anton (A)",  shortCode="A", gunCount=2, yFracFromCenter= 0.31f, heightAboveWater=6.7f, barrelLength=11.2f, isAftFacing=false, deadZoneHalfDeg=35f },
                    new TurretSpec { turretName="Bruno (B)",  shortCode="B", gunCount=2, yFracFromCenter= 0.23f, heightAboveWater=9.6f, barrelLength=11.2f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="Caesar (C)", shortCode="C", gunCount=2, yFracFromCenter=-0.23f, heightAboveWater=9.4f, barrelLength=11.2f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Dora (D)",   shortCode="D", gunCount=2, yFracFromCenter=-0.31f, heightAboveWater=6.6f, barrelLength=11.2f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateHood()
        {
            return new ShipSpec
            {
                shipId = "Hood",
                displayNameCN = "胡德号 (HMS Hood)",
                displayNameEN = "HMS Hood",
                shipClassCN = "战列巡洋舰",
                faction = Faction.British,
                lengthMeters = 262.3f,
                beamMeters = 31.7f,
                draftMeters = 10.2f,
                displacementTons = 47430f,
                maxSpeedKnots = 31.0f,
                accelMetersPerSec2 = 0.50f,
                maxTurnRateDegPerSec = 2.50f,
                caliberMm = 381f,
                muzzleVelocityMps = 752f,
                maxRangeMeters = 25500f,
                reloadSeconds = 28.0f,
                turretTraverseDegPerSec = 4.6f,
                baseDispersionMetersAt15km = 148f,
                apDamage = 1480f,
                heDamage = 760f,
                heFireChance = 0.17f,
                apPenetrationAt15kmMm = 455f,
                totalCrew = 1418,
                maxHullHp = 11200f,
                beltArmorMm = 305f,
                extremityBeltArmorMm = 127f,
                deckArmorMm = 76f,        // Historically thin horizontal deck!
                citadelDeckArmorMm = 76f, // Rear magazine vulnerable to high-angle plunging AP
                turretArmorMm = 381f,
                barbetteArmorMm = 305f,
                superstructureArmorMm = 25f,
                magazineVulnerability = 0.34f, // Elevated detonation risk ONLY if magazine armor is actually penetrated!
                reliabilityPenalty = 0.0f,
                historicalNoteCN = "皇家海军骄傲，编制乘员1418人。31节高速配8门381mm重炮，但后部弹药库上方76mm水平甲板较薄，远距大落角穿甲弹有殉爆风险，建议迅速拉近距离！",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 炮塔", shortCode="A", gunCount=2, yFracFromCenter= 0.30f, heightAboveWater=7.8f,  barrelLength=15.8f, isAftFacing=false, deadZoneHalfDeg=36f },
                    new TurretSpec { turretName="B 炮塔", shortCode="B", gunCount=2, yFracFromCenter= 0.22f, heightAboveWater=11.2f, barrelLength=15.8f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="X 炮塔", shortCode="X", gunCount=2, yFracFromCenter=-0.24f, heightAboveWater=10.4f, barrelLength=15.8f, isAftFacing=true,  deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="Y 炮塔", shortCode="Y", gunCount=2, yFracFromCenter=-0.33f, heightAboveWater=7.0f,  barrelLength=15.8f, isAftFacing=true,  deadZoneHalfDeg=40f },
                }
            };
        }

        public static ShipSpec CreatePrinceOfWales()
        {
            return new ShipSpec
            {
                shipId = "PrinceOfWales",
                displayNameCN = "威尔士亲王号 (HMS Prince of Wales)",
                displayNameEN = "HMS Prince of Wales",
                shipClassCN = "战列舰",
                faction = Faction.British,
                lengthMeters = 227.1f,
                beamMeters = 31.4f,
                draftMeters = 9.9f,
                displacementTons = 43800f,
                maxSpeedKnots = 28.5f,
                accelMetersPerSec2 = 0.44f,
                maxTurnRateDegPerSec = 2.32f,
                caliberMm = 356f,
                muzzleVelocityMps = 757f,
                maxRangeMeters = 25000f,
                reloadSeconds = 30.0f,
                turretTraverseDegPerSec = 4.4f,
                baseDispersionMetersAt15km = 144f,
                apDamage = 1220f,
                heDamage = 650f,
                heFireChance = 0.15f,
                apPenetrationAt15kmMm = 430f,
                totalCrew = 1560,
                maxHullHp = 11800f,
                beltArmorMm = 373f,        // Thickest vertical belt in the battle!
                extremityBeltArmorMm = 114f,
                deckArmorMm = 149f,
                citadelDeckArmorMm = 152f, // Thickest magazine deck protection
                turretArmorMm = 324f,
                barbetteArmorMm = 324f,
                superstructureArmorMm = 38f,
                magazineVulnerability = 0.06f,
                reliabilityPenalty = 0.08f, // Brand new quad turrets slightly more prone to temporary jam on direct hit
                historicalNoteCN = "英王乔治五世级新锐战列舰，编制乘员1560人。373mm主装与152mm弹药库甲板全场最厚，10门356mm主炮投射量惊人。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 四联炮塔", shortCode="A", gunCount=4, yFracFromCenter= 0.30f, heightAboveWater=8.2f,  barrelLength=15.2f, isAftFacing=false, deadZoneHalfDeg=38f },
                    new TurretSpec { turretName="B 双联炮塔", shortCode="B", gunCount=2, yFracFromCenter= 0.21f, heightAboveWater=11.9f, barrelLength=15.2f, isAftFacing=false, deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Y 四联炮塔", shortCode="Y", gunCount=4, yFracFromCenter=-0.30f, heightAboveWater=8.2f,  barrelLength=15.2f, isAftFacing=true,  deadZoneHalfDeg=40f },
                }
            };
        }

        // ==================== Stage 1: River Plate (1939) ====================

        public static ShipSpec CreateGrafSpee()
        {
            return new ShipSpec
            {
                shipId = "GrafSpee",
                displayNameCN = "格拉夫·斯佩号 (Graf Spee)",
                displayNameEN = "KMS Admiral Graf Spee",
                shipClassCN = "袖珍战列舰",
                faction = Faction.German,
                lengthMeters = 186.0f, beamMeters = 21.6f, draftMeters = 7.3f, displacementTons = 16200f,
                maxSpeedKnots = 28.5f, accelMetersPerSec2 = 0.58f, maxTurnRateDegPerSec = 3.10f,
                caliberMm = 283f, muzzleVelocityMps = 910f, maxRangeMeters = 25000f, reloadSeconds = 20.0f,
                turretTraverseDegPerSec = 6.2f, baseDispersionMetersAt15km = 128f,
                apDamage = 920f, heDamage = 540f, heFireChance = 0.18f, apPenetrationAt15kmMm = 325f,
                totalCrew = 1150, maxHullHp = 8400f,
                beltArmorMm = 100f, extremityBeltArmorMm = 40f, deckArmorMm = 45f, citadelDeckArmorMm = 45f,
                turretArmorMm = 140f, barbetteArmorMm = 100f, superstructureArmorMm = 22f,
                magazineVulnerability = 0.12f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "德意志级装甲舰（袖珍战列舰），编制乘员1150人。前后两座三联283mm重炮射程与威力碾压巡洋舰，但仅100mm主装切忌被双巡洋舰近身围攻。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="Anton 三联", shortCode="A", gunCount=3, yFracFromCenter= 0.29f, heightAboveWater=6.8f, barrelLength=13.8f, isAftFacing=false, deadZoneHalfDeg=35f },
                    new TurretSpec { turretName="Bruno 三联", shortCode="B", gunCount=3, yFracFromCenter=-0.30f, heightAboveWater=6.6f, barrelLength=13.8f, isAftFacing=true,  deadZoneHalfDeg=36f },
                }
            };
        }

        public static ShipSpec CreateExeter()
        {
            return new ShipSpec
            {
                shipId = "Exeter",
                displayNameCN = "埃克塞特号 (HMS Exeter)",
                displayNameEN = "HMS Exeter",
                shipClassCN = "重巡洋舰",
                faction = Faction.British,
                lengthMeters = 175.3f, beamMeters = 17.7f, draftMeters = 6.2f, displacementTons = 10620f,
                maxSpeedKnots = 32.0f, accelMetersPerSec2 = 0.72f, maxTurnRateDegPerSec = 3.70f,
                caliberMm = 203f, muzzleVelocityMps = 855f, maxRangeMeters = 22000f, reloadSeconds = 15.0f,
                turretTraverseDegPerSec = 7.4f, baseDispersionMetersAt15km = 118f,
                apDamage = 460f, heDamage = 380f, heFireChance = 0.21f, apPenetrationAt15kmMm = 175f,
                totalCrew = 630, maxHullHp = 5200f,
                beltArmorMm = 76f, extremityBeltArmorMm = 32f, deckArmorMm = 38f, citadelDeckArmorMm = 51f,
                turretArmorMm = 51f, barbetteArmorMm = 38f, superstructureArmorMm = 18f,
                magazineVulnerability = 0.14f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "约克级重巡洋舰，编制乘员630人。6门203mm主炮（前二后一）机动灵巧，擅长与轻巡协同拉扯包抄。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 炮塔", shortCode="A", gunCount=2, yFracFromCenter= 0.30f, heightAboveWater=6.3f, barrelLength=10.6f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="B 炮塔", shortCode="B", gunCount=2, yFracFromCenter= 0.21f, heightAboveWater=9.0f, barrelLength=10.6f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="Y 炮塔", shortCode="Y", gunCount=2, yFracFromCenter=-0.29f, heightAboveWater=6.2f, barrelLength=10.6f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateAjax()
        {
            return new ShipSpec
            {
                shipId = "Ajax",
                displayNameCN = "阿贾克斯号 (HMS Ajax)",
                displayNameEN = "HMS Ajax",
                shipClassCN = "轻巡洋舰",
                faction = Faction.British,
                lengthMeters = 169.0f, beamMeters = 17.0f, draftMeters = 5.8f, displacementTons = 9740f,
                maxSpeedKnots = 32.5f, accelMetersPerSec2 = 0.78f, maxTurnRateDegPerSec = 4.00f,
                caliberMm = 152f, muzzleVelocityMps = 841f, maxRangeMeters = 19500f, reloadSeconds = 9.0f,
                turretTraverseDegPerSec = 9.0f, baseDispersionMetersAt15km = 106f,
                apDamage = 260f, heDamage = 250f, heFireChance = 0.20f, apPenetrationAt15kmMm = 118f,
                totalCrew = 550, maxHullHp = 4500f,
                beltArmorMm = 102f, extremityBeltArmorMm = 28f, deckArmorMm = 32f, citadelDeckArmorMm = 38f,
                turretArmorMm = 38f, barbetteArmorMm = 25f, superstructureArmorMm = 16f,
                magazineVulnerability = 0.13f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "利安德级轻巡洋舰，编制乘员550人。8门152mm 9秒极速射速，高爆弹纵火洗甲板压制力惊人。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 炮塔", shortCode="A", gunCount=2, yFracFromCenter= 0.31f, heightAboveWater=6.0f, barrelLength=8.8f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="B 炮塔", shortCode="B", gunCount=2, yFracFromCenter= 0.22f, heightAboveWater=8.5f, barrelLength=8.8f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="X 炮塔", shortCode="X", gunCount=2, yFracFromCenter=-0.23f, heightAboveWater=8.3f, barrelLength=8.8f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Y 炮塔", shortCode="Y", gunCount=2, yFracFromCenter=-0.32f, heightAboveWater=5.9f, barrelLength=8.8f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        // ==================== Stage 2: Calabria (1940) ====================

        public static ShipSpec CreateWarspite()
        {
            return new ShipSpec
            {
                shipId = "Warspite",
                displayNameCN = "厌战号 (HMS Warspite)",
                displayNameEN = "HMS Warspite",
                shipClassCN = "战列舰",
                faction = Faction.British,
                lengthMeters = 195.8f, beamMeters = 31.7f, draftMeters = 9.8f, displacementTons = 36450f,
                maxSpeedKnots = 24.0f, accelMetersPerSec2 = 0.42f, maxTurnRateDegPerSec = 2.65f,
                caliberMm = 381f, muzzleVelocityMps = 752f, maxRangeMeters = 26500f, reloadSeconds = 27.0f,
                turretTraverseDegPerSec = 4.8f, baseDispersionMetersAt15km = 122f,
                apDamage = 1480f, heDamage = 760f, heFireChance = 0.17f, apPenetrationAt15kmMm = 465f,
                totalCrew = 1280, maxHullHp = 10800f,
                beltArmorMm = 330f, extremityBeltArmorMm = 102f, deckArmorMm = 102f, citadelDeckArmorMm = 127f,
                turretArmorMm = 330f, barbetteArmorMm = 254f, superstructureArmorMm = 32f,
                magazineVulnerability = 0.08f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "伊丽莎白女王级传奇老舰，编制乘员1280人。航速虽慢但转向灵活、330mm厚甲耐打，8门381mm主炮拥有全场顶尖远距精度！",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 炮塔", shortCode="A", gunCount=2, yFracFromCenter= 0.29f, heightAboveWater=7.8f,  barrelLength=15.6f, isAftFacing=false, deadZoneHalfDeg=36f },
                    new TurretSpec { turretName="B 炮塔", shortCode="B", gunCount=2, yFracFromCenter= 0.20f, heightAboveWater=11.3f, barrelLength=15.6f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="X 炮塔", shortCode="X", gunCount=2, yFracFromCenter=-0.22f, heightAboveWater=10.9f, barrelLength=15.6f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Y 炮塔", shortCode="Y", gunCount=2, yFracFromCenter=-0.31f, heightAboveWater=7.7f,  barrelLength=15.6f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateGloucester()
        {
            return new ShipSpec
            {
                shipId = "Gloucester",
                displayNameCN = "格洛斯特号 (HMS Gloucester)",
                displayNameEN = "HMS Gloucester",
                shipClassCN = "轻巡洋舰",
                faction = Faction.British,
                lengthMeters = 180.3f, beamMeters = 19.0f, draftMeters = 6.3f, displacementTons = 11650f,
                maxSpeedKnots = 32.0f, accelMetersPerSec2 = 0.72f, maxTurnRateDegPerSec = 3.65f,
                caliberMm = 152f, muzzleVelocityMps = 841f, maxRangeMeters = 20500f, reloadSeconds = 10.0f,
                turretTraverseDegPerSec = 8.4f, baseDispersionMetersAt15km = 110f,
                apDamage = 265f, heDamage = 255f, heFireChance = 0.20f, apPenetrationAt15kmMm = 122f,
                totalCrew = 800, maxHullHp = 5400f,
                beltArmorMm = 114f, extremityBeltArmorMm = 32f, deckArmorMm = 51f, citadelDeckArmorMm = 51f,
                turretArmorMm = 102f, barbetteArmorMm = 51f, superstructureArmorMm = 18f,
                magazineVulnerability = 0.12f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "城级轻巡洋舰，编制乘员800人。4座三联装共12门152mm主炮，泼水式齐射火力密度极高。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 三联", shortCode="A", gunCount=3, yFracFromCenter= 0.31f, heightAboveWater=6.5f, barrelLength=9.0f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="B 三联", shortCode="B", gunCount=3, yFracFromCenter= 0.22f, heightAboveWater=9.2f, barrelLength=9.0f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="X 三联", shortCode="X", gunCount=3, yFracFromCenter=-0.24f, heightAboveWater=9.0f, barrelLength=9.0f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Y 三联", shortCode="Y", gunCount=3, yFracFromCenter=-0.33f, heightAboveWater=6.4f, barrelLength=9.0f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateGiulioCesare()
        {
            return new ShipSpec
            {
                shipId = "GiulioCesare",
                displayNameCN = "朱利奥·凯撒号 (RN Giulio Cesare)",
                displayNameEN = "RN Giulio Cesare",
                shipClassCN = "战列舰",
                faction = Faction.Italian,
                lengthMeters = 186.4f, beamMeters = 28.0f, draftMeters = 9.2f, displacementTons = 29032f,
                maxSpeedKnots = 28.0f, accelMetersPerSec2 = 0.54f, maxTurnRateDegPerSec = 2.85f,
                caliberMm = 320f, muzzleVelocityMps = 830f, maxRangeMeters = 26000f, reloadSeconds = 25.0f,
                turretTraverseDegPerSec = 5.4f, baseDispersionMetersAt15km = 145f,
                apDamage = 1080f, heDamage = 580f, heFireChance = 0.16f, apPenetrationAt15kmMm = 395f,
                totalCrew = 1236, maxHullHp = 9600f,
                beltArmorMm = 250f, extremityBeltArmorMm = 80f, deckArmorMm = 95f, citadelDeckArmorMm = 110f,
                turretArmorMm = 280f, barbetteArmorMm = 280f, superstructureArmorMm = 26f,
                magazineVulnerability = 0.10f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "意大利加富尔伯爵级现代化战列舰，编制乘员1236人。独特3+2+2+3共10门高初速320mm主炮与红白条纹舰艏，航速优于厌战号但250mm主装偏薄。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="1号三联", shortCode="1", gunCount=3, yFracFromCenter= 0.30f, heightAboveWater=7.3f,  barrelLength=14.0f, isAftFacing=false, deadZoneHalfDeg=35f },
                    new TurretSpec { turretName="2号双联", shortCode="2", gunCount=2, yFracFromCenter= 0.21f, heightAboveWater=10.7f, barrelLength=14.0f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="3号双联", shortCode="3", gunCount=2, yFracFromCenter=-0.22f, heightAboveWater=10.4f, barrelLength=14.0f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="4号三联", shortCode="4", gunCount=3, yFracFromCenter=-0.31f, heightAboveWater=7.2f,  barrelLength=14.0f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateZara()
        {
            return new ShipSpec
            {
                shipId = "Zara",
                displayNameCN = "扎拉号 (RN Zara)",
                displayNameEN = "RN Zara",
                shipClassCN = "重巡洋舰",
                faction = Faction.Italian,
                lengthMeters = 182.8f, beamMeters = 20.6f, draftMeters = 6.8f, displacementTons = 14300f,
                maxSpeedKnots = 32.0f, accelMetersPerSec2 = 0.70f, maxTurnRateDegPerSec = 3.55f,
                caliberMm = 203f, muzzleVelocityMps = 900f, maxRangeMeters = 23500f, reloadSeconds = 15.0f,
                turretTraverseDegPerSec = 7.2f, baseDispersionMetersAt15km = 122f,
                apDamage = 500f, heDamage = 395f, heFireChance = 0.21f, apPenetrationAt15kmMm = 205f,
                totalCrew = 841, maxHullHp = 6100f,
                beltArmorMm = 150f, extremityBeltArmorMm = 50f, deckArmorMm = 70f, citadelDeckArmorMm = 70f,
                turretArmorMm = 150f, barbetteArmorMm = 150f, superstructureArmorMm = 24f,
                magazineVulnerability = 0.11f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "意大利扎拉级铁甲重巡洋舰，编制乘员841人。150mm主装甲带冠绝二战条约重巡，高初速203mm炮穿深优异。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="1号炮塔", shortCode="1", gunCount=2, yFracFromCenter= 0.30f, heightAboveWater=6.5f, barrelLength=10.8f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="2号炮塔", shortCode="2", gunCount=2, yFracFromCenter= 0.21f, heightAboveWater=9.3f, barrelLength=10.8f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="3号炮塔", shortCode="3", gunCount=2, yFracFromCenter=-0.23f, heightAboveWater=9.1f, barrelLength=10.8f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="4号炮塔", shortCode="4", gunCount=2, yFracFromCenter=-0.32f, heightAboveWater=6.4f, barrelLength=10.8f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        // ==================== Stage 4: Casablanca (1942) ====================

        public static ShipSpec CreateMassachusetts()
        {
            return new ShipSpec
            {
                shipId = "Massachusetts",
                displayNameCN = "马萨诸塞号 (USS Massachusetts)",
                displayNameEN = "USS Massachusetts (BB-59)",
                shipClassCN = "战列舰",
                faction = Faction.American,
                lengthMeters = 207.3f, beamMeters = 33.0f, draftMeters = 10.4f, displacementTons = 44519f,
                maxSpeedKnots = 27.5f, accelMetersPerSec2 = 0.46f, maxTurnRateDegPerSec = 2.60f,
                caliberMm = 406f, muzzleVelocityMps = 701f, maxRangeMeters = 27500f, reloadSeconds = 29.0f,
                turretTraverseDegPerSec = 4.6f, baseDispersionMetersAt15km = 132f,
                apDamage = 1720f, heDamage = 860f, heFireChance = 0.19f, apPenetrationAt15kmMm = 540f,
                totalCrew = 1793, maxHullHp = 12800f,
                beltArmorMm = 365f, extremityBeltArmorMm = 110f, deckArmorMm = 154f, citadelDeckArmorMm = 160f,
                turretArmorMm = 457f, barbetteArmorMm = 439f, superstructureArmorMm = 38f,
                magazineVulnerability = 0.05f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "美国南达科他级高速战列舰，编制乘员1793人。9门406mm/45倍径超重型穿甲弹拥有全场最强穿深与单发威力，内倾等效365mm主装与457mm炮塔极为坚固。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="Turret 1 三联", shortCode="1", gunCount=3, yFracFromCenter= 0.29f, heightAboveWater=8.2f,  barrelLength=17.6f, isAftFacing=false, deadZoneHalfDeg=36f },
                    new TurretSpec { turretName="Turret 2 三联", shortCode="2", gunCount=3, yFracFromCenter= 0.19f, heightAboveWater=11.9f, barrelLength=17.6f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="Turret 3 三联", shortCode="3", gunCount=3, yFracFromCenter=-0.27f, heightAboveWater=8.3f,  barrelLength=17.6f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateTuscaloosa()
        {
            return new ShipSpec
            {
                shipId = "Tuscaloosa",
                displayNameCN = "塔斯卡卢萨号 (USS Tuscaloosa)",
                displayNameEN = "USS Tuscaloosa (CA-37)",
                shipClassCN = "重巡洋舰",
                faction = Faction.American,
                lengthMeters = 179.2f, beamMeters = 18.8f, draftMeters = 6.4f, displacementTons = 12460f,
                maxSpeedKnots = 32.7f, accelMetersPerSec2 = 0.72f, maxTurnRateDegPerSec = 3.60f,
                caliberMm = 203f, muzzleVelocityMps = 762f, maxRangeMeters = 22500f, reloadSeconds = 15.0f,
                turretTraverseDegPerSec = 7.2f, baseDispersionMetersAt15km = 116f,
                apDamage = 510f, heDamage = 400f, heFireChance = 0.22f, apPenetrationAt15kmMm = 215f,
                totalCrew = 868, maxHullHp = 5800f,
                beltArmorMm = 127f, extremityBeltArmorMm = 45f, deckArmorMm = 57f, citadelDeckArmorMm = 57f,
                turretArmorMm = 203f, barbetteArmorMm = 127f, superstructureArmorMm = 20f,
                magazineVulnerability = 0.11f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "美国新奥尔良级重巡洋舰，编制乘员868人。3座三联装9门203mm重弹主炮，装甲与火力在重巡中极为均衡。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="Turret 1 三联", shortCode="1", gunCount=3, yFracFromCenter= 0.30f, heightAboveWater=6.5f, barrelLength=11.0f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="Turret 2 三联", shortCode="2", gunCount=3, yFracFromCenter= 0.21f, heightAboveWater=9.3f, barrelLength=11.0f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="Turret 3 三联", shortCode="3", gunCount=3, yFracFromCenter=-0.28f, heightAboveWater=6.5f, barrelLength=11.0f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateJeanBart()
        {
            return new ShipSpec
            {
                shipId = "JeanBart",
                displayNameCN = "让·巴尔号 (MN Jean Bart)",
                displayNameEN = "MN Jean Bart",
                shipClassCN = "战列舰",
                faction = Faction.French,
                lengthMeters = 247.9f, beamMeters = 33.0f, draftMeters = 9.6f, displacementTons = 47548f,
                maxSpeedKnots = 30.0f, accelMetersPerSec2 = 0.50f, maxTurnRateDegPerSec = 2.55f,
                caliberMm = 380f, muzzleVelocityMps = 830f, maxRangeMeters = 27000f, reloadSeconds = 27.0f,
                turretTraverseDegPerSec = 5.2f, baseDispersionMetersAt15km = 140f,
                apDamage = 1520f, heDamage = 760f, heFireChance = 0.17f, apPenetrationAt15kmMm = 500f,
                totalCrew = 1550, maxHullHp = 12200f,
                beltArmorMm = 343f, extremityBeltArmorMm = 100f, deckArmorMm = 150f, citadelDeckArmorMm = 170f,
                turretArmorMm = 430f, barbetteArmorMm = 405f, superstructureArmorMm = 34f,
                magazineVulnerability = 0.06f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "法国黎塞留级高速战列舰，编制乘员1550人。8门380mm高初速主炮全部前置（2×4四联装），舰艏正对敌舰即可发挥100%齐射火力并最大化摆角跳弹！",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="1号前置四联", shortCode="I",  gunCount=4, yFracFromCenter=0.32f, heightAboveWater=8.1f,  barrelLength=17.0f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="2号前置四联", shortCode="II", gunCount=4, yFracFromCenter=0.19f, heightAboveWater=11.8f, barrelLength=17.0f, isAftFacing=false, deadZoneHalfDeg=28f },
                }
            };
        }

        public static ShipSpec CreatePrimauguet()
        {
            return new ShipSpec
            {
                shipId = "Primauguet",
                displayNameCN = "普里莫盖号 (MN Primauguet)",
                displayNameEN = "MN Primauguet",
                shipClassCN = "轻巡洋舰",
                faction = Faction.French,
                lengthMeters = 181.3f, beamMeters = 17.2f, draftMeters = 5.5f, displacementTons = 9350f,
                maxSpeedKnots = 33.0f, accelMetersPerSec2 = 0.80f, maxTurnRateDegPerSec = 3.95f,
                caliberMm = 155f, muzzleVelocityMps = 870f, maxRangeMeters = 20500f, reloadSeconds = 10.0f,
                turretTraverseDegPerSec = 8.6f, baseDispersionMetersAt15km = 112f,
                apDamage = 275f, heDamage = 265f, heFireChance = 0.21f, apPenetrationAt15kmMm = 128f,
                totalCrew = 578, maxHullHp = 4400f,
                beltArmorMm = 38f, extremityBeltArmorMm = 20f, deckArmorMm = 24f, citadelDeckArmorMm = 30f,
                turretArmorMm = 30f, barbetteArmorMm = 25f, superstructureArmorMm = 16f,
                magazineVulnerability = 0.16f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "法国迪盖·特鲁安级高速轻巡洋舰，编制乘员578人。33节高机动配8门155mm高初速速射炮，但装甲极薄需全程保持高速转向规避。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="1号炮塔", shortCode="1", gunCount=2, yFracFromCenter= 0.32f, heightAboveWater=6.0f, barrelLength=8.8f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="2号炮塔", shortCode="2", gunCount=2, yFracFromCenter= 0.23f, heightAboveWater=8.5f, barrelLength=8.8f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="3号炮塔", shortCode="3", gunCount=2, yFracFromCenter=-0.24f, heightAboveWater=8.3f, barrelLength=8.8f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="4号炮塔", shortCode="4", gunCount=2, yFracFromCenter=-0.33f, heightAboveWater=5.9f, barrelLength=8.8f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        // ==================== Stage 5: North Cape (1943) ====================

        public static ShipSpec CreateScharnhorst()
        {
            return new ShipSpec
            {
                shipId = "Scharnhorst",
                displayNameCN = "沙恩霍斯特号 (KMS Scharnhorst)",
                displayNameEN = "KMS Scharnhorst",
                shipClassCN = "战列舰",
                faction = Faction.German,
                lengthMeters = 235.4f, beamMeters = 30.0f, draftMeters = 9.1f, displacementTons = 38900f,
                maxSpeedKnots = 31.5f, accelMetersPerSec2 = 0.54f, maxTurnRateDegPerSec = 2.60f,
                caliberMm = 283f, muzzleVelocityMps = 890f, maxRangeMeters = 26500f, reloadSeconds = 17.5f,
                turretTraverseDegPerSec = 6.2f, baseDispersionMetersAt15km = 128f,
                apDamage = 960f, heDamage = 560f, heFireChance = 0.18f, apPenetrationAt15kmMm = 355f,
                totalCrew = 1968, maxHullHp = 11800f,
                beltArmorMm = 350f, extremityBeltArmorMm = 70f, deckArmorMm = 95f, citadelDeckArmorMm = 115f,
                turretArmorMm = 360f, barbetteArmorMm = 350f, superstructureArmorMm = 34f,
                magazineVulnerability = 0.07f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "沙恩霍斯特级高速战列舰，编制乘员1968人。350mm超厚主装甲带+穹甲、31.5节极速与17.5秒速射9门283mm主炮，堪称极地近中距肉搏铁壁。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="Anton 三联",  shortCode="A", gunCount=3, yFracFromCenter= 0.29f, heightAboveWater=7.7f,  barrelLength=15.2f, isAftFacing=false, deadZoneHalfDeg=36f },
                    new TurretSpec { turretName="Bruno 三联",  shortCode="B", gunCount=3, yFracFromCenter= 0.20f, heightAboveWater=11.2f, barrelLength=15.2f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="Caesar 三联", shortCode="C", gunCount=3, yFracFromCenter=-0.28f, heightAboveWater=7.7f,  barrelLength=15.2f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateZ29()
        {
            return new ShipSpec
            {
                shipId = "Z29",
                displayNameCN = "Z-29 驱逐舰 (KMS Z-29)",
                displayNameEN = "KMS Z-29 (Type 1936A)",
                shipClassCN = "驱逐舰",
                faction = Faction.German,
                lengthMeters = 127.0f, beamMeters = 12.0f, draftMeters = 4.2f, displacementTons = 3691f,
                maxSpeedKnots = 36.0f, accelMetersPerSec2 = 1.15f, maxTurnRateDegPerSec = 5.40f,
                caliberMm = 150f, muzzleVelocityMps = 835f, maxRangeMeters = 17500f, reloadSeconds = 8.0f,
                turretTraverseDegPerSec = 11.0f, baseDispersionMetersAt15km = 104f,
                apDamage = 156.00f, heDamage = 162.50f, heFireChance = 0.07f, apPenetrationAt15kmMm = 57.75f,
                totalCrew = 332, maxHullHp = 2600f,
                beltArmorMm = 20f, extremityBeltArmorMm = 14f, deckArmorMm = 16f, citadelDeckArmorMm = 18f,
                turretArmorMm = 25f, barbetteArmorMm = 20f, superstructureArmorMm = 12f,
                magazineVulnerability = 0.16f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "德国1936A纳尔维克型重型驱逐舰，编制乘员332人。36节全场最高航速与极快转向，前双后单4门150mm舰炮每8秒即可高爆纵火骚扰。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 双联", shortCode="A", gunCount=2, yFracFromCenter= 0.30f, heightAboveWater=4.6f, barrelLength=7.2f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="B 单装", shortCode="B", gunCount=1, yFracFromCenter=-0.22f, heightAboveWater=4.9f, barrelLength=7.0f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="C 单装", shortCode="C", gunCount=1, yFracFromCenter=-0.33f, heightAboveWater=4.2f, barrelLength=7.0f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateDukeOfYork()
        {
            return new ShipSpec
            {
                shipId = "DukeOfYork",
                displayNameCN = "约克公爵号 (HMS Duke of York)",
                displayNameEN = "HMS Duke of York",
                shipClassCN = "战列舰",
                faction = Faction.British,
                lengthMeters = 227.1f, beamMeters = 31.4f, draftMeters = 9.9f, displacementTons = 44790f,
                maxSpeedKnots = 28.5f, accelMetersPerSec2 = 0.45f, maxTurnRateDegPerSec = 2.35f,
                caliberMm = 356f, muzzleVelocityMps = 757f, maxRangeMeters = 26000f, reloadSeconds = 29.0f,
                turretTraverseDegPerSec = 4.6f, baseDispersionMetersAt15km = 126f,
                apDamage = 1250f, heDamage = 670f, heFireChance = 0.16f, apPenetrationAt15kmMm = 445f,
                totalCrew = 1580, maxHullHp = 12200f,
                beltArmorMm = 373f, extremityBeltArmorMm = 114f, deckArmorMm = 149f, citadelDeckArmorMm = 152f,
                turretArmorMm = 324f, barbetteArmorMm = 324f, superstructureArmorMm = 38f,
                magazineVulnerability = 0.06f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "英王乔治五世级极地旗舰，编制乘员1580人。彻底消除早期炮塔故障并换装1943厘米波火控雷达，10门356mm主炮在极夜风雪中依然致命精准！",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 四联炮塔", shortCode="A", gunCount=4, yFracFromCenter= 0.30f, heightAboveWater=8.2f,  barrelLength=15.2f, isAftFacing=false, deadZoneHalfDeg=38f },
                    new TurretSpec { turretName="B 双联炮塔", shortCode="B", gunCount=2, yFracFromCenter= 0.21f, heightAboveWater=11.9f, barrelLength=15.2f, isAftFacing=false, deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Y 四联炮塔", shortCode="Y", gunCount=4, yFracFromCenter=-0.30f, heightAboveWater=8.2f,  barrelLength=15.2f, isAftFacing=true,  deadZoneHalfDeg=40f },
                }
            };
        }

        public static ShipSpec CreateBelfast()
        {
            return new ShipSpec
            {
                shipId = "Belfast",
                displayNameCN = "贝尔法斯特号 (HMS Belfast)",
                displayNameEN = "HMS Belfast",
                shipClassCN = "轻巡洋舰",
                faction = Faction.British,
                lengthMeters = 187.0f, beamMeters = 19.3f, draftMeters = 6.2f, displacementTons = 13175f,
                maxSpeedKnots = 32.0f, accelMetersPerSec2 = 0.72f, maxTurnRateDegPerSec = 3.60f,
                caliberMm = 152f, muzzleVelocityMps = 841f, maxRangeMeters = 21000f, reloadSeconds = 9.5f,
                turretTraverseDegPerSec = 8.6f, baseDispersionMetersAt15km = 104f,
                apDamage = 270f, heDamage = 260f, heFireChance = 0.22f, apPenetrationAt15kmMm = 125f,
                totalCrew = 881, maxHullHp = 5800f,
                beltArmorMm = 114f, extremityBeltArmorMm = 38f, deckArmorMm = 51f, citadelDeckArmorMm = 76f,
                turretArmorMm = 102f, barbetteArmorMm = 51f, superstructureArmorMm = 20f,
                magazineVulnerability = 0.11f, reliabilityPenalty = 0.0f,
                historicalNoteCN = "爱丁堡级轻巡洋舰，编制乘员881人。12门152mm速射主炮配9.5秒极速装填与北极极夜雷达，对敌舰上层建筑与驱逐舰具有毁灭性压制力。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 三联", shortCode="A", gunCount=3, yFracFromCenter= 0.31f, heightAboveWater=6.6f, barrelLength=9.2f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="B 三联", shortCode="B", gunCount=3, yFracFromCenter= 0.22f, heightAboveWater=9.4f, barrelLength=9.2f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="X 三联", shortCode="X", gunCount=3, yFracFromCenter=-0.24f, heightAboveWater=9.2f, barrelLength=9.2f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Y 三联", shortCode="Y", gunCount=3, yFracFromCenter=-0.33f, heightAboveWater=6.5f, barrelLength=9.2f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        // ==================== v1.1.0 Additional Named Fleet Ships (16 ships -> 35 Total) ====================

        public static ShipSpec CreateAchilles()
        {
            var s = CreateAjax();
            s.shipId = "Achilles"; s.modelShipId = "Ajax"; s.textureShipId = "Ajax";
            s.displayNameCN = "阿基里斯号 (HMNZS Achilles)"; s.displayNameEN = "HMNZS Achilles";
            s.totalCrew = 570;
            s.historicalNoteCN = "新西兰皇家海军利安德级轻巡洋舰，与阿贾克斯号协同在拉普拉塔河口高速包抄斯佩号，配8门152mm速射炮、鱼雷与烟幕。";
            return s;
        }

        public static ShipSpec CreateMalaya()
        {
            var s = CreateWarspite();
            s.shipId = "Malaya"; s.modelShipId = "Malaya"; s.textureShipId = "Malaya";
            s.displayNameCN = "马来亚号 (HMS Malaya)"; s.displayNameEN = "HMS Malaya";
            s.totalCrew = 1220; s.baseDispersionMetersAt15km = 132f;
            s.historicalNoteCN = "伊丽莎白女王级战列舰，保留三脚主桅与轻便舰桥，与厌战号组成地中海双381mm重炮纵队。";
            return s;
        }

        public static ShipSpec CreateNubian()
        {
            return new ShipSpec
            {
                shipId = "Nubian", displayNameCN = "努比亚人号 (HMS Nubian)", displayNameEN = "HMS Nubian",
                shipClassCN = "驱逐舰", faction = Faction.British,
                lengthMeters = 114.9f, beamMeters = 11.1f, draftMeters = 3.8f, displacementTons = 2519f,
                maxSpeedKnots = 36.0f, accelMetersPerSec2 = 1.32f, maxTurnRateDegPerSec = 6.3f,
                caliberMm = 120f, muzzleVelocityMps = 808f, maxRangeMeters = 15500f, reloadSeconds = 7.0f,
                turretTraverseDegPerSec = 12.5f, baseDispersionMetersAt15km = 98f,
                apDamage = 117.00f, heDamage = 133.25f, heFireChance = 0.06f, apPenetrationAt15kmMm = 45.10f,
                totalCrew = 240, maxHullHp = 2200f,
                beltArmorMm = 18f, extremityBeltArmorMm = 12f, deckArmorMm = 14f, citadelDeckArmorMm = 16f,
                turretArmorMm = 20f, barbetteArmorMm = 16f, superstructureArmorMm = 10f, magazineVulnerability = 0.16f,
                historicalNoteCN = "英国部族级重炮驱逐舰，4座双联120mm主炮、4管鱼雷与化学烟幕，擅长前出侦察、拉烟掩护与近身雷击！",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 双联", shortCode="A", gunCount=2, yFracFromCenter= 0.31f, heightAboveWater=4.1f, barrelLength=6.0f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="B 双联", shortCode="B", gunCount=2, yFracFromCenter= 0.21f, heightAboveWater=6.1f, barrelLength=6.0f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="X 双联", shortCode="X", gunCount=2, yFracFromCenter=-0.22f, heightAboveWater=5.3f, barrelLength=6.0f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Y 双联", shortCode="Y", gunCount=2, yFracFromCenter=-0.33f, heightAboveWater=3.9f, barrelLength=6.0f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateConteDiCavour()
        {
            var s = CreateGiulioCesare();
            s.shipId = "ConteDiCavour"; s.modelShipId = "GiulioCesare"; s.textureShipId = "GiulioCesare";
            s.displayNameCN = "加富尔伯爵号 (RN Conte di Cavour)"; s.displayNameEN = "RN Conte di Cavour";
            s.totalCrew = 1236;
            s.historicalNoteCN = "意大利加富尔伯爵级首舰，与凯撒号组成双10门320mm高速战列舰编队。";
            return s;
        }

        public static ShipSpec CreatePola()
        {
            var s = CreateZara();
            s.shipId = "Pola"; s.modelShipId = "Zara"; s.textureShipId = "Zara";
            s.displayNameCN = "波拉号 (RN Pola)"; s.displayNameEN = "RN Pola";
            s.totalCrew = 841;
            s.historicalNoteCN = "意大利扎拉级铁甲重巡旗舰，150mm厚甲与红白识别舰艏，随扎拉号掩护主力战列舰。";
            return s;
        }

        public static ShipSpec CreateMaestrale()
        {
            return new ShipSpec
            {
                shipId = "Maestrale", displayNameCN = "西北风号 (RN Maestrale)", displayNameEN = "RN Maestrale",
                shipClassCN = "驱逐舰", faction = Faction.Italian,
                lengthMeters = 106.7f, beamMeters = 10.2f, draftMeters = 3.5f, displacementTons = 2235f,
                maxSpeedKnots = 38.0f, accelMetersPerSec2 = 1.40f, maxTurnRateDegPerSec = 6.6f,
                caliberMm = 120f, muzzleVelocityMps = 920f, maxRangeMeters = 16000f, reloadSeconds = 7.5f,
                turretTraverseDegPerSec = 12.0f, baseDispersionMetersAt15km = 102f,
                apDamage = 120.25f, heDamage = 133.25f, heFireChance = 0.06f, apPenetrationAt15kmMm = 47.30f,
                totalCrew = 190, maxHullHp = 1950f,
                beltArmorMm = 16f, extremityBeltArmorMm = 12f, deckArmorMm = 14f, citadelDeckArmorMm = 14f,
                turretArmorMm = 18f, barbetteArmorMm = 14f, superstructureArmorMm = 10f, magazineVulnerability = 0.17f,
                historicalNoteCN = "意大利西北风级高速驱逐舰，38节极速配6管533mm重型鱼雷与化学烟幕，地中海雷击奇兵！",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="1号双联", shortCode="1", gunCount=2, yFracFromCenter= 0.29f, heightAboveWater=4.1f, barrelLength=6.2f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="2号双联", shortCode="2", gunCount=2, yFracFromCenter=-0.30f, heightAboveWater=4.0f, barrelLength=6.2f, isAftFacing=true,  deadZoneHalfDeg=36f },
                }
            };
        }

        public static ShipSpec CreateNorfolk()
        {
            return new ShipSpec
            {
                shipId = "Norfolk", displayNameCN = "诺福克号 (HMS Norfolk)", displayNameEN = "HMS Norfolk",
                shipClassCN = "重巡洋舰", faction = Faction.British,
                lengthMeters = 192.9f, beamMeters = 20.1f, draftMeters = 6.4f, displacementTons = 13420f,
                maxSpeedKnots = 32.2f, accelMetersPerSec2 = 0.76f, maxTurnRateDegPerSec = 3.9f,
                caliberMm = 203f, muzzleVelocityMps = 855f, maxRangeMeters = 22800f, reloadSeconds = 14.5f,
                turretTraverseDegPerSec = 7.6f, baseDispersionMetersAt15km = 114f,
                apDamage = 475f, heDamage = 390f, heFireChance = 0.21f, apPenetrationAt15kmMm = 182f,
                totalCrew = 784, maxHullHp = 5800f,
                beltArmorMm = 114f, extremityBeltArmorMm = 38f, deckArmorMm = 51f, citadelDeckArmorMm = 76f,
                turretArmorMm = 51f, barbetteArmorMm = 38f, superstructureArmorMm = 18f, magazineVulnerability = 0.13f,
                historicalNoteCN = "英国郡级三烟囱重巡洋舰，丹麦海峡与北角海战双料功勋舰！配备雷达、侦察机与8管533mm鱼雷。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 炮塔", shortCode="A", gunCount=2, yFracFromCenter= 0.31f, heightAboveWater=7.3f, barrelLength=10.8f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="B 炮塔", shortCode="B", gunCount=2, yFracFromCenter= 0.22f, heightAboveWater=10.1f, barrelLength=10.8f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="X 炮塔", shortCode="X", gunCount=2, yFracFromCenter=-0.24f, heightAboveWater=9.9f, barrelLength=10.8f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Y 炮塔", shortCode="Y", gunCount=2, yFracFromCenter=-0.33f, heightAboveWater=7.2f, barrelLength=10.8f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateSuffolk()
        {
            var s = CreateNorfolk();
            s.shipId = "Suffolk"; s.modelShipId = "Norfolk"; s.textureShipId = "Norfolk";
            s.displayNameCN = "萨福克号 (HMS Suffolk)"; s.displayNameEN = "HMS Suffolk";
            s.totalCrew = 780;
            s.historicalNoteCN = "郡级三烟囱重巡洋舰，在丹麦海峡全程以雷达锁定俾斯麦号引导皇家海军合围。";
            return s;
        }

        public static ShipSpec CreateWichita()
        {
            var s = CreateTuscaloosa();
            s.shipId = "Wichita"; s.modelShipId = "Wichita"; s.textureShipId = "Wichita";
            s.displayNameCN = "威奇塔号 (USS Wichita)"; s.displayNameEN = "USS Wichita (CA-45)";
            s.lengthMeters = 185.4f; s.displacementTons = 13015f; s.beltArmorMm = 152f; s.totalCrew = 929;
            s.historicalNoteCN = "美国唯一一艘威奇塔级重巡洋舰，152mm主装+9门203mm超重穿甲弹+舰艉双弹射侦察机。";
            return s;
        }

        public static ShipSpec CreateWilkes()
        {
            return new ShipSpec
            {
                shipId = "Wilkes", displayNameCN = "威尔克斯号 (USS Wilkes)", displayNameEN = "USS Wilkes (DD-441)",
                shipClassCN = "驱逐舰", faction = Faction.American,
                lengthMeters = 103.9f, beamMeters = 10.8f, draftMeters = 3.6f, displacementTons = 2395f,
                maxSpeedKnots = 36.5f, accelMetersPerSec2 = 1.38f, maxTurnRateDegPerSec = 6.5f,
                caliberMm = 127f, muzzleVelocityMps = 792f, maxRangeMeters = 16000f, reloadSeconds = 6.5f,
                turretTraverseDegPerSec = 13.0f, baseDispersionMetersAt15km = 98f,
                apDamage = 126.75f, heDamage = 139.75f, heFireChance = 0.06f, apPenetrationAt15kmMm = 48.40f,
                totalCrew = 276, maxHullHp = 2150f,
                beltArmorMm = 18f, extremityBeltArmorMm = 12f, deckArmorMm = 14f, citadelDeckArmorMm = 16f,
                turretArmorMm = 18f, barbetteArmorMm = 14f, superstructureArmorMm = 10f, magazineVulnerability = 0.16f,
                historicalNoteCN = "美国格里夫斯级高速驱逐舰，4门高射速127mm舰炮、5管Mk.15鱼雷齐射与化学烟幕，卡萨布兰卡前卫尖兵。",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="1号炮塔", shortCode="1", gunCount=1, yFracFromCenter= 0.30f, heightAboveWater=4.1f, barrelLength=6.0f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="2号炮塔", shortCode="2", gunCount=1, yFracFromCenter= 0.20f, heightAboveWater=5.9f, barrelLength=6.0f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="3号炮塔", shortCode="3", gunCount=1, yFracFromCenter=-0.22f, heightAboveWater=5.1f, barrelLength=6.0f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="4号炮塔", shortCode="4", gunCount=1, yFracFromCenter=-0.32f, heightAboveWater=3.9f, barrelLength=6.0f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateMilan()
        {
            return new ShipSpec
            {
                shipId = "Milan", displayNameCN = "米兰号 (MN Milan)", displayNameEN = "MN Milan",
                shipClassCN = "驱逐舰", faction = Faction.French,
                lengthMeters = 129.0f, beamMeters = 11.8f, draftMeters = 4.1f, displacementTons = 3140f,
                maxSpeedKnots = 40.0f, accelMetersPerSec2 = 1.48f, maxTurnRateDegPerSec = 6.7f,
                caliberMm = 138.6f, muzzleVelocityMps = 840f, maxRangeMeters = 17200f, reloadSeconds = 8.0f,
                turretTraverseDegPerSec = 11.5f, baseDispersionMetersAt15km = 104f,
                apDamage = 146.25f, heDamage = 156.00f, heFireChance = 0.07f, apPenetrationAt15kmMm = 53.90f,
                totalCrew = 230, maxHullHp = 2450f,
                beltArmorMm = 20f, extremityBeltArmorMm = 14f, deckArmorMm = 15f, citadelDeckArmorMm = 16f,
                turretArmorMm = 22f, barbetteArmorMm = 16f, superstructureArmorMm = 10f, magazineVulnerability = 0.16f,
                historicalNoteCN = "法国鹰级四烟囱超级驱逐舰（40节全场极速！），5门138.6mm重炮+6管550mm远程重雷+烟幕，法军卡萨布兰卡决死突击核心！",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="1号炮", shortCode="1", gunCount=1, yFracFromCenter= 0.32f, heightAboveWater=4.4f, barrelLength=6.8f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="2号炮", shortCode="2", gunCount=1, yFracFromCenter= 0.22f, heightAboveWater=6.3f, barrelLength=6.8f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="3号炮", shortCode="3", gunCount=1, yFracFromCenter=-0.03f, heightAboveWater=5.7f, barrelLength=6.8f, isAftFacing=true,  deadZoneHalfDeg=36f },
                    new TurretSpec { turretName="4号炮", shortCode="4", gunCount=1, yFracFromCenter=-0.23f, heightAboveWater=5.5f, barrelLength=6.8f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="5号炮", shortCode="5", gunCount=1, yFracFromCenter=-0.33f, heightAboveWater=4.2f, barrelLength=6.8f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateAlbatros()
        {
            var s = CreateMilan();
            s.shipId = "Albatros"; s.modelShipId = "Milan"; s.textureShipId = "Milan";
            s.displayNameCN = "信天翁号 (MN Albatros)"; s.displayNameEN = "MN Albatros";
            s.historicalNoteCN = "法国鹰级四烟囱超级驱逐舰，与米兰号在卡萨布兰卡并肩高速雷击突防。";
            return s;
        }

        public static ShipSpec CreateBoulonnais()
        {
            var s = CreateMilan();
            s.shipId = "Boulonnais"; s.modelShipId = "Milan"; s.textureShipId = "Milan";
            s.displayNameCN = "布洛涅人号 (MN Boulonnais)"; s.displayNameEN = "MN Boulonnais";
            s.maxSpeedKnots = 37.5f; s.totalCrew = 195;
            s.historicalNoteCN = "法国灵巧级高速雷击驱逐舰，历史上在卡萨布兰卡向马萨诸塞号发起无畏鱼雷冲锋！";
            return s;
        }

        public static ShipSpec CreateZ30()
        {
            var s = CreateZ29();
            s.shipId = "Z30"; s.modelShipId = "Z29"; s.textureShipId = "Z29";
            s.displayNameCN = "Z-30 驱逐舰 (KMS Z-30)"; s.displayNameEN = "KMS Z-30 (Type 1936A)";
            s.historicalNoteCN = "德军第4驱逐舰队纳尔维克型重驱，配4门150mm舰炮、8管鱼雷与烟幕，北角护航沙恩霍斯特号突围。";
            return s;
        }

        public static ShipSpec CreateSaumarez()
        {
            return new ShipSpec
            {
                shipId = "Saumarez", displayNameCN = "索马雷兹号 (HMS Saumarez)", displayNameEN = "HMS Saumarez",
                shipClassCN = "驱逐舰", faction = Faction.British,
                lengthMeters = 110.6f, beamMeters = 10.9f, draftMeters = 3.8f, displacementTons = 2530f,
                maxSpeedKnots = 36.7f, accelMetersPerSec2 = 1.38f, maxTurnRateDegPerSec = 6.5f,
                caliberMm = 120f, muzzleVelocityMps = 808f, maxRangeMeters = 15500f, reloadSeconds = 6.5f,
                turretTraverseDegPerSec = 13.0f, baseDispersionMetersAt15km = 96f,
                apDamage = 117.00f, heDamage = 133.25f, heFireChance = 0.06f, apPenetrationAt15kmMm = 45.10f,
                totalCrew = 225, maxHullHp = 2150f,
                beltArmorMm = 18f, extremityBeltArmorMm = 12f, deckArmorMm = 14f, citadelDeckArmorMm = 16f,
                turretArmorMm = 20f, barbetteArmorMm = 14f, superstructureArmorMm = 10f, magazineVulnerability = 0.16f,
                historicalNoteCN = "英国S级北极雷击驱逐舰领舰，历史上在北角极夜冒死抵近沙恩霍斯特号发射致命鱼雷！",
                turrets = new List<TurretSpec>
                {
                    new TurretSpec { turretName="A 炮", shortCode="A", gunCount=1, yFracFromCenter= 0.30f, heightAboveWater=4.1f, barrelLength=5.8f, isAftFacing=false, deadZoneHalfDeg=34f },
                    new TurretSpec { turretName="B 炮", shortCode="B", gunCount=1, yFracFromCenter= 0.20f, heightAboveWater=5.9f, barrelLength=5.8f, isAftFacing=false, deadZoneHalfDeg=30f },
                    new TurretSpec { turretName="X 炮", shortCode="X", gunCount=1, yFracFromCenter=-0.22f, heightAboveWater=5.1f, barrelLength=5.8f, isAftFacing=true,  deadZoneHalfDeg=32f },
                    new TurretSpec { turretName="Y 炮", shortCode="Y", gunCount=1, yFracFromCenter=-0.32f, heightAboveWater=3.9f, barrelLength=5.8f, isAftFacing=true,  deadZoneHalfDeg=38f },
                }
            };
        }

        public static ShipSpec CreateSavage()
        {
            var s = CreateSaumarez();
            s.shipId = "Savage"; s.modelShipId = "Saumarez"; s.textureShipId = "Saumarez";
            s.displayNameCN = "野人号 (HMS Savage)"; s.displayNameEN = "HMS Savage";
            s.historicalNoteCN = "英国S级北极驱逐舰，与索马雷兹号在北角海战左右包抄向沙恩霍斯特号齐射鱼雷。";
            return s;
        }
    }
}
