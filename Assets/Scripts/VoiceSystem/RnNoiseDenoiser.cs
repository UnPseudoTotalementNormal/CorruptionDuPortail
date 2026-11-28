#region

using System;
using System.Runtime.InteropServices;
using CorruptionDuPortail.Domain;

#endregion

namespace VoiceSystem
{
    /// <summary>
    /// RNNoise (xiph, BSD-3, v0.2 with its model), the noise model of <see cref="VoiceCleaner"/>: a small recurrent
    /// network that keeps a voice and removes what is not one, 10 ms at a time, well under 1 % of a core per voice.
    /// Native plugins in Assets/Plugins/RNNoise (Windows x64 dll, macOS x86_64 dylib), rebuilt by tools/rnnoise/build.sh.
    /// One instance per voice: the network keeps a state between frames.
    /// </summary>
    public sealed class RnNoiseDenoiser : IFrameDenoiser
    {
        private const string Library = "rnnoise";

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr rnnoise_create(IntPtr model);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern void rnnoise_destroy(IntPtr state);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern float rnnoise_process_frame(IntPtr state, float[] output, float[] input);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int rnnoise_get_frame_size();

        private IntPtr _state;

        private RnNoiseDenoiser(IntPtr state) => _state = state;

        /// <summary>Why the last <see cref="Create"/> failed (null when it worked): the library missing on this platform.</summary>
        public static string LastError { get; private set; }

        /// <summary>A new model, or null when the native library cannot be loaded here (the voice then goes without it).</summary>
        public static RnNoiseDenoiser Create()
        {
            try
            {
                if (rnnoise_get_frame_size() != VoiceCleaner.DenoiseFrame)
                {
                    LastError = "frame size " + rnnoise_get_frame_size();
                    return null;
                }
                IntPtr _state = rnnoise_create(IntPtr.Zero);
                if (_state == IntPtr.Zero)
                {
                    LastError = "create returned null";
                    return null;
                }
                LastError = null;
                return new RnNoiseDenoiser(_state);
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException)
            {
                LastError = e.GetType().Name + ": " + e.Message;
                return null;
            }
        }

        public float Process(float[] output, float[] input) =>
            _state == IntPtr.Zero ? Passthrough(output, input) : rnnoise_process_frame(_state, output, input);

        private static float Passthrough(float[] output, float[] input)
        {
            Array.Copy(input, output, VoiceCleaner.DenoiseFrame);
            return 1f;
        }

        public void Dispose()
        {
            if (_state != IntPtr.Zero)
            {
                rnnoise_destroy(_state);
                _state = IntPtr.Zero;
            }
        }
    }
}
