using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace CombatStrike.EditorTools
{
    public static class CSBatch
    {
        public static void PrepareAndDump()
        {
            FixNormalMapImporters();
            UpgradeLegacyMaterialsToURP();
            AssetDatabase.SaveAssets();
            DumpInfo();
        }

        private static void FixNormalMapImporters()
        {
            string[] folders = { "Assets/Desert Buildings", "Assets/DelthorGames", "Assets/Infima Games" };
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", folders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string lower = path.ToLowerInvariant();
                if (lower.Contains("normal") || lower.EndsWith("_n.png") || lower.EndsWith("_n.tga"))
                {
                    var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (ti != null && ti.textureType != TextureImporterType.NormalMap)
                    {
                        ti.textureType = TextureImporterType.NormalMap;
                        ti.SaveAndReimport();
                    }
                }
            }
        }

        public static void UpgradeLegacyMaterialsToURP()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader urpPartUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (urpLit == null)
            {
                Debug.LogError("[CSBatch] URP Lit shader not found!");
                return;
            }

            string[] folders = { "Assets/Desert Buildings", "Assets/DelthorGames", "Assets/Infima Games" };
            int upgraded = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", folders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.shader == null) continue;

                string sName = mat.shader.name;
                if (sName.StartsWith("Universal Render Pipeline") || sName.StartsWith("Shader Graphs"))
                    continue;

                bool isParticle = sName.Contains("Particle") || sName.Contains("Additive") || path.ToLowerInvariant().Contains("flash") || path.ToLowerInvariant().Contains("effect");
                if (isParticle && urpPartUnlit != null)
                {
                    Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                    Color tint = mat.HasProperty("_TintColor") ? mat.GetColor("_TintColor") : (mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white);
                    mat.shader = urpPartUnlit;
                    if (mainTex != null) mat.SetTexture("_BaseMap", mainTex);
                    mat.SetColor("_BaseColor", tint);
                    mat.SetFloat("_Surface", 1f); // Transparent
                    mat.SetFloat("_Blend", 2f);   // Additive
                    EditorUtility.SetDirty(mat);
                    upgraded++;
                    continue;
                }

                // Standard / Legacy -> URP Lit
                Texture albedo = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                Vector2 scale = mat.HasProperty("_MainTex") ? mat.GetTextureScale("_MainTex") : Vector2.one;
                Vector2 offset = mat.HasProperty("_MainTex") ? mat.GetTextureOffset("_MainTex") : Vector2.zero;
                Color col = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                Texture bump = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
                float bumpScale = mat.HasProperty("_BumpScale") ? mat.GetFloat("_BumpScale") : 1f;
                Texture metalMap = mat.HasProperty("_MetallicGlossMap") ? mat.GetTexture("_MetallicGlossMap") : null;
                float metallic = mat.HasProperty("_Metallic") ? mat.GetFloat("_Metallic") : 0f;
                float smoothness = mat.HasProperty("_Glossiness") ? mat.GetFloat("_Glossiness") : 0.35f;
                Texture occ = mat.HasProperty("_OcclusionMap") ? mat.GetTexture("_OcclusionMap") : null;
                Texture emisMap = mat.HasProperty("_EmissionMap") ? mat.GetTexture("_EmissionMap") : null;
                Color emisCol = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;
                bool hadEmission = mat.IsKeywordEnabled("_EMISSION") && emisMap != null;

                mat.shader = urpLit;
                if (albedo != null)
                {
                    mat.SetTexture("_BaseMap", albedo);
                    mat.SetTextureScale("_BaseMap", scale);
                    mat.SetTextureOffset("_BaseMap", offset);
                }
                mat.SetColor("_BaseColor", col);
                if (bump != null)
                {
                    mat.SetTexture("_BumpMap", bump);
                    mat.SetFloat("_BumpScale", bumpScale);
                    mat.EnableKeyword("_NORMALMAP");
                }
                if (metalMap != null)
                {
                    mat.SetTexture("_MetallicGlossMap", metalMap);
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetFloat("_Smoothness", 0.75f);
                }
                else
                {
                    mat.SetFloat("_Metallic", metallic);
                    mat.SetFloat("_Smoothness", smoothness);
                }
                if (occ != null)
                {
                    mat.SetTexture("_OcclusionMap", occ);
                    mat.EnableKeyword("_OCCLUSIONMAP");
                }
                if (hadEmission)
                {
                    mat.SetTexture("_EmissionMap", emisMap);
                    mat.SetColor("_EmissionColor", emisCol);
                    mat.EnableKeyword("_EMISSION");
                }

                EditorUtility.SetDirty(mat);
                upgraded++;
            }
            Debug.Log($"[CSBatch] Upgraded {upgraded} materials to URP.");
        }

        public static void DumpInfo()
        {
            var sb = new StringBuilder();
            string[] prefabs =
            {
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Prefabs/P_LPSP_FP_CH.prefab",
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Prefabs/Weapons/P_LPSP_WEP_AR_01.prefab",
                "Assets/Infima Games/Low Poly Shooter Pack - Free Sample/Prefabs/Weapons/P_LPSP_WEP_Handgun_03.prefab",
                "Assets/DelthorGames/MCX/Prefabs/MCX.prefab",
                "Assets/DelthorGames/AKM/Prefabs/AKM.prefab",
                "Assets/Desert Buildings/Prefabs/Desert_Building_V1.prefab",
                "Assets/Desert Buildings/Prefabs/Desert_Building_V2.prefab",
                "Assets/Desert Buildings/Prefabs/Desert_Building_V3.prefab",
                "Assets/Desert Buildings/Prefabs/Desert_Building_V4.prefab",
                "Assets/Desert Buildings/Prefabs/Desert_Building_V5.prefab",
                "Assets/_Project/Art/Characters/Swat/Swat.fbx",
            };
            foreach (var path in prefabs)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                sb.AppendLine("##### " + path + (go == null ? "  (NOT FOUND)" : ""));
                if (go == null) continue;
                var inst = Object.Instantiate(go);
                inst.transform.position = Vector3.zero;
                inst.transform.rotation = Quaternion.identity;
                var b = new Bounds(Vector3.zero, Vector3.zero);
                bool any = false;
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    if (!any) { b = r.bounds; any = true; }
                    else b.Encapsulate(r.bounds);
                }
                sb.AppendLine("Bounds center=" + b.center.ToString("F3") + " size=" + b.size.ToString("F3"));
                Object.DestroyImmediate(inst);
                Dump(go.transform, 0, path.Contains("FP_CH") ? 6 : 4, sb);
            }

            var swat = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Characters/Swat/Swat.fbx");
            if (swat)
            {
                var inst = Object.Instantiate(swat);
                var anim = inst.GetComponent<Animator>();
                if (anim)
                {
                    foreach (var hb in new[] { HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.Spine, HumanBodyBones.Hips, HumanBodyBones.RightHand, HumanBodyBones.LeftHand, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg })
                    {
                        var t = anim.GetBoneTransform(hb);
                        sb.AppendLine("  bone " + hb + " = " + (t ? t.name + " @" + t.position.ToString("F3") : "null"));
                    }
                }
                Object.DestroyImmediate(inst);
            }

            string[] swatAnimFiles =
            {
                "Rifle Aiming Idle.fbx", "Walk With Rifle.fbx", "Rifle Run.fbx",
                "Firing Rifle.fbx", "Reload.fbx", "Death From Right.fbx"
            };
            foreach (var fn in swatAnimFiles)
            {
                string ap = "Assets/_Project/Art/Characters/Swat/" + fn;
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ap))
                {
                    if (o is AnimationClip clip && !clip.name.StartsWith("__preview"))
                        sb.AppendLine($"  swatClip {fn} -> '{clip.name}' len={clip.length:F2} loop={clip.isLooping}");
                }
            }

            Directory.CreateDirectory("Temp");
            File.WriteAllText("Temp/cs_dump.txt", sb.ToString());
            Debug.Log("[CSBatch] DumpInfo written to Temp/cs_dump.txt");
        }

        private static void Dump(Transform t, int depth, int maxDepth, StringBuilder sb)
        {
            var comps = t.GetComponents<Component>();
            var names = new List<string>();
            foreach (var c in comps)
            {
                if (c == null) { names.Add("MISSING"); continue; }
                if (!(c is Transform)) names.Add(c.GetType().Name);
            }
            sb.Append(new string(' ', depth * 2)).Append(t.name).Append(t.gameObject.activeSelf ? "" : " [off]")
              .Append(" p=").Append(t.localPosition.ToString("F3")).Append(" r=").Append(t.localEulerAngles.ToString("F1"))
              .Append(" s=").Append(t.localScale.ToString("F2"))
              .Append(" {").Append(string.Join(",", names)).Append("}\n");
            if (depth < maxDepth)
                foreach (Transform ch in t) Dump(ch, depth + 1, maxDepth, sb);
        }
    }
}
