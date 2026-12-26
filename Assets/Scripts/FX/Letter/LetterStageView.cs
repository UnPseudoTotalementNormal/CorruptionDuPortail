using UnityEngine;

namespace FX.Letter
{
    /// <summary>
    /// The space the written letter is staged in: the pixels of a 1600 x 900 screen around its middle (x right, y up, -z to the
    /// reader), as on the mockup, seen from as far as there (<see cref="Eye"/>). The night's camera is a wide one: at its own
    /// distance the sheet would swell by half while it unfolds. Depth is squeezed instead, which draws exactly the same picture.
    /// </summary>
    public readonly struct LetterStageView
    {
        /// <summary>Distance of the mockup's camera (pixels).</summary>
        public const float Eye = 1900f;
        /// <summary>Metres before the camera where the letter is held: only what is drawn above the blur stands there.</summary>
        private const float Depth = 7f;

        private readonly Vector3 _eye;
        private readonly Quaternion _turn;
        private readonly float _slope; // metres per pixel, one metre away

        public LetterStageView(Vector3 _eye, Quaternion _turn, float _fieldOfView)
        {
            this._eye = _eye;
            this._turn = _turn;
            _slope = Mathf.Tan(_fieldOfView * 0.5f * Mathf.Deg2Rad) / 450f;
        }

        public LetterStageView(Camera _camera) : this(_camera.transform.position, _camera.transform.rotation, _camera.fieldOfView)
        {
        }

        /// <summary>Puts what is staged in pixels under <paramref name="_root"/> before the camera.</summary>
        public void Hold(Transform _root)
        {
            _root.SetPositionAndRotation(_eye + _turn * Vector3.forward * Depth, _turn);
            _root.localScale = new Vector3(_slope * Depth, _slope * Depth, Depth / Eye);
        }

        /// <summary>A letter lying in the room, as it is seen on the stage.</summary>
        public LetterStagePose Seen(Vector3 _at, Quaternion _lying, float _scale)
        {
            Vector3 _local = Quaternion.Inverse(_turn) * (_at - _eye);
            float _pixels = 1f / (Mathf.Max(0.01f, _local.z) * _slope);
            return new LetterStagePose
            {
                at = new Vector3(_local.x * _pixels, _local.y * _pixels, 0f),
                turn = Quaternion.Inverse(_turn) * _lying,
                pixels = _pixels * _scale,
            };
        }
    }

    /// <summary>A pose on the stage: place (pixels), turn, and how many pixels one metre of the envelope's model takes.</summary>
    public struct LetterStagePose
    {
        public Vector3 at;
        public Quaternion turn;
        public float pixels;

        public static LetterStagePose Lerp(in LetterStagePose _from, in LetterStagePose _to, float k) => new LetterStagePose
        {
            at = Vector3.Lerp(_from.at, _to.at, k),
            turn = Quaternion.Slerp(_from.turn, _to.turn, k),
            pixels = Mathf.Lerp(_from.pixels, _to.pixels, k),
        };
    }
}
