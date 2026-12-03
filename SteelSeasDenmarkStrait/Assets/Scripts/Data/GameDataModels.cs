using System;
using System.Collections.Generic;
using UnityEngine;

namespace SteelSeas.Data
{
    public enum Faction
    {
        German = 0, // Kriegsmarine (Bismarck, Prinz Eugen)
        British = 1 // Royal Navy (HMS Hood, HMS Prince of Wales)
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
        BattleEnded = 4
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
        public string shipId;          // Bismarck, PrinzEugen, Hood, PrinceOfWales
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

        public static ShipSpec GetById(string id)
        {
            foreach (var s in GetAllDenmarkStraitShips())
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
    }
}
