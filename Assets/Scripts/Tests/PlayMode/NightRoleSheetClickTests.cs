#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UI.RoleBook;
using UI.RoleCard;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.UIElements;

namespace Tests.PlayMode
{
    /// <summary>
    /// The role on the right of the screen at night: a click on one of its red words opens the role book (Poyo, 2026-12-26:
    /// « le texte fait rien quand on clique dessus »). The words answered the hover and never the click. The real sheet, its
    /// real backdrop (drawn behind everything), the real event system and a virtual mouse: a call to the handler would have
    /// passed all along.
    /// </summary>
    public class NightRoleSheetClickTests
    {
        private readonly List<GameObject> _created = new();
        private readonly List<string> _asked = new();
        private Unpseudo.Autoplay.AutoplayVirtualInput _mouse;
        private NightRoleSheetBackdrop _backdrop;
        private UIDocument _document;
        private Camera _camera;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _asked.Clear();
            RoleSheetKeywords.BookWordRequested += OnAsked;
            _mouse = Unpseudo.Autoplay.AutoplayVirtualInput.Install();
            // The editor drops the pointer's events while its Game view has no focus (batchmode: never). On the settings the
            // virtual mouse put in place, given back with it.
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Make("EventSystem").AddComponent<EventSystem>().gameObject.AddComponent<InputSystemUIInputModule>();

            _document = Make("Sheet").AddComponent<UIDocument>();
            _document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/PanelSettings/PS_ScreenOverlay.asset");
            _document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Screens/NightRoleSheet/NightRoleSheet.uxml");
            _camera = Make("Camera").AddComponent<Camera>();
            var frost = Make("Frost").AddComponent<CanvasGroup>();
            frost.alpha = 0f;
            _backdrop = new NightRoleSheetBackdrop(_document, _camera, Shader.Find("UI/Premultiplied"), frost);
            _backdrop.Install();

            VisualElement root = _document.rootVisualElement.Q("night-role");
            root.RemoveFromClassList("night-role--off");
            var words = new RoleSheetKeywords(root, root.Q("night-role-sheet"), "night-sheet");
            root.Q("night-role-kit").Add(words.Text("Si ce joueur est enchaîné, elle gagne.", 22f, false, false));
            for (int i = 0; i < 40; i++) yield return null; // laid out, and the sheet's fade over
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            RoleSheetKeywords.BookWordRequested -= OnAsked;
            _backdrop?.Uninstall();
            _mouse?.Dispose();
            foreach (GameObject go in _created) Object.Destroy(go);
            _created.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClickOnARedWord_AsksTheBookForIt()
        {
            yield return _mouse.MoveTo(WordOnScreen(), 0.1f);
            Assert.That(Card().resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "the hover shows the word's card");

            yield return HandClick();

            Assert.That(_asked, Is.EqualTo(new[] { "enchaine/night-sheet" }), "the click opens the book");
        }

        [UnityTest]
        public IEnumerator SomethingDrawnOverTheWord_KeepsTheClick()
        {
            FullScreenCanvas(null, 0);
            yield return null;

            yield return _mouse.MoveTo(WordOnScreen(), 0.1f);
            yield return HandClick();

            Assert.That(_asked, Is.Empty);
        }

        // The invisible background of the power bar lies on the table: drawn before the sheet, it took its clicks all the same.
        [UnityTest]
        public IEnumerator SomethingOnTheTable_UnderTheSheet_LeavesItTheClick()
        {
            FullScreenCanvas(_camera, LayerMask.NameToLayer("UI"));
            yield return null;

            yield return _mouse.MoveTo(WordOnScreen(), 0.1f);
            yield return HandClick();

            Assert.That(_asked, Is.EqualTo(new[] { "enchaine/night-sheet" }));
        }

        [UnityTest]
        public IEnumerator TheTablet_DrawnByItsOwnCamera_KeepsTheClick()
        {
            _camera.cullingMask &= ~(1 << LayerMask.NameToLayer("Phone"));
            FullScreenCanvas(_camera, LayerMask.NameToLayer("Phone"));
            yield return null;

            yield return _mouse.MoveTo(WordOnScreen(), 0.1f);
            yield return HandClick();

            Assert.That(_asked, Is.Empty);
        }

        private void FullScreenCanvas(Camera camera, int layer)
        {
            var canvas = Make("Canvas").AddComponent<Canvas>();
            canvas.renderMode = camera == null ? RenderMode.ScreenSpaceOverlay : RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.gameObject.AddComponent<GraphicRaycaster>();
            var image = new GameObject("Image", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
            image.transform.SetParent(canvas.transform, false);
            image.gameObject.layer = canvas.gameObject.layer = layer;
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
        }

        // A hand holds the button for several frames.
        private IEnumerator HandClick()
        {
            yield return _mouse.LeftDown();
            for (int i = 0; i < 6; i++) yield return null;
            yield return _mouse.LeftUp();
            yield return null;
        }

        private VisualElement Card() => _document.rootVisualElement.Q("night-sheet-keyword-card");

        private Vector2 WordOnScreen()
        {
            VisualElement word = _document.rootVisualElement.Q(className: RoleBookTextFlow.KeywordClass);
            Assert.That(word, Is.Not.Null, "a red word on the sheet");
            float scale = Screen.width / word.panel.visualTree.layout.width;
            Vector2 centre = word.worldBound.center * scale;
            return new Vector2(centre.x, Screen.height - centre.y);
        }

        private void OnAsked(string word, string sheet) => _asked.Add(word + "/" + sheet);

        private GameObject Make(string name)
        {
            var go = new GameObject(name);
            _created.Add(go);
            return go;
        }
    }
}
#endif
