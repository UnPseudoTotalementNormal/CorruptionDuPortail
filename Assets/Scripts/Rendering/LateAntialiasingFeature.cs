using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Smooths the edges of the finished picture of the scene camera, after its post-processing. URP's own choices do not work
/// here: its FXAA only runs on the last camera of a stack without overlays, its SMAA runs before the tonemapping, and TAA is
/// refused by a camera stack. The MSAA stays useful with it (whiskers, chair edges), but its average is taken before the
/// tonemapping too: the lamp's light on the edge of the fur, five times brighter than white, stayed cut in stairs.
/// The overlay cameras (screen UI, tablet) are drawn after it and are not touched.
/// </summary>
[DisallowMultipleRendererFeature("Late Antialiasing")]
public class LateAntialiasingFeature : ScriptableRendererFeature
{
    [Tooltip("Hidden/CdP/Late Antialiasing, serialized so the build keeps it.")]
    [SerializeField] private Shader shader;
    [Range(0.01f, 0.2f), Tooltip("The smallest difference of brightness that counts as an edge.")]
    [SerializeField] private float edge = 0.045f;
    [Range(0f, 1f), Tooltip("How much details thinner than a pixel are softened (0 keeps every texture sharp).")]
    [SerializeField] private float thinDetails = 0.35f;

    private Material _material;
    private LateAntialiasingPass _pass;

    public override void Create()
    {
        if (shader == null) shader = Shader.Find("Hidden/CdP/Late Antialiasing");
        if (shader != null) _material = CoreUtils.CreateEngineMaterial(shader);
        _pass = new LateAntialiasingPass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        ref CameraData _camera = ref renderingData.cameraData;
        if (_material == null || _camera.renderType != CameraRenderType.Base || !_camera.postProcessEnabled
            || _camera.cameraType != CameraType.Game && _camera.cameraType != CameraType.SceneView) return;
        _pass.Setup(_material, edge, thinDetails);
        renderer.EnqueuePass(_pass);
    }

    protected override void Dispose(bool disposing) => CoreUtils.Destroy(_material);

    private class LateAntialiasingPass : ScriptableRenderPass
    {
        private static readonly int TexelId = Shader.PropertyToID("_LateAaTexel");
        private Material _material;
        private Vector4 _look;

        private class PassData
        {
            internal Material Material;
            internal TextureHandle Source;
            internal int Pass;
        }

        public void Setup(Material _late, float _edge, float _thin)
        {
            _material = _late;
            _look = new Vector4(0f, 0f, _edge, _thin);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var _resources = frameData.Get<UniversalResourceData>();
            if (_resources.isActiveTargetBackBuffer) return; // drawn straight to the screen: nothing to read back
            TextureHandle _screen = _resources.activeColorTexture;
            TextureDesc _desc = renderGraph.GetTextureDesc(_screen);
            _desc.msaaSamples = MSAASamples.None;
            _desc.depthBufferBits = DepthBits.None;
            _desc.clearBuffer = false;
            _desc.filterMode = FilterMode.Bilinear;
            _desc.name = "_LateAaSource";
            TextureHandle _copy = renderGraph.CreateTexture(_desc);
            _material.SetVector(TexelId, new Vector4(1f / _desc.width, 1f / _desc.height, _look.z, _look.w));
            // A copy then back into the same picture: the overlay cameras of the stack go on drawing into it.
            Draw(renderGraph, "Late AA Copy", _screen, _copy, 0);
            Draw(renderGraph, "Late AA", _copy, _screen, 1);
        }

        private void Draw(RenderGraph _graph, string _name, TextureHandle _source, TextureHandle _target, int _shaderPass)
        {
            using var _builder = _graph.AddRasterRenderPass<PassData>(_name, out var _data);
            _data.Material = _material;
            _data.Source = _source;
            _data.Pass = _shaderPass;
            _builder.UseTexture(_source);
            _builder.SetRenderAttachment(_target, 0);
            _builder.SetRenderFunc(static (PassData _d, RasterGraphContext _context) =>
                Blitter.BlitTexture(_context.cmd, _d.Source, new Vector4(1f, 1f, 0f, 0f), _d.Material, _d.Pass));
        }
    }
}
