using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Presentation;
using UI.RoleCard;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Tests.Editor
{
    /// <summary>
    /// Interface glued to the screen is drawn in front of nothing but the 3D world (Poyo, 2026-12-16): the night role sheet
    /// under the selection blur, the cards to pick and the pause menu; the day's cork never under the vote candle's flame.
    /// The ScreenUI layer has its own passes after the world's (and before the blur's capture), the sheet goes there.
    /// </summary>
    [Category("Rendering")]
    public class ScreenUiLayerTests
    {
        private static readonly string[] RendererPaths = { "Assets/Settings/PC_Renderer.asset", "Assets/Settings/PC_Normal_Renderer.asset", "Assets/Settings/PC_Light_Renderer.asset", "Assets/Settings/Mobile_Renderer.asset" };

        private readonly List<Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created) if (o != null) Object.DestroyImmediate(o);
            _created.Clear();
        }

        [Test]
        public void Layer_Exists()
        {
            Assert.That(ScreenUiLayer.Index, Is.EqualTo(12));
        }

        [Test]
        public void Renderers_DrawScreenUi_AfterTheWorldAndOutlines_BeforeTheBlurCapture([ValueSource(nameof(RendererPaths))] string path)
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            Assert.That(data, Is.Not.Null, path);
            int bit = 1 << ScreenUiLayer.Index;
            Assert.That(data.opaqueLayerMask.value & bit, Is.Zero, "the world's opaque pass must leave ScreenUI out");
            Assert.That(data.transparentLayerMask.value & bit, Is.Zero, "the world's transparent pass must leave ScreenUI out");

            List<string> names = data.rendererFeatures.Select(f => f != null ? f.name : "null").ToList();
            int outline = names.IndexOf("Outline");
            int opaque = names.IndexOf("ScreenUIOpaque");
            int transparent = names.IndexOf("ScreenUI");
            int capture = names.IndexOf("BackgroundCaptureFeature");
            Assert.That(opaque, Is.GreaterThan(outline), string.Join(",", names));
            Assert.That(transparent, Is.GreaterThan(opaque), string.Join(",", names));
            Assert.That(capture, Is.GreaterThan(transparent), string.Join(",", names));

            foreach (int i in new[] { opaque, transparent })
            {
                var pass = (RenderObjects)data.rendererFeatures[i];
                Assert.That(pass.isActive, Is.True, names[i]);
                Assert.That(pass.settings.Event, Is.EqualTo(RenderPassEvent.BeforeRenderingPostProcessing), names[i]);
                Assert.That(pass.settings.filterSettings.LayerMask.value, Is.EqualTo(bit), names[i]);
            }
            Assert.That(((RenderObjects)data.rendererFeatures[opaque]).settings.filterSettings.RenderQueueType, Is.EqualTo(RenderQueueType.Opaque));
            Assert.That(((RenderObjects)data.rendererFeatures[transparent]).settings.filterSettings.RenderQueueType, Is.EqualTo(RenderQueueType.Transparent));
        }

        [Test]
        public void Apply_MovesTheTree_KeepsALiftedCard_Restore_GivesLayersBack()
        {
            int aboveBlur = LayerMask.NameToLayer("AboveBlur");
            var root = Make("Root", 0);
            var child = Make("Child", 5);
            child.transform.SetParent(root.transform);
            var lifted = Make("Lifted", aboveBlur);
            lifted.transform.SetParent(root.transform);
            var originals = new Dictionary<GameObject, int>();

            Assert.That(ScreenUiLayer.Apply(root.transform, originals, aboveBlur), Is.EqualTo(2));
            Assert.That(root.layer, Is.EqualTo(ScreenUiLayer.Index));
            Assert.That(child.layer, Is.EqualTo(ScreenUiLayer.Index));
            Assert.That(lifted.layer, Is.EqualTo(aboveBlur));

            // A child added during the day joins on the next call.
            var late = Make("Late", 0);
            late.transform.SetParent(root.transform);
            Assert.That(ScreenUiLayer.Apply(root.transform, originals, aboveBlur), Is.EqualTo(1));

            Assert.That(ScreenUiLayer.Restore(originals), Is.EqualTo(3));
            Assert.That(root.layer, Is.EqualTo(0));
            Assert.That(child.layer, Is.EqualTo(5));
            Assert.That(late.layer, Is.EqualTo(0));
            Assert.That(originals, Is.Empty);
        }

        [Test]
        public void NightSheet_IsDrawnByTheSceneCamera_FirstOfScreenUi_AndCoveredByTheBlur()
        {
            var source = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/PanelSettings/PS_ScreenOverlay.asset");
            var host = Make("Sheet", 0);
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = source;
            var camera = Make("Camera", 0).AddComponent<Camera>();
            var frost = Make("Frost", 0).AddComponent<CanvasGroup>();
            frost.alpha = 0f;
            Shader shader = Shader.Find("UI/Premultiplied");
            Assert.That(shader, Is.Not.Null, "UI/Premultiplied shader");

            var backdrop = new NightRoleSheetBackdrop(document, camera, shader, frost);
            backdrop.Install();
            try
            {
                Assert.That(backdrop.IsInstalled, Is.True);
                Assert.That(document.panelSettings, Is.Not.SameAs(source), "a clone: the shared screen panel stays on top");
                Assert.That(document.panelSettings.targetTexture, Is.SameAs(backdrop.Texture));
                Assert.That(document.panelSettings.sortingOrder, Is.EqualTo(NightRoleSheetBackdrop.PanelSortingOrder));
                Canvas canvas = backdrop.Canvas;
                Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceCamera));
                Assert.That(canvas.worldCamera, Is.SameAs(camera));
                Assert.That(canvas.gameObject.layer, Is.EqualTo(ScreenUiLayer.Index));
                Assert.That(canvas.sortingOrder, Is.EqualTo(NightRoleSheetBackdrop.CanvasSortingOrder));

                Assert.That(backdrop.BlockedReason(new Vector2(10f, 10f)), Is.Null, "nothing over it");
                frost.alpha = 1f;
                Assert.That(backdrop.BlockedReason(new Vector2(11f, 10f)), Is.EqualTo("blur"));
            }
            finally
            {
                backdrop.Uninstall();
            }
            Assert.That(document.panelSettings, Is.SameAs(source), "the wired panel is given back");
            Assert.That(backdrop.Canvas, Is.Null);
        }

        private GameObject Make(string name, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            _created.Add(go);
            return go;
        }
    }
}
