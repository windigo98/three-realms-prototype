using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ThreeRealms.Editor
{
    /// <summary>Offline blade-path sampler: replays each swing with the runtime robot-heavy retiming and logs the WM blade in body space.</summary>
    public static class BladePathProbe
    {
        const string Out = "/workspace/three-realms-build/blade-path-probe.txt";

        public static void Run()
        {
            var sb = new StringBuilder();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Resources/GuardianRig.prefab");
            var std = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Resources/GuardianAnimator.controller");
            var mix = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/AnimationsMixamo/Resources/GuardianAnimatorMixamo.overrideController");
            sb.AppendLine($"prefab={prefab != null} std={std != null} mix={mix != null}");
            Sample(sb, prefab, std, "Standard", new[] { 0.4333f, 0.5333f, 2.0f });
            if (mix != null) Sample(sb, prefab, mix, "Mixamo", new[] { 1.6667f, 2.0333f, 1.8f });
            SampleChain(sb, prefab, std, "Standard", new[] { 0.4333f, 0.5333f, 2.0f });
            if (mix != null) SampleChain(sb, prefab, mix, "Mixamo", new[] { 1.6667f, 2.0333f, 1.8f });
            File.WriteAllText(Out, sb.ToString());
            Debug.Log("[Probe] wrote " + Out);
            EditorApplication.Exit(0);
        }

        static void Sample(StringBuilder sb, GameObject prefab, RuntimeAnimatorController ctrl, string set, float[] clipLen)
        {
            float[] startup = { 0.09f, 0.09f, 0.12f };
            float[] recover = { 0.20f, 0.22f, 0.34f };
            for (int hit = 0; hit < 3; hit++)
            {
                var root = new GameObject("ProbeRoot");
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                rig.transform.SetParent(root.transform, false);
                rig.transform.localScale = Vector3.one * 1.12f;
                var anim = rig.GetComponent<Animator>();
                anim.runtimeAnimatorController = ctrl;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                Transform wm = FindDeep(rig.transform, "HP_WM");
                anim.Play("Idle", 0, 0f);
                anim.Update(0f);
                for (int i = 0; i < 30; i++) anim.Update(1f / 60f);
                string state = hit == 0 ? "Swing1" : hit == 1 ? "Swing2" : "Swing3";
                anim.CrossFadeInFixedTime(state, 0.045f, 0, 0f);
                float total = startup[hit] + recover[hit];
                float baseSpd = Mathf.Clamp(clipLen[hit] / total, 0.9f, 2.8f);
                float el = 0f;
                const float dt = 1f / 120f;
                sb.AppendLine($"== {set} {state} baseSpd={baseSpd:0.00} clip={clipLen[hit]:0.00}");
                for (int step = 0; step < 90; step++)
                {
                    float phase;
                    if (el < startup[hit] * 0.65f) phase = hit == 2 ? 0.65f : 0.78f;
                    else if (el < startup[hit] + 0.07f) phase = hit == 2 ? 1.75f : 1.55f;
                    else phase = hit == 2 ? 0.72f : 0.82f;
                    anim.speed = baseSpd * phase;
                    anim.Update(dt);
                    el += dt;
                    Vector3 b = root.transform.InverseTransformPoint(wm.position);
                    Vector3 tip = root.transform.InverseTransformPoint(wm.position + wm.forward * 3.25f);
                    Vector3 d = tip - b;
                    float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    float tipYaw = Mathf.Atan2(tip.x, tip.z) * Mathf.Rad2Deg;
                    float horiz = new Vector2(tip.x, tip.z).magnitude;
                    var st = anim.GetCurrentAnimatorStateInfo(0);
                    sb.AppendLine($"{set} {state} t={el:0.000} nt={st.normalizedTime:0.000} tipYaw={tipYaw:0} bladeYaw={yaw:0} tipHoriz={horiz:0.00} tipY={tip.y:0.00} base=({b.x:0.00},{b.y:0.00},{b.z:0.00}) tip=({tip.x:0.00},{tip.y:0.00},{tip.z:0.00})");
                    if (el > total + 0.05f) break;
                }
                Object.DestroyImmediate(root);
            }
        }


        static float Phase(int hit, float el, float startup)
        {
            if (el < startup * 0.65f) return hit == 2 ? 0.65f : 0.78f;
            if (el < startup + 0.07f) return hit == 2 ? 1.75f : 1.55f;
            return hit == 2 ? 0.72f : 0.82f;
        }

        static void SampleChain(StringBuilder sb, GameObject prefab, RuntimeAnimatorController ctrl, string set, float[] clipLen)
        {
            float[] startup = { 0.09f, 0.09f, 0.12f };
            float[] recover = { 0.20f, 0.22f, 0.34f };
            var root = new GameObject("ProbeRoot");
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            rig.transform.SetParent(root.transform, false);
            rig.transform.localScale = Vector3.one * 1.12f;
            var anim = rig.GetComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Transform wm = FindDeep(rig.transform, "HP_WM");
            anim.Play("Idle", 0, 0f);
            anim.Update(0f);
            for (int i = 0; i < 30; i++) anim.Update(1f / 60f);
            const float dt = 1f / 120f;
            for (int hit = 0; hit < 3; hit++)
            {
                string state = hit == 0 ? "Swing1" : hit == 1 ? "Swing2" : "Swing3";
                anim.CrossFadeInFixedTime(state, 0.045f, 0, 0f);
                float total = startup[hit] + recover[hit];
                float baseSpd = Mathf.Clamp(clipLen[hit] / total, 0.9f, 2.8f);
                float el = 0f;
                sb.AppendLine($"== CHAIN {set} {state}");
                while (el < total + 0.45f)
                {
                    anim.speed = el < total ? baseSpd * Phase(hit, el, startup[hit]) : 0.92f;
                    anim.Update(dt);
                    el += dt;
                    Vector3 b = root.transform.InverseTransformPoint(wm.position);
                    Vector3 tip = root.transform.InverseTransformPoint(wm.position + wm.forward * 3.25f);
                    Vector3 d = tip - b;
                    float tipYaw = Mathf.Atan2(tip.x, tip.z) * Mathf.Rad2Deg;
                    float horiz = new Vector2(tip.x, tip.z).magnitude;
                    sb.AppendLine($"CHAIN {set} {state} t={el:0.000} tipYaw={tipYaw:0} tipHoriz={horiz:0.00} tipY={tip.y:0.00} base=({b.x:0.00},{b.y:0.00},{b.z:0.00}) tip=({tip.x:0.00},{tip.y:0.00},{tip.z:0.00})");
                    if (el >= total && hit < 2) break;
                }
            }
            Object.DestroyImmediate(root);
        }

        static Transform FindDeep(Transform r, string name)
        {
            if (r.name == name) return r;
            for (int i = 0; i < r.childCount; i++) { var f = FindDeep(r.GetChild(i), name); if (f != null) return f; }
            return null;
        }
    }
}
