using UnityEngine;

namespace Board.UI.CharacterBar
{
    /// <summary>
    /// The pictures of the roles' investigation board (mockups barre-roles v1, F1 + P2), drawn by
    /// tools/maquettes/barre-roles/pieces.py with the mockup's numbers.
    /// </summary>
    [CreateAssetMenu(fileName = "RoleBoardArt", menuName = "Corruption/Role Board Art")]
    public class RoleBoardArt : ScriptableObject
    {
        [Tooltip("Lit UI material of everything on the board (UI_LitImageShader_Fade): it takes the room's light, and keeps soft edges.")]
        public Material material;

        [Header("Print")]
        public Sprite paper;
        [Tooltip("Light and shade lying on the picture, and the picture's own edge.")]
        public Sprite shade;
        [Tooltip("The print is the middle half of this picture.")]
        public Sprite printShadow;
        [Tooltip("Paper left around the picture, as a share of the print.")]
        [Range(0f, 0.2f)] public float paperEdge = 14f / 316f;

        [Header("Nail (its head is 56 % of the picture)")]
        public Sprite nail;
        [Tooltip("Width of a nail's head, in mockup units (the cork is 110 high).")]
        public float nailHead = 6.6f;

        [Header("Badge")]
        [Tooltip("The brass edge seen under a camp's badge.")]
        public Sprite badgeEdge;
        [Tooltip("The badge is the middle half of this picture.")]
        public Sprite badgeShadow;

        [Header("Thread")]
        public Texture2D thread;
        public Texture2D threadShadow;
        public Color threadColour = new Color32(225, 12, 30, 255);
        [Tooltip("Width of the thread from a badge to its roles, then of the one between two badges, in mockup units.")]
        public float threadWidth = 3.5f;
        public float linkWidth = 2.7f;

        [Header("Turn")]
        [Tooltip("Soft round light behind the print of the role that is awake.")]
        public Sprite glow;
        public Color glowColour = new Color(1f, 0.7f, 0.37f, 0.3f);
        [Tooltip("What is left of the other prints' brightness meanwhile.")]
        [Range(0f, 1f)] public float othersShade = 0.8f;
    }
}
