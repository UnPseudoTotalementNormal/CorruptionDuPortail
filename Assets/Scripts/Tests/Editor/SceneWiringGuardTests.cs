using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameLogic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Tests.Editor
{
    /// <summary>
    /// Story 6.2 / Epic 6 (D0) — guard #2 of the two-guards pillar
    /// (refactor-architecture-despaghetti.md §5). Guard #1 (<see cref="DiSeamNoLocatorGuardTests"/>)
    /// checks the TYPE (no locator left in source); this guard checks the BINDING: every injected
    /// [SerializeField] dependency of every migrated consumer is actually wired in GameScene (or a
    /// prefab), so a forgotten drag-drop fails CI deterministically instead of NRE-ing mid-game.
    ///
    /// MECHANISM CHOICE (recorded per story task 2): a field counts as an injected dependency iff
    /// it is serialized (public without [NonSerialized], or [SerializeField], walking base types)
    /// AND its type is, or derives from, a member of
    /// <see cref="DiSeamMigratedConsumers.InjectedManagerTypes"/>. Zero per-field maintenance:
    /// presentation refs (LightManager.mainLight : Light) are excluded automatically while
    /// LightManager.gameManager is covered.
    ///
    /// EDITOR-STATE CONTRACT: the guard EditMode-loads GameScene (no PlayMode boot) and restores
    /// the previous scene setup afterwards. It requires a SAVED editor state — if a titled scene
    /// has unsaved changes the guard fails with a clear message instead of silently discarding
    /// user work. (A dirty UNTITLED scratch scene cannot be told apart from earlier EditMode tests
    /// leaking GameObjects, so it is tolerated and discarded.)
    /// </summary>
    [Category("SceneWiringGuard")]
    public class SceneWiringGuardTests
    {
        private const string GameScenePath = "Assets/Scenes/GameScene.unity";

        private SceneSetup[] _previousSceneSetup;
        private bool _gameSceneOpened;

        [OneTimeSetUp]
        public void OpenGameScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isDirty && !string.IsNullOrEmpty(scene.path))
                {
                    Assert.Fail(
                        $"SceneWiringGuard requires a saved editor state, but '{scene.path}' has unsaved changes. " +
                        "Save (or discard) them and re-run — the guard must load GameScene without destroying work.");
                }
            }

            // Untitled scenes carry an empty path and cannot be restored by RestoreSceneManagerSetup.
            _previousSceneSetup = EditorSceneManager.GetSceneManagerSetup()
                .Where(setup => !string.IsNullOrEmpty(setup.path))
                .ToArray();

            EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            _gameSceneOpened = true;
        }

        [OneTimeTearDown]
        public void RestorePreviousScenes()
        {
            // Never leave GameScene open as a side effect of the test run.
            if (!_gameSceneOpened)
                return;

            if (_previousSceneSetup != null && _previousSceneSetup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(_previousSceneSetup);
            else
                EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        }

        // A sound left empty is silent without a word, and one that is no longer in the FMOD project too.
        [TestCase("_ringSound", "PhoneRing")]
        [TestCase("_pickUpSound", "PhonePickUp")]
        [TestCase("_hangUpSound", "PhoneHangUp")]
        [TestCase("_shelfOutSound", "PhoneShelfOut")]
        [TestCase("_shelfInSound", "PhoneShelfIn")]
        public void ThePhone_HasEachOfItsSounds(string _field, string _event)
        {
            var _phone = Object.FindAnyObjectByType<global::Presentation.InkCallPhone>(FindObjectsInactive.Include);
            Assert.IsNotNull(_phone, "No InkCallPhone in GameScene.");
            using var _object = new SerializedObject(_phone);
            SerializedProperty _guid = _object.FindProperty(_field).FindPropertyRelative("Guid");
            byte[] _bytes = Enumerable.Range(1, 4)
                .SelectMany(_i => BitConverter.GetBytes(_guid.FindPropertyRelative("Data" + _i).intValue)).ToArray();
            string _file = $"FMODProject/Corrupted/Metadata/Event/{new Guid(_bytes):B}.xml";
            FileAssert.Exists(_file, $"InkCallPhone.{_field} is not an event of the FMOD project.");
            StringAssert.Contains($"<value>{_event}</value>", System.IO.File.ReadAllText(_file));
        }

        [Test]
        public void MigratedConsumers_HaveAllInjectedFieldsWired()
        {
            // Guard #2 also covers SceneWiredOnly (the CompositionRoot): scene-wired types whose
            // injected [SerializeField] refs must be wired, but which are NOT no-locator consumers
            // (so they stay out of guard #1's set). See DiSeamMigratedConsumers.SceneWiredOnly.
            foreach (Type consumer in DiSeamMigratedConsumers.All.Concat(DiSeamMigratedConsumers.SceneWiredOnly))
            {
                Component[] instances = FindSceneInstances(consumer);
                if (instances.Length == 0)
                    instances = FindPrefabInstances(consumer);

                Assert.IsNotEmpty(instances,
                    $"No instance of migrated consumer {consumer.Name} found in {GameScenePath} nor in any prefab — " +
                    "a migrated consumer must exist somewhere, else the curated set is stale.");

                foreach (Component instance in instances)
                {
                    string[] unwired = FindUnwiredInjectedFields(instance);
                    CollectionAssert.IsEmpty(unwired,
                        $"{consumer.Name} on '{GetHierarchyPath(instance)}' has unwired injected dependenc(y/ies) " +
                        $"[{string.Join(", ", unwired)}] — wire it in the composition root (GameScene/prefab), " +
                        "see refactor-architecture-despaghetti.md §3 lane A.");
                }
            }
        }

        // T23 vote on the cats: the cat's pointer collider must sit on a layer both the seated reticle's world ray and a
        // free cursor's PhysicsRaycaster look at. It sat on Default while both looked at 3DPhysical only: no cat could be
        // voted for in the b25 playtest (2026-10-29), every click read "reticle.refused no-target".
        [Test]
        public void CatPointerTarget_IsOnTheLayersThePointersRaycast()
        {
            var avatar = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Avatars/PlayerAvatar.prefab");
            Assert.IsNotNull(avatar, "PlayerAvatar prefab not found.");
            var targets = avatar.GetComponentsInChildren<global::Avatars.CatPointerTarget>(true);
            Assert.IsNotEmpty(targets, "PlayerAvatar has no CatPointerTarget: cats cannot be voted for.");

            var reticles = Object.FindObjectsByType<global::Reticle.ReticleInteractor>(FindObjectsInactive.Include);
            Assert.IsNotEmpty(reticles, "No ReticleInteractor in GameScene.");
            var raycasters = Object.FindObjectsByType<UnityEngine.EventSystems.PhysicsRaycaster>(FindObjectsInactive.Include);
            Assert.IsNotEmpty(raycasters, "No PhysicsRaycaster in GameScene: a free cursor cannot point at a cat.");

            foreach (var target in targets)
            {
                int layer = target.gameObject.layer;
                string name = $"{target.name} (layer {LayerMask.LayerToName(layer)})";
                foreach (var reticle in reticles)
                {
                    int mask = new SerializedObject(reticle).FindProperty("_worldMask").intValue;
                    Assert.IsTrue((mask & (1 << layer)) != 0,
                        $"{name} is outside the reticle's world mask on {GetHierarchyPath(reticle)}: a seated click never reaches the cat.");
                }
                Assert.IsTrue(raycasters.Any(raycaster => (raycaster.eventMask.value & (1 << layer)) != 0),
                    $"{name} is outside every PhysicsRaycaster's event mask: a free cursor never reaches the cat.");
            }
        }

        // The card pinned on the right (the player whose role is guessed) sits at the edge of the table lamp's cone: it was
        // in the dark (Wouh, 2026-12-19). Its own lamp must hold the whole card, and touch neither the table's cards lifted
        // under it (Luma's second step) nor the fan of roles beside it.
        [Test]
        public void PinnedCardLight_LightsTheWholePinnedCard_AndNothingElse()
        {
            var picker = Object.FindAnyObjectByType<global::UI.BoardUI.CardPickerManager>(FindObjectsInactive.Include);
            Assert.IsNotNull(picker, "No CardPickerManager in GameScene.");
            var fields = new SerializedObject(picker);
            var light = fields.FindProperty("pinnedCardLight").objectReferenceValue as Light;
            var anchor = fields.FindProperty("pinnedCardRightAnchor").objectReferenceValue as Transform;
            Assert.IsNotNull(light, "CardPickerManager.pinnedCardLight is not wired: the pinned card is in the dark.");
            Assert.IsNotNull(anchor, "CardPickerManager.pinnedCardRightAnchor is not wired.");

            float AngleTo(Vector3 point) => Vector3.Angle(light.transform.forward, point - light.transform.position);
            float halfWidth = fields.FindProperty("rolePickerCardWidth").floatValue / 2f;
            float halfHeight = fields.FindProperty("rolePickerCardHeight").floatValue / 2f;
            foreach (int x in new[] { -1, 1 })
            foreach (int z in new[] { -1, 1 })
            {
                Vector3 corner = anchor.TransformPoint(new Vector3(x * halfWidth, 0f, z * halfHeight));
                Assert.Less(AngleTo(corner), light.innerSpotAngle / 2f, "A corner of the pinned card fades out of its lamp.");
                Assert.Less(Vector3.Distance(corner, light.transform.position), light.range, "A corner is out of its lamp's reach.");
            }

            var board = Object.FindAnyObjectByType<BoardManager>(FindObjectsInactive.Include);
            float lift = board.spawnCardPosition.localPosition.y + fields.FindProperty("characterPickerLiftHeight").floatValue;
            float liftedCard = board.transform.TransformPoint(new Vector3(0f, lift, 0f)).y;
            Assert.Greater(light.transform.position.y - liftedCard, light.range, "It reaches the table's lifted cards.");

            var fan = fields.FindProperty("rolePickerCenter").objectReferenceValue as Transform;
            float lastCard = fields.FindProperty("rolePickerPinnedOffsetX").floatValue
                             + fields.FindProperty("rolePickerPinnedMaxSpan").floatValue / 2f + halfWidth;
            Vector3 fanEdge = fan.parent.TransformPoint(fan.localPosition + new Vector3(lastCard, 0f, 0f));
            Assert.Greater(AngleTo(new Vector3(fanEdge.x, fanEdge.y, light.transform.position.z)), light.spotAngle / 2f,
                "It lights the last role card of the fan too.");
        }

        [Test]
        public void Guard_Bites_OnSyntheticUnwiredField()
        {
            // Proves the detection mechanism actually fires (story task 4, unit-level) — and ONLY
            // on injected manager fields: the presentation ref and the value field must stay out.
            var go = new GameObject("SceneWiringGuard_Synthetic") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var synthetic = go.AddComponent<SyntheticUnwiredConsumer>();

                string[] unwired = FindUnwiredInjectedFields(synthetic);

                CollectionAssert.Contains(unwired, "gameManager",
                    "The guard failed to flag a null injected manager field — the mechanism is broken.");
                Assert.AreEqual(1, unwired.Length,
                    "The guard must flag ONLY injected manager fields — it also flagged: " +
                    $"[{string.Join(", ", unwired)}].");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Guard_Bites_WhenRealConsumerFieldIsCleared_InMemory()
        {
            // Integration-level bite (story task 4): clear LightManager.gameManager on the real
            // GameScene instance IN MEMORY (raw reflection, never saved), watch the guard flag it,
            // restore.
            var lightManager = (LightManager)Object.FindFirstObjectByType(typeof(LightManager), FindObjectsInactive.Include);
            Assert.IsNotNull(lightManager, $"LightManager not found in {GameScenePath}.");

            FieldInfo field = typeof(LightManager).GetField("gameManager", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, "LightManager.gameManager field not found — was it renamed?");

            object original = field.GetValue(lightManager);
            try
            {
                field.SetValue(lightManager, null);
                CollectionAssert.Contains(FindUnwiredInjectedFields(lightManager), "gameManager",
                    "The guard failed to flag the deliberately-cleared LightManager.gameManager — the mechanism is broken.");
            }
            finally
            {
                field.SetValue(lightManager, original);
            }

            CollectionAssert.IsEmpty(FindUnwiredInjectedFields(lightManager),
                "LightManager must be fully wired again once the bite test restored the field.");
        }

        private static Component[] FindSceneInstances(Type consumer)
        {
            return Object.FindObjectsByType(consumer, FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Cast<Component>()
                .ToArray();
        }

        private static Component[] FindPrefabInstances(Type consumer)
        {
            return AssetDatabase.FindAssets("t:Prefab")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .Where(prefab => prefab != null)
                .SelectMany(prefab => prefab.GetComponentsInChildren(consumer, true))
                .ToArray();
        }

        // Pure field-check core, factored out so the bite tests can feed synthetic and
        // in-memory-mutated instances. Returns the names of the unwired injected dependencies.
        private static string[] FindUnwiredInjectedFields(Component component)
        {
            var unwired = new List<string>();
            foreach (FieldInfo field in GetSerializedFields(component.GetType()))
            {
                if (!IsInjectedManagerType(field.FieldType))
                    continue;

                // Unity null: a destroyed/"missing" reference must count as unwired, so compare
                // through the UnityEngine.Object == overload, never plain ReferenceEquals.
                var value = field.GetValue(component) as Object;
                if (value == null)
                    unwired.Add(field.Name);
            }

            return unwired.ToArray();
        }

        private static IEnumerable<FieldInfo> GetSerializedFields(Type type)
        {
            // DeclaredOnly per level, climbing BaseType: private fields of a base class are not
            // returned by a derived-type GetFields call.
            for (Type level = type; level != null && level != typeof(MonoBehaviour) && level != typeof(object); level = level.BaseType)
            {
                FieldInfo[] fields = level.GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

                foreach (FieldInfo field in fields)
                {
                    if (field.IsInitOnly)
                        continue; // Unity never serializes readonly fields.

                    bool serialized = field.IsPublic
                        ? !field.IsDefined(typeof(NonSerializedAttribute), false)
                        : field.IsDefined(typeof(SerializeField), false);

                    if (serialized)
                        yield return field;
                }
            }
        }

        private static bool IsInjectedManagerType(Type fieldType)
        {
            foreach (Type managerType in DiSeamMigratedConsumers.InjectedManagerTypes)
            {
                if (managerType.IsAssignableFrom(fieldType))
                    return true;
            }

            return false;
        }

        private static string GetHierarchyPath(Component component)
        {
            Transform node = component.transform;
            string path = node.name;
            while (node.parent != null)
            {
                node = node.parent;
                path = node.name + "/" + path;
            }

            return path;
        }

        // Deliberately-unwired synthetic consumer for the unit-level bite: gameManager must be
        // flagged; the presentation ref and the value field must not.
#pragma warning disable CS0169, CS0649 // fields intentionally unassigned, read via reflection only
        private sealed class SyntheticUnwiredConsumer : MonoBehaviour
        {
            [SerializeField] private GameManager gameManager;
            [SerializeField] private Light presentationRef;
            [SerializeField] private float tunable;
        }
#pragma warning restore CS0169, CS0649
    }
}
