using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost
{
    /// <summary>
    /// The island's end, seen from the boat. Explosions walk across the island and the radio tower goes up first; then the big
    /// one: a white flash, a huge fireball with a shockwave ring, slow motion, heavy camera shake and a sky that turns blood
    /// orange, with fires left burning and blasts that keep coming until the ride ends. The fireballs are the Particle Pack's
    /// BigExplosion (a copy sits in Resources/Effects) scaled up to read from hundreds of metres away. Started by EndingSequence.
    /// </summary>
    public class IslandApocalypse : MonoBehaviour
    {
        const string PrefabPath = "Effects/BigExplosion";
        const float IslandSize = 250f;

        GameObject prefab;
        Vector3 towerBase;
        float towerHeight;
        Terrain terrain;
        Light glow;
        Image flash;
        bool stopped;

        // Explosion sounds: synthesized booms played from a small pool, arriving after the light like real distant blasts
        const int VoiceCount = 14;
        AudioSource[] voices;
        int nextVoice;
        const float SpeedOfSound = 343f;

        public static IslandApocalypse Begin(Transform parent, Vector3 towerBase, float towerHeight)
        {
            var go = new GameObject("IslandApocalypse");
            go.transform.SetParent(parent);
            var apocalypse = go.AddComponent<IslandApocalypse>();
            apocalypse.towerBase = towerBase;
            apocalypse.towerHeight = towerHeight;
            apocalypse.prefab = Resources.Load<GameObject>(PrefabPath);
            apocalypse.terrain = Terrain.activeTerrain;
            apocalypse.StartCoroutine(apocalypse.Run());
            return apocalypse;
        }

        /// <summary>Ends the blasts (the ride is over) and puts time back to normal. The fires already burning stay.</summary>
        public void Stop()
        {
            stopped = true;
            Time.timeScale = 1f;
        }

        // ------------------------------------------------------------------ timeline

        IEnumerator Run()
        {
            BuildGlow();
            BuildFlash();
            BuildVoices();

            // The radio tower goes first
            Blast(towerBase + Vector3.up * towerHeight * 0.5f, 14f);
            Shake(0.1f, 1f);
            yield return Wait(1.0f);

            // Then the island starts to go, faster and faster
            const int chain = 9;
            for (int i = 0; i < chain && !stopped; i++)
            {
                Blast(RandomIslandPoint(), Random.Range(8f, 16f));
                Shake(0.06f, 0.5f);
                yield return Wait(Mathf.Lerp(0.7f, 0.3f, i / (chain - 1f)));
            }
            if (stopped) yield break;

            // The big one
            yield return Armageddon();

            // And it does not stop
            while (!stopped)
            {
                Blast(RandomIslandPoint(), Random.Range(12f, 30f));
                Shake(0.08f, 0.6f);
                yield return Wait(Random.Range(0.25f, 0.5f));
            }
        }

        IEnumerator Armageddon()
        {
            StartCoroutine(Flash(0.95f, 2.4f));
            StartCoroutine(TurnSkyToFire(3.5f));
            StartCoroutine(RampGlow(3f));
            Shake(0.35f, 4f);
            Time.timeScale = 0.3f;

            Vector3 core = towerBase + Vector3.up * towerHeight * 0.4f;
            Blast(core, 60f);                                                  // the fireball and its shockwave ring
            Boom(core, 60f, finale: true);
            Blast(core + Vector3.up * towerHeight * 0.8f, 38f);
            for (int i = 0; i < 7; i++)                                        // the blast tearing the island open around it
            {
                Vector3 p = core + new Vector3(Random.Range(-70f, 70f), Random.Range(-10f, 30f), Random.Range(-70f, 70f));
                Blast(p, Random.Range(26f, 42f));
                yield return Wait(0.18f);
            }

            // Fires that keep burning
            for (int i = 0; i < 8; i++) Blast(RandomIslandPoint(), Random.Range(6f, 10f), burnsOn: true);

            yield return Wait(0.6f);
            Time.timeScale = 1f;
            Shake(0.2f, 3f);
        }

        // ------------------------------------------------------------------ effects

        /// <summary>A Particle Pack explosion scaled up. burnsOn keeps it looping as a fire instead of a single blast.</summary>
        void Blast(Vector3 position, float scale, bool burnsOn = false)
        {
            if (prefab == null) { ExplosionFlash.Spawn(position, scale * 0.3f); return; }
            var effect = Instantiate(prefab, position, Quaternion.identity, transform);
            effect.transform.localScale *= scale;
            foreach (var ps in effect.GetComponentsInChildren<ParticleSystem>())
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.loop = burnsOn;
                if (!ps.isPlaying) ps.Play();
            }
            if (!burnsOn) Destroy(effect, 8f);
            else return;                                  // fires burn quietly
            Boom(position, scale);
        }

        /// <summary>The blast's sound: bigger blasts are deeper, longer and louder, and it reaches the boat after the flash.</summary>
        void Boom(Vector3 at, float scale, bool finale = false)
        {
            if (voices == null) return;
            var size = finale ? SynthSfx.ExplosionSize.Finale
                : scale >= 30f ? SynthSfx.ExplosionSize.Big
                : scale >= 12f ? SynthSfx.ExplosionSize.Medium
                : SynthSfx.ExplosionSize.Small;
            var source = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;

            var cam = Camera.main;
            Vector3 listener = cam != null ? cam.transform.position : at;
            float distance = Vector3.Distance(listener, at);
            float delay = Mathf.Clamp(distance / SpeedOfSound, 0.15f, 1.4f);

            source.Stop();
            source.clip = SynthSfx.Explosion(size, Random.Range(0, 3));
            source.volume = finale ? 1f : Mathf.Clamp(0.3f + scale * 0.014f, 0.3f, 0.9f);
            source.pitch = finale ? 0.92f : Mathf.Clamp(1.12f - scale * 0.009f, 0.72f, 1.1f) * Random.Range(0.94f, 1.06f);
            // Left or right according to where the blast is relative to the camera
            if (cam != null)
            {
                Vector3 local = cam.transform.InverseTransformPoint(at);
                source.panStereo = Mathf.Clamp(local.x / Mathf.Max(30f, Mathf.Abs(local.z)) * 1.2f, -0.8f, 0.8f);
            }
            source.PlayDelayed(delay);
        }

        void BuildVoices()
        {
            var group = Sfx.Library != null ? Sfx.Library.sfxGroup : null;
            voices = new AudioSource[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                var source = new GameObject("Boom" + i).AddComponent<AudioSource>();
                source.transform.SetParent(transform);
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.outputAudioMixerGroup = group;
                voices[i] = source;
            }
        }

        Vector3 RandomIslandPoint()
        {
            float x = Random.Range(0.12f, 0.88f) * IslandSize;
            float z = Random.Range(0.12f, 0.88f) * IslandSize;
            float y = terrain != null ? terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y : towerBase.y;
            return new Vector3(x, y + 1f, z);
        }

        void BuildGlow()
        {
            glow = new GameObject("IslandGlow").AddComponent<Light>();
            glow.transform.SetParent(transform);
            glow.transform.position = towerBase + Vector3.up * towerHeight * 0.5f;
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.5f, 0.15f);
            glow.range = 500f;
            glow.intensity = 4f;
            glow.shadows = LightShadows.None;
        }

        IEnumerator RampGlow(float seconds)
        {
            float from = glow.intensity;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                glow.intensity = Mathf.Lerp(from, 60f, t / seconds);
                yield return null;
            }
            while (!stopped)
            {
                glow.intensity = 40f + Mathf.PerlinNoise(Time.unscaledTime * 6f, 0f) * 30f;   // fire flicker
                yield return null;
            }
        }

        void BuildFlash()
        {
            var canvasGo = new GameObject("ApocalypseFlash", typeof(Canvas));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 405;     // above the ending's fade (400), below the epilogue (500)
            var imageGo = new GameObject("White", typeof(RectTransform), typeof(Image));
            imageGo.transform.SetParent(canvasGo.transform, false);
            var rt = imageGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            flash = imageGo.GetComponent<Image>();
            flash.raycastTarget = false;
            flash.color = new Color(1f, 0.95f, 0.85f, 0f);
        }

        IEnumerator Flash(float peak, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float a = peak * Mathf.Pow(1f - t / seconds, 2f);
                flash.color = new Color(1f, 0.95f, 0.85f, a);
                yield return null;
            }
            flash.color = new Color(1f, 0.95f, 0.85f, 0f);
        }

        /// <summary>Sun, ambient light, fog and sky go from the clearing sunset to a burning orange-red.</summary>
        IEnumerator TurnSkyToFire(float seconds)
        {
            var sun = RenderSettings.sun;
            Color sunColor = sun != null ? sun.color : Color.white;
            float sunIntensity = sun != null ? sun.intensity : 1f;
            Color sky = RenderSettings.ambientSkyColor, equator = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor;
            Color fog = RenderSettings.fogColor;
            float fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance;
            var skybox = RenderSettings.skybox;
            bool hasTint = skybox != null && skybox.HasProperty("_Tint");
            Color tint = hasTint ? skybox.GetColor("_Tint") : Color.white;
            bool hasExposure = skybox != null && skybox.HasProperty("_Exposure");
            float exposure = hasExposure ? skybox.GetFloat("_Exposure") : 1f;

            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                if (sun != null)
                {
                    sun.color = Color.Lerp(sunColor, new Color(1f, 0.38f, 0.12f), k);
                    sun.intensity = Mathf.Lerp(sunIntensity, sunIntensity * 0.8f, k);
                }
                RenderSettings.ambientSkyColor = Color.Lerp(sky, new Color(0.75f, 0.28f, 0.1f), k);
                RenderSettings.ambientEquatorColor = Color.Lerp(equator, new Color(0.6f, 0.22f, 0.08f), k);
                RenderSettings.ambientGroundColor = Color.Lerp(ground, new Color(0.3f, 0.1f, 0.04f), k);
                RenderSettings.fogColor = Color.Lerp(fog, new Color(0.55f, 0.2f, 0.07f), k);
                RenderSettings.fogStartDistance = Mathf.Lerp(fogStart, 30f, k);
                RenderSettings.fogEndDistance = Mathf.Lerp(fogEnd, Mathf.Min(fogEnd, 700f), k);
                if (hasTint) skybox.SetColor("_Tint", Color.Lerp(tint, new Color(1f, 0.32f, 0.12f), k));
                if (hasExposure) skybox.SetFloat("_Exposure", Mathf.Lerp(exposure, exposure * 0.75f, k));
                yield return null;
            }
        }

        static void Shake(float amount, float seconds)
        {
            if (CameraShake.Instance != null) CameraShake.Instance.Shake(amount, seconds);
        }

        static WaitForSecondsRealtime Wait(float seconds) => new WaitForSecondsRealtime(seconds);
    }
}
