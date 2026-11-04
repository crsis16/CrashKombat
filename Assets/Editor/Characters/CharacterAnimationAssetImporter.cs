using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace CrashKombat.Characters.Editor
{
    public static class CharacterAnimationAssetImporter
    {
        private const string FramesRoot = "Assets/Art/Animations/Frames";
        private const string AnimationsRoot = "Assets/Art/Animations";

        private static readonly (string Folder, string Clip, bool Loop)[] Actions =
        {
            ("Idle", "Idle", true),
            ("WalkForward", "WalkForward", true),
            ("WalkBackward", "WalkBackward", true),
            ("Push", "Push", false),
            ("Charge", "Charge", false),
            ("Dash", "Dash", false),
            ("DodgeBack", "DodgeBack", false),
            ("Hit", "Hit", false),
            ("Unbalanced", "Unbalanced", true),
            ("Down", "Down", false),
            ("Grapple", "Grapple", true),
            ("GrappleEnter", "GrappleEnter", false),
            ("GrappleBreak", "GrappleBreak", false),
            ("SmallLaunch", "SmallLaunch", false),
            ("BigLaunch", "BigLaunch", false),
            ("RingOut", "RingOut", false),
            ("Victory", "Victory", true),
            ("ClashSquash", "ClashSquash", false),
            ("WhiffStagger", "WhiffStagger", false)
        };

        [MenuItem("Tools/CrashKombat/Import Character Action Frames")]
        public static void ImportAndBuild()
        {
            AssetDatabase.Refresh();
            foreach (string player in new[] { "Player1", "Player2" })
                foreach (var action in Actions)
                    ImportFrames(player, action.Folder);

            foreach (string player in new[] { "Player1", "Player2" })
                BuildAnimations(player);
            AssetDatabase.SaveAssets();
            Debug.Log("Imported character action frames and rebuilt both animator controllers.");
        }

        private static void ImportFrames(string player, string action)
        {
            string folder = $"{FramesRoot}/{player}/{action}";
            if (!AssetDatabase.IsValidFolder(folder)) return;
            foreach (string assetPath in AssetDatabase.FindAssets("t:Texture2D", new[] { folder })
                         .Select(AssetDatabase.GUIDToAssetPath))
            {
                if (!assetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null) continue;
                bool changed = importer.textureType != TextureImporterType.Sprite ||
                               importer.spriteImportMode != SpriteImportMode.Single ||
                               !Mathf.Approximately(importer.spritePixelsPerUnit, 365f) ||
                               importer.filterMode != FilterMode.Point ||
                               importer.textureCompression != TextureImporterCompression.Uncompressed ||
                               !importer.alphaIsTransparency || importer.mipmapEnabled;
                if (!changed) continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 365;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
        }

        private static void BuildAnimations(string player)
        {
            string controllerPath = $"{AnimationsRoot}/{player}/{(player == "Player1" ? "Player 1" : "Player 2")}.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (!controller) throw new FileNotFoundException("Animator controller not found", controllerPath);

            foreach (var action in Actions)
            {
                string frameFolder = $"{FramesRoot}/{player}/{action.Folder}";
                string[] paths = AssetDatabase.FindAssets("t:Sprite", new[] { frameFolder })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .OrderBy(path => path, StringComparer.Ordinal)
                    .ToArray();
                Sprite[] sprites = paths.Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(sprite => sprite).ToArray();
                if (sprites.Length == 0) continue;

                string clipName = (player == "Player1" ? "P1_" : "P2_") + action.Clip;
                string clipPath = $"{AnimationsRoot}/{player}/{clipName}.anim";
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
                if (!clip)
                {
                    clip = new AnimationClip { name = clipName };
                    AssetDatabase.CreateAsset(clip, clipPath);
                }

                const float framesPerSecond = 12f;
                var keys = new ObjectReferenceKeyframe[sprites.Length];
                for (int i = 0; i < sprites.Length; i++)
                    keys[i] = new ObjectReferenceKeyframe { time = i / framesPerSecond, value = sprites[i] };
                var binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
                AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
                clip.frameRate = framesPerSecond;
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = action.Loop;
                settings.loopBlend = false;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                EditorUtility.SetDirty(clip);

                AnimatorState state = controller.layers[0].stateMachine.states
                    .Select(item => item.state)
                    .FirstOrDefault(item => item.name == clipName);
                if (state == null) state = controller.layers[0].stateMachine.AddState(clipName);
                state.motion = clip;
                EditorUtility.SetDirty(controller);
            }
        }
    }
}
