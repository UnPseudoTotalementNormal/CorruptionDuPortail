#region

using System.IO;

#endregion

namespace VoiceSystem
{
    /// <summary>
    /// Microphone capture + voice compression used by <see cref="VoiceChatManager"/>: Steam Voice in the game
    /// (<see cref="SteamVoiceCodec"/>), a fake in tests.
    /// </summary>
    public interface IVoiceCodec
    {
        /// <summary>Capture and decoding work on this PC (Steam running).</summary>
        bool IsAvailable { get; }

        /// <summary>Sample rate of the PCM16 mono audio <see cref="Decode"/> produces.</summary>
        int SampleRate { get; }

        /// <summary>Opens / closes the microphone.</summary>
        bool Recording { get; set; }

        /// <summary>Appends the compressed voice captured since the last call to <paramref name="into"/>, as one packet that
        /// <see cref="Decode"/> takes whole (never glued to another one). Returns the byte count.</summary>
        int ReadCaptured(MemoryStream into);

        /// <summary>Replaces <paramref name="pcm"/> with the PCM16 mono decoding of a received packet. Returns the byte count.
        /// <paramref name="stream"/> = whose voice it is (the speaker's seat): a decoder carries its state from one packet to
        /// the next, so each voice needs its own (Steam keeps one per SteamID by itself).</summary>
        int Decode(byte[] compressed, int length, MemoryStream pcm, ulong stream = 0);
    }

    /// <summary>A codec that can fill the place of what was lost on the way (the voice is sent unreliable) with what the
    /// voice was most likely doing, so the sentence keeps its pace and no click is heard.</summary>
    public interface IVoiceConcealer
    {
        /// <summary>What one packet carries, in the unit <see cref="Conceal"/> counts (20 ms frames for Opus): the
        /// packets of a voice are numbered with it, so a listener knows how much is missing.</summary>
        int UnitsIn(byte[] packet);

        /// <summary>Replaces <paramref name="pcm"/> with the sound standing for <paramref name="units"/> lost units of
        /// <paramref name="stream"/>. Returns the byte count (0: nothing known of that voice yet).</summary>
        int Conceal(int units, MemoryStream pcm, ulong stream = 0);
    }
}
