using System.Collections.Generic;
using System.IO;
using System.Linq;
using Board.UI.PowerBar.Acts;
using CorruptionDuPortail.Domain;
using UnityEditor;
using UnityEngine;

namespace Board.UI.PowerBar.EditorTools
{
    /// <summary>
    /// Rebuilds the artist's props from the exported art (tools/art/props/README.md; run again after a new export): the
    /// URP materials (values of the .blend's nodes, read one by one), the FBX remaps and texture settings, and one prefab
    /// per prop. A power object sits on the table's power bar: its prefab root keeps an identity scale, because
    /// PowerBarObject3D resets it and clones it (visual + collider), and the size, the tilt towards the player and the
    /// collider live under it.
    /// </summary>
    public static class PropsAssetBuilder
    {
        private const string ModelsDir = "Assets/Art/Models/Props";
        private const string TexturesDir = "Assets/Art/Textures/Props";
        private const string MaterialsDir = "Assets/Art/Materials/Props";
        private const string PowerPrefabsDir = "Assets/Prefabs/PowersBar/3DModels";
        private const string PropPrefabsDir = "Assets/Prefabs/Props";
        private const int BoardClickableLayer = 7; // 3DPhysical: the only layer the reticle and CameraBrain's raycaster see.

        private sealed class Look
        {
            public string Texture;
            public Color Colour = Color.white;
            public float Metallic;
            public float Roughness = 0.5f;
            public Color Emission = Color.black;
            public bool EmissionFromTexture;
            public float Alpha = 1f;
            public bool AlphaFromTexture; // blended by the base map's alpha (the board's translucent slime)
            public float AlphaClip; // above 0: cut out by the base map's alpha at this threshold, opaque (the heart's leaf cards)
            public string Shader = "Universal Render Pipeline/Lit";
            public bool DoubleSided; // thin sheets seen from both sides (the corruptor's wings)
            // Prop_<Texture>_Normal / _Gloss / _Emission are picked up when tools/art/props/prepare_textures.py made them.
        }

        // Blender material name -> look. Same names as the FBX's material slots. The game has no reflections
        // (RenderSettings.reflectionIntensity 0): the file's metallic values render almost black, so they are capped by
        // MetallicCap, the metal's shine coming from the lights alone.
        private const float MetallicCap = 0.25f;

        private static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
        {
            // Its cracks are black in the texture (prepare_textures.py): their red is only light, which ArcaneCubeActor raises,
            // lowers and puts out.
            ["Arcane Cube"] = new Look { Texture = "Prop_ArcaneCube", Roughness = 0.7f, Emission = new Color(3.4f, 0.03f, 0.02f) },
            ["Beacon"] = new Look { Texture = "Prop_Beacon", Roughness = 0.276f, Emission = Color.white * 4.2f },
            // Not a slot of the file: the Technomancer's beacon on a card is off until its target is corrupted (tracker).
            // Its bulb is red in the texture too: darkened, so an off beacon never reads as a red one.
            ["Beacon Off"] = new Look { Texture = "Prop_Beacon", Colour = new Color(0.25f, 0.25f, 0.25f), Roughness = 0.276f },
            ["Bell"] = new Look { Texture = "Prop_Bell", Metallic = 0.717f, Roughness = 0.393f },
            ["Leaf Heart"] = new Look { Texture = "Prop_LeafHeart", AlphaClip = 0.5f, Emission = Color.white * 3f },
            ["Button Eyes"] = new Look { Colour = new Color(0.029f, 0.025f, 0.026f), Roughness = 0.4f },
            ["Candle Bit"] = new Look { Colour = new Color(0.003f, 0.003f, 0.003f), Roughness = 0.788f },
            ["Candle Plate"] = new Look { Colour = new Color(0.356f, 0.222f, 0.142f), Metallic = 0.82f, Roughness = 0.413f },
            ["Chain Pile"] = new Look { Texture = "Prop_ChainPile", Metallic = 0.509f, Roughness = 0.402f },
            ["Single Chain"] = new Look { Texture = "Prop_ChainLink", Metallic = 0.509f, Roughness = 0.402f },
            ["Chair"] = new Look { Texture = "Prop_Chair", Roughness = 0.7f },
            ["Corruptor"] = new Look { Texture = "Prop_Corruptor", Roughness = 0.037f, DoubleSided = true },
            ["Corruptor Eyes"] = new Look { Colour = Color.black, Roughness = 0f },
            // A slot of the wings with no face on it (its textures are not on the Drive): the body's look.
            ["Corruptor Teeth"] = new Look { Texture = "Prop_Corruptor", Roughness = 0.037f },
            // Glass in the file (Glass BSDF tinted by a blue noise, tools/art/props/bake_crystal_ball.py): a see-through,
            // polished ball whose blue glows a little, since the game has no reflections to draw glass with.
            ["Crystal Ball"] = new Look { Texture = "Prop_CrystalBall", Roughness = 0.05f, Alpha = 0.55f, EmissionFromTexture = true, Emission = Color.white * 0.35f },
            ["Crystal Ball Base"] = new Look { Texture = "Prop_CrystalBallBase", Metallic = 0.84f, Roughness = 0.374f },
            ["Crystal Skull"] = new Look { Texture = "Prop_CrystalSkull", Roughness = 0.532f },
            // The provisional old phone (Blender, tools/maquettes/messager-appel/telephone.py fbx), after the game designer's
            // sticker: burgundy body, brass handset and dial. The artist's « Old Phone » (tracker, row 50) will replace it.
            ["Phone Red"] = new Look { Colour = new Color(0.42f, 0.055f, 0.06f), Roughness = 0.38f },
            ["Phone Brass"] = new Look { Colour = new Color(0.80f, 0.56f, 0.20f), Metallic = 0.6f, Roughness = 0.38f },
            ["Phone Dark"] = new Look { Colour = new Color(0.10f, 0.055f, 0.05f), Roughness = 0.6f },
            // Not a slot of the file: the coiled cord, drawn by the game. A little light of its own, it runs over a dark table.
            ["Phone Cord"] = new Look { Colour = new Color(0.86f, 0.17f, 0.13f), Roughness = 0.65f, Emission = new Color(0.09f, 0.010f, 0.007f) },
            ["Purple Hand"] = new Look { Texture = "Prop_PurpleHand" },
            ["Robot"] = new Look { Texture = "Prop_BeaconRobot", Emission = Color.white * 27f },
            ["Sniper"] = new Look { Texture = "Prop_Sniper", Roughness = 0.361f },
            ["Table"] = new Look { Texture = "Prop_Table", Roughness = 0.724f },
            ["Teddy Bear"] = new Look { Texture = "Prop_TeddyBear" },
            ["Timer"] = new Look { Texture = "Prop_Timer", Roughness = 0.363f },
            ["Timer Glass"] = new Look { Colour = new Color(0.8f, 0.8f, 0.8f), Alpha = 0.23f },
            ["Totem"] = new Look { Texture = "Prop_Totem", Shader = "Corruption/Totem Glitch", Emission = Color.white * 14.8f },
            ["Wooden Board"] = new Look { Texture = "Prop_WoodenBoard", AlphaFromTexture = true },
        };

