using System.Linq;
using UnityEngine;

namespace SignalLost
{
    /// <summary>
    /// Shared one-shot effects built at runtime: a Particle Pack fireball (a BigExplosion copy sits in Resources/Effects) for the
    /// explosive barrels, and electric sparks for the Titan's pylons. Falls back to the greybox ExplosionFlash if the prefab is missing.
    /// </summary>
    public static class ImpactFx
    {
        const string ExplosionPath = "Effects/BigExplosion";

        static GameObject explosionPrefab;
        static Material emberMaterial;
        static bool loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            explosionPrefab = null;
            emberMaterial = null;
            loaded = false;
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            explosionPrefab = Resources.Load<GameObject>(ExplosionPath);
            if (explosionPrefab == null) return;
            var embers = explosionPrefab.GetComponentsInChildren<ParticleSystemRenderer>(true).FirstOrDefault(r => r.name == "Embers");
            if (embers != null) emberMaterial = embers.sharedMaterial;
        }

        /// <summary>A fireball with smoke, embers and a shockwave ring. Scale 1 is about a 3 m fireball.</summary>
        public static void Explosion(Vector3 position, float scale)
        {
            Load();
            if (explosionPrefab == null)
            {
                ExplosionFlash.Spawn(position, scale * 3f);
                return;
            }

            Sfx.Play(scale >= 1f ? "explosion_big" : "explosion", position);
            var effect = Object.Instantiate(explosionPrefab, position, Quaternion.identity);
            effect.transform.localScale *= scale;
            foreach (var ps in effect.GetComponentsInChildren<ParticleSystem>())
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;   // particle systems ignore transform scale otherwise
                main.loop = false;
                if (!ps.isPlaying) ps.Play();
            }
            Object.Destroy(effect, 8f);

            // A short flash of orange light on the surroundings
            var flash = new GameObject("BlastLight").AddComponent<Light>();
            flash.transform.position = position;
            flash.color = new Color(1f, 0.6f, 0.2f);
            flash.range = Mathf.Max(6f, scale * 9f);
            flash.intensity = 6f;
            flash.shadows = LightShadows.None;
            Object.Destroy(flash.gameObject, 0.25f);
        }

        /// <summary>
        /// Bright electric sparks flying up and out and falling back. A one-shot burst cleans itself up; a continuous one keeps
        /// sparking until the returned object is destroyed (a dead pylon that still crackles).
        /// </summary>
        public static ParticleSystem Sparks(Vector3 position, bool continuous, Transform parent = null)
        {
            Load();
            var go = new GameObject(continuous ? "SparksLoop" : "SparksBurst");
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);   // a cone emits along +Z, so turn it to point up
            if (parent != null) go.transform.SetParent(parent, true);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 1f;
            main.loop = continuous;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 1.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.6f), new Color(1f, 0.5f, 0.1f));
            main.gravityModifier = 1.3f;
            main.maxParticles = 300;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            if (continuous)
            {
                emission.rateOverTime = 14f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 22f, 0, 0.7f) });   // a crackle every 0.7 s
            }
            else
            {
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 70f) });
            }

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 55f;
            shape.radius = 0.25f;

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.6f, 0.2f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 3f;
            renderer.velocityScale = 0.06f;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = emberMaterial != null ? emberMaterial : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));

            ps.Play();
            if (!continuous) Object.Destroy(go, 2.5f);
            return ps;
        }
    }
}
