using System.Linq;
using System.Reflection;
using Avatars.Cosmetics.EditorTools;
using NUnit.Framework;
using Presentation.Chains;
using UnityEditor;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// Nobody sees inside a cat: the artist's body is open at the neck and its arms at the shoulder, the ones Cat_Avatar
    /// wears are closed (CatSkinCloser). A new export of the model needs « Tools > Cat Cosmetics > Close the skin » again.
    /// </summary>
    [Category("CatCustomization")]
    public class CatSkinClosedTests
    {
        private static GameObject Cat => AssetDatabase.LoadAssetAtPath<GameObject>(CatSkinCloser.CatPrefabPath);

        private static Mesh Worn(string part)
        {
            var skinned = Cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == part);
            if (skinned != null) return skinned.sharedMesh;
            return Cat.GetComponentsInChildren<MeshFilter>(true).First(f => f.name == part).sharedMesh;
        }

        [TestCase("Body")]
        [TestCase("Arms")]
        [TestCase("Head")]
        [TestCase("Ears")]
        public void Skin_HasNoHole(string part)
        {
            Mesh mesh = Worn(part);
            Assert.IsEmpty(CatSkinCloser.OpenRings(mesh.vertices, mesh.triangles), $"'{part}' is open: its inside shows");
        }

        [TestCase("Body", 1)]
        [TestCase("Arms", 2)]
        public void ClosedPart_IsTheArtistsMesh_PlusItsDomes(string part, int holes)
        {
            Mesh source = CatSkinCloser.Source(part);
            Assert.AreEqual(holes, CatSkinCloser.OpenRings(source.vertices, source.triangles).Count, "holes in the artist's mesh");

            Mesh worn = Worn(part), expected = CatSkinCloser.Close(source);
            try
            {
                const string again = "the model changed: run « Tools > Cat Cosmetics > Close the skin »";
                int own = source.vertexCount;
                CollectionAssert.AreEqual(source.vertices, worn.vertices.Take(own), again);
                CollectionAssert.AreEqual(source.uv, worn.uv.Take(own), again);
                CollectionAssert.AreEqual(source.boneWeights, worn.boneWeights.Take(own), again);
                CollectionAssert.AreEqual(source.bindposes, worn.bindposes, again);
                Assert.AreEqual(expected.vertexCount, worn.vertexCount, again);
                CollectionAssert.AreEqual(expected.triangles, worn.triangles, again);
            }
            finally
            {
                Object.DestroyImmediate(expected);
            }
        }

        [Test]
        public void NeckDome_StaysInsideTheHead_AtRest()
        {
            SkinnedMeshRenderer body = Cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Body");
            MeshFilter head = Cat.GetComponentsInChildren<MeshFilter>(true).First(f => f.name == "Head");
            Vector3[] skull = head.sharedMesh.vertices.Select(head.transform.TransformPoint).ToArray();
            int[] faces = head.sharedMesh.triangles;

            foreach (Vector3 vertex in body.sharedMesh.vertices.Skip(CatSkinCloser.Source("Body").vertexCount))
            {
                Vector3 at = body.transform.TransformPoint(vertex);
                Assert.IsTrue(Inside(at, skull, faces), $"the neck comes out of the head at {at}");
            }
        }

        [Test]
        public void Chains_LieOnTheBody_AsIfTheNeckWasNotThere()
        {
            // They wrap the body up to its top: the neck, hidden in the head, sent the spiral up there.
            Vector3[] open = Chains(true), closed = Chains(false);
            Assert.IsNotEmpty(open);
            Assert.AreEqual(open.Max(v => v.y), closed.Max(v => v.y), 0.1f, "top of the chains");
            Assert.AreEqual(open.Min(v => v.y), closed.Min(v => v.y), 0.1f, "bottom of the chains");
        }

        private static Vector3[] Chains(bool artistsOpenSkin)
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Avatars/PlayerAvatar.prefab"));
            try
            {
                if (artistsOpenSkin)
                    foreach (SkinnedMeshRenderer r in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        if (CatSkinCloser.OpenParts.Contains(r.name)) r.sharedMesh = CatSkinCloser.Source(r.name);
                const BindingFlags own = BindingFlags.Instance | BindingFlags.NonPublic;
                var chains = avatar.GetComponentInChildren<CatChains>(true);
                typeof(CatChains).GetMethod("Awake", own).Invoke(chains, null); // edit mode: no Awake
                chains.ShowFull();
                Transform drawn = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Chains").transform;
                return ((Mesh)typeof(CatChains).GetField("_mesh", own).GetValue(chains)).vertices.Select(drawn.TransformPoint).ToArray();
            }
            finally
            {
                Object.DestroyImmediate(avatar);
            }
        }

        // Straight up from a point inside a closed mesh, an odd number of faces is crossed.
        private static bool Inside(Vector3 at, Vector3[] vertices, int[] faces)
        {
            var from = new Vector2(at.x + 1.3e-4f, at.z + 0.7e-4f); // off the mesh's own symmetry lines
            bool inside = false;
            for (int t = 0; t < faces.Length; t += 3)
            {
                Vector3 a = vertices[faces[t]], b = vertices[faces[t + 1]], c = vertices[faces[t + 2]];
                Vector2 ab = new Vector2(b.x - a.x, b.z - a.z), ac = new Vector2(c.x - a.x, c.z - a.z), ap = from - new Vector2(a.x, a.z);
                float area = ab.x * ac.y - ab.y * ac.x;
                if (Mathf.Abs(area) < 1e-12f) continue;
                float v = (ap.x * ac.y - ap.y * ac.x) / area, w = (ab.x * ap.y - ab.y * ap.x) / area;
                if (v < 0f || w < 0f || v + w > 1f) continue;
                if (a.y + v * (b.y - a.y) + w * (c.y - a.y) > at.y) inside = !inside;
            }
            return inside;
        }
    }
}
