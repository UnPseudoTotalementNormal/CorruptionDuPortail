using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Presentation
{
    /// <summary>
    /// The shadow of a small piece of UI in its own shape (the day's counters: an icon and a number with nothing behind
    /// them). A rectangle under something see-through reads as an opaque black box once the room is lit (Poyo,
    /// 2026-12-23): here the shadow follows the icon and the digits, as in the voted mockup (ui-jour-ombre v2 O6, a CSS
    /// drop-shadow), over a soft veil that darkens the room just enough to read the number. Baked into a small texture
    /// when what is drawn changes, not every frame.
    /// </summary>
    public sealed class ShapeShadow : IDisposable
    {
        // In screen pixels of a 900-pixel-high screen, each one cast by the shape and the shadows before it. The voted offsets
        // and blurs, about half as strong: on the lit floor their full strength was a black blot around the icon.
        private static readonly (float down, float blur, float alpha)[] Drops =
        {
            (0f, 5f, 0.8f),   // the halo, tight, all around
            (16f, 12f, 0.5f), // the shadow falling under it
            (34f, 30f, 0.4f), // and its wide soft end
        };
        private const float VeilBlur = 26f;
        private const float VeilGain = 20f;      // how fast it reaches its full strength: thin digits get as much of it as the icon
        private const float VeilStrength = 0.7f; // never opaque: the room stays visible through it
        private const float SideMargin = 60f;
        private const float BottomMargin = 100f;
        private const float TexelsPerPixel = 1f;

        private const int ImagePass = 0, TextPass = 1, BlurPass = 2, OverPass = 3, FinalPass = 4;
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int AxisId = Shader.PropertyToID("_Axis");
        private static readonly int ShiftId = Shader.PropertyToID("_Shift");
        private static readonly int SigmaId = Shader.PropertyToID("_Sigma");
        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private static readonly int VeilId = Shader.PropertyToID("_Veil");
        private static readonly int VeilGainId = Shader.PropertyToID("_VeilGain");
        private static readonly int VeilStrengthId = Shader.PropertyToID("_VeilStrength");
        private static readonly int GammaId = Shader.PropertyToID("_Gamma");

        private readonly RectTransform _root;
        private readonly Graphic[] _parts;
        private readonly Material _material;
        private readonly float _pixel; // one of the 900 screen pixels, in the root's units
        private RenderTexture _texture;
        private int _seen;
        private int _baked;

        /// <param name="_shapeRoot">What casts the shadow.</param>
        /// <param name="_shapeParts">Its graphics, direct children of the root.</param>
        /// <param name="_bakeShader">Hidden/UI/ShapeShadowBake.</param>
        /// <param name="_unitsPerPixel">Size of one pixel of a 900-pixel-high screen in the root's units, once in place.</param>
        public ShapeShadow(RectTransform _shapeRoot, Graphic[] _shapeParts, Shader _bakeShader, float _unitsPerPixel)
        {
            _root = _shapeRoot;
            _parts = _shapeParts;
            _pixel = _unitsPerPixel;
            _material = new Material(_bakeShader) { hideFlags = HideFlags.HideAndDontSave };
        }

        public Transform Root => _root;

        /// <summary>The shadow, black with its strength in alpha; null until something was drawn.</summary>
        public Texture Texture => _texture;

        /// <summary>What the texture covers, in the root's local space.</summary>
        public Rect Region
        {
            get
            {
                Rect _r = _root.rect;
                float _side = SideMargin * _pixel;
                return Rect.MinMaxRect(_r.xMin - _side, _r.yMin - BottomMargin * _pixel, _r.xMax + _side, _r.yMax + _side);
            }
        }

        /// <summary>Whether something of the shape shows now.</summary>
        public bool Visible
        {
            get
            {
                foreach (Graphic _part in _parts) if (Shows(_part)) return true;
                return false;
            }
        }

        /// <summary>Call each frame: bakes the shadow again when the shape changed (another number, another icon). True when it did.</summary>
        public bool Refresh()
        {
            int _now = Signature();
            bool _lost = _texture != null && !_texture.IsCreated();
            if (_now == _baked && !_lost) return false;
            if (_now != _seen)
            {
                // The canvas builds the changed graphic's mesh at the end of this frame: bake it on the next one.
                _seen = _now;
                return false;
            }
            if (!Bake()) return false;
            _baked = _now;
            return true;
        }

        private static bool Shows(Graphic _part) =>
            _part != null && _part.isActiveAndEnabled && _part.color.a >= 0.05f;

        private int Signature()
        {
            var _hash = new HashCode();
            _hash.Add(1); // never the 0 of "nothing baked"
            foreach (Graphic _part in _parts)
            {
                bool _shows = Shows(_part);
                _hash.Add(_shows);
                if (!_shows) continue;
                if (_part is TMP_Text _text) _hash.Add(_text.text);
                else if (_part is Image _image) _hash.Add(_image.overrideSprite);
                else _hash.Add(_part.mainTexture);
            }
            return _hash.ToHashCode();
        }

        private bool Bake()
        {
            Rect _region = Region;
            int _width = Mathf.Clamp(Mathf.CeilToInt(_region.width / _pixel * TexelsPerPixel), 8, 1024);
            int _height = Mathf.Clamp(Mathf.CeilToInt(_region.height / _pixel * TexelsPerPixel), 8, 1024);
            if (_texture == null)
            {
                _texture = new RenderTexture(_width, _height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                {
                    name = "ShapeShadow " + _root.name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }
            RenderTextureFormat _format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            RenderTexture _shape = Temporary(_width, _height, _format), _sum = Temporary(_width, _height, _format);
            RenderTexture _half = Temporary(_width, _height, _format), _blurred = Temporary(_width, _height, _format);

            using var _cmd = new CommandBuffer { name = "ShapeShadow" };
            _cmd.SetRenderTarget(_shape);
            _cmd.ClearRenderTarget(false, true, Color.clear);
            _cmd.SetViewProjectionMatrices(Matrix4x4.identity,
                Matrix4x4.Ortho(_region.xMin, _region.xMax, _region.yMin, _region.yMax, -100f, 100f));
            var _meshes = new List<Mesh>();
            foreach (Graphic _part in _parts)
            {
                if (!Shows(_part)) continue;
                Mesh _built = _part.canvasRenderer.GetMesh();
                Texture _source = _part is TMP_Text _text ? _text.fontSharedMaterial.mainTexture : _part.mainTexture;
                if (_built == null || _built.vertexCount == 0 || _source == null) continue;
                Mesh _mesh = Drawable(_built);
                _meshes.Add(_mesh);
                var _block = new MaterialPropertyBlock();
                _block.SetTexture(MainTexId, _source);
                Transform _t = _part.transform;
                _cmd.DrawMesh(_mesh, Matrix4x4.TRS(_t.localPosition, _t.localRotation, _t.localScale), _material, 0,
                    _part is TMP_Text ? TextPass : ImagePass, _block);
            }
            if (_meshes.Count > 0)
            {
                _cmd.Blit(_shape, _sum);
                foreach (var _drop in Drops)
                {
                    Blur(_cmd, _sum, _half, _blurred, _drop.blur, _drop.down, _width, _height);
                    _cmd.SetGlobalFloat(StrengthId, _drop.alpha);
                    _cmd.Blit(_blurred, _sum, _material, OverPass);
                }
                Blur(_cmd, _shape, _half, _blurred, VeilBlur, 0f, _width, _height);
                _cmd.SetGlobalTexture(VeilId, _blurred);
                _cmd.SetGlobalFloat(VeilGainId, VeilGain);
                _cmd.SetGlobalFloat(VeilStrengthId, VeilStrength);
                _cmd.SetGlobalFloat(GammaId, QualitySettings.activeColorSpace == ColorSpace.Linear ? 2.2f : 1f);
                _cmd.Blit(_sum, _texture, _material, FinalPass);
                Graphics.ExecuteCommandBuffer(_cmd);
            }
            foreach (Mesh _mesh in _meshes) Destroy(_mesh);
            RenderTexture.ReleaseTemporary(_shape);
            RenderTexture.ReleaseTemporary(_sum);
            RenderTexture.ReleaseTemporary(_half);
            RenderTexture.ReleaseTemporary(_blurred);
            return _meshes.Count > 0;
        }

        // The mesh a canvas renderer gives back never reaches the graphics card (it has no vertex buffer: drawing it draws
        // nothing, with no error), so a copy is drawn.
        private static Mesh Drawable(Mesh _built)
        {
            var _uvs = new List<Vector4>();
            _built.GetUVs(0, _uvs);
            var _copy = new Mesh { hideFlags = HideFlags.HideAndDontSave, vertices = _built.vertices, colors32 = _built.colors32 };
            _copy.SetUVs(0, _uvs);
            _copy.triangles = _built.triangles;
            return _copy;
        }

        private static RenderTexture Temporary(int _width, int _height, RenderTextureFormat _format)
        {
            RenderTexture _rt = RenderTexture.GetTemporary(_width, _height, 0, _format, RenderTextureReadWrite.Linear);
            _rt.wrapMode = TextureWrapMode.Clamp;
            _rt.filterMode = FilterMode.Bilinear;
            return _rt;
        }

        // A CSS blur radius is twice the Gaussian's deviation.
        private void Blur(CommandBuffer _cmd, RenderTexture _from, RenderTexture _half, RenderTexture _to, float _radius, float _down,
            int _width, int _height)
        {
            _cmd.SetGlobalFloat(SigmaId, _radius * 0.5f * TexelsPerPixel);
            _cmd.SetGlobalVector(AxisId, new Vector4(1f / _width, 0f));
            _cmd.SetGlobalVector(ShiftId, new Vector4(0f, _down * TexelsPerPixel / _height)); // read above = falls below
            _cmd.Blit(_from, _half, _material, BlurPass);
            _cmd.SetGlobalVector(AxisId, new Vector4(0f, 1f / _height));
            _cmd.SetGlobalVector(ShiftId, Vector4.zero);
            _cmd.Blit(_half, _to, _material, BlurPass);
        }

        public void Dispose()
        {
            if (_texture != null)
            {
                _texture.Release();
                Destroy(_texture);
                _texture = null;
            }
            Destroy(_material);
        }

        private static void Destroy(Object _object)
        {
            if (Application.isPlaying) Object.Destroy(_object);
            else Object.DestroyImmediate(_object);
        }
    }
}
