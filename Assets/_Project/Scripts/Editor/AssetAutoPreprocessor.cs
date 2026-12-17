using UnityEditor;
using UnityEngine;

namespace CombatStrike.EditorTools
{
    public class AssetAutoPreprocessor : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            var ti = (TextureImporter)assetImporter;
            if (assetPath.StartsWith("Assets/_Project/Art/UI/"))
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.wrapMode = TextureWrapMode.Clamp;
            }
            else if (assetPath.StartsWith("Assets/_Project/Art/Environment/Textures/"))
            {
                ti.wrapMode = TextureWrapMode.Repeat;
                if (assetPath.EndsWith("_normal.png"))
                {
                    ti.textureType = TextureImporterType.NormalMap;
                }
            }
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/_Project/Art/Characters/Swat/") || !assetPath.EndsWith(".fbx"))
                return;

            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Human;
            if (!assetPath.EndsWith("Swat.fbx"))
            {
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
            }
        }

        private void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith("Assets/_Project/Art/Characters/Swat/") || !assetPath.EndsWith(".fbx"))
                return;
            if (assetPath.EndsWith("Swat.fbx"))
                return;

            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            if (clips == null || clips.Length == 0)
                return;

            bool loop = !(assetPath.Contains("Death") || assetPath.Contains("Reload"));
            for (int i = 0; i < clips.Length; i++)
            {
                clips[i].loopTime = loop;
                clips[i].lockRootRotation = true;
                clips[i].lockRootHeightY = true;
                clips[i].lockRootPositionXZ = false;     // Do NOT bake horizontal travel into Humanoid body pose
                clips[i].keepOriginalOrientation = true;
                clips[i].keepOriginalPositionY = true;
                clips[i].keepOriginalPositionXZ = false; // Based Upon: Center of Mass (locks body horizontally in-place)
            }
            mi.clipAnimations = clips;
        }
    }
}

