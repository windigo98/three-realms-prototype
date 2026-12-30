using UnityEngine;

namespace ThreeRealms
{
    public static class GreyboxEnemies
    {
        static readonly Color Grey = new Color(0.52f, 0.53f, 0.55f);
        static readonly Color GreyDark = new Color(0.40f, 0.41f, 0.43f);

        public static GameObject BuildWalker(Vector3 pos, Transform parent, Transform player, string label)
        {
            var root = new GameObject(label);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;

            var cc = root.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 1.05f, 0f);
            cc.height = 2.0f;
            cc.radius = 0.4f;
            cc.slopeLimit = 40f;

            var mat = GreyboxMaterials.Make(Grey);
            var dark = GreyboxMaterials.Make(GreyDark);
            var body = Prim(root.transform, PrimitiveType.Capsule, "Body", new Vector3(0f, 1.0f, 0f), new Vector3(0.95f, 0.9f, 0.95f), mat);
            DisableCol(body);
            var head = Prim(root.transform, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.9f, 0.05f), Vector3.one * 0.42f, mat);
            DisableCol(head);
            var arm = Prim(root.transform, PrimitiveType.Cube, "Arm", new Vector3(0.45f, 1.15f, 0.25f), new Vector3(0.16f, 0.16f, 1.1f), dark);
            arm.transform.localPosition = new Vector3(0.5f, 1.15f, 0.55f);
            DisableCol(arm);

            var target = root.AddComponent<CombatTarget>();
            target.Priority = 10;
            target.MaxHealth = 55f;
            target.Health = 55f;
            target.Label = label;
            target.BodyRadius = 0.45f;
            target.HurtHeight = 2.1f;

            var brain = root.AddComponent<EnemyBrain>();
            brain.Kind = EnemyKind.Walker;
            brain.Label = label;
            brain.Player = player;
            brain.Self = target;
            brain.Controller = cc;
            brain.Mobile = true;
            brain.WalkSpeed = 3.2f;
            brain.PreferredRange = 3.0f;
            brain.TelegraphDuration = 0.7f;
            brain.AttackDamage = 10f;
            // Cone swipe. The ground marker is the real hit area (reach 3.6 m, 100 degrees).
            brain.Shape = AttackShape.Cone;
            brain.AttackReach = 3.6f;
            brain.AttackArc = 100f;
            brain.HeadHeight = 2.6f;
            return root;
        }

        /// <summary>Walker variant with a long grey lance and a line thrust. Same brain, different shape.</summary>
        public static GameObject BuildLancer(Vector3 pos, Transform parent, Transform player, string label)
        {
            var root = BuildWalker(pos, parent, player, label);
            var arm = root.transform.Find("Arm");
            if (arm != null)
            {
                arm.localScale = new Vector3(0.14f, 0.14f, 2.6f);
                arm.localPosition = new Vector3(0.5f, 1.15f, 1.2f);
            }
            var target = root.GetComponent<CombatTarget>();
            target.MaxHealth = 45f;
            target.Health = 45f;
            var brain = root.GetComponent<EnemyBrain>();
            brain.WalkSpeed = 3.4f;
            brain.PreferredRange = 5.0f;
            brain.PreferredRangeSlack = 0.8f;
            brain.TelegraphDuration = 0.8f;
            brain.AttackDamage = 12f;
            brain.Shape = AttackShape.Line;
            brain.AttackReach = 6.5f;
            brain.AttackWidth = 1.8f;
            brain.RecacheRig();
            return root;
        }

        public static GameObject BuildPylon(Vector3 pos, Transform parent, Transform player, string label)
        {
            var root = new GameObject(label);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;

            var mat = GreyboxMaterials.Make(GreyDark);
            var cap = GreyboxMaterials.Make(Grey);
            var shaft = Prim(root.transform, PrimitiveType.Cylinder, "Shaft", new Vector3(0f, 1.4f, 0f), new Vector3(1.3f, 1.4f, 1.3f), mat);
            DisableCol(shaft);
            var top = Prim(root.transform, PrimitiveType.Cylinder, "Cap", new Vector3(0f, 2.85f, 0f), new Vector3(1.7f, 0.12f, 1.7f), cap);
            DisableCol(top);
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.5f, 0f);
            col.size = new Vector3(1.6f, 3.0f, 1.6f);

            var target = root.AddComponent<CombatTarget>();
            target.Priority = 8;
            target.MaxHealth = 80f;
            target.Health = 80f;
            target.Label = label;
            target.BodyRadius = 0.9f;
            target.HurtHeight = 3.0f;

            var brain = root.AddComponent<EnemyBrain>();
            brain.Kind = EnemyKind.Pylon;
            brain.Label = label;
            brain.Player = player;
            brain.Self = target;
            brain.Mobile = false;
            brain.NoticeRange = 12f;
            brain.LoseRange = 16f;
            brain.PreferredRange = 0f;
            brain.TelegraphDuration = 0.9f;
            brain.AttackDuration = 0.2f;
            brain.RecoverDuration = 1.1f;
            brain.AttackCooldown = 2.4f;
            brain.AttackDamage = 12f;
            // Ground slam, full circle. Marker radius equals the hit radius.
            brain.Shape = AttackShape.Circle;
            brain.AttackReach = 4.5f;
            brain.TriggerRange = 7.0f;
            brain.HeadHeight = 3.4f;
            brain.StaggerHits = 4;
            brain.RespawnDelay = 6f;
            return root;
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
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }

        static void DisableCol(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
        }
    }
}
