using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Avatars.Cosmetics.EditorTools
{
    /// <summary>
    /// Closes the cat's skin. The artist's body is a tube open at the neck, hidden inside the head at rest: as soon as
    /// the cat looks up or down (80° in the lobby, 60° seated) the head tips and everyone sees inside the body, down to
    /// the back of its clothes. Its arms are open at the shoulder too (seen from behind without an outfit). The skin worn
    /// by Cat_Avatar is therefore the artist's own meshes, vertex for vertex, plus a dome on each open ring: inside the
    /// head or the body at rest, a neck or a shoulder when they part.
    /// The model file stays as the artist exports it; after a new export, run the menu again (Rebuild assets does).
    /// </summary>
    public static class CatSkinCloser
    {
        public const string ModelPath = "Assets/Art/Models/Cat_Animations_v1.fbx";
        public const string CatPrefabPath = "Assets/Prefabs/Avatars/Cat_Avatar.prefab";
        public static readonly string[] OpenParts = { "Body", "Arms" };

        // Height of a dome, in radii of its ring: tall enough to meet the tipped head, short enough to stay inside it at rest.
        private const float DomeHeight = 0.75f;
        private const int DomeRings = 6;
        // The dome wears the fur just under the ring, mirrored: how far down it reads, in edges of the last row. Short, to
        // stay in the dark fur painted along the edge.
        private const float FurReach = 0.35f;

        /// <summary>The closed copy of a part of the artist's model.</summary>
        public static string ClosedPath(string part) => $"Assets/Art/Models/Cat_{part}_Closed.asset";

        [MenuItem("Tools/Cat Cosmetics/Close the skin")]
        public static void Apply()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(CatPrefabPath);
            try
            {
                bool changed = false;
                foreach (string part in OpenParts)
                {
                    Mesh closed = SaveClosed(part);
                    SkinnedMeshRenderer skin = Array.Find(root.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == part);
                    if (skin.sharedMesh == closed) continue;
                    skin.sharedMesh = closed;
                    changed = true;
                }
                if (changed) PrefabUtility.SaveAsPrefabAsset(root, CatPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            Debug.Log("[CatCosmetics] Skin closed: " + string.Join(", ", OpenParts));
        }

        // Written over the existing asset: whatever wears it keeps its reference.
        private static Mesh SaveClosed(string part)
        {
            string path = ClosedPath(part);
            Mesh closed = Close(Source(part));
            closed.name = Path.GetFileNameWithoutExtension(path);
            var asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (asset == null)
            {
                AssetDatabase.CreateAsset(closed, path);
                return closed;
            }
            EditorUtility.CopySerialized(closed, asset);
            UnityEngine.Object.DestroyImmediate(closed);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            // The copy leaves the old shape on the graphics card (a crumpled dome in this editor, right on disk): read it
            // again. Importing it again does not do it, its file has not changed.
            Resources.UnloadAsset(asset);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        /// <summary>A part of the skin as the artist exports it, open.</summary>
        public static Mesh Source(string part)
        {
            foreach (UnityEngine.Object sub in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
                if (sub is Mesh mesh && mesh.name == part) return mesh;
            throw new InvalidOperationException($"No mesh '{part}' in {ModelPath}.");
        }

        /// <summary>A copy of <paramref name="source"/> with a dome on each of its open rings.</summary>
        public static Mesh Close(Mesh source)
        {
            Vector3[] positions = source.vertices;
            Vector3[] normals = source.normals;
            Vector4[] tangents = source.tangents;
            Vector2[] uvs = source.uv;
            BoneWeight[] weights = source.boneWeights;
            int[] triangles = source.triangles;

            var outPositions = new List<Vector3>(positions);
            var outNormals = new List<Vector3>(normals);
            var outTangents = new List<Vector4>(tangents);
            var outUvs = new List<Vector2>(uvs);
            var outWeights = new List<BoneWeight>(weights);
            var outTriangles = new List<int>(triangles);
            foreach (List<OpenEdge> ring in OpenRings(positions, triangles)) Dome(ring);

            Mesh closed = UnityEngine.Object.Instantiate(source);
            closed.SetVertices(outPositions);
            closed.SetNormals(outNormals);
            closed.SetTangents(outTangents);
            closed.SetUVs(0, outUvs);
            closed.boneWeights = outWeights.ToArray();
            closed.bindposes = source.bindposes;
            closed.SetTriangles(outTriangles, 0);
            closed.RecalculateBounds();
            return closed;

            int Add(Vector3 position, Vector3 normal, Vector4 tangent, Vector2 uv, BoneWeight weight)
            {
                outPositions.Add(position);
                outNormals.Add(normal);
                outTangents.Add(tangent);
                outUvs.Add(uv);
                outWeights.Add(weight);
                return outPositions.Count - 1;
            }

            void Dome(List<OpenEdge> ring)
            {
                Vector3 centre = Vector3.zero, up = Vector3.zero, outwards = Vector3.zero;
                foreach (OpenEdge edge in ring) centre += (positions[edge.A] + positions[edge.B]) * 0.5f / ring.Count;
                float radius = 0f;
                var onRing = new HashSet<int>();
                foreach (OpenEdge edge in ring)
                {
                    Vector3 a = positions[edge.A] - centre, b = positions[edge.B] - centre;
                    radius += a.magnitude / ring.Count;
                    up += Vector3.Cross(b, a);
                    outwards += (a + b) * 0.5f - (positions[edge.Under] - centre);
                    onRing.Add(edge.A);
                    onRing.Add(edge.B);
                }
                up = Vector3.Dot(up, outwards) < 0f ? -up.normalized : up.normalized; // away from the skin the ring ends
                float height = radius * DomeHeight;
                BoneWeight middle = Blend(weights, onRing);

                // One meridian per vertex of the ring (two where the fur's texture is cut), from the ring to the top.
                var meridians = new Dictionary<int, int[]>();
                int[] Meridian(int start)
                {
                    if (meridians.TryGetValue(start, out int[] line)) return line;
                    line = new int[DomeRings];
                    line[0] = start;
                    Vector3 spoke = positions[start] - centre;
                    Vector2 reach = FurUnder(start, positions, uvs, triangles, onRing, up) * FurReach;
                    for (int k = 1; k < DomeRings; k++)
                    {
                        float angle = k * Mathf.PI * 0.5f / DomeRings;
                        Vector3 position = centre + spoke * Mathf.Cos(angle) + up * (height * Mathf.Sin(angle));
                        Vector3 round = (spoke.normalized * (Mathf.Cos(angle) * height) + up * (Mathf.Sin(angle) * radius)).normalized;
                        Vector3 normal = Vector3.Slerp(normals[start], round, Mathf.Min(1f, 2f * k / DomeRings));
                        line[k] = Add(position, normal, tangents[start], uvs[start] + reach * ((float)k / DomeRings),
                            Mix(weights[start], middle, 1f - Mathf.Cos(angle)));
                    }
                    meridians[start] = line;
                    return line;
                }

                foreach (OpenEdge edge in ring)
                {
                    int[] a = Meridian(edge.A), b = Meridian(edge.B);
                    for (int k = 0; k < DomeRings - 1; k++)
                    {
                        outTriangles.AddRange(new[] { b[k], a[k], a[k + 1], b[k], a[k + 1], b[k + 1] });
                    }
                    int last = DomeRings - 1;
                    int top = Add(centre + up * height, up, tangents[edge.A], (outUvs[a[last]] + outUvs[b[last]]) * 0.5f, middle);
                    outTriangles.AddRange(new[] { b[last], a[last], top });
                }
            }
        }

        /// <summary>An edge of one face only, as that face goes through it (A then B), and that face's third corner.</summary>
        public readonly struct OpenEdge
        {
            public readonly int A;
            public readonly int B;
            public readonly int Under;

            public OpenEdge(int a, int b, int under)
            {
                A = a;
                B = b;
                Under = under;
            }
        }

        /// <summary>
        /// The holes of a mesh: its edges with a face on one side only, joined into rings. Vertices split by the texture or
        /// the shading count as one.
        /// </summary>
        public static List<List<OpenEdge>> OpenRings(Vector3[] positions, int[] triangles)
        {
            var first = new Dictionary<Vector3Int, int>();
            var welded = new int[positions.Length];
            float extent = 0f;
            foreach (Vector3 p in positions) extent = Mathf.Max(extent, Mathf.Abs(p.x), Mathf.Abs(p.y), Mathf.Abs(p.z));
            for (int i = 0; i < positions.Length; i++)
            {
                Vector3Int cell = Vector3Int.RoundToInt(positions[i] / extent * 20000f);
                if (!first.TryGetValue(cell, out welded[i])) first[cell] = welded[i] = i;
            }

            var sides = new Dictionary<(int, int), int>();
            (int, int) Key(int a, int b) => welded[a] < welded[b] ? (welded[a], welded[b]) : (welded[b], welded[a]);
            for (int t = 0; t < triangles.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    (int, int) key = Key(triangles[t + e], triangles[t + (e + 1) % 3]);
                    sides[key] = sides.TryGetValue(key, out int n) ? n + 1 : 1;
                }

            var rings = new List<List<OpenEdge>>();
            var touched = new List<HashSet<int>>();
            for (int t = 0; t < triangles.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = triangles[t + e], b = triangles[t + (e + 1) % 3];
                    if (welded[a] == welded[b] || sides[Key(a, b)] != 1) continue;
                    var ring = new List<OpenEdge> { new OpenEdge(a, b, triangles[t + (e + 2) % 3]) };
                    var ends = new HashSet<int> { welded[a], welded[b] };
                    // Joins every ring it touches.
                    for (int r = rings.Count - 1; r >= 0; r--)
                    {
                        if (!touched[r].Overlaps(ends)) continue;
                        ring.AddRange(rings[r]);
                        ends.UnionWith(touched[r]);
                        rings.RemoveAt(r);
                        touched.RemoveAt(r);
                    }
                    rings.Add(ring);
                    touched.Add(ends);
                }
            return rings;
        }

        // In the texture, the way from a vertex of the ring straight down the body: its steepest edge.
        private static Vector2 FurUnder(int start, Vector3[] positions, Vector2[] uvs, int[] triangles, HashSet<int> onRing, Vector3 up)
        {
            Vector2 way = Vector2.zero;
            float steepest = 0f;
            for (int t = 0; t < triangles.Length; t += 3)
            {
                if (triangles[t] != start && triangles[t + 1] != start && triangles[t + 2] != start) continue;
                for (int e = 0; e < 3; e++)
                {
                    int other = triangles[t + e];
                    if (onRing.Contains(other)) continue;
                    float drop = Vector3.Dot((positions[start] - positions[other]).normalized, up);
                    if (drop <= steepest) continue;
                    steepest = drop;
                    way = uvs[other] - uvs[start];
                }
            }
            return way;
        }

        private static BoneWeight Blend(BoneWeight[] weights, IEnumerable<int> vertices)
        {
            var sum = new Dictionary<int, float>();
            foreach (int v in vertices) AddTo(sum, weights[v], 1f);
            return Heaviest(sum);
        }

        private static BoneWeight Mix(BoneWeight from, BoneWeight to, float share)
        {
            var sum = new Dictionary<int, float>();
            AddTo(sum, from, 1f - share);
            AddTo(sum, to, share);
            return Heaviest(sum);
        }

        private static void AddTo(Dictionary<int, float> sum, BoneWeight w, float share)
        {
            void One(int bone, float weight)
            {
                if (weight > 0f) sum[bone] = (sum.TryGetValue(bone, out float x) ? x : 0f) + weight * share;
            }
            One(w.boneIndex0, w.weight0);
            One(w.boneIndex1, w.weight1);
            One(w.boneIndex2, w.weight2);
            One(w.boneIndex3, w.weight3);
        }

        // The 4 heaviest bones, normalized, heaviest first (Unity's order).
        private static BoneWeight Heaviest(Dictionary<int, float> sum)
        {
            var top = new List<KeyValuePair<int, float>>(sum);
            top.Sort((a, b) => b.Value.CompareTo(a.Value));
            float total = 0f;
            for (int k = 0; k < top.Count && k < 4; k++) total += top[k].Value;
            var w = new BoneWeight();
            if (top.Count > 0) { w.boneIndex0 = top[0].Key; w.weight0 = top[0].Value / total; }
            if (top.Count > 1) { w.boneIndex1 = top[1].Key; w.weight1 = top[1].Value / total; }
            if (top.Count > 2) { w.boneIndex2 = top[2].Key; w.weight2 = top[2].Value / total; }
            if (top.Count > 3) { w.boneIndex3 = top[3].Key; w.weight3 = top[3].Value / total; }
            return w;
        }
    }
}
