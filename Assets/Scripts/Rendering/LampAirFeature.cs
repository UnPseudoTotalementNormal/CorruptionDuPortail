using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The air under the day's lamp (maquettes jolie-lumiere v1: L1 + V0, Poyo 2026-12-22): its light caught by the dust, cut by
/// the cats' ears, and the motes adrift in it. The air is worked out at a fraction of the screen's size and laid back over the
/// picture along its outlines, before what is see-through (names, bubbles, cards are never veiled) and before the bloom.
/// Everything it draws is set as globals by Game's <c>DayLamp</c> (<c>_LampAir…</c>): nothing runs while the lamp is out, nor
/// for the cameras stacked over the game's or the ones filming into a texture (the tablet's cat).
/// </summary>
[DisallowMultipleRendererFeature("Lamp Air")]
public class LampAirFeature : ScriptableRendererFeature
{
    private static readonly int LampId = Shader.PropertyToID("_DayLamp");
    private static readonly int ColourId = Shader.PropertyToID("_LampAirColour");
    private static readonly int StepsId = Shader.PropertyToID("_LampAirSteps");

    // 1 while Game's DayTableTransition takes the day's last picture into a texture: the glow belongs to it.
    private static readonly int PictureId = Shader.PropertyToID("_LampAirInPicture");

    /// <summary>Also for a camera filming into a texture (editor stills). Never in the game.</summary>
    public static bool IntoTextures { get; set; }

    [SerializeField, Tooltip("Hidden/CdP/Lamp Air. Serialized so the player build keeps it.")]
    private Shader shader;
    [SerializeField] private RenderPassEvent injectionPoint = RenderPassEvent.BeforeRenderingTransparents;

    private Material _material;
    private Texture3D _noise;
    private LampAirPass _pass;

    public override void Create()
    {
        if (shader == null)
        {
            shader = Shader.Find("Hidden/CdP/Lamp Air");
        }
        if (shader != null && _material == null)
        {
            _material = CoreUtils.CreateEngineMaterial(shader);
        }
        if (_noise == null)
        {
            _noise = NewNoise();
        }
        _pass = new LampAirPass { renderPassEvent = injectionPoint };
        _pass.ConfigureInput(ScriptableRenderPassInput.Depth);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        CameraData _camera = renderingData.cameraData;
        // A mask of 0 = the game's own camera while the free camera films over it: never the effect twice.
        if (_material == null || Shader.GetGlobalVector(LampId).w <= 0.001f || _camera.renderType != CameraRenderType.Base
            || _camera.camera.cullingMask == 0
            || _camera.cameraType != CameraType.Game && _camera.cameraType != CameraType.SceneView
            || _camera.camera.targetTexture != null && !IntoTextures && Shader.GetGlobalFloat(PictureId) < 0.5f
            && _camera.cameraType == CameraType.Game)
        {
            return;
        }
        _pass.Setup(_material, _noise);
        renderer.EnqueuePass(_pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(_material);
        CoreUtils.Destroy(_noise);
        _material = null;
        _noise = null;
    }

    // Soft lumps that repeat: random values on a grid, blurred across its edges.
    private static Texture3D NewNoise()
    {
        const int size = 32;
        var _random = new System.Random(4);
        var _coarse = new float[size * size * size];
        for (int _octave = 0; _octave < 3; _octave++)
        {
            int _cells = 4 << _octave;
            float _strength = _octave == 0 ? 0.57f : _octave == 1 ? 0.29f : 0.14f;
            var _grid = new float[_cells * _cells * _cells];
            for (int _i = 0; _i < _grid.Length; _i++) _grid[_i] = (float)_random.NextDouble();
            for (int _z = 0; _z < size; _z++)
            {
                for (int _y = 0; _y < size; _y++)
                {
                    for (int _x = 0; _x < size; _x++)
                    {
                        _coarse[_x + size * (_y + size * _z)] += _strength * Smooth(_grid, _cells,
                            _x * _cells / (float)size, _y * _cells / (float)size, _z * _cells / (float)size);
                    }
                }
            }
        }
        var _pixels = new byte[_coarse.Length];
        for (int _i = 0; _i < _pixels.Length; _i++) _pixels[_i] = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(_coarse[_i]));
        var _texture = new Texture3D(size, size, size, GraphicsFormat.R8_UNorm, TextureCreationFlags.None)
        {
            name = "Lamp Air Noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave,
        };
        _texture.SetPixelData(_pixels, 0);
        _texture.Apply(false, true);
        return _texture;
    }

    private static float Smooth(float[] _grid, int _cells, float _x, float _y, float _z)
    {
        int _x0 = (int)_x, _y0 = (int)_y, _z0 = (int)_z;
        float _tx = Ease(_x - _x0), _ty = Ease(_y - _y0), _tz = Ease(_z - _z0);
        float At(int _a, int _b, int _c) => _grid[_a % _cells + _cells * (_b % _cells + _cells * (_c % _cells))];
        float _low = Mathf.Lerp(Mathf.Lerp(At(_x0, _y0, _z0), At(_x0 + 1, _y0, _z0), _tx),
            Mathf.Lerp(At(_x0, _y0 + 1, _z0), At(_x0 + 1, _y0 + 1, _z0), _tx), _ty);
        float _high = Mathf.Lerp(Mathf.Lerp(At(_x0, _y0, _z0 + 1), At(_x0 + 1, _y0, _z0 + 1), _tx),
            Mathf.Lerp(At(_x0, _y0 + 1, _z0 + 1), At(_x0 + 1, _y0 + 1, _z0 + 1), _tx), _ty);
        return Mathf.Lerp(_low, _high, _tz);
    }

