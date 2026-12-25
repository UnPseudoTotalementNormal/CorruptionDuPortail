# Le vieux téléphone des maquettes, d'après l'autocollant de Wouh (corps bordeaux, combiné et cadran dorés) : une place
# tenue en attendant le « Old Phone » d'Alex (tableur 3D, ligne 50, pas commencé).
#   blender -b --python telephone.py -- <dossier de sortie> [v2 | fbx]
# Rendus, fond transparent, même caméra : corps.png (sans combiné), combine.png (raccroché, avec son fil), pose.png
# (le combiné posé à côté, avec son fil), sonne.png (le combiné seul, pour le faire trembler).
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene


def mat(name, color, rough, metal=0.0, coat=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if "Coat Weight" in b.inputs:
        b.inputs["Coat Weight"].default_value = coat
    # une peinture qui a vécu : un grain dans la rugosité et la couleur
    n = m.node_tree.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = 7
    n.inputs["Detail"].default_value = 9
    r = m.node_tree.nodes.new("ShaderNodeValToRGB")
    r.color_ramp.elements[0].position, r.color_ramp.elements[1].position = 0.38, 0.62
    r.color_ramp.elements[0].color = (*[c * 0.78 for c in color], 1)
    r.color_ramp.elements[1].color = (*color, 1)
    m.node_tree.links.new(n.outputs["Fac"], r.inputs["Fac"])
    m.node_tree.links.new(r.outputs["Color"], b.inputs["Base Color"])
    return m


RED = mat("bordeaux", (0.30, 0.022, 0.026), 0.38, 0.0, 0.5)
DARK = mat("sombre", (0.05, 0.012, 0.012), 0.5)
GOLD = mat("laiton", (0.80, 0.44, 0.10), 0.36, 0.55)
CORD = mat("fil", (0.42, 0.045, 0.04), 0.6)


def finish(ob, m, bevel=0.0, seg=4, smooth=True):
    ob.data.materials.append(m)
    if bevel:
        b = ob.modifiers.new("b", "BEVEL")
        b.width, b.segments, b.limit_method = bevel, seg, "ANGLE"
    if smooth:
        for p in ob.data.polygons:
            p.use_smooth = True
        w = ob.modifiers.new("w", "WEIGHTED_NORMAL")
        w.keep_sharp = True
    return ob


def loft(name, sections, m, bevel):
    """Une boîte dont chaque étage (z, demi-largeur, y avant, y arrière) est un rectangle."""
    bm = bmesh.new()
    rings = [[bm.verts.new((sx * hw, y, z)) for sx, y in ((-1, y0), (1, y0), (1, y1), (-1, y1))]
             for z, hw, y0, y1 in sections]
    for a, b in zip(rings, rings[1:]):
        for i in range(4):
            bm.faces.new((a[i], a[(i + 1) % 4], b[(i + 1) % 4], b[i]))
    bm.faces.new(rings[0][::-1])
    bm.faces.new(rings[-1])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    ob = bpy.data.objects.new(name, me)
    sc.collection.objects.link(ob)
    return finish(ob, m, bevel, 5)


def cyl(name, r, h, loc, m, rot=None, verts=64, bevel=0.0):
    bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=h, vertices=verts, location=loc)
    ob = bpy.context.object
    ob.name = name
    if rot is not None:
        ob.rotation_mode = "QUATERNION"
        ob.rotation_quaternion = rot
    return finish(ob, m, bevel, 3)


def tube(name, pts, r, m, parent=None, cyclic=False):
    cu = bpy.data.curves.new(name, "CURVE")
    cu.dimensions, cu.bevel_depth, cu.bevel_resolution, cu.resolution_u = "3D", r, 6, 6
    s = cu.splines.new("NURBS")
    s.points.add(len(pts) - 1)
    for p, q in zip(s.points, pts):
        p.co = (*q, 1)
    s.use_endpoint_u, s.order_u, s.use_cyclic_u = True, 3, cyclic
    ob = bpy.data.objects.new(name, cu)
    sc.collection.objects.link(ob)
    cu.materials.append(m)
    if parent:
        ob.parent = parent
    return ob


# --- le corps : semelle, coque qui s'affine, face avant penchée qui porte le cadran
body = [loft("semelle", [(0.0, 1.22, -1.02, 0.86), (0.16, 1.22, -1.02, 0.86)], DARK, 0.06),
        loft("coque", [(0.14, 1.12, -0.94, 0.78), (0.42, 1.05, -0.88, 0.74), (1.12, 0.66, -0.12, 0.60), (1.26, 0.62, -0.06, 0.56)], RED, 0.12)]
