using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Board;
using Board.UI.PowerBar;
using Board.UI.PowerBar.Acts;
using Board.UI.PowerBar.EditorTools;
using CorruptionDuPortail.Domain;
using GameLogic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// The power objects that move (maquettes objets-animes v1), on their real prefabs. What breaks without a compile error:
    /// a corruptor too many, a card left rotten, a card that turns before the object reached it, seaweed through an object.
    /// </summary>
    public class PowerObjectActorTests
    {
        private const string ObjectsDir = "Assets/Prefabs/PowersBar/3DModels";
        private const float Frame = 1f / 60f;
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private readonly List<GameObject> _created = new();
        private PowerObjectState _state;

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject _object in _created.Where(_o => _o))
            {
                Object.DestroyImmediate(_object);
            }
            _created.Clear();
        }

        private T Spawn<T>(string _name) where T : PowerObjectActor
        {
            GameObject _object = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjectsDir}/{_name}.prefab"));
            _created.Add(_object);
            _object.transform.rotation = Quaternion.identity;
            var _actor = _object.GetComponent<T>();
            Assert.IsNotNull(_actor, $"{_name} has lost its {typeof(T).Name}: Tools > Props > Rebuild assets");
            _actor.EyeOverride = Vector3.up * 15f;
            _actor.Bind(() => _state);
            return _actor;
        }

        private Card SpawnCard()
        {
            GameObject _object = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Card.prefab"));
            _created.Add(_object);
            var _card = _object.GetComponent<Card>();
            typeof(Card).GetMethod("Awake", Any).Invoke(_card, null);
            return _card;
        }

        private static void Play(PowerObjectActor _actor, float _seconds)
        {
            for (float _t = 0f; _t < _seconds; _t += Frame)
            {
                _actor.Step(Frame);
            }
        }

        [TestCase(2, 2)]
        [TestCase(1, 1)] // a copied Embrace, or the second try
        [TestCase(0, 0)]
        public void Corruptors_OnePerTryLeft(int _uses, int _shown)
        {
            _state = new PowerObjectState(_uses, _uses > 0, false);
            var _pair = Spawn<CorruptorPairActor>("PowerObject_Corruptor");
            Play(_pair, 0.5f);
            Assert.AreEqual(_shown, _pair.Shown);
        }

        [Test]
        public void Corruptors_RoleGuessed_OneIsGone_TheOtherWaitsForTheSecondTry()
        {
            _state = new PowerObjectState(2, true, false);
            var _pair = Spawn<CorruptorPairActor>("PowerObject_Corruptor");
            int _finished = 0;
            Assert.IsTrue(_pair.TryAct(SpawnCard(), true, () => _finished++));
            _state = new PowerObjectState(1, true, false); // the server counts the use at once
            Play(_pair, 1f);
            Assert.AreEqual(2, _pair.Shown, "still flying to the card");
            Play(_pair, PowerActTimeline.Length(PowerActKind.Corruptors, true));
            Assert.AreEqual(1, _pair.Shown);
            Assert.IsFalse(_pair.Acting);
            Assert.AreEqual(1, _finished, "what is held is released once");
        }

        [Test]
        public void Corruptors_Missed_BothFlee()
        {
            _state = new PowerObjectState(2, true, false);
            var _pair = Spawn<CorruptorPairActor>("PowerObject_Corruptor");
            _pair.TryAct(SpawnCard(), false, null);
            _state = new PowerObjectState(0, false, false);
            Play(_pair, PowerActTimeline.Length(PowerActKind.Corruptors, false) + 0.2f);
            Assert.AreEqual(0, _pair.Shown);
        }

        [Test]
        public void Corruptors_ChewWithTheirMouthMostlyShut()
        {
            // The wings' clip also holds the mouth, wide open: sampled last, it kept both of them gaping.
            _state = new PowerObjectState(2, true, false);
            var _pair = Spawn<CorruptorPairActor>("PowerObject_Corruptor");
            SkinnedMeshRenderer _mouth = _pair.GetComponentsInChildren<SkinnedMeshRenderer>().First(_s => _s.sharedMesh.blendShapeCount > 0);
            float _shut = 0f, _open = 100f;
            for (int _i = 0; _i < 204; _i++) // one turn of the circle
            {
                _pair.Step(Frame);
                _shut = Mathf.Max(_shut, _mouth.GetBlendShapeWeight(0));
                _open = Mathf.Min(_open, _mouth.GetBlendShapeWeight(0));
            }
            Assert.Greater(_shut, 60f);
            Assert.Less(_open, 20f, "and it bites");
        }

        [Test]
        public void Corruptors_ComeBackForTheNextNight()
        {
            _state = new PowerObjectState(0, false, false);
            var _pair = Spawn<CorruptorPairActor>("PowerObject_Corruptor");
            Play(_pair, 0.2f);
            _state = new PowerObjectState(2, true, false);
            Play(_pair, 2f);
            Assert.AreEqual(2, _pair.Shown);
        }

        // ---- what is heard (maquettes objets-animes-sons v1) -----------------------------------------------------

        private readonly List<(PowerActSound sound, float volume, float at)> _heard = new();
        private float _clock;

        private T Listen<T>(T _actor) where T : PowerObjectActor
        {
            _heard.Clear();
            _clock = 0f;
            _actor.onSound += (_sound, _volume) => _heard.Add((_sound, _volume, _clock));
            return _actor;
        }

        private void PlayHeard(PowerObjectActor _actor, float _seconds)
        {
            for (float _t = 0f; _t < _seconds; _t += Frame)
            {
                _clock += Frame;
                _actor.Step(Frame);
            }
        }

        [Test]
        public void Wings_AreSilent_UntilThePowerIsBeingUsed()
        {
            _state = new PowerObjectState(2, true, false);
            var _pair = Listen(Spawn<CorruptorPairActor>("PowerObject_Corruptor"));
            PlayHeard(_pair, 6f);
            Assert.IsEmpty(_heard, "circling on the table, nobody using them: no noise in the background");

            _state = new PowerObjectState(2, true, false, true);
            PlayHeard(_pair, 6f);
            Assert.That(_heard.Count, Is.InRange(7, 10), "two pairs of wings, 0.7 beat a second");
            Assert.IsTrue(_heard.All(_h => _h.sound == PowerActSound.Wing && _h.volume < 0.6f), "softly while he picks");

            _state = new PowerObjectState(2, true, false);
            _heard.Clear();
            PlayHeard(_pair, 6f);
            Assert.IsEmpty(_heard, "backed out of the power: silent again");
        }

        [TestCase(false)]
        [TestCase(true)] // flying to the card: they beat twice as fast
        public void Wings_AreHeardOnTheirOwnBeat(bool _flying)
        {
            const float TakeToClap = 0.08f; // recipe power-acts: the three takes clap there
            _state = new PowerObjectState(1, true, false, true);
            var _pair = Listen(Spawn<CorruptorPairActor>("PowerObject_Corruptor"));
            Animation _wings = _pair.GetComponentsInChildren<Animation>(true).Last(); // the one left for the last try
            if (_flying)
            {
                _pair.TryAct(SpawnCard(), true, null);
            }
            var _claps = new List<float>();
            float _before = _wings[_wings.clip.name].normalizedTime;
            for (float _t = 0f; _t < (_flying ? 1.8f : 6f); _t += Frame)
            {
                _clock += Frame;
                _pair.Step(Frame);
                float _now = _wings[_wings.clip.name].normalizedTime;
                if (_before < PowerActTimeline.WingClap && _now >= PowerActTimeline.WingClap)
                {
                    _claps.Add(_clock);
                }
                _before = _now;
            }
            List<float> _sounds = _heard.Where(_h => _h.sound == PowerActSound.Wing).Select(_h => _h.at + TakeToClap).ToList();
            Assert.GreaterOrEqual(_claps.Count, 2);
            foreach (float _clap in _claps.Skip(1)) // the first may have begun before we listened
            {
                Assert.IsTrue(_sounds.Any(_s => Mathf.Abs(_s - _clap) <= 0.034f), $"wings clap at {_clap:0.00} s, heard at {string.Join(" ", _sounds)}");
            }
        }

        [TestCase("PowerObject_Corruptor", true)]
        [TestCase("PowerObject_Corruptor", false)]
        [TestCase("PowerObject_ArcaneCube", true)]
        [TestCase("PowerObject_CrystalSkull", true)]
        public void TheAct_IsHeard_EachSoundAtItsMoment_ThenSilence(string _object, bool _success)
        {
            _state = new PowerObjectState(1, true, true);
            PowerObjectActor _actor = Listen(Spawn<PowerObjectActor>(_object));
            _actor.TryAct(SpawnCard(), _success, null);
            PlayHeard(_actor, PowerActTimeline.Length(_actor.Kind, _success) + 3f);
            var _cues = PowerActTimeline.Cues(_actor.Kind, _success);
            var _played = _heard.Where(_h => _h.sound != PowerActSound.Wing).ToList();
            CollectionAssert.AreEqual(_cues.Select(_c => _c.Sound).ToList(), _played.Select(_h => _h.sound).ToList());
            for (int _i = 0; _i < _cues.Count; _i++)
            {
                Assert.AreEqual(_cues[_i].At, _played[_i].at, 2f * Frame, _cues[_i].Sound.ToString());
            }
            Assert.Less(_heard.Max(_h => _h.at), PowerActTimeline.Length(_actor.Kind, _success), "nothing once it is over");
        }

        [Test]
        public void AnActCutShort_MakesNoMoreSound()
        {
            _state = new PowerObjectState(1, true, true);
            var _cube = Listen(Spawn<ArcaneCubeActor>("PowerObject_ArcaneCube"));
            _cube.TryAct(SpawnCard(), true, null);
            PlayHeard(_cube, 0.5f);
            _cube.Finish("test");
            PlayHeard(_cube, 3f);
            CollectionAssert.AreEqual(new[] { PowerActSound.Embers }, _heard.Select(_h => _h.sound));
        }

        [TestCase("PowerObject_Corruptor")]
        [TestCase("PowerObject_ArcaneCube")]
        [TestCase("PowerObject_CrystalSkull")]
        public void EverySound_HasItsEventInTheBanks(string _object)
        {
            var _actor = AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjectsDir}/{_object}.prefab").GetComponent<PowerObjectActor>();
            var _needed = PowerActTimeline.Cues(_actor.Kind, true).Concat(PowerActTimeline.Cues(_actor.Kind, false)).Select(_c => _c.Sound).Distinct().ToList();
            if (_actor.Kind == PowerActKind.Corruptors)
            {
                _needed.Add(PowerActSound.Wing);
            }
            SerializedProperty _voices = new SerializedObject(_actor).FindProperty("voices");
            var _wired = new Dictionary<PowerActSound, System.Guid>();
            for (int _i = 0; _i < _voices.arraySize; _i++)
            {
                SerializedProperty _voice = _voices.GetArrayElementAtIndex(_i), _guid = _voice.FindPropertyRelative("reference.Guid");
                byte[] _bytes = new[] { "Data1", "Data2", "Data3", "Data4" }
                    .SelectMany(_p => System.BitConverter.GetBytes(_guid.FindPropertyRelative(_p).intValue)).ToArray();
                _wired[(PowerActSound)_voice.FindPropertyRelative("sound").intValue] = new System.Guid(_bytes);
            }
            foreach (PowerActSound _sound in _needed)
            {
                Assert.IsTrue(_wired.ContainsKey(_sound), $"{_object}: {_sound} has no event, Tools > Props > Wire power sounds");
                Assert.IsTrue(System.IO.File.Exists("FMODProject/Corrupted/Metadata/Event/{" + _wired[_sound] + "}.xml"),
                    $"{_object}: {_sound} is not in the FMOD project");
            }
            // FMOD's settings list the banks the game loads.
            StringAssert.IsMatch(@"\n  Banks:\r?\n(  - \w+\r?\n)*  - PowerActs\r?\n",
                System.IO.File.ReadAllText("Assets/Plugins/FMOD/Resources/FMODStudioSettings.asset"), "the game does not load their bank");
        }

        [Test]
        public void TheCard_IsCleanAgain_WhenTheActEndsOrIsCutShort()
        {
            _state = new PowerObjectState(1, true, true);
            var _cube = Spawn<ArcaneCubeActor>("PowerObject_ArcaneCube");
            Card _card = SpawnCard();
            _cube.TryAct(_card, true, null);
            Play(_cube, 2f);
            Assert.IsTrue(Sheets(_card).Any(_s => _s.enabled), "the card rots");
            _cube.Finish("test");
            Assert.IsFalse(Sheets(_card).Any(_s => _s.enabled), "cut short: no rot left on the card");
            Assert.AreEqual(0f, _card.GetComponent<CardRot>().Displacement, 1e-5f, "nor any tremor in its layer");
        }

        private static IEnumerable<MeshRenderer> Sheets(Card _card) =>
            _card.GetComponentsInChildren<MeshRenderer>(true).Where(_r => _r.name.StartsWith("Rot"));

        [Test]
        public void TheCube_IsBrightWhenItTellsTheRole_DarkWhenItOnlyCorrupts_OutWhenUsed()
        {
            float LightOf(PowerObjectState _s)
            {
                _state = _s;
                var _cube = Spawn<ArcaneCubeActor>("PowerObject_ArcaneCube");
                Play(_cube, 0.3f);
                return _cube.Light;
            }
            float _role = LightOf(new PowerObjectState(1, true, true)), _only = LightOf(new PowerObjectState(1, true, false));
            Assert.Greater(_role, _only * 3f, "the two reds must not be mistaken for each other");
            Assert.Greater(_only, 0.05f);
            Assert.AreEqual(0f, LightOf(new PowerObjectState(0, false, true)), 1e-3f);
        }

        [Test]
        public void TheSkull_BegsWhileItCanBeUsed_ThenItsEyesAreEmpty()
        {
            _state = new PowerObjectState(1, true, false);
            var _skull = Spawn<CrystalSkullActor>("PowerObject_CrystalSkull");
            Play(_skull, 0.5f);
            Assert.Greater(_skull.Eyes, 0.4f);
            _skull.TryAct(SpawnCard(), true, null);
            _state = new PowerObjectState(0, false, false);
            Play(_skull, PowerActTimeline.Length(PowerActKind.Skull, true) + 1f);
            Assert.AreEqual(0f, _skull.Eyes, 1e-3f);
        }

        [Test]
        public void TheGhost_IsAsBigAsTheSkull_EvenBuiltBeforeTheBarGaveItsSize()
        {
            // The bar builds its objects at the canvas's scale (0.02), then sizes them: the ghost was 50 times too small.
            _state = new PowerObjectState(1, true, false);
            GameObject _bar = new GameObject("Bar");
            _created.Add(_bar);
            _bar.transform.localScale = Vector3.one * 0.02f;
            GameObject _object = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjectsDir}/PowerObject_CrystalSkull.prefab"), _bar.transform);
            var _skull = _object.GetComponent<CrystalSkullActor>();
            _skull.EyeOverride = Vector3.up * 15f;
            _skull.Bind(() => _state);
            _bar.transform.localScale = Vector3.one;
            _skull.TryAct(SpawnCard(), true, null);
            Play(_skull, 2.2f);
            Assert.That(_skull.GhostWidth, Is.InRange(1.2f, 4f));
        }

        [Test]
        public void TheTotem_IsWholeMostOfTheTime()
        {
            int _broken = 0;
            for (int _i = 0; _i < 300; _i++)
            {
                _broken += TotemGlitch.BrokenAt(_i / 100f) ? 1 : 0;
            }
            Assert.That(_broken, Is.InRange(30, 80), "out of 300: it breaks for about half a second every three");
        }

        [Test]
        public void HeldKnowledge_WaitsForTheObject_ThenShows()
        {
            var _object = new GameObject("Revealer");
            _created.Add(_object);
            var _revealer = _object.AddComponent<GameInfoRevealer>();
            const ulong Target = 3;
            var _entries = new[] { new GameInfoRevealer.KnowledgeEntry { target = Target, corruptRevealed = RevealLevel.Personal } };
            MethodInfo _apply = typeof(GameInfoRevealer).GetMethod("ApplySlice", Any);

            _revealer.HoldKnowledge(60f);
            _apply.Invoke(_revealer, new object[] { 0ul, 1, _entries, Target, true });
            Assert.IsFalse(_revealer.charactersInfoRevealed.ContainsKey(Target), "the server answered, the object is still on its way");

            _revealer.ReleaseHeldKnowledge();
            Assert.AreEqual(RevealLevel.Personal, _revealer.charactersInfoRevealed[Target].isCorruptRevealed);
        }

        // ---- only this player's screen: the night does not wait (Poyo, 2026-12-25) -------------------------------

        [Test]
        public void FallingAsleepDuringTheAct_ShowsOnlyWhenItIsOver()
        {
            var _object = new GameObject("Character");
            _created.Add(_object);
            var _character = _object.AddComponent<Characters.Character>();
            var _shown = new List<bool>();
            _character.onLooksAwakeChanged += _shown.Add;
            MethodInfo _changed = typeof(Characters.Character).GetMethod("OnAwakenedForLooks", Any);

            _character.KeepLookingAwake(60f);
            _changed.Invoke(_character, new object[] { true, false });
            Assert.IsFalse(_character.isAwakened.Value, "he really sleeps");
            Assert.IsTrue(_character.LooksAwake, "his own screen still shows his turn");
            Assert.IsEmpty(_shown);

            _character.StopLookingAwake();
            Assert.IsFalse(_character.LooksAwake);
            CollectionAssert.AreEqual(new[] { false }, _shown, "lamp out and parchment once, when the act is over");
        }

        [Test]
        public void FallingAsleepWithNoAct_ShowsAtOnce()
        {
            var _object = new GameObject("Character");
            _created.Add(_object);
            var _character = _object.AddComponent<Characters.Character>();
            var _shown = new List<bool>();
            _character.onLooksAwakeChanged += _shown.Add;
            typeof(Characters.Character).GetMethod("OnAwakenedForLooks", Any).Invoke(_character, new object[] { true, false });
            CollectionAssert.AreEqual(new[] { false }, _shown);
        }

        [Test]
        public void TheServer_KnowsNothingOfTheAnimations()
        {
            string[] _serverSide = System.IO.Directory.GetFiles("Assets/Scripts/GameLogic", "*.cs", System.IO.SearchOption.AllDirectories)
                .Concat(System.IO.Directory.GetFiles("Assets/Scripts/Characters/Powers/Runtime", "*.cs", System.IO.SearchOption.AllDirectories)).ToArray();
            foreach (string _file in _serverSide)
            {
                string _code = System.IO.File.ReadAllText(_file);
                StringAssert.DoesNotContain("PowerActTimeline", _code, $"{_file}: the night never waits for an animation");
                StringAssert.DoesNotContain("ActKind", _code, $"{_file}: the night never waits for an animation");
            }
        }

        [Test]
        public void TheBar_IsNotBuiltAgain_BecauseOfAPassivePower()
        {
            // A client refreshes its bar each time the server updates the characters: a needless rebuild destroys the
            // object that is playing its power (the animations never played on a client).
            PowersBar _bar = NewComponent<PowersBar>("Bar");
            Characters.Powers.Power _used = NewComponent<Characters.Powers.Power>("Used"), _passive = NewComponent<Characters.Powers.Power>("Passive");
            _passive.isPassive = true;
            var _object = NewComponent<PowerBarObjectUI>("Object");
            _object.power = _used;
            Assert.IsTrue(_bar.ArePowerSetsEqual(new List<Characters.Powers.Power> { _used, _passive }, new List<PowersBarObject> { _object }));
            Assert.IsFalse(_bar.ArePowerSetsEqual(new List<Characters.Powers.Power> { _passive }, new List<PowersBarObject> { _object }));
        }

        private T NewComponent<T>(string _name) where T : Component
        {
            var _holder = new GameObject(_name);
            _created.Add(_holder);
            return _holder.AddComponent<T>();
        }

        // ---- the bubble over them -----------------------------------------------------------------------------------

        // The bubble sits over the click box, which never moves (2026-12-26: beside the model, it went up and down with the
        // corruptors). So this box must reach as high up the screen as the object does while it waits, and not much higher.
        [TestCase("PowerObject_Corruptor", 2, 0.05f)]
        [TestCase("PowerObject_ArcaneCube", 1, 0.15f)]
        [TestCase("PowerObject_CrystalSkull", 1, 0.40f)] // its highest hop comes at the camera for half a second
        public void ClickBox_ReachesAsHighAsTheObjectAtRest(string _name, int _uses, float _over)
        {
            _state = new PowerObjectState(_uses, true, true);
            var _actor = Spawn<PowerObjectActor>(_name);
            var _box = _actor.GetComponent<BoxCollider>();
            float _boxTop = Up(new Vector3(0f, _box.center.y + _box.size.y / 2f, _box.center.z + _box.size.z / 2f));
            float _highest = float.NegativeInfinity;
            var _baked = new Mesh();
            for (float _t = 0f; _t < 6.8f; _t += 0.2f)
            {
                Play(_actor, 0.2f);
                foreach (Renderer _renderer in _actor.GetComponentsInChildren<Renderer>().Where(_r => _r.enabled))
                {
                    Mesh _mesh = _renderer.TryGetComponent(out MeshFilter _filter) ? _filter.sharedMesh : null;
                    if (_renderer is SkinnedMeshRenderer _skin)
                    {
                        _skin.BakeMesh(_baked, true);
                        _mesh = _baked;
                    }
                    if (!_mesh) continue;
                    foreach (Vector3 _vertex in _mesh.vertices)
                    {
                        _highest = Mathf.Max(_highest, Up(_renderer.transform.TransformPoint(_vertex)));
                    }
                }
            }
            Object.DestroyImmediate(_baked);
            Assert.That(_highest, Is.InRange(_boxTop - 0.45f, _boxTop + _over), $"box up to {_boxTop:F2}, object up to {_highest:F2}");
        }

        // How far up the screen, in units of the table, for the night's camera (straight down, 15 above).
        private static float Up(Vector3 _point) => _point.z * 15f / (15f - _point.y);

        // ---- the seaweed of copied powers (H1) -------------------------------------------------------------------

        private static IEnumerable<string> Draped => SeaweedDraper.Objects;

        [TestCaseSource(nameof(Draped))]
        public void Seaweed_LiesOnTheObject_AndNeverGoesThroughIt(string _name)
        {
            var _prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjectsDir}/{_name}.prefab");
            SeaweedStrands[] _strands = _prefab.GetComponentsInChildren<SeaweedStrands>(true);
            Assert.IsNotEmpty(_strands, "no seaweed: Tools > Props > Drape seaweed");
            Assert.IsTrue(_strands.All(_s => !_s.gameObject.activeSelf), "hidden until the power is a copy");
            Assert.AreEqual(0, SeaweedDraper.CountThrough(_prefab), "triangles of seaweed through the object: change its strands in SeaweedDraper.Plans");
        }

        [Test]
        public void EveryPowerObject_HasItsSeaweed()
        {
            foreach (string _guid in AssetDatabase.FindAssets("PowerObject_ t:Prefab", new[] { ObjectsDir }))
            {
                string _name = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(_guid));
                CollectionAssert.Contains(SeaweedDraper.Objects, _name, "a copied power wears seaweed: add its strands to SeaweedDraper.Plans");
            }
        }

        [Test]
        public void SlimeMark_ShowsTheSeaweed_WithoutCoatingIt()
        {
            _state = new PowerObjectState(1, true, true);
            var _cube = Spawn<ArcaneCubeActor>("PowerObject_ArcaneCube");
            var _coat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Powers/SingleUseSlimeCoat.mat");
            SingleUseSlimeMark.Apply(_cube.transform, _coat, null);
            var _seaweed = _cube.GetComponentInChildren<SeaweedStrands>(true);
            Assert.IsTrue(_seaweed.gameObject.activeSelf);
            Assert.AreEqual(1, _seaweed.GetComponent<Renderer>().sharedMaterials.Length, "seaweed is not coated");
            SingleUseSlimeMark.Remove(_cube.transform, _coat);
            Assert.IsFalse(_seaweed.gameObject.activeSelf);
        }
    }
}
