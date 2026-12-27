using System.Collections.Generic;
using Board.CardComponents;
using NUnit.Framework;
using Presentation.Chains;
using UnityEditor;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// The 3D chains of a chained player's card (maquettes enchainement v5: Q2): on at once on a card that shows up chained,
    /// kept for the moment the cat holds it otherwise, never lost when that moment is cut short.
    /// </summary>
    public class CardChainsTests
    {
        private const string CardPath = "Assets/Prefabs/Card.prefab";

        private GameObject _object;
        private MeshRenderer _renderer;
        private CardChains _chains;

        [SetUp]
        public void SetUp()
        {
            _object = new GameObject("CardChains");
            _renderer = _object.AddComponent<MeshRenderer>();
            _chains = _object.AddComponent<CardChains>();
            var _serialized = new SerializedObject(_chains);
            _serialized.FindProperty("_renderer").objectReferenceValue = _renderer;
            _serialized.ApplyModifiedPropertiesWithoutUndo();
            _chains.SetChained(false, true);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_object);

        [Test]
        public void ACardThatShowsUpChained_HasThemAtOnce_AndLosesThemWithTheState()
        {
            _chains.SetChained(true, true);
            Assert.That(_renderer.enabled, Is.True);
            _chains.SetChained(false, true);
            Assert.That(_renderer.enabled, Is.False);
        }

        [Test]
        public void ChainedInGame_TheyWaitForTheMoment()
        {
            _chains.SetChained(true, false);
            Assert.That(_renderer.enabled, Is.False, "not before the cat holds the card");
            _chains.Hold();
            Assert.That(_renderer.enabled, Is.False);
            _chains.Wind();
            Assert.That(_renderer.enabled, Is.True);
        }

        [Test]
        public void TheMomentAnnouncedBeforeTheState_StillWaits()
        {
            _chains.Hold();
            _chains.SetChained(true, false);
            Assert.That(_renderer.enabled, Is.False);
            _chains.SetChained(true, true); // the card is set up again meanwhile
            Assert.That(_renderer.enabled, Is.False);
        }

        [Test]
        public void AMomentCutShort_LeavesTheCardItsChains()
        {
            _chains.Hold();
            _chains.SetChained(true, false);
            _chains.Finish();
            Assert.That(_renderer.enabled, Is.True);
        }

        [Test]
        public void TheCardPrefab_WearsThem_InsteadOfTheFlatDrawing()
        {
            GameObject _card = AssetDatabase.LoadAssetAtPath<GameObject>(CardPath);
            var _visuals = _card.GetComponent<CardVisualComponents>();
            Assert.That(_visuals.cardChains, Is.Not.Null, "Tools > Chains > Rebuild the card's chains");
            Assert.That(_card.transform.Find("Displacer/Pivot/Scaler/FrontCanvas/ChainedParent"), Is.Null);

            Mesh _mesh = _visuals.cardChains.GetComponent<MeshFilter>().sharedMesh;
            var _orders = new List<Vector2>();
            var _middles = new List<Vector3>();
            _mesh.GetUVs(1, _orders);
            _mesh.GetUVs(2, _middles);
            Assert.That(_orders.Count, Is.EqualTo(_mesh.vertexCount), "when each link comes");
            Assert.That(_middles.Count, Is.EqualTo(_mesh.vertexCount), "where it grows from");
            Assert.That(_orders.TrueForAll(_o => _o.x >= 0f && _o.x <= 1f), Is.True);
            Assert.That(_visuals.cardChains.GetComponent<MeshRenderer>().sharedMaterial.shader.name, Is.EqualTo("Corruption/Card Chain"));

            // Round the card, and close to it: its own half size is 3.15 x 4.4.
            Assert.That(_mesh.bounds.extents.x, Is.InRange(3.2f, 3.9f));
            Assert.That(_mesh.bounds.min.y, Is.LessThan(-0.1f), "on its back too");
        }
    }
}
