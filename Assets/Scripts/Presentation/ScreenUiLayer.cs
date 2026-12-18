using System.Collections.Generic;
using UnityEngine;

namespace Presentation
{
    /// <summary>
    /// The ScreenUI layer: interface the scene camera draws glued to the screen (the night role sheet, the day's cork of
    /// roles and its counters). Left out of the renderer's usual opaque and transparent passes, it is drawn by the
    /// Renderer feature "ScreenUI" after the whole 3D world (candle flames, halos, outlines included), then captured by the
    /// selection blur with the rest (BackgroundCaptureFeature, listed after it). The overlay cameras (blur veil, cards
    /// above it, tablet) and the screen interfaces draw over it. A world flame or halo sorted after a world-space canvas
    /// painted over it: the vote candle on the floor over the day's cork (2026-12-16).
    /// </summary>
    public static class ScreenUiLayer
    {
        public const string Name = "ScreenUI";

        /// <summary>The layer's index, -1 when the project lost it (TagManager).</summary>
        public static int Index => LayerMask.NameToLayer(Name);

        /// <summary>
        /// Puts <paramref name="root"/> and everything under it on ScreenUI, keeping each object's own layer in
        /// <paramref name="originals"/> the first time it is seen (objects added later are caught on the next call).
        /// Objects on <paramref name="keepLayer"/> are left alone (a picker lifts cards above the blur that way).
        /// Returns how many objects changed layer.
        /// </summary>
        public static int Apply(Transform root, Dictionary<GameObject, int> originals, int keepLayer = -1)
        {
            int layer = Index;
            if (root == null || layer < 0) return 0;
            return ApplyRecursive(root, layer, originals, keepLayer);
        }

        private static int ApplyRecursive(Transform node, int layer, Dictionary<GameObject, int> originals, int keepLayer)
        {
            int changed = 0;
            GameObject go = node.gameObject;
            if (go.layer != layer && go.layer != keepLayer)
            {
                if (!originals.ContainsKey(go)) originals[go] = go.layer;
                go.layer = layer;
                changed++;
            }
            for (int i = 0; i < node.childCount; i++)
            {
                changed += ApplyRecursive(node.GetChild(i), layer, originals, keepLayer);
            }
            return changed;
        }

        /// <summary>Gives every object kept in <paramref name="originals"/> its own layer back, then forgets them.</summary>
        public static int Restore(Dictionary<GameObject, int> originals)
        {
            int layer = Index;
            int restored = 0;
            foreach (KeyValuePair<GameObject, int> entry in originals)
            {
                if (entry.Key == null || entry.Key.layer != layer) continue; // destroyed, or moved by someone else since
                entry.Key.layer = entry.Value;
                restored++;
            }
            originals.Clear();
            return restored;
        }
    }
}