a, b = Vector((0, -0.88, 0.42)), Vector((0, -0.12, 1.12))
up = (b - a).normalized()
normal = Vector((1, 0, 0)).cross(up).normalized()
if normal.y > 0:
    normal = -normal
centre = a + (b - a) * 0.50 + normal * 0.03
q = Vector((0, 0, 1)).rotation_difference(normal)
body.append(cyl("cadran", 0.56, 0.10, centre, GOLD, q, bevel=0.03))
body.append(cyl("moyeu", 0.20, 0.10, centre + normal * 0.05, RED, q, bevel=0.03))
side = Vector((1, 0, 0))
for i in range(10):
    t = math.radians(-62 + i * 30)
    p = centre + (side * math.cos(t) + up * math.sin(t)) * 0.385 + normal * 0.045
    body.append(cyl(f"trou{i}", 0.082, 0.03, p, DARK, q, 24))
p = centre + (side * math.cos(math.radians(-88)) + up * math.sin(math.radians(-88))) * 0.44 + normal * 0.09
body.append(cyl("butee", 0.035, 0.2, p, GOLD, q @ Matrix.Rotation(math.radians(90), 4, "X").to_quaternion(), 16))
# --- les deux fourches
for s in (-1, 1):
    body.append(loft("fourche", [(1.20, 0.10, -0.06, 0.52), (1.44, 0.075, 0.02, 0.46)], RED, 0.035))
    body[-1].location.x = s * 0.50
    for y in (-0.03, 0.47):
        bpy.ops.mesh.primitive_uv_sphere_add(radius=0.085, location=(s * 0.50, y, 1.50))
        body.append(finish(bpy.context.object, GOLD))


# --- le combiné : une poignée courbe et deux pavillons, l'origine au milieu
def handset(name):
    root = bpy.data.objects.new(name, None)
    sc.collection.objects.link(root)
    parts = []
    pts = [(x, 0, 0.30 - 0.30 * (abs(x) / 1.12) ** 2.4) for x in [i / 8 * 1.12 for i in range(-8, 9)]]
    parts.append(tube(name + "_poignee", pts, 0.165, GOLD, root))
    for s in (-1, 1):
        rot = Matrix.Rotation(math.radians(s * 14), 4, "Y").to_quaternion()
        c = cyl(name + "_pav", 0.33, 0.20, (s * 1.10, 0, -0.10), GOLD, rot, bevel=0.06)
        d = cyl(name + "_grille", 0.27, 0.06, (s * 1.135, 0, -0.22), DARK, rot, bevel=0.02)
        for o in (c, d):
            o.parent = root
            parts.append(o)
    return root, parts


def coil(name, p0, p1, sag, turns, r=0.075):
    """Le fil en tire-bouchon, de p0 à p1, posé sur la table (sag = ce qu'il s'écarte sur le côté)."""
    pts, n = [], turns * 10
    p0, p1 = Vector(p0), Vector(p1)
    for i in range(n + 1):
        t = i / n
        c = p0.lerp(p1, t) + Vector((sag[0], sag[1], 0)) * math.sin(math.pi * t)
        c.z = max(r + 0.03, p0.lerp(p1, t).z * (1 - math.sin(math.pi * t)) + r)
        k = min(1, 6 * t, 6 * (1 - t))
        u = i / 10 * 2 * math.pi
        pts.append(c + Vector((0, math.cos(u), math.sin(u))) * r * k)
    return tube(name, pts, 0.026, CORD)


hung, hung_parts = handset("raccroche")
hung.location = (0, 0.22, 1.62)
cord_hung = coil("fil_raccroche", (-1.0, 0.35, 0.3), (-1.2, 0.25, 1.36), (-0.55, -0.2), 13)
hung_parts.append(cord_hung)

off, off_parts = handset("decroche")
off.location = (2.35, -0.35, 0.24)
off.rotation_euler = (math.radians(180 - 22), 0, math.radians(66))
cord_off = coil("fil_decroche", (1.05, 0.30, 0.2), (2.62, 0.74, 0.22), (0.10, 0.50), 20)
off_parts.append(cord_off)

