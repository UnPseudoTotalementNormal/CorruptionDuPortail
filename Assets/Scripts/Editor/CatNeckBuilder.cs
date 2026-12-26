using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Avatars.Cosmetics.EditorTools
{
    /// <summary>
    /// Builds the cat's neck. The artist's body is a tube open at the top, hidden by the head at rest: as soon as the cat
    /// looks up or down the head tips and everyone saw inside the body. The neck is a skin of its own between the
    /// two: its lower edge is the body's open ring (same points, same bones), its upper edge is held by the head, just
    /// under its surface, and a neck bone turns half way in between (<see cref="CatNeckBend"/>). At rest it is folded inside
    /// the head; when the head tips it stretches like a real one.
    /// Its fur is painted from the artist's textures, in a corner of them nothing uses (<see cref="Paint"/>): the body's fur
    /// at the bottom, the head's at the top, mixed by brush strokes; and it has the same hair as the rest of the cat.
    /// The model file stays as the artist exports it: after a new export of the model or of a fur texture, run the menu again.
    /// </summary>
    public static class CatNeckBuilder
    {
        public const string NeckName = "Head Neck";
        public const string HairName = "Head Neck Fur";
        public const string NeckMeshPath = "Assets/Art/Models/Cat_Neck.asset";
        public const string HairMeshPath = "Assets/Art/Models/Cat_Neck_Fur.asset";
        private const string PlayerAvatarPrefabPath = "Assets/Prefabs/Avatars/PlayerAvatar.prefab";
        private const string HeadBone = "Head";
        public const string NeckBone = "Neck";

        // Where the skin is held by the head: an oval under it. Longer than the neck, so that the throat and the nape leave the
        // head at a slant; hardly wider than the body, or its sides come out of it when the head tips.
        private const float HoldLength = 0.55f;
        private const float HoldWidth = 0.46f;
        private const float HoldCentreZ = -0.1f;
        // Under the surface of the head, not to flicker with it; deep in it on the sides, where the shoulders are higher than
        // the head's underside (a slit showed between the two).
        private const float HoldDepth = 0.02f;
        private const float SideDepth = 0.4f;
        // How far around the throat and the nape stay on the head's surface before they go into it (higher = wider).
        private const float ThroatWidth = 5f;
        private const float NapeWidth = 2f;
        private const int Rows = 8;
        // Lines of the skin for each edge of the ring: the artist's body has 16 sides, the arch under the chin is rounder.
        private const int Between = 3;
        // The skin is drawn in the pose each part of it is seen in: the throat with the head tipped back this much, the nape
        // with the head forward, the sides a little less (the head hardly leans on a shoulder).
        private const float DrawnTip = 60f;
        private const float SideTip = 0.8f;
        // How long the skin goes on along the body, then along the head, before it turns (share of its length).
        private const float AlongBody = 1.1f;
        private const float AlongHead = 0.7f;

        // The corner of the fur textures the neck is painted in (no part of the cat reads it), and its bleed around.
        public static readonly Rect Patch = new(0.525f, 0.885f, 0.262f, 0.075f);
        private const float Bleed = 0.006f;
        // Fur seen over the height of the neck, in units of the cat: the body's down from the ring, the head's in from the
        // hold. Less of the body's: the dark edge painted at its top spreads on the neck, not a thin line around it.
        private const float BodyFur = 0.2f;
        private const float HeadFur = 0.45f;

        private const int Hairs = 420;
        private const int FloorRows = 5;
        private const float FloorHeight = 0.06f;

        // The fur textures of the cat (CatCosmeticsAssetBuilder). Their glow masks are black in that corner: no glow on the neck.
        public static readonly string[] FurTextures =
        {
            "Assets/Art/Textures/Cat/Cat_Body_Detail.png",
            "Assets/Art/Textures/Cat/Cosmetics/Cat_Fiery_Body.png",
            "Assets/Art/Textures/Cat/Cosmetics/Cat_Galactic_Body.png",
            "Assets/Art/Textures/Cat/Cosmetics/Cat_Mage_Body.png",
        };

        /// <summary>Paints the textures, builds the meshes and puts them on the cat (menu « Close the skin »).</summary>
        public static void Apply()
        {
            GameObject cat = PrefabUtility.LoadPrefabContents(CatSkinCloser.CatPrefabPath);
            try
            {
                SkinnedMeshRenderer body = cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Body");
                body.sharedMesh = CatSkinCloser.Source("Body");
                Transform neck = GrowNeckBone(cat, body);
                PrefabUtility.SaveAsPrefabAsset(cat, CatSkinCloser.CatPrefabPath);

                Mesh skin, hair;
                using (var anatomy = new Anatomy())
                {
                    foreach (string path in FurTextures)
                    {
                        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        texture.LoadImage(File.ReadAllBytes(path));
                        Paint(texture, anatomy);
                        File.WriteAllBytes(path, texture.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(texture);
                        AssetDatabase.ImportAsset(path);
                    }
                    skin = BuildSkin(anatomy);
                    hair = BuildHair(anatomy);
                }
                Wear(cat, body, NeckName, CatSkinCloser.Save(skin, NeckMeshPath), "Body", neck);
                Wear(cat, body, HairName, CatSkinCloser.Save(hair, HairMeshPath), "Body Fur", neck);
                PrefabUtility.SaveAsPrefabAsset(cat, CatSkinCloser.CatPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(cat);
            }
            LightLikeTheBody();
        }

        // In game the cat takes the day's lamp too: PlayerAvatar puts each part of its cat on that light's layer.
        private static void LightLikeTheBody()
        {
            GameObject avatar = PrefabUtility.LoadPrefabContents(PlayerAvatarPrefabPath);
            try
            {
                SkinnedMeshRenderer[] parts = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                uint layers = parts.First(r => r.name == "Body").renderingLayerMask;
                foreach (SkinnedMeshRenderer part in parts)
                    if (part.name == NeckName || part.name == HairName) part.renderingLayerMask = layers;
                PrefabUtility.SaveAsPrefabAsset(avatar, PlayerAvatarPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(avatar);
            }
        }

        // The bone next to the head's, where it turns.
        private static Transform GrowNeckBone(GameObject cat, SkinnedMeshRenderer body)
        {
            Transform head = body.bones.First(b => b != null && b.name == HeadBone), neck = head.parent.Find(NeckBone);
            if (neck == null)
            {
                neck = new GameObject(NeckBone).transform;
                neck.SetParent(head.parent, false);
            }
            neck.SetPositionAndRotation(head.position, cat.transform.rotation);
            neck.localScale = Vector3.one;
            if (!cat.TryGetComponent(out CatNeckBend bend)) bend = cat.AddComponent<CatNeckBend>();
            var fields = new SerializedObject(bend);
            fields.FindProperty("_head").objectReferenceValue = head;
            fields.FindProperty("_neck").objectReferenceValue = neck;
            fields.FindProperty("_headAtRest").quaternionValue = HeadWaiting();
            fields.FindProperty("_neckAtRest").quaternionValue = neck.localRotation;
            fields.ApplyModifiedPropertiesWithoutUndo();
            return neck;
        }

        // The head's turn when the cat just waits (its Idle), not the prefab's odd pose.
        private static Quaternion HeadWaiting()
        {
            GameObject cat = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CatSkinCloser.CatPrefabPath));
            try
            {
                Idle.SampleAnimation(cat, 0f);
                return cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Body")
                    .bones.First(b => b != null && b.name == HeadBone).localRotation;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cat);
            }
        }

        private static AnimationClip Idle => AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Models/Cat_Animations_v2.fbx")
            .OfType<AnimationClip>().First(c => c.name == "Idle");

        // The part next to the body, drawn like the artist's part of the same kind.
        private static void Wear(GameObject cat, SkinnedMeshRenderer skin, string name, Mesh mesh, string like, Transform neck)
        {
            Transform body = skin.transform, part = body.parent.Find(name);
            if (part == null)
            {
                part = new GameObject(name).transform;
                part.SetParent(body.parent, false);
            }
            part.gameObject.layer = body.gameObject.layer;
            part.SetLocalPositionAndRotation(body.localPosition, body.localRotation);
            part.localScale = body.localScale;
            SkinnedMeshRenderer model = cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == like);
            if (!part.TryGetComponent(out SkinnedMeshRenderer worn)) worn = part.gameObject.AddComponent<SkinnedMeshRenderer>();
            worn.sharedMesh = mesh;
            worn.bones = skin.bones.Append(neck).ToArray(); // the neck's: the last one (Draft)
            worn.rootBone = skin.rootBone;
            worn.localBounds = skin.localBounds;
            worn.sharedMaterial = model.sharedMaterial;
            worn.shadowCastingMode = model.shadowCastingMode;
            worn.receiveShadows = model.receiveShadows;
            worn.renderingLayerMask = model.renderingLayerMask;
        }

        // ------------------------------------------------------------------------------------------ shape

        /// <summary>
        /// A cat of the game, waiting (the first frame of its Idle), in its own space (y up, face towards +z): what the neck is
        /// measured and drawn on. Not in the pose the model is bound in, arms out: with its arms down, the shoulders lift the
        /// edge of the body by a third of the neck.
        /// </summary>
        public sealed class Anatomy : IDisposable
        {
            public readonly Vector3[] BodyPoints; // as bound: where its fur is read (Paint)
            public readonly Vector2[] BodyUv, HeadUv;
            public readonly int[] BodyFaces, HeadFaces;
            public readonly Vector3 BoundCentre;  // of the ring, as bound
            public readonly int[] Ring;           // vertices of the body's open edge, in order around it
            public readonly float[] Turn;         // their angle around the neck, as bound
            public readonly BoneWeight[] BodyWeights;
            public readonly Matrix4x4[] Bindposes; // the body's, then the neck bone's
            public readonly int HeadIndex, NeckIndex;

            public readonly Vector3 Pivot;        // the head turns around it
            public readonly Vector3[] HeadPoints, HeadNormals;
            public readonly Vector3[] Edge, EdgeNormals; // the ring
            public readonly Vector3 EdgeCentre;

            // Where each pixel of the painted corner comes from, by texture size.
            public readonly Dictionary<int, (Vector2 Low, Vector2 High, float Mix)[]> Sources = new();

            private readonly GameObject _cat;
            private readonly Transform _head;
            private readonly Transform[] _bones;
            private readonly CatNeckBend _bend;
            private readonly Quaternion _straight;

            public Anatomy()
            {
                _cat = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CatSkinCloser.CatPrefabPath));
                _cat.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                SkinnedMeshRenderer body = _cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Body");
                MeshFilter head = _cat.GetComponentsInChildren<MeshFilter>(true).First(f => f.name == "Head");
                _head = body.bones.First(b => b != null && b.name == HeadBone);
                _bend = _cat.GetComponent<CatNeckBend>();
                Transform neck = _head.parent.Find(NeckBone);
                _bones = body.bones.Append(neck).ToArray();
                HeadIndex = Array.IndexOf(_bones, _head);
                NeckIndex = _bones.Length - 1;

                Mesh bound = CatSkinCloser.Source("Body");
                Matrix4x4 toCat = body.transform.localToWorldMatrix;
                BodyPoints = bound.vertices.Select(toCat.MultiplyPoint3x4).ToArray();
                BodyUv = bound.uv;
                BodyWeights = bound.boneWeights;
                Bindposes = bound.bindposes.Append(neck.worldToLocalMatrix * toCat).ToArray();

                int[] faces = bound.triangles;
                var once = new List<int>();
                foreach (CatSkinCloser.OpenEdge edge in CatSkinCloser.OpenRings(BodyPoints, faces).Single())
                    foreach (int v in new[] { edge.A, edge.B })
                        if (!once.Any(o => (BodyPoints[o] - BodyPoints[v]).sqrMagnitude < 1e-8f)) once.Add(v);
                Vector3 centre = Middle(once.Select(v => BodyPoints[v]));
                BoundCentre = centre;
                float TurnOf(int v) => Mathf.Repeat(Mathf.Atan2(BodyPoints[v].x - centre.x, BodyPoints[v].z - centre.z), 2f * Mathf.PI);
                Ring = once.OrderBy(TurnOf).ToArray();
                Turn = Ring.Select(TurnOf).ToArray();
                BodyFaces = Near(faces, BodyPoints, p => p.y > centre.y - BodyFur);

                Idle.SampleAnimation(_cat, 0f);
                _straight = _head.rotation;
                Pivot = _head.position;
                Matrix4x4[] pose = Pose(Quaternion.identity);
                Vector3[] points = bound.vertices, normals = bound.normals;
                Edge = Ring.Select(v => Blend(pose, BodyWeights[v]).MultiplyPoint3x4(points[v])).ToArray();
                EdgeNormals = Ring.Select(v => Blend(pose, BodyWeights[v]).MultiplyVector(normals[v]).normalized).ToArray();
                EdgeCentre = Middle(Edge);

                Matrix4x4 headToCat = head.transform.localToWorldMatrix;
                HeadPoints = head.sharedMesh.vertices.Select(headToCat.MultiplyPoint3x4).ToArray();
                HeadNormals = head.sharedMesh.normals.Select(n => headToCat.MultiplyVector(n).normalized).ToArray();
                HeadUv = head.sharedMesh.uv;
                HeadFaces = Near(head.sharedMesh.triangles, HeadPoints, p => p.y < Pivot.y + 0.4f);
            }

            /// <summary>Where the head holds the skin, at an angle around it.</summary>
            public void HoldAt(float turn, out Vector3 hold, out Vector3 holdNormal)
            {
                Vector3 at = HoldPoint(turn, 0f);
                if (!Under(this, at.x, at.z, out Vector3 point, out Vector3 normal, out _)) throw new InvalidOperationException("No head above the neck.");
                // On the sides it goes straight up into the head: the shoulders are higher there than the head's underside.
                var outwards = new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn));
                float side = Mathf.Pow(Mathf.Abs(Mathf.Sin(turn)), outwards.z > 0f ? ThroatWidth : NapeWidth);
                hold = point - normal * HoldDepth + Vector3.up * (SideDepth * side);
                holdNormal = Vector3.Slerp(normal, outwards, side).normalized;
            }

            public void Dispose() => UnityEngine.Object.DestroyImmediate(_cat);

            /// <summary>What each bone does to the bound mesh, the head tipped by <paramref name="tip"/> and the neck following.</summary>
            public Matrix4x4[] Pose(Quaternion tip)
            {
                _head.rotation = tip * _straight;
                _bend.Follow();
                var pose = new Matrix4x4[_bones.Length];
                for (int b = 0; b < pose.Length; b++)
                    pose[b] = _bones[b] != null ? _bones[b].localToWorldMatrix * Bindposes[b] : Matrix4x4.identity;
                return pose;
            }

            private static Vector3 Middle(IEnumerable<Vector3> points)
            {
                Vector3[] all = points.ToArray();
                return all.Aggregate(Vector3.zero, (sum, p) => sum + p) / all.Length;
            }

            // The faces with a corner there: the only ones the neck looks at.
            private static int[] Near(int[] faces, Vector3[] points, Func<Vector3, bool> there)
            {
                var near = new List<int>();
                for (int t = 0; t < faces.Length; t += 3)
                    if (there(points[faces[t]]) || there(points[faces[t + 1]]) || there(points[faces[t + 2]]))
                        near.AddRange(new[] { faces[t], faces[t + 1], faces[t + 2] });
                return near.ToArray();
            }
        }

        // What the bones of a vertex do to it, together.
        private static Matrix4x4 Blend(Matrix4x4[] pose, BoneWeight w)
        {
            var blend = Matrix4x4.zero;
            void One(int bone, float weight)
            {
                if (weight <= 0f) return;
                for (int c = 0; c < 16; c++) blend[c] += pose[bone][c] * weight;
            }
            One(w.boneIndex0, w.weight0);
            One(w.boneIndex1, w.weight1);
            One(w.boneIndex2, w.weight2);
            One(w.boneIndex3, w.weight3);
            return blend;
        }

        private static Vector3 HoldPoint(float turn, float inwards)
        {
            float kept = Mathf.Max(0.05f, 1f - inwards / HoldLength);
            return new Vector3(Mathf.Sin(turn) * HoldWidth * kept, 0f, HoldCentreZ + Mathf.Cos(turn) * HoldLength * kept);
        }

        // A line of the skin, from the ring (between two of its vertices) up to the head: a curve that leaves along the body and reaches the
        // head along its surface, with the head tipped so that this side shows (back for the throat, forward for the nape).
        private sealed class Line
        {
            public Matrix4x4[] Pose;
            public float Turn;
            public BoneWeight Edge; // the bones of the body's edge there
            public Vector3 From, To, FromNormal, ToNormal, Leave, Reach, Across;

            /// <param name="along">Along the ring: 2.5 is half way between its vertices 2 and 3.</param>
            public Line(Anatomy a, float along)
            {
                int i = Mathf.FloorToInt(along) % a.Ring.Length, j = (i + 1) % a.Ring.Length;
                float f = along - Mathf.Floor(along);
                Turn = Mathf.Lerp(a.Turn[i], j == 0 ? a.Turn[0] + 2f * Mathf.PI : a.Turn[j], f) + (along >= a.Ring.Length ? 2f * Mathf.PI : 0f);
                Vector3 outwards = new Vector3(Mathf.Sin(Turn), 0f, Mathf.Cos(Turn));
                Across = Vector3.Cross(Vector3.up, outwards);
                Quaternion tip = Quaternion.AngleAxis(-DrawnTip * Mathf.Lerp(SideTip, 1f, Mathf.Abs(Mathf.Cos(Turn))), Across);
                Pose = a.Pose(tip);
                From = Vector3.Lerp(a.Edge[i], a.Edge[j], f);
                FromNormal = Vector3.Slerp(a.EdgeNormals[i], a.EdgeNormals[j], f).normalized;
                var share = new Dictionary<int, float>();
                AddTo(share, a.BodyWeights[a.Ring[i]], 1f - f);
                AddTo(share, a.BodyWeights[a.Ring[j]], f);
                Edge = CatSkinCloser.Heaviest(share);
                a.HoldAt(Turn, out Vector3 hold, out Vector3 holdNormal);
                To = a.Pivot + tip * (hold - a.Pivot);
                ToNormal = tip * holdNormal;
                float length = Vector3.Distance(From, To);
                Leave = Up(Vector3.Cross(FromNormal, Across)) * (length * AlongBody);
                Reach = Up(Vector3.Cross(ToNormal, Across)) * (length * AlongHead);
            }

            private static Vector3 Up(Vector3 way) => way.y < 0f ? -way.normalized : way.normalized;

            public void At(float up, out Vector3 point, out Vector3 normal)
            {
                float u = up, u2 = u * u, u3 = u2 * u;
                point = From * (2f * u3 - 3f * u2 + 1f) + Leave * (u3 - 2f * u2 + u) + To * (3f * u2 - 2f * u3) + Reach * (u3 - u2);
                Vector3 way = From * (6f * u2 - 6f * u) + Leave * (3f * u2 - 4f * u + 1f) + To * (6f * u - 6f * u2) + Reach * (3f * u2 - 2f * u);
                normal = Vector3.Cross(Across, way).normalized;
                if (Vector3.Dot(normal, FromNormal + ToNormal) < 0f) normal = -normal;
                normal = Vector3.Slerp(FromNormal, Vector3.Slerp(normal, ToNormal, Mathf.InverseLerp(0.6f, 1f, up)), Mathf.InverseLerp(0f, 0.4f, up)).normalized;
            }
        }

        // How the skin passes from the body to the head, by the neck.
        private static void Shares(float up, out float body, out float neck, out float head)
        {
            body = (1f - up) * (1f - up);
            neck = 2f * up * (1f - up);
            head = up * up;
        }

        // The bones of a point of the skin: the body's edge under it, the neck's and the head's, by its height.
        private static BoneWeight SkinWeight(Anatomy a, Line line, float up)
        {
            Shares(up, out float body, out float neck, out float head);
            var share = new Dictionary<int, float>();
            AddTo(share, line.Edge, body);
            if (neck > 0f) share[a.NeckIndex] = neck;
            if (head > 0f) share[a.HeadIndex] = (share.TryGetValue(a.HeadIndex, out float x) ? x : 0f) + head;
            return CatSkinCloser.Heaviest(share);
        }

        // The bones of a vertex of the ring, given to those of the whole ring for a share.
        private static BoneWeight FloorWeight(Anatomy a, int i, float shared)
        {
            var share = new Dictionary<int, float>();
            AddTo(share, a.BodyWeights[a.Ring[i]], 1f - shared);
            foreach (int v in a.Ring) AddTo(share, a.BodyWeights[v], shared / a.Ring.Length);
            return CatSkinCloser.Heaviest(share);
        }

        private static void AddTo(Dictionary<int, float> share, BoneWeight w, float part)
        {
            void One(int bone, float weight)
            {
                if (weight * part > 0f) share[bone] = (share.TryGetValue(bone, out float x) ? x : 0f) + weight * part;
            }
            One(w.boneIndex0, w.weight0);
            One(w.boneIndex1, w.weight1);
            One(w.boneIndex2, w.weight2);
            One(w.boneIndex3, w.weight3);
        }

        /// <summary>
        /// The skin of the neck, bound to the body's bones and the neck's. Both its sides are drawn: where it folds between the
        /// head and the body, its back is fur too.
        /// </summary>
        public static Mesh BuildSkin(Anatomy a)
        {
            int around = a.Ring.Length * Between, columns = around + 1;
            var draft = new Draft(a);
            Line[] lines = Enumerable.Range(0, columns).Select(c => new Line(a, (float)c / Between)).ToArray();
            for (int side = 1; side >= -1; side -= 2)
                for (int k = 0; k <= Rows; k++)
                foreach (Line line in lines)
                {
                    float up = (float)k / Rows;
                    line.At(up, out Vector3 point, out Vector3 normal);
                    draft.Add(line.Pose, point, normal * side, PatchUv(line.Turn, up), SkinWeight(a, line, up));
                }
            for (int k = 0; k < Rows; k++)
                for (int c = 0; c < around; c++)
                {
                    int v = k * columns + c;
                    draft.Face(v, v + 1, v + columns + 1);
                    draft.Face(v, v + columns + 1, v + columns);
                    v += (Rows + 1) * columns;
                    draft.Face(v, v + columns + 1, v + 1);
                    draft.Face(v, v + columns, v + columns + 1);
                }
            AddFloor(draft, a);
            return draft.ToMesh("Cat_Neck");
        }

        // The angle of a column, the last one a turn after the first.
        private static float TurnOf(Anatomy a, int column) =>
            column < a.Turn.Length ? a.Turn[column] : a.Turn[0] + 2f * Mathf.PI;

        // Under the skin, a low dome on the body's edge, in the same fur: where the skin sinks (the head turned and tipped as
        // far as it goes, seen from the other side), shoulders show and never the inside of the body.
        private static void AddFloor(Draft draft, Anatomy a)
        {
            int around = a.Ring.Length, columns = around + 1, first = draft.Count;
            float radius = a.Edge.Average(p => Vector3.Distance(p, a.EdgeCentre));
            Matrix4x4[] pose = a.Pose(Quaternion.identity);
            for (int k = 0; k <= FloorRows; k++)
                for (int c = 0; c < columns; c++)
                {
                    int i = c % around;
                    float angle = k * Mathf.PI * 0.5f / FloorRows;
                    Vector3 spoke = a.Edge[i] - a.EdgeCentre;
                    Vector3 point = a.EdgeCentre + spoke * Mathf.Cos(angle) + Vector3.up * (FloorHeight * Mathf.Sin(angle));
                    Vector3 round = spoke.normalized * (Mathf.Cos(angle) * FloorHeight) + Vector3.up * (Mathf.Sin(angle) * radius);
                    Vector3 normal = Vector3.Slerp(a.EdgeNormals[i], round.normalized, 2f * k / FloorRows);
                    draft.Add(pose, point, normal, PatchUv(TurnOf(a, c), 0.15f * k / FloorRows), FloorWeight(a, i, 1f - Mathf.Cos(angle)));
                }
            for (int k = 0; k < FloorRows; k++)
                for (int c = 0; c < around; c++)
                {
                    int v = first + k * columns + c;
                    draft.Face(v, v + 1, v + columns + 1);
                    if (k < FloorRows - 1) draft.Face(v, v + columns + 1, v + columns);
                }
        }

        /// <summary>Its hair: small standing blades like the artist's (Body Fur), of the colour they stand on.</summary>
        public static Mesh BuildHair(Anatomy a)
        {
            var draft = new Draft(a);
            var random = new System.Random(20261226);
            float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);
            for (int h = 0; h < Hairs; h++)
            {
                var line = new Line(a, Next(0f, a.Ring.Length));
                float up = Next(0f, 1f);
                BoneWeight weight = SkinWeight(a, line, up);
                line.At(up, out Vector3 drawn, out Vector3 way);
                Vector3 root = draft.Bound(line.Pose, weight, drawn), normal = draft.BoundWay(line.Pose, weight, way);
                Vector2 uv = PatchUv(line.Turn, up);
                Vector3 side = Vector3.ProjectOnPlane(new Vector3(Next(-1f, 1f), Next(-1f, 1f), Next(-1f, 1f)), normal).normalized;
                float unit = draft.Unit, width = Next(0.022f, 0.034f) * unit, length = Next(0.024f, 0.04f) * unit, point = 0.0025f * unit;
                Vector3 tip = root + normal * length + side * (width * Next(-0.6f, 0.6f)), foot = root - normal * (0.006f * unit);
                int v0 = draft.AddBound(foot - side * (width * 0.5f), normal, uv, weight);
                int v1 = draft.AddBound(tip - side * point, normal, uv, weight);
                int v2 = draft.AddBound(tip + side * point, normal, uv, weight);
                int v3 = draft.AddBound(foot + side * (width * 0.5f), normal, uv, weight);
                draft.Face(v0, v1, v2);
                draft.Face(v0, v2, v3);
            }
            return draft.ToMesh("Cat_Neck_Fur");
        }

        private static Vector2 PatchUv(float turn, float up) =>
            new(Patch.x + Patch.width * turn / (2f * Mathf.PI), Patch.y + Patch.height * up);

        // A mesh being built: drawn in a pose of the cat, kept as bound.
        private sealed class Draft
        {
            private readonly Matrix4x4[] _bindposes;
            private readonly List<Vector3> _points = new(), _normals = new();
            private readonly List<Vector2> _uv = new();
            private readonly List<BoneWeight> _weights = new();
            private readonly List<int> _faces = new();

            public Draft(Anatomy a)
            {
                _bindposes = a.Bindposes;
                // A length of the cat's space in the mesh's own.
                Unit = 1f / a.Pose(Quaternion.identity)[a.HeadIndex].lossyScale.x;
            }

            public float Unit { get; }
            public int Count => _points.Count;

            public Vector3 Bound(Matrix4x4[] pose, BoneWeight weight, Vector3 drawn) =>
                Blend(pose, weight).inverse.MultiplyPoint3x4(drawn);

            public Vector3 BoundWay(Matrix4x4[] pose, BoneWeight weight, Vector3 drawn) =>
                Blend(pose, weight).inverse.MultiplyVector(drawn).normalized;

            public int Add(Matrix4x4[] pose, Vector3 drawn, Vector3 normal, Vector2 uv, BoneWeight weight) =>
                AddBound(Bound(pose, weight, drawn), BoundWay(pose, weight, normal), uv, weight);

            public int AddBound(Vector3 point, Vector3 normal, Vector2 uv, BoneWeight weight)
            {
                _points.Add(point);
                _normals.Add(normal);
                _uv.Add(uv);
                _weights.Add(weight);
                return _points.Count - 1;
            }

            public void Face(int a, int b, int c)
            {
                _faces.Add(a);
                _faces.Add(b);
                _faces.Add(c);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_points);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uv);
                mesh.SetTriangles(_faces, 0);
                mesh.boneWeights = _weights.ToArray();
                mesh.bindposes = _bindposes;
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // ------------------------------------------------------------------------------------------ fur

        /// <summary>
        /// Paints the neck in its corner of a fur texture (or of one of its masks, same layout), from the rest of that
        /// texture: only the corner changes, so painting twice gives the same picture.
        /// </summary>
        public static void Paint(Texture2D texture, Anatomy a)
        {
            int size = texture.width;
            Color[] picture = texture.GetPixels();
            Color Read(Vector2 uv)
            {
                float x = Mathf.Clamp(uv.x * size - 0.5f, 0f, size - 1.001f), y = Mathf.Clamp(uv.y * size - 0.5f, 0f, size - 1.001f);
                int x0 = (int)x, y0 = (int)y;
                float fx = x - x0, fy = y - y0;
                return Color.Lerp(Color.Lerp(picture[y0 * size + x0], picture[y0 * size + x0 + 1], fx),
                    Color.Lerp(picture[(y0 + 1) * size + x0], picture[(y0 + 1) * size + x0 + 1], fx), fy);
            }

            int left = Mathf.FloorToInt((Patch.xMin - Bleed) * size), right = Mathf.CeilToInt((Patch.xMax + Bleed) * size);
            int bottom = Mathf.FloorToInt((Patch.yMin - Bleed) * size), top = Mathf.CeilToInt((Patch.yMax + Bleed) * size);
            var painted = new Color[(right - left) * (top - bottom)];
            if (!a.Sources.TryGetValue(size, out (Vector2 Low, Vector2 High, float Mix)[] sources))
            {
                sources = new (Vector2, Vector2, float)[painted.Length];
                Dab[] dabs = Dabs();
                for (int y = bottom; y < top; y++)
                    for (int x = left; x < right; x++)
                    {
                        float turn = Mathf.Repeat(((x + 0.5f) / size - Patch.xMin) / Patch.width, 1f) * 2f * Mathf.PI;
                        float up = Mathf.Clamp01(((y + 0.5f) / size - Patch.yMin) / Patch.height);
                        float mix = Stroke(dabs, turn, up);
                        sources[(y - bottom) * (right - left) + x - left] = (
                            mix < 1f ? BodyFurUv(a, turn, up * BodyFur) : default,
                            mix > 0f ? HeadFurUv(a, turn, (1f - up) * HeadFur) : default, mix);
                    }
                a.Sources[size] = sources;
            }
            for (int i = 0; i < painted.Length; i++)
                painted[i] = Color.Lerp(Read(sources[i].Low), Read(sources[i].High), sources[i].Mix);
            texture.SetPixels(left, bottom, right - left, top - bottom, painted);
            texture.Apply();
        }

        // 0 the body's fur, 1 the head's: the artist's way to pass from a fur to another, small oval dabs laid over each other
        // on both sides of the edge, more of the head's as they go up.
        private static float Stroke(Dab[] dabs, float turn, float up)
        {
            float around = turn / (2f * Mathf.PI) * DabsAround, high = up * DabsUp;
            float mix = Mathf.InverseLerp(0.48f, 0.52f, up);
            foreach (Dab dab in dabs)
            {
                float y = high - dab.Up;
                if (Mathf.Abs(y) > dab.Tall) continue;
                float x = Mathf.Repeat(around - dab.Around + DabsAround * 0.5f, DabsAround) - DabsAround * 0.5f + dab.Lean * y;
                float far = Mathf.Sqrt(x * x / (dab.Wide * dab.Wide) + y * y / (dab.Tall * dab.Tall));
                mix = Mathf.Lerp(mix, dab.Head, Mathf.Clamp01((1f - far) / 0.12f));
            }
            return mix;
        }

        private struct Dab
        {
            public float Around, Up, Wide, Tall, Lean, Head;
        }

        private const int DabsAround = 56;
        private const int DabsUp = 10;

        // In the order they are laid.
        private static Dab[] Dabs()
        {
            var random = new System.Random(56);
            float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);
            var dabs = new List<Dab>();
            for (int y = 0; y <= DabsUp; y++)
                for (int x = 0; x < DabsAround; x++)
                {
                    float up = y + Next(-0.5f, 0.5f);
                    dabs.Add(new Dab
                    {
                        Around = x + Next(-0.5f, 0.5f),
                        Up = up,
                        Wide = Next(0.36f, 0.62f),
                        Tall = Next(0.6f, 1.05f),
                        Lean = Next(-0.35f, 0.35f),
                        Head = up / DabsUp + Next(-0.3f, 0.3f) > 0.5f ? 1f : 0f,
                    });
                }
            return dabs.OrderBy(_ => random.Next()).ToArray();
        }

        // The body's fur, a given way down from its open edge.
        private static Vector2 BodyFurUv(Anatomy a, float turn, float down)
        {
            Vector3 from = a.BoundCentre + Vector3.down * Mathf.Max(down, 0.004f), way = new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn));
            float far = 0f;
            Vector2 uv = Vector2.zero;
            for (int t = 0; t < a.BodyFaces.Length; t += 3)
            {
                int i = a.BodyFaces[t], j = a.BodyFaces[t + 1], k = a.BodyFaces[t + 2];
                if (!Hit(from, way, a.BodyPoints[i], a.BodyPoints[j], a.BodyPoints[k], out float d, out float v, out float w) || d <= far) continue;
                far = d;
                uv = a.BodyUv[i] * (1f - v - w) + a.BodyUv[j] * v + a.BodyUv[k] * w;
            }
            return uv;
        }

        // The head's own fur under it, a given way in from where it holds the neck.
        private static Vector2 HeadFurUv(Anatomy a, float turn, float inwards)
        {
            Vector3 at = HoldPoint(turn, inwards);
            return Under(a, at.x, at.z, out _, out _, out Vector2 uv) ? uv : Vector2.zero;
        }

        // The underside of the head, straight above a point.
        private static bool Under(Anatomy a, float x, float z, out Vector3 point, out Vector3 normal, out Vector2 uv)
        {
            var from = new Vector3(x + 1e-4f, -10f, z + 1e-4f);
            float near = float.MaxValue;
            point = normal = Vector3.zero;
            uv = Vector2.zero;
            for (int t = 0; t < a.HeadFaces.Length; t += 3)
            {
                int i = a.HeadFaces[t], j = a.HeadFaces[t + 1], k = a.HeadFaces[t + 2];
                if (!Hit(from, Vector3.up, a.HeadPoints[i], a.HeadPoints[j], a.HeadPoints[k], out float d, out float v, out float w) || d >= near) continue;
                near = d;
                point = from + Vector3.up * d;
                normal = (a.HeadNormals[i] * (1f - v - w) + a.HeadNormals[j] * v + a.HeadNormals[k] * w).normalized;
                uv = a.HeadUv[i] * (1f - v - w) + a.HeadUv[j] * v + a.HeadUv[k] * w;
            }
            return near < float.MaxValue;
        }

        private static bool Hit(Vector3 from, Vector3 way, Vector3 a, Vector3 b, Vector3 c, out float distance, out float v, out float w)
        {
            Vector3 ab = b - a, ac = c - a, p = Vector3.Cross(way, ac);
            float det = Vector3.Dot(ab, p);
            distance = v = w = 0f;
            if (Mathf.Abs(det) < 1e-9f) return false;
            Vector3 s = from - a;
            v = Vector3.Dot(s, p) / det;
            Vector3 q = Vector3.Cross(s, ab);
            w = Vector3.Dot(way, q) / det;
            distance = Vector3.Dot(ac, q) / det;
            return v >= -1e-4f && w >= -1e-4f && v + w <= 1.0002f && distance > 0f;
        }
    }
}
