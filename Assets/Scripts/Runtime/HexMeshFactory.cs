using System.Collections.Generic;
using UnityEngine;

namespace HexCivMini.Runtime
{
    public static class HexMeshFactory
    {
        private static Shader _cachedLitShader;
        private static Shader _cachedUnlitShader;
        private static Mesh _unitCubeMesh;
        private static Mesh _unitCylinderMesh;
        private static Mesh _unitSphereMesh;

        public static Shader GetLitShader()
        {
            if (_cachedLitShader != null) return _cachedLitShader;
            _cachedLitShader = Shader.Find("Standard")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Sprites/Default");
            return _cachedLitShader;
        }

        public static Shader GetUnlitShader()
        {
            if (_cachedUnlitShader != null) return _cachedUnlitShader;
            _cachedUnlitShader = Shader.Find("Unlit/Color")
                ?? Shader.Find("Sprites/Default")
                ?? GetLitShader();
            return _cachedUnlitShader;
        }

        public static Material CreateLitMaterial(Color color, float smoothness = 0.25f)
        {
            var shader = GetLitShader();
            var mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.08f);
            return mat;
        }

        public static Material CreateUnlitMaterial(Color color)
        {
            var shader = GetUnlitShader();
            var mat = new Material(shader);
            mat.color = color;
            return mat;
        }

        public static GameObject CreateVisualMesh(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            return go;
        }

        public static Mesh GetUnitCubeMesh()
        {
            if (_unitCubeMesh != null) return _unitCubeMesh;
            _unitCubeMesh = CreateBoxMesh(1f, 1f, 1f);
            return _unitCubeMesh;
        }

        public static Mesh GetUnitCylinderMesh()
        {
            if (_unitCylinderMesh != null) return _unitCylinderMesh;
            _unitCylinderMesh = CreateCylinderMesh(0.5f, 2f, 18);
            return _unitCylinderMesh;
        }

        public static Mesh GetUnitSphereMesh()
        {
            if (_unitSphereMesh != null) return _unitSphereMesh;
            _unitSphereMesh = CreateSphereMesh(0.5f, 10, 14);
            return _unitSphereMesh;
        }

        /// <summary>
        /// Pointy-top hex prism centered at (0,0,0), top at y=0, bottom at y=-height.
        /// </summary>
        public static Mesh CreateHexPrismMesh(float radius, float height)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();

