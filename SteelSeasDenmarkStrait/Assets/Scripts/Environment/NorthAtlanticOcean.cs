using UnityEngine;

namespace SteelSeas.Environment
{
    /// <summary>
    /// High-resolution ocean mesh grid centered on the active camera XZ so the North Atlantic
    /// stretches seamlessly to the foggy horizon with crisp near-ship wave geometry.
    /// </summary>
    public class NorthAtlanticOcean : MonoBehaviour
    {
        public Material OceanMaterial;
        public float GridExtent = 28000f;
        public int GridResolution = 140;
        public float SnapStep = 40f;

        private MeshFilter _mf;
        private MeshRenderer _mr;

        public void BuildOceanMesh(Material mat)
        {
            OceanMaterial = mat;
            _mf = GetComponent<MeshFilter>();
            if (_mf == null) _mf = gameObject.AddComponent<MeshFilter>();
            _mr = GetComponent<MeshRenderer>();
            if (_mr == null) _mr = gameObject.AddComponent<MeshRenderer>();

            _mr.sharedMaterial = OceanMaterial;
            _mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _mr.receiveShadows = true;

            // Radial/non-uniform density grid: dense near center (for wave curvature), stretching out to horizon
            int n = GridResolution;
            int vertCount = (n + 1) * (n + 1);
            var verts = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var tris = new int[n * n * 6];

            int vi = 0;
            for (int z = 0; z <= n; z++)
            {
                float nz = (z / (float)n) * 2f - 1f;
                float wz = Mathf.Sign(nz) * Mathf.Pow(Mathf.Abs(nz), 1.85f) * GridExtent;
                for (int x = 0; x <= n; x++)
                {
                    float nx = (x / (float)n) * 2f - 1f;
                    float wx = Mathf.Sign(nx) * Mathf.Pow(Mathf.Abs(nx), 1.85f) * GridExtent;
                    verts[vi] = new Vector3(wx, 0f, wz);
                    normals[vi] = Vector3.up;
                    uvs[vi] = new Vector2(x / (float)n, z / (float)n);
                    vi++;
                }
            }

            int ti = 0;
            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    int i0 = z * (n + 1) + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + (n + 1);
                    int i3 = i2 + 1;
                    tris[ti++] = i0; tris[ti++] = i2; tris[ti++] = i1;
                    tris[ti++] = i1; tris[ti++] = i2; tris[ti++] = i3;
                }
            }

            var mesh = new Mesh { name = "NorthAtlanticOceanMesh" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(GridExtent * 2.2f, 200f, GridExtent * 2.2f));
            _mf.sharedMesh = mesh;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 cp = cam.transform.position;
            float sx = Mathf.Round(cp.x / SnapStep) * SnapStep;
            float sz = Mathf.Round(cp.z / SnapStep) * SnapStep;
            transform.position = new Vector3(sx, 0f, sz);
        }
    }
}
