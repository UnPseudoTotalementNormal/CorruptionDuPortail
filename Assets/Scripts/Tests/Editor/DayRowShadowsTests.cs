using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Board;
using Board.UI.VoteCanvas;
using NUnit.Framework;
using Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Tests.Editor
{
    /// <summary>
    /// The cards' shadow by day (maquettes ombre-cartes-jour v1 A3, Poyo 2026-12-26: « l'ombre est beaucoup trop forte sur
    /// les cartes »). It was the box of everything a card shows, "Moi" and the vote line included, over a black panel: a
    /// black block on the lit floor. It is now the card's body alone, and the panel only comes with the vote button.
    /// </summary>
    public class DayRowShadowsTests
    {
        private const string CardPath = "Assets/Prefabs/Card.prefab";
        private const float RowDistance = 2f;

        private GameObject _camera;
        private GameObject _host;
        private GameObject _card;

        [SetUp]
        public void SetUp()
        {
            _camera = new GameObject("Camera", typeof(Camera));
            _host = new GameObject("Rows");
            var _row = new GameObject("DayCardRow").transform;
            _row.SetParent(_camera.transform, false);
            _row.localPosition = new Vector3(0f, 0f, RowDistance);
            _row.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            _row.localScale = Vector3.one * 0.05f;
            _card = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CardPath), _row);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_camera);
            Object.DestroyImmediate(_host);
        }

        [Test]
        public void ACardsShadow_IsTheCardsBody_NotTheWordsAroundIt()
        {
            List<SoftShadowGraphic> _shadows = Draw();
            Assert.That(_shadows.Count, Is.GreaterThanOrEqualTo(2), "the edge and its soft end");
            Vector3 _body = Body().lossyScale;
            for (int _i = 0; _i < 2; _i++)
            {
                Vector2 _size = _shadows[_i].rectTransform.sizeDelta;
                Assert.That(_size.x / _size.y, Is.EqualTo(_body.x / _body.z).Within(0.03f), $"layer {_i}: the card's proportions");
            }
        }

        [Test]
        public void ACardsShadow_HasNoDirection()
        {
            List<SoftShadowGraphic> _shadows = Draw();
            Vector2 _first = _shadows[0].rectTransform.anchoredPosition;
            Vector2 _second = _shadows[1].rectTransform.anchoredPosition;
            Assert.That((_first - _second).magnitude, Is.LessThan(1e-4f), "the same all around the card (A3)");
        }

        [Test]
        public void TheVotePanel_IsClearAtRest_AndStillPointedAt()
        {
            Graphic _panel = Panel();
            Assert.That(_panel, Is.Not.Null, "VoteCanvas.panel is not wired in Card.prefab");
            Assert.That(_panel.color.a, Is.EqualTo(0f));
            Assert.That(_panel.raycastTarget, Is.True, "pointing at the vote line points at the card");
        }

        [Test]
        public void TheVotePanel_ComesWithTheVoteButtonOnly()
        {
            MethodInfo _set = typeof(VoteCanvas).GetMethod("SetPanelShown", BindingFlags.Instance | BindingFlags.NonPublic);
            VoteCanvas _vote = _card.GetComponentInChildren<VoteCanvas>(true);
            _set!.Invoke(_vote, new object[] { true });
            Assert.That(Panel().color.a, Is.GreaterThan(0.5f));
            _set.Invoke(_vote, new object[] { false });
            Assert.That(Panel().color.a, Is.EqualTo(0f));
        }

        private Transform Body() => _card.GetComponentsInChildren<Transform>(true).First(_t => _t.name == "3DModel");

        private Graphic Panel() => (Graphic)typeof(VoteCanvas).GetField("panel", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(_card.GetComponentInChildren<VoteCanvas>(true));

        // One frame of the shadows, the card in its row.
        private List<SoftShadowGraphic> Draw()
        {
            var _shadows = _host.AddComponent<DayRowShadows>();
            _shadows.Attach(_camera.GetComponent<Camera>(), RowDistance);
            _shadows.SetTargets(new List<Card> { _card.GetComponent<Card>() }, null, new List<RectTransform>());
            _shadows.Fade = 1f;
            typeof(DayRowShadows).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_shadows, null);
            return _camera.GetComponentsInChildren<SoftShadowGraphic>().Where(_s => _s.enabled).ToList();
        }
    }
}
