using System.Collections.Generic;
using UnityEngine;

namespace SignalLost
{
    /// <summary>
    /// Sounds built from math at runtime, so they need no audio files: layered, distant-sounding explosions (a sharp crack, a deep
    /// sub boom, a body of low noise, a long rolling rumble with echoes and falling debris) and a loop of oars rowing through water
    /// (oarlock knock, dip splash, pull swoosh, drips). Clips are made once per variant and cached.
    /// </summary>
    public static class SynthSfx
    {
        const int Rate = 32000;

        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => cache.Clear();

        public enum ExplosionSize { Small, Medium, Big, Finale }

        /// <summary>Builds every clip up front (about a second of work) so nothing hitches when the ending needs them.</summary>
        public static void Prewarm()
        {
            Rowing();
            foreach (ExplosionSize size in System.Enum.GetValues(typeof(ExplosionSize)))
                for (int variant = 0; variant < 3; variant++) Explosion(size, variant);
        }

        /// <summary>One of several variants of an explosion heard from a distance.</summary>
        public static AudioClip Explosion(ExplosionSize size, int variant)
        {
            string key = $"boom_{size}_{variant}";
            if (cache.TryGetValue(key, out var clip)) return clip;

            float seconds = size == ExplosionSize.Small ? 3.5f : size == ExplosionSize.Medium ? 5f : size == ExplosionSize.Big ? 7f : 10f;
            float boomHz = size == ExplosionSize.Small ? 62f : size == ExplosionSize.Medium ? 50f : size == ExplosionSize.Big ? 40f : 32f;
            float tail = size == ExplosionSize.Small ? 0.9f : size == ExplosionSize.Medium ? 0.62f : size == ExplosionSize.Big ? 0.45f : 0.33f;
            float muffle = size == ExplosionSize.Small ? 0.2f : 0.14f;   // one-pole low-pass on the whole sound: far away, so little treble
            clip = Make(key, seconds, 1000 + variant * 77 + (int)size * 13, boomHz, tail, muffle, size == ExplosionSize.Finale);
            cache[key] = clip;
            return clip;
        }

        static AudioClip Make(string name, float seconds, int seed, float boomHz, float tailDecay, float muffle, bool finale)
        {
            int n = (int)(Rate * seconds);
            var body = new float[n];
            var rng = new System.Random(seed);
            float White() => (float)(rng.NextDouble() * 2.0 - 1.0);

            // 1. The crack: a short burst of noise, brighter than everything else
            float crackLp = 0f;
            int crackLen = (int)(Rate * 0.18f);
            for (int i = 0; i < crackLen && i < n; i++)
            {
                float t = i / (float)Rate;
                float w = White();
                crackLp += (w - crackLp) * 0.5f;
                body[i] += (w - crackLp * 0.4f) * Mathf.Exp(-t * 32f) * 0.55f;
            }

            // 2. The boom: a sine sweeping down from about 3x the base pitch, with a second harmonic
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float f = boomHz + boomHz * 1.8f * Mathf.Exp(-t * 4f);
                phase += f / Rate * Mathf.PI * 2f;
                float attack = 1f - Mathf.Exp(-t * 90f);
                body[i] += (Mathf.Sin(phase) * Mathf.Exp(-t * (finale ? 0.55f : 1.0f)) + Mathf.Sin(phase * 2f) * 0.3f * Mathf.Exp(-t * 2.2f)) * attack * 0.95f;
            }

            // 3. The body: low-passed noise that swells and dies away
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                lp += (White() - lp) * 0.07f;
                body[i] += lp * 5f * (1f - Mathf.Exp(-t * 40f)) * Mathf.Exp(-t * 1.5f) * 0.7f;
            }