        private enum Build { Still, Corruptors, Cube, Skull, Totem }

        private sealed class PowerObject
        {
            public string Model;
            public float Size; // longest side on the table, world units (BasePower = 2)
            public Build Moves; // how the moving ones are put together (their own component poses them)
            public Vector3 Euler; // its pose on the table, as a real object would rest (no tilt to face the camera): yaw 180 turns
            // the front towards the table's middle, where the night's camera is; what cannot stand lies flat
        }

        private static readonly Dictionary<string, PowerObject> PowerObjects = new Dictionary<string, PowerObject>
        {
            ["PowerObject_ArcaneCube"] = new PowerObject { Model = "ArcaneCube", Moves = Build.Cube, Size = 2.2f, Euler = new Vector3(0f, 25f, 0f) },
            ["PowerObject_Bell"] = new PowerObject { Model = "Bell", Size = 2f, Euler = new Vector3(0f, 0f, 0f) },
            ["PowerObject_ChainPile"] = new PowerObject { Model = "ChainPile", Size = 2.6f, Euler = new Vector3(0f, 0f, 0f) },
            // Two small creatures that circle over the table, one per try (maquettes objets-animes v1, A1): the night camera looks
            // down from above, so they lie back, face up and the top of the head towards the table's middle. The size is wings spread: the body alone is under a unit.
            ["PowerObject_Corruptor"] = new PowerObject { Model = "Corruptor", Moves = Build.Corruptors, Size = 2.43f, Euler = new Vector3(90f, 0f, 0f) },
            ["PowerObject_CrystalBall"] = new PowerObject { Model = "CrystalBall", Size = 2.2f, Euler = new Vector3(0f, 180f, 0f) },
            ["PowerObject_CrystalSkull"] = new PowerObject { Model = "CrystalSkull", Moves = Build.Skull, Size = 2.1f, Euler = new Vector3(72f, 0f, 0f) }, // leans back: its eyes (F1)
            ["PowerObject_LeafHeart"] = new PowerObject { Model = "LeafHeart", Size = 2.3f, Euler = new Vector3(90f, 0f, 0f) },
            // Shown at its own size on the small table's shelf (PhoneShelf), which moves its handset, the child « Combine ».
            ["PowerObject_Phone"] = new PowerObject { Model = "Phone", Size = 2.86f, Euler = new Vector3(0f, 180f, 0f) },
            ["PowerObject_PurpleHand"] = new PowerObject { Model = "PurpleHand", Size = 2.3f, Euler = new Vector3(-90f, 180f, 0f) },
            ["PowerObject_Sniper"] = new PowerObject { Model = "Sniper", Size = 3f, Euler = new Vector3(90f, 25f, 0f) },
            ["PowerObject_TeddyBear"] = new PowerObject { Model = "TeddyBear", Size = 2.1f, Euler = new Vector3(0f, 180f, 0f) },
            ["PowerObject_WoodenBoard"] = new PowerObject { Model = "WoodenBoard", Size = 2.8f, Euler = new Vector3(0f, 0f, 0f) },
            ["PowerObject_BeaconRobot"] = new PowerObject { Model = "BeaconRobot", Size = 2.3f, Euler = new Vector3(0f, 180f, 0f) },
            ["PowerObject_Totem"] = new PowerObject { Model = "Totem", Moves = Build.Totem, Size = 2.4f, Euler = new Vector3(0f, 180f, 0f) },
        };

