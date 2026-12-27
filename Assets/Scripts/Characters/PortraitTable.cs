#region

using System.Collections.Generic;
using AYellowpaper.SerializedCollections;
using Characters.Assets;
using UnityEngine;

#endregion

namespace Characters
{
    /// <summary>
    /// Maps each <see cref="CharacterPortraitsValues.CharacterPortraits"/> to its portrait Sprite via a
    /// direct asset reference. Replaces the old path-string + Addressables lookup: the enum stays the
    /// network-serialized identity on <see cref="Role"/>, and the VIEW layer (character bar, cards, role
    /// card) resolves the sprite locally and synchronously through this table.
    /// </summary>
    [CreateAssetMenu(fileName = "PortraitTable", menuName = "Corruption/Portrait Table")]
    public class PortraitTable : ScriptableObject
    {
        [SerializeField]
        private SerializedDictionary<CharacterPortraitsValues.CharacterPortraits, Sprite> portraits = new();

        [Tooltip("The square cut out of a portrait for the roles' board: its centre (x from the left, y from the TOP) and its side, all " +
                 "three as shares of the drawing's WIDTH. A portrait without one is cut at its top.")]
        [SerializeField]
        private SerializedDictionary<CharacterPortraitsValues.CharacterPortraits, Vector3> faces = new();

        private readonly Dictionary<CharacterPortraitsValues.CharacterPortraits, Sprite> _squares = new();

        public Sprite Get(CharacterPortraitsValues.CharacterPortraits portrait)
            => portraits.TryGetValue(portrait, out var sprite) ? sprite : null;

        /// <summary>The same portrait cut square around the face, never squashed (mockups barre-roles v1, P2).</summary>
        public Sprite GetSquare(CharacterPortraitsValues.CharacterPortraits portrait)
        {
            if (_squares.TryGetValue(portrait, out Sprite square) && square != null) return square;
            Sprite whole = Get(portrait);
            if (whole == null) return null;
            Vector3 face = faces.TryGetValue(portrait, out Vector3 set) ? set : new Vector3(0.5f, 0.5f, 1f);
            square = Sprite.Create(whole.texture, SquareIn(whole.rect, face), new Vector2(0.5f, 0.5f), whole.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            square.name = whole.name + " (square)";
            square.hideFlags = HideFlags.HideAndDontSave;
            _squares[portrait] = square;
            return square;
        }

        /// <summary>The square of <paramref name="whole"/> that <paramref name="face"/> asks for, kept inside it (pixels, from the bottom left).</summary>
        public static Rect SquareIn(Rect whole, Vector3 face)
        {
            float side = Mathf.Min(face.z * whole.width, whole.width, whole.height);
            float left = Mathf.Clamp(face.x * whole.width - side / 2f, 0f, whole.width - side);
            float top = Mathf.Clamp(face.y * whole.width - side / 2f, 0f, whole.height - side);
            return new Rect(whole.x + left, whole.y + whole.height - top - side, side, side);
        }

        private void OnDisable()
        {
            foreach (Sprite square in _squares.Values)
            {
                if (square != null) DestroyImmediate(square);
            }
            _squares.Clear();
        }
    }
}
