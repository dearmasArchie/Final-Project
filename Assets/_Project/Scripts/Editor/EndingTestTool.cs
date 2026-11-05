using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SignalLost
{
    /// <summary>
    /// Tools > Signal Lost > Test Ending: opens IslandExterior, starts Play mode, marks the Titan as defeated and puts the player on
    /// the safe room next to Dr. Reyes, so the rescue and ending can be played without the rest of the game.
    /// </summary>
    [InitializeOnLoad]
    public static class EndingTestTool
    {
        const string ActiveKey = "SignalLost.EndingTest.Active";
        static float startTime;

        static EndingTestTool()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("Tools/Signal Lost/Test Ending")]
        static void Run()
        {
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            EditorSceneManager.SaveOpenScenes();
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/IslandExterior.unity");
            SessionState.SetBool(ActiveKey, true);
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(ActiveKey, false)) return;
            SessionState.SetBool(ActiveKey, false);
            startTime = (float)EditorApplication.timeSinceStartup;
            EditorApplication.update += WaitThenSetUp;
        }

        static void WaitThenSetUp()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= WaitThenSetUp; return; }
            if (EditorApplication.timeSinceStartup - startTime < 1.5f) return;   // let the scene and player finish starting
            EditorApplication.update -= WaitThenSetUp;

            var gm = GameManager.Instance;
            var player = GameObject.FindGameObjectWithTag("Player");
            if (gm == null || player == null) { Debug.LogWarning("Test Ending: no GameManager or player found."); return; }

            gm.MarkCleared(WaveSpawner.CompletedId);
            gm.MarkCleared(BossController.DefeatedId);
            var boss = Object.FindAnyObjectByType<BossController>();
            if (boss != null) Object.Destroy(boss.gameObject);
            ObjectiveManager.RefreshNow();

            // Next to Dr. Reyes in the safe room (walk him to the boat), or on the pier if he isn't in the scene
            var reyes = GameObject.Find("Dr_Reyes");
            Vector3 spot = reyes != null ? reyes.transform.position + new Vector3(2f, 0f, -1f) : new Vector3(150f, 6f, 20.5f);
            if (Physics.Raycast(spot + Vector3.up * 20f, Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore)) spot = hit.point + Vector3.up * 0.1f;
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            Quaternion facing = reyes != null ? Quaternion.LookRotation(Vector3.ProjectOnPlane(reyes.transform.position - spot, Vector3.up), Vector3.up) : Quaternion.Euler(0f, 90f, 0f);
            player.transform.SetPositionAndRotation(spot, facing);
            if (controller != null) controller.enabled = true;

            EndingSequence.OnBossDefeated();
            Debug.Log("Test Ending ready: the Titan is defeated. Pick up Dr. Reyes (E), carry him to the boat and press E there.");
        }
    }
}