            Vector3[] topRing = new Vector3[6];
            Vector3[] botRing = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                float angle = (60f * i - 30f) * Mathf.Deg2Rad;
                float x = radius * Mathf.Cos(angle);
                float z = radius * Mathf.Sin(angle);
                topRing[i] = new Vector3(x, 0f, z);
                botRing[i] = new Vector3(x, -height, z);
            }

            int topCenter = verts.Count;
            verts.Add(Vector3.zero);
            norms.Add(Vector3.up);
            for (int i = 0; i < 6; i++)
            {
                verts.Add(topRing[i]);
                norms.Add(Vector3.up);
            }
            for (int i = 0; i < 6; i++)
            {
                int a = topCenter + 1 + i;
                int b = topCenter + 1 + ((i + 1) % 6);
                tris.Add(topCenter);
                tris.Add(b);
                tris.Add(a);
            }

            for (int i = 0; i < 6; i++)
            {
                int next = (i + 1) % 6;
                Vector3 t0 = topRing[i];
                Vector3 t1 = topRing[next];
                Vector3 b0 = botRing[i];
                Vector3 b1 = botRing[next];
                Vector3 edge = t1 - t0;
                Vector3 n = new Vector3(edge.z, 0f, -edge.x).normalized;

                int idx = verts.Count;
                verts.Add(t0); verts.Add(t1); verts.Add(b1); verts.Add(b0);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }

            var mesh = new Mesh { name = "HexPrism" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateBoxMesh(float w, float h, float d)
        {
            float hx = w * 0.5f, hy = h * 0.5f, hz = d * 0.5f;
            var verts = new List<Vector3>(24);
            var norms = new List<Vector3>(24);
            var tris = new List<int>(36);

            void AddFace(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n)
            {
                int i = verts.Count;
                verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            AddFace(new Vector3(-hx, hy, -hz), new Vector3(-hx, hy, hz), new Vector3(hx, hy, hz), new Vector3(hx, hy, -hz), Vector3.up);
            AddFace(new Vector3(-hx, -hy, hz), new Vector3(-hx, -hy, -hz), new Vector3(hx, -hy, -hz), new Vector3(hx, -hy, hz), Vector3.down);
            AddFace(new Vector3(-hx, -hy, -hz), new Vector3(-hx, hy, -hz), new Vector3(hx, hy, -hz), new Vector3(hx, -hy, -hz), Vector3.back);
            AddFace(new Vector3(hx, -hy, hz), new Vector3(hx, hy, hz), new Vector3(-hx, hy, hz), new Vector3(-hx, -hy, hz), Vector3.forward);
            AddFace(new Vector3(-hx, -hy, hz), new Vector3(-hx, hy, hz), new Vector3(-hx, hy, -hz), new Vector3(-hx, -hy, -hz), Vector3.left);
            AddFace(new Vector3(hx, -hy, -hz), new Vector3(hx, hy, -hz), new Vector3(hx, hy, hz), new Vector3(hx, -hy, hz), Vector3.right);

            var mesh = new Mesh { name = "UnitBox" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateCylinderMesh(float radius, float height, int segments)
        {
            float hh = height * 0.5f;
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();

            int topC = verts.Count;
            verts.Add(new Vector3(0f, hh, 0f)); norms.Add(Vector3.up);
            int botC = verts.Count;
            verts.Add(new Vector3(0f, -hh, 0f)); norms.Add(Vector3.down);

            for (int i = 0; i < segments; i++)
            {
                float a0 = (2f * Mathf.PI * i) / segments;
                float a1 = (2f * Mathf.PI * ((i + 1) % segments)) / segments;
                Vector3 p0t = new Vector3(Mathf.Cos(a0) * radius, hh, Mathf.Sin(a0) * radius);
                Vector3 p1t = new Vector3(Mathf.Cos(a1) * radius, hh, Mathf.Sin(a1) * radius);
                Vector3 p0b = new Vector3(p0t.x, -hh, p0t.z);
                Vector3 p1b = new Vector3(p1t.x, -hh, p1t.z);

                int tc = verts.Count;
                verts.Add(p0t); verts.Add(p1t);
                norms.Add(Vector3.up); norms.Add(Vector3.up);
                tris.Add(topC); tris.Add(tc + 1); tris.Add(tc);

                int bc = verts.Count;
                verts.Add(p0b); verts.Add(p1b);
                norms.Add(Vector3.down); norms.Add(Vector3.down);
                tris.Add(botC); tris.Add(bc); tris.Add(bc + 1);

                Vector3 n0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 n1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                int sc = verts.Count;
                verts.Add(p0t); verts.Add(p1t); verts.Add(p1b); verts.Add(p0b);
                norms.Add(n0); norms.Add(n1); norms.Add(n1); norms.Add(n0);
                tris.Add(sc); tris.Add(sc + 1); tris.Add(sc + 2);
                tris.Add(sc); tris.Add(sc + 2); tris.Add(sc + 3);
            }

            var mesh = new Mesh { name = "UnitCylinder" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateSphereMesh(float radius, int rings, int slices)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();

            for (int r = 0; r <= rings; r++)
            {
                float v = (float)r / rings;
                float phi = v * Mathf.PI;
                for (int s = 0; s <= slices; s++)
                {
                    float u = (float)s / slices;
                    float theta = u * 2f * Mathf.PI;
                    Vector3 n = new Vector3(
                        Mathf.Sin(phi) * Mathf.Cos(theta),
                        Mathf.Cos(phi),
                        Mathf.Sin(phi) * Mathf.Sin(theta)
                    );
                    verts.Add(n * radius);
                    norms.Add(n);
                }
            }

            int stride = slices + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < slices; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = (r + 1) * stride + s;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            var mesh = new Mesh { name = "UnitSphere" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
