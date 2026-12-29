#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ThreeRealms.Editor
{
    /// <summary>
    /// Extracts the 11 used CC0 Quaternius UAL clips into standalone .anim assets,
    /// builds the Humanoid Avatar, stylized robot GuardianRig.prefab (with all 8 FrameHardpoints
    /// parented to Humanoid bones), and GuardianAnimator.controller.
    /// Keeping only the used clips referenced from Resources keeps WebGL .data lean.
    /// </summary>
    public static class GuardianAnimSetup
    {
        const string Ual1Path = "Assets/_Project/Animations/Source/UAL1_Standard.fbx";
        const string Ual2Path = "Assets/_Project/Animations/Source/UAL2_Standard.fbx";
        const string ClipsDir = "Assets/_Project/Animations/Clips";
        const string AvatarPath = "Assets/_Project/Animations/GuardianAvatar.asset";
        const string ControllerPath = "Assets/_Project/Resources/GuardianAnimator.controller";
        const string RigPrefabPath = "Assets/_Project/Resources/GuardianRig.prefab";

        static readonly (string fbx, string clipName, bool loop)[] NeededClips =
        {
            (Ual1Path, "Idle_Loop", true),
            (Ual1Path, "Jog_Fwd_Loop", true),
            (Ual1Path, "Sprint_Loop", true),
            (Ual1Path, "Jump_Start", false),
            (Ual1Path, "Jump_Loop", true),
            (Ual1Path, "Roll", false),
            (Ual1Path, "Hit_Chest", false),
            (Ual1Path, "Death01", false),
            (Ual2Path, "Sword_Regular_A", false),
            (Ual2Path, "Sword_Regular_B", false),
            (Ual2Path, "Sword_Regular_C", false),
        };

        public static void BuildAssets()
        {
            Directory.CreateDirectory(ClipsDir);
            Directory.CreateDirectory("Assets/_Project/Resources");

            // Ensure both FBX files are imported as Humanoid
            EnsureHumanoidImport(Ual1Path);
            EnsureHumanoidImport(Ual2Path);
            AssetDatabase.Refresh();

            var clips = new Dictionary<string, AnimationClip>();
            foreach (var spec in NeededClips)
            {
                var extracted = ExtractClip(spec.fbx, spec.clipName, spec.loop);
                if (extracted != null) clips[spec.clipName] = extracted;
                else Debug.LogError($"[Step1] Missing required CC0 clip {spec.clipName} in {spec.fbx}");
            }

            var avatar = ExtractAvatar(Ual1Path);
            if (avatar == null)
            {
                Debug.LogError("[Step1] Failed to extract Humanoid Avatar from " + Ual1Path);
                return;
            }

            BuildAnimatorController(clips);
            BuildStylizedRobotRigPrefab(Ual1Path, avatar);
            BuildMixamoAssets();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Step1] Guardian animation setup complete: {clips.Count}/{NeededClips.Length} clips, Avatar, Rig prefab, Controller.");
        }

        static void EnsureHumanoidImport(string fbxPath, bool bakeAxisConversion = true)
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Step1] FBX not found at " + fbxPath + " (will use existing extracted clips if present).");
                return;
            }
            bool dirty = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                dirty = true;
            }
            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                dirty = true;
            }
            if (importer.bakeAxisConversion != bakeAxisConversion)
            {
                importer.bakeAxisConversion = bakeAxisConversion;
                dirty = true;
            }
            var clips = (importer.clipAnimations != null && importer.clipAnimations.Length > 0)
                ? importer.clipAnimations
                : importer.defaultClipAnimations;
            if (clips != null && clips.Length > 0)
            {
                bool clipDirty = importer.clipAnimations == null || importer.clipAnimations.Length == 0;
                foreach (var c in clips)
                {
                    if (bakeAxisConversion)
                    {
                        int bar = c.takeName.LastIndexOf('|');
                        string desired = bar >= 0 ? c.takeName.Substring(bar + 1) : c.takeName;
                        if (c.name != desired) { c.name = desired; clipDirty = true; }
                        bool desiredLoop = c.name.EndsWith("_Loop", StringComparison.Ordinal);
                        if (c.loopTime != desiredLoop) { c.loopTime = desiredLoop; clipDirty = true; }
                    }
                    if (!c.lockRootRotation || c.keepOriginalOrientation || !c.lockRootHeightY || !c.keepOriginalPositionY || !c.lockRootPositionXZ || !c.keepOriginalPositionXZ)
                    {
                        c.lockRootRotation = true;
                        c.keepOriginalOrientation = false;
                        c.lockRootHeightY = true;
                        c.keepOriginalPositionY = true;
                        c.lockRootPositionXZ = true;
                        c.keepOriginalPositionXZ = true;
                        clipDirty = true;
                    }
                }
                if (clipDirty)
                {
                    importer.clipAnimations = clips;
                    dirty = true;
                }
            }
            if (dirty) importer.SaveAndReimport();
        }

        static AnimationClip ExtractClip(string fbxPath, string clipName, bool loop)
        {
            string outPath = $"{ClipsDir}/{clipName}.anim";
            var subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            AnimationClip src = null;
            if (subAssets != null)
            {
                foreach (var obj in subAssets)
                {
                    if (obj is AnimationClip ac && !ac.name.StartsWith("__preview__", StringComparison.Ordinal))
                    {
                        if (ac.name == clipName) { src = ac; break; }
                    }
                }
            }
            if (src == null)
            {
                // Fallback to already-extracted .anim if FBX was removed
                return AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
            }

            var copy = UnityEngine.Object.Instantiate(src);
            copy.name = clipName;
            var settings = AnimationUtility.GetAnimationClipSettings(copy);
            settings.loopTime = loop;
            settings.keepOriginalOrientation = false;
            settings.keepOriginalPositionY = true;
            settings.keepOriginalPositionXZ = true;
            settings.loopBlendOrientation = true;
            settings.loopBlendPositionY = true;
            settings.loopBlendPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(copy, settings);

            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
            if (existing != null) AssetDatabase.DeleteAsset(outPath);
            AssetDatabase.CreateAsset(copy, outPath);
            Debug.Log($"[Step1] Extracted clip {clipName} len={copy.length:0.00}s loop={loop}");
            return AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
        }

        static Avatar ExtractAvatar(string fbxPath)
        {
            var subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            Avatar src = null;
            if (subAssets != null)
            {
                foreach (var obj in subAssets)
                {
                    if (obj is Avatar av && av.isHuman) { src = av; break; }
                }
            }
            if (src == null) return AssetDatabase.LoadAssetAtPath<Avatar>(AvatarPath);

            var copy = UnityEngine.Object.Instantiate(src);
            copy.name = "GuardianAvatar";
            var existing = AssetDatabase.LoadAssetAtPath<Avatar>(AvatarPath);
            if (existing != null) AssetDatabase.DeleteAsset(AvatarPath);
            AssetDatabase.CreateAsset(copy, AvatarPath);
            return AssetDatabase.LoadAssetAtPath<Avatar>(AvatarPath);
        }

        static void BuildAnimatorController(Dictionary<string, AnimationClip> clips)
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
                AssetDatabase.DeleteAsset(ControllerPath);

            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsDodging", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsDead", AnimatorControllerParameterType.Bool);

            var sm = ctrl.layers[0].stateMachine;

            var idle = sm.AddState("Idle");
            if (clips.TryGetValue("Idle_Loop", out var cIdle)) idle.motion = cIdle;
            sm.defaultState = idle;

            // Locomotion 1D BlendTree (Jog -> Sprint)
            var loco = sm.AddState("Locomotion");
            var tree = new BlendTree { name = "LocomotionTree", blendParameter = "Speed", blendType = BlendTreeType.Simple1D, useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, ctrl);
            if (clips.TryGetValue("Idle_Loop", out var cIdleL)) tree.AddChild(cIdleL, 0f);
            if (clips.TryGetValue("Jog_Fwd_Loop", out var cJog)) tree.AddChild(cJog, 0.55f);
            if (clips.TryGetValue("Sprint_Loop", out var cSpr)) tree.AddChild(cSpr, 1.0f);
            loco.motion = tree;

            var jumpStart = sm.AddState("JumpStart");
            if (clips.TryGetValue("Jump_Start", out var cJs)) jumpStart.motion = cJs;
            var jumpAir = sm.AddState("JumpAir");
            if (clips.TryGetValue("Jump_Loop", out var cJl)) jumpAir.motion = cJl;
            var jsToAir = jumpStart.AddTransition(jumpAir);
            jsToAir.hasExitTime = true;
            jsToAir.exitTime = 0.85f;
            jsToAir.duration = 0.08f;

            var dodge = sm.AddState("Dodge");
            if (clips.TryGetValue("Roll", out var cRoll)) dodge.motion = cRoll;

            var s1 = sm.AddState("Swing1");
            if (clips.TryGetValue("Sword_Regular_A", out var cS1)) s1.motion = cS1;
            var s2 = sm.AddState("Swing2");
            if (clips.TryGetValue("Sword_Regular_B", out var cS2)) s2.motion = cS2;
            var s3 = sm.AddState("Swing3");
            if (clips.TryGetValue("Sword_Regular_C", out var cS3)) s3.motion = cS3;

            var hit = sm.AddState("HitReact");
            if (clips.TryGetValue("Hit_Chest", out var cHit)) hit.motion = cHit;

            var downed = sm.AddState("Downed");
            if (clips.TryGetValue("Death01", out var cDeath)) downed.motion = cDeath;

            EditorUtility.SetDirty(ctrl);
        }

        static void BuildStylizedRobotRigPrefab(string fbxPath, Avatar avatar)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null)
            {
                Debug.LogWarning("[Step1] FBX missing for rig prefab rebuild; keeping existing prefab if present.");
                return;
            }

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = "GuardianRig";
            inst.transform.position = Vector3.zero;
            inst.transform.rotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            // Remove the naked generic human mannequin mesh so only the Humanoid skeleton remains.
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                UnityEngine.Object.DestroyImmediate(smr.gameObject);
            foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
                UnityEngine.Object.DestroyImmediate(mr.gameObject);

            var anim = inst.GetComponent<Animator>();
            if (anim == null) anim = inst.AddComponent<Animator>();
            anim.avatar = avatar;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            anim.runtimeAnimatorController = ctrl;

            // Resolve Humanoid bones in world T-pose
            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest) ?? spine ?? hips;
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head) ?? chest;
            Transform lUpperArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform lLowerArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform rUpperArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform rLowerArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            Transform lUpperLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform lLowerLeg = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform rUpperLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            Transform rLowerLeg = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);

            var baseMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Resources/GreyboxLit.mat");
            var bodyMat = MakeAssetMat("Assets/_Project/Animations/Mat_RobotBody.mat", baseMat, new Color(0.54f, 0.58f, 0.64f));
            var darkMat = MakeAssetMat("Assets/_Project/Animations/Mat_RobotJoint.mat", baseMat, new Color(0.28f, 0.31f, 0.36f));
            var visorMat = MakeAssetMat("Assets/_Project/Animations/Mat_RobotVisor.mat", baseMat, new Color(0.25f, 0.78f, 0.96f));

            // Stylized hard-surface robot armor segments placed in world T-pose then parented to bones!
            if (head != null)
            {
                AddWorldBlock(head, "RobotHead", head.position + Vector3.up * 0.10f, Quaternion.identity, new Vector3(0.26f, 0.26f, 0.28f), bodyMat);
                AddWorldBlock(head, "RobotVisor", head.position + new Vector3(0f, 0.11f, 0.13f), Quaternion.identity, new Vector3(0.22f, 0.08f, 0.05f), visorMat);
            }
            if (chest != null)
            {
                AddWorldBlock(chest, "RobotTorso", chest.position + Vector3.up * 0.06f, Quaternion.identity, new Vector3(0.46f, 0.42f, 0.30f), bodyMat);
            }
            if (hips != null)
            {
                AddWorldBlock(hips, "RobotPelvis", hips.position, Quaternion.identity, new Vector3(0.38f, 0.22f, 0.26f), darkMat);
            }

            AddLimbBlock(lUpperArm, lLowerArm, "RobotLUA", 0.14f, bodyMat);
            AddLimbBlock(lLowerArm, lHand, "RobotLLA", 0.12f, darkMat);
            AddLimbBlock(rUpperArm, rLowerArm, "RobotRUA", 0.14f, bodyMat);
            AddLimbBlock(rLowerArm, rHand, "RobotRLA", 0.12f, darkMat);
            AddLimbBlock(lUpperLeg, lLowerLeg, "RobotLUL", 0.17f, bodyMat);
            AddLimbBlock(lLowerLeg, lFoot, "RobotLLL", 0.14f, darkMat);
            AddLimbBlock(rUpperLeg, rLowerLeg, "RobotRUL", 0.17f, bodyMat);
            AddLimbBlock(rLowerLeg, rFoot, "RobotRLL", 0.14f, darkMat);
            if (lFoot != null) AddWorldBlock(lFoot, "RobotLFoot", lFoot.position + new Vector3(0f, -0.04f, 0.06f), Quaternion.identity, new Vector3(0.15f, 0.10f, 0.26f), darkMat);
            if (rFoot != null) AddWorldBlock(rFoot, "RobotRFoot", rFoot.position + new Vector3(0f, -0.04f, 0.06f), Quaternion.identity, new Vector3(0.15f, 0.10f, 0.26f), darkMat);

            // Create the 8 FrameHardpoints anchors parented directly to their Humanoid bones!
            AddAnchor(chest ?? inst.transform, "HP_CO", (chest != null ? chest.position : Vector3.up * 1.3f) + new Vector3(0f, 0.08f, 0.18f), Quaternion.identity);
            AddAnchor(hips ?? inst.transform, "HP_CH", hips != null ? hips.position : Vector3.up * 0.9f, Quaternion.identity);
            AddAnchor(lUpperArm ?? inst.transform, "HP_LA", lUpperArm != null ? lUpperArm.position + Vector3.left * 0.08f : new Vector3(-0.45f, 1.4f, 0f), Quaternion.identity);
            AddAnchor(rUpperArm ?? inst.transform, "HP_RA", rUpperArm != null ? rUpperArm.position + Vector3.right * 0.08f : new Vector3(0.45f, 1.4f, 0f), Quaternion.identity);
            AddAnchor(lUpperLeg ?? inst.transform, "HP_LL", lUpperLeg != null && lLowerLeg != null ? (lUpperLeg.position + lLowerLeg.position) * 0.5f : new Vector3(-0.18f, 0.65f, 0f), Quaternion.identity);
            AddAnchor(rUpperLeg ?? inst.transform, "HP_RL", rUpperLeg != null && rLowerLeg != null ? (rUpperLeg.position + rLowerLeg.position) * 0.5f : new Vector3(0.18f, 0.65f, 0f), Quaternion.identity);
            AddAnchor(rHand ?? rLowerArm ?? inst.transform, "HP_WM", rHand != null ? rHand.position : new Vector3(0.55f, 1.15f, 0.2f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
            AddAnchor(chest ?? inst.transform, "HP_SM", (chest != null ? chest.position : Vector3.up * 1.35f) + new Vector3(0f, 0.12f, -0.20f), Quaternion.identity);

            // Compute height so we know exact scale
            float rigHeight = head != null ? head.position.y + 0.23f : 1.85f;
            Debug.Log($"[Step1] Built GuardianRig.prefab height={rigHeight:0.00}m bonesOK={hips != null && chest != null && rHand != null}");

            PrefabUtility.SaveAsPrefabAsset(inst, RigPrefabPath);
            UnityEngine.Object.DestroyImmediate(inst);
        }

        static Material MakeAssetMat(string path, Material baseMat, Color c)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = baseMat != null ? baseMat.shader : (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit"));
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.35f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void AddWorldBlock(Transform bone, string name, Vector3 worldPos, Quaternion worldRot, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);
            go.transform.position = worldPos;
            go.transform.rotation = worldRot;
            go.transform.localScale = scale;
            go.transform.SetParent(bone, true);
            var r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }

        static void AddLimbBlock(Transform start, Transform end, string name, float thickness, Material mat)
        {
            if (start == null || end == null) return;
            Vector3 mid = (start.position + end.position) * 0.5f;
            Vector3 dir = end.position - start.position;
            float len = Mathf.Max(0.12f, dir.magnitude * 0.92f);
            Quaternion rot = dir.sqrMagnitude > 0.0001f
                ? Quaternion.FromToRotation(Vector3.up, dir.normalized)
                : Quaternion.identity;
            AddWorldBlock(start, name, mid, rot, new Vector3(thickness, len, thickness), mat);
        }

        static void AddAnchor(Transform bone, string name, Vector3 worldPos, Quaternion worldRot)
        {
            var go = new GameObject(name);
            go.transform.position = worldPos;
            go.transform.rotation = worldRot;
            go.transform.SetParent(bone, true);
        }

        const string MixamoSourceDir = "Assets/_Project/AnimationsMixamo/Source";
        const string MixamoTPosePath = "Assets/_Project/AnimationsMixamo/Source/XBot_TPose.fbx";
        const string MixamoClipsDir = "Assets/_Project/AnimationsMixamo/Clips";
        const string MixamoOverridePath = "Assets/_Project/AnimationsMixamo/Resources/GuardianAnimatorMixamo.overrideController";

        static readonly (string fbxFile, string clipName, string baseClipName, bool loop)[] MixamoClips =
        {
            ("Idle.fbx",     "Mixamo_Idle",      "Idle_Loop",       true),
            ("Run.fbx",      "Mixamo_Run",       "Jog_Fwd_Loop",    true),
            ("Run.fbx",      "Mixamo_Run",       "Sprint_Loop",     true),
            ("Jump.fbx",     "Mixamo_JumpStart", "Jump_Start",      false),
            ("Jump.fbx",     "Mixamo_JumpLoop",  "Jump_Loop",       true),
            ("Dodge.fbx",    "Mixamo_Dodge",     "Roll",            false),
            ("Swing1.fbx",   "Mixamo_Swing1",    "Sword_Regular_A", false),
            ("Swing2.fbx",   "Mixamo_Swing2",    "Sword_Regular_B", false),
            ("Swing3.fbx",   "Mixamo_Swing3",    "Sword_Regular_C", false),
            ("HitReact.fbx", "Mixamo_HitReact",  "Hit_Chest",       false),
        };

        public static void BuildMixamoAssets()
        {
            if (!File.Exists(MixamoTPosePath))
            {
                Debug.Log("[Step1] Mixamo private source folder absent; building CC0 Standard animation set only.");
                return;
            }

            Directory.CreateDirectory(MixamoClipsDir);
            Directory.CreateDirectory("Assets/_Project/AnimationsMixamo/Resources");

            // 1) Ensure XBot_TPose.fbx is imported as Humanoid and grab its Avatar.
            EnsureHumanoidImport(MixamoTPosePath, false);
            AssetDatabase.Refresh();
            var xbotAvatar = FindHumanAvatar(MixamoTPosePath);
            if (xbotAvatar == null)
            {
                Debug.LogError("[Step1] Failed to find Humanoid Avatar in " + MixamoTPosePath);
                return;
            }

            // 2) Ensure each Mixamo animation FBX copies XBot's Avatar and bakes root motion into pose.
            var seenFbx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var spec in MixamoClips)
            {
                string fbxPath = $"{MixamoSourceDir}/{spec.fbxFile}";
                if (!seenFbx.Add(fbxPath)) continue;
                EnsureMixamoAnimImport(fbxPath, xbotAvatar);
            }
            AssetDatabase.Refresh();

            // 3) Extract standalone .anim assets into AnimationsMixamo/Clips/.
            var extractedByName = new Dictionary<string, AnimationClip>();
            foreach (var spec in MixamoClips)
            {
                if (extractedByName.ContainsKey(spec.clipName)) continue;
                string fbxPath = $"{MixamoSourceDir}/{spec.fbxFile}";
                var clip = ExtractClipToDir(fbxPath, spec.clipName, spec.loop, MixamoClipsDir);
                if (clip != null) extractedByName[spec.clipName] = clip;
                else Debug.LogError($"[Step1] Missing Mixamo clip {spec.clipName} in {fbxPath}");
            }

            // 4) Build AnimatorOverrideController over GuardianAnimator.controller.
            var baseCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            if (baseCtrl == null)
            {
                Debug.LogError("[Step1] Base GuardianAnimator.controller missing; cannot build Mixamo override.");
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(MixamoOverridePath) != null)
                AssetDatabase.DeleteAsset(MixamoOverridePath);

            var aoc = new AnimatorOverrideController(baseCtrl) { name = "GuardianAnimatorMixamo" };
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>(aoc.overridesCount);
            aoc.GetOverrides(overrides);

            var mapByBase = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
            foreach (var spec in MixamoClips)
            {
                if (extractedByName.TryGetValue(spec.clipName, out var mc))
                    mapByBase[spec.baseClipName] = mc;
            }

            int applied = 0;
            for (int i = 0; i < overrides.Count; i++)
            {
                var baseClip = overrides[i].Key;
                if (baseClip != null && mapByBase.TryGetValue(baseClip.name, out var replacement))
                {
                    overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(baseClip, replacement);
                    applied++;
                }
            }
            aoc.ApplyOverrides(overrides);
            AssetDatabase.CreateAsset(aoc, MixamoOverridePath);
            EditorUtility.SetDirty(aoc);
            Debug.Log($"[Step1] Mixamo override controller ready: {extractedByName.Count} clips extracted, {applied} overrides applied (Downed keeps CC0 Death01).");
        }

        static Avatar FindHumanAvatar(string fbxPath)
        {
            var sub = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            if (sub == null) return null;
            foreach (var obj in sub)
            {
                if (obj is Avatar av && av.isHuman) return av;
            }
            return null;
        }

        static void EnsureMixamoAnimImport(string fbxPath, Avatar sourceAvatar)
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Step1] Mixamo FBX not found at " + fbxPath);
                return;
            }
            importer.bakeAxisConversion = false;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = sourceAvatar;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();
        }

        static AnimationClip ExtractClipToDir(string fbxPath, string clipName, bool loop, string outDir)
        {
            string outPath = $"{outDir}/{clipName}.anim";
            var subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            AnimationClip src = null;
            if (subAssets != null)
            {
                foreach (var obj in subAssets)
                {
                    if (obj is AnimationClip ac && !ac.name.StartsWith("__preview__", StringComparison.Ordinal))
                    {
                        if (ac.name == clipName) { src = ac; break; }
                    }
                }
                if (src == null)
                {
                    foreach (var obj in subAssets)
                    {
                        if (obj is AnimationClip ac && !ac.name.StartsWith("__preview__", StringComparison.Ordinal))
                        {
                            src = ac;
                            break;
                        }
                    }
                }
            }
            if (src == null) return AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);

            var copy = UnityEngine.Object.Instantiate(src);
            copy.name = clipName;
            var settings = AnimationUtility.GetAnimationClipSettings(copy);
            settings.loopTime = loop;
            settings.keepOriginalOrientation = false;
            settings.orientationOffsetY = 180f;
            settings.keepOriginalPositionY = true;
            settings.keepOriginalPositionXZ = true;
            settings.loopBlendOrientation = true;
            settings.loopBlendPositionY = true;
            settings.loopBlendPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(copy, settings);

            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
            if (existing != null) AssetDatabase.DeleteAsset(outPath);
            AssetDatabase.CreateAsset(copy, outPath);
            Debug.Log($"[Step1] Extracted Mixamo clip {clipName} len={copy.length:0.00}s loop={loop} offsetY=180");
            return AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
        }
    }
}
#endif
