using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FX.Letter.EditorTools
{
    /// <summary>
    /// Bakes what the burning letter is made of, from the envelope lying in the open GameScene (run again if the envelope's
    /// model or its size changes): the envelope and its seal in the letter's own space (x right, y up, -z to the reader, the
    /// size it has on the table), cut fine enough to roll up, with the sheet it holds; and the materials with the envelope's
    /// textures. TEXCOORD1 of the mesh: place on the letter (0 to 1), layer (0 front, 1 sheet, 2 back, 3 seal).
    /// </summary>
    public static class LetterBurnAssetBuilder
    {
        private const string MeshPath = "Assets/Art/Models/stamp-envelope/LetterBurn.asset";
        private const string MaterialsDir = "Assets/Art/Materials/Letter";

        [MenuItem("Tools/Letter/Rebuild burning letter")]
        public static void Rebuild()
        {
            MeshFilter[] _parts = Resources.FindObjectsOfTypeAll<MeshFilter>().Where(m => m.gameObject.scene.IsValid()).ToArray();
            MeshFilter _envelope = _parts.First(m => m.name == "envelope_low"), _seal = _parts.First(m => m.name == "pict_envelope_low");
            Mesh _made = Build(_envelope, _seal, out _);
            var _kept = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (_kept == null)
            {
                AssetDatabase.CreateAsset(_made, MeshPath);
            }
            else
            {
                // Rewritten through the mesh itself: a copy of the serialized data leaves the old one on the graphics card.
                _kept.Clear();
                CombineInstance[] _both = { new CombineInstance { mesh = _made, subMeshIndex = 0 }, new CombineInstance { mesh = _made, subMeshIndex = 1 } };
                _kept.indexFormat = _made.indexFormat;
                _kept.CombineMeshes(_both, false, false);
                _kept.bounds = _made.bounds;
                EditorUtility.SetDirty(_kept);
            }
            if (!AssetDatabase.IsValidFolder(MaterialsDir)) AssetDatabase.CreateFolder("Assets/Art/Materials", "Letter");
            Paper("LetterPaper", _envelope, 0f);
            Paper("LetterSeal", _seal, 1f);
            Plain("LetterFire", "Corruption/Letter Fire");
            Plain("LetterAsh", "Corruption/Letter Ash");
            AssetDatabase.SaveAssets();
            Debug.Log($"[LETTER] {MeshPath}: {_made.vertexCount} vertices");
        }

        private static Material Plain(string _name, string _shader)
        {
            string _path = $"{MaterialsDir}/{_name}.mat";
            var _material = AssetDatabase.LoadAssetAtPath<Material>(_path);
            if (_material == null)
            {
                _material = new Material(Shader.Find(_shader));
                AssetDatabase.CreateAsset(_material, _path);
            }
            return _material;
        }

        private static void Paper(string _name, MeshFilter _of, float _wax)
        {
            Material _was = _of.GetComponent<Renderer>().sharedMaterial, _material = Plain(_name, "Corruption/Letter Paper");
            _material.SetTexture("_BaseMap", _was.GetTexture("_BaseMap"));
            _material.SetTexture("_BumpMap", _was.GetTexture("_BumpMap"));
            _material.SetColor("_BaseColor", _was.GetColor("_BaseColor"));
            if (_was.HasProperty("_Smoothness")) _material.SetFloat("_Smoothness", _was.GetFloat("_Smoothness"));
            _material.SetFloat("_Wax", _wax);
            EditorUtility.SetDirty(_material);
        }


        class Piece { public List<Vector3> p = new(), n = new(); public List<Vector4> t = new(), plan = new(); public List<Vector2> uv = new(); public List<int> tri = new(); }

        public static Mesh Build(MeshFilter envelope, MeshFilter seal, out Vector3 rest)
        {
            Bounds b = envelope.GetComponent<Renderer>().bounds; rest = b.center;
            Matrix4x4 toLetter = Matrix4x4.TRS(rest, Quaternion.Euler(90, 0, 0), Vector3.one).inverse;
            var size = new Vector2(b.size.x, b.size.z);
            Piece body = Take(envelope, toLetter, size, false), wax = Take(seal, toLetter, size, true);
            DropFlapSides(body, size); Cut(body, .042f); Cut(wax, .032f);
            const int nx = 44, ny = 24; int from = body.p.Count;
            for (int j = 0; j <= ny; j++) for (int i = 0; i <= nx; i++)
            {
                var l = new Vector2(Mathf.Lerp(.025f, .975f, i / (float)nx), Mathf.Lerp(.035f, .955f, j / (float)ny));
                body.p.Add(new Vector3((l.x - .5f) * size.x, (l.y - .5f) * size.y, .004f)); body.n.Add(Vector3.back); body.t.Add(new Vector4(1, 0, 0, -1)); body.uv.Add(new Vector2(l.x * .8f + .03f, l.y * .4f + .55f)); body.plan.Add(new Vector4(l.x, l.y, 1, 0));
            }
            for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) { int k = from + j * (nx + 1) + i; body.tri.AddRange(new[] { k, k + nx + 1, k + 1, k + 1, k + nx + 1, k + nx + 2 }); }
            var mesh = new Mesh { name = "LetterBurn", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            int first = body.p.Count;
            mesh.SetVertices(body.p.Concat(wax.p).ToList()); mesh.SetNormals(body.n.Concat(wax.n).ToList()); mesh.SetTangents(body.t.Concat(wax.t).ToList());
            mesh.SetUVs(0, body.uv.Concat(wax.uv).ToList()); mesh.SetUVs(1, body.plan.Concat(wax.plan).ToList());
            mesh.subMeshCount = 2; mesh.SetTriangles(body.tri, 0); mesh.SetTriangles(wax.tri.Select(i => i + first).ToList(), 1);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(size.x * 1.3f, size.y * 1.6f, 1.2f));
            return mesh;
        }

        static Piece Take(MeshFilter filter, Matrix4x4 toLetter, Vector2 size, bool seal)
        {
            Mesh m = filter.sharedMesh; Matrix4x4 to = toLetter * filter.transform.localToWorldMatrix, normals = to.inverse.transpose; var piece = new Piece();
            Vector3[] p = m.vertices, n = m.normals; Vector4[] t = m.tangents; Vector2[] uv = m.uv;
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 q = to.MultiplyPoint3x4(p[i]), nn = normals.MultiplyVector(n[i]).normalized, tt = to.MultiplyVector(t[i]).normalized;
                // The thin sides of the flap take the light like the paper beside them, or they draw a dotted black line.
                if (!seal && nn.z < .3f && nn.z > -.8f) nn = new Vector3(nn.x * .35f, nn.y * .35f, -1f).normalized;
                piece.p.Add(q); piece.n.Add(nn); piece.t.Add(new Vector4(tt.x, tt.y, tt.z, t[i].w * Mathf.Sign(to.determinant))); piece.uv.Add(uv[i]);
                piece.plan.Add(new Vector4(q.x / size.x + .5f, q.y / size.y + .5f, seal ? 3 : nn.z < .3f ? 0 : 2, 0));
            }
            int[] tri = m.triangles; bool flip = to.determinant < 0;
            for (int i = 0; i < tri.Length; i += 3) { piece.tri.Add(tri[i]); piece.tri.Add(tri[i + (flip ? 2 : 1)]); piece.tri.Add(tri[i + (flip ? 1 : 2)]); }
            return piece;
        }

        // The flap's thin sides are less than a pixel wide: all they ever show is a dotted dark line across the envelope.
        static void DropFlapSides(Piece m, Vector2 size)
        {
            var kept = new List<int>(m.tri.Count);
            for (int i = 0; i < m.tri.Count; i += 3)
            {
                Vector3 a = m.p[m.tri[i]], b = m.p[m.tri[i + 1]], c = m.p[m.tri[i + 2]];
                bool side = Mathf.Abs(Vector3.Cross(b - a, c - a).normalized.z) < .5f;
                bool inside = new[] { a, b, c }.All(v => Mathf.Abs(v.x) < size.x * .49f || Mathf.Abs(v.y) < size.y * .30f) && new[] { a, b, c }.Any(v => Mathf.Abs(v.x) < size.x * .49f && Mathf.Abs(v.y) < size.y * .485f);
                if (side && inside) continue;
                kept.Add(m.tri[i]); kept.Add(m.tri[i + 1]); kept.Add(m.tri[i + 2]);
            }
            m.tri = kept;
        }

        // Every edge too long is cut in its middle, on both sides at once: no crack along the seams.
        static void Cut(Piece m, float most)
        {
            for (int pass = 0; pass < 9; pass++)
            {
                var middle = new Dictionary<long, int>(); var next = new List<int>(m.tri.Count * 2); bool any = false;
                int Mid(int a, int b)
                {
                    if ((m.p[a] - m.p[b]).sqrMagnitude <= most * most) return -1;
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (!middle.TryGetValue(key, out int k))
                    {
                        k = m.p.Count; middle[key] = k;
                        m.p.Add((m.p[a] + m.p[b]) / 2); m.n.Add((m.n[a] + m.n[b]).normalized); Vector4 t = (m.t[a] + m.t[b]) / 2; t.w = m.t[a].w; m.t.Add(t);
                        m.uv.Add((m.uv[a] + m.uv[b]) / 2); Vector4 pl = (m.plan[a] + m.plan[b]) / 2; m.plan.Add(pl);
                    }
                    any = true; return k;
                }
                for (int i = 0; i < m.tri.Count; i += 3)
                {
                    int a = m.tri[i], b = m.tri[i + 1], c = m.tri[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    void T(int x, int y, int z) { next.Add(x); next.Add(y); next.Add(z); }
                    int cuts = (ab >= 0 ? 1 : 0) + (bc >= 0 ? 1 : 0) + (ca >= 0 ? 1 : 0);
                    if (cuts == 0) T(a, b, c);
                    else if (cuts == 3) { T(a, ab, ca); T(ab, b, bc); T(ca, bc, c); T(ab, bc, ca); }
                    else if (cuts == 1) { if (ab >= 0) { T(a, ab, c); T(ab, b, c); } else if (bc >= 0) { T(a, b, bc); T(a, bc, c); } else { T(a, b, ca); T(ca, b, c); } }
                    else if (ab < 0) { T(a, b, bc); T(a, bc, ca); T(ca, bc, c); }
                    else if (bc < 0) { T(b, c, ca); T(b, ca, ab); T(ab, ca, a); }
                    else { T(c, a, ab); T(c, ab, bc); T(bc, ab, b); }
                }
                m.tri = next; if (!any) break;
            }
        }
    }
}
