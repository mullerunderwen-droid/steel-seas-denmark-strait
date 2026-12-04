using UnityEngine;
using SteelSeas.Data;

namespace SteelSeas.Environment
{
    /// <summary>
    /// Spawns scaled naval combat VFX: giant main battery muzzle flashes + lingering cordite smoke,
    /// 35-55m towering shell water splashes, AP armor sparks/internal blasts, and HE explosions.
    /// </summary>
    public class CombatVfxManager : MonoBehaviour
    {
        public Material SmokeParticleMat;
        public Material FlashParticleMat;

        private void EnsureMaterials()
        {
            if (SmokeParticleMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (sh == null) sh = Shader.Find("Particles/Standard Unlit");
                SmokeParticleMat = new Material(sh);
                SmokeParticleMat.color = new Color(0.86f, 0.89f, 0.92f, 0.85f);
                ConfigureTransparentParticleMat(SmokeParticleMat, false);
            }
            if (FlashParticleMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (sh == null) sh = Shader.Find("Particles/Standard Unlit");
                FlashParticleMat = new Material(sh);
                FlashParticleMat.color = new Color(1.0f, 0.78f, 0.35f, 1.0f);
                ConfigureTransparentParticleMat(FlashParticleMat, true);
            }
        }

        private static void ConfigureTransparentParticleMat(Material m, bool additive)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetInt("_ZWrite", 0);
            m.renderQueue = 3000;
        }

        public void SpawnMuzzleBlast(Vector3 muzzlePos, Vector3 fireDir, float caliberMm)
        {
            EnsureMaterials();
            float scale = caliberMm >= 340f ? 1.0f : 0.65f;

            // Bright orange-gold muzzle flash
            SpawnBurst(
                "MuzzleFlash",
                muzzlePos,
                FlashParticleMat,
                new Color(1.0f, 0.72f, 0.25f, 1.0f),
                new Color(0.95f, 0.32f, 0.08f, 0.0f),
                count: 6,
                lifetime: 0.45f,
                startSize: 12f * scale,
                speed: 22f * scale,
                coneDir: fireDir,
                gravity: -0.2f
            );

            // Billowing cordite gun smoke cloud
            SpawnBurst(
                "MuzzleSmoke",
                muzzlePos + fireDir * 4f,
                SmokeParticleMat,
                new Color(0.75f, 0.73f, 0.68f, 0.68f),
                new Color(0.45f, 0.48f, 0.52f, 0.0f),
                count: 14,
                lifetime: 5.5f,
                startSize: 18f * scale,
                speed: 14f * scale,
                coneDir: fireDir + Vector3.up * 0.25f,
                gravity: -0.06f
            );
        }

        public void SpawnWaterSplash(Vector3 pos, float caliberMm)
        {
            EnsureMaterials();
            float scale = caliberMm >= 340f ? 1.38f : 0.88f;
            pos.y = 0.5f;

            // Towering vertical white water plume (48m - 68m tall for 15-inch shells, clearly visible for spotting!)
            SpawnBurst(
                "WaterColumn",
                pos,
                SmokeParticleMat,
                new Color(0.95f, 0.98f, 1.0f, 0.96f),
                new Color(0.80f, 0.87f, 0.92f, 0.0f),
                count: 34,
                lifetime: 6.8f,
                startSize: 15f * scale,
                speed: 44f * scale,
                coneDir: Vector3.up,
                gravity: 1.35f
            );

            // Expanding surface foam ring
            SpawnBurst(
                "SplashRing",
                pos + Vector3.up * 1f,
                SmokeParticleMat,
                new Color(0.92f, 0.96f, 0.99f, 0.82f),
                new Color(0.85f, 0.90f, 0.94f, 0.0f),
                count: 18,
                lifetime: 5.2f,
                startSize: 19f * scale,
                speed: 12f * scale,
                coneDir: Vector3.up,
                gravity: 0.14f,
                shapeAngle: 82f
            );
        }