        // Who gets which object: the asset tracker of the board task T33 (Corrompu_Suivi_Assets_3D.xlsx, one row per role's
        // power-up). Not in it, kept from the mockups objets-alex v1: the Oracle's ball and the Jailer's chains. The tracker's
        // Doorman bell pairs with the Messenger's animation row. Luma's card is not delivered: the default model.
        // Ugës's wooden board holds his copied powers: not a power's object.
        private static readonly Dictionary<string, string> PowerAssignments = new Dictionary<string, string>
        {
            ["TargetedCorruption"] = "PowerObject_ArcaneCube", // Occult Mage (order set by the game designer, 2026-12-19)
            ["EmbraceOfShadows"] = "PowerObject_Corruptor", // Occult Mage
            ["CorruptingMark"] = "PowerObject_Corruptor",
            ["ChainedByTheShadows"] = "PowerObject_ChainPile", // Abyss
            ["TruthChains"] = "PowerObject_ChainPile",
            ["Omniscience"] = "PowerObject_Totem", // Robot
            ["DroolyHealing"] = "PowerObject_CrystalBall", // Gloubi's magic ball
            ["Blessing"] = "PowerObject_LeafHeart", // Dryad
            ["PersonalBeacons"] = "PowerObject_BeaconRobot", // Technomancer
            ["LackOfAffection"] = "PowerObject_TeddyBear", // Orphan
            ["Reincarnation"] = "PowerObject_PurpleHand", // Incomplete
            ["BoundByInk"] = "PowerObject_Phone", // Messenger: he calls (Poyo, 2026-12-25); the bell is the Doorman's
            ["CursedVision"] = "PowerObject_CrystalSkull", // Repentant
            ["ClandestineObservation"] = "PowerObject_Sniper", // Bounty Hunter
            ["HighPriorityBounty"] = "PowerObject_Sniper",
            ["VisionOfTheImpossible"] = "PowerObject_CrystalBall",
        };

        private const string WaxMaterialPath = "Assets/Art/Materials/Candle/CandleWax.mat";
        private const string PlayerAvatarPath = "Assets/Prefabs/Avatars/PlayerAvatar.prefab";
        private const string GameScenePath = "Assets/Scenes/GameScene.unity";

        // The chair at the artist's size next to a seated cat: its seat under the cat's feet, the backrest behind it. World
        // sizes of the other cats (root scale 3.375), in the avatar's local space.
        private const float OtherCatScale = 3.375f;
        private const float ChairWorldScale = 3.7f;
        private const float ChairBackWorld = 1.2f;
        private const float SeatHeightWorld = 10f;

        private static readonly string[] SceneProps = { "Table", "Chair", "Candle" };

        [MenuItem("Tools/Props/Rebuild assets")]
        public static void Rebuild()
        {
            Directory.CreateDirectory(MaterialsDir);
            Directory.CreateDirectory(PropPrefabsDir);
            AssetDatabase.Refresh();

            foreach (string _guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexturesDir }))
            {
                ConfigureTexture(AssetDatabase.GUIDToAssetPath(_guid));
            }

            var _materials = new Dictionary<string, Material>();
            foreach (KeyValuePair<string, Look> _look in Looks)
            {
                _materials[_look.Key] = BuildMaterial(_look.Key, _look.Value);
            }
            _materials["Candle Wax"] = AssetDatabase.LoadAssetAtPath<Material>(WaxMaterialPath);
            foreach (string _guid in AssetDatabase.FindAssets("t:Model", new[] { ModelsDir }))
            {
                ConfigureModel(AssetDatabase.GUIDToAssetPath(_guid), _materials);
            }

