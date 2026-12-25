"""Backgrounds, cards and films of the objets-animes mockups, cut from real captures of the game (autoplay, 1600 x 900).
python fonds.py <AutoplayRuns> <images of the asset tracker>"""
import glob, os, subprocess, sys
import cv2, numpy as np
R, X = sys.argv[1], sys.argv[2]
ICI = os.path.dirname(os.path.abspath(__file__)); D = ICI + "/img"; os.makedirs(D, exist_ok=True)
lis = lambda p: cv2.imdecode(np.fromfile(p, np.uint8), 1)
def lit(n, f="turn-mine-d1-lit.jpg"):
    p = glob.glob(f"{R}/*{n}*/{f}"); return lis(p[0]) if p else None
def ecris(n, i, q=90): cv2.imencode(".webp", i, [cv2.IMWRITE_WEBP_QUALITY, q])[1].tofile(f"{D}/{n}.webp")
def bois(i, zone, de, source=None):  # wood found at `de`, blended into the light around the zone
    x0, y0, x1, y1 = zone; w, h = x1 - x0, y1 - y0; p = (i if source is None else source)[de[1]:de[1] + h, de[0]:de[0] + w].copy()
    return cv2.seamlessClone(p, i, np.full((h, w), 255, np.uint8), (x0 + w // 2, y0 + h // 2), cv2.NORMAL_CLONE)
def colle(i, src, zone, doux=2.0):
    x0, y0, x1, y1 = zone; m = np.zeros(i.shape[:2], np.float32); m[y0:y1, x0:x1] = 1; m = (cv2.GaussianBlur(m, (0, 0), doux) if doux else m)[..., None]
    return (i * (1 - m) + src * m).astype(np.uint8)
coupe = lambda i, z: i[z[1]:z[3], z[0]:z[2]].copy()
mage, rep, tec, mage2, robot = lit("obj-mage-seed"), lit("obj-repenti"), lit("obj-techno"), lit("obj-mage-seed", "turn-mine-d2-lit.jpg"), lit("obj-robot2")
uges = cv2.flip(lit("film-uges"), 0)  # this one comes out upside down (a capture taken while filming)

# the row without its objects: what one capture hides, another one shows ; the two small spots left are wood
rang = robot.copy(); X0, X1, Y0, Y1, DE = 710, 806, 704, 796, 828
m = np.zeros(rep.shape[:2], np.float32); m[Y0:Y1, X0:X1] = 1; m = cv2.GaussianBlur(m, (0, 0), 3)[..., None]; p = robot.copy()
col = lambda x: robot[735:785, x - 4:x + 4].reshape(-1, 3).mean(0)
g0, g1 = col(X0 - 14) / col(DE - 4), col(X1 + 14) / col(DE + X1 - X0 + 4)
for x in range(X0 - 10, X1 + 10): k = np.clip((x - X0) / (X1 - X0), 0, 1); p[Y0 - 10:Y1 + 10, x] = np.clip(robot[Y0 - 10:Y1 + 10, x + DE - X0] * (g0 * (1 - k) + g1 * k), 0, 255)
rang = (rang * (1 - m) + p * m).astype(np.uint8); rang = colle(rang, tec, (704, 794, 822, 834), 1.5)
def sans_objets(i, x0=588, x1=948):
    j = colle(i, rang, (677, 664, 924, 686), 0); j = colle(j, rang, (x0, 664, 677, 690), 0); j = colle(j, rang, (924, 664, x1, 690), 0)
    m = np.zeros(i.shape[:2], np.float32); m[684:834, x0:x1] = 1; m = cv2.GaussianBlur(m, (0, 0), 3); m[:684] = 0; m = m[..., None]
    return (j * (1 - m) + rang * m).astype(np.uint8)
C4, C3 = (935, 291, 1053, 454), (806, 291, 924, 454)
sans_carte = lambda i, z, m=8: bois(i, (z[0] - m, z[1] - 6, z[2] + m + 6, z[3] + m), (1108, 470), rep)

f = sans_objets(mage); ecris("mage", sans_carte(f, C4)); ecris("mage_cube", colle(sans_carte(f, C4), mage, (764, 674, 898, 816), 2.5))
dos = coupe(rep, C4); lo = coupe(mage, (748, 291, 795, 314)); dos[0:23, 748 - 677:795 - 677] = lo; ecris("dos4", dos, 95)
face = colle(mage2, np.roll(rep, 518, 1), (1008, 392, 1056, 428), 2); ecris("repenti4", coupe(face, C4), 95)
f = sans_objets(rep); ecris("repenti", sans_carte(f, C3)); ecris("dos3r", coupe(rep, C3), 95)
vu = coupe(rep, C3); vu[0:23, 748 - 677:795 - 677] = coupe(mage, (748, 519, 795, 542)); ecris("dos3r_vu", vu, 95)
def rond(i, cx, cy, r, n):
    k = 6; p = cv2.resize(i[cy - r - 1:cy + r + 1, cx - r - 1:cx + r + 1], None, fx=k, fy=k, interpolation=cv2.INTER_CUBIC); a = np.zeros(p.shape[:2], np.uint8); cv2.circle(a, (p.shape[1] // 2, p.shape[0] // 2), int((r - .3) * k), 255, -1, cv2.LINE_AA)
    s = cv2.resize(np.dstack([p, a]), None, fx=1 / k, fy=1 / k, interpolation=cv2.INTER_AREA); ecris(n, s, 98)
rond(mage, 695, 649, 13, "lotus_marque"); ecris("logos_corrompu", coupe(mage, (748, 519, 795, 542)), 98)
ecris("uges", sans_objets(uges)); ecris("uges_jeu", uges)
ecris("robot", sans_objets(robot)); ecris("robot_jeu", robot)
ecris("mage_jeu", mage); ecris("repenti_jeu", rep)

# films of the game, 30 images a second
r = sorted(glob.glob(f"{R}/*film-uges*/rec-001*/f*")); z = (585, 676, 1005, 830)
bande = np.vstack([coupe(lis(p), z) for p in r[1:21]]); ecris("bave_jeu", bande, 86); print("bave", bande.shape)
os.makedirs(ICI + "/film", exist_ok=True)
def film(n, dossier, a, b, crop, w):
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-framerate", "30", "-start_number", str(a), "-i", dossier, "-frames:v", str(b - a), "-vf", f"{crop}scale={w}:-2:flags=lanczos", "-c:v", "libx264", "-crf", "21", "-preset", "slow", "-pix_fmt", "yuv420p", "-movflags", "+faststart", f"{ICI}/film/{n}.mp4"], check=True); print(n, os.path.getsize(f"{ICI}/film/{n}.mp4"))
nom = lambda p: os.path.dirname(p) + "/f%0" + str(len(os.path.splitext(os.path.basename(p))[0]) - 1) + "d" + os.path.splitext(p)[1]
film("bougie", nom(r[0]), 14, 91, "crop=400:225:860:560,", 1000)
l = sorted(glob.glob(f"{R}/net*/*client1*/rec-001-book*/f*")); film("livre", nom(l[0]), 0, 100, "", 1280)

# the artist's references
for n, o, w in [("K18_image31", "ref_corrupteur", 900), ("I18_image22", "ref_bouche", 330), ("I21_image21", "ref_cube", 685), ("I32_image11", "ref_crane", 500), ("I34_image45", "ref_planche", 600), ("I24_image34", "ref_totem", 500), ("I51_image40", "ref_livre", 1100), ("I53_image33", "ref_toiles", 1500), ("I54_image35", "ref_sang", 1500), ("J40_image25", "ref_horloge", 234)]:
    i = cv2.imdecode(np.fromfile(f"{X}/{n}.png", np.uint8), cv2.IMREAD_UNCHANGED); i = i[..., :3]; k = min(1, w / i.shape[1]); ecris(o, cv2.resize(i, None, fx=k, fy=k, interpolation=cv2.INTER_AREA), 84)

# today, in the game
for n, i, x, y, w in [("jour_mage", mage, 590, 655, 340), ("jour_repenti", rep, 590, 655, 340), ("jour_robot", robot, 590, 655, 340), ("balise_eteinte", rep, 1080, 345, 176), ("balise_rouge", mage, 950, 345, 176)]:
    c = coupe(i, (x, y, x + w, y + round(w * 9 / 16))); ecris(n, cv2.resize(c, (800, 450), interpolation=cv2.INTER_CUBIC), 86)