# --- lumière : la bougie, à droite, et un peu de nuit froide pour garder la forme
def lamp(kind, loc, energy, color, size):
    l = bpy.data.lights.new(kind, "AREA")
    l.energy, l.color, l.size = energy, color, size
    o = bpy.data.objects.new(kind, l)
    o.location = loc
    o.rotation_mode = "QUATERNION"
    o.rotation_quaternion = (Vector((0.4, 0, 0.6)) - Vector(loc)).to_track_quat("-Z", "Y")
    sc.collection.objects.link(o)


lamp("bougie", (4.2, 1.6, 3.4), 330, (1.0, 0.56, 0.24), 0.8)
lamp("haut", (-1.5, -2.4, 6.0), 150, (1.0, 0.80, 0.62), 3.0)
lamp("bord", (-4.0, 3.2, 2.6), 90, (0.55, 0.62, 1.0), 1.5)

cam = bpy.data.cameras.new("cam")
cam.type, cam.lens = "PERSP", 70
co = bpy.data.objects.new("cam", cam)
target = Vector((0.75, -0.02, 0.55))
el = math.radians(56)
co.location = target + Vector((0, -math.cos(el), math.sin(el))) * 12.5
co.rotation_mode = "QUATERNION"
co.rotation_quaternion = (target - co.location).to_track_quat("-Z", "Y")
sc.collection.objects.link(co)
sc.camera = co

sc.render.engine = "CYCLES"
sc.cycles.samples = 48
sc.cycles.use_denoising = True
try:
    pr = bpy.context.preferences.addons["cycles"].preferences
    pr.compute_device_type = "OPTIX"
    pr.get_devices()
    for d in pr.devices:
        d.use = True
    sc.cycles.device = "GPU"
except Exception as e:  # sans carte graphique : plus lent, même image
    print("rendu processeur :", e)
if "fbx" in sys.argv:
    # le modèle pour Unity : « Corps » et « Combine » (origine au milieu de la poignée), 1 unité Blender = 1 m
    def joint(name, parts, origin):
        out = []
        for o in parts:
            m = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
            m.transform(o.matrix_world)
            n = bpy.data.objects.new(name, m)
            sc.collection.objects.link(n)
            out.append(n)
        bpy.ops.object.select_all(action="DESELECT")
        for n in out:
            n.select_set(True)
        bpy.context.view_layer.objects.active = out[0]
        bpy.ops.object.join()
        r = bpy.context.object
        r.data.transform(Matrix.Translation(-Vector(origin)))
        r.location = origin
        r.name = name
        return r

    # les noms que PropsAssetBuilder.Looks attend
    RED.name, DARK.name, GOLD.name = "Phone Red", "Phone Dark", "Phone Brass"
    bpy.context.view_layer.update()
    corps = joint("Corps", body, (0, 0, 0))
    comb = joint("Combine", [o for o in hung_parts if not o.name.startswith("fil")], tuple(hung.location))
    bpy.ops.object.select_all(action="DESELECT")
    for o in (corps, comb):
        o.select_set(True)
        for i, m in enumerate(o.data.materials):
            print(o.name, i, m.name)
        print(o.name, "faces", len(o.data.polygons))
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "Phone.fbx"), use_selection=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, mesh_smooth_type="FACE", path_mode="STRIP", add_leaf_bones=False)
    print("OK", OUT)
    sys.exit()

sc.render.film_transparent = True
sc.render.resolution_x, sc.render.resolution_y = 900, 760
sc.view_settings.view_transform = "AgX"


def shot(name, shown, held=(), ombre=()):
    for o in tout:
        o.hide_render = o not in shown and o not in held and o not in ombre
        o.is_holdout = o in held
        o.is_shadow_catcher = o in ombre
    sc.render.filepath = os.path.join(OUT, name)
    bpy.ops.render.render(write_still=True)


tout = body + hung_parts + off_parts
if "v2" not in sys.argv:
    shot("corps.png", body)
    shot("combine.png", hung_parts, held=body)
    shot("pose.png", off_parts)
    print("OK", OUT)
    sys.exit()

# --- tour 2 : le téléphone sur sa petite table, vu presque d'aplomb comme le guéridon la nuit. Le combiné décroché se
# couche devant le cadran : tout tient sur le plateau.
ICI = os.path.dirname(os.path.abspath(__file__))
for o in off_parts:
    bpy.data.objects.remove(o)
tout = body + hung_parts
off, off_parts = handset("couche")
off.location = (0.10, -1.60, 0.24)
off.rotation_euler = (math.radians(180 - 16), 0, math.radians(7))
off_parts.append(coil("fil_couche", (1.05, 0.30, 0.2), (1.36, -1.40, 0.2), (0.52, 0.02), 17))


