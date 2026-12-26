#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using Avatars;
using Avatars.Cosmetics;
using GameLogic.GameStates;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Autoplay
{
    /// <summary>
    /// Close-ups of the cats' necks (Poyo 2026-12-26: a hole in the cats' body as soon as the head tips). Lever
    /// <c>-autoplay-pov-necks</c> with <c>pov-tour</c>: at the first vote every client holds its head up, down, then turned
    /// and tipped, as a player does with the mouse, and the host films each of their cats from the front, the side and the
    /// back with a camera of its own. Captures <c>neck-&lt;look&gt;-cat&lt;n&gt;-&lt;side&gt;.jpg</c>; journal <c>pov.neck</c> (the
    /// look received, how far the head and the neck really turned).
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        // Wider apart than the network's grain, so that the host knows which one it films.
        private static readonly (string name, float yaw, float pitch)[] NeckLooks =
            { ("up", 0f, -58f), ("down", 0f, 56f), ("up-left", -65f, -40f), ("down-right", 65f, 40f), ("level", 0f, 0f) };
        private const float NeckLookSeconds = 12f;

        // Client: the same looks over and over while the host films.
        private IEnumerator HoldNeckLooks(VoteState _vote)
        {
            for (int _i = 0; _i < NeckLooks.Length * 2 && CurrentState is VoteState; _i++)
            {
                var _look = NeckLooks[_i % NeckLooks.Length];
                Journal.Record("pov.neck-look", _look.name);
                for (float _t = 0f; _t < NeckLookSeconds && CurrentState is VoteState; _t += 0.5f)
                {
                    _vote.voteTimer = Mathf.Max(_vote.voteTimer, 60f);
                    SetEmbodiedLook(_look.yaw, _look.pitch);
                    yield return new WaitForSecondsRealtime(0.5f);
                }
            }
            inputBusy = false;
        }

        private IEnumerator FilmNecks(VoteState _vote)
        {
            PlayerAvatar[] _cats = FindFirstObjectByType<AvatarManager>()?.GetAvatars().Where(_a => _a != null && !_a.IsOwner).ToArray();
            if (_cats == null || _cats.Length == 0)
            {
                inputBusy = false;
                Journal.Record("pov.error", "necks: no other cat seated");
                yield break;
            }
            var _filmed = new RenderTexture(900, 900, 24, RenderTextureFormat.DefaultHDR);
            var _go = new GameObject("Neck camera");
            Camera _camera = _go.AddComponent<Camera>();
            _camera.CopyFrom(Camera.main);
            _camera.fieldOfView = 35f;
            _camera.targetTexture = _filmed;
            _camera.enabled = false;
            _go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            foreach (var _look in NeckLooks)
            {
                for (int _c = 0; _c < _cats.Length; _c++)
                {
                    PlayerAvatar _cat = _cats[_c];
                    float _until = Time.realtimeSinceStartup + NeckLookSeconds * (NeckLooks.Length + 1);
                    while (Time.realtimeSinceStartup < _until && (Mathf.Abs(_cat.SeatedPitch.Value - _look.pitch) > 2f || Mathf.Abs(_cat.SeatedYaw.Value - _look.yaw) > 2f))
                    {
                        _vote.voteTimer = Mathf.Max(_vote.voteTimer, 60f);
                        yield return null;
                    }
                    yield return new WaitForSecondsRealtime(1f); // the head eases to it
                    CatNeckBend _bend = _cat.GetComponentInChildren<CatNeckBend>();
                    SkinnedMeshRenderer _skin = _cat.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(_r => _r.name == "Head Neck");
                    if (_bend == null || _skin == null)
                    {
                        Journal.Record("pov.error", $"necks: cat{_c} bend={_bend != null} skin={_skin != null}");
                        continue;
                    }
                    Transform _neck = _skin.bones[^1], _head = _neck.parent.Find("Head");
                    float _scale = _bend.transform.lossyScale.y;
                    foreach (var _side in new[] { ("front", -20f, 8f), ("side", 75f, 8f), ("back", 160f, 18f) })
                    {
                        Vector3 _at = _head.position + _cat.transform.up * (0.2f * _scale);
                        Vector3 _from = _cat.transform.rotation * Quaternion.Euler(-_side.Item3, _side.Item2, 0f) * Vector3.forward;
                        _go.transform.position = _at + _from * (3.4f * _scale);
                        _go.transform.LookAt(_at);
                        _camera.enabled = true;
                        yield return new WaitForEndOfFrame();
                        yield return new WaitForEndOfFrame();
                        _camera.enabled = false;
                        SaveFilmed(_filmed, $"neck-{_look.name}-cat{_c}-{_side.Item1}");
                    }
                    Journal.Record("pov.neck", string.Format(CultureInfo.InvariantCulture,
                        "look={0} cat={1} fur={2} yaw={3:F0} pitch={4:F0} head={5:F0} neck={6:F0}", _look.name, _c, _cat.GetComponentInChildren<CatAppearance>().Current.Encode(),
                        _cat.SeatedYaw.Value, _cat.SeatedPitch.Value, Quaternion.Angle(_cat.transform.rotation, _head.rotation),
                        Quaternion.Angle(_cat.transform.rotation, _neck.rotation)));
                }
            }
            Destroy(_go);
            Destroy(_filmed);
            Journal.Record("pov.necks", $"cats={_cats.Length} looks={NeckLooks.Length}");
            inputBusy = false;
        }

        private void SaveFilmed(RenderTexture _filmed, string _name)
        {
            RenderTexture _shown = RenderTexture.GetTemporary(_filmed.width, _filmed.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(_filmed, _shown);
            RenderTexture _before = RenderTexture.active;
            RenderTexture.active = _shown;
            var _shot = new Texture2D(_filmed.width, _filmed.height, TextureFormat.RGB24, false);
            _shot.ReadPixels(new Rect(0f, 0f, _filmed.width, _filmed.height), 0, 0);
            RenderTexture.active = _before;
            RenderTexture.ReleaseTemporary(_shown);
            File.WriteAllBytes(Path.Combine(Journal.OutputDirectory, _name + ".jpg"), _shot.EncodeToJPG(90));
            Destroy(_shot);
        }
    }
}
#endif
