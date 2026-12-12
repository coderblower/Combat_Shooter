using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CombatStrike.Modes;
using CombatStrike.Player;
using CombatStrike.UI;
using CombatStrike.Weapons;
using UnityEngine;

namespace CombatStrike.Core
{
    /// <summary>
    /// Optional automated end-to-end smoke test activated ONLY when launched with `--autotest-screenshots <dir>`.
    /// Captures real GPU PlayMode screenshots across MainMenu and Map_DesertTown and verifies 0 runtime errors.
    /// </summary>
    public class AutoPlaySmokeTester : MonoBehaviour
    {
        private string _outDir;
        private readonly List<string> _errors = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CheckAutoTestBoot()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--autotest-screenshots")
                {
                    if (FindAnyObjectByType<AutoPlaySmokeTester>() != null) return;
                    var go = new GameObject("AutoPlaySmokeTester");
                    DontDestroyOnLoad(go);
                    var tester = go.AddComponent<AutoPlaySmokeTester>();
                    tester._outDir = args[i + 1];
                    return;
                }
            }
        }

        private void Awake()
        {
            Application.logMessageReceived += HandleLog;
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= HandleLog;
        }

        private void HandleLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception)
                _errors.Add($"[{type}] {condition}\n{stackTrace}");
        }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(_outDir);
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);

            // Wait for MainMenu to settle & Animator to pose SWAT soldier
            yield return new WaitForSeconds(0.75f);

            var lobby = FindAnyObjectByType<MainLobbyController>();
            if (lobby != null)
            {
                var dailyModal = lobby.transform.Find("Canvas_MainLobby/DailyRewardModal");
                if (dailyModal != null) dailyModal.gameObject.SetActive(true);
                yield return new WaitForEndOfFrame();
                Capture("01_live_daily_reward.png");
                yield return new WaitForSeconds(0.25f);

                if (dailyModal != null) dailyModal.gameObject.SetActive(false);
                yield return new WaitForSeconds(0.25f);
                yield return new WaitForEndOfFrame();
                Capture("02_live_lobby_soldier.png");
                yield return new WaitForSeconds(0.2f);

                // Open Arsenal briefly
                var arsenalBtn = lobby.transform.Find("Canvas_MainLobby/BtnArsenal")?.GetComponent<UnityEngine.UI.Button>();
                arsenalBtn?.onClick.Invoke();
                yield return new WaitForSeconds(0.25f);
                yield return new WaitForEndOfFrame();
                Capture("03_live_arsenal.png");
                yield return new WaitForSeconds(0.2f);

                var arsenalModal = lobby.transform.Find("Canvas_MainLobby/ArsenalModal");
                if (arsenalModal != null) arsenalModal.gameObject.SetActive(false);

                // Click PLAY to transition into Map_DesertTown!
                lobby.StartMatchTransition();
            }

            // Wait until Map_DesertTown loads and CaptureTheFlagMatch initializes
            float timeout = 15f;
            while (CaptureTheFlagMatch.Instance == null && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }

            yield return new WaitForSeconds(0.6f);
            yield return new WaitForEndOfFrame();
            Capture("04_live_loading_match_flyover.png");

            // Wait for IntroFlyover to finish and live FPS 5v5 match to start!
            timeout = 10f;
            while (CaptureTheFlagMatch.Instance != null && CaptureTheFlagMatch.Instance.Phase != MatchPhase.InProgress && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }

            yield return new WaitForSeconds(0.9f);
            var match = CaptureTheFlagMatch.Instance;
            if (match != null && match.localPlayer != null)
            {
                // View 1: Blue Courtyard looking toward glowing Blue Flag Ring & Twin Garage Doors + live Bots!
                var cc = match.localPlayer.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                match.localPlayer.transform.position = new Vector3(-6.2f, 0.05f, -29.2f);
                match.localPlayer.GetComponent<PlayerLook>()?.SetYawPitch(-14f, 2f);
                if (cc != null) cc.enabled = true;

                yield return new WaitForSeconds(0.35f);
                yield return new WaitForEndOfFrame();
                Capture("05_live_fps_courtyard_hud.png");

                // View 2: Underpass Tunnel looking past Blue Container, Crates & Ladders toward sunlit exit!
                if (cc != null) cc.enabled = false;
                match.localPlayer.transform.position = new Vector3(13.2f, 0.05f, -4.5f);
                match.localPlayer.GetComponent<PlayerLook>()?.SetYawPitch(8f, 0f);
                if (cc != null) cc.enabled = true;

                yield return new WaitForSeconds(0.35f);
                yield return new WaitForEndOfFrame();
                Capture("06_live_fps_tunnel_combat.png");
            }

            yield return new WaitForSeconds(0.3f);

            string report = _errors.Count == 0
                ? $"PASS: 0 runtime errors, 0 exceptions. ActiveActors={(CombatActor.ActiveActors.Count)}\n"
                : "ERRORS:\n" + string.Join("\n---\n", _errors);
            File.WriteAllText(Path.Combine(_outDir, "live_play_report.txt"), report);

            Application.Quit(_errors.Count == 0 ? 0 : 2);
        }

        private void Capture(string fileName)
        {
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex != null)
            {
                File.WriteAllBytes(Path.Combine(_outDir, fileName), tex.EncodeToPNG());
                Destroy(tex);
            }
        }
    }
}