    private static float Ease(float _t) => _t * _t * (3f - 2f * _t);

    private class LampAirPass : ScriptableRenderPass
    {
        private const int AirPass = 0;
        private const int OverPass = 1;
        private const int DustPass = 2;

        private static readonly int ShadowId = Shader.PropertyToID("_LampAirShadow");
        private static readonly int SizeId = Shader.PropertyToID("_LampAirSize");
        private static readonly int NoiseId = Shader.PropertyToID("_LampAirNoise");

        private Material _material;

        public void Setup(Material _airMaterial, Texture3D _airNoise)
        {
            _material = _airMaterial;
            _material.SetTexture(NoiseId, _airNoise);
        }

        private class Data
        {
            internal Material Material;
            internal TextureHandle Air;
            internal float Shadow;
            internal Vector4 Size;
            internal int Motes;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var _resources = frameData.Get<UniversalResourceData>();
            var _lights = frameData.Get<UniversalLightData>();
            if (_resources.isActiveTargetBackBuffer || !_resources.cameraDepthTexture.IsValid())
            {
                return;
            }

            float _shadow = ShadowIndex(_lights);
            // x steps (0 = no air at all), y how many times smaller than the screen
            Vector4 _detail = Shader.GetGlobalVector(StepsId);
            int _steps = Mathf.RoundToInt(_detail.x);
            int _part = Mathf.Max(1, Mathf.RoundToInt(_detail.y));
            int _motes = Mathf.RoundToInt(Shader.GetGlobalVector(ColourId).w);

            TextureHandle _air = TextureHandle.nullHandle;
            TextureDesc _screen = renderGraph.GetTextureDesc(_resources.activeColorTexture);
            int _width = Mathf.Max(1, _screen.width / _part), _height = Mathf.Max(1, _screen.height / _part);
            if (_steps > 0)
            {
                _air = renderGraph.CreateTexture(new TextureDesc(_width, _height)
                {
                    colorFormat = GraphicsFormat.R16G16_SFloat, clearBuffer = false, filterMode = FilterMode.Point, // light, distance
                    wrapMode = TextureWrapMode.Clamp, name = "_LampAir",
                });
                using var _builder = renderGraph.AddRasterRenderPass<Data>("Lamp Air", out Data _data);
                Fill(_data, _shadow, default, 0);
                _builder.SetRenderAttachment(_air, 0);
                Read(_builder, _resources);
                _builder.AllowGlobalStateModification(true);
                _builder.SetRenderFunc((Data _d, RasterGraphContext _context) =>
                {
                    _context.cmd.SetGlobalFloat(ShadowId, _d.Shadow);
                    Blitter.BlitTexture(_context.cmd, new Vector4(1f, 1f, 0f, 0f), _d.Material, AirPass);
                });
            }

            if (_steps <= 0 && _motes <= 0)
            {
                return;
            }
            using (var _builder = renderGraph.AddRasterRenderPass<Data>("Lamp Air Over", out Data _data))
            {
                Fill(_data, _shadow, new Vector4(1f / _width, 1f / _height, _width, _height), _motes);
                _data.Air = _air;
                _builder.SetRenderAttachment(_resources.activeColorTexture, 0);
                if (_air.IsValid())
                {
                    _builder.UseTexture(_air);
                }
                Read(_builder, _resources);
                _builder.AllowGlobalStateModification(true);
                _builder.SetRenderFunc((Data _d, RasterGraphContext _context) =>
                {
                    _context.cmd.SetGlobalFloat(ShadowId, _d.Shadow);
                    if (_d.Air.IsValid())
                    {
                        _context.cmd.SetGlobalVector(SizeId, _d.Size);
                        Blitter.BlitTexture(_context.cmd, _d.Air, new Vector4(1f, 1f, 0f, 0f), _d.Material, OverPass);
                    }
                    if (_d.Motes > 0)
                    {
                        _context.cmd.DrawProcedural(Matrix4x4.identity, _d.Material, DustPass, MeshTopology.Triangles, 6 * _d.Motes);
                    }
                });
            }
        }

        private void Fill(Data _data, float _shadow, Vector4 _size, int _motes)
        {
            _data.Material = _material;
            _data.Shadow = _shadow;
            _data.Size = _size;
            _data.Motes = _motes;
        }

        private static void Read(IRasterRenderGraphBuilder _builder, UniversalResourceData _resources)
        {
            _builder.UseTexture(_resources.cameraDepthTexture);
            if (_resources.additionalShadowsTexture.IsValid())
            {
                _builder.UseTexture(_resources.additionalShadowsTexture);
            }
        }

        // Where URP keeps the lamp this frame (found by its place): that is its shadow map. -1: it throws none.
        private static float ShadowIndex(UniversalLightData _lights)
        {
            Vector3 _lamp = Shader.GetGlobalVector(LampId);
            int _index = 0;
            for (int _i = 0; _i < _lights.visibleLights.Length; _i++)
            {
                if (_i == _lights.mainLightIndex)
                {
                    continue;
                }
                VisibleLight _visible = _lights.visibleLights[_i];
                if (_visible.lightType == LightType.Spot && ((Vector3)_visible.localToWorldMatrix.GetColumn(3) - _lamp).sqrMagnitude < 1e-4f
                    && _visible.light != null && _visible.light.shadows != LightShadows.None)
                {
                    return _index;
                }
                _index++;
            }
            return -1f;
        }
    }
}
