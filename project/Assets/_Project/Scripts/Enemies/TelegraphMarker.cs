using UnityEngine;

namespace ThreeRealms
{
    public enum AttackShape { Cone, Circle, Line }

    /// <summary>
    /// TERA-style ground danger marker. A faint flat shape shows the exact hit area; a brighter
    /// copy grows from the attack origin and is full exactly when the hit lands.
    /// Greybox only: flat translucent meshes, no art.
    /// </summary>
    public class TelegraphMarker : MonoBehaviour
    {
        public const string MaterialResource = "TelegraphUnlit";

        AttackShape _shape;
        Transform _fill;
        Material _outerMat;
        Material _fillMat;
        float _progress;

        static readonly Color OuterColor = new Color(1f, 0.16f, 0.10f, 0.30f);
        static readonly Color FillColor = new Color(1f, 0.30f, 0.10f, 0.62f);
        static readonly Color HotColor = new Color(1f, 0.92f, 0.75f, 0.85f);
        static Material _template;

        /// <param name="reach">Radius for Cone/Circle, length for Line (meters).</param>
        /// <param name="arcDeg">Cone angle in degrees.</param>
        /// <param name="width">Line width in meters.</param>
        public static TelegraphMarker Create(AttackShape shape, float reach, float arcDeg, float width)
        {
            var go = new GameObject("TelegraphMarker");
            var m = go.AddComponent<TelegraphMarker>();
            m._shape = shape;
            m._outerMat = MakeMat(OuterColor, 3000);
            m._fillMat = MakeMat(FillColor, 3001);
            var mesh = BuildMesh(shape, reach, arcDeg, width);

            var outer = MakeChild(go.transform, "Area", mesh, m._outerMat, 0f);
            var fill = MakeChild(go.transform, "Fill", mesh, m._fillMat, 0.02f);
            m._fill = fill.transform;
            m.SetProgress(0f);
            return m;
        }

        public void SetPose(Vector3 origin, float yawDeg, float groundY)
        {
            transform.position = new Vector3(origin.x, groundY + 0.06f, origin.z);
            transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
        }

        public void SetProgress(float p)
        {
            _progress = Mathf.Clamp01(p);
            if (_fill == null) return;
            if (_shape == AttackShape.Line) _fill.localScale = new Vector3(1f, 1f, Mathf.Max(0.001f, _progress));
            else _fill.localScale = new Vector3(Mathf.Max(0.001f, _progress), 1f, Mathf.Max(0.001f, _progress));
        }

        /// <summary>Bright flash while the hit is landing.</summary>
        public void SetImpact()
        {
            SetProgress(1f);
            SetCol(_fillMat, HotColor);
        }

        void OnDestroy()
        {
            if (_outerMat != null) Destroy(_outerMat);
            if (_fillMat != null) Destroy(_fillMat);
        }

        static void SetCol(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        static Material MakeMat(Color c, int queue)
        {
            if (_template == null) _template = Resources.Load<Material>(MaterialResource);
            Material m;
            if (_template != null) m = new Material(_template);
            else
            {
                // Fallback if the transparent material is missing: opaque greybox red.
                m = GreyboxMaterials.Make(new Color(c.r, c.g, c.b));
                if (m == null) m = new Material(Shader.Find("Sprites/Default"));
            }
            SetCol(m, c);
            if (_template != null) m.renderQueue = queue;
            return m;
        }

        static GameObject MakeChild(Transform parent, string name, Mesh mesh, Material mat, float y)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        /// <summary>Flat mesh in local XZ, facing +Z, origin at the attack origin.</summary>
        public static Mesh BuildMesh(AttackShape shape, float reach, float arcDeg, float width)
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            if (shape == AttackShape.Line)
            {
                float hw = width * 0.5f;
                verts.Add(new Vector3(-hw, 0f, 0f));
                verts.Add(new Vector3(-hw, 0f, reach));
                verts.Add(new Vector3(hw, 0f, reach));
                verts.Add(new Vector3(hw, 0f, 0f));
                tris.AddRange(new[] { 0, 1, 2, 0, 2, 3 });
            }
            else
            {
                float total = shape == AttackShape.Circle ? 360f : Mathf.Clamp(arcDeg, 10f, 360f);
                int seg = Mathf.Max(10, Mathf.CeilToInt(total / 7.5f));
                float start = -total * 0.5f;
                verts.Add(Vector3.zero);
                for (int i = 0; i <= seg; i++)
                {
                    float a = (start + total * i / seg) * Mathf.Deg2Rad;
                    verts.Add(new Vector3(Mathf.Sin(a) * reach, 0f, Mathf.Cos(a) * reach));
                }
                for (int i = 1; i <= seg; i++) { tris.Add(0); tris.Add(i + 1); tris.Add(i); }
                // wind so the top face is up (+Y)
                for (int i = 0; i < tris.Count; i += 3) { int t = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = t; }
            }
            var mesh = new Mesh { name = "Telegraph_" + shape };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Hit test that matches the mesh exactly (origin, forward in world space).</summary>
        public static bool Contains(AttackShape shape, Vector3 origin, Vector3 forward, float reach, float arcDeg, float width, Vector3 point)
        {
            var to = point - origin; to.y = 0f;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();
            float d = to.magnitude;
            switch (shape)
            {
                case AttackShape.Circle:
                    return d <= reach;
                case AttackShape.Line:
                    float along = Vector3.Dot(to, forward);
                    float side = Mathf.Abs(Vector3.Dot(to, Vector3.Cross(Vector3.up, forward)));
                    return along >= 0f && along <= reach && side <= width * 0.5f;
                default:
                    if (d > reach) return false;
                    if (d < 0.01f) return true;
                    return Vector3.Angle(forward, to) <= arcDeg * 0.5f;
            }
        }
    }
}
