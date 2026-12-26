using System;
using CorruptionDuPortail.Domain;
using Diagnostics.Logs;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Presentation
{
    /// <summary>
    /// How finely this PC draws the game (maquettes reglages-graphiques v1, P2): three quality levels of the project (Project
    /// Settings, Quality: « PC », « PC Normal », « PC Light », each with its own URP asset), taken from the graphics card at
    /// launch and one step lighter when the game is slow because of its picture, unless the player picks one in the options.
    /// Never finer again by itself before the next launch: going back and forth would show. Local only, never networked.
    /// </summary>
    public static class ImageQuality
    {
        /// <summary>The PlayerPrefs key of the player's choice.</summary>
        public const string Key = "ImageQuality";

        private static ImageQualityLevel s_automatic;

        /// <summary>The choice changed (another options panel keeps its line in sync).</summary>
        public static event Action Changed;

        public static ImageQualityChoice Choice { get; private set; }
        public static ImageQualityLevel Level { get; private set; }

        /// <summary>The project's quality level of each picture level.</summary>
        public static string QualityName(ImageQualityLevel _level) => _level switch
        {
            ImageQualityLevel.High => "PC",
            ImageQualityLevel.Normal => "PC Normal",
            _ => "PC Light",
        };

        /// <summary>The player's choice, kept for the next launches.</summary>
        public static void Set(ImageQualityChoice _choice)
        {
            PlayerPrefs.SetInt(Key, (int)_choice);
            UseForThisSession(_choice);
        }

        /// <summary>This process only, nothing saved (autoplay: PlayerPrefs are shared by every process of the PC).</summary>
        public static void UseForThisSession(ImageQualityChoice _choice)
        {
            Choice = _choice;
            Apply(ImageQualityRules.LevelOf(_choice, s_automatic));
            Changed?.Invoke();
        }

        /// <summary>The game is slow because of its picture: one step lighter, when the game chooses.</summary>
        internal static void Lighten(double _fps)
        {
            if (Choice != ImageQualityChoice.Automatic || Level == ImageQualityLevel.Light) return;
            ImageQualityLevel _was = Level;
            s_automatic = ImageQualityRules.Lighter(Level);
            Apply(s_automatic);
            GameLog.Info("render", "image.quality.slow", "level", Level, "was", _was, "fps", _fps, "gpu", SystemInfo.graphicsDeviceName);
        }

        private static void Apply(ImageQualityLevel _level)
        {
            Level = _level;
            int _index = Array.IndexOf(QualitySettings.names, QualityName(_level));
            if (_index < 0)
            {
                GameLog.Warn("render", "image.quality.missing", "level", _level, "name", QualityName(_level));
                return;
            }
            if (_index != QualitySettings.GetQualityLevel()) QualitySettings.SetQualityLevel(_index, true);
        }

        private static ImageQualityChoice Saved()
        {
            int _saved = PlayerPrefs.GetInt(Key, 0);
            return Enum.IsDefined(typeof(ImageQualityChoice), _saved) ? (ImageQualityChoice)_saved : ImageQualityChoice.Automatic;
        }

        // Domain reload is disabled: nothing of the last Play stays.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Changed = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Launch()
        {
#if UNITY_EDITOR
            // The Editor keeps the quality level a Play leaves behind.
            int _edited = QualitySettings.GetQualityLevel();
            void GiveBack()
            {
                Application.quitting -= GiveBack;
                QualitySettings.SetQualityLevel(_edited, true);
            }
            Application.quitting += GiveBack;
#endif
            s_automatic = ImageQualityRules.ForCard(SystemInfo.graphicsDeviceName, SystemInfo.graphicsMemorySize);
            UseForThisSession(Saved());
            var _watch = new GameObject(nameof(ImageQualityWatch));
            UnityEngine.Object.DontDestroyOnLoad(_watch);
            _watch.AddComponent<ImageQualityWatch>();
        }
    }

    /// <summary>Times the game's frames while the player looks at it, and asks <see cref="ImageQuality"/> for a lighter picture
    /// when the graphics card cannot follow.</summary>
    internal sealed class ImageQualityWatch : MonoBehaviour
    {
        private const string GameSceneName = "GameScene";
        private readonly SlowPictureWatch _watch = new();
        private readonly FrameTiming[] _timing = new FrameTiming[1];
        private bool _inGame;

        private void Start()
        {
            GameLog.Info("render", "image.quality", "level", ImageQuality.Level, "choice", ImageQuality.Choice,
                "gpu", SystemInfo.graphicsDeviceName, "gpuMb", SystemInfo.graphicsMemorySize);
            SceneManager.activeSceneChanged += OnScene;
            ImageQuality.Changed += _watch.Restart;
            _inGame = SceneManager.GetActiveScene().name == GameSceneName;
        }

        private void OnDestroy()
        {
            SceneManager.activeSceneChanged -= OnScene;
            ImageQuality.Changed -= _watch.Restart;
        }

        private void OnScene(Scene _from, Scene _to)
        {
            _inGame = _to.name == GameSceneName;
            _watch.Restart();
        }

        private void Update()
        {
            // A window left aside is slowed down by the system: nothing to read there.
            if (!_inGame || !Application.isFocused || ImageQuality.Choice != ImageQualityChoice.Automatic || ImageQuality.Level == ImageQualityLevel.Light)
            {
                return;
            }
            FrameTimingManager.CaptureFrameTimings();
            double _card = FrameTimingManager.GetLatestTimings(1, _timing) > 0 ? _timing[0].gpuFrameTime * 0.001 : 0;
            if (_watch.Step(Time.unscaledDeltaTime, _card))
            {
                ImageQuality.Lighten(_watch.Fps);
                LampAir.JustLit(); // its own watch starts again on the lighter picture
            }
        }
    }
}
