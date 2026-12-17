using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CombatStrike.AI;
using CombatStrike.Core;
using CombatStrike.Modes;
using CombatStrike.Player;
using CombatStrike.UI;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CombatStrike.EditorTools
{
    /// <summary>
    /// Non-destructive editor tool that:
    /// 1. Organizes Assets/_Project/Scenes/Map_DesertTown.unity into clean Hierarchy groups
    ///    using SetParent(..., worldPositionStays: true) without moving, rotating, scaling,
    ///    or deleting any existing GameObjects, and without touching NavMesh data.
    /// 2. Creates normalized, Environment-layered, MeshCollider-ready Desert_Building_V1..V5
    ///    prefabs under Assets/_Project/Prefabs/Environment/ without modifying Assets/Desert Buildings/
    ///    and without placing any new objects into Map_DesertTown.unity.
    /// 3. Verifies world transforms, NavMesh integrity, and all gameplay system references.
    /// </summary>
    public static class MapDesertTownManualPrep
    {
        private const string ScenePath = "Assets/_Project/Scenes/Map_DesertTown.unity";
        private const string EnvPrefabDir = "Assets/_Project/Prefabs/Environment";
        private const string ReportPath = "Logs/MapDesertTown_PrepVerification.txt";

        private struct TransformSnapshot
        {
            public string Key;
            public string Name;
            public Vector3 WorldPos;
            public Quaternion WorldRot;
            public Vector3 LossyScale;
            public int ComponentCount;
        }

        public static void RunAllAndVerify()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Map_DesertTown Manual Editing Prep & Verification ===");
            sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

            try
            {
                // Step A: Create normalized building prefabs in an isolated empty scene (never touching Map_DesertTown)
                CreateNormalizedDesertBuildingPrefabs(sb);

                // Step B: Organize Map_DesertTown.unity non-destructively and verify transforms & gameplay
                OrganizeAndVerifyDesertTownScene(sb);

                // Step C: Re-open Map_DesertTown.unity cleanly from disk to verify load & gameplay integrity
                VerifyCleanSceneReload(sb);

                sb.AppendLine("\nOVERALL RESULT: PASS");
            }
            catch (Exception ex)
            {
                sb.AppendLine("\nOVERALL RESULT: FAIL");
                sb.AppendLine(ex.ToString());
                Debug.LogError("[MapDesertTownManualPrep] FAILED: " + ex);
                throw;
            }
            finally
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
                File.WriteAllText(ReportPath, sb.ToString());
                Debug.Log("[MapDesertTownManualPrep] Report written to " + ReportPath);
            }
        }

        [MenuItem("CombatStrike/Level Design/Generate Normalized Desert Building Prefabs")]
        public static void MenuGenerateNormalizedPrefabs()
        {
            var sb = new StringBuilder();
            CreateNormalizedDesertBuildingPrefabs(sb);
            Debug.Log(sb.ToString());
        }

        private static void CreateNormalizedDesertBuildingPrefabs(StringBuilder sb)
        {
            sb.AppendLine("\n--- Change #3: Normalized Desert Building Prefabs ---");
            Directory.CreateDirectory(EnvPrefabDir);
            AssetDatabase.Refresh();

            int envLayer = LayerMask.NameToLayer("Environment");
            if (envLayer < 0)
                throw new InvalidOperationException("Layer 'Environment' not found in TagManager.");

            // Use an isolated empty scene so Map_DesertTown is never touched while building prefabs
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            for (int v = 1; v <= 5; v++)
            {
                string fbxPath = $"Assets/Desert Buildings/Models/Desert_Building_V{v}.fbx";
                GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (source == null)
                    source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Desert Buildings/Prefabs/Desert_Building_V{v}.prefab");
                if (source == null)
                    throw new FileNotFoundException($"Could not load Desert Building V{v} source asset.");

                Material bMat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Desert Buildings/Materials/Desert_Building_V{v}.mat");

                var root = new GameObject($"Desert_Building_V{v}_Normalized");
                root.transform.position = Vector3.zero;
                root.transform.rotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;
                root.layer = envLayer;
                root.hideFlags = HideFlags.None;

                var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
                if (model == null)
                    model = UnityEngine.Object.Instantiate(source);

                // Unpack so the normalized prefab is completely self-contained and never alters original assets
                if (PrefabUtility.IsAnyPrefabInstanceRoot(model))
                    PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                model.name = $"Desert_Building_V{v}_Mesh";
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = Vector3.zero;
                // Blender FBX buildings require -90 deg X rotation to stand upright!
                model.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                model.transform.localScale = Vector3.one;

                Bounds b = ComputeWorldBounds(model);
                float height = Mathf.Max(0.05f, b.size.y);
                float normScale = 8.5f / height;
                model.transform.localScale = Vector3.one * normScale;

                b = ComputeWorldBounds(model);
                model.transform.position += new Vector3(-b.center.x, -b.min.y, -b.center.z);

                int rendererCount = 0;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    t.gameObject.layer = envLayer;
                    t.gameObject.hideFlags = HideFlags.None;
                }

                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (bMat != null) r.sharedMaterial = bMat;
                    rendererCount++;
                }

                // Strip any concave MeshColliders and attach a single clean convex-equivalent BoxCollider on root
                foreach (var col in root.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(col);

                Bounds finalBounds = ComputeWorldBounds(root);
                var boxCol = root.AddComponent<BoxCollider>();
                boxCol.center = finalBounds.center;
                boxCol.size = finalBounds.size;
                int colliderCount = 1;
                string prefabPath = $"{EnvPrefabDir}/Desert_Building_V{v}.prefab";
                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                UnityEngine.Object.DestroyImmediate(root);

                if (savedPrefab == null)
                    throw new InvalidOperationException("Failed to save normalized prefab: " + prefabPath);

                sb.AppendLine($"Created {prefabPath} | boundsSize={finalBounds.size:F2} | minY={finalBounds.min.y:F3} | renderers={rendererCount} | colliders={colliderCount} | layer=Environment");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void OrganizeAndVerifyDesertTownScene(StringBuilder sb)
        {
            sb.AppendLine("\n--- Change #2: Organize Map_DesertTown.unity (Non-Destructive) ---");
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
                throw new InvalidOperationException("Failed to open scene: " + ScenePath);

            int envLayer = LayerMask.NameToLayer("Environment");
            if (envLayer < 0)
                throw new InvalidOperationException("Layer 'Environment' not found.");

            // Snapshot EVERY existing Transform in the scene BEFORE any change
            var allOriginalTransforms = GetAllTransformsInScene(scene);
            var snapshots = new Dictionary<Transform, TransformSnapshot>(allOriginalTransforms.Count);
            var originalKeyCounts = new Dictionary<string, int>();

            foreach (var t in allOriginalTransforms)
            {
                string baseKey = t.name;
                if (!originalKeyCounts.ContainsKey(baseKey)) originalKeyCounts[baseKey] = 0;
                int idx = originalKeyCounts[baseKey]++;
                snapshots[t] = new TransformSnapshot
                {
                    Key = $"{baseKey}#{idx}",
                    Name = t.name,
                    WorldPos = t.position,
                    WorldRot = t.rotation,
                    LossyScale = t.lossyScale,
                    ComponentCount = t.GetComponents<Component>().Length
                };
            }

            // Record NavMeshData reference BEFORE changes
            var navSurfaceBefore = UnityEngine.Object.FindFirstObjectByType<NavMeshSurface>();
            if (navSurfaceBefore == null)
                throw new InvalidOperationException("ArenaNavMesh NavMeshSurface not found!");
            var navDataBefore = navSurfaceBefore.navMeshData;
            var navDataIdBefore = navDataBefore != null ? navDataBefore.GetEntityId().ToString() : "none";
            Bounds navBoundsBefore = navDataBefore != null ? navDataBefore.sourceBounds : default;

            sb.AppendLine($"Snapshot captured: {allOriginalTransforms.Count} existing Transforms in Map_DesertTown.unity.");
            sb.AppendLine($"NavMeshData before: {(navDataBefore != null ? navDataBefore.name : "NULL")} (id={navDataIdBefore}, bounds={navBoundsBefore.size:F2})");

            // Create clean root groups (all at identity transform) — reuse if already present
            Transform envGroup = GetOrCreateRootGroup(scene, "Environment");
            Transform envGround = GetOrCreateChildGroup(envGroup, "Ground_&_Perimeter");
            Transform envBuildings = GetOrCreateChildGroup(envGroup, "Buildings");
            Transform envStructures = GetOrCreateChildGroup(envGroup, "Structures_&_Ramps");
            Transform envContainers = GetOrCreateChildGroup(envGroup, "Containers");
            Transform envProps = GetOrCreateChildGroup(envGroup, "Props_&_Cover");
            Transform envLighting = GetOrCreateChildGroup(envGroup, "Lighting");

            Transform navGroup = GetOrCreateRootGroup(scene, "Navigation");

            Transform gameplayGroup = GetOrCreateRootGroup(scene, "Gameplay");
            Transform gpPlayer = GetOrCreateChildGroup(gameplayGroup, "Player");
            Transform gpBots = GetOrCreateChildGroup(gameplayGroup, "AI_Bots");
            Transform gpObjectives = GetOrCreateChildGroup(gameplayGroup, "Objectives");
            Transform gpSpawns = GetOrCreateChildGroup(gameplayGroup, "Spawns_&_Waypoints");

            Transform systemsGroup = GetOrCreateRootGroup(scene, "Systems");
            Transform sysCameras = GetOrCreateChildGroup(systemsGroup, "Cameras");

            var newContainerSet = new HashSet<Transform>
            {
                envGroup, envGround, envBuildings, envStructures, envContainers, envProps, envLighting,
                navGroup,
                gameplayGroup, gpPlayer, gpBots, gpObjectives, gpSpawns,
                systemsGroup, sysCameras
            };

            // 1. Reorganize children of Map_DesertTown_Geometry WITHOUT deleting Map_DesertTown_Geometry
            var rootObjects = scene.GetRootGameObjects();
            Transform mapGeom = null;
            foreach (var go in rootObjects)
            {
                if (go.name == "Map_DesertTown_Geometry")
                {
                    mapGeom = go.transform;
                    break;
                }
            }

            if (mapGeom != null)
            {
                var geomChildren = new List<Transform>();
                for (int i = 0; i < mapGeom.childCount; i++)
                    geomChildren.Add(mapGeom.GetChild(i));

                foreach (var child in geomChildren)
                {
                    Transform targetParent = ClassifyEnvironmentObject(child.name, envGround, envBuildings, envStructures, envContainers, envProps, envLighting);
                    child.SetParent(targetParent, worldPositionStays: true);
                }

                // Preserve Map_DesertTown_Geometry itself without deleting it!
                mapGeom.SetParent(envGroup, worldPositionStays: true);
            }

            // 2. Reorganize all other original root objects into their groups
            rootObjects = scene.GetRootGameObjects();
            foreach (var go in rootObjects)
            {
                Transform t = go.transform;
                if (newContainerSet.Contains(t))
                    continue;

                string n = go.name;
                if (n == "DirectionalSun")
                {
                    t.SetParent(envLighting, worldPositionStays: true);
                }
                else if (n == "ArenaNavMesh" || go.GetComponent<NavMeshSurface>() != null)
                {
                    t.SetParent(navGroup, worldPositionStays: true);
                }
                else if (n == "Player_FPS" || go.CompareTag("Player"))
                {
                    t.SetParent(gpPlayer, worldPositionStays: true);
                }
                else if (go.GetComponent<TacticalBotAI>() != null)
                {
                    t.SetParent(gpBots, worldPositionStays: true);
                }
                else if (go.GetComponent<CTFFlag>() != null || go.GetComponent<CTFFlagBase>() != null || n.StartsWith("CTF_"))
                {
                    t.SetParent(gpObjectives, worldPositionStays: true);
                }
                else if (n == "BlueSpawns" || n == "RedSpawns" || n == "MidTacticalWaypoints")
                {
                    t.SetParent(gpSpawns, worldPositionStays: true);
                }
                else if (n == "MatchSystems" || go.GetComponent<CaptureTheFlagMatch>() != null)
                {
                    t.SetParent(systemsGroup, worldPositionStays: true);
                }
                else if (n == "IntroFlyoverCamera" || n == "MinimapCamera" || go.GetComponent<Camera>() != null)
                {
                    t.SetParent(sysCameras, worldPositionStays: true);
                }
                else if (n == "Minimap_Blocks")
                {
                    t.SetParent(systemsGroup, worldPositionStays: true);
                }
            }

            // Set deterministic sibling order of top-level groups
            envGroup.SetSiblingIndex(0);
            navGroup.SetSiblingIndex(1);
            gameplayGroup.SetSiblingIndex(2);
            systemsGroup.SetSiblingIndex(3);

            // 3. Ensure environment geometry objects are pickable, HideFlags.None, and on Environment layer
            //    (excluding Lighting and any LadderZone / trigger colliders)
            Transform[] envGeometryGroups = { envGround, envBuildings, envStructures, envContainers, envProps };
            int envObjectsChecked = 0;
            int layerUpdatedCount = 0;
            int hideFlagsClearedCount = 0;

            foreach (var grp in envGeometryGroups)
            {
                grp.gameObject.hideFlags = HideFlags.None;
                SceneVisibilityManager.instance.EnablePicking(grp.gameObject, true);
                SceneVisibilityManager.instance.Show(grp.gameObject, true);

                foreach (var t in grp.GetComponentsInChildren<Transform>(true))
                {
                    if (t == grp) continue;
                    var g = t.gameObject;
                    envObjectsChecked++;

                    if (g.hideFlags != HideFlags.None)
                    {
                        g.hideFlags = HideFlags.None;
                        hideFlagsClearedCount++;
                    }

                    SceneVisibilityManager.instance.EnablePicking(g, true);
                    SceneVisibilityManager.instance.Show(g, true);

                    bool isTriggerOrLadder = g.GetComponent<LadderZone>() != null
                        || (g.GetComponent<Collider>() != null && g.GetComponent<Collider>().isTrigger);

                    if (!isTriggerOrLadder && g.layer != envLayer)
                    {
                        g.layer = envLayer;
                        layerUpdatedCount++;
                    }
                }
            }

            sb.AppendLine($"Environment geometry checked: {envObjectsChecked} | Layers fixed to Environment: {layerUpdatedCount} | HideFlags cleared: {hideFlagsClearedCount}");

            // 4. Verify EVERY original Transform still exists and retained exact world pos/rot/scale
            int transformMismatches = 0;
            int missingObjects = 0;
            float maxPosDelta = 0f;
            float maxRotDelta = 0f;
            float maxScaleDelta = 0f;

            foreach (var kv in snapshots)
            {
                Transform t = kv.Key;
                TransformSnapshot snap = kv.Value;

                if (t == null)
                {
                    missingObjects++;
                    sb.AppendLine($"ERROR: Original object deleted/missing: {snap.Key}");
                    continue;
                }

                float posDelta = Vector3.Distance(t.position, snap.WorldPos);
                float rotDelta = Quaternion.Angle(t.rotation, snap.WorldRot);
                float scaleDelta = Vector3.Distance(t.lossyScale, snap.LossyScale);

                maxPosDelta = Mathf.Max(maxPosDelta, posDelta);
                maxRotDelta = Mathf.Max(maxRotDelta, rotDelta);
                maxScaleDelta = Mathf.Max(maxScaleDelta, scaleDelta);

                if (posDelta > 1e-4f || rotDelta > 1e-3f || scaleDelta > 1e-4f)
                {
                    transformMismatches++;
                    sb.AppendLine($"ERROR: Transform changed on {snap.Name}: posDelta={posDelta:F6}, rotDelta={rotDelta:F6}, scaleDelta={scaleDelta:F6}");
                }
            }

            sb.AppendLine($"Immediate Transform Verification: originalCount={snapshots.Count}, missing={missingObjects}, mismatches={transformMismatches}, maxPosDelta={maxPosDelta:E2}, maxRotDelta={maxRotDelta:E2}, maxScaleDelta={maxScaleDelta:E2}");

            if (missingObjects > 0 || transformMismatches > 0)
                throw new InvalidOperationException($"Transform/preservation check failed! missing={missingObjects}, mismatches={transformMismatches}");

            // Verify NavMeshData was NOT touched
            var navSurfaceAfter = UnityEngine.Object.FindFirstObjectByType<NavMeshSurface>();
            if (navSurfaceAfter == null || navSurfaceAfter.navMeshData == null || navSurfaceAfter.navMeshData != navDataBefore)
                throw new InvalidOperationException("NavMeshSurface or NavMeshData changed unexpectedly!");
            sb.AppendLine($"NavMeshData untouched: {navSurfaceAfter.navMeshData.name} (id={navSurfaceAfter.navMeshData.GetEntityId()}, bounds={navSurfaceAfter.navMeshData.sourceBounds.size:F2})");

            // Save the organized scene
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            if (!saved)
                throw new InvalidOperationException("EditorSceneManager.SaveScene returned false!");
            sb.AppendLine("Saved Map_DesertTown.unity successfully.");

            // Store expected snapshots by name+position for post-reload verification
            _savedSnapshots = snapshots.Values.ToList();
            _expectedNavBounds = navBoundsBefore;
        }

        private static List<TransformSnapshot> _savedSnapshots;
        private static Bounds _expectedNavBounds;

        private static void VerifyCleanSceneReload(StringBuilder sb)
        {
            sb.AppendLine("\n--- Clean Reload & Gameplay Integrity Verification ---");
            // Open an empty scene first, then reload Map_DesertTown from disk
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Failed to reload Map_DesertTown.unity from disk!");

            // 1. Verify no missing scripts anywhere in scene
            int missingScripts = 0;
            var reloadedTransforms = GetAllTransformsInScene(scene);
            foreach (var t in reloadedTransforms)
            {
                int m = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                if (m > 0)
                {
                    missingScripts += m;
                    sb.AppendLine($"ERROR: Missing script on {t.name}");
                }
            }
            sb.AppendLine($"Reloaded Transforms: {reloadedTransforms.Count} | Missing scripts: {missingScripts}");
            if (missingScripts > 0)
                throw new InvalidOperationException($"Found {missingScripts} missing script(s) in reloaded scene!");

            // 2. Verify every original Transform's world pos/rot/scale still exists identically after disk reload
            var remaining = new List<Transform>(reloadedTransforms);
            int postReloadMissing = 0;
            float maxPosDelta = 0f;
            float maxRotDelta = 0f;
            float maxScaleDelta = 0f;

            foreach (var snap in _savedSnapshots)
            {
                int matchIdx = -1;
                float bestScore = float.MaxValue;
                for (int i = 0; i < remaining.Count; i++)
                {
                    var rt = remaining[i];
                    if (rt.name != snap.Name) continue;
                    float pd = Vector3.Distance(rt.position, snap.WorldPos);
                    float rd = Quaternion.Angle(rt.rotation, snap.WorldRot);
                    float sd = Vector3.Distance(rt.lossyScale, snap.LossyScale);
                    float score = pd + rd * 0.01f + sd;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        matchIdx = i;
                    }
                }

                if (matchIdx < 0)
                {
                    postReloadMissing++;
                    sb.AppendLine($"ERROR: Post-reload missing object: {snap.Name}");
                    continue;
                }

                var matched = remaining[matchIdx];
                remaining.RemoveAt(matchIdx);
                float posD = Vector3.Distance(matched.position, snap.WorldPos);
                float rotD = Quaternion.Angle(matched.rotation, snap.WorldRot);
                float scaleD = Vector3.Distance(matched.lossyScale, snap.LossyScale);
                maxPosDelta = Mathf.Max(maxPosDelta, posD);
                maxRotDelta = Mathf.Max(maxRotDelta, rotD);
                maxScaleDelta = Mathf.Max(maxScaleDelta, scaleD);

                if (posD > 1e-4f || rotD > 1e-3f || scaleD > 1e-4f)
                    throw new InvalidOperationException($"Post-reload transform mismatch on {snap.Name}: posD={posD}, rotD={rotD}, scaleD={scaleD}");
            }

            if (postReloadMissing > 0)
                throw new InvalidOperationException($"Post-reload missing {postReloadMissing} original objects!");

            sb.AppendLine($"Post-Reload Transform Verification: all {_savedSnapshots.Count} original objects matched | new folder containers={remaining.Count} | maxPosDelta={maxPosDelta:E2}, maxRotDelta={maxRotDelta:E2}, maxScaleDelta={maxScaleDelta:E2}");

            // 3. Verify Gameplay Systems & References
            var match = UnityEngine.Object.FindFirstObjectByType<CaptureTheFlagMatch>();
            var hud = UnityEngine.Object.FindFirstObjectByType<MatchHudController>();
            var sound = UnityEngine.Object.FindFirstObjectByType<SoundPlayer>();
            var mmFollow = UnityEngine.Object.FindFirstObjectByType<MinimapCameraFollow>();
            var nav = UnityEngine.Object.FindFirstObjectByType<NavMeshSurface>();
            var bots = UnityEngine.Object.FindObjectsByType<TacticalBotAI>(FindObjectsSortMode.None);
            var ladders = UnityEngine.Object.FindObjectsByType<LadderZone>(FindObjectsSortMode.None);

            AssertNotNull(match, "CaptureTheFlagMatch");
            AssertNotNull(match.introFlyoverCamera, "match.introFlyoverCamera");
            AssertNotNull(match.localPlayer, "match.localPlayer");
            AssertNotNull(match.blueFlag, "match.blueFlag");
            AssertNotNull(match.redFlag, "match.redFlag");
            AssertNotNull(match.blueBase, "match.blueBase");
            AssertNotNull(match.redBase, "match.redBase");
            AssertNotNull(match.blueBase.ownFlag, "blueBase.ownFlag");
            AssertNotNull(match.blueBase.enemyFlag, "blueBase.enemyFlag");
            AssertNotNull(match.redBase.ownFlag, "redBase.ownFlag");
            AssertNotNull(match.redBase.enemyFlag, "redBase.enemyFlag");
            AssertNotNull(match.blueFlag.homeAnchor, "blueFlag.homeAnchor");
            AssertNotNull(match.redFlag.homeAnchor, "redFlag.homeAnchor");

            if (match.blueSpawnPoints == null || match.blueSpawnPoints.Length != 5 || match.blueSpawnPoints.Any(p => p == null))
                throw new InvalidOperationException("blueSpawnPoints invalid!");
            if (match.redSpawnPoints == null || match.redSpawnPoints.Length != 5 || match.redSpawnPoints.Any(p => p == null))
                throw new InvalidOperationException("redSpawnPoints invalid!");
            if (match.midTacticalWaypoints == null || match.midTacticalWaypoints.Length != 6 || match.midTacticalWaypoints.Any(p => p == null))
                throw new InvalidOperationException("midTacticalWaypoints invalid!");

            AssertNotNull(hud, "MatchHudController");
            AssertNotNull(hud.sprites, "hud.sprites");
            AssertNotNull(hud.minimapTexture, "hud.minimapTexture");
            AssertNotNull(hud.match, "hud.match");
            AssertNotNull(hud.localPlayer, "hud.localPlayer");

            AssertNotNull(sound, "SoundPlayer");
            AssertNotNull(sound.bank, "sound.bank");

            AssertNotNull(mmFollow, "MinimapCameraFollow");
            AssertNotNull(mmFollow.target, "mmFollow.target");

            AssertNotNull(nav, "NavMeshSurface");
            AssertNotNull(nav.navMeshData, "nav.navMeshData");
            if (Vector3.Distance(nav.navMeshData.sourceBounds.size, _expectedNavBounds.size) > 1e-4f)
                throw new InvalidOperationException("NavMeshData sourceBounds changed after reload!");

            if (bots.Length != 9)
                throw new InvalidOperationException($"Expected 9 AI bots, found {bots.Length}!");

            sb.AppendLine($"Gameplay Systems OK: CaptureTheFlagMatch, MatchHudController, SoundPlayer, MinimapCameraFollow, Player_FPS ({match.localPlayer.name}), {bots.Length} AI bots, 2 CTF Flags & Bases, 5 BlueSpawns, 5 RedSpawns, 6 MidWaypoints, {ladders.Length} LadderZones, NavMeshData intact.");

            // 4. Print final clean Hierarchy summary (top 2 levels)
            sb.AppendLine("\n--- Final Hierarchy Summary (Top 2 Levels) ---");
            foreach (var root in scene.GetRootGameObjects())
            {
                sb.AppendLine($"- {root.name} ({root.transform.childCount} children)");
                for (int i = 0; i < root.transform.childCount; i++)
                {
                    var ch = root.transform.GetChild(i);
                    sb.AppendLine($"  - {ch.name} ({ch.childCount} children)");
                }
            }
        }

        private static Transform ClassifyEnvironmentObject(
            string name,
            Transform ground,
            Transform buildings,
            Transform structures,
            Transform containers,
            Transform props,
            Transform lighting)
        {
            if (name == "TunnelFillLight" || name.Contains("Light"))
                return lighting;
            if (name == "SandGround" || name.StartsWith("Wall_"))
                return ground;
            if (name.Contains("Container"))
                return containers;
            if (name.StartsWith("WoodCrate") || name.StartsWith("BlueBarrel") || name.StartsWith("WoodenLadder"))
                return props;
            if (name.StartsWith("Tunnel_") || name.StartsWith("West_Balcony") || name.StartsWith("Balcony_") || name.StartsWith("Mid_Arch"))
                return structures;
            if (name.StartsWith("Desert_Building") || name.Contains("Building") || name.Contains("Garage") || name == "Red_CenterBlock")
                return buildings;

            // Fallback: keep under Structures_&_Ramps so nothing is ever lost
            return structures;
        }

        private static Transform GetOrCreateRootGroup(Scene scene, string name)
        {
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == name)
                    return go.transform;
            }
            var created = new GameObject(name);
            created.transform.position = Vector3.zero;
            created.transform.rotation = Quaternion.identity;
            created.transform.localScale = Vector3.one;
            return created.transform;
        }

        private static Transform GetOrCreateChildGroup(Transform parent, string name)
        {
            Transform existing = parent.Find(name);
            if (existing != null)
                return existing;
            var created = new GameObject(name);
            created.transform.SetParent(parent, false);
            created.transform.localPosition = Vector3.zero;
            created.transform.localRotation = Quaternion.identity;
            created.transform.localScale = Vector3.one;
            return created.transform;
        }

        private static List<Transform> GetAllTransformsInScene(Scene scene)
        {
            var list = new List<Transform>();
            foreach (var root in scene.GetRootGameObjects())
            {
                list.AddRange(root.GetComponentsInChildren<Transform>(true));
            }
            return list;
        }

        private static Bounds ComputeWorldBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return new Bounds(go.transform.position, Vector3.one);

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static void AssertNotNull(UnityEngine.Object obj, string label)
        {
            if (obj == null)
                throw new InvalidOperationException($"Missing required gameplay reference: {label}");
        }
    }
}
