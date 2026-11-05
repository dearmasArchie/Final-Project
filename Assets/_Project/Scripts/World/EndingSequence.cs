using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SignalLost
{
    /// <summary>
    /// Everything between the Titan's death and the Victory screen. When the Titan falls, OVERSEER speaks its last words and the
    /// lights flicker (OnBossDefeated). Boarding the boat starts the departure: fade to black, the boat pulls away from the pier as the
    /// storm clears, Dr. Reyes calls over the radio, the player looks back and the island's reactor blows up in slow motion, then
    /// epilogue text pages play and the Victory screen opens. Esc skips the ride. Built at runtime, so no scene setup is needed.
    /// </summary>
    public class EndingSequence : MonoBehaviour
    {
        static readonly string[] EpiloguePages =
        {
            "Your signal reached the mainland.\n<size=60%>The coast guard reached Outpost 14 at dawn.\nThey found the defense grid dark and the island silent.</size>",
            "Dr. Reyes made a full recovery.\n<size=60%>He told investigators everything about OVERSEER\nand the energy weapon program.</size>",
            "The program was shut down.\n<size=60%>The records were sealed.\nThe official report blames a lightning strike.</size>",
            "You told them what really happened.\n<size=60%>Some people listened.</size>",
            "<color=#FF5A4A>SIGNAL LOST</color>",
        };

        const float RideSeconds = 25f;
        const float ApocalypseStart = 8f;   // earliest ride time the island starts to blow up
        const float LookBackStart = 2f;     // the camera drifts toward the island between these two times,
        const float LookBackEnd = 8f;       // then the player can look around freely
        const float MaxBoatSpeed = 6f;
        const float LookSpeed = 0.1f;   // degrees per mouse pixel at sensitivity 1, same as FirstPersonController

        public static bool Running { get; private set; }

        static EndingSequence instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ResetStatics()
        {
            instance = null;
            Running = false;
        }

        static EndingSequence Get()
        {
            if (instance == null) instance = new GameObject("EndingSequence").AddComponent<EndingSequence>();
            return instance;
        }

        /// <summary>The Titan just died: OVERSEER's last words over the HUD radio, with the lights flickering out and back.</summary>
        public static void OnBossDefeated()
        {
            var ending = Get();
            ending.overseer = ending.StartCoroutine(ending.OverseerLastWords());
        }

        /// <summary>The player boarded the boat: play the departure, then the epilogue, then the Victory screen.</summary>
        public static void Begin(Transform boat)
        {
            if (Running) return;
            var ending = Get();
            Running = true;
            ending.StartCoroutine(ending.Depart(boat));
        }

        void OnDestroy()
        {
            if (instance != this) return;
            instance = null;
            Running = false;
        }

        // ------------------------------------------------------------------ OVERSEER

        Coroutine overseer;

        IEnumerator OverseerLastWords()
        {
            yield return new WaitForSeconds(6.5f); // lets Dr. Reyes finish his "come back for me" line first
            var hud = HUDController.Instance;
            if (hud == null) yield break;
            string[] lines =
            {
                "PURGE PROTOCOL... INTERRUPTED.",
                "I WAS BUILT TO PROTECT THIS ISLAND... EVERY LIVING THING ON IT...",
                "PROTECT... PROTECT... PRO—",
            };
            for (int i = 0; i < lines.Length; i++)
            {
                Sfx.Play2D("radio_static");
                hud.ShowRadio("OVERSEER", lines[i], 3.4f);
                if (i == lines.Length - 1) StartCoroutine(FlickerLights());
                yield return new WaitForSeconds(3.6f);
            }
        }

        IEnumerator FlickerLights()
        {
            var lights = FindObjectsByType<Light>()
                .Where(l => l.enabled && l.type != LightType.Directional && l.GetComponent<ExplosionFlash>() == null).ToList();
            for (int i = 0; i < 7; i++)
            {
                foreach (var l in lights) if (l != null) l.enabled = false;
                yield return new WaitForSeconds(Random.Range(0.07f, 0.14f));
                foreach (var l in lights) if (l != null) l.enabled = true;
                yield return new WaitForSeconds(Random.Range(0.1f, 0.25f));
            }
        }

        // ------------------------------------------------------------------ departure

        Image fade;
        GameObject subtitlePanel;
        TMP_Text subtitleSpeaker, subtitleLine;
        float subtitleHideTime;
        TMP_FontAsset font;

        IEnumerator Depart(Transform boat)
        {
            if (overseer != null) StopCoroutine(overseer);
            GameManager.Instance.EndRun();   // the purge timer must not run out during the ride
            MusicManager.SetMuted(true);     // no music on the water: just the oars and, later, the island going up
            MenuController.InputCaptured = true;
            foreach (var enemy in EnemyAI.All.ToArray()) if (enemy != null) enemy.gameObject.SetActive(false);

            // The interaction cube is scaled (3 x 2 x 8), which would shear anything parented to it, so the ride uses an unscaled
            // root that starts where the boat is
            var ride = new GameObject("BoatRide").transform;
            ride.SetPositionAndRotation(boat.position, boat.rotation);
            boat = ride;

            var player = GameObject.FindGameObjectWithTag("Player");
            var hud = HUDController.Instance;
            font = hud != null ? hud.GetComponentInChildren<TMP_Text>(true).font : null;
            BuildOverlay();
            if (player != null && player.TryGetComponent<FirstPersonController>(out var walker)) walker.ResetCrouch();
            LockPlayer(player, true);

            yield return Fade(1f, 0.8f);
            if (hud != null) hud.SetVisible(false);
            SynthSfx.Prewarm();              // build the ending's sounds while the screen is black
            var model = GameObject.Find("ExtractionBoat_Model");   // the visible hull is a separate object, so it rides along with the boat
            if (model != null) model.transform.SetParent(boat, true);
            PlaceOnBoat(player.transform, boat);
            StormController.Calm = true;     // the storm blows over while the boat leaves
            yield return new WaitForSecondsRealtime(0.4f);
            StartCoroutine(Fade(0f, 1.4f));
            var rowing = StartRowing();

            // Where the radio tower is, for the look-back and the explosions
            Bounds tower = FindTowerBounds(boat.position);
            Vector3 towerBase = new Vector3(tower.center.x, tower.min.y, tower.center.z);
            float towerHeight = Mathf.Max(8f, tower.size.y);

            // The boat is moored bow-first toward the island, so it makes a wide U-turn (clockwise, away from the pier)
            // and then sails straight out to sea, away from the tower
            Vector3 away = boat.position - tower.center;
            away.y = 0f;
            float awayYaw = Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg;
            float startYaw = boat.eulerAngles.y;
            float totalTurn = Mathf.Repeat(awayYaw - startYaw, 360f);   // clockwise degrees to face away from the island
            float yaw = startYaw, turned = 0f;

            // The camera turns slowly toward the island on its own, then the player gets the mouse back (movement stays locked)
            var reader = player.GetComponent<PlayerInputReader>();
            var cam = Camera.main;
            Transform pivot = cam != null ? cam.transform : null;   // the player's camera is its own pitch pivot (see FirstPersonController)
            float pitch = pivot != null ? Mathf.DeltaAngle(0f, pivot.localEulerAngles.x) : 0f;

            IslandApocalypse apocalypse = null;
            float apocalypseStart = 0f;
            bool reactorLineSaid = false;
            var events = new List<(float time, System.Action action)>
            {
                (3f, () => Say("DR. REYES", RescueReyes.Carrying
                    ? "You came back for me... Thank you. I thought the Purge would get me before the boat did."
                    : "Signal confirmed – the coast guard is on its way. They'll pick me up too, so don't you dare turn back for me.", 5.5f)),
                (18.5f, () => Say("DR. REYES", RescueReyes.Carrying ? "You got us both out. I won't forget this." : "You got us all out. Thank you... I won't forget this.", 4.5f)),
            };

            float t = 0f;
            int next = 0;
            bool skip = false;
            while (t < RideSeconds && !skip)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                while (next < events.Count && events[next].time <= t) events[next++].action();

                // The island only goes up once the player is on the boat and the screen has faded in
                if (apocalypse == null && t >= ApocalypseStart && player.transform.parent == boat && fade.color.a < 0.05f)
                {
                    apocalypse = IslandApocalypse.Begin(transform, towerBase, towerHeight);
                    apocalypseStart = t;
                }
                if (apocalypse != null && !reactorLineSaid && t >= apocalypseStart + 1.5f)
                {
                    reactorLineSaid = true;
                    Say("DR. REYES", "That's the reactor going. OVERSEER was never evil – the lightning broke it, and it kept protecting us until nothing was left to protect.", 6.5f);
                }

                float speed = Mathf.Min(MaxBoatSpeed, 1f + t * 1.2f);
                float turnRate = Mathf.Min(35f, t * 25f);                 // degrees per second, eased in
                float step = Mathf.Min(turnRate * Time.deltaTime, totalTurn - turned);
                turned += step;
                yaw += step;
                boat.position += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * speed * Time.deltaTime;
                boat.rotation = Quaternion.Euler(Mathf.Sin(t * 1.3f) * 0.8f, yaw, Mathf.Sin(t * 1.7f) * 1.2f);

                if (t >= LookBackStart && t < LookBackEnd)
                {
                    // Slow turn toward the tower, even though the boat is still turning under the player
                    Vector3 flat = tower.center - player.transform.position;
                    float rampUp = Mathf.SmoothStep(0f, 1f, (t - LookBackStart) / 2f);
                    float k = 1f - Mathf.Exp(-1.6f * rampUp * dt);
                    if (flat.sqrMagnitude > 1f)
                    {
                        flat.y = 0f;
                        player.transform.rotation = Quaternion.Slerp(player.transform.rotation, Quaternion.LookRotation(flat.normalized, Vector3.up), k);
                        float wanted = Mathf.Clamp(-Mathf.Atan2(tower.center.y - player.transform.position.y, flat.magnitude) * Mathf.Rad2Deg, -25f, 5f);
                        pitch = Mathf.Lerp(pitch, wanted, k);
                        if (pivot != null) pivot.localEulerAngles = new Vector3(pitch, 0f, 0f);
                    }
                }
                else if (t >= LookBackEnd && reader != null)
                {
                    Vector2 look = reader.Look.ReadValue<Vector2>() * LookSpeed * PlayerPrefs.GetFloat(FirstPersonController.SensitivityKey, 1f);
                    player.transform.Rotate(0f, look.x, 0f);
                    pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
                    if (pivot != null) pivot.localEulerAngles = new Vector3(pitch, 0f, 0f);
                }

                if (subtitlePanel.activeSelf && Time.unscaledTime >= subtitleHideTime) subtitlePanel.SetActive(false);
                var keyboard = Keyboard.current;
                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) skip = true;
                yield return null;
            }

            if (apocalypse != null) apocalypse.Stop();
            StartCoroutine(FadeOutRowing(rowing));
            Time.timeScale = 1f;
            subtitlePanel.SetActive(false);
            yield return Fade(1f, 1.5f);

            var done = false;
            IntroSequence.Show(font, EpiloguePages, () => done = true);
            yield return new WaitUntil(() => done);

            // Back to a normal screen state and hand over to the Victory screen
            if (hud != null) hud.SetVisible(true);
            MusicManager.SetMuted(false);
            MenuController.InputCaptured = false;
            if (fade != null) Destroy(fade.transform.parent.gameObject);
            MenuController.Instance.ShowVictory();
        }

        /// <summary>The boat moves by oars: a seamless loop of strokes and water under the hull, fading in as the screen does.</summary>
        AudioSource StartRowing()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = SynthSfx.Rowing();
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.outputAudioMixerGroup = Sfx.Library != null ? Sfx.Library.sfxGroup : null;
            source.Play();
            StartCoroutine(FadeVolume(source, 0.55f, 2.5f));
            return source;
        }

        IEnumerator FadeOutRowing(AudioSource source)
        {
            if (source == null) yield break;
            yield return FadeVolume(source, 0f, 1.2f);
            Destroy(source);
        }

        static IEnumerator FadeVolume(AudioSource source, float to, float seconds)
        {
            float from = source.volume;
            for (float t = 0f; t < seconds && source != null; t += Time.unscaledDeltaTime)
            {
                source.volume = Mathf.Lerp(from, to, t / seconds);
                yield return null;
            }
            if (source != null) source.volume = to;
        }

        static void LockPlayer(GameObject player, bool locked)
        {
            if (player == null) return;
            foreach (var behaviour in player.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour is FirstPersonController || behaviour is PlayerInteraction || behaviour is ArcPistol || behaviour is FallRecovery)
                    behaviour.enabled = !locked;
            }
            if (player.TryGetComponent<CharacterController>(out var controller)) controller.enabled = !locked;
        }

        // Spots inside the boat model's cockpit, in the boat's own space (measured from the Boat_02 mesh): the cockpit floor
        // is open between two thwarts (seats), the bow is a closed deck, so the player stands on the floor and Dr. Reyes
        // sits on the aft thwart facing the bow with his legs toward the player.
        static readonly Vector3 PlayerSpot = new Vector3(0f, -0.47f, 0.15f);
        static readonly Vector3 ReyesSpot = new Vector3(0f, -0.19f, -1.5f);

        /// <summary>Puts the player in the boat's cockpit and makes them ride along with the boat.</summary>
        static void PlaceOnBoat(Transform player, Transform boat)
        {
            player.position = boat.TransformPoint(PlayerSpot) + Vector3.up * 0.05f;
            player.rotation = Quaternion.LookRotation(-boat.forward, Vector3.up);   // facing the stern, toward Dr. Reyes
            player.SetParent(boat, true);

            // Dr. Reyes, if carried, sits on the aft thwart facing the bow
            RescueReyes.SeatOnBoat(boat, boat.TransformPoint(ReyesSpot), boat.forward);
        }

        static Bounds FindTowerBounds(Vector3 fallback)
        {
            foreach (var name in new[] { "RadioTowerModel", "RadioTower" })
            {
                var tower = FindObjectsByType<Transform>(FindObjectsInactive.Include).FirstOrDefault(tr => tr.name == name);
                if (tower == null) continue;
                var renderers = tower.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) continue;
                Bounds b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                return b;
            }
            return new Bounds(fallback + Vector3.left * 150f + Vector3.up * 10f, new Vector3(4f, 20f, 4f));
        }

        // ------------------------------------------------------------------ overlay (fade + subtitles)

        void Say(string speaker, string line, float seconds)
        {
            if (!RescueReyes.Carrying) Sfx.Play2D("radio_static");   // with Dr. Reyes on board he speaks in person, not by radio
            subtitlePanel.SetActive(true);
            subtitleSpeaker.text = speaker;
            subtitleLine.text = line;
            subtitleHideTime = Time.unscaledTime + seconds;
        }

        IEnumerator Fade(float to, float seconds)
        {
            float from = fade.color.a;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                SetFade(Mathf.Lerp(from, to, t / seconds));
                yield return null;
            }
            SetFade(to);
        }

        void SetFade(float alpha) => fade.color = new Color(0f, 0f, 0f, alpha);

        void BuildOverlay()
        {
            var canvasGo = new GameObject("EndingOverlay", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var black = new GameObject("Fade", typeof(RectTransform), typeof(Image));
            black.transform.SetParent(canvasGo.transform, false);
            var rt = black.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            fade = black.GetComponent<Image>();
            fade.raycastTarget = false;
            SetFade(0f);

            subtitlePanel = new GameObject("Subtitles", typeof(RectTransform), typeof(Image));
            subtitlePanel.transform.SetParent(canvasGo.transform, false);
            var panel = subtitlePanel.GetComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.2f, 0.07f);
            panel.anchorMax = new Vector2(0.8f, 0.22f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            var bg = subtitlePanel.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.6f);
            bg.raycastTarget = false;

            subtitleSpeaker = MakeText(subtitlePanel.transform, "Speaker", 26, new Vector2(0.03f, 0.62f), new Vector2(0.97f, 0.95f));
            subtitleSpeaker.color = new Color(0.45f, 0.9f, 1f);
            subtitleLine = MakeText(subtitlePanel.transform, "Line", 30, new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.65f));
            subtitlePanel.SetActive(false);

            var hint = MakeText(canvasGo.transform, "SkipHint", 22, new Vector2(0.55f, 0.02f), new Vector2(0.98f, 0.06f));
            hint.alignment = TextAlignmentOptions.Right;
            hint.color = new Color(1f, 1f, 1f, 0.4f);
            hint.text = "Esc to skip";
        }

        TMP_Text MakeText(Transform parent, string name, float size, Vector2 min, Vector2 max)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var text = go.GetComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Left;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }
    }
}
