// The real game chain, as in a game since PR #245: speaker OpusMicCodec (cleaner + leveler + Opus) -> listener decode at
// Steam's playback rate -> listener VoiceLeveler. "avant" = the same chain without the speaker's cleaning (a PC
// microphone before #245). Writes out_<case>_<mode>.wav (24 kHz) next to the inputs.
string dir = @"C:\Users\azert\AppData\Local\Temp\vbench";
UnityEditor.EditorApplication.delayCall += () => {
try {
int playRate = 24000;
var sb = new System.Text.StringBuilder();
var start = typeof(VoiceSystem.OpusMicCodec).GetMethod("StartEncoderForTests", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
var encode = typeof(VoiceSystem.OpusMicCodec).GetMethod("EncodePending", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
string[] modes = { "avant", "Off", "Normal", "Strong" };
foreach (string path in System.IO.Directory.GetFiles(dir, "in_*.wav"))
{
    byte[] wav = System.IO.File.ReadAllBytes(path);
    int p = 12, dataAt = -1, dataLen = 0;
    while (p + 8 <= wav.Length)
    {
        string id = System.Text.Encoding.ASCII.GetString(wav, p, 4);
        int len = System.BitConverter.ToInt32(wav, p + 4);
        if (id == "data") { dataAt = p + 8; dataLen = System.Math.Min(len, wav.Length - p - 8); break; }
        p += 8 + len + (len & 1);
    }
    int n = dataLen / 2;
    var samples = new short[n];
    System.Buffer.BlockCopy(wav, dataAt, samples, 0, n * 2);
    string name = System.IO.Path.GetFileNameWithoutExtension(path).Substring(3);
    foreach (string mode in modes)
    {
        CorruptionDuPortail.Domain.NoiseReduction strength = mode == "Off" ? CorruptionDuPortail.Domain.NoiseReduction.Off
            : mode == "Strong" ? CorruptionDuPortail.Domain.NoiseReduction.Strong : CorruptionDuPortail.Domain.NoiseReduction.Normal;
        System.Func<CorruptionDuPortail.Domain.NoiseReduction> pick = mode == "avant" ? null : () => strength;
        var speaker = new VoiceSystem.OpusMicCodec(() => "", 48000, pick);
        CorruptionDuPortail.Domain.IFrameDenoiser model = mode == "avant" ? null : VoiceSystem.RnNoiseDenoiser.Create();
        start.Invoke(speaker, new object[] { model });
        var listener = new VoiceSystem.OpusMicCodec(() => "", playRate);
        var leveler = new CorruptionDuPortail.Domain.VoiceLeveler(playRate);
        var outStream = new System.IO.MemoryStream();
        var packet = new System.IO.MemoryStream();
        var pcm = new System.IO.MemoryStream();
        var watch = new System.Diagnostics.Stopwatch();
        int packets = 0, maxBytes = 0;
        for (int at = 0; at < n; at += 2880)
        {
            int count = System.Math.Min(2880, n - at);
            var chunk = new short[count];
            System.Array.Copy(samples, at, chunk, 0, count);
            watch.Start();
            speaker.Feed(chunk, 1, 48000);
            packet.SetLength(0);
            int bytes = (int)encode.Invoke(speaker, new object[] { packet });
            watch.Stop();
            if (bytes <= 0) continue;
            packets++;
            maxBytes = System.Math.Max(maxBytes, bytes);
            int decoded = listener.Decode(packet.ToArray(), bytes, pcm, 1);
            if (decoded <= 0) { sb.Append("DECODE FAIL " + name + " " + mode + "\n"); continue; }
            leveler.Process(pcm.GetBuffer(), decoded);
            outStream.Write(pcm.GetBuffer(), 0, decoded);
        }
        var clean = speaker.Cleaner;
        string stats = clean == null ? "" : $" rawRough={clean.Burst.Roughness:F2} clipped%={100.0 * clean.Burst.Clipped / System.Math.Max(1, clean.Burst.Samples):F2} repaired%={100.0 * clean.Burst.Repaired / System.Math.Max(1, clean.Burst.Samples):F2} voice={clean.Burst.Voice:F2} underflow={clean.Burst.Underflow} denoising={clean.Denoising}";
        sb.Append($"{name} {mode}: in={n / 48000.0:F2}s out={outStream.Length / 2.0 / playRate:F2}s packets={packets} maxBytes={maxBytes} speakerCpu={watch.Elapsed.TotalMilliseconds / (n / 48000.0) / 10.0:F2}%{stats}\n");
        byte[] body = outStream.ToArray();
        using (var f = new System.IO.FileStream(System.IO.Path.Combine(dir, $"out_{name}_{mode}.wav"), System.IO.FileMode.Create))
        using (var w = new System.IO.BinaryWriter(f))
        {
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + body.Length); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(playRate); w.Write(playRate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(body.Length); w.Write(body);
        }
        speaker.Dispose();
    }
}
sb.Append("model=" + (VoiceSystem.RnNoiseDenoiser.LastError ?? "ok"));
System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "result.txt"), sb.ToString());
} catch (System.Exception e) { System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "result.txt"), "ERR " + e); }
};
return "queued";
