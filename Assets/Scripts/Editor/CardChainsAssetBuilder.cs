using System.Collections.Generic;
using System.Linq;
using Avatars.Cosmetics.EditorTools;
using Board.CardComponents;
using Presentation.Chains;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Board.EditorTools
{
    /// <summary>
    /// Rebuilds the chains of a chained player's card: the mesh (<see cref="CardChainGeometry"/> laid with the artist's link,
    /// with the winding's order and each link's middle for the shader), its material (the link's own texture) and its
    /// place in Card.prefab. Run again after a change of the shape or of the link's model.
    /// </summary>
    public static class CardChainsAssetBuilder
    {
        private const string LinkPath = "Assets/Art/Models/Props/ChainLink.fbx";
        private const string TexturePath = "Assets/Art/Textures/Props/Prop_ChainLink.png";
        private const string MeshPath = "Assets/Art/Models/Props/CardChains.asset";
        private const string MaterialPath = "Assets/Art/Materials/Chains/CardChain.mat";
        private const string CardPath = "Assets/Prefabs/Card.prefab";
        private const string ObjectName = "CardChains";

        [MenuItem("Tools/Chains/Rebuild the card's chains")]
        public static void Rebuild()
        {
            Mesh _mesh = SaveMesh();
            Material _material = SaveMaterial();
            PlaceOnCard(_mesh, _material);
            AssetDatabase.SaveAssets();
        }

        public static Mesh BuildMesh(Mesh _link)
        {
            var _template = new ChainGeometry.LinkTemplate(_link);
            var _vertices = new List<Vector3>();
            var _normals = new List<Vector3>();
            var _uvs = new List<Vector2>();
            var _orders = new List<Vector2>();
            var _middles = new List<Vector3>();
            var _indices = new List<int>();
            foreach (CardChainGeometry.WoundLink _wound in CardChainGeometry.Cross())
            {
                int _from = _vertices.Count;
                _template.Add(_wound.Frame, CardChainGeometry.LinkSize, _vertices, _normals, _uvs, _indices);
                for (int _v = _from; _v < _vertices.Count; _v++)
                {
                    _orders.Add(new Vector2(_wound.Order, 0f));
                    _middles.Add(_wound.Frame.Centre);
                }
            }
            var _mesh = new Mesh { name = ObjectName, indexFormat = _vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetUVs(1, _orders);
            _mesh.SetUVs(2, _middles);
            _mesh.SetTriangles(_indices, 0);
            _mesh.RecalculateBounds();
            return _mesh;
        }

        private static Mesh SaveMesh()
        {
            Mesh _link = AssetDatabase.LoadAllAssetsAtPath(LinkPath).OfType<Mesh>().First();
            return CatSkinCloser.Save(BuildMesh(_link), MeshPath); // never copied into the mesh in memory: see there
        }

        private static Material SaveMaterial()
        {
            Material _material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (_material == null)
            {
                _material = new Material(Shader.Find("Corruption/Card Chain"));
                AssetDatabase.CreateAsset(_material, MaterialPath);
            }
            _material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath));
            EditorUtility.SetDirty(_material);
            return _material;
        }

        private static void PlaceOnCard(Mesh _mesh, Material _material)
        {
            GameObject _card = PrefabUtility.LoadPrefabContents(CardPath);
            try
            {
                Transform _scaler = _card.transform.Find("Displacer/Pivot/Scaler");
                Transform _old = _scaler.Find(ObjectName);
                GameObject _object = _old != null ? _old.gameObject : new GameObject(ObjectName);
                _object.transform.SetParent(_scaler, false);
                // The flat drawing it replaces.
                Transform _flat = _scaler.Find("FrontCanvas/ChainedParent");
                if (_flat != null)
                {
                    Object.DestroyImmediate(_flat.gameObject);
                }
                (Get<MeshFilter>(_object)).sharedMesh = _mesh;
                MeshRenderer _renderer = Get<MeshRenderer>(_object);
                _renderer.sharedMaterial = _material;
                _renderer.renderingLayerMask = _scaler.Find("3DModel").GetComponent<MeshRenderer>().renderingLayerMask;
                _renderer.lightProbeUsage = LightProbeUsage.Off;
                _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                _renderer.enabled = false;

                Wire(Get<CardChains>(_object), "_renderer", _renderer);
                Wire(_card.GetComponent<CardVisualComponents>(), "<cardChains>k__BackingField", _object.GetComponent<CardChains>());
                PrefabUtility.SaveAsPrefabAsset(_card, CardPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(_card);
            }
        }

        private static T Get<T>(GameObject _object) where T : Component
            => _object.TryGetComponent(out T _component) ? _component : _object.AddComponent<T>();

        private static void Wire(Object _target, string _field, Object _value)
        {
            var _serialized = new SerializedObject(_target);
            _serialized.FindProperty(_field).objectReferenceValue = _value;
            _serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