        public void SpawnMagazineDetonation(Vector3 pos)
        {
            EnsureMaterials();
            // Catastrophic HMS Hood-style magazine flash & towering mushroom smoke plume (140m+)
            SpawnBurst(
                "MagDetonationFlash",
                pos + Vector3.up * 6f,
                FlashParticleMat,
                new Color(1.0f, 0.86f, 0.35f, 1.0f),
                new Color(0.95f, 0.25f, 0.04f, 0.0f),
                count: 42,
                lifetime: 2.6f,
                startSize: 38f,
                speed: 55f,
                coneDir: Vector3.up,
                gravity: 0.25f,
                shapeAngle: 52f
            );

            SpawnBurst(
                "MagDetonationSmoke",
                pos + Vector3.up * 10f,
                SmokeParticleMat,
                new Color(0.14f, 0.11f, 0.09f, 0.95f),
                new Color(0.24f, 0.23f, 0.25f, 0.0f),
                count: 55,
                lifetime: 12.0f,
                startSize: 42f,
                speed: 48f,
                coneDir: Vector3.up,
                gravity: -0.22f,
                shapeAngle: 35f
            );
        }

        public void SpawnShipHitExplosion(Vector3 pos, HitResultType resultType)
        {
            EnsureMaterials();
            bool big = resultType == HitResultType.CitadelPenetration || resultType == HitResultType.HEExplosion;
            float scale = big ? 1.35f : (resultType == HitResultType.Ricochet ? 0.55f : 0.95f);

            // Core blast flash / sparks
            SpawnBurst(
                "HitFlash",
                pos,
                FlashParticleMat,
                resultType == HitResultType.Ricochet ? new Color(1f, 0.95f, 0.7f, 1f) : new Color(1f, 0.62f, 0.15f, 1f),
                new Color(0.85f, 0.22f, 0.04f, 0f),
                count: big ? 16 : 9,
                lifetime: big ? 1.1f : 0.65f,
                startSize: 14f * scale,
                speed: 24f * scale,
                coneDir: Vector3.up,
                gravity: 0.35f,
                shapeAngle: 65f
            );

            if (resultType != HitResultType.Ricochet)
            {
                // Dark battle smoke plume
                SpawnBurst(
                    "HitSmoke",
                    pos + Vector3.up * 2f,
                    SmokeParticleMat,
                    new Color(0.18f, 0.17f, 0.16f, 0.85f),
                    new Color(0.25f, 0.25f, 0.27f, 0.0f),
                    count: big ? 20 : 12,
                    lifetime: 6.5f,
                    startSize: 16f * scale,
                    speed: 14f * scale,
                    coneDir: Vector3.up,
                    gravity: -0.15f,
                    shapeAngle: 45f
                );
            }
        }

        public void SpawnTorpedoHitWaterColumn(Vector3 pos)
        {
            EnsureMaterials();
            pos.y = 0.5f;
            // Towering 75m underwater warhead geyser + dark oil/smoke core!
            SpawnBurst("TorpGeyserWhite", pos, SmokeParticleMat, new Color(0.92f, 0.96f, 0.99f, 0.96f), new Color(0.75f, 0.82f, 0.88f, 0f),
                count: 48, lifetime: 8.5f, startSize: 24f, speed: 62f, coneDir: Vector3.up, gravity: 1.25f, shapeAngle: 18f);
            SpawnBurst("TorpGeyserCore", pos + Vector3.up * 3f, SmokeParticleMat, new Color(0.16f, 0.15f, 0.14f, 0.92f), new Color(0.24f, 0.25f, 0.27f, 0f),
                count: 26, lifetime: 7.5f, startSize: 22f, speed: 42f, coneDir: Vector3.up, gravity: 0.65f, shapeAngle: 26f);
            SpawnBurst("TorpFlash", pos + Vector3.up * 2f, FlashParticleMat, new Color(1.0f, 0.78f, 0.30f, 1f), new Color(0.9f, 0.30f, 0.05f, 0f),
                count: 14, lifetime: 1.0f, startSize: 22f, speed: 28f, coneDir: Vector3.up, gravity: 0.2f, shapeAngle: 55f);
        }

