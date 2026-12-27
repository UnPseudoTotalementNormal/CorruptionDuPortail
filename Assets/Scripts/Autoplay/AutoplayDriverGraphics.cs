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
using CorruptionDuPortail.Domain;
using GameLogic;
using GameLogic.GameStates;
using Presentation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Autoplay
{
    /// <summary>
    /// Live bench of the graphics settings (maquettes reglages-graphiques v1), host only (<c>-autoplay-gfx-live folder</c>): the first night is held, then each
    /// <c>folder/ask.txt</c> dropped there is played line by line in the real game and answered by <c>folder/done.txt</c>.
    /// <c>set target.member=value</c> (targets: asset, ssao, cam, camera, rs, vol.Bloom, light:Name, ldata:Name, mat:Name),
    /// <c>reset</c> (everything back as built), <c>turn 1|0</c> (the player's own turn), <c>day</c> (on to the vote, held),
    /// <c>look yaw pitch</c>, <c>rows 0|1</c> (both off the screen, as at a chaining), <c>key 1|2</c> (the player's keys),
    /// <c>vote card</c> (the player's real vote; by day a card's number is its place, 0 = the player's own), <c>lift card|all metres</c>, <c>hover card 0|1</c>, <c>feature Name=0|1</c>,
    /// <c>level High|Normal|Light</c>, <c>tree</c>, <c>wait s</c>, <c>shot path</c>, <c>cost label seconds</c>,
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
                case "key": { var _rows = FindFirstObjectByType<DayScreenRows>(); if (_words[0] == "1") _rows.ToggleCards(); else _rows.ToggleRoles(); return null; }
                case "vote": ((VoteState)CurrentState).OnPlayerVoted(GfxCards()[int.Parse(_words[0])].characterInfo.ownerClientId.Value); return GfxWait(0.6f);
                case "lift": GfxLift(_words); return null;
                case "hover": GfxCards()[int.Parse(_words[0])].DriveHover(_words[1] == "1"); return null;
                case "role": GfxRole(int.Parse(_words[0]), _words[1] == "1"); return null;
                case "board": FindFirstObjectByType<Board.UI.CharacterBar.CharactersBar>().ResetCharactersBar(characterManager.GetCharacters(false)); return GfxWait(0.2f);
                case "level": ImageQuality.UseForThisSession(Enum.Parse<ImageQualityChoice>(_words[0])); return null;
                case "feature": GfxFeature(_rest); return null;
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

        // The pointer on a print of the roles' board, as the UI sends it: "role 3 1" (the bar's own order), then "role 3 0".
        private static void GfxRole(int _index, bool _on)
        {
            var _print = FindFirstObjectByType<Board.UI.CharacterBar.CharactersBar>().charactersBarObjects[_index];
            var _data = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
            if (_on) UnityEngine.EventSystems.ExecuteEvents.Execute(_print.gameObject, _data, UnityEngine.EventSystems.ExecuteEvents.pointerEnterHandler);
            else UnityEngine.EventSystems.ExecuteEvents.Execute(_print.gameObject, _data, UnityEngine.EventSystems.ExecuteEvents.pointerExitHandler);
        }

        private static Board.Card[] GfxCards() => FindFirstObjectByType<DayScreenRows>() is { IsActive: true } ? BoardManager.instance.visibleCards.ToArray()
            : FindObjectsByType<Board.Card>(FindObjectsInactive.Exclude).OrderBy(_c => -Mathf.Round(_c.transform.position.z)).ThenBy(_c => _c.transform.position.x).ToArray();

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
            QualitySettings.vSyncCount = 0; // a change of level gives it back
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
                "art" => Resources.FindObjectsOfTypeAll<Board.UI.CharacterBar.RoleBoardArt>(), // then "board" to draw it again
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
