using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CombatStrike.AI;
using CombatStrike.Core;
using CombatStrike.Modes;
using CombatStrike.Player;
using CombatStrike.UI;
using CombatStrike.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;

namespace CombatStrike.EditorTools
{
    public static class PlayModeVerifier
    {
        private const string OutDir = "Logs/Screenshots";

        public static void RebuildAndVerifyAll()
        {
            CombatStrikeSceneBuilder.BuildAllAssetsAndScenes();
            RunVisualAndLogicVerification();
        }

        public static void RunVisualAndLogicVerification()
        {
            Directory.CreateDirectory(OutDir);
            var errors = new List<string>();
            Application.logMessageReceived += (cond, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception)
                    errors.Add($"[{type}] {cond}\n{stack}");
            };

            VerifyMainMenu(errors);
            VerifyDesertTownMatch(errors);

            string reportPath = Path.Combine(OutDir, "verification_report.txt");
            if (errors.Count == 0)
            {
                File.WriteAllText(reportPath, "PASS: 0 errors, 0 exceptions across MainMenu and Map_DesertTown.\n");
                Debug.Log("[PlayModeVerifier] PASS: 0 errors, 0 exceptions!");
            }
            else
            {
                File.WriteAllText(reportPath, "ERRORS:\n" + string.Join("\n---\n", errors));
                Debug.LogError($"[PlayModeVerifier] Found {errors.Count} errors!");
            }
        }

        private static void InvokeLifecycle(MonoBehaviour mb, string methodName)
        {
            if (mb == null) return;
            var m = mb.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            m?.Invoke(mb, null);
        }

        private static void VerifyMainMenu(List<string> errors)
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainMenu.unity", OpenSceneMode.Single);
            CheckMissingShaders("MainMenu", errors);

            var sp = UnityEngine.Object.FindAnyObjectByType<SoundPlayer>();
            var lobby = UnityEngine.Object.FindAnyObjectByType<MainLobbyController>();
            InvokeLifecycle(sp, "Awake");
            InvokeLifecycle(lobby, "Start");

            // Sample animation on Lobby SWAT Soldier so pose is active
            var swat = GameObject.Find("LobbySwatSoldier");
            if (swat != null)
            {
                var anim = swat.GetComponent<Animator>();
                if (anim != null) { anim.Rebind(); anim.Update(0.25f); }
            }
            lobby.Refresh3DSoldierWeapon();

            // 1) Capture with 7-Day Daily Reward modal open (matches 00:00!)
            var dailyModalTr = lobby.transform.Find("Canvas_MainLobby/DailyRewardModal");
            if (dailyModalTr != null) dailyModalTr.gameObject.SetActive(true);
            CaptureCameraWithOverlayCanvases(lobby.lobbyCamera, Path.Combine(OutDir, "01_lobby_daily_reward.png"), 1920, 1080);

