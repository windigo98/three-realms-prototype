using UnityEngine;

namespace ThreeRealms
{
    public static class GuardianFactory
    {
        public static GameObject Build(Vector3 pos, Transform parent)
        {
            var root = new GameObject("GuardianFrame");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            root.tag = "Player";

            var cc = root.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 1.15f, 0f);
            cc.height = 2.2f;
            cc.radius = 0.45f;
            cc.slopeLimit = 40f;
            cc.stepOffset = 0.35f;

            var hp = root.AddComponent<FrameHardpoints>();
            hp.Slots = new FrameHardpoints.Slot[8];

            var partColors = new Color[]
            {
                new Color(0.75f, 0.80f, 0.88f), // CO pale white-blue core plate
                new Color(0.48f, 0.52f, 0.60f), // CH chassis waist armor
                new Color(0.68f, 0.74f, 0.84f), // LA left pauldron
                new Color(0.68f, 0.74f, 0.84f), // RA right pauldron
                new Color(0.46f, 0.50f, 0.58f), // LL left thigh guard
                new Color(0.46f, 0.50f, 0.58f), // RL right thigh guard
                new Color(0.76f, 0.80f, 0.86f), // WM steel blade (length from WeaponProfile)
                new Color(0.32f, 0.56f, 0.82f)  // SM blue shift pack
            };
            var rigPartScale = new Vector3[]
            {
                new Vector3(0.34f, 0.26f, 0.14f), // CO
                new Vector3(0.44f, 0.18f, 0.30f), // CH
                new Vector3(0.22f, 0.20f, 0.22f), // LA pauldron
                new Vector3(0.22f, 0.20f, 0.22f), // RA pauldron
                new Vector3(0.21f, 0.26f, 0.21f), // LL
                new Vector3(0.21f, 0.26f, 0.21f), // RL
                new Vector3(0.14f, 0.14f, 0.70f), // WM (overridden by ApplyWeaponVisual)
                new Vector3(0.34f, 0.28f, 0.18f)  // SM back pack
            };

            var rigPrefab = Resources.Load<GameObject>("GuardianRig");
            var animCtrl = Resources.Load<RuntimeAnimatorController>("GuardianAnimator");
            Animator rigAnim = null;

            if (rigPrefab != null)
            {
                var rig = Object.Instantiate(rigPrefab, root.transform, false);
                rig.name = "GuardianRig";
                rig.transform.localPosition = Vector3.zero;
                rig.transform.localRotation = Quaternion.identity;
                // Scale ~1.12x so the stylized robot Frame stands ~2.1m tall matching CharacterController.
                rig.transform.localScale = Vector3.one * 1.12f;

                rigAnim = rig.GetComponent<Animator>();
                if (rigAnim != null && animCtrl != null)
                    rigAnim.runtimeAnimatorController = animCtrl;

                // Ensure every renderer on the rig uses URP Lit from Resources/GreyboxLit.mat
                var fallbackMat = Mat(new Color(0.54f, 0.58f, 0.64f));
                foreach (var r in rig.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.sharedMaterial == null || r.sharedMaterial.shader == null || r.sharedMaterial.shader.name == "Hidden/InternalErrorShader")
                        r.sharedMaterial = fallbackMat;
                }

                for (int i = 0; i < 8; i++)
                {
                    var id = HardpointNames.All[i];
                    var anchor = FindDeep(rig.transform, "HP_" + HardpointNames.Code(id));
                    if (anchor == null)
                    {
                        var go = new GameObject("HP_" + HardpointNames.Code(id));
                        go.transform.SetParent(rig.transform, false);
                        anchor = go.transform;
                    }
                    hp.Slots[i] = new FrameHardpoints.Slot { Id = id, Anchor = anchor };

                    var partGo = Prim(anchor, PrimitiveType.Cube, "Part_" + HardpointNames.Code(id),
                        Vector3.zero, rigPartScale[i], Mat(partColors[i]));
                    if (id == HardpointId.WM) ApplyWeaponVisual(partGo, 1f / 1.12f);
                    DisableCollider(partGo);
                    var part = partGo.AddComponent<FramePart>();
                    part.Slot = id;
                    part.Mass = id == HardpointId.CH ? 2f : 1f;
                    part.Renderers = partGo.GetComponentsInChildren<Renderer>();
                    hp.Slots[i].Mounted = part;
                }
            }
            else
            {
                BuildLegacyGreybox(root, hp, partColors);
            }

            hp.RebuildMap();

            var input = root.AddComponent<FrameInput>();
            var vitals = root.AddComponent<FrameVitals>();
            var motor = root.AddComponent<GuardianMotor>();
            var dodge = root.AddComponent<DodgeController>();
            var targeting = root.AddComponent<StickyTargeting>();
            var combo = root.AddComponent<ComboAttack>();
            var recovery = root.AddComponent<FallRecovery>();

