#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Board;
using UI.BoardUI;
using UnityEngine;

namespace Autoplay
{
    /// <summary>
    /// Scenario lever <c>picker-fan-climb</c> (with <c>visual-picker</c>, <c>real-input</c>): the virtual mouse plays what a
    /// player does with the role fan, on each card: onto its strip (the card rises), then up to the middle of the risen
    /// card as it is drawn, which must keep it. Journal <c>picker.fan.climb</c>: <c>strip=</c> the card risen on the strip,
    /// <c>kept=true|false</c>, <c>after=</c> the card hovered at the end, <c>off=</c> pixels between where the risen card is
    /// drawn and where the picker takes it to be, <c>grow=</c> its size on screen against its size at rest. The outer cards first: a power's time closes the picker.
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private static Vector2 OffTheFan => new(Screen.width / 2f, Screen.height - 4f);

        private IEnumerator ClimbRoleFan(CardPickerManager _picker, int _opening)
        {
            List<Card> _fan = _picker.FanCards.Where(_c => _c).ToList();
            if (options.realInput == null || _fan.Count < 2)
            {
                yield break;
            }
            yield return options.realInput.MoveTo(OffTheFan, 0.05f);
            yield return new WaitForSeconds(0.45f);
            List<Vector2[]> _rest = _fan.Select(CardQuad).ToList();

            foreach (int _i in Enumerable.Range(0, _fan.Count).OrderBy(_k => Mathf.Min(_k, _fan.Count - 1 - _k)).ThenByDescending(_k => _k))
            {
                if (!_picker.IsPickerActive || !TryRestStrip(_rest, _i, out Vector2 _strip))
                {
                    yield break;
                }
                yield return options.realInput.MoveTo(_strip, 0.08f);
                yield return new WaitForSeconds(0.4f);
                if (!_picker.IsPickerActive || CardQuad(_fan[_i]) is not Vector2[] _risen)
                {
                    yield break;
                }
                Card _on = _picker.HoveredFanCard;
                Vector2 _middle = (_risen[0] + _risen[2]) / 2f;
                float _grow = _rest[_i] == null ? 0f : Vector2.Distance(_risen[0], _risen[3]) / Vector2.Distance(_rest[_i][0], _rest[_i][3]);
                float _off = _picker.TryHoveredFanCentre(out Vector2 _believed) ? Vector2.Distance(_middle, _believed) : -1f;
                yield return options.realInput.MoveTo(_middle, 0.15f);
                yield return new WaitForSeconds(0.1f);
                if (!_picker.IsPickerActive)
                {
                    yield break;
                }
                Card _after = _picker.HoveredFanCard;
                Journal.Record("picker.fan.climb", $"#{_opening} index={_i}/{_fan.Count} {DescribeCard(_fan[_i])} " +
                    $"strip={(_on ? DescribeCard(_on) : "none")} kept={(_after == _fan[_i] ? "true" : "false")} " +
                    $"after={(_after ? DescribeCard(_after) : "none")} off={_off.ToString("0", CultureInfo.InvariantCulture)} grow={_grow.ToString("0.00", CultureInfo.InvariantCulture)} probe={_picker.LastFanProbe}");
                if (_i == 0 || _i == _fan.Count / 2 || _i == _fan.Count - 1)
                {
                    capture.Request($"picker{_opening:000}-climb{_i:00}-{DescribeCard(_fan[_i])}", 0f);
                    yield return new WaitForSeconds(0.1f);
                }
            }
        }

        /// <summary>The visible strip of a fan card at rest: halfway between its left edge and its right neighbour's, at
        /// mid-height along the slant; the last card, uncovered, at its middle.</summary>
        private static bool TryRestStrip(IReadOnlyList<Vector2[]> _rest, int _i, out Vector2 _strip)
        {
            _strip = default;
            bool _last = _i + 1 >= _rest.Count;
            if (_rest[_i] == null || (!_last && _rest[_i + 1] == null))
            {
                return false;
            }
            Vector2 LeftEdge(int _k) => (_rest[_k][0] + _rest[_k][1]) / 2f;
            _strip = _last ? (_rest[_i][0] + _rest[_i][2]) / 2f : (LeftEdge(_i) + LeftEdge(_i + 1)) / 2f;
            return true;
        }

        /// <summary>A card as drawn: the screen corners of its largest image (bottom left, top left, top right, bottom
        /// right), null when nothing of it is drawn.</summary>
        private static Vector2[] CardQuad(Card _card)
        {
            if (!_card)
            {
                return null;
            }
            var _corners = new Vector3[4];
            Vector2[] _best = null;
            float _bestArea = 0f;
            foreach (UnityEngine.UI.Image _image in _card.GetComponentsInChildren<UnityEngine.UI.Image>())
            {
                if (!_image.isActiveAndEnabled || _image.canvas == null || _image.color.a <= 0.01f)
                {
                    continue;
                }
                Canvas _root = _image.canvas.rootCanvas;
                Camera _camera = _root.worldCamera ? _root.worldCamera : Camera.main;
                _image.rectTransform.GetWorldCorners(_corners);
                Vector2[] _quad = _corners.Select(_c => RectTransformUtility.WorldToScreenPoint(_camera, _c)).ToArray();
                Vector2 _u = _quad[1] - _quad[0], _v = _quad[3] - _quad[0];
                float _area = Mathf.Abs(_u.x * _v.y - _u.y * _v.x);
                if (_area > _bestArea)
                {
                    _bestArea = _area;
                    _best = _quad;
                }
            }
            return _best;
        }
    }
}
#endif
