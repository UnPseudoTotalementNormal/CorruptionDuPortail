using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// The volume a listener gives to each other player's voice (mockups reglages-vocal v1 R2, v2): from muted (0) to
    /// twice as loud (<see cref="Max"/>), 1 = unchanged. Kept from one game to the next under the player's account
    /// (<see cref="KeyOf"/>), on this PC only, never networked. Only what differs from 1 is stored; the oldest entries
    /// go first when the list is full.
    /// </summary>
    public sealed class VoicePlayerVolumes
    {
        public const float Max = 2f;
        public const float Normal = 1f;
        /// <summary>Under this distance from <see cref="Normal"/> a volume is the normal one (the slider's paw catches on it).</summary>
        public const float SnapDistance = 0.08f;
        public const int Capacity = 200;

        private readonly List<string> _order = new();
        private readonly Dictionary<string, float> _volumes = new();

        public int Count => _order.Count;

        /// <summary>
        /// Who a volume belongs to: the Steam account when there is one, else the pseudo (a Relay build has no account
        /// the others can see). Empty when the player is unknown: nothing is kept for him.
        /// </summary>
        public static string KeyOf(ulong _steamId, string _pseudo)
        {
            if (_steamId != 0)
            {
                return "steam:" + _steamId.ToString(CultureInfo.InvariantCulture);
            }
            string _name = Clean(_pseudo);
            return _name.Length == 0 ? "" : "name:" + _name;
        }

        /// <summary>The slider's value turned into the volume kept: clamped, and the normal volume when close to it.</summary>
        public static float Snap(float _value)
        {
            if (float.IsNaN(_value))
            {
                return Normal;
            }
            _value = Math.Clamp(_value, 0f, Max);
            return Math.Abs(_value - Normal) < SnapDistance ? Normal : _value;
        }

        public float Get(string _key) =>
            !string.IsNullOrEmpty(_key) && _volumes.TryGetValue(_key, out float _volume) ? _volume : Normal;

        /// <summary>Returns true when the volume of that player changed.</summary>
        public bool Set(string _key, float _value)
        {
            if (string.IsNullOrEmpty(_key))
            {
                return false;
            }
            _value = float.IsNaN(_value) ? Normal : Math.Clamp(_value, 0f, Max);
            if (Math.Abs(Get(_key) - _value) < 0.0005f)
            {
                return false;
            }
            _order.Remove(_key);
            if (Math.Abs(_value - Normal) < 0.0005f)
            {
                _volumes.Remove(_key);
                return true;
            }
            _volumes[_key] = _value;
            _order.Add(_key);
            while (_order.Count > Capacity)
            {
                _volumes.Remove(_order[0]);
                _order.RemoveAt(0);
            }
            return true;
        }

        /// <summary>One line per player, « key, tab, volume », oldest first.</summary>
        public string Serialize()
        {
            var _text = new StringBuilder();
            foreach (string _key in _order)
            {
                _text.Append(_key).Append('\t').Append(_volumes[_key].ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
            }
            return _text.ToString();
        }

        /// <summary>Reads what <see cref="Serialize"/> wrote; a broken line is skipped.</summary>
        public static VoicePlayerVolumes Parse(string _text)
        {
            var _result = new VoicePlayerVolumes();
            if (string.IsNullOrEmpty(_text))
            {
                return _result;
            }
            foreach (string _line in _text.Split('\n'))
            {
                int _tab = _line.LastIndexOf('\t');
                if (_tab <= 0)
                {
                    continue;
                }
                if (float.TryParse(_line.Substring(_tab + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float _volume))
                {
                    _result.Set(_line.Substring(0, _tab), _volume);
                }
            }
            return _result;
        }

        // A pseudo as a key: no line break nor tab (the saved format), case and outer spaces ignored.
        private static string Clean(string _pseudo)
        {
            if (string.IsNullOrEmpty(_pseudo))
            {
                return "";
            }
            return _pseudo.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim().ToLowerInvariant();
        }
    }
}