            // 4. The rumble: very low brown noise with a slow wobble, decaying over many seconds
            float brown = 0f, brownLp = 0f;
            float wobbleA = (float)rng.NextDouble() * 6.28f, wobbleB = (float)rng.NextDouble() * 6.28f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                brown = brown * 0.995f + White() * 0.045f;
                brownLp += (brown - brownLp) * 0.05f;
                float wobble = 1f + 0.45f * Mathf.Sin(t * 5.7f + wobbleA) + 0.25f * Mathf.Sin(t * 11.3f + wobbleB);
                float swell = 1f - Mathf.Exp(-t * 6f);
                body[i] += brownLp * 9f * wobble * swell * Mathf.Exp(-t * tailDecay) * 0.85f;
            }

            // 5. Falling debris: sparse clicks and crackles after the blast
            for (int i = (int)(Rate * 0.4f); i < n; i++)
            {
                float t = i / (float)Rate;
                if (rng.NextDouble() < 0.0016 * Mathf.Exp(-(t - 0.4f) * 0.5f))
                {
                    int len = (int)(Rate * (0.002f + rng.NextDouble() * 0.01f));
                    float amp = (float)(0.04 + rng.NextDouble() * 0.12);
                    for (int k = 0; k < len && i + k < n; k++) body[i + k] += White() * amp * (1f - k / (float)len);
                }
            }

            // 6. Echoes off the water and the hills: delayed, softer copies of everything after the crack
            var echoed = new float[n];
            System.Array.Copy(body, echoed, n);
            AddEcho(body, echoed, (int)(Rate * 0.31f), 0.5f);
            AddEcho(body, echoed, (int)(Rate * 0.67f), 0.32f);
            AddEcho(body, echoed, (int)(Rate * 1.15f), 0.2f);

            // Far away: round off the treble, then soft-clip so the loudest part is dense rather than harsh
            float smooth = 0f, peak = 0.0001f;
            for (int i = 0; i < n; i++)
            {
                smooth += (echoed[i] - smooth) * muffle;
                echoed[i] = smooth * 0.55f + echoed[i] * 0.45f * (i < crackLen ? 1f : 0.35f);
                peak = Mathf.Max(peak, Mathf.Abs(echoed[i]));
            }
            float norm = 1f / peak;
            int fadeOut = (int)(Rate * 0.4f);
            for (int i = 0; i < n; i++)
            {
                float x = echoed[i] * norm * 1.6f;
                x = (float)System.Math.Tanh(x) * 0.95f;
                if (i < 64) x *= i / 64f;                                  // no click at the start
                if (i > n - fadeOut) x *= (n - i) / (float)fadeOut;
                echoed[i] = x;
            }

            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(echoed, 0);
            return clip;
        }

        static void AddEcho(float[] source, float[] target, int delay, float gain)
        {
            int skip = (int)(Rate * 0.12f);   // the sharp crack does not echo, only the low sound does
            for (int i = skip; i + delay < target.Length; i++) target[i + delay] += source[i] * gain;
        }

        // ------------------------------------------------------------------ rowing

        /// <summary>A seamless loop of two oar strokes through water with water lapping under the boat.</summary>
        public static AudioClip Rowing()
        {
            const string key = "rowing";
            if (cache.TryGetValue(key, out var cached)) return cached;

            const float stroke = 2.5f;
            int n = (int)(Rate * stroke * 2f);
            var data = new float[n];
            var rng = new System.Random(4242);
            float White() => (float)(rng.NextDouble() * 2.0 - 1.0);

            // Water lapping against the hull: soft filtered noise that rises and falls slowly
            float lap = 0f, lap2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                lap += (White() - lap) * 0.05f;
                lap2 += (lap - lap2) * 0.3f;
                data[i] += lap2 * 1.6f * (0.55f + 0.35f * Mathf.Sin(t * 2.1f) + 0.2f * Mathf.Sin(t * 4.9f + 1f)) * 0.22f;
            }

            for (int s = 0; s < 2; s++)
            {
                float t0 = s * stroke + 0.05f;

                // Oarlock knock: a wooden thump and a small tick
                AddTone(data, t0, 0.09f, 150f, 0.32f, 38f);
                AddTone(data, t0 + 0.004f, 0.02f, 980f, 0.12f, 160f);

                // The blade dips in: a quick splash of mid and high noise
                AddNoiseBand(data, rng, t0 + 0.14f, 0.35f, 0.5f, 0.07f, 0.5f, 10f, 0.4f);

                // The pull: a longer swish with a gurgle, swelling then fading
                for (int i = (int)((t0 + 0.28f) * Rate); i < (int)((t0 + 1.35f) * Rate) && i < n; i++)
                {
                    float t = (i / (float)Rate) - (t0 + 0.28f);
                    float env = Mathf.Sin(Mathf.Clamp01(t / 1.07f) * Mathf.PI);
                    env = env * env;
                    float gurgle = 0.6f + 0.4f * Mathf.Sin(t * 47f + Mathf.Sin(t * 9f) * 3f);
                    data[i] += swish[(i + s * 9173) % swish.Length] * env * gurgle * 0.55f;
                }

                // The blade lifts clear: a run of drips falling back into the water
                for (int d = 0; d < 9; d++)
                {
                    float at = t0 + 1.35f + (float)rng.NextDouble() * 0.85f;
                    float hz = 900f + (float)rng.NextDouble() * 1500f;
                    AddBlip(data, at, hz, 0.1f + (float)rng.NextDouble() * 0.09f);
                }
                AddNoiseBand(data, rng, t0 + 1.3f, 0.3f, 0.35f, 0.1f, 0.6f, 9f, 0.18f);
            }

            // Make the loop seamless: blend the end into the start
            int fade = (int)(Rate * 0.2f);
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                data[n - fade + i] = Mathf.Lerp(data[n - fade + i], data[i], k);
            }

            float peak = 0.0001f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.85f;

            var clip = AudioClip.Create(key, n, 1, Rate, false);
            clip.SetData(data, 0);
            cache[key] = clip;
            return clip;
        }

        // Pre-filtered noise for the swish, built once
        static readonly float[] swish = BuildSwish();

        static float[] BuildSwish()
        {
            var rng = new System.Random(99);
            var buffer = new float[Rate];
            float a = 0f, b = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                a += (w - a) * 0.3f;
                b += (w - b) * 0.04f;
                buffer[i] = (a - b) * 1.4f;     // a band of noise: no deep rumble, no hiss
            }
            return buffer;
        }

        static void AddTone(float[] data, float start, float length, float hz, float amp, float decay)
        {
            int from = (int)(start * Rate);
            int count = (int)(length * Rate);
            for (int i = 0; i < count && from + i < data.Length; i++)
            {
                float t = i / (float)Rate;
                data[from + i] += Mathf.Sin(t * hz * Mathf.PI * 2f) * Mathf.Exp(-t * decay) * amp;
            }
        }

        static void AddBlip(float[] data, float start, float hz, float amp)
        {
            int from = (int)(start * Rate);
            int count = (int)(Rate * 0.05f);
            float phase = 0f;
            for (int i = 0; i < count && from + i < data.Length; i++)
            {
                float t = i / (float)Rate;
                phase += (hz * (1f + t * 14f)) / Rate * Mathf.PI * 2f;      // a drip rises in pitch as it plops
                data[from + i] += Mathf.Sin(phase) * Mathf.Exp(-t * 70f) * amp;
            }
        }

        static void AddNoiseBand(float[] data, System.Random rng, float start, float length, float highAlpha, float lowAlpha, float amp, float decay, float attackSeconds)
        {
            int from = (int)(start * Rate);
            int count = (int)(length * Rate);
            float a = 0f, b = 0f;
            for (int i = 0; i < count && from + i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                a += (w - a) * highAlpha;
                b += (w - b) * lowAlpha;
                float env = Mathf.Exp(-t * decay) * Mathf.Clamp01(t / Mathf.Max(0.002f, attackSeconds * 0.05f));
                data[from + i] += (a - b) * env * amp;
            }
        }
    }
}
