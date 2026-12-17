string outPath = @"C:\Users\azert\AppData\Local\Temp\vlab\open.txt";
UnityEditor.EditorApplication.delayCall += () => {
var sb = new System.Text.StringBuilder();
try {
FMOD.Factory.System_Create(out FMOD.System sys);

sb.AppendLine("init " + sys.init(8, FMOD.INITFLAGS.NORMAL, System.IntPtr.Zero));
sys.getRecordNumDrivers(out int n, out int c);
for (int i = 0; i < n; i++) {
  sys.getRecordDriverInfo(i, out string name, 256, out _, out int rate, out _, out int ch, out FMOD.DRIVER_STATE st);
  if ((st & FMOD.DRIVER_STATE.CONNECTED) == 0 || name.Contains("[loopback]")) continue;
  for (int trial = 0; trial < 3; trial++) {
    var info = new FMOD.CREATESOUNDEXINFO { cbsize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(FMOD.CREATESOUNDEXINFO)), numchannels = ch, format = FMOD.SOUND_FORMAT.PCM16, defaultfrequency = rate, length = (uint)(rate * ch * 2) };
    var w = System.Diagnostics.Stopwatch.StartNew();
    sys.createSound("", FMOD.MODE.OPENUSER | FMOD.MODE.LOOP_NORMAL, ref info, out FMOD.Sound snd);
    FMOD.RESULT r = sys.recordStart(i, snd, true);
    double started = w.Elapsed.TotalMilliseconds, first = -1; uint pos = 0, posAt500 = 0;
    while (w.Elapsed.TotalMilliseconds < 700) { sys.update(); sys.getRecordPosition(i, out pos); if (pos > 0 && first < 0) { first = w.Elapsed.TotalMilliseconds; } System.Threading.Thread.Sleep(1); }
    double end = w.Elapsed.TotalMilliseconds;
    // how much of the recording is exact zeros at the start (the device not giving sound yet)
    snd.@lock(0, pos * (uint)(ch * 2), out System.IntPtr p1, out System.IntPtr p2, out uint l1, out uint l2);
    var raw = new short[l1 / 2]; System.Runtime.InteropServices.Marshal.Copy(p1, raw, 0, raw.Length); snd.unlock(p1, p2, l1, l2);
    int firstSound = -1; for (int k = 0; k < raw.Length; k++) { if (System.Math.Abs((int)raw[k]) > 3) { firstSound = k / ch; break; } }
    var w2 = System.Diagnostics.Stopwatch.StartNew(); sys.recordStop(i); snd.release(); double stop = w2.Elapsed.TotalMilliseconds;
    sb.AppendLine($"{i} {name} {rate}Hz {ch}ch trial{trial}: recordStart={r} returned after {started:F1} ms, first position>0 at {first:F1} ms, position at {end:F0} ms = {pos} samples ({pos * 1000.0 / rate:F0} ms of sound), first non-zero sample at {(firstSound < 0 ? -1 : firstSound * 1000.0 / rate):F0} ms of the recording, stop took {stop:F1} ms");
  }
}
sys.release();
} catch (System.Exception e) { sb.AppendLine("ERR " + e); }
System.IO.File.WriteAllText(outPath, sb.ToString());
};
return "queued";
