using System.Linq;
using System.Reflection;
using Avatars.Cosmetics;
using Avatars.Cosmetics.EditorTools;
using NUnit.Framework;
using Presentation.Chains;
using UnityEditor;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// Nobody sees inside a cat: the artist's arms are open at the shoulder, the ones Cat_Avatar wears are closed
    /// (CatSkinCloser), and a neck joins its open body to its head (CatNeckBuilder). A new export of the model or of a fur
    /// texture needs « Tools > Cat Cosmetics > Close the skin » again.
    /// </summary>
    [Category("CatCustomization")]
    public class CatSkinClosedTests
    {
        private static GameObject Cat => AssetDatabase.LoadAssetAtPath<GameObject>(CatSkinCloser.CatPrefabPath);

        private static AnimationClip Idle => AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Models/Cat_Animations_v2.fbx")
            .OfType<AnimationClip>().First(c => c.name == "Idle");

        private static Mesh Worn(string part)
        {
            var skinned = Cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == part);
            if (skinned != null) return skinned.sharedMesh;
            return Cat.GetComponentsInChildren<MeshFilter>(true).First(f => f.name == part).sharedMesh;
        }

        [TestCase("Arms")]
        [TestCase("Head")]
        [TestCase("Ears")]
        public void Skin_HasNoHole(string part)
        {
            Mesh mesh = Worn(part);
            Assert.IsEmpty(CatSkinCloser.OpenRings(mesh.vertices, mesh.triangles), $"'{part}' is open: its inside shows");
        }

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
        public void Neck_IsTheOneOfThisModel()
        {
            const string again = "the model changed: run « Tools > Cat Cosmetics > Close the skin »";
            using var anatomy = new CatNeckBuilder.Anatomy();
            Mesh skin = CatNeckBuilder.BuildSkin(anatomy), hair = CatNeckBuilder.BuildHair(anatomy);
            try
            {
                foreach ((Mesh built, string part) in new[] { (skin, CatNeckBuilder.NeckName), (hair, CatNeckBuilder.HairName) })
                {
                    Mesh worn = Worn(part);
                    CollectionAssert.AreEqual(built.triangles, worn.triangles, again);
                    Vector3[] expected = built.vertices, actual = worn.vertices;
                    Assert.AreEqual(expected.Length, actual.Length, again);
                    float off = expected.Zip(actual, (e, w) => (e - w).magnitude).Max();
                    Assert.Less(off, 1e-6f, $"'{part}': {again}");
                }
            }
            finally
            {
                Object.DestroyImmediate(skin);
                Object.DestroyImmediate(hair);
            }
        }

        [Test]
        public void Neck_StartsOnTheBodysOpenEdge_AndHoldsToTheHead()
        {
            SkinnedMeshRenderer body = Skinned("Body"), neck = Skinned(CatNeckBuilder.NeckName);
            CollectionAssert.AreEqual(body.bones, neck.bones.Take(body.bones.Length), "the neck rides the body's bones");
            Assert.AreEqual(CatNeckBuilder.NeckBone, neck.bones.Last().name, "and its own, last");
            Vector3[] skin = neck.sharedMesh.vertices, points = body.sharedMesh.vertices;
            BoneWeight[] weights = neck.sharedMesh.boneWeights, bodyWeights = body.sharedMesh.boneWeights;

            // Every point of the open edge is one of the neck's, moved by the same bones: they never part.
            foreach (CatSkinCloser.OpenEdge edge in CatSkinCloser.OpenRings(points, body.sharedMesh.triangles).Single())
            {
                int nearest = Enumerable.Range(0, skin.Length).OrderBy(v => (skin[v] - points[edge.A]).sqrMagnitude).First();
                Assert.Less((skin[nearest] - points[edge.A]).magnitude, 1e-6f, "a gap between the body and the neck");
                Assert.AreEqual(bodyWeights[edge.A].boneIndex0, weights[nearest].boneIndex0);
                Assert.AreEqual(bodyWeights[edge.A].weight0, weights[nearest].weight0, 0.01f);
            }
            int head = System.Array.FindIndex(neck.bones, b => b.name == "Head");
            int held = weights.Count(w => w.boneIndex0 == head && w.weight0 > 0.999f);
            Assert.GreaterOrEqual(held, 17, "the top of the neck follows the head");
        }

        [Test]
        public void NeckBone_TurnsHalfAsMuchAsTheHead()
        {
            GameObject cat = Object.Instantiate(Cat);
            try
            {
                Transform neck = cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == CatNeckBuilder.NeckName).bones.Last();
                Transform head = neck.parent.Find("Head");
                var bend = cat.GetComponent<CatNeckBend>();
                Idle.SampleAnimation(cat, 0f); // the waiting cat: the neck is straight
                bend.Follow();
                Quaternion before = neck.rotation;
                head.rotation = Quaternion.Euler(-80f, 0f, 0f) * head.rotation;
                bend.Follow();
                Assert.AreEqual(0f, Quaternion.Angle(Quaternion.Euler(-40f, 0f, 0f) * before, neck.rotation), 0.1f);
                Assert.Less(Vector3.Distance(head.position, neck.position), 1e-4f, "it turns where the head turns");
            }
            finally
            {
                Object.DestroyImmediate(cat);
            }
        }

        [Test]
        public void Neck_IsHiddenInTheHead_WhenTheCatWaits()
        {
            GameObject cat = Object.Instantiate(Cat);
            var baked = new Mesh();
            try
            {
                Idle.SampleAnimation(cat, 0f);
                cat.GetComponent<CatNeckBend>().Follow();
                SkinnedMeshRenderer neck = cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == CatNeckBuilder.NeckName);
                neck.BakeMesh(baked, true);
                MeshFilter head = cat.GetComponentsInChildren<MeshFilter>(true).First(f => f.name == "Head");
                Vector3[] skull = head.sharedMesh.vertices.Select(head.transform.TransformPoint).ToArray();
                int[] faces = head.sharedMesh.triangles;
                foreach (Vector3 vertex in baked.vertices)
                {
                    Vector3 at = neck.transform.TransformPoint(vertex);
                    Assert.IsTrue(Inside(at, skull, faces), $"the neck comes out of the head at {at:F3}");
                }
            }
            finally
            {
                Object.DestroyImmediate(cat);
                Object.DestroyImmediate(baked);
            }
        }

        [Test]
        public void EveryFur_IsPaintedOnTheNeck_InTheColoursItTouches()
        {
            // Each fur texture has the neck in its unused corner: a texture exported again without it leaves a flat colour.
            using var anatomy = new CatNeckBuilder.Anatomy();
            foreach (string path in CatNeckBuilder.FurTextures)
            {
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                var again = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    byte[] file = System.IO.File.ReadAllBytes(path);
                    texture.LoadImage(file);
                    again.LoadImage(file);
                    CatNeckBuilder.Paint(again, anatomy);
                    Color32[] has = texture.GetPixels32(), wants = again.GetPixels32();
                    int wrong = 0;
                    for (int i = 0; i < has.Length; i++)
                        if (Mathf.Abs(has[i].r - wants[i].r) + Mathf.Abs(has[i].g - wants[i].g) + Mathf.Abs(has[i].b - wants[i].b) > 6) wrong++;
                    Assert.AreEqual(0, wrong, $"{path}: run « Tools > Cat Cosmetics > Close the skin »");
                }
                finally
                {
                    Object.DestroyImmediate(texture);
                    Object.DestroyImmediate(again);
                }
            }
        }

        private static SkinnedMeshRenderer Skinned(string part) =>
            Cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == part);

        [Test]
        public void Chains_LieOnTheBody_AsIfTheNeckWasNotThere()
        {
            // They wrap the body up to its top: a neck counted as body, hidden in the head, sends the spiral up there.
            Vector3[] without = Chains(false), with = Chains(true);
            Assert.IsNotEmpty(without);
            CollectionAssert.AreEqual(without, with);
        }

        private static Vector3[] Chains(bool neck)
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Avatars/PlayerAvatar.prefab"));
            try
            {
                foreach (SkinnedMeshRenderer r in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (r.name == CatNeckBuilder.NeckName || r.name == CatNeckBuilder.HairName) r.gameObject.SetActive(neck);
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
