#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Avatars;
using Board.BoardCameraSystem;
using Characters;
using GameLogic;
using GameLogic.GameStates;
using Presentation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Autoplay
{
    /// <summary>
    /// Live bench of the graphics settings, host only (<c>-autoplay-gfx-live folder</c>): the first night is held, then each
    /// <c>folder/ask.txt</c> dropped there is played line by line in the real game and answered by <c>folder/done.txt</c>.
    /// <c>set target.member=value</c> (targets: asset, ssao, cam, camera, rs, vol.Bloom, light:Name, ldata:Name, mat:Name),
    /// <c>reset</c> (everything back as built), <c>turn 1|0</c> (the player's own turn), <c>day</c> (on to the vote, held),
    /// <c>look yaw pitch</c>, <c>rows 0|1</c>, <c>lift card metres</c>, <c>wait s</c>, <c>shot path</c>, <c>cost label seconds</c>,
    /// <c>size w h</c>, <c>get target.member</c>, <c>lights</c>, <c>quit</c>.
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private const BindingFlags GfxAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private bool gfxStarted;
        private bool gfxHoldNight;
        private AwakeningState gfxNight;
        private readonly Dictionary<string, Action> gfxUndo = new();
        private readonly List<string> gfxAnswer = new();

        // The game is held for minutes on purpose: the runner must not take it for a stuck one.
        internal static string GfxFolder(Unpseudo.Autoplay.AutoplayConfig _config)
        {
            string _folder = _config.Option("gfx-live");
            if (!string.IsNullOrEmpty(_folder)) _config.stallRealSeconds = float.MaxValue;
            return _folder;
        }

        private void UpdateGraphicsBench(GameState _state)
        {
            if (string.IsNullOrEmpty(options.gfxLive) || !networkManager.IsServer) return;
            if (gfxHoldNight && gfxNight != null) gfxNight.currentAwakeningTimer = gfxNight.currentAwakeningMaxTime;
            if (gfxStarted && _state is VoteState _vote) _vote.voteTimer = Mathf.Max(_vote.voteTimer, 300f);
            if (gfxStarted || _state is not AwakeningState _night || Time.time - stateEnterGameTime < 4f) return;
            Character _seat = GfxSeat();
            if (_seat == null || _seat.isAwakened.Value) return;
            gfxStarted = gfxHoldNight = true;
            gfxNight = _night;
            inputBusy = true;
            Possess(networkManager.LocalClientId);
            StartCoroutine(GfxLive());
        }

        private Character GfxSeat() => characterManager.GetCharacters(false).FirstOrDefault(_c => _c && _c.ownerClientId.Value == networkManager.LocalClientId);

        private IEnumerator GfxLive()
        {
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            Debug.developerConsoleEnabled = false;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            string _ask = Path.Combine(options.gfxLive, "ask.txt"), _done = Path.Combine(options.gfxLive, "done.txt");
            yield return new WaitForSecondsRealtime(1.5f);
            File.WriteAllText(Path.Combine(options.gfxLive, "ready.txt"), SystemInfo.graphicsDeviceName);
            while (true)
            {
                if (!File.Exists(_ask)) { yield return new WaitForSecondsRealtime(0.1f); continue; }
                string[] _lines;
                try { _lines = File.ReadAllLines(_ask); File.Delete(_ask); } catch (IOException) { continue; }
                gfxAnswer.Clear();
                foreach (string _line in _lines.Select(_l => _l.Trim()).Where(_l => _l.Length > 0 && _l[0] != '#'))
                {
                    int _cut = _line.IndexOf(' ');
                    string _verb = _cut < 0 ? _line : _line[.._cut], _rest = _cut < 0 ? "" : _line[(_cut + 1)..].Trim();
                    IEnumerator _step = null;
                    try { _step = GfxDo(_verb, _rest); } catch (Exception _e) { gfxAnswer.Add($"ERROR {_line}: {(_e.InnerException ?? _e).Message}"); }
                    if (_step != null) yield return _step;
                }
                File.WriteAllLines(_done, gfxAnswer);
            }
        }

        private static float GfxNumber(string _text) => float.Parse(_text, CultureInfo.InvariantCulture);

        private IEnumerator GfxDo(string _verb, string _rest)
        {
            string[] _words = _rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (_verb)
            {
                case "set": { int _eq = _rest.IndexOf('='); GfxSet(_rest[.._eq].Trim(), _rest[(_eq + 1)..].Trim()); return null; }
                case "get": gfxAnswer.Add($"{_rest} = {string.Join(" | ", GfxFind(_rest).Select(_f => _f.get()?.ToString()))}"); return null;
                case "reset": foreach (Action _undo in gfxUndo.Values.ToArray()) _undo(); gfxUndo.Clear(); return null;
                case "turn": if (_words[0] == "1") GfxSeat().AwakenCharacterServerRpc(); else GfxSeat().SleepCharacterServerRpc(); return null;
                case "day": return GfxDay();
                case "look": SetEmbodiedLook(GfxNumber(_words[0]), GfxNumber(_words[1])); return WaitStillCamera();
                case "rows": FindFirstObjectByType<DayScreenRows>()?.SetAway(_words[0] == "0"); return null;
                case "lift": GfxLift(_words); return null;
                case "hover": GfxCards()[int.Parse(_words[0])].DriveHover(_words[1] == "1"); return null;
                case "feature": GfxFeature(_rest); return null;
                case "clip": GfxClip(_words[0] == "1"); return null;
                case "mips": GfxMips(GfxNumber(_words[0]), _words[1..]); return null;
                case "reflect": GfxReflect(GfxNumber(_words[0])); return null;
                case "floor": GfxFloor(GfxNumber(_words[0])); return null;
                case "wait": return GfxWait(GfxNumber(_words[0]));
                case "size": Screen.SetResolution(int.Parse(_words[0]), int.Parse(_words[1]), FullScreenMode.Windowed); return GfxWait(1f);
                case "shot": return GfxShot(_rest);
                case "cost": return GfxCost(_words[0], GfxNumber(_words[1]));
                case "lights":
                    foreach (Light _l in FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(_l => _l.isActiveAndEnabled))
                        gfxAnswer.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1} at={2} euler={3} int={4:0.#} range={5:0.#} spot={6:0.#}/{7:0.#} shadows={8} res={9} colour={10}", _l.name, _l.type, _l.transform.position, _l.transform.eulerAngles, _l.intensity, _l.range, _l.spotAngle, _l.innerSpotAngle, _l.shadows, _l.shadowResolution, _l.color));
                    return null;
                case "tree":
                    foreach (Renderer _r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(_r => _r.isVisible))
                        gfxAnswer.Add($"{GfxPath(_r.transform)} at={_r.bounds.center} size={_r.bounds.size} cast={_r.shadowCastingMode} receive={_r.receiveShadows} mat={(_r.sharedMaterial ? _r.sharedMaterial.name + " / " + _r.sharedMaterial.shader.name + " q" + _r.sharedMaterial.renderQueue : "none")}");
                    return null;
                case "quit": Application.Quit(0); return null;
                default: throw new ArgumentException("unknown verb");
            }
        }

        private static string GfxPath(Transform _t) => _t.parent == null ? _t.name : GfxPath(_t.parent) + "/" + _t.name;
        private static IEnumerator GfxWait(float _seconds) { yield return new WaitForSecondsRealtime(_seconds); }

        private IEnumerator GfxDay()
        {
            gfxHoldNight = false;
            inputBusy = false;
            while (CurrentState is not VoteState) yield return null;
            inputBusy = true;
            Possess(networkManager.LocalClientId);
            yield return new WaitForSecondsRealtime(4f);
            BoardCameraManager.instance.SetCurrentBoardCamera(BoardCameraIdEnum.SeatedFirstPerson);
            yield return new WaitForSecondsRealtime(1.5f);
            CatSpotlights _lights = FindFirstObjectByType<CatSpotlights>();
            if (_lights != null) SpawnStandInCats(_lights);
            yield return new WaitForSecondsRealtime(1f);
        }

        // A card held above the table, as when the mouse is on it: "lift 2 1.5" (its number on the table, metres).
        private void GfxLift(string[] _words)
        {
            if (_words[0] == "all")
            {
                for (int i = 0; i < GfxCards().Length; i++) GfxLift(new[] { i.ToString(), _words[1] });
                return;
            }
            Transform _card = GfxCards()[int.Parse(_words[0])].transform;
            Transform _pivot = _card.GetComponentsInChildren<Transform>().First(_t => _t.name == "Displacer");
            gfxUndo.TryAdd("lift" + _card.GetEntityId(), () => _pivot.localPosition = Vector3.zero);
            _pivot.position = _pivot.parent.position + Vector3.up * GfxNumber(_words[1]);
        }

        private static Board.Card[] GfxCards() => FindObjectsByType<Board.Card>(FindObjectsInactive.Exclude).OrderBy(_c => -Mathf.Round(_c.transform.position.z)).ThenBy(_c => _c.transform.position.x).ToArray();

        // "feature Late Antialiasing=1"
        private void GfxFeature(string _rest)
        {
            string _name = _rest[.._rest.LastIndexOf('=')].Trim();
            bool _on = _rest.EndsWith("1");
            ScriptableRendererFeature _feature = ((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).rendererDataList[0].rendererFeatures.First(_f => _f.name == _name);
            bool _was = _feature.isActive;
            gfxUndo.TryAdd("feature" + _name, () => _feature.SetActive(_was));
            _feature.SetActive(_on);
        }

        // The pictures of the cards: cut at half their transparency (as built) or blended.
        private void GfxClip(bool _cut)
        {
            foreach (Material _m in Resources.FindObjectsOfTypeAll<Material>().Where(_m => _m.shader && _m.shader.name.Contains("UI_LitImageShader") && _m.HasProperty("_AlphaClip")))
            {
                bool _was = _m.IsKeywordEnabled("_ALPHATEST_ON");
                if (_was == _cut || !_was && !gfxUndo.ContainsKey("clip" + _m.GetEntityId())) continue;
                Material _own = _m;
                gfxUndo.TryAdd("clip" + _m.GetEntityId(), () => { _own.EnableKeyword("_ALPHATEST_ON"); _own.SetFloat("_AlphaClip", 1f); });
                if (_cut) _m.EnableKeyword("_ALPHATEST_ON"); else _m.DisableKeyword("_ALPHATEST_ON");
                _m.SetFloat("_AlphaClip", _cut ? 1f : 0f);
            }
        }

        // "mips -10 Portraits" is the picture of the build before the mipmaps (always the full size one); names or "all".
        private static void GfxMips(float _bias, string[] _names)
        {
            foreach (Sprite _s in Resources.FindObjectsOfTypeAll<Sprite>().Where(_s => _s.texture && _s.texture.mipmapCount > 1 && (_names.Length == 0 || _names.Contains(_s.texture.name))))
                _s.texture.mipMapBias = _bias;
        }

        // The room's own floor, black today for want of anything to reflect: a probe that holds it alone, so the cards keep their black.
        private void GfxFloor(float _strength)
        {
            ReflectionProbe _probe = GameObject.Find("GfxFloorProbe") is { } _there ? _there.GetComponent<ReflectionProbe>() : null;
            if (_probe == null)
            {
                _probe = new GameObject("GfxFloorProbe").AddComponent<ReflectionProbe>();
                _probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom;
                _probe.transform.position = new Vector3(0f, -23f, 0f);
                _probe.size = new Vector3(200f, 3f, 200f);
                _probe.blendDistance = 0f;
                _probe.importance = 10;
                _probe.customBakedTexture = GfxRoom();
            }
            _probe.enabled = _strength > 0f;
            _probe.intensity = _strength;
            gfxUndo.TryAdd("floor", () => _probe.enabled = false);
        }

        // What shiny things see around them: a dark warm room, the lamp overhead. Never the red sky of the background.
        private Cubemap gfxRoom;
        private Cubemap GfxRoom()
        {
            if (gfxRoom == null)
            {
                const int _size = 64;
                gfxRoom = new Cubemap(_size, TextureFormat.RGBAHalf, true);
                foreach (CubemapFace _face in new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ })
                    for (int y = 0; y < _size; y++)
                        for (int x = 0; x < _size; x++)
                        {
                            float u = 2f * (x + .5f) / _size - 1f, v = 1f - 2f * (y + .5f) / _size;
                            Vector3 _d = (_face switch
                            {
                                CubemapFace.PositiveX => new Vector3(1, v, -u), CubemapFace.NegativeX => new Vector3(-1, v, u), CubemapFace.PositiveY => new Vector3(u, 1, -v),
                                CubemapFace.NegativeY => new Vector3(u, -1, v), CubemapFace.PositiveZ => new Vector3(u, v, 1), _ => new Vector3(-u, v, -1),
                            }).normalized;
                            float _lamp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 0.97f, Vector3.Dot(_d, new Vector3(-.28f, .93f, .22f).normalized)));
                            float _around = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(_d.y - .1f)), 2f);
                            Color _c = new Color(.03f, .022f, .018f) + new Color(.16f, .1f, .06f) * _around + new Color(4f, 3.1f, 2.1f) * _lamp;
                            gfxRoom.SetPixel(_face, x, y, _c);
                        }
                gfxRoom.Apply(true);
                gfxRoom.SmoothEdges(2);
            }
            return gfxRoom;
        }

        private void GfxReflect(float _strength)
        {
            (DefaultReflectionMode mode, Texture texture, float intensity) _was = (RenderSettings.defaultReflectionMode, RenderSettings.customReflectionTexture, RenderSettings.reflectionIntensity);
            gfxUndo.TryAdd("reflect", () => { RenderSettings.defaultReflectionMode = _was.mode; RenderSettings.customReflectionTexture = _was.texture; RenderSettings.reflectionIntensity = _was.intensity; });
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = GfxRoom();
            RenderSettings.reflectionIntensity = _strength;
        }

        private IEnumerator GfxShot(string _path)
        {
            for (int i = 0; i < 6; i++) yield return null;
            yield return new WaitForEndOfFrame();
            Texture2D _shot = ScreenCapture.CaptureScreenshotAsTexture();
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(_path, _path.EndsWith(".png") ? _shot.EncodeToPNG() : _shot.EncodeToJPG(95));
            Destroy(_shot);
            gfxAnswer.Add("shot " + _path);
        }

        // Milliseconds of a frame, not held back by the screen's rate (CPU and GPU: the slowest of the two decides).
        private IEnumerator GfxCost(string _label, float _seconds)
        {
            Application.targetFrameRate = -1;
            yield return new WaitForSecondsRealtime(0.4f);
            var _times = new List<float>();
            float _from = Time.realtimeSinceStartup, _last = _from;
            var _gpu = new List<double>();
            var _timing = new FrameTiming[1];
            while (Time.realtimeSinceStartup - _from < _seconds)
            {
                yield return null;
                float _now = Time.realtimeSinceStartup;
                _times.Add((_now - _last) * 1000f); _last = _now;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, _timing) > 0 && _timing[0].gpuFrameTime > 0) _gpu.Add(_timing[0].gpuFrameTime);
            }
            Application.targetFrameRate = 60;
            _times.Sort(); _gpu.Sort();
            gfxAnswer.Add(string.Format(CultureInfo.InvariantCulture, "cost {0} median={1:0.00}ms gpu={2:0.00}ms frames={3} size={4}x{5} card={6}", _label,
                _times[_times.Count / 2], _gpu.Count > 0 ? _gpu[_gpu.Count / 2] : -1, _times.Count, Screen.width, Screen.height, SystemInfo.graphicsDeviceName));
        }

        private void GfxSet(string _name, string _value)
        {
            int _found = 0;
            foreach ((string id, Type type, Func<object> get, Action<object> set) _field in GfxFind(_name).ToArray())
            {
                object _was = _field.get();
                gfxUndo.TryAdd(_name + _field.id, () => _field.set(_was));
                _field.set(GfxParse(_field.type, _value));
                _found++;
            }
            if (_found == 0) throw new ArgumentException("nothing called that");
        }

        private static object GfxParse(Type _type, string _text)
        {
            if (_type == typeof(bool)) return _text is "1" or "true";
            if (_type == typeof(string)) return _text;
            if (_type.IsEnum) return int.TryParse(_text, out int _n) ? Enum.ToObject(_type, _n) : Enum.Parse(_type, _text);
            float[] _v = _text.Split(',').Select(GfxNumber).ToArray();
            if (_type == typeof(Color)) return new Color(_v[0], _v[1], _v[2], _v.Length > 3 ? _v[3] : 1f);
            if (_type == typeof(Vector2)) return new Vector2(_v[0], _v[1]);
            if (_type == typeof(Vector3)) return new Vector3(_v[0], _v[1], _v[2]);
            if (_type == typeof(Vector4)) return new Vector4(_v[0], _v[1], _v[2], _v[3]);
            return Convert.ChangeType(_v[0], _type, CultureInfo.InvariantCulture);
        }

        private IEnumerable<(string id, Type type, Func<object> get, Action<object> set)> GfxFind(string _name)
        {
            int _dot = _name.LastIndexOf('.');
            string _target = _name[.._dot], _member = _name[(_dot + 1)..];
            var _asset = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            if (_target.StartsWith("mat:"))
            {
                foreach (Material _m in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).SelectMany(_r => _r.sharedMaterials).Where(_m => _m && _m.name == _target[4..] && _m.HasProperty(_member)).Distinct())
                    yield return _m.HasColor(_member) ? ($"{_m.GetEntityId()}", typeof(Color), () => _m.GetColor(_member), _v => _m.SetColor(_member, (Color)_v))
                        : ($"{_m.GetEntityId()}", typeof(float), () => _m.GetFloat(_member), _v => _m.SetFloat(_member, (float)_v));
                yield break;
            }
            if (_target.StartsWith("vol."))
            {
                Volume _volume = FindObjectsByType<Volume>(FindObjectsInactive.Exclude).First(_v => _v.isGlobal);
                VolumeComponent _component = _volume.profile.components.FirstOrDefault(_c => _c.GetType().Name == _target[4..]);
                if (_component == null)
                {
                    Type _kind = typeof(Bloom).Assembly.GetTypes().First(_t => _t.Name == _target[4..] && typeof(VolumeComponent).IsAssignableFrom(_t));
                    _component = _volume.profile.Add(_kind);
                }
                var _parameter = (VolumeParameter)_component.GetType().GetField(_member, GfxAny)!.GetValue(_component);
                PropertyInfo _value = _parameter.GetType().GetProperty("value", GfxAny)!;
                yield return ("", _value.PropertyType, () => _parameter.overrideState ? _value.GetValue(_parameter) : null,
                    _v => { _parameter.overrideState = _v != null; if (_v != null) _value.SetValue(_parameter, _v); });
                yield break;
            }
            IEnumerable<object> _owners = _target switch
            {
                "asset" => new object[] { _asset },
                "cam" => new object[] { Camera.main.GetUniversalAdditionalCameraData() },
                "camera" => new object[] { Camera.main },
                "rs" => new object[] { null },
                "ssao" => _asset.rendererDataList[0].rendererFeatures.Where(_f => _f.GetType().Name == "ScreenSpaceAmbientOcclusion").Select(_f => _f.GetType().GetField("m_Settings", GfxAny)!.GetValue(_f)),
                _ when _target.StartsWith("light:") => FindObjectsByType<Light>(FindObjectsInactive.Include).Where(_l => _l.name.StartsWith(_target[6..])),
                _ when _target.StartsWith("place:") => FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(_l => _l.name == _target[6..]),
                _ when _target.StartsWith("ldata:") => FindObjectsByType<UniversalAdditionalLightData>(FindObjectsInactive.Include).Where(_l => _l.name.StartsWith(_target[6..])),
                _ => FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include).Where(_b => _b.GetType().Name == _target),
            };
            Type _static = _target == "rs" ? typeof(RenderSettings) : null;
            int _n = 0;
            foreach (object _owner in _owners)
            {
                Type _type = _static ?? _owner.GetType();
                PropertyInfo _property = null; FieldInfo _field = null;
                for (Type _t = _type; _t != null && _property == null && _field == null; _t = _t.BaseType)
                {
                    _property = _t.GetProperty(_member, GfxAny); _field = _t.GetField(_member, GfxAny);
                    if (_property != null && !_property.CanWrite && _field == null) _field = null;
                }
                if (_property != null && _property.CanWrite) yield return ($"#{_n++}", _property.PropertyType, () => _property.GetValue(_owner), _v => _property.SetValue(_owner, _v));
                else if (_field != null) yield return ($"#{_n++}", _field.FieldType, () => _field.GetValue(_owner), _v => _field.SetValue(_owner, _v));
                else throw new MissingMemberException(_type.Name, _member);
            }
        }
    }
}
#endif