def bois(name, sombre=1.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    n, l, b = m.node_tree.nodes, m.node_tree.links, m.node_tree.nodes["Principled BSDF"]
    t = n.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(os.path.join(ICI, "..", "..", "..", "Assets", "Art", "Materials", "DaySkipTable", "DaySkipTable_Wood.png"))
    c, k = n.new("ShaderNodeTexCoord"), n.new("ShaderNodeMapping")
    k.inputs["Scale"].default_value = (0.19, 0.19, 0.19)
    h = n.new("ShaderNodeHueSaturation")
    h.inputs["Value"].default_value = sombre
    l.new(c.outputs["Object"], k.inputs["Vector"])
    l.new(k.outputs["Vector"], t.inputs["Vector"])
    l.new(t.outputs["Color"], h.inputs["Color"])
    l.new(h.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.6
    return m


BOIS, TRANCHE = bois("bois", 1.5), bois("tranche", 0.7)
CY = -0.42
ronde = [cyl("plateau", 2.25, 0.2, (0, CY, -0.10), BOIS, verts=128, bevel=0.05), cyl("dessous", 2.12, 0.2, (0, CY, -0.28), TRANCHE, verts=96, bevel=0.04)]
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, CY, -0.10))
carre = bpy.context.object
carre.scale = (4.0, 4.0, 0.2)
bpy.ops.object.transform_apply(location=False, scale=True)
carree = [finish(carre, BOIS, 0.07, 4)]
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, CY, -0.30))
c2 = bpy.context.object
c2.scale = (3.7, 3.7, 0.22)
bpy.ops.object.transform_apply(location=False, scale=True)
carree.append(finish(c2, TRANCHE, 0.05, 3))
# le napperon : une dentelle dessinée en coordonnées polaires (alpha), posée sur le plateau carré
import numpy as np
N = 1024
yy, xx = np.mgrid[0:N, 0:N] / (N - 1) * 2 - 1
r, a = np.hypot(xx, yy), np.arctan2(yy, xx)
bord = 0.93 + 0.05 * np.abs(np.cos(a * 12))
plein = (r < bord).astype(float)
for r0, dr, n_, l_ in ((0.86, 0.045, 24, 0.62), (0.70, 0.07, 24, 0.55), (0.53, 0.05, 36, 0.5), (0.40, 0.045, 24, 0.5)):
    phase = (a / (2 * np.pi) * n_) % 1
    plein *= 1 - ((np.abs(r - r0) / dr) ** 2 + (np.abs(phase - 0.5) / (l_ / 2)) ** 2 < 1)
image = bpy.data.images.new("napperon", N, N, alpha=True)
px = np.ones((N, N, 4), dtype=np.float32)
px[..., 0], px[..., 1], px[..., 2], px[..., 3] = 0.80, 0.70, 0.52, plein
image.pixels.foreach_set(px.ravel())
nm = bpy.data.materials.new("napperon")
nm.use_nodes = True
t = nm.node_tree.nodes.new("ShaderNodeTexImage")
t.image = image
b = nm.node_tree.nodes["Principled BSDF"]
nm.node_tree.links.new(t.outputs["Color"], b.inputs["Base Color"])
nm.node_tree.links.new(t.outputs["Alpha"], b.inputs["Alpha"])
b.inputs["Roughness"].default_value = 0.9
bpy.ops.mesh.primitive_plane_add(size=3.62, location=(0, CY, 0.012))
nap = bpy.context.object
nap.data.materials.append(nm)
carree.append(nap)

el = math.radians(74)
target = Vector((0, CY, 0.2))
co.location = target + Vector((0, -math.cos(el), math.sin(el))) * 13
co.rotation_quaternion = (target - co.location).to_track_quat("-Z", "Y")
cam.lens = 82
sc.render.resolution_x = sc.render.resolution_y = 800
tout += off_parts + ronde + carree
shot("v2_ronde.png", body + ronde)
shot("v2_carree.png", body + carree)
for n, t in (("", ronde), ("_c", carree)):  # l'ombre du combiné, prise sur chaque plateau
    shot(f"v2_combine{n}.png", hung_parts, held=body, ombre=t[:1])
    shot(f"v2_pose{n}.png", off_parts, held=body, ombre=t[:1])
# seul, pour la grande table du Messager
shot("v2_seul.png", body)
print("OK", OUT)
