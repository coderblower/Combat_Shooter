using System.Collections.Generic;
using System.IO;
using CombatStrike.AI;
using CombatStrike.Core;
using CombatStrike.Modes;
using CombatStrike.Player;
using CombatStrike.UI;
using CombatStrike.Weapons;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace CombatStrike.EditorTools
{
    public static class CombatStrikeSceneBuilder
    {
        private const string MatDir = "Assets/_Project/Art/Materials";
        private const string PrefabDir = "Assets/_Project/Prefabs";
        private const string SoDir = "Assets/_Project/ScriptableObjects";
        private const string SceneDir = "Assets/_Project/Scenes";

        private class BuiltAssets
        {
            public Material sandMat, wallMat, greenWallMat, concreteMat, crateMat, planksMat, blueContainerMat, garageDoorMat, blueBarrelMat;
            public Material blueFlagMat, redFlagMat, blueRingMat, redRingMat;
            public Material minimapWallMat, minimapBlueMat, minimapRedMat, minimapFlagBlueMat, minimapFlagRedMat;
            public Material tracerMat, decalMat, sleeveMat, gloveMat, darkMetalMat;
            public Material swatBodyMat, swatHeadMat;

            public AnimatorController botAnimator;
            public AnimatorController lobbyAnimator;

            public GameObject bulletDecalPrefab;
            public FragGrenade grenadePrefab;
            public AudioBank audioBank;
            public WeaponConfig wcMcx, wcAr01, wcAkm, wcHandgun;
            public UiSpriteCatalog spriteCatalog;
            public RenderTexture minimapRt;
        }

        private const string DesertTownScenePath = SceneDir + "/Map_DesertTown.unity";

        [MenuItem("CombatStrike/Build All Assets & Scenes")]
        public static void BuildAllAssetsAndScenes()
        {
            BuildAllAssetsAndScenesInternal(forceRebuildDesertTown: false);
        }

        [MenuItem("CombatStrike/Danger Zone/Force Rebuild Map_DesertTown (Overwrites Manual Edits)")]
        public static void ForceRebuildDesertTownScene()
        {
            if (Application.isBatchMode)
            {
                Debug.LogWarning("[CombatStrikeSceneBuilder] ForceRebuildDesertTownScene blocked in batchmode to protect manual edits.");
                return;
            }

            bool confirmed = EditorUtility.DisplayDialog(
                "Overwrite Map_DesertTown.unity?",
                "This will permanently overwrite Assets/_Project/Scenes/Map_DesertTown.unity with the procedurally generated scene and ERASE any manual level design edits.\n\nAre you sure you want to continue?",
                "Overwrite Map_DesertTown",
                "Cancel");

            if (!confirmed)
            {
                Debug.Log("[CombatStrikeSceneBuilder] Force rebuild of Map_DesertTown.unity cancelled by user.");
                return;
            }

            BuildAllAssetsAndScenesInternal(forceRebuildDesertTown: true);
        }

        private static void BuildAllAssetsAndScenesInternal(bool forceRebuildDesertTown)
        {
            EnsureDirs();
            ConfigureUrpRenderPipeline();
            PlayerSettings.companyName = "TacticalOps Studio";
            PlayerSettings.productName = "Combat Strike";
            PlayerSettings.runInBackground = true;

            var a = new BuiltAssets();
            EnsureSwatHumanoidAndTextures(a);
            BuildMaterials(a);
            BuildAnimators(a);
            BuildAudioAndWeapons(a);
            BuildMainMenuScene(a);

            if (forceRebuildDesertTown || !File.Exists(DesertTownScenePath))
            {
                BuildDesertTownMatchScene(a);
            }
            else
            {
                Debug.Log("[CombatStrikeSceneBuilder] Protected manual map: skipped rebuilding existing " + DesertTownScenePath + ". Use 'CombatStrike/Danger Zone/Force Rebuild Map_DesertTown (Overwrites Manual Edits)' to overwrite intentionally.");
            }

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(SceneDir + "/MainMenu.unity", true),
                new EditorBuildSettingsScene(DesertTownScenePath, true)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CombatStrikeSceneBuilder] BuildAllAssetsAndScenes completed!");
        }

        public static void BuildAllAndLinuxPlayer()
        {
            BuildAllAssetsAndScenes();
            BuildLinuxStandalone();
        }

        [MenuItem("CombatStrike/Build Linux Standalone Player")]
        public static void BuildLinuxStandalone()
        {
            string outDir = "Builds/Linux";
            Directory.CreateDirectory(outDir);
            string exePath = Path.Combine(outDir, "CombatStrike.x86_64");

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { SceneDir + "/MainMenu.unity", SceneDir + "/Map_DesertTown.unity" },
                locationPathName = exePath,
                target = BuildTarget.StandaloneLinux64,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
                Debug.Log($"[CombatStrikeSceneBuilder] Linux Build SUCCEEDED: {exePath} ({report.summary.totalSize / (1024 * 1024)} MB)");
            else
                Debug.LogError($"[CombatStrikeSceneBuilder] Linux Build FAILED: {report.summary.result} (errors: {report.summary.totalErrors})");
        }

        [MenuItem("CombatStrike/Build WebGL Player (Builds/WebGL)")]
        public static void BuildWebGLPlayer()
        {
            string outDir = "Builds/WebGL";
            Directory.CreateDirectory(outDir);

            PlayerSettings.runInBackground = true;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.decompressionFallback = false;

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { SceneDir + "/MainMenu.unity", DesertTownScenePath },
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
                Debug.Log($"[CombatStrikeSceneBuilder] WebGL Build SUCCEEDED: {outDir} ({report.summary.totalSize / (1024 * 1024)} MB)");
            else
                Debug.LogError($"[CombatStrikeSceneBuilder] WebGL Build FAILED: {report.summary.result} (errors: {report.summary.totalErrors})");
        }

        public static void BuildLinuxAndWebGLPlayers()
        {
            BuildLinuxStandalone();
            BuildWebGLPlayer();
        }

        private static void EnsureDirs()
        {
            string[] dirs = { MatDir, PrefabDir, PrefabDir + "/Weapons", SoDir, SceneDir };
            foreach (var d in dirs)
                Directory.CreateDirectory(d);
        }

        private static void ConfigureUrpRenderPipeline()
        {
            var pcRp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            if (pcRp != null)
            {
                GraphicsSettings.defaultRenderPipeline = pcRp;
                int curQ = QualitySettings.GetQualityLevel();
                for (int i = 0; i < QualitySettings.names.Length; i++)
                {
                    QualitySettings.SetQualityLevel(i, false);
                    QualitySettings.renderPipeline = pcRp;
                }
                QualitySettings.SetQualityLevel(curQ, false);
            }
        }

        private static void EnsureSwatHumanoidAndTextures(BuiltAssets a)
        {
            const string swatDir = "Assets/_Project/Art/Characters/Swat";
            const string texDir = swatDir + "/Textures";
            Directory.CreateDirectory(texDir);

            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { swatDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".fbx")) continue;
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi == null) continue;

                bool isSwatMesh = path.EndsWith("Swat.fbx");
                bool dirty = false;

                if (mi.animationType != ModelImporterAnimationType.Human || mi.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
                {
                    mi.animationType = ModelImporterAnimationType.Human;
                    mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    dirty = true;
                }

                if (!isSwatMesh)
                {
                    if (mi.materialImportMode != ModelImporterMaterialImportMode.None)
                    {
                        mi.materialImportMode = ModelImporterMaterialImportMode.None;
                        dirty = true;
                    }
                    var clips = mi.defaultClipAnimations;
                    if (clips != null && clips.Length > 0)
                    {
                        bool loop = !(path.Contains("Death") || path.Contains("Reload"));
                        for (int i = 0; i < clips.Length; i++)
                        {
                            clips[i].loopTime = loop;
                            clips[i].lockRootRotation = true;
                            clips[i].lockRootHeightY = true;
                            clips[i].lockRootPositionXZ = true;
                            clips[i].keepOriginalOrientation = true;
                            clips[i].keepOriginalPositionY = true;
                            clips[i].keepOriginalPositionXZ = true;
                        }
                        mi.clipAnimations = clips;
                        dirty = true;
                    }
                }
                else
                {
                    if (Directory.GetFiles(texDir, "*.png").Length == 0)
                    {
                        mi.ExtractTextures(texDir);
                        AssetDatabase.Refresh();
                    }
                }

                if (dirty) mi.SaveAndReimport();
            }

            // Build URP Lit materials for SWAT body & helmet/head from extracted textures
            string bodyDiff = null, bodyNrm = null, headDiff = null, headNrm = null;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { texDir }))
            {
                string tp = AssetDatabase.GUIDToAssetPath(guid);
                string low = tp.ToLowerInvariant();
                if (low.Contains("normal"))
                {
                    var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
                    if (ti != null && ti.textureType != TextureImporterType.NormalMap)
                    {
                        ti.textureType = TextureImporterType.NormalMap;
                        ti.SaveAndReimport();
                    }
                    if (low.Contains("head") || low.Contains("helmet")) headNrm = tp;
                    else bodyNrm = tp;
                }
                else if (low.Contains("diffuse") || low.Contains("albedo") || !low.Contains("gloss") && !low.Contains("spec"))
                {
                    if (low.Contains("head") || low.Contains("helmet")) headDiff = tp;
                    else if (bodyDiff == null) bodyDiff = tp;
                }
            }

            Color desertCamoTint = new Color(0.92f, 0.88f, 0.80f, 1f);
            a.swatBodyMat = CreateOrUpdateLitMat("Mat_SwatBody", desertCamoTint, bodyDiff, bodyNrm, Vector2.one, 0.22f, 0.05f);
            a.swatHeadMat = CreateOrUpdateLitMat("Mat_SwatHead", desertCamoTint, headDiff ?? bodyDiff, headNrm ?? bodyNrm, Vector2.one, 0.25f, 0.08f);
        }

        private static void ApplySwatMaterials(GameObject swatInstance, BuiltAssets a)
        {
            foreach (var smr in swatInstance.GetComponentsInChildren<Renderer>(true))
            {
                var mats = smr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string mn = mats[i] != null ? mats[i].name.ToLowerInvariant() : "";
                    mats[i] = mn.Contains("head") ? a.swatHeadMat : a.swatBodyMat;
                }
                smr.sharedMaterials = mats;
            }
        }

        private static Transform AttachAlignedRifleSocket(GameObject soldierInstance, Animator anim)
        {
            if (anim == null) return null;
            var sock = new GameObject("WeaponSocket");
            sock.transform.SetParent(soldierInstance.transform, false);
            sock.transform.localPosition = new Vector3(0.15f, 1.25f, 0.25f);

            var aligner = soldierInstance.AddComponent<HumanoidTwoHandWeaponAligner>();
            aligner.animator = anim;
            aligner.weaponSocket = sock.transform;
            return sock.transform;
        }

        private static Material CreateOrUpdateLitMat(string name, Color baseColor, string albedoPath = null, string normalPath = null, Vector2? tiling = null, float smoothness = 0.2f, float metallic = 0f)
        {
            string path = $"{MatDir}/{name}.mat";
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, path);
            }
            else
            {
                m.shader = sh;
            }

            m.SetColor("_BaseColor", baseColor);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);

            Vector2 scale = tiling ?? Vector2.one;
            if (!string.IsNullOrEmpty(albedoPath))
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
                if (tex != null)
                {
                    m.SetTexture("_BaseMap", tex);
                    m.SetTextureScale("_BaseMap", scale);
                }
            }
            if (!string.IsNullOrEmpty(normalPath))
            {
                var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
                if (nrm != null)
                {
                    m.SetTexture("_BumpMap", nrm);
                    m.SetTextureScale("_BumpMap", scale);
                    m.EnableKeyword("_NORMALMAP");
                }
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateUnlitMat(string name, Color color, string texPath = null, bool transparent = false, bool additive = false)
        {
            string path = $"{MatDir}/{name}.mat";
            Shader sh = additive
                ? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                : Shader.Find("Universal Render Pipeline/Unlit");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, path);
            }
            else
            {
                m.shader = sh;
            }

            m.SetColor("_BaseColor", color);
            if (!string.IsNullOrEmpty(texPath))
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                if (t != null) m.SetTexture("_BaseMap", t);
            }

            if (transparent || additive)
            {
                m.SetFloat("_Surface", 1f); // Transparent
                m.SetFloat("_Blend", additive ? 2f : 0f);
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", additive ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.renderQueue = (int)RenderQueue.Transparent;
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void BuildMaterials(BuiltAssets a)
        {
            const string T = "Assets/_Project/Art/Environment/Textures/";
            a.sandMat = CreateOrUpdateLitMat("Mat_SandGround", new Color(0.95f, 0.88f, 0.74f), T + "tex_sand_albedo.png", T + "tex_sand_normal.png", new Vector2(22f, 24f), 0.10f, 0f);
            a.wallMat = CreateOrUpdateLitMat("Mat_SandstoneWall", new Color(0.96f, 0.91f, 0.80f), T + "tex_plaster_albedo.png", T + "tex_plaster_normal.png", new Vector2(3f, 2f), 0.14f, 0f);
            a.greenWallMat = CreateOrUpdateLitMat("Mat_GreenFacadeWall", new Color(0.50f, 0.67f, 0.52f), T + "tex_plaster_albedo.png", T + "tex_plaster_normal.png", new Vector2(3f, 2f), 0.16f, 0f);
            a.concreteMat = CreateOrUpdateLitMat("Mat_TunnelConcrete", new Color(0.76f, 0.74f, 0.70f), T + "tex_concrete_albedo.png", T + "tex_concrete_normal.png", new Vector2(4f, 2f), 0.15f, 0f);
            a.crateMat = CreateOrUpdateLitMat("Mat_WoodCrate", Color.white, T + "tex_crate_albedo.png", T + "tex_crate_normal.png", Vector2.one, 0.18f, 0f);
            a.planksMat = CreateOrUpdateLitMat("Mat_WoodPlanks", Color.white, T + "tex_planks_albedo.png", T + "tex_planks_normal.png", new Vector2(3f, 3f), 0.18f, 0f);
            a.blueContainerMat = CreateOrUpdateLitMat("Mat_BlueContainer", new Color(0.16f, 0.42f, 0.72f), T + "tex_corrugated_albedo.png", T + "tex_corrugated_normal.png", new Vector2(3f, 1.5f), 0.42f, 0.25f);
            a.garageDoorMat = CreateOrUpdateLitMat("Mat_GarageDoor", new Color(0.78f, 0.80f, 0.82f), T + "tex_corrugated_albedo.png", T + "tex_corrugated_normal.png", new Vector2(1.5f, 2f), 0.38f, 0.20f);
            a.blueBarrelMat = CreateOrUpdateLitMat("Mat_BlueBarrel", new Color(0.15f, 0.34f, 0.68f), null, null, Vector2.one, 0.52f, 0.30f);
            a.darkMetalMat = CreateOrUpdateLitMat("Mat_DarkMetal", new Color(0.14f, 0.15f, 0.17f), null, null, Vector2.one, 0.55f, 0.65f);

            string camoTex = "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Art/Textures/Character/T_FP_CH_Camo_001_001_D.png";
            a.sleeveMat = CreateOrUpdateLitMat("Mat_GloveSleeve", new Color(0.68f, 0.65f, 0.58f), camoTex, null, new Vector2(1f, 1f), 0.18f, 0f);
            a.gloveMat = CreateOrUpdateLitMat("Mat_GloveHand", new Color(0.16f, 0.17f, 0.19f), null, null, Vector2.one, 0.28f, 0.05f);

            a.blueFlagMat = CreateOrUpdateLitMat("Mat_BlueFlag", new Color(0.14f, 0.48f, 0.96f), null, null, Vector2.one, 0.25f, 0f);
            a.redFlagMat = CreateOrUpdateLitMat("Mat_RedFlag", new Color(0.92f, 0.20f, 0.18f), null, null, Vector2.one, 0.25f, 0f);

            a.blueRingMat = CreateUnlitMat("Mat_CaptureRingBlue", new Color(0.24f, 0.68f, 1.0f, 0.85f), "Assets/_Project/Art/UI/capture_ring.png", true, false);
            a.redRingMat = CreateUnlitMat("Mat_CaptureRingRed", new Color(1.0f, 0.30f, 0.24f, 0.85f), "Assets/_Project/Art/UI/capture_ring.png", true, false);

            a.minimapWallMat = CreateUnlitMat("Mat_MinimapWall", new Color(0.46f, 0.48f, 0.52f, 1f));
            a.minimapBlueMat = CreateUnlitMat("Mat_MinimapBlue", new Color(0.25f, 0.72f, 1.0f, 1f));
            a.minimapRedMat = CreateUnlitMat("Mat_MinimapRed", new Color(1.0f, 0.30f, 0.25f, 1f));
            a.minimapFlagBlueMat = CreateUnlitMat("Mat_MinimapFlagBlue", new Color(0.35f, 0.85f, 1.0f, 1f));
            a.minimapFlagRedMat = CreateUnlitMat("Mat_MinimapFlagRed", new Color(1.0f, 0.45f, 0.35f, 1f));

            a.tracerMat = CreateUnlitMat("Mat_BulletTracer", new Color(1f, 0.88f, 0.45f, 0.9f), null, true, true);
            a.decalMat = CreateUnlitMat("Mat_BulletDecal", new Color(1f, 1f, 1f, 0.88f), "Assets/_Project/Art/UI/bullet_decal.png", true, false);

            // Minimap RenderTexture
            string rtPath = $"{MatDir}/MinimapRT.renderTexture";
            a.minimapRt = AssetDatabase.LoadAssetAtPath<RenderTexture>(rtPath);
            if (a.minimapRt == null)
            {
                a.minimapRt = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32);
                AssetDatabase.CreateAsset(a.minimapRt, rtPath);
            }
        }

        private static AnimationClip LoadSwatClip(string fbxFileName)
        {
            string path = "Assets/_Project/Art/Characters/Swat/" + fbxFileName;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (o is AnimationClip c && !c.name.StartsWith("__preview"))
                    return c;
            }
            return null;
        }

        private static void BuildAnimators(BuiltAssets a)
        {
            AnimationClip idleClip = LoadSwatClip("Rifle Aiming Idle.fbx");
            AnimationClip walkClip = LoadSwatClip("Walk With Rifle.fbx");
            AnimationClip runClip = LoadSwatClip("Rifle Run.fbx");
            AnimationClip fireClip = LoadSwatClip("Firing Rifle.fbx");
            AnimationClip reloadClip = LoadSwatClip("Reload.fbx");
            AnimationClip deathClip = LoadSwatClip("Death From Right.fbx");

            // 1. Lobby Soldier Animator
            string lobbyPath = "Assets/_Project/Art/Characters/Swat/AC_LobbySoldier.controller";
            if (File.Exists(lobbyPath)) AssetDatabase.DeleteAsset(lobbyPath);
            var lobbyAc = AnimatorController.CreateAnimatorControllerAtPath(lobbyPath);
            var lobbySt = lobbyAc.layers[0].stateMachine.AddState("Idle");
            lobbySt.motion = idleClip;
            lobbySt.speed = 0.65f;
            lobbyAc.layers[0].stateMachine.defaultState = lobbySt;
            EditorUtility.SetDirty(lobbyAc);
            a.lobbyAnimator = lobbyAc;

            // 2. Tactical Bot Animator
            string botPath = "Assets/_Project/Art/Characters/Swat/AC_SwatBot.controller";
            if (File.Exists(botPath)) AssetDatabase.DeleteAsset(botPath);
            var botAc = AnimatorController.CreateAnimatorControllerAtPath(botPath);
            botAc.AddParameter("Speed", AnimatorControllerParameterType.Float);
            botAc.AddParameter("Fire", AnimatorControllerParameterType.Trigger);
            botAc.AddParameter("Reload", AnimatorControllerParameterType.Trigger);
            botAc.AddParameter("Dead", AnimatorControllerParameterType.Bool);

            var sm = botAc.layers[0].stateMachine;
            AnimatorState locoState;
            var bt = new BlendTree { name = "LocomotionTree", blendParameter = "Speed", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(bt, botAc);
            bt.AddChild(idleClip, 0.0f);
            bt.AddChild(walkClip != null ? walkClip : runClip, 0.45f);
            bt.AddChild(runClip != null ? runClip : walkClip, 1.0f);

            locoState = sm.AddState("Locomotion");
            locoState.motion = bt;
            sm.defaultState = locoState;

            var fireState = sm.AddState("Firing");
            fireState.motion = fireClip != null ? fireClip : idleClip;
            var tToFire = locoState.AddTransition(fireState);
            tToFire.AddCondition(AnimatorConditionMode.If, 0, "Fire");
            tToFire.hasExitTime = false;
            tToFire.duration = 0.06f;

            var tFireBack = fireState.AddTransition(locoState);
            tFireBack.hasExitTime = true;
            tFireBack.exitTime = 0.85f;
            tFireBack.duration = 0.10f;

            var reloadState = sm.AddState("Reloading");
            reloadState.motion = reloadClip != null ? reloadClip : idleClip;
            var tToReload = locoState.AddTransition(reloadState);
            tToReload.AddCondition(AnimatorConditionMode.If, 0, "Reload");
            tToReload.hasExitTime = false;
            tToReload.duration = 0.12f;

            var tReloadBack = reloadState.AddTransition(locoState);
            tReloadBack.hasExitTime = true;
            tReloadBack.exitTime = 0.92f;
            tReloadBack.duration = 0.15f;

            var deathState = sm.AddState("DeadState");
            deathState.motion = deathClip;
            var tAnyDead = sm.AddAnyStateTransition(deathState);
            tAnyDead.AddCondition(AnimatorConditionMode.If, 0, "Dead");
            tAnyDead.hasExitTime = false;
            tAnyDead.canTransitionToSelf = false;
            tAnyDead.duration = 0.10f;

            var tRespawn = deathState.AddTransition(locoState);
            tRespawn.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            tRespawn.hasExitTime = false;
            tRespawn.duration = 0.08f;

            EditorUtility.SetDirty(botAc);
            a.botAnimator = botAc;
        }

        private static GameObject BuildNormalizedWeaponPrefab(string prefabName, string sourceModelPath, float targetLength, bool addOpticScope, bool isPistol, BuiltAssets a, Material explicitWeaponMat = null)
        {
            GameObject root = new GameObject(prefabName);
            GameObject srcAsset = AssetDatabase.LoadAssetAtPath<GameObject>(sourceModelPath);

            GameObject visualHolder = new GameObject("WeaponMesh");
            visualHolder.transform.SetParent(root.transform, false);

            if (srcAsset != null)
            {
                GameObject inst = Object.Instantiate(srcAsset, visualHolder.transform);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;

                // Strip any demo MonoBehaviours/Animators/Colliders so weapon is pure clean render geometry
                foreach (var mb in inst.GetComponentsInChildren<MonoBehaviour>(true))
                    Object.DestroyImmediate(mb);
                foreach (var an in inst.GetComponentsInChildren<Animator>(true))
                    Object.DestroyImmediate(an);
                foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                    Object.DestroyImmediate(col);

                // Guarantee URP Lit materials on every sub-mesh (eliminates any pink embedded FBX shaders!)
                foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = rend.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (explicitWeaponMat != null)
                        {
                            mats[i] = explicitWeaponMat;
                        }
                        else if (mats[i] == null || mats[i].shader == null || !mats[i].shader.name.StartsWith("Universal Render Pipeline"))
                        {
                            mats[i] = a.darkMetalMat;
                        }
                    }
                    rend.sharedMaterials = mats;
                }

                // Measure bounds and auto-orient longest horizontal axis strictly along +Z
                Bounds b = ComputeWorldBounds(inst);
                if (b.size.x > b.size.z && b.size.x > b.size.y)
                {
                    inst.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                    b = ComputeWorldBounds(inst);
                }
                else if (b.size.y > b.size.z && b.size.y > b.size.x)
                {
                    inst.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    b = ComputeWorldBounds(inst);
                }

                float maxDim = Mathf.Max(0.01f, b.size.z);
                float scaleFactor = targetLength / maxDim;
                inst.transform.localScale *= scaleFactor;

                b = ComputeWorldBounds(inst);
                // Check which Z end (+Z vs -Z) is narrower barrel vs taller stock/grip, so barrel always points +Z!
                EnsureBarrelPointsForwardZ(inst, ref b);

                // Center grip slightly back from geometric center
                Vector3 gripOffset = new Vector3(-b.center.x, -b.center.y, -b.min.z - targetLength * (isPistol ? 0.25f : 0.34f));
                inst.transform.position += gripOffset;
                b = ComputeWorldBounds(visualHolder);

                // Mount realistic 16cm cylindrical Tactical ACOG / Red-Dot Optic Scope flush on upper rail (matches 00:12-00:30 of video!)
                if (addOpticScope)
                {
                    BuildTacticalOpticScope(visualHolder.transform, new Vector3(0f, b.max.y - 0.006f, 0.02f), a);
                }

                b = ComputeWorldBounds(visualHolder);
                var mp = new GameObject("MuzzlePoint");
                mp.transform.SetParent(root.transform, false);
                mp.transform.localPosition = new Vector3(0f, b.center.y + 0.015f, b.max.z + 0.02f);
            }

            // Add flush connected tactical gloved forearms gripping underside of handguard & pistol grip (zero floating gap!)
            var armsRoot = new GameObject("TacticalForearms");
            armsRoot.transform.SetParent(root.transform, false);
            BuildConnectedForearm(armsRoot.transform, "RightArm", new Vector3(0.07f, -0.22f, -0.24f), new Vector3(0.0f, -0.055f, -0.02f), a);
            if (!isPistol)
            {
                BuildConnectedForearm(armsRoot.transform, "LeftArm", new Vector3(-0.17f, -0.21f, -0.10f), new Vector3(-0.012f, -0.025f, 0.21f), a);
            }

            string outPath = $"{PrefabDir}/Weapons/{prefabName}.prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(root, outPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static void BuildTacticalOpticScope(Transform parent, Vector3 railPos, BuiltAssets a)
        {
            var scopeRoot = new GameObject("TacticalOpticScope");
            scopeRoot.transform.SetParent(parent, false);
            scopeRoot.transform.localPosition = railPos;
            scopeRoot.transform.localScale = Vector3.one * 0.62f;

            // Rail clamp base
            var mount = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mount.name = "ScopeMount";
            Object.DestroyImmediate(mount.GetComponent<Collider>());
            mount.transform.SetParent(scopeRoot.transform, false);
            mount.transform.localPosition = new Vector3(0f, 0.014f, 0f);
            mount.transform.localScale = new Vector3(0.028f, 0.028f, 0.085f);
            mount.GetComponent<Renderer>().sharedMaterial = a.darkMetalMat;

            // Main cylindrical optic tube (16cm long, 4.4cm diameter)
            var tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tube.name = "ScopeTube";
            Object.DestroyImmediate(tube.GetComponent<Collider>());
            tube.transform.SetParent(scopeRoot.transform, false);
            tube.transform.localPosition = new Vector3(0f, 0.044f, 0.005f);
            tube.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tube.transform.localScale = new Vector3(0.042f, 0.082f, 0.042f);
            tube.GetComponent<Renderer>().sharedMaterial = a.darkMetalMat;

            // Rear eyepiece bell & front objective housing + top adjustment turret
            var rearBell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rearBell.name = "ScopeEyepiece";
            Object.DestroyImmediate(rearBell.GetComponent<Collider>());
            rearBell.transform.SetParent(scopeRoot.transform, false);
            rearBell.transform.localPosition = new Vector3(0f, 0.044f, -0.065f);
            rearBell.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            rearBell.transform.localScale = new Vector3(0.050f, 0.022f, 0.050f);
            rearBell.GetComponent<Renderer>().sharedMaterial = a.darkMetalMat;

            var frontBell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            frontBell.name = "ScopeObjective";
            Object.DestroyImmediate(frontBell.GetComponent<Collider>());
            frontBell.transform.SetParent(scopeRoot.transform, false);
            frontBell.transform.localPosition = new Vector3(0f, 0.044f, 0.072f);
            frontBell.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            frontBell.transform.localScale = new Vector3(0.048f, 0.020f, 0.048f);
            frontBell.GetComponent<Renderer>().sharedMaterial = a.darkMetalMat;

            var turret = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            turret.name = "ElevationTurret";
            Object.DestroyImmediate(turret.GetComponent<Collider>());
            turret.transform.SetParent(scopeRoot.transform, false);
            turret.transform.localPosition = new Vector3(0f, 0.068f, 0.005f);
            turret.transform.localScale = new Vector3(0.018f, 0.010f, 0.018f);
            turret.GetComponent<Renderer>().sharedMaterial = a.darkMetalMat;
        }

        private static void BuildConnectedForearm(Transform parent, string name, Vector3 shoulderEnd, Vector3 gripPoint, BuiltAssets a)
        {
            Vector3 mid = (shoulderEnd + gripPoint) * 0.5f;
            Vector3 delta = gripPoint - shoulderEnd;
            float len = delta.magnitude;

            var sleeve = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            sleeve.name = name + "_Sleeve";
            Object.DestroyImmediate(sleeve.GetComponent<Collider>());
            sleeve.transform.SetParent(parent, false);
            sleeve.transform.localPosition = mid;
            sleeve.transform.localRotation = Quaternion.FromToRotation(Vector3.up, delta.normalized);
            sleeve.transform.localScale = new Vector3(0.074f, len * 0.52f, 0.074f);
            sleeve.GetComponent<Renderer>().sharedMaterial = a.sleeveMat;

            var hand = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hand.name = name + "_Glove";
            Object.DestroyImmediate(hand.GetComponent<Collider>());
            hand.transform.SetParent(parent, false);
            hand.transform.localPosition = gripPoint;
            hand.transform.localRotation = Quaternion.LookRotation(delta.normalized);
            hand.transform.localScale = new Vector3(0.064f, 0.058f, 0.086f);
            hand.GetComponent<Renderer>().sharedMaterial = a.gloveMat;
        }

        private static void EnsureBarrelPointsForwardZ(GameObject inst, ref Bounds b)
        {
            // Compare average vertical thickness of front 25% (+Z) vs rear 25% (-Z) vertices: barrel is thinner than stock+grip!
            float zSplitFront = Mathf.Lerp(b.min.z, b.max.z, 0.78f);
            float zSplitBack = Mathf.Lerp(b.min.z, b.max.z, 0.22f);
            float frontMinY = 999f, frontMaxY = -999f;
            float backMinY = 999f, backMaxY = -999f;

            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var verts = mf.sharedMesh.vertices;
                int step = Mathf.Max(1, verts.Length / 400);
                for (int i = 0; i < verts.Length; i += step)
                {
                    Vector3 wp = mf.transform.TransformPoint(verts[i]);
                    if (wp.z >= zSplitFront)
                    {
                        if (wp.y < frontMinY) frontMinY = wp.y;
                        if (wp.y > frontMaxY) frontMaxY = wp.y;
                    }
                    else if (wp.z <= zSplitBack)
                    {
                        if (wp.y < backMinY) backMinY = wp.y;
                        if (wp.y > backMaxY) backMaxY = wp.y;
                    }
                }
            }

            float frontHeight = frontMaxY - frontMinY;
            float backHeight = backMaxY - backMinY;
            if (frontHeight > backHeight && backHeight > 0.001f)
            {
                inst.transform.Rotate(0f, 180f, 0f, Space.World);
                b = ComputeWorldBounds(inst);
            }
        }

        private static Bounds ComputeWorldBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.2f);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static void BuildAudioAndWeapons(BuiltAssets a)
        {
            // 1. Bullet Decal Prefab
            var decalGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            decalGo.name = "BulletDecal";
            Object.DestroyImmediate(decalGo.GetComponent<Collider>());
            decalGo.transform.localScale = Vector3.one * 0.14f;
            decalGo.GetComponent<Renderer>().sharedMaterial = a.decalMat;
            a.bulletDecalPrefab = PrefabUtility.SaveAsPrefabAsset(decalGo, $"{PrefabDir}/BulletDecal.prefab");
            Object.DestroyImmediate(decalGo);

            // 2. Frag Grenade Prefab
            var grenGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            grenGo.name = "FragGrenade";
            grenGo.transform.localScale = new Vector3(0.11f, 0.14f, 0.11f);
            grenGo.GetComponent<Renderer>().sharedMaterial = CreateOrUpdateLitMat("Mat_OliveGrenade", new Color(0.24f, 0.30f, 0.20f), null, null, null, 0.35f, 0.25f);
            var rb = grenGo.AddComponent<Rigidbody>();
            rb.mass = 0.45f;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            var fg = grenGo.AddComponent<FragGrenade>();
            fg.explosionVfxPrefab = BuildCleanParticleBurstPrefab("VFX_FragExplosion", new Color(1f, 0.62f, 0.16f, 0.95f), 34, 6.5f, 0.55f, 0.55f, true);
            GameObject savedGren = PrefabUtility.SaveAsPrefabAsset(grenGo, $"{PrefabDir}/FragGrenade.prefab");
            Object.DestroyImmediate(grenGo);
            a.grenadePrefab = savedGren.GetComponent<FragGrenade>();

            // 3. AudioBank ScriptableObject
            string bankPath = $"{SoDir}/AudioBank.asset";
            a.audioBank = CreateOrLoadSO<AudioBank>(bankPath);
            a.audioBank.rifleFireClips = LoadClips(
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Weapons/Fire/S_WEP_Fire_002.wav",
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Weapons/Fire/S_WEP_Fire_003.wav",
                "Assets/_Project/Audio/SFX/sfx_rifle_fire.wav");
            a.audioBank.pistolFireClips = LoadClips(
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Weapons/Fire/S_WEP_Fire_003.wav",
                "Assets/_Project/Audio/SFX/sfx_pistol_fire.wav");
            a.audioBank.rifleReloadClip = LoadFirstClip(
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Weapons/Reloads/S_WEP_AR_01_Reload.wav",
                "Assets/_Project/Audio/SFX/sfx_reload.wav");
            a.audioBank.pistolReloadClip = LoadFirstClip(
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Weapons/Reloads/S_WEP_Handgun_Reload.wav",
                "Assets/_Project/Audio/SFX/sfx_reload.wav");
            a.audioBank.emptyClickClip = LoadFirstClip(
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Weapons/Fire/S_WEP_Fire_Empty.wav",
                "Assets/_Project/Audio/SFX/sfx_empty_click.wav");
            a.audioBank.weaponDrawClip = LoadFirstClip("Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Weapons/Holstering/S_WEP_Unholster.wav");
            a.audioBank.aimInClip = LoadFirstClip("Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Weapons/Aiming/S_WEP_Aim_In.wav");
            a.audioBank.bulletImpactClips = LoadClips(
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Impacts/S_WEP_Impact_Bullet_01.wav",
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Impacts/S_WEP_Impact_Bullet_02.wav",
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Impacts/S_WEP_Impact_Bullet_03.wav");
            a.audioBank.explosionClips = LoadClips(
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Explosives/S_Explosion_01.wav",
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Audio/SFX/Explosives/S_Explosion_02.wav",
                "Assets/_Project/Audio/SFX/sfx_explosion.wav");
            a.audioBank.hitmarkerClip = LoadFirstClip("Assets/_Project/Audio/SFX/sfx_hitmarker.wav");
            a.audioBank.headshotClip = LoadFirstClip("Assets/_Project/Audio/SFX/sfx_headshot.wav");
            a.audioBank.flagCaptureClip = LoadFirstClip("Assets/_Project/Audio/SFX/sfx_flag_capture.wav");
            a.audioBank.uiClickClip = LoadFirstClip("Assets/_Project/Audio/SFX/sfx_ui_click.wav");
            a.audioBank.footstepClips = LoadClips("Assets/_Project/Audio/SFX/sfx_step_1.wav", "Assets/_Project/Audio/SFX/sfx_step_2.wav");
            EditorUtility.SetDirty(a.audioBank);

            // 4. Normalized ViewModel Weapon Prefabs (with guaranteed URP Lit weapon materials!)
            Material mcxMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/DelthorGames/MCX/Materials/MCX_Mat_Black.mat") ?? a.darkMetalMat;
            Material akmMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/DelthorGames/AKM/Materials/AKM_Mat.mat") ?? a.darkMetalMat;

            GameObject vmMcx = BuildNormalizedWeaponPrefab("VM_MCX", "Assets/DelthorGames/MCX/Prefabs/MCX.prefab", 0.74f, true, false, a, mcxMat);
            GameObject vmAr01 = BuildNormalizedWeaponPrefab("VM_AR01", "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Art/Meshes/Weapons/ARs/SK_AR_01.fbx", 0.72f, true, false, a, a.darkMetalMat);
            GameObject vmAkm = BuildNormalizedWeaponPrefab("VM_AKM", "Assets/DelthorGames/AKM/Prefabs/AKM.prefab", 0.78f, false, false, a, akmMat);
            GameObject vmHandgun = BuildNormalizedWeaponPrefab("VM_Handgun", "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Art/Meshes/Weapons/Handguns/SK_Handgun_03.fbx", 0.24f, false, true, a, a.darkMetalMat);

            // Clean URP Particle VFX Prefabs (zero legacy mesh serialization warnings, 60+ FPS on Intel UHD!)
            GameObject muzzleFlashPrefab = BuildCleanMuzzleFlashPrefab();
            GameObject wallImpactPrefab = BuildCleanParticleBurstPrefab("VFX_WallImpactSparks", new Color(1f, 0.84f, 0.42f, 0.95f), 14, 4.2f, 0.22f, 0.08f, true);
            GameObject bloodImpactPrefab = BuildCleanParticleBurstPrefab("VFX_BloodHit", new Color(0.82f, 0.08f, 0.08f, 0.92f), 12, 2.8f, 0.25f, 0.10f, false);

            // 5. WeaponConfig ScriptableObjects
            a.wcMcx = CreateOrLoadSO<WeaponConfig>($"{SoDir}/WC_MCX.asset");
            ConfigureWeaponSO(a.wcMcx, "MCX", "MCX TACTICAL", "Scoped Tactical Carbine", true, 0,
                LoadSprite("Assets/_Project/Art/UI/icon_rifle.png"), vmMcx, true, WeaponFireMode.Auto,
                29f, 650f, 30, 90, 2.15f, 50f, 0.52f, 0.12f, 0.82f, 0.28f, a.audioBank.rifleFireClips, a.audioBank.rifleReloadClip, a.audioBank.emptyClickClip, muzzleFlashPrefab, wallImpactPrefab, bloodImpactPrefab);

            a.wcAr01 = CreateOrLoadSO<WeaponConfig>($"{SoDir}/WC_AR01.asset");
            ConfigureWeaponSO(a.wcAr01, "AR01", "AR-15 MARKSMAN", "Precision Scoped Rifle", true, 2500,
                LoadSprite("Assets/_Project/Art/UI/icon_smg.png"), vmAr01, true, WeaponFireMode.Auto,
                31f, 600f, 30, 90, 2.0f, 48f, 0.42f, 0.09f, 0.70f, 0.22f, a.audioBank.rifleFireClips, a.audioBank.rifleReloadClip, a.audioBank.emptyClickClip, muzzleFlashPrefab, wallImpactPrefab, bloodImpactPrefab);

            a.wcAkm = CreateOrLoadSO<WeaponConfig>($"{SoDir}/WC_AKM.asset");
            ConfigureWeaponSO(a.wcAkm, "AKM", "AKM HEAVY", "7.62mm Heavy Assault Rifle", true, 4500,
                LoadSprite("Assets/_Project/Art/UI/icon_ak.png"), vmAkm, false, WeaponFireMode.Auto,
                37f, 560f, 30, 90, 2.35f, 58f, 0.65f, 0.18f, 1.05f, 0.38f, a.audioBank.rifleFireClips, a.audioBank.rifleReloadClip, a.audioBank.emptyClickClip, muzzleFlashPrefab, wallImpactPrefab, bloodImpactPrefab);

            a.wcHandgun = CreateOrLoadSO<WeaponConfig>($"{SoDir}/WC_Handgun.asset");
            ConfigureWeaponSO(a.wcHandgun, "HANDGUN", "TACTICAL 9MM", "Semi-Auto Sidearm", false, 0,
                LoadSprite("Assets/_Project/Art/UI/icon_pistol.png"), vmHandgun, false, WeaponFireMode.Semi,
                25f, 420f, 15, 60, 1.45f, 64f, 0.45f, 0.15f, 0.95f, 0.25f, a.audioBank.pistolFireClips, a.audioBank.pistolReloadClip, a.audioBank.emptyClickClip, muzzleFlashPrefab, wallImpactPrefab, bloodImpactPrefab);
            a.wcHandgun.hipLocalPos = new Vector3(0.20f, -0.21f, 0.42f);
            a.wcHandgun.adsLocalPos = new Vector3(0.0f, -0.15f, 0.36f);
            EditorUtility.SetDirty(a.wcHandgun);

            // 6. UiSpriteCatalog
            a.spriteCatalog = CreateOrLoadSO<UiSpriteCatalog>($"{SoDir}/UiSpriteCatalog.asset");
            a.spriteCatalog.rifleIcon = LoadSprite("Assets/_Project/Art/UI/icon_rifle.png");
            a.spriteCatalog.akIcon = LoadSprite("Assets/_Project/Art/UI/icon_ak.png");
            a.spriteCatalog.smgIcon = LoadSprite("Assets/_Project/Art/UI/icon_smg.png");
            a.spriteCatalog.pistolIcon = LoadSprite("Assets/_Project/Art/UI/icon_pistol.png");
            a.spriteCatalog.grenadeIcon = LoadSprite("Assets/_Project/Art/UI/icon_grenade.png");
            a.spriteCatalog.armorIcon = LoadSprite("Assets/_Project/Art/UI/icon_armor.png");
            a.spriteCatalog.flagIcon = LoadSprite("Assets/_Project/Art/UI/icon_flag.png");
            a.spriteCatalog.cashIcon = LoadSprite("Assets/_Project/Art/UI/icon_cash.png");
            a.spriteCatalog.circleMask = LoadSprite("Assets/_Project/Art/UI/circle_mask.png");
            a.spriteCatalog.circleRing = LoadSprite("Assets/_Project/Art/UI/circle_ring.png");
            a.spriteCatalog.minimapPlayerCone = LoadSprite("Assets/_Project/Art/UI/minimap_player_cone.png");
            a.spriteCatalog.hitmarkerSprite = LoadSprite("Assets/_Project/Art/UI/hitmarker.png");
            a.spriteCatalog.allWeapons = new[] { a.wcMcx, a.wcAr01, a.wcAkm, a.wcHandgun };
            EditorUtility.SetDirty(a.spriteCatalog);
        }

        private static GameObject BuildCleanMuzzleFlashPrefab()
        {
            var flashMat = CreateUnlitMat("Mat_MuzzleStar", new Color(1f, 0.88f, 0.45f, 0.95f), "Assets/_Project/Art/UI/muzzle_flash.png", true, true);
            var root = new GameObject("VFX_MuzzleFlash");
            for (int i = 0; i < 3; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(root.transform, false);
                q.transform.localScale = Vector3.one * 0.24f;
                if (i == 1) q.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                else if (i == 2) q.transform.localRotation = Quaternion.Euler(90f, 0f, 45f);
                q.GetComponent<Renderer>().sharedMaterial = flashMat;
            }
            var saved = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/VFX_MuzzleFlash.prefab");
            Object.DestroyImmediate(root);
            return saved;
        }

        private static GameObject BuildCleanParticleBurstPrefab(string name, Color color, int count, float speed, float lifetime, float size, bool additive)
        {
            var mat = CreateUnlitMat("Mat_" + name, color, "Assets/_Project/Art/UI/circle_mask.png", true, additive);
            var go = new GameObject(name);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = true;
            main.duration = lifetime + 0.1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.6f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startColor = color;
            main.gravityModifier = 0.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.05f;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.renderMode = ParticleSystemRenderMode.Billboard;

            var saved = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/{name}.prefab");
            Object.DestroyImmediate(go);
            return saved;
        }

        private static void ConfigureWeaponSO(WeaponConfig w, string id, string name, string sub, bool primary, int price, Sprite icon, GameObject model, bool scope, WeaponFireMode mode, float dmg, float rpm, int mag, int res, float reload, float adsFov, float hipSp, float adsSp, float recUp, float recSide, AudioClip[] fire, AudioClip rel, AudioClip empty, GameObject flash, GameObject wallImp, GameObject bloodImp)
        {
            w.weaponId = id;
            w.displayName = name;
            w.subtitle = sub;
            w.isPrimary = primary;
            w.unlockPrice = price;
            w.hudIcon = icon;
            w.modelPrefab = model;
            w.hasOpticScope = scope;
            w.fireMode = mode;
            w.damage = dmg;
            w.roundsPerMinute = rpm;
            w.magazineSize = mag;
            w.reserveAmmo = res;
            w.reloadDuration = reload;
            w.adsFov = adsFov;
            w.hipSpread = hipSp;
            w.adsSpread = adsSp;
            w.recoilUp = recUp;
            w.recoilSide = recSide;
            w.hipLocalPos = new Vector3(0.24f, -0.23f, 0.44f);
            w.adsLocalPos = new Vector3(0.0f, -0.155f, 0.36f);
            w.fireClips = fire;
            w.reloadClip = rel;
            w.emptyClip = empty;
            w.muzzleFlashPrefab = flash;
            w.wallImpactPrefab = wallImp;
            w.bloodImpactPrefab = bloodImp;
            EditorUtility.SetDirty(w);
        }

        // =====================================================================
        // SCENE 1: MAIN MENU (3D Desert Street + SWAT Soldier + Lobby UI)
        // =====================================================================
        private static void BuildMainMenuScene(BuiltAssets a)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Warm dusty desert atmosphere matching video 00:01-00:02!
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.75f, 0.78f, 0.84f);
            RenderSettings.ambientEquatorColor = new Color(0.74f, 0.66f, 0.56f);
            RenderSettings.ambientGroundColor = new Color(0.45f, 0.40f, 0.34f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.76f, 0.72f, 0.65f);
            RenderSettings.fogDensity = 0.012f;

            // Main Sun + Rim Light
            var sunGo = new GameObject("DirectionalSun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.93f, 0.80f);
            sun.intensity = 1.45f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(38f, -145f, 0f);

            var fillGo = new GameObject("SoldierRimLight");
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(0.75f, 0.85f, 1.0f);
            fill.intensity = 2.4f;
            fill.range = 8f;
            fillGo.transform.position = new Vector3(-1.4f, 2.0f, 1.2f);

            // Camera framed directly on 3D SWAT Soldier with receding city street behind him
            var camGo = new GameObject("LobbyCamera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 42f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.76f, 0.72f, 0.64f);
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.transform.position = new Vector3(0.05f, 1.26f, -2.75f);
            camGo.transform.rotation = Quaternion.Euler(3.5f, -1.2f, 0f);

            // 3D War-torn Desert Street Backdrop
            var envRoot = new GameObject("LobbyEnvironment").transform;
            var street = CreateBox("StreetGround", envRoot, new Vector3(0f, -0.05f, 22f), new Vector3(36f, 0.1f, 64f), a.sandMat);
            Object.DestroyImmediate(street.GetComponent<Collider>());

            // Remove interior close boxes so real multi-story Desert Buildings shine behind soldier
            PlaceDesertBuilding(envRoot, 1, new Vector3(-7.6f, 0f, 10f), 90f, 8.2f);
            PlaceDesertBuilding(envRoot, 2, new Vector3(7.8f, 0f, 11f), -90f, 8.2f);
            PlaceDesertBuilding(envRoot, 3, new Vector3(-8.2f, 0f, 22f), 90f, 8.8f);
            PlaceDesertBuilding(envRoot, 4, new Vector3(8.4f, 0f, 23f), -90f, 8.8f);
            PlaceDesertBuilding(envRoot, 5, new Vector3(0f, 0f, 34f), 180f, 9.5f);

            CreateBox("CrateL", envRoot, new Vector3(-2.6f, 0.55f, 3.8f), new Vector3(1.1f, 1.1f, 1.1f), a.crateMat);
            CreateCylinder("BarrelR", envRoot, new Vector3(2.6f, 0.55f, 4.4f), new Vector3(0.72f, 0.55f, 0.72f), a.blueBarrelMat);

            // Center 3D SWAT Soldier
            Transform weaponSocket = null;
            var swatAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Characters/Swat/Swat.fbx");
            if (swatAsset != null)
            {
                var soldier = Object.Instantiate(swatAsset);
                soldier.name = "LobbySwatSoldier";
                soldier.transform.position = Vector3.zero;
                soldier.transform.rotation = Quaternion.Euler(0f, 156f, 0f); // Angled tactical stance showing full rifle silhouette!
                ApplySwatMaterials(soldier, a);

                var anim = soldier.GetComponent<Animator>();
                if (anim != null)
                {
                    anim.runtimeAnimatorController = a.lobbyAnimator;
                    anim.applyRootMotion = false;
                    weaponSocket = AttachAlignedRifleSocket(soldier, anim);
                }
            }

            // SoundPlayer & MainLobbyController
            var sysGo = new GameObject("LobbySystems");
            var sp = sysGo.AddComponent<SoundPlayer>();
            sp.bank = a.audioBank;

            var lobbyCtrl = sysGo.AddComponent<MainLobbyController>();
            lobbyCtrl.sprites = a.spriteCatalog;
            lobbyCtrl.lobbyCamera = cam;
            lobbyCtrl.soldierWeaponSocket = weaponSocket;
            lobbyCtrl.matchSceneName = "Map_DesertTown";

            EditorSceneManager.SaveScene(scene, SceneDir + "/MainMenu.unity");
        }

        // =====================================================================
        // SCENE 2: MAP_DESERTTOWN (3-Lane Desert Arena + Tunnel + Bots + CTF)
        // =====================================================================
        private static void BuildDesertTownMatchScene(BuiltAssets a)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Bright crisp Mediterranean/Desert daylight matching video 00:11-00:31!
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.72f, 0.80f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.74f, 0.68f, 0.58f);
            RenderSettings.ambientGroundColor = new Color(0.46f, 0.41f, 0.35f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.80f, 0.77f, 0.70f);
            RenderSettings.fogDensity = 0.0065f;

            var sunGo = new GameObject("DirectionalSun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.96f, 0.86f);
            sun.intensity = 1.55f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.72f;
            sunGo.transform.rotation = Quaternion.Euler(46f, -35f, 0f);

            int envLayer = LayerMask.NameToLayer("Environment");
            int minimapLayer = LayerMask.NameToLayer("Minimap");

            var mapRoot = new GameObject("Map_DesertTown_Geometry").transform;
            var mmRoot = new GameObject("Minimap_Blocks").transform;

            // 1. Main Sandy Arena Floor (56m x 72m) + Outer Perimeter Walls
            CreateEnvBox("SandGround", mapRoot, null, new Vector3(0f, -0.25f, 0f), new Vector3(56f, 0.5f, 72f), a.sandMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateEnvBox("Wall_North", mapRoot, mmRoot, new Vector3(0f, 4.5f, 36f), new Vector3(56f, 9f, 1.2f), a.wallMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateEnvBox("Wall_South", mapRoot, mmRoot, new Vector3(0f, 4.5f, -36f), new Vector3(56f, 9f, 1.2f), a.wallMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateEnvBox("Wall_West", mapRoot, mmRoot, new Vector3(-28f, 4.5f, 0f), new Vector3(1.2f, 9f, 72f), a.wallMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateEnvBox("Wall_East", mapRoot, mmRoot, new Vector3(28f, 4.5f, 0f), new Vector3(1.2f, 9f, 72f), a.wallMat, envLayer, minimapLayer, a.minimapWallMat);

            // 2. Blue Courtyard Architecture (Z = -34..-12) — matches frames 00:11-00:20!
            // Twin grey garage door building facing Blue spawn (00:11-00:13)
            CreateEnvBox("Blue_GarageBuilding", mapRoot, mmRoot, new Vector3(-2f, 3.6f, -13.5f), new Vector3(12f, 7.2f, 5.5f), a.wallMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateEnvBox("GarageDoor_1", mapRoot, null, new Vector3(-4.4f, 1.55f, -16.3f), new Vector3(2.8f, 3.1f, 0.15f), a.garageDoorMat, envLayer, minimapLayer, null);
            CreateEnvBox("GarageDoor_2", mapRoot, null, new Vector3(0.4f, 1.55f, -16.3f), new Vector3(2.8f, 3.1f, 0.15f), a.garageDoorMat, envLayer, minimapLayer, null);

            // Green plaster facade building on left alley (matches 00:11 & 00:16!)
            CreateEnvBox("GreenFacadeBuilding", mapRoot, mmRoot, new Vector3(-16.5f, 3.4f, -18f), new Vector3(7.5f, 6.8f, 12f), a.greenWallMat, envLayer, minimapLayer, a.minimapWallMat);

            // Blue shipping container + wooden crates + blue barrels + climbable ladder in Blue Courtyard (matches 00:08 & 00:14!)
            CreateEnvBox("BlueSpawn_Container", mapRoot, mmRoot, new Vector3(14.5f, 1.4f, -24f), new Vector3(2.6f, 2.8f, 6.2f), a.blueContainerMat, envLayer, minimapLayer, a.minimapWallMat);
            BuildWoodenLadder(mapRoot, new Vector3(13.0f, 0f, -22.5f), 90f, 2.9f, a.planksMat);
            CreateCrateCluster(mapRoot, new Vector3(-8.5f, 0f, -22f), a.crateMat, envLayer);
            CreateBarrelPair(mapRoot, new Vector3(6.5f, 0f, -22.5f), a.blueBarrelMat, envLayer);

            // 3. Center Underpass / Tunnel Room (X = 7..22, Z = -8..+10) — exact match to frames 00:24-00:31!
            // Concrete tunnel walls + wood plank ceiling (00:31) + blue shipping container inside + stacked crates + leaning ladders (00:25-00:30)!
            CreateEnvBox("Tunnel_WestWall", mapRoot, mmRoot, new Vector3(7.0f, 1.9f, 1f), new Vector3(1.0f, 3.8f, 16f), a.concreteMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateEnvBox("Tunnel_EastWall", mapRoot, mmRoot, new Vector3(21.5f, 1.9f, 1f), new Vector3(1.0f, 3.8f, 18f), a.concreteMat, envLayer, minimapLayer, a.minimapWallMat);
            // Wood-plank ceiling (also acts as playable upper deck above tunnel!)
            CreateEnvBox("Tunnel_PlankCeiling", mapRoot, mmRoot, new Vector3(14.2f, 3.65f, 1f), new Vector3(15.5f, 0.35f, 16.5f), a.planksMat, envLayer, minimapLayer, a.minimapWallMat);
            // Tunnel interior props (blue shipping container on right + wooden crates + twin leaning ladders on left — 00:25-00:28!)
            CreateEnvBox("Tunnel_BlueContainer", mapRoot, mmRoot, new Vector3(17.2f, 1.25f, 2.2f), new Vector3(2.3f, 2.5f, 5.2f), a.blueContainerMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateCrateCluster(mapRoot, new Vector3(10.2f, 0f, -2.5f), a.crateMat, envLayer);
            CreateCrateCluster(mapRoot, new Vector3(10.0f, 0f, 5.2f), a.crateMat, envLayer);
            CreateBarrelPair(mapRoot, new Vector3(9.4f, 0f, 1.5f), a.blueBarrelMat, envLayer);
            BuildWoodenLadder(mapRoot, new Vector3(7.65f, 0f, 1.8f), -90f, 3.2f, a.planksMat);
            BuildWoodenLadder(mapRoot, new Vector3(7.65f, 0f, 3.2f), -90f, 3.2f, a.planksMat);

            // Warm interior tunnel point light so tunnel has realistic bounce light while looking out into bright desert courtyard (00:27-00:30!)
            var tunLightGo = new GameObject("TunnelFillLight");
            tunLightGo.transform.SetParent(mapRoot, false);
            tunLightGo.transform.position = new Vector3(13.8f, 3.1f, 1.0f);
            var tunLight = tunLightGo.AddComponent<Light>();
            tunLight.type = LightType.Point;
            tunLight.color = new Color(0.95f, 0.88f, 0.74f);
            tunLight.range = 16f;
            tunLight.intensity = 1.6f;

            // 4. Center Courtyard & Elevated Balcony/Rooftop Overlook (X = -20..+5, Z = -6..+10) — matches 00:21-00:23!
            // NavMesh-walkable stone ramps from both sides onto the Y = 3.5m balcony ledge so AI bots fight from the high ground!
            CreateEnvBox("West_BalconyDeck", mapRoot, mmRoot, new Vector3(-16.5f, 1.75f, 1f), new Vector3(7.5f, 3.5f, 16f), a.wallMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateEnvBox("Balcony_ParapetLowWall", mapRoot, null, new Vector3(-12.9f, 3.95f, 1f), new Vector3(0.35f, 0.9f, 12f), a.wallMat, envLayer, minimapLayer, null);
            CreateRamp("Balcony_SouthRamp", mapRoot, new Vector3(-16.5f, 1.75f, -10.2f), new Vector3(4.2f, 0.4f, 7.6f), -26.5f, a.wallMat, envLayer);
            CreateRamp("Balcony_NorthRamp", mapRoot, new Vector3(-16.5f, 1.75f, 12.2f), new Vector3(4.2f, 0.4f, 7.6f), 26.5f, a.wallMat, envLayer);
            BuildWoodenLadder(mapRoot, new Vector3(-12.55f, 0f, -4.2f), 90f, 3.6f, a.planksMat);

            // Center Archway Choke & Courtyard Cover
            CreateEnvBox("Mid_ArchPillarL", mapRoot, mmRoot, new Vector3(-5.5f, 2.4f, 2.0f), new Vector3(3.2f, 4.8f, 2.4f), a.wallMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateEnvBox("Mid_ArchPillarR", mapRoot, mmRoot, new Vector3(2.5f, 2.4f, 2.0f), new Vector3(3.2f, 4.8f, 2.4f), a.wallMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateEnvBox("Mid_ArchTopBeam", mapRoot, mmRoot, new Vector3(-1.5f, 4.1f, 2.0f), new Vector3(5.0f, 1.4f, 2.4f), a.wallMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateCrateCluster(mapRoot, new Vector3(-1.8f, 0f, -4.5f), a.crateMat, envLayer);
            CreateCrateCluster(mapRoot, new Vector3(-2.2f, 0f, 8.5f), a.crateMat, envLayer);

            // 5. Red Courtyard Architecture (Z = +12..+34) + Real Lukas Bobor Desert Buildings framing the skyline!
            CreateEnvBox("Red_CenterBlock", mapRoot, mmRoot, new Vector3(1.5f, 3.5f, 15.5f), new Vector3(11f, 7.0f, 5.0f), a.wallMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateEnvBox("Red_Container", mapRoot, mmRoot, new Vector3(-13.5f, 1.4f, 23.5f), new Vector3(2.6f, 2.8f, 6.2f), a.blueContainerMat, envLayer, minimapLayer, a.minimapWallMat);
            CreateCrateCluster(mapRoot, new Vector3(9.0f, 0f, 22f), a.crateMat, envLayer);
            CreateBarrelPair(mapRoot, new Vector3(-5.5f, 0f, 22f), a.blueBarrelMat, envLayer);

            // Place authentic Desert Buildings around outer perimeter skyline (normalized to realistic 8.5m building height!)
            PlaceDesertBuilding(mapRoot, 1, new Vector3(-22f, 0f, -31f), 0f, 8.5f);
            PlaceDesertBuilding(mapRoot, 2, new Vector3(22f, 0f, -31f), -90f, 8.5f);
            PlaceDesertBuilding(mapRoot, 3, new Vector3(-23f, 0f, 31f), 90f, 8.5f);
            PlaceDesertBuilding(mapRoot, 4, new Vector3(22f, 0f, 31f), 180f, 8.5f);
            PlaceDesertBuilding(mapRoot, 5, new Vector3(24f, 0f, -12f), -90f, 8.2f);

            // 6. Bake NavMesh across entire arena, tunnel, and balcony ramps!
            var navGo = new GameObject("ArenaNavMesh");
            var surface = navGo.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.layerMask = LayerMask.GetMask("Environment", "Default");
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();

            // 7. CTF Flags & Glowing Capture Rings (Blue Alley Z = -24, Red Courtyard Z = +24)
            BuildFlagAndBase(Team.Blue, new Vector3(-10.5f, 0f, -24.5f), a, out CTFFlag blueFlag, out CTFFlagBase blueBase);
            BuildFlagAndBase(Team.Red, new Vector3(10.5f, 0f, 24.5f), a, out CTFFlag redFlag, out CTFFlagBase redBase);
            blueBase.ownFlag = blueFlag;
            blueBase.enemyFlag = redFlag;
            redBase.ownFlag = redFlag;
            redBase.enemyFlag = blueFlag;

            // 8. Team Spawn Points & Tactical Mid Waypoints
            Transform[] blueSpawns = CreateTransformPoints("BlueSpawns", new[]
            {
                new Vector3(-2f, 0.05f, -29f),
                new Vector3(5f, 0.05f, -28f),
                new Vector3(-8f, 0.05f, -29f),
                new Vector3(10f, 0.05f, -27f),
                new Vector3(1f, 0.05f, -25f)
            }, 0f);

            Transform[] redSpawns = CreateTransformPoints("RedSpawns", new[]
            {
                new Vector3(2f, 0.05f, 29f),
                new Vector3(-5f, 0.05f, 28f),
                new Vector3(8f, 0.05f, 29f),
                new Vector3(-10f, 0.05f, 27f),
                new Vector3(-1f, 0.05f, 25f)
            }, 180f);

            Transform[] midWaypoints = CreateTransformPoints("MidTacticalWaypoints", new[]
            {
                new Vector3(-9.5f, 0.05f, -9f),    // Left alley
                new Vector3(-1.5f, 0.05f, 0f),     // Center archway
                new Vector3(13.5f, 0.05f, -4f),    // Tunnel south entrance
                new Vector3(13.5f, 0.05f, 6f),     // Tunnel north exit
                new Vector3(-15.5f, 3.55f, 1f),    // Elevated West Balcony overlook!
                new Vector3(4.5f, 0.05f, 9f)       // North-mid courtyard
            }, 0f);

            // 9. Local FPS Player (URP Base Camera + Stacked ViewModel Overlay Camera!)
            CombatActor localPlayer = BuildLocalFpsPlayer(blueSpawns[0].position, blueSpawns[0].rotation, a, out Camera playerWorldCam);

            // 10. 9 Smart SWAT AI Bots (4 Blue Allies + 5 Red Enemies = Full 5v5 Match!)
            string[] blueBotNames = { "GiganticFox", "Player 5529", "My Birthday", "Falcon_BD" };
            BotTacticalRole[] blueRoles = { BotTacticalRole.FlagAttacker, BotTacticalRole.MidFlanker, BotTacticalRole.FlagAttacker, BotTacticalRole.BaseDefender };
            for (int i = 0; i < blueBotNames.Length; i++)
            {
                BuildSwatBot(blueBotNames[i], Team.Blue, blueRoles[i], blueSpawns[(i + 1) % blueSpawns.Length].position, Quaternion.Euler(0f, 0f, 0f), a);
            }

            string[] redBotNames = { "Player 5684", "nojo_tamil", "Player 5213", "Viper_Actual", "SandStorm_7" };
            BotTacticalRole[] redRoles = { BotTacticalRole.FlagAttacker, BotTacticalRole.FlagAttacker, BotTacticalRole.MidFlanker, BotTacticalRole.MidFlanker, BotTacticalRole.BaseDefender };
            for (int i = 0; i < redBotNames.Length; i++)
            {
                BuildSwatBot(redBotNames[i], Team.Red, redRoles[i], redSpawns[i % redSpawns.Length].position, Quaternion.Euler(0f, 180f, 0f), a);
            }

            // 11. Aerial Intro Flyover Camera (matches frames 00:08-00:10 "Loading match" courtyard view!)
            var flyCamGo = new GameObject("IntroFlyoverCamera");
            var flyCam = flyCamGo.AddComponent<Camera>();
            flyCam.fieldOfView = 60f;
            flyCam.cullingMask = ~LayerMask.GetMask("ViewModel", "Minimap");
            flyCamGo.AddComponent<UniversalAdditionalCameraData>();
            flyCamGo.transform.position = new Vector3(8.5f, 5.2f, -28.5f);
            flyCamGo.transform.rotation = Quaternion.Euler(14f, -22f, 0f);

            // 12. Orthographic Circular Minimap Camera
            var mmCamGo = new GameObject("MinimapCamera");
            var mmCam = mmCamGo.AddComponent<Camera>();
            mmCam.orthographic = true;
            mmCam.orthographicSize = 20f;
            mmCam.clearFlags = CameraClearFlags.SolidColor;
            mmCam.backgroundColor = new Color(0.11f, 0.12f, 0.15f, 1f);
            mmCam.cullingMask = LayerMask.GetMask("Minimap");
            mmCam.targetTexture = a.minimapRt;
            mmCamGo.AddComponent<UniversalAdditionalCameraData>();
            var mmFollow = mmCamGo.AddComponent<MinimapCameraFollow>();
            mmFollow.target = localPlayer.transform;
            mmFollow.height = 42f;
            mmFollow.rotateWithTarget = true;

            // 13. Match Manager, SoundPlayer & HUD Controller
            var sysGo = new GameObject("MatchSystems");
            var sp = sysGo.AddComponent<SoundPlayer>();
            sp.bank = a.audioBank;

            var match = sysGo.AddComponent<CaptureTheFlagMatch>();
            match.introFlyoverCamera = flyCam;
            match.localPlayer = localPlayer;
            match.blueFlag = blueFlag;
            match.redFlag = redFlag;
            match.blueBase = blueBase;
            match.redBase = redBase;
            match.blueSpawnPoints = blueSpawns;
            match.redSpawnPoints = redSpawns;
            match.midTacticalWaypoints = midWaypoints;

            var hud = sysGo.AddComponent<MatchHudController>();
            hud.sprites = a.spriteCatalog;
            hud.minimapTexture = a.minimapRt;
            hud.match = match;
            hud.localPlayer = localPlayer;

            EditorSceneManager.SaveScene(scene, SceneDir + "/Map_DesertTown.unity");
        }

        private static CombatActor BuildLocalFpsPlayer(Vector3 pos, Quaternion rot, BuiltAssets a, out Camera worldCam)
        {
            var playerGo = new GameObject("Player_FPS");
            playerGo.tag = "Player";
            playerGo.layer = LayerMask.NameToLayer("Player");
            playerGo.transform.SetPositionAndRotation(pos, rot);

            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.80f;
            cc.radius = 0.36f;
            cc.center = new Vector3(0f, 0.90f, 0f);
            cc.slopeLimit = 48f;
            cc.stepOffset = 0.38f;

            var actor = playerGo.AddComponent<CombatActor>();
            actor.displayName = "PLAYER 1818";
            actor.team = Team.Blue;
            actor.isLocalPlayer = true;

            var aimT = new GameObject("AimChestTarget").transform;
            aimT.SetParent(playerGo.transform, false);
            aimT.localPosition = new Vector3(0f, 1.32f, 0f);
            actor.aimTarget = aimT;

            // Local player hitbox so enemy bots & grenades hit accurately
            var bodyHbGo = new GameObject("PlayerBodyHitbox");
            bodyHbGo.layer = LayerMask.NameToLayer("Hitbox");
            bodyHbGo.transform.SetParent(playerGo.transform, false);
            bodyHbGo.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            var bodyCap = bodyHbGo.AddComponent<CapsuleCollider>();
            bodyCap.height = 1.65f;
            bodyCap.radius = 0.34f;
            var ph = playerGo.AddComponent<PlayerHealth>();
            actor.health = ph;
            var hb = bodyHbGo.AddComponent<Hitbox>();
            hb.zone = HitZone.Body;
            hb.ownerHealth = ph;

            playerGo.AddComponent<PlayerInputReader>();
            var motor = playerGo.AddComponent<PlayerMotor>();
            var look = playerGo.AddComponent<PlayerLook>();

            // Camera Pivot
            var pivot = new GameObject("CameraPivot").transform;
            pivot.SetParent(playerGo.transform, false);
            pivot.localPosition = new Vector3(0f, 1.62f, 0f);
            motor.cameraPivot = pivot;
            look.cameraPivot = pivot;

            // Main Base Camera
            var mainCamGo = new GameObject("Main Camera");
            mainCamGo.tag = "MainCamera";
            mainCamGo.transform.SetParent(pivot, false);
            worldCam = mainCamGo.AddComponent<Camera>();
            worldCam.fieldOfView = 75f;
            worldCam.nearClipPlane = 0.08f;
            worldCam.farClipPlane = 220f;
            worldCam.cullingMask = ~LayerMask.GetMask("ViewModel", "Minimap");
            mainCamGo.AddComponent<AudioListener>();
            var baseCamData = mainCamGo.AddComponent<UniversalAdditionalCameraData>();
            baseCamData.renderType = CameraRenderType.Base;
            look.worldCamera = worldCam;

            // Stacked URP Overlay ViewModel Camera (Gun & hands never clip walls!)
            var vmCamGo = new GameObject("ViewModelCamera");
            vmCamGo.transform.SetParent(mainCamGo.transform, false);
            var vmCam = vmCamGo.AddComponent<Camera>();
            vmCam.fieldOfView = 58f;
            vmCam.nearClipPlane = 0.02f;
            vmCam.farClipPlane = 4f;
            vmCam.cullingMask = LayerMask.GetMask("ViewModel");
            var vmCamData = vmCamGo.AddComponent<UniversalAdditionalCameraData>();
            vmCamData.renderType = CameraRenderType.Overlay;

            // Serialize Overlay camera into Base camera stack safely (works in both -nographics and GPU modes)
            var baseSo = new SerializedObject(baseCamData);
            var camsProp = baseSo.FindProperty("m_Cameras");
            if (camsProp != null)
            {
                camsProp.arraySize = 1;
                camsProp.GetArrayElementAtIndex(0).objectReferenceValue = vmCam;
                baseSo.ApplyModifiedPropertiesWithoutUndo();
            }

            var weaponPivot = new GameObject("WeaponPivot").transform;
            weaponPivot.SetParent(vmCamGo.transform, false);

            var wc = playerGo.AddComponent<FPSWeaponController>();
            wc.worldCamera = worldCam;
            wc.weaponPivot = weaponPivot;
            wc.grenadePrefab = a.grenadePrefab;
            wc.bulletDecalPrefab = a.bulletDecalPrefab;
            wc.tracerMaterial = a.tracerMat;
            wc.availableWeapons = new[] { a.wcMcx, a.wcAr01, a.wcAkm, a.wcHandgun };

            return actor;
        }

        private static CombatActor BuildSwatBot(string botName, Team team, BotTacticalRole role, Vector3 pos, Quaternion rot, BuiltAssets a)
        {
            var botGo = new GameObject($"Bot_{team}_{botName}");
            botGo.tag = "Bot";
            botGo.layer = LayerMask.NameToLayer("Enemy");
            botGo.transform.SetPositionAndRotation(pos, rot);

            var agent = botGo.AddComponent<NavMeshAgent>();
            agent.speed = 4.6f;
            agent.angularSpeed = 360f;
            agent.acceleration = 14f;
            agent.stoppingDistance = 0.6f;
            agent.radius = 0.36f;
            agent.height = 1.8f;

            var actor = botGo.AddComponent<CombatActor>();
            actor.displayName = botName;
            actor.team = team;
            actor.isLocalPlayer = false;

            var ph = botGo.AddComponent<PlayerHealth>();
            actor.health = ph;

            Transform eyePoint = null;
            Transform chestPoint = null;
            Transform muzzlePoint = null;
            Animator swatAnim = null;

            var swatAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Characters/Swat/Swat.fbx");
            if (swatAsset != null)
            {
                var visual = Object.Instantiate(swatAsset, botGo.transform);
                visual.name = "SwatModel";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                ApplySwatMaterials(visual, a);

                swatAnim = visual.GetComponent<Animator>();
                if (swatAnim != null)
                {
                    swatAnim.runtimeAnimatorController = a.botAnimator;
                    swatAnim.applyRootMotion = false;

                    Transform sock = AttachAlignedRifleSocket(visual, swatAnim);
                    Transform headBone = swatAnim.GetBoneTransform(HumanBodyBones.Head);
                    Transform chestBone = swatAnim.GetBoneTransform(HumanBodyBones.Chest) ?? swatAnim.GetBoneTransform(HumanBodyBones.Spine);
                    Transform hipsBone = swatAnim.GetBoneTransform(HumanBodyBones.Hips);

                    if (headBone != null)
                    {
                        AttachBoneHitbox(headBone, "HB_Head", HitZone.Head, 0.14f, 0.24f, ph);
                        var ep = new GameObject("EyePoint").transform;
                        ep.SetParent(headBone, false);
                        ep.localPosition = new Vector3(0f, 0.08f, 0.10f);
                        eyePoint = ep;
                    }
                    if (chestBone != null)
                    {
                        AttachBoneHitbox(chestBone, "HB_Torso", HitZone.Body, 0.22f, 0.56f, ph);
                        chestPoint = chestBone;

                        // Subtle team armband / shoulder indicator so Blue allies vs Red enemies read clearly at a glance
                        var badge = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        badge.name = "TeamShoulderPatch";
                        Object.DestroyImmediate(badge.GetComponent<Collider>());
                        badge.transform.SetParent(chestBone, false);
                        badge.transform.localPosition = new Vector3(0f, 0.16f, 0f);
                        badge.transform.localScale = new Vector3(0.42f, 0.07f, 0.28f);
                        badge.GetComponent<Renderer>().sharedMaterial = team == Team.Blue ? a.blueFlagMat : a.redFlagMat;
                    }
                    if (hipsBone != null)
                    {
                        AttachBoneHitbox(hipsBone, "HB_Legs", HitZone.Limb, 0.20f, 0.72f, ph, new Vector3(0f, -0.35f, 0f));
                    }
                    if (sock != null && a.wcMcx != null && a.wcMcx.modelPrefab != null)
                    {
                        var gun = Object.Instantiate(a.wcMcx.modelPrefab, sock);
                        gun.name = "EquippedRifle";
                        gun.transform.localPosition = Vector3.zero;
                        gun.transform.localRotation = Quaternion.identity;
                        Transform arms = gun.transform.Find("TacticalForearms");
                        if (arms != null) Object.DestroyImmediate(arms.gameObject);
                        muzzlePoint = FindChildRecursive(gun.transform, "MuzzlePoint");
                    }
                }
            }

            // Fallback compound hitboxes if bone lookup missed
            if (chestPoint == null)
            {
                var ct = new GameObject("ChestTarget").transform;
                ct.SetParent(botGo.transform, false);
                ct.localPosition = new Vector3(0f, 1.30f, 0f);
                chestPoint = ct;
                AttachBoneHitbox(botGo.transform, "HB_BodyFallback", HitZone.Body, 0.34f, 1.6f, ph, new Vector3(0f, 0.9f, 0f));
            }
            actor.aimTarget = chestPoint;

            // Minimap team dot
            var mmDot = GameObject.CreatePrimitive(PrimitiveType.Quad);
            mmDot.name = "MinimapActorDot";
            Object.DestroyImmediate(mmDot.GetComponent<Collider>());
            mmDot.layer = LayerMask.NameToLayer("Minimap");
            mmDot.transform.SetParent(botGo.transform, false);
            mmDot.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            mmDot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            mmDot.transform.localScale = Vector3.one * 1.45f;
            mmDot.GetComponent<Renderer>().sharedMaterial = team == Team.Blue ? a.minimapBlueMat : a.minimapRedMat;

            // World-space overhead teammate chevron / enemy target nameplate
            var tagRoot = new GameObject("OverheadBillboard");
            tagRoot.transform.SetParent(botGo.transform, false);
            tagRoot.transform.localPosition = new Vector3(0f, 2.04f, 0f);
            tagRoot.transform.localScale = Vector3.one * 0.0032f;
            var tagCanvas = tagRoot.AddComponent<Canvas>();
            tagCanvas.renderMode = RenderMode.WorldSpace;
            var tagRt = tagRoot.GetComponent<RectTransform>();
            tagRt.sizeDelta = new Vector2(360f, 52f);

            var txtGo = new GameObject("Label", typeof(RectTransform));
            txtGo.transform.SetParent(tagRoot.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.sizeDelta = Vector2.zero;
            var uiTxt = txtGo.AddComponent<Text>();
            uiTxt.font = TacticalUiFactory.GetBuiltinFont();
            uiTxt.text = botName;
            uiTxt.fontSize = 26;
            uiTxt.fontStyle = FontStyle.Bold;
            uiTxt.alignment = TextAnchor.MiddleCenter;

            var overhead = botGo.AddComponent<BotOverheadTag>();
            overhead.actor = actor;
            overhead.labelText = uiTxt;
            overhead.billboardRoot = tagRoot.transform;

            var ai = botGo.AddComponent<TacticalBotAI>();
            ai.role = role;
            ai.eyePoint = eyePoint;
            ai.muzzlePoint = muzzlePoint;
            ai.animator = swatAnim;
            ai.muzzleFlashPrefab = a.wcMcx.muzzleFlashPrefab;
            ai.tracerMaterial = a.tracerMat;
            ai.fireClips = a.audioBank.rifleFireClips;
            ai.weaponDisplayName = team == Team.Blue ? "MCX TACTICAL" : "AKM HEAVY";

            return actor;
        }

        private static void AttachBoneHitbox(Transform bone, string name, HitZone zone, float radius, float height, PlayerHealth owner, Vector3? offset = null)
        {
            var go = new GameObject(name);
            go.layer = LayerMask.NameToLayer("Hitbox");
            go.transform.SetParent(bone, false);
            go.transform.localPosition = offset ?? Vector3.zero;
            var cap = go.AddComponent<CapsuleCollider>();
            cap.radius = radius;
            cap.height = height;
            var hb = go.AddComponent<Hitbox>();
            hb.zone = zone;
            hb.ownerHealth = owner;
        }

        private static void BuildFlagAndBase(Team team, Vector3 basePos, BuiltAssets a, out CTFFlag flag, out CTFFlagBase flagBase)
        {
            // Base glowing ring + capture trigger (matches glowing blue circle at 00:17-00:20!)
            var baseGo = new GameObject($"FlagBase_{team}");
            baseGo.layer = LayerMask.NameToLayer("Pickup");
            baseGo.transform.position = basePos;

            var baseTrig = baseGo.AddComponent<SphereCollider>();
            baseTrig.isTrigger = true;
            baseTrig.radius = 2.1f;

            var ringQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ringQuad.name = "GlowingCaptureRing";
            Object.DestroyImmediate(ringQuad.GetComponent<Collider>());
            ringQuad.transform.SetParent(baseGo.transform, false);
            ringQuad.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            ringQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ringQuad.transform.localScale = Vector3.one * 3.8f;
            var ringRend = ringQuad.GetComponent<Renderer>();
            ringRend.sharedMaterial = team == Team.Blue ? a.blueRingMat : a.redRingMat;
            ringRend.shadowCastingMode = ShadowCastingMode.Off;

            var homeAnchor = new GameObject("FlagHomeAnchor").transform;
            homeAnchor.SetParent(baseGo.transform, false);
            homeAnchor.localPosition = Vector3.zero;

            flagBase = baseGo.AddComponent<CTFFlagBase>();
            flagBase.baseTeam = team;
            flagBase.ringRenderer = ringRend;

            // Flag Object (Pole + Waving Cloth + Minimap Icon + Pickup Trigger)
            var flagGo = new GameObject($"CTFFlag_{team}");
            flagGo.tag = "Flag";
            flagGo.layer = LayerMask.NameToLayer("Pickup");
            flagGo.transform.position = basePos;

            var flagTrig = flagGo.AddComponent<SphereCollider>();
            flagTrig.isTrigger = true;
            flagTrig.radius = 1.65f;

            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "FlagPole";
            Object.DestroyImmediate(pole.GetComponent<Collider>());
            pole.transform.SetParent(flagGo.transform, false);
            pole.transform.localPosition = new Vector3(0f, 1.35f, 0f);
            pole.transform.localScale = new Vector3(0.06f, 1.35f, 0.06f);
            pole.GetComponent<Renderer>().sharedMaterial = a.darkMetalMat;

            var clothPivot = new GameObject("FlagClothPivot").transform;
            clothPivot.SetParent(flagGo.transform, false);
            clothPivot.localPosition = new Vector3(0f, 2.25f, 0f);

            var cloth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cloth.name = "FlagCloth";
            Object.DestroyImmediate(cloth.GetComponent<Collider>());
            cloth.transform.SetParent(clothPivot, false);
            cloth.transform.localPosition = new Vector3(0.48f, 0f, 0f);
            cloth.transform.localScale = new Vector3(0.95f, 0.62f, 0.04f);
            cloth.GetComponent<Renderer>().sharedMaterial = team == Team.Blue ? a.blueFlagMat : a.redFlagMat;

            var mmFlag = GameObject.CreatePrimitive(PrimitiveType.Quad);
            mmFlag.name = "MinimapFlagIcon";
            Object.DestroyImmediate(mmFlag.GetComponent<Collider>());
            mmFlag.layer = LayerMask.NameToLayer("Minimap");
            mmFlag.transform.SetParent(flagGo.transform, false);
            mmFlag.transform.localPosition = new Vector3(0f, 4.0f, 0f);
            mmFlag.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            mmFlag.transform.localScale = Vector3.one * 2.1f;
            mmFlag.GetComponent<Renderer>().sharedMaterial = team == Team.Blue ? a.minimapFlagBlueMat : a.minimapFlagRedMat;

            flag = flagGo.AddComponent<CTFFlag>();
            flag.flagTeam = team;
            flag.homeAnchor = homeAnchor;
            flag.flagClothMesh = clothPivot;
        }

        private static GameObject CreateEnvBox(string name, Transform parent, Transform minimapParent, Vector3 center, Vector3 size, Material mat, int envLayer, int mmLayer, Material mmMat)
        {
            var go = CreateBox(name, parent, center, size, mat);
            go.layer = envLayer;
            go.isStatic = true;

            if (minimapParent != null && mmMat != null)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "MM_" + name;
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.layer = mmLayer;
                q.transform.SetParent(minimapParent, false);
                q.transform.position = new Vector3(center.x, 8.5f, center.z);
                q.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                q.transform.localScale = new Vector3(size.x, size.z, 1f);
                q.GetComponent<Renderer>().sharedMaterial = mmMat;
            }
            return go;
        }

        private static void CreateRamp(string name, Transform parent, Vector3 center, Vector3 size, float pitchDeg, Material mat, int layer)
        {
            var go = CreateBox(name, parent, center, size, mat);
            go.transform.rotation = Quaternion.Euler(pitchDeg, 0f, 0f);
            go.layer = layer;
            go.isStatic = true;
        }

        private static void CreateCrateCluster(Transform parent, Vector3 basePos, Material crateMat, int layer)
        {
            var c1 = CreateBox("WoodCrate_A", parent, basePos + new Vector3(0f, 0.65f, 0f), new Vector3(1.3f, 1.3f, 1.3f), crateMat);
            c1.layer = layer;
            var c2 = CreateBox("WoodCrate_B", parent, basePos + new Vector3(1.35f, 0.55f, 0.2f), new Vector3(1.1f, 1.1f, 1.1f), crateMat);
            c2.transform.rotation = Quaternion.Euler(0f, 14f, 0f);
            c2.layer = layer;
            var c3 = CreateBox("WoodCrate_Top", parent, basePos + new Vector3(0.4f, 1.75f, 0.05f), new Vector3(1.0f, 0.9f, 1.0f), crateMat);
            c3.transform.rotation = Quaternion.Euler(0f, -18f, 0f);
            c3.layer = layer;
        }

        private static void CreateBarrelPair(Transform parent, Vector3 basePos, Material barrelMat, int layer)
        {
            var b1 = CreateCylinder("BlueBarrel_1", parent, basePos + new Vector3(0f, 0.58f, 0f), new Vector3(0.76f, 0.58f, 0.76f), barrelMat);
            b1.layer = layer;
            var b2 = CreateCylinder("BlueBarrel_2", parent, basePos + new Vector3(0.88f, 0.58f, 0.32f), new Vector3(0.76f, 0.58f, 0.76f), barrelMat);
            b2.layer = layer;
        }

        private static void BuildWoodenLadder(Transform parent, Vector3 basePos, float yawDeg, float height, Material woodMat)
        {
            var root = new GameObject("WoodenLadder");
            root.transform.SetParent(parent, false);
            root.transform.position = basePos;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            var railL = CreateBox("RailL", root.transform, Vector3.zero, new Vector3(0.08f, height, 0.08f), woodMat);
            railL.transform.localPosition = new Vector3(-0.28f, height * 0.5f, 0f);
            railL.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);

            var railR = CreateBox("RailR", root.transform, Vector3.zero, new Vector3(0.08f, height, 0.08f), woodMat);
            railR.transform.localPosition = new Vector3(0.28f, height * 0.5f, 0f);
            railR.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);

            int rungs = Mathf.Max(4, Mathf.RoundToInt(height / 0.42f));
            for (int i = 0; i < rungs; i++)
            {
                float y = 0.35f + i * ((height - 0.5f) / rungs);
                var rung = CreateBox($"Rung_{i}", root.transform, Vector3.zero, new Vector3(0.56f, 0.05f, 0.06f), woodMat);
                Object.DestroyImmediate(rung.GetComponent<Collider>());
                rung.transform.localPosition = new Vector3(0f, y, (height * 0.5f - y) * 0.10f);
            }

            // Climb trigger zone for PlayerMotor!
            var trigGo = new GameObject("LadderClimbTrigger");
            trigGo.transform.SetParent(root.transform, false);
            trigGo.transform.localPosition = new Vector3(0f, height * 0.5f, -0.32f);
            var bc = trigGo.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(0.85f, height + 0.6f, 0.85f);
            trigGo.AddComponent<LadderZone>();
        }

        private static void PlaceDesertBuilding(Transform parent, int variant, Vector3 pos, float yawDeg, float targetHeightMeters)
        {
            int v = Mathf.Clamp(variant, 1, 5);
            string path = $"Assets/Desert Buildings/Models/Desert_Building_V{v}.fbx";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Desert Buildings/Prefabs/Desert_Building_V{v}.prefab");
            if (prefab == null) return;

            var inst = Object.Instantiate(prefab, parent);
            inst.name = $"Desert_Building_V{v}";
            inst.transform.position = Vector3.zero;
            inst.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            inst.transform.localScale = Vector3.one;

            Bounds b = ComputeWorldBounds(inst);
            float h = Mathf.Max(0.05f, b.size.y);
            float normScale = (targetHeightMeters > 2f ? targetHeightMeters : 8.5f) / h;
            inst.transform.localScale = Vector3.one * normScale;

            b = ComputeWorldBounds(inst);
            inst.transform.position += new Vector3(pos.x - b.center.x, -b.min.y, pos.z - b.center.z);

            Material bMat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Desert Buildings/Materials/Desert_Building_V{v}.mat");
            int envLayer = LayerMask.NameToLayer("Environment");
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (bMat != null) r.sharedMaterial = bMat;
            }
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>(true))
            {
                mf.gameObject.layer = envLayer;
                if (mf.GetComponent<Collider>() == null && mf.sharedMesh != null)
                {
                    mf.gameObject.AddComponent<MeshCollider>();
                }
            }
        }

        private static Transform[] CreateTransformPoints(string groupName, Vector3[] coords, float defaultYaw)
        {
            var grp = new GameObject(groupName).transform;
            var list = new Transform[coords.Length];
            for (int i = 0; i < coords.Length; i++)
            {
                var p = new GameObject($"{groupName}_{i}").transform;
                p.SetParent(grp, false);
                p.position = coords[i];
                p.rotation = Quaternion.Euler(0f, defaultYaw, 0f);
                list[i] = p;
            }
            return list;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject CreateCylinder(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static T CreateOrLoadSO<T>(string path) where T : ScriptableObject
        {
            T so = AssetDatabase.LoadAssetAtPath<T>(path);
            if (so == null)
            {
                so = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(so, path);
            }
            return so;
        }

        private static Sprite LoadSprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);

        private static GameObject LoadFirstPrefab(params string[] paths)
        {
            foreach (var p in paths)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go != null) return go;
            }
            return null;
        }

        private static AudioClip LoadFirstClip(params string[] paths)
        {
            foreach (var p in paths)
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                if (c != null) return c;
            }
            return null;
        }

        private static AudioClip[] LoadClips(params string[] paths)
        {
            var list = new List<AudioClip>();
            foreach (var p in paths)
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                if (c != null) list.Add(c);
            }
            return list.ToArray();
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent.name == targetName) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var f = FindChildRecursive(parent.GetChild(i), targetName);
                if (f != null) return f;
            }
            return null;
        }
    }
}