        public GameObject SpawnSmokeScreenCloud(Vector3 pos, float radiusMeters = 620f)
        {
            EnsureMaterials();
            var go = new GameObject("SmokeScreenCloud");
            go.transform.position = new Vector3(pos.x, 4f, pos.z);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.duration = 6f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6.5f, 9.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(95f, 155f);
            main.startColor = new Color(0.86f, 0.89f, 0.92f, 0.58f);
            main.maxParticles = 64;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = 8f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = radiusMeters * 0.42f;
            sh.rotation = new Vector3(90f, 0f, 0f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.88f, 0.91f, 0.94f), 0f), new GradientColorKey(new Color(0.78f, 0.82f, 0.86f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.55f, 0.2f), new GradientAlphaKey(0.45f, 0.75f), new GradientAlphaKey(0f, 1f) }
            );
            col.color = grad;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = SmokeParticleMat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Play();
            return go;
        }

        private void SpawnBurst(
            string vfxName,
            Vector3 pos,
            Material mat,
            Color startCol,
            Color endCol,
            int count,
            float lifetime,
            float startSize,
            float speed,
            Vector3 coneDir,
            float gravity,
            float shapeAngle = 22f)
        {
            var go = new GameObject(vfxName);
            go.transform.position = pos;
            if (coneDir.sqrMagnitude > 0.001f)
                go.transform.rotation = Quaternion.LookRotation(coneDir.normalized);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.55f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(startSize * 0.65f, startSize * 1.25f);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = shapeAngle;
            shape.radius = 2.0f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(startCol, 0f), new GradientColorKey(endCol, 1f) },
                new[] { new GradientAlphaKey(startCol.a, 0f), new GradientAlphaKey(startCol.a * 0.75f, 0.35f), new GradientAlphaKey(0f, 1f) }
            );
            col.color = grad;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.65f, 1f, 2.2f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.renderMode = ParticleSystemRenderMode.Billboard;

            ps.Play();
            Destroy(go, lifetime + 1.0f);
        }

        public ParticleSystem AttachShipWakeEmitter(Transform parent, Vector3 localPos, bool isBowWave)
        {
            EnsureMaterials();
            var go = new GameObject(isBowWave ? "BowWaveVfx" : "SternWakeVfx");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = isBowWave ? 2.4f : 7.5f;
            main.startSpeed = isBowWave ? 7f : 3f;
            main.startSize = isBowWave ? 8.5f : 16.0f;
            main.startColor = new Color(0.90f, 0.95f, 0.98f, isBowWave ? 0.55f : 0.42f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 160;

            var em = ps.emission;
            em.rateOverTime = isBowWave ? 16f : 22f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = isBowWave ? 42f : 14f;
            shape.radius = isBowWave ? 3.5f : 7.5f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.9f, 0.95f), 1f) },
                new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(0.35f, 0.5f), new GradientAlphaKey(0f, 1f) }
            );
            col.color = grad;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SmokeParticleMat;
            return ps;
        }

        public ParticleSystem AttachShipFireSmokeEmitter(Transform parent, Vector3 localPos)
        {
            EnsureMaterials();
            var go = new GameObject("ShipFireSmokeVfx");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = 4.8f;
            main.startSpeed = 11f;
            main.startSize = 14f;
            main.startColor = new Color(0.14f, 0.12f, 0.11f, 0.82f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 120;

            var em = ps.emission;
            em.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(12f, 2f, 38f);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SmokeParticleMat;
            return ps;
        }

        /// <summary>
        /// Attaches a towering WWII warship boiler funnel exhaust smoke plume visible across 10-18km horizon!
        /// </summary>
        public ParticleSystem AttachFunnelSmokeEmitter(Transform parent, Vector3 localPos)
        {
            EnsureMaterials();
            var go = new GameObject("FunnelBoilerSmokeVfx");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            // Upward and slightly aft exhaust angle
            go.transform.localRotation = Quaternion.Euler(-68f, 180f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6.5f, 9.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(9f, 15f);
            main.startSize = new ParticleSystem.MinMaxCurve(7.5f, 13.0f);
            main.startColor = new Color(0.18f, 0.19f, 0.21f, 0.72f);
            main.gravityModifier = -0.08f; // Buoyant hot boiler exhaust rises high into the sky!
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 220;

            var em = ps.emission;
            em.rateOverTime = 16f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = 2.2f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.16f, 0.17f, 0.19f), 0f), new GradientColorKey(new Color(0.32f, 0.34f, 0.37f), 1f) },
                new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0.48f, 0.45f), new GradientAlphaKey(0f, 1f) }
            );
            col.color = grad;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 3.6f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SmokeParticleMat;
            return ps;
        }
    }
}
