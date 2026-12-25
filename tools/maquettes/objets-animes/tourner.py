"""Films variants of the objets-animes mockups into mp4: python tourner.py <out dir> B2 C2 [--ips 60] [--vue pres|entier]
The page draws each frame from its time, so the film is exact whatever the speed of the PC."""
import argparse, http.server, os, subprocess, tempfile, threading, time
a = argparse.ArgumentParser(); a.add_argument("out"); a.add_argument("ids", nargs="+"); a.add_argument("--ips", type=int, default=60); a.add_argument("--vue", default="pres"); a = a.parse_args()
os.makedirs(a.out, exist_ok=True); tmp = tempfile.mkdtemp(prefix="film-"); fini = {}
class H(http.server.BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    def do_POST(self):
        d = self.rfile.read(int(self.headers.get("Content-Length") or 0)); k, n = self.path.strip("/").split("/")
        if k in ("fin", "erreur"): fini[n] = d.decode("utf-8", "replace") if k == "erreur" else ""
        else: os.makedirs(os.path.join(tmp, k), exist_ok=True); open(os.path.join(tmp, k, f"{int(n):05d}.jpg"), "wb").write(d)
        self.send_response(204); self.end_headers()
    def log_message(self, *x): pass
s = http.server.ThreadingHTTPServer(("127.0.0.1", 0), H); threading.Thread(target=s.serve_forever, daemon=True).start()
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
ps = [subprocess.Popen([EDGE, "--headless=new", "--use-angle=d3d11", "--ignore-gpu-blocklist", "--mute-audio", f"--user-data-dir={tmp}/edge-{i}", "--window-size=1600,900",
      f"http://127.0.0.1:5198/objets-animes/film.html?id={i}&ips={a.ips}&vue={a.vue}&vers=http://127.0.0.1:{s.server_port}"]) for i in a.ids]
t0 = time.time()
while len(fini) < len(a.ids) and time.time() - t0 < 100: time.sleep(.3)
for p in ps: subprocess.run(["taskkill", "/F", "/T", "/PID", str(p.pid)], capture_output=True)
for i in a.ids:
    if fini.get(i, "pas fini") != "": print(i, "ECHEC", fini.get(i, "pas fini"), len(os.listdir(os.path.join(tmp, i))) if os.path.isdir(os.path.join(tmp, i)) else 0); continue
    o = os.path.join(a.out, f"{i}.mp4")
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-framerate", str(a.ips), "-i", os.path.join(tmp, i, "%05d.jpg"), "-c:v", "libx264", "-crf", "17", "-preset", "medium", "-pix_fmt", "yuv420p", "-movflags", "+faststart", o], check=True)
    print(i, o, os.path.getsize(o) // 1024, "Ko", len(os.listdir(os.path.join(tmp, i))), "images", round(time.time() - t0, 1), "s")
