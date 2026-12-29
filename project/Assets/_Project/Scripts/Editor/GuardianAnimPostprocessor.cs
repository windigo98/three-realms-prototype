#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace ThreeRealms.Editor
{
    /// <summary>
    /// Configures Quaternius CC0 UAL FBX files and optional private Mixamo FBX files
    /// as Unity Humanoid with in-place Bake Into Pose (Based Upon: Body Orientation)
    /// so every clip faces +Z and movement stays code-driven.
    /// </summary>
    public sealed class GuardianAnimPostprocessor : AssetPostprocessor
    {
        const string UalPrefix = "Assets/_Project/Animations/Source/";
        const string MixamoPrefix = "Assets/_Project/AnimationsMixamo/Source/";
        const string MixamoTPose = "Assets/_Project/AnimationsMixamo/Source/XBot_TPose.fbx";

        static bool IsUalSource(string path) =>
            path != null && path.StartsWith(UalPrefix, StringComparison.Ordinal) &&
            path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        static bool IsMixamoSource(string path) =>
            path != null && path.StartsWith(MixamoPrefix, StringComparison.Ordinal) &&
            path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        static bool IsMixamoTPose(string path) =>
            string.Equals(path, MixamoTPose, StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            if (IsUalSource(assetPath))
            {
                var model = (ModelImporter)assetImporter;
                model.bakeAxisConversion = true;
                model.animationType = ModelImporterAnimationType.Human;
                model.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                model.materialImportMode = ModelImporterMaterialImportMode.None;
                model.importCameras = false;
                model.importLights = false;
                return;
            }

            if (IsMixamoSource(assetPath))
            {
                var model = (ModelImporter)assetImporter;
                // Mixamo FBX files are Maya Y-up; bakeAxisConversion flips them 180° around Y.
                model.bakeAxisConversion = false;
                model.animationType = ModelImporterAnimationType.Human;
                model.materialImportMode = ModelImporterMaterialImportMode.None;
                model.importCameras = false;
                model.importLights = false;

                if (IsMixamoTPose(assetPath))
                {
                    model.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                }
                else
                {
                    var xbotAvatar = FindXBotAvatar();
                    if (xbotAvatar != null)
                    {
                        model.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                        model.sourceAvatar = xbotAvatar;
                    }
                    else
                    {
                        model.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    }
                }
            }
        }

        void OnPreprocessAnimation()
        {
            if (IsUalSource(assetPath))
            {
                var model = (ModelImporter)assetImporter;
                var clips = model.defaultClipAnimations;
                if (clips == null || clips.Length == 0) return;
                foreach (var clip in clips)
                {
                    int bar = clip.takeName.LastIndexOf('|');
                    clip.name = bar >= 0 ? clip.takeName.Substring(bar + 1) : clip.takeName;
                    clip.loopTime = clip.name.EndsWith("_Loop", StringComparison.Ordinal);
                    BakeInPlace(clip);
                }
                model.clipAnimations = clips;
                return;
            }

            if (IsMixamoSource(assetPath) && !IsMixamoTPose(assetPath))
            {
                var model = (ModelImporter)assetImporter;
                var def = model.defaultClipAnimations;
                if (def == null || def.Length == 0) return;

                string fileStem = System.IO.Path.GetFileNameWithoutExtension(assetPath);
                if (string.Equals(fileStem, "Jump", StringComparison.OrdinalIgnoreCase))
                {
                    var src = def[0];
                    float total = Mathf.Max(1f, src.lastFrame - src.firstFrame);
                    var jumpStart = CloneClip(src, "Mixamo_JumpStart",
                        src.firstFrame,
                        src.firstFrame + total * 0.55f,
                        false);
                    var jumpLoop = CloneClip(src, "Mixamo_JumpLoop",
                        src.firstFrame + total * 0.30f,
                        src.firstFrame + total * 0.65f,
                        true);
                    model.clipAnimations = new[] { jumpStart, jumpLoop };
                }
                else
                {
                    bool loop = string.Equals(fileStem, "Idle", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(fileStem, "Run", StringComparison.OrdinalIgnoreCase);
                    var clip = CloneClip(def[0], "Mixamo_" + fileStem, def[0].firstFrame, def[0].lastFrame, loop);
                    model.clipAnimations = new[] { clip };
                }
            }
        }

        static ModelImporterClipAnimation CloneClip(ModelImporterClipAnimation src, string name, float firstFrame, float lastFrame, bool loop)
        {
            var c = new ModelImporterClipAnimation
            {
                name = name,
                takeName = src.takeName,
                firstFrame = firstFrame,
                lastFrame = lastFrame,
                loopTime = loop,
                loopPose = loop,
                cycleOffset = 0f
            };
            BakeInPlace(c);
            c.rotationOffset = 180f;
            return c;
        }

        static void BakeInPlace(ModelImporterClipAnimation clip)
        {
            clip.lockRootRotation = true;
            // Based Upon: Body Orientation -> aligns Humanoid forward to +Z instead of raw FBX root yaw.
            clip.keepOriginalOrientation = false;
            clip.lockRootHeightY = true;
            clip.keepOriginalPositionY = true;
            clip.lockRootPositionXZ = true;
            clip.keepOriginalPositionXZ = true;
        }

        static Avatar FindXBotAvatar()
        {
            var sub = AssetDatabase.LoadAllAssetsAtPath(MixamoTPose);
            if (sub == null) return null;
            foreach (var obj in sub)
            {
                if (obj is Avatar av && av.isHuman) return av;
            }
            return null;
        }
    }
}
#endif
