using UnityEngine;

namespace UI.BoardUI
{
    /// <summary>
    /// How the role picker's fan is turned in its cards' parent space: around the picker's centre, by the lean of the night
    /// camera (maquettes camera-nuit v1, 78 degrees). <see cref="RoleFanLayout"/> keeps laying the fan out flat (x = right on
    /// screen, z = up on screen, y = towards the camera), as under a camera looking straight down; this frame faces it to the
    /// camera, so it is drawn and aimed exactly the same whatever the lean.
    /// </summary>
    public readonly struct RoleFanFrame
    {
        private readonly Vector3 _centre;
        private readonly Quaternion _turn;

        public RoleFanFrame(Vector3 _centre, Quaternion _turn)
        {
            this._centre = _centre;
            this._turn = _turn;
        }

        /// <summary>A place of the flat fan, in the cards' parent space.</summary>
        public Vector3 Place(Vector3 _flat) => _centre + _turn * (_flat - _centre);

        /// <summary>A card of the flat fan turned by <paramref name="_yaw"/> degrees, in the cards' parent space.</summary>
        public Quaternion Turn(float _yaw) => _turn * Quaternion.Euler(0f, _yaw, 0f);

        /// <summary>A point of the cards' parent space, in the flat fan.</summary>
        public Vector3 Flat(Vector3 _place) => _centre + Quaternion.Inverse(_turn) * (_place - _centre);

        /// <summary>A direction of the cards' parent space, in the flat fan.</summary>
        public Vector3 FlatDirection(Vector3 _direction) => Quaternion.Inverse(_turn) * _direction;
    }
}
