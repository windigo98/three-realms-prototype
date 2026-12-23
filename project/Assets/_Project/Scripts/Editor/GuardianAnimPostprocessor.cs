#if UNITY_EDITOR
using System;
using UnityEditor;

namespace ThreeRealms.Editor
{
    /// <summary>Configures Quaternius CC0 UAL FBX files as Unity Humanoid with in-place Bake Into Pose.</summary>
    public sealed class GuardianAnimPostprocessor : AssetPostprocessor
    {
        const string SourcePrefix = "Assets/_Project/Animations/Source/";

        static bool IsUalSource(string path) =>
            path != null && path.StartsWith(SourcePrefix, StringComparison.Ordinal) &&
            path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            if (!IsUalSource(assetPath)) return;
            var model = (ModelImporter)assetImporter;
            model.bakeAxisConversion = true;
            model.animationType = ModelImporterAnimationType.Human;
            model.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.importCameras = false;
            model.importLights = false;
        }

        void OnPreprocessAnimation()
        {
            if (!IsUalSource(assetPath)) return;
            var model = (ModelImporter)assetImporter;
            var clips = model.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            foreach (var clip in clips)
            {
                int bar = clip.takeName.LastIndexOf('|');
                clip.name = bar >= 0 ? clip.takeName.Substring(bar + 1) : clip.takeName;
                clip.loopTime = clip.name.EndsWith("_Loop", StringComparison.Ordinal);
                clip.lockRootRotation = true;
                clip.keepOriginalOrientation = true;
                clip.lockRootHeightY = true;
                clip.keepOriginalPositionY = true;
                clip.lockRootPositionXZ = true;
                clip.keepOriginalPositionXZ = true;
            }
            model.clipAnimations = clips;
        }
    }
}
#endif
