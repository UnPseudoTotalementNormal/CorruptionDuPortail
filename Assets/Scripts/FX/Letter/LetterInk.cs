using System;
using CorruptionDuPortail.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace FX.Letter
{
    /// <summary>
    /// What the player writes, drawn into the paper: the text field's own letters in a texture the sheet wears, so the writing
    /// takes the light, folds with the sheet and shows faintly through its back. Redrawn only when it changes.
    /// </summary>
    public sealed class LetterInk : IDisposable
    {
        private static readonly int ScreenParamsId = Shader.PropertyToID("_ScreenParams");
        private const float Width = (float)LetterWritingTimeline.SheetWidth, Height = (float)LetterWritingTimeline.SheetHeight;

        private RenderTexture _page;
        private readonly CommandBuffer _commands = new CommandBuffer { name = "LetterInk" };

        public Texture Page => _page;
        /// <summary>The graphics card dropped the page (display change): it is to be drawn again.</summary>
        public bool IsLost => _page != null && !_page.IsCreated();

        /// <summary>One and a half pixels of ink per pixel of the screen: the sheet is never seen closer.</summary>
        public static int PixelsPerUnit(int _screenHeight) => Mathf.Clamp(Mathf.CeilToInt(_screenHeight / 900f * 1.5f), 2, 4);

        /// <param name="_sheet">The sheet's place on the screen's canvas: its rectangle is the page.</param>
        /// <param name="_text">The letters to draw, white (their opacity is the ink's): the field's text, or what it shows while empty.</param>
        public void Draw(RectTransform _sheet, TMP_Text _text, int _pixelsPerUnit)
        {
            int _width = Mathf.RoundToInt(Width) * _pixelsPerUnit, _height = Mathf.RoundToInt(Height) * _pixelsPerUnit;
            if (_page == null || _page.width != _width || _page.height != _height)
            {
                Release();
                _page = new RenderTexture(_width, _height, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear)
                {
                    name = "LetterInk", hideFlags = HideFlags.DontSave, useMipMap = true, autoGenerateMips = true,
                    filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4,
                };
            }
            Rect _area = _sheet.rect;
            Matrix4x4 _toPage = Matrix4x4.TRS(new Vector3(-_area.center.x, -_area.center.y, 0f), Quaternion.identity, Vector3.one)
                * _sheet.worldToLocalMatrix * _text.transform.localToWorldMatrix;
            _toPage.SetRow(2, new Vector4(0f, 0f, 0f, 0f)); // flat on the page
            _commands.Clear();
            _commands.SetRenderTarget(_page);
            _commands.ClearRenderTarget(false, true, Color.clear);
            if (!string.IsNullOrEmpty(_text.text))
            {
                _commands.SetViewProjectionMatrices(Matrix4x4.identity,
                    Matrix4x4.Ortho(-_area.width * 0.5f, _area.width * 0.5f, -_area.height * 0.5f, _area.height * 0.5f, -10f, 10f));
                // The letters' shader sharpens their edge for the size of the target it is told about.
                _commands.SetGlobalVector(ScreenParamsId, new Vector4(_width, _height, 1f + 1f / _width, 1f + 1f / _height));
                TMP_MeshInfo[] _parts = _text.textInfo.meshInfo;
                for (int i = 0; i < _parts.Length && i < _text.textInfo.materialCount; i++) // more than one: letters lent by another font
                {
                    if (_parts[i].mesh == null || _parts[i].material == null || _parts[i].vertexCount == 0) continue;
                    _commands.DrawMesh(_parts[i].mesh, _toPage, _parts[i].material, 0, 0);
                }
            }
            Graphics.ExecuteCommandBuffer(_commands);
        }

        public void Dispose()
        {
            Release();
            _commands.Release();
        }

        private void Release()
        {
            if (_page == null) return;
            _page.Release();
            LetterFireSim.Discard(_page);
            _page = null;
        }
    }
}