            recovery.Motor = motor;
            recovery.Dodge = dodge;
            recovery.Combo = combo;
            combo.Targeting = targeting;
            combo.Dodge = dodge;
            combo.Body = root.transform;
            motor.Input = input;
            dodge.Input = input;
            dodge.Vitals = vitals;
            dodge.Controller = cc;

            if (rigAnim != null)
            {
                var ga = root.AddComponent<GuardianAnimator>();
                ga.RigAnimator = rigAnim;
                ga.Motor = motor;
                ga.Combo = combo;
                ga.Dodge = dodge;
                ga.Vitals = vitals;
            }

            return root;
        }

        static void BuildLegacyGreybox(GameObject root, FrameHardpoints hp, Color[] partColors)
        {
            var bodyMat = Mat(new Color(0.62f, 0.64f, 0.68f));
            var headMat = Mat(new Color(0.70f, 0.72f, 0.76f));
            DisableCollider(Prim(root.transform, PrimitiveType.Capsule, "Torso",
                new Vector3(0f, 1.15f, 0f), new Vector3(0.9f, 0.7f, 0.7f), bodyMat));
            DisableCollider(Prim(root.transform, PrimitiveType.Sphere, "Head",
                new Vector3(0f, 2.05f, 0.05f), Vector3.one * 0.38f, headMat));

            var anchors = new (HardpointId id, Vector3 p, Vector3 euler)[]
            {
                (HardpointId.CO, new Vector3(0f, 1.35f, 0.22f), Vector3.zero),
                (HardpointId.CH, new Vector3(0f, 0.85f, 0f), Vector3.zero),
                (HardpointId.LA, new Vector3(-0.55f, 1.45f, 0f), new Vector3(0f, 0f, 8f)),
                (HardpointId.RA, new Vector3(0.55f, 1.45f, 0f), new Vector3(0f, 0f, -8f)),
                (HardpointId.LL, new Vector3(-0.22f, 0.55f, 0f), Vector3.zero),
                (HardpointId.RL, new Vector3(0.22f, 0.55f, 0f), Vector3.zero),
                (HardpointId.WM, new Vector3(0.55f, 1.15f, 0.25f), new Vector3(0f, 0f, -15f)),
                (HardpointId.SM, new Vector3(0f, 1.55f, -0.28f), Vector3.zero)
            };
            var partScale = new Vector3[]
            {
                new Vector3(0.46f, 0.36f, 0.22f),
                new Vector3(0.7f, 0.28f, 0.5f),
                new Vector3(0.22f, 0.7f, 0.22f),
                new Vector3(0.22f, 0.7f, 0.22f),
                new Vector3(0.24f, 0.7f, 0.24f),
                new Vector3(0.24f, 0.7f, 0.24f),
                new Vector3(0.16f, 0.16f, 0.7f),
                new Vector3(0.36f, 0.18f, 0.22f)
            };
            for (int i = 0; i < 8; i++)
            {
                var a = anchors[i];
                var anchor = new GameObject("HP_" + HardpointNames.Code(a.id));
                anchor.transform.SetParent(root.transform, false);
                anchor.transform.localPosition = a.p;
                anchor.transform.localRotation = Quaternion.Euler(a.euler);
                hp.Slots[i] = new FrameHardpoints.Slot { Id = a.id, Anchor = anchor.transform };
                var typ = (a.id == HardpointId.LA || a.id == HardpointId.RA || a.id == HardpointId.LL || a.id == HardpointId.RL)
                    ? PrimitiveType.Capsule : PrimitiveType.Cube;
                var partGo = Prim(anchor.transform, typ, "Part_" + HardpointNames.Code(a.id),
                    Vector3.zero, partScale[i], Mat(partColors[i]));
                if (a.id == HardpointId.WM) ApplyWeaponVisual(partGo, 1f);
                DisableCollider(partGo);
                var part = partGo.AddComponent<FramePart>();
                part.Slot = a.id;
                part.Mass = a.id == HardpointId.CH ? 2f : 1f;
                part.Renderers = partGo.GetComponentsInChildren<Renderer>();
                hp.Slots[i].Mounted = part;
            }
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        static void ApplyWeaponVisual(GameObject go, float scaleComp)
        {
            float len = 3.25f * scaleComp;
            float thick = 0.12f * scaleComp;
            var profile = WeaponProfile.LoadPlaceholder();
            if (profile != null && profile.Stats != null)
            {
                len = profile.Stats.VisualLength * scaleComp;
                thick = profile.Stats.VisualThickness * scaleComp;
            }
            go.transform.localScale = new Vector3(thick, thick, len);
            go.transform.localPosition = new Vector3(0f, 0f, len * 0.5f);
        }

        static GameObject Prim(Transform parent, PrimitiveType typ, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(typ);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go;
        }

        static void DisableCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
        }

        static Material Mat(Color c) => GreyboxMaterials.Make(c);
    }
}
