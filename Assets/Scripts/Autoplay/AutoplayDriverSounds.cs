#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using Board.UI.PowerBar.Acts;
using CorruptionDuPortail.Domain;
using UnityEngine;

namespace Autoplay
{
    /// <summary>
    /// What the power objects make this player hear. Journal <c>power.sound &lt;sound&gt; volume= act= in-use= game= clock=</c>:
    /// each sound at the moment the game starts it (a film advances picture by picture, so its sound track is put back from
    /// these lines). <c>-autoplay-record-sound</c>, in a run without a film: the mixer goes to <c>fmodoutput.wav</c>, in real time.
    /// </summary>
    public sealed partial class AutoplayDriver
    {
        private readonly HashSet<PowerObjectActor> actorsHeard = new();
        private bool soundRecordStarted;

        /// <summary>The mixer writes to a file: nothing comes out of the PC, so the run's mute must let it play.</summary>
        internal bool RecordsSound => soundRecordStarted;

        private void UpdateSounds()
        {
            if (options.soundRecord && !soundRecordStarted && FMODUnity.RuntimeManager.IsInitialized)
            {
                soundRecordStarted = true;
                // Made to be watched: a client starts at 640 x 360, and an editor's connection error would cover the picture.
                Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
                Debug.developerConsoleEnabled = false;
                RecordFmodOutput();
            }
            if (Time.frameCount % 10 != 0) // a new object of the bar is listened to within a sixth of a second
            {
                return;
            }
            foreach (PowerObjectActor _actor in FindObjectsByType<PowerObjectActor>())
            {
                if (!actorsHeard.Add(_actor))
                {
                    continue;
                }
                PowerObjectActor _heard = _actor;
                _heard.onSound += (_sound, _volume) => Journal.Record("power.sound",
                    System.FormattableString.Invariant($"{_sound} volume={_volume:0.00} act={_heard.ActSeconds:0.000} in-use={_heard.InUse} game={Time.time:0.000} clock={MixerClock()}"));
            }
        }

        // Samples the mixer has played since the game started.
        private static ulong MixerClock()
        {
            FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out FMOD.ChannelGroup _all);
            _all.getDSPClock(out ulong _clock, out _);
            return _clock;
        }
    }
}
#endif