            // 2) Close Daily Reward modal -> capture clean 3D SWAT Lobby view (matches 00:01-00:02!)
            if (dailyModalTr != null) dailyModalTr.gameObject.SetActive(false);
            CaptureCameraWithOverlayCanvases(lobby.lobbyCamera, Path.Combine(OutDir, "02_main_lobby_3d_soldier.png"), 1920, 1080);
        }

        private static void VerifyDesertTownMatch(List<string> errors)
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Map_DesertTown.unity", OpenSceneMode.Single);
            CheckMissingShaders("Map_DesertTown", errors);

            // Verify NavMesh triangulation has valid walkable polygons
            var tri = NavMesh.CalculateTriangulation();
            Debug.Log($"[PlayModeVerifier] NavMesh vertices={tri.vertices.Length}, indices={tri.indices.Length}");
            if (tri.vertices.Length < 10)
                errors.Add("NavMesh has insufficient baked geometry!");

            // Initialize runtime components to verify zero NullReferenceExceptions and capture live HUD + ViewModel
            foreach (var ca in UnityEngine.Object.FindObjectsByType<CombatActor>(FindObjectsSortMode.None))
            {
                InvokeLifecycle(ca, "Awake");
                InvokeLifecycle(ca, "OnEnable");
            }
            foreach (var ph in UnityEngine.Object.FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None))
            {
                InvokeLifecycle(ph, "Awake");
                InvokeLifecycle(ph, "Start");
            }

            var sp = UnityEngine.Object.FindAnyObjectByType<SoundPlayer>();
            InvokeLifecycle(sp, "Awake");

            var match = UnityEngine.Object.FindAnyObjectByType<CaptureTheFlagMatch>();
            InvokeLifecycle(match, "Awake");

            var wc = match.localPlayer.GetComponent<FPSWeaponController>();
            InvokeLifecycle(wc, "Awake");
            InvokeLifecycle(wc, "Start");

            var hud = UnityEngine.Object.FindAnyObjectByType<MatchHudController>();
            InvokeLifecycle(hud, "Start");

            // Render Minimap Camera first so circular minimap RenderTexture is populated!
            var mmCamGo = GameObject.Find("MinimapCamera");
            if (mmCamGo != null)
            {
                var mmFollow = mmCamGo.GetComponent<MinimapCameraFollow>();
                InvokeLifecycle(mmFollow, "LateUpdate");
                mmCamGo.GetComponent<Camera>().Render();
            }

            // Sample bot animations
            foreach (var bot in UnityEngine.Object.FindObjectsByType<TacticalBotAI>(FindObjectsSortMode.None))
            {
                if (bot.animator != null) { bot.animator.Rebind(); bot.animator.Update(0.2f); }
            }

            // 3) Capture Aerial Intro Flyover ("Loading match" — matches 00:08-00:10!)
            match.EmitFeed("PLAYER 1818 Joined the match", new Color(0.92f, 0.58f, 0.34f)); match.EmitFeed("GiganticFox Joined the match", Color.white); match.EmitFeed("<color=#48A8FF>My Birthday</color> [MCX TACTICAL] <color=#FF584D>Player 5684</color>", Color.white);
            CaptureCameraWithOverlayCanvases(match.introFlyoverCamera, Path.Combine(OutDir, "03_intro_loading_match.png"), 1920, 1080);

            // 4) Switch HUD to InProgress & capture First-Person Courtyard + Scoped Rifle ViewModel + HUD (matches 00:12-00:20!)
            if (match.introFlyoverCamera != null) match.introFlyoverCamera.gameObject.SetActive(false);
            wc.worldCamera.gameObject.SetActive(true);
            var introBox = hud.transform.Find("Canvas_MatchHUD/IntroLoadingBox");
            if (introBox != null) introBox.gameObject.SetActive(false);
            var gpHud = hud.transform.Find("Canvas_MatchHUD/GameplayHUD");
            if (gpHud != null) gpHud.gameObject.SetActive(true);

            // Position player looking toward Blue Flag glowing ring & garage doors alley
            match.localPlayer.transform.position = new Vector3(-6.5f, 0.05f, -28.5f);
            match.localPlayer.transform.rotation = Quaternion.Euler(0f, -18f, 0f);
            wc.EquipSlot(0, true);
            InvokeLifecycle(wc, "Update");
            InvokeLifecycle(hud, "Update");
            if (mmCamGo != null)
            {
                InvokeLifecycle(mmCamGo.GetComponent<MinimapCameraFollow>(), "LateUpdate");
                mmCamGo.GetComponent<Camera>().Render();
            }
            CaptureFpsCameraWithViewModelAndHud(wc.worldCamera, Path.Combine(OutDir, "04_fps_courtyard_blue_flag.png"), 1920, 1080);

            // 5) Move player inside Underpass Tunnel looking out toward sunlit archway + blue container & crates (matches 00:25-00:29!)
            match.localPlayer.transform.position = new Vector3(13.2f, 0.05f, -4.5f);
            match.localPlayer.transform.rotation = Quaternion.Euler(0f, 8f, 0f);
            if (mmCamGo != null)
            {
                InvokeLifecycle(mmCamGo.GetComponent<MinimapCameraFollow>(), "LateUpdate");
                mmCamGo.GetComponent<Camera>().Render();
            }
            CaptureFpsCameraWithViewModelAndHud(wc.worldCamera, Path.Combine(OutDir, "05_fps_underpass_tunnel.png"), 1920, 1080);
        }

        private static void CheckMissingShaders(string sceneName, List<string> errors)
        {
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    if (m.shader == null || m.shader.name.Contains("InternalErrorShader"))
                        errors.Add($"[{sceneName}] Pink/Error shader on {r.name} ({m.name})");
                }
            }
        }

        private static void CaptureCameraWithOverlayCanvases(Camera cam, string outPath, int w, int h)
        {
            if (cam == null) return;
            var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            var prevModes = new Dictionary<Canvas, RenderMode>();
            foreach (var c in canvases)
            {
                if (!c.gameObject.activeInHierarchy) continue;
                if (c.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    prevModes[c] = c.renderMode;
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = cam;
                    c.planeDistance = 0.35f;
                }
            }
            Canvas.ForceUpdateCanvases();

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prevRt = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevRt;

            SaveRtToPng(rt, outPath);
            UnityEngine.Object.DestroyImmediate(rt);

            foreach (var kv in prevModes)
                kv.Key.renderMode = kv.Value;
        }

        private static void CaptureFpsCameraWithViewModelAndHud(Camera baseCam, string outPath, int w, int h)
        {
            if (baseCam == null) return;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);

            // Render Base Camera + Stacked Overlay ViewModel Camera + HUD Canvas
            var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            var prevModes = new Dictionary<Canvas, RenderMode>();

            // Attach HUD canvas to highest camera (ViewModelCamera if present, else baseCam)
            Camera topCam = baseCam;
            var uacd = baseCam.GetComponent<UniversalAdditionalCameraData>();
            if (uacd != null && uacd.cameraStack != null && uacd.cameraStack.Count > 0 && uacd.cameraStack[0] != null)
                topCam = uacd.cameraStack[0];

            // Note: URP baseCam.Render() renders its entire cameraStack into baseCam.targetTexture automatically!
            // If HUD canvas is on baseCam at planeDistance 0.15, ViewModel overlay renders over it unless HUD is rendered after.
            var prevRt = baseCam.targetTexture;
            baseCam.targetTexture = rt;
            baseCam.Render();
            baseCam.targetTexture = prevRt;

            // Composite ScreenSpace HUD cleanly over the rendered frame using a UI-only clear-depth camera pass
            var uiCamGo = new GameObject("TempUiCaptureCam");
            var uiCam = uiCamGo.AddComponent<Camera>();
            uiCam.clearFlags = CameraClearFlags.Depth;
            uiCam.cullingMask = LayerMask.GetMask("UI");
            uiCam.orthographic = true;
            uiCam.nearClipPlane = 0.05f;
            uiCam.farClipPlane = 10f;
            var uiData = uiCamGo.AddComponent<UniversalAdditionalCameraData>();
            uiData.renderPostProcessing = false;

            foreach (var c in canvases)
            {
                if (!c.gameObject.activeInHierarchy) continue;
                if (c.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    prevModes[c] = c.renderMode;
                    SetLayerRecursive(c.gameObject, LayerMask.NameToLayer("UI"));
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = uiCam;
                    c.planeDistance = 1.0f;
                }
            }
            Canvas.ForceUpdateCanvases();

            // Read pixels from baseCam RT, render UI into transparent RT, alpha-blend over base!
            var texBase = ReadRtPixels(rt);
            var rtUi = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            uiCam.clearFlags = CameraClearFlags.SolidColor;
            uiCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            uiCam.targetTexture = rtUi;
            uiCam.Render();
            var texUi = ReadRtPixels(rtUi);

            Color[] pBase = texBase.GetPixels();
            Color[] pUi = texUi.GetPixels();
            for (int i = 0; i < pBase.Length; i++)
            {
                float a = pUi[i].a;
                if (a > 0.004f)
                {
                    pBase[i].r = pUi[i].r * a + pBase[i].r * (1f - a);
                    pBase[i].g = pUi[i].g * a + pBase[i].g * (1f - a);
                    pBase[i].b = pUi[i].b * a + pBase[i].b * (1f - a);
                    pBase[i].a = 1f;
                }
            }
            texBase.SetPixels(pBase);
            texBase.Apply();
            File.WriteAllBytes(outPath, texBase.EncodeToPNG());

            foreach (var kv in prevModes)
                kv.Key.renderMode = kv.Value;

            UnityEngine.Object.DestroyImmediate(uiCamGo);
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(rtUi);
            UnityEngine.Object.DestroyImmediate(texBase);
            UnityEngine.Object.DestroyImmediate(texUi);
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (layer < 0) return;
            go.layer = layer;
            foreach (Transform t in go.transform)
                SetLayerRecursive(t.gameObject, layer);
        }

        private static Texture2D ReadRtPixels(RenderTexture rt)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        private static void SaveRtToPng(RenderTexture rt, string outPath)
        {
            var tex = ReadRtPixels(rt);
            tex.SetPixels(ForceOpaqueAlpha(tex.GetPixels()));
            tex.Apply();
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static Color[] ForceOpaqueAlpha(Color[] px)
        {
            for (int i = 0; i < px.Length; i++) px[i].a = 1f;
            return px;
        }
    }
}