            foreach (KeyValuePair<string, PowerObject> _power in PowerObjects)
            {
                BuildPowerPrefab(_power.Key, _power.Value);
            }
            SeaweedDraper.DrapeAll();
            foreach (string _prop in SceneProps)
            {
                BuildPropPrefab(_prop);
            }
            AssetDatabase.SaveAssets();
            AssignPowerObjects();
            WirePlayerAvatar();
            WireBeaconEffect();
            AssetDatabase.SaveAssets();
        }

        private const string BeaconEffectPath = "Assets/Prefabs/CardEffects/BeaconEffect.prefab";
        // Upright on the card (the effect root's +Y is the card's normal), its foot near where the placeholder sphere was:
        // a little inwards and up the card, so seen from above the bulb stays inside the edge and off the role's name.
        private const float BeaconHeight = 3.2f;
        private const float BeaconInwards = 0.65f;
        private const float BeaconUp = 0.8f;

        /// <summary>
        /// The Technomancer's beacon on a card (CardEffectTechnoBeacon): the artist's model instead of the placeholder cube and
        /// sphere, off on a healthy target and lit red on a corrupted one.
        /// </summary>
        private static void WireBeaconEffect()
        {
            GameObject _contents = PrefabUtility.LoadPrefabContents(BeaconEffectPath);
            Transform _holder = _contents.transform.Find("BeaconModel");
            for (int _i = _holder.childCount - 1; _i >= 0; _i--)
            {
                Object.DestroyImmediate(_holder.GetChild(_i).gameObject);
            }
            // Measured upright at the origin, before going under the tilted holder.
            var _beacon = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/Beacon.fbx"), _contents.scene);
            _beacon.name = "Beacon";
            float _height = BoundsOf(_beacon).size.y;
            _beacon.transform.SetParent(_holder, false);
            _beacon.transform.localScale = Vector3.one * (BeaconHeight / _height);
            _beacon.transform.localRotation = Quaternion.Inverse(_holder.localRotation);
            Vector3 _foot = new Vector3(_holder.localPosition.x - BeaconInwards, 0f, _holder.localPosition.z + BeaconUp);
            _beacon.transform.position = _contents.transform.TransformPoint(_foot);

            var _off = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Prop_BeaconOff.mat");
            var _lit = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Prop_Beacon.mat");
            var _renderer = _beacon.GetComponentInChildren<MeshRenderer>();
            _renderer.sharedMaterial = _off;
            var _effect = new SerializedObject(_contents.GetComponentInChildren<Board.Components.CardEffectTechnoBeacon>(true));
            _effect.FindProperty("notCorruptedMaterial").objectReferenceValue = _off;
            _effect.FindProperty("corruptedMaterial").objectReferenceValue = _lit;
            _effect.FindProperty("targetRenderer").objectReferenceValue = _renderer;
            _effect.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(_contents, BeaconEffectPath);
            PrefabUtility.UnloadPrefabContents(_contents);
        }

        private static void AssignPowerObjects()
        {
            foreach (KeyValuePair<string, string> _assignment in PowerAssignments)
            {
                string _path = $"Assets/Prefabs/Powers/{_assignment.Key}.prefab";
                GameObject _contents = PrefabUtility.LoadPrefabContents(_path);
                var _power = _contents.GetComponentInChildren<Characters.Powers.Power>(true);
                var _object = AssetDatabase.LoadAssetAtPath<GameObject>($"{PowerPrefabsDir}/{_assignment.Value}.prefab");
                if (!_power || !_object)
                {
                    Debug.LogError($"[Props] cannot assign {_assignment.Value} to {_assignment.Key}");
                }
                else if (_power.power3DObjectPrefab != _object)
                {
                    _power.power3DObjectPrefab = _object;
                    PrefabUtility.SaveAsPrefabAsset(_contents, _path);
                }
                PrefabUtility.UnloadPrefabContents(_contents);
            }
        }

        private static void WirePlayerAvatar()
        {
            GameObject _contents = PrefabUtility.LoadPrefabContents(PlayerAvatarPath);
            var _avatar = _contents.GetComponent<Avatars.PlayerAvatar>();
            var _so = new SerializedObject(_avatar);
            SerializedProperty _chairField = _so.FindProperty("_chair");
            if (!_chairField.objectReferenceValue)
            {
                var _chair = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabsDir}/Chair.prefab"), _contents.transform);
                _chair.name = "Chair";
                _chair.transform.localPosition = new Vector3(0f, -SeatHeightWorld / OtherCatScale, -ChairBackWorld / OtherCatScale);
                _chair.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                _chair.transform.localScale = Vector3.one * (ChairWorldScale / OtherCatScale);
                _chairField.objectReferenceValue = _chair;
            }
            // In the cats' light: same layer and rendering layers as the cat's body. Again at each rebuild: a new chair
            // model brings new parts, without the old parts' overrides.
            SkinnedMeshRenderer _body = null;
            foreach (SkinnedMeshRenderer _skin in _contents.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (_skin.name == "Body")
                {
                    _body = _skin;
                }
            }
            var _chairObject = (GameObject)_chairField.objectReferenceValue;
            foreach (Renderer _renderer in _chairObject.GetComponentsInChildren<Renderer>(true))
            {
                _renderer.gameObject.layer = _body.gameObject.layer;
                _renderer.renderingLayerMask = _body.renderingLayerMask;
            }
            _chairObject.layer = _body.gameObject.layer;
            _so.ApplyModifiedPropertiesWithoutUndo();

            var _chains = new SerializedObject(_contents.GetComponent<Presentation.Chains.CatChains>());
            _chains.FindProperty("_material").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Prop_SingleChain.mat");
            _chains.FindProperty("_linkMesh").objectReferenceValue = MeshOf($"{ModelsDir}/ChainLink.fbx");
            _chains.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(_contents, PlayerAvatarPath);
            PrefabUtility.UnloadPrefabContents(_contents);
        }

        private static Mesh MeshOf(string _model)
        {
            foreach (Object _asset in AssetDatabase.LoadAllAssetsAtPath(_model))
            {
                if (_asset is Mesh _mesh)
                {
                    return _mesh;
                }
            }
            return null;
        }

        /// <summary>
        /// Puts the props in GameScene (objets-alex v1 T1, B1, C3, K2). Run once; a batchmode open recomputes layout sizes,
        /// so commit only the lines of the objects changed here (tools/art/cats/README.md, tools/art/props/merge_scene.py).
        /// </summary>
        [MenuItem("Tools/Props/Wire game scene")]
        public static void WireGameScene()
        {
            var _scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameScenePath);

            // ---- the table: over the board's surface, its legs down to the seated floor
            GameObject _old = SceneObject("Table");
            Transform _board = _old.transform.parent;
            var _table = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabsDir}/Table.prefab"), _board);
            _table.name = "ArtistTable";
            const float Top = -15.01f, Legs = 17f, Width = 22.84f, Depth = 15.7f, CentreZ = -0.79f;
            _table.transform.position = new Vector3(0f, Top - Legs, CentreZ);
            _table.transform.localScale = new Vector3(Width / 7.113f / _board.lossyScale.x, Legs / 3.546f / _board.lossyScale.y, Depth / 4.19f / _board.lossyScale.z);
            SetReference("Board.TableShapeSwitch", typeof(Board.TableShapeSwitch), "_rectangularTable", _table);
            var _day = new SerializedObject(Object.FindFirstObjectByType<Presentation.DayTableTransition>(FindObjectsInactive.Include));
            SerializedProperty _parts = _day.FindProperty("_tableParts");
            for (int _i = 0; _i < _parts.arraySize; _i++)
            {
                if (_parts.GetArrayElementAtIndex(_i).objectReferenceValue == _old)
                {
                    _parts.GetArrayElementAtIndex(_i).objectReferenceValue = _table;
                }
            }
            _day.ApplyModifiedPropertiesWithoutUndo();
            Object.DestroyImmediate(_old);
            // Its surface stays for the cards' collider and the candle's measures, not drawn.
            SceneObject("BoardModel").GetComponent<MeshRenderer>().enabled = false;

            // ---- the powers on the wood, no black band
            Transform _powersBar = SceneObject("PowersBar").transform;
            _powersBar.Find("Background").GetComponent<UnityEngine.UI.Image>().enabled = false;
            var _layout = (RectTransform)_powersBar.Find("Layout");
            _layout.anchoredPosition = new Vector2(_layout.anchoredPosition.x, PowerRowWorldShift / _layout.lossyScale.y);

            // ---- the floor under the chairs
            GameObject _floor = SceneObject("SeatedFloor");
            _floor.transform.position += Vector3.down * SeatHeightWorld;

            // ---- the artist's candle
            GameObject _visual = SceneObject("Visual", "VoteCandle");
            foreach (string _part in new[] { "Dish", "Wax", "Wick" })
            {
                Object.DestroyImmediate(_visual.transform.Find(_part).gameObject);
            }
            var _candle = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabsDir}/Candle.prefab"), _visual.transform);
            _candle.name = "ArtistCandle";
            _candle.transform.localScale = Vector3.one * CandleModelScale;
            _candle.transform.SetAsFirstSibling();
            var _vote = new SerializedObject(Object.FindFirstObjectByType<FX.Candle.VoteCandle>(FindObjectsInactive.Include));
            foreach (MeshFilter _filter in _candle.GetComponentsInChildren<MeshFilter>(true))
            {
                if (_filter.name == "Candle")
                {
                    _vote.FindProperty("_wax").objectReferenceValue = _filter;
                }
                else if (_filter.name == "Bit")
                {
                    _vote.FindProperty("_wick").objectReferenceValue = _filter;
                }
            }
            _vote.ApplyModifiedPropertiesWithoutUndo();

            // ---- the fall to the floor
            var _reveal = new SerializedObject(Object.FindFirstObjectByType<Presentation.ChainRevealDirector>(FindObjectsInactive.Include));
            _reveal.FindProperty("_embodiedCamera").objectReferenceValue = Object.FindFirstObjectByType<Avatars.AvatarEmbodiedCamera>(FindObjectsInactive.Include);
            _reveal.ApplyModifiedPropertiesWithoutUndo();

            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(_scene);
        }

        // From the old row (world z -7.82, off the table) to just under the cards (-6.4): B1.
        private const float PowerRowWorldShift = 1.42f;
        // The artist's plate at the size of the candle's old dish (radius 1.57 against 0.9075): same place on the table.
        private const float CandleModelScale = 1.73f;

        private static void SetReference(string _label, System.Type _type, string _field, GameObject _value)
        {
            var _so = new SerializedObject(Object.FindFirstObjectByType(_type, FindObjectsInactive.Include));
            _so.FindProperty(_field).objectReferenceValue = _value;
            _so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject SceneObject(string _name, string _parent = null)
        {
            foreach (GameObject _object in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (_object.scene.IsValid() && _object.name == _name && (_parent == null || (_object.transform.parent && _object.transform.parent.name == _parent)))
                {
                    return _object;
                }
            }
            throw new System.InvalidOperationException($"[Props] {_name} not in the scene");
        }

        private static void ConfigureTexture(string _path)
        {
            var _importer = AssetImporter.GetAtPath(_path) as TextureImporter;
            if (!_importer)
            {
                return;
            }
            // A power object is 2 units wide on a 1080p screen: 1024 is plenty. The table and the chairs fill the view.
            bool _large = _path.EndsWith("Prop_Table.png") || _path.EndsWith("Prop_Chair.png");
            int _size = _large ? 2048 : 1024;
            bool _normal = _path.EndsWith("_Normal.png");
            bool _colour = !_normal && !_path.EndsWith("_Gloss.png");
            TextureImporterType _type = _normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (_importer.maxTextureSize == _size && _importer.sRGBTexture == _colour && _importer.mipmapEnabled && _importer.textureType == _type)
            {
                return;
            }
            _importer.textureType = _type;
            _importer.maxTextureSize = _size;
            _importer.sRGBTexture = _colour;
            _importer.mipmapEnabled = true;
            _importer.SaveAndReimport();
        }

        private static Material BuildMaterial(string _name, Look _look)
        {
            string _path = $"{MaterialsDir}/Prop_{_name.Replace(" ", "")}.mat";
            var _material = AssetDatabase.LoadAssetAtPath<Material>(_path);
            if (!_material)
            {
                _material = new Material(Shader.Find(_look.Shader));
                AssetDatabase.CreateAsset(_material, _path);
            }
            if (_material.shader.name != _look.Shader)
            {
                _material.shader = Shader.Find(_look.Shader);
            }
            Texture2D _texture = _look.Texture == null
                ? null
                : AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/{_look.Texture}.png");
            if (_look.Texture != null && !_texture)
            {
                Debug.LogError($"[Props] texture missing: {_look.Texture}");
            }

            Texture2D _normalMap = MapOf(_look, "Normal");
            Texture2D _glossMap = MapOf(_look, "Gloss");
            Texture2D _emissionMap = _look.EmissionFromTexture ? _texture : MapOf(_look, "Emission");

            bool _transparent = _look.Alpha < 1f || _look.AlphaFromTexture;
            _material.SetTexture("_BaseMap", _texture);
            Color _colour = _look.Colour;
            _colour.a = _look.Alpha;
            _material.SetColor("_BaseColor", _colour);
            _material.SetFloat("_Metallic", Mathf.Min(_look.Metallic, MetallicCap));
            // With a gloss map the smoothness is its alpha times this.
            _material.SetFloat("_Smoothness", _glossMap ? 1f : 1f - _look.Roughness);
            _material.SetTexture("_MetallicGlossMap", _glossMap);
            SetKeyword(_material, "_METALLICSPECGLOSSMAP", _glossMap);
            _material.SetTexture("_BumpMap", _normalMap);
            _material.SetFloat("_BumpScale", 1f);
            SetKeyword(_material, "_NORMALMAP", _normalMap);

            bool _clipped = _look.AlphaClip > 0f;
            _material.SetFloat("_AlphaClip", _clipped ? 1f : 0f);
            _material.SetFloat("_Cutoff", _clipped ? _look.AlphaClip : 0.5f);
            SetKeyword(_material, "_ALPHATEST_ON", _clipped);
            _material.SetFloat("_Cull", _clipped || _look.DoubleSided ? 0f : 2f); // leaf cards and wings: both sides
            _material.renderQueue = _clipped ? (int)UnityEngine.Rendering.RenderQueue.AlphaTest : -1;

            _material.SetFloat("_Surface", _transparent ? 1f : 0f);
            _material.SetFloat("_Blend", 0f);
            _material.SetFloat("_ZWrite", _transparent ? 0f : 1f);
            _material.SetFloat("_SrcBlend", _transparent ? (float)UnityEngine.Rendering.BlendMode.SrcAlpha : (float)UnityEngine.Rendering.BlendMode.One);
            _material.SetFloat("_DstBlend", _transparent ? (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha : (float)UnityEngine.Rendering.BlendMode.Zero);
            _material.SetOverrideTag("RenderType", _transparent ? "Transparent" : "Opaque");
            if (_transparent)
            {
                _material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            SetKeyword(_material, "_SURFACE_TYPE_TRANSPARENT", _transparent);

            bool _glows = _look.Emission != Color.black;
            SetKeyword(_material, "_EMISSION", _glows);
            _material.globalIlluminationFlags = _glows ? MaterialGlobalIlluminationFlags.RealtimeEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            _material.SetColor("_EmissionColor", _look.Emission);
            _material.SetTexture("_EmissionMap", _emissionMap);
            EditorUtility.SetDirty(_material);
            return _material;
        }

        private static Texture2D MapOf(Look _look, string _kind)
        {
            return _look.Texture == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/{_look.Texture}_{_kind}.png");
        }

        private static void SetKeyword(Material _material, string _keyword, bool _on)
        {
            if (_on)
            {
                _material.EnableKeyword(_keyword);
            }
            else
            {
                _material.DisableKeyword(_keyword);
            }
        }

        private static void ConfigureModel(string _path, Dictionary<string, Material> _materials)
        {
            var _importer = (ModelImporter)AssetImporter.GetAtPath(_path);
            _importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            _importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            // The corruptor alone is animated (its wings, its mouth): legacy clip, CorruptorPairActor plays it by hand.
            bool _rigged = Path.GetFileNameWithoutExtension(_path) == "Corruptor";
            _importer.importAnimation = _rigged;
            _importer.importBlendShapes = _rigged;
            _importer.importConstraints = false;
            _importer.importCameras = false;
            _importer.importLights = false;
            _importer.animationType = _rigged ? ModelImporterAnimationType.Legacy : ModelImporterAnimationType.None;
            // The candle melts and the chain is laid on the CPU, the slime of copied powers emits from a model's mesh.
            _importer.isReadable = true;
            _importer.useFileScale = true;
            _importer.globalScale = 1f;
            foreach (Object _asset in AssetDatabase.LoadAllAssetsAtPath(_path))
            {
                if (_asset is Material _slot && !_materials.ContainsKey(_slot.name))
                {
                    Debug.LogError($"[Props] {_path}: no look for the material slot '{_slot.name}'");
                }
            }
            // A look dropped from Looks (a slot the artist removed) leaves no remap behind.
            foreach (KeyValuePair<AssetImporter.SourceAssetIdentifier, Object> _remap in _importer.GetExternalObjectMap())
            {
                if (_remap.Key.type == typeof(Material) && !_materials.ContainsKey(_remap.Key.name))
                {
                    _importer.RemoveRemap(_remap.Key);
                }
            }
            foreach (KeyValuePair<string, Material> _material in _materials)
            {
                _importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), _material.Key), _material.Value);
            }
            _importer.SaveAndReimport();
        }

        private static void BuildPowerPrefab(string _name, PowerObject _power)
        {
            if (_power.Moves == Build.Corruptors || _power.Moves == Build.Cube || _power.Moves == Build.Skull)
            {
                BuildMovingPrefab(_name, _power);
                return;
            }
            GameObject _root = new GameObject(_name);
            // The FBX's root keeps its own pose (a one-part model carries its half turn there): size and tilt go on a parent.
            GameObject _holder = new GameObject("Holder");
            _holder.transform.SetParent(_root.transform, false);
            GameObject _model = InstantiateModel(_power.Model, _holder.transform);
            Bounds _bounds = BoundsOf(_model);
            float _longest = Mathf.Max(_bounds.size.x, Mathf.Max(_bounds.size.y, _bounds.size.z));
            _holder.transform.localScale = Vector3.one * (_power.Size / _longest);
            _holder.transform.localRotation = Quaternion.Euler(_power.Euler);

            // On the table: the tilted model's lowest point rests at the root's height, and its centre over the root.
            _bounds = BoundsOf(_model);
            _holder.transform.localPosition -= new Vector3(_bounds.center.x, _bounds.min.y, _bounds.center.z);
            _bounds = BoundsOf(_model);

            BoxCollider _collider = _root.AddComponent<BoxCollider>();
            _collider.center = _bounds.center;
            _collider.size = _bounds.size;

            if (_power.Moves == Build.Totem)
            {
                _root.AddComponent<Board.UI.PowerBar.Acts.TotemGlitch>();
            }
            FinishPowerPrefab(_root, _name);
        }

        private static void FinishPowerPrefab(GameObject _root, string _name)
        {
            SetLayer(_root, BoardClickableLayer);
            // The power bar is a canvas lying on the table (90 degrees about x) and PowerBarObject3D keeps this rotation:
            // it undoes the canvas's, so the tilt above is the one seen in the world.
            _root.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            string _path = $"{PowerPrefabsDir}/{_name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(_root, _path);
            Object.DestroyImmediate(_root);
        }

        private const float CreatureSpread = Board.UI.PowerBar.Acts.CorruptorPairActor.WideCircle;
        private const float CreatureHeight = 0.9f;
        private const string ActMaterialsDir = "Assets/Art/Materials/PowerActs";

        /// <summary>
        /// An object that moves (maquettes objets-animes v1): under the root, a pivot at the middle of each model, looking along
        /// -Z and standing along +Y, that the object's own component turns and carries. The pose saved here is only the one of
        /// the prefab, and of its collider, which does not move.
        /// </summary>
        private static void BuildMovingPrefab(string _name, PowerObject _power)
        {
            var _root = new GameObject(_name);
            int _count = _power.Moves == Build.Corruptors ? 2 : 1;
            var _bodies = new Transform[_count];
            var _models = new GameObject[_count];
            for (int _i = 0; _i < _count; _i++)
            {
                _bodies[_i] = new GameObject(_count > 1 ? $"Creature{_i}" : "Body").transform;
                _bodies[_i].SetParent(_root.transform, false);
                _models[_i] = InstantiateModel(_power.Model, _bodies[_i]);
                Bounds _own = BoundsOf(_models[_i]);
                float _scale = _power.Size / Mathf.Max(_own.size.x, Mathf.Max(_own.size.y, _own.size.z));
                Transform _model = _models[_i].transform;
                _model.localScale *= _scale;
                _model.position = (_model.position - _own.center) * _scale;
                _bodies[_i].localRotation = Quaternion.Euler(_power.Euler);
                _bodies[_i].localPosition = _count > 1 ? new Vector3((_i == 0 ? 1f : -1f) * CreatureSpread, CreatureHeight, 0f) : Vector3.zero;
            }
            Bounds _bounds = BoundsOf(_root);
            if (_count == 1)
            {
                _bodies[0].localPosition = Vector3.down * _bounds.min.y; // resting on the table
                _bounds = BoundsOf(_root);
            }
            if (_count > 1)
            {
                // Side by side here, one over the other a second later: the box is where they pass, not where they are saved.
                _bounds.Expand(new Vector3(0f, 0f, 2f * CreatureSpread * Board.UI.PowerBar.Acts.CorruptorPairActor.CircleDepth));
            }
            var _collider = _root.AddComponent<BoxCollider>();
            _collider.center = _bounds.center;
            _collider.size = _bounds.size;

            Board.UI.PowerBar.Acts.PowerObjectActor _actor = _power.Moves switch
            {
                Build.Corruptors => _root.AddComponent<Board.UI.PowerBar.Acts.CorruptorPairActor>(),
                Build.Cube => _root.AddComponent<Board.UI.PowerBar.Acts.ArcaneCubeActor>(),
                _ => _root.AddComponent<Board.UI.PowerBar.Acts.CrystalSkullActor>(),
            };
            var _so = new SerializedObject(_actor);
            _so.FindProperty("particleMaterial").objectReferenceValue = ActMaterial("ActParticles", "Corruption/Act Particles");
            _so.FindProperty("cardRotMaterial").objectReferenceValue = ActMaterial("CardRot", "Corruption/Card Rot");
            if (_power.Moves == Build.Corruptors)
            {
                SerializedProperty _creatures = _so.FindProperty("creatures");
                _creatures.arraySize = _count;
                for (int _i = 0; _i < _count; _i++)
                {
                    SerializedProperty _creature = _creatures.GetArrayElementAtIndex(_i);
                    _creature.FindPropertyRelative("body").objectReferenceValue = _bodies[_i];
                    _creature.FindPropertyRelative("wings").objectReferenceValue = _models[_i].GetComponentInChildren<Animation>();
                    SerializedProperty _mouths = _creature.FindPropertyRelative("mouths");
                    _mouths.arraySize = 0;
                    foreach (SkinnedMeshRenderer _skin in _models[_i].GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        if (_skin.sharedMesh.blendShapeCount > 0)
                        {
                            _mouths.arraySize++;
                            _mouths.GetArrayElementAtIndex(_mouths.arraySize - 1).objectReferenceValue = _skin;
                        }
                    }
                }
            }
            else
            {
                _so.FindProperty("body").objectReferenceValue = _bodies[0];
            }
            if (_power.Moves == Build.Skull)
            {
                _so.FindProperty("ghostMaterial").objectReferenceValue = ActMaterial("GhostSkull", "Corruption/Ghost Skull");
                AddDarkInside(_bodies[0], _power.Size / 2.1f);
            }
            GiveVoices(_so, _actor.Kind);
            _so.ApplyModifiedPropertiesWithoutUndo();
            FinishPowerPrefab(_root, _name);
        }

        // The FMOD event of each sound an object makes (tools/sound/recipes/power-acts.engine.json).
        private static string EventOf(PowerActSound _sound) => _sound switch
        {
            PowerActSound.Embers or PowerActSound.Crackle => "event:/Powers/Cube" + _sound,
            PowerActSound.Ghost => "event:/Powers/Skull" + _sound,
            _ => "event:/Powers/Corruptor" + _sound,
        };

        private static void GiveVoices(SerializedObject _actor, PowerActKind _kind)
        {
            List<PowerActSound> _sounds = PowerActTimeline.Cues(_kind, true).Concat(PowerActTimeline.Cues(_kind, false))
                .Select(_cue => _cue.Sound).Distinct().ToList();
            if (_kind == PowerActKind.Corruptors)
            {
                _sounds.Insert(0, PowerActSound.Wing);
            }
            FMODUnity.EventManager.RefreshBanks(); // a headless editor does not read the banks by itself
            SerializedProperty _voices = _actor.FindProperty("voices");
            _voices.arraySize = _sounds.Count;
            for (int _i = 0; _i < _sounds.Count; _i++)
            {
                FMODUnity.EditorEventRef _event = FMODUnity.EventManager.EventFromPath(EventOf(_sounds[_i]));
                if (_event == null)
                {
                    throw new System.InvalidOperationException($"{EventOf(_sounds[_i])} is not in the banks (tools/fmod/README.md).");
                }
                SerializedProperty _voice = _voices.GetArrayElementAtIndex(_i);
                _voice.FindPropertyRelative("sound").intValue = (int)_sounds[_i];
                _voice.FindPropertyRelative("reference").boxedValue = new FMODUnity.EventReference { Guid = _event.Guid, Path = _event.Path };
            }
        }

        /// <summary>Gives the objects that move their FMOD events, and touches nothing else of their prefabs.</summary>
        [MenuItem("Tools/Props/Wire power sounds")]
        public static void WirePowerSounds()
        {
            foreach (string _guid in AssetDatabase.FindAssets("PowerObject_ t:Prefab", new[] { PowerPrefabsDir }))
            {
                string _path = AssetDatabase.GUIDToAssetPath(_guid);
                if (!AssetDatabase.LoadAssetAtPath<GameObject>(_path).TryGetComponent(out PowerObjectActor _))
                {
                    continue;
                }
                using var _scope = new PrefabUtility.EditPrefabContentsScope(_path);
                var _actor = _scope.prefabContentsRoot.GetComponent<PowerObjectActor>();
                var _so = new SerializedObject(_actor);
                GiveVoices(_so, _actor.Kind);
                _so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // The skull's nose is a hole through a thin shell: darkness behind it.
        private static void AddDarkInside(Transform _body, float _scale)
        {
            GameObject _inside = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(_inside.GetComponent<Collider>());
            _inside.name = "Inside";
            _inside.AddComponent<NotCoated>();
            _inside.transform.SetParent(_body, false);
            _inside.transform.localPosition = new Vector3(0f, -0.12f, -0.05f) * _scale;
            _inside.transform.localScale = new Vector3(1.24f, 1.18f, 1.30f) * _scale; // Unity's sphere is 1 across
            Material _dark = ActMaterial("SkullInside", "Universal Render Pipeline/Unlit");
            _dark.SetColor("_BaseColor", new Color(0.07f, 0.012f, 0.008f));
            EditorUtility.SetDirty(_dark);
            _inside.GetComponent<MeshRenderer>().sharedMaterial = _dark;
        }

        /// <summary>A material of the animations, made once: its look is tuned on the asset.</summary>
        internal static Material ActMaterial(string _name, string _shader)
        {
            Directory.CreateDirectory(ActMaterialsDir);
            string _path = $"{ActMaterialsDir}/{_name}.mat";
            var _material = AssetDatabase.LoadAssetAtPath<Material>(_path);
            if (!_material)
            {
                _material = new Material(Shader.Find(_shader));
                AssetDatabase.CreateAsset(_material, _path);
            }
            return _material;
        }

        private static void BuildPropPrefab(string _name)
        {
            GameObject _root = new GameObject(_name);
            InstantiateModel(_name, _root.transform);
            PrefabUtility.SaveAsPrefabAsset(_root, $"{PropPrefabsDir}/{_name}.prefab");
            Object.DestroyImmediate(_root);
        }

        private static GameObject InstantiateModel(string _model, Transform _parent)
        {
            var _asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/{_model}.fbx");
            return (GameObject)PrefabUtility.InstantiatePrefab(_asset, _parent);
        }

        // In the root's space (the root is at the origin, unrotated, while building).
        private static Bounds BoundsOf(GameObject _model)
        {
            Renderer[] _renderers = _model.GetComponentsInChildren<Renderer>();
            Bounds _bounds = TrueBounds(_renderers[0]);
            foreach (Renderer _renderer in _renderers)
            {
                _bounds.Encapsulate(TrueBounds(_renderer));
            }
            return _bounds;
        }

        // A skinned renderer's own bounds cover all its animation, twice the creature: measured on the skin itself.
        private static Bounds TrueBounds(Renderer _renderer)
        {
            if (!(_renderer is SkinnedMeshRenderer _skin))
            {
                return _renderer.bounds;
            }
            var _baked = new Mesh();
            _skin.BakeMesh(_baked, true);
            Vector3[] _vertices = _baked.vertices;
            var _bounds = new Bounds(_skin.transform.TransformPoint(_vertices[0]), Vector3.zero);
            foreach (Vector3 _vertex in _vertices)
            {
                _bounds.Encapsulate(_skin.transform.TransformPoint(_vertex));
            }
            Object.DestroyImmediate(_baked);
            return _bounds;
        }

        private static void SetLayer(GameObject _object, int _layer)
        {
            _object.layer = _layer;
            foreach (Transform _child in _object.transform)
            {
                SetLayer(_child.gameObject, _layer);
            }
        }
    }
}
