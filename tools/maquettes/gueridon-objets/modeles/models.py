"""Book and tablet variants for the stand (maquettes gueridon-objets v1). Blender: X right, -Y towards the player, Z up.
Game units: the stand's top has a 2.8 radius; the old book block was 1.3 x 1.8 x 0.34, the tablet 1.5 x 2.1 x 0.12."""
import bpy, bmesh, math, sys, os
from mathutils import Vector, Matrix

OUT = sys.argv[sys.argv.index('--') + 1]
os.makedirs(OUT, exist_ok=True)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def mat(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    return m


def assign(obj, name):
    obj.data.materials.clear()
    obj.data.materials.append(mat(name))


def box(name, x0, x1, y0, y1, z0, z1, m, bevel=0.0, segs=2):
    bpy.ops.mesh.primitive_cube_add(size=1, location=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
    o = bpy.context.object
    o.name = name
    o.scale = (x1 - x0, y1 - y0, z1 - z0)
    bpy.ops.object.transform_apply(scale=True)
    if bevel > 0:
        b = o.modifiers.new('b', 'BEVEL')
        b.width = bevel
        b.segments = segs
        bpy.ops.object.modifier_apply(modifier='b')
    assign(o, m)
    return o


def cylinder_y(name, x, z, r, y0, y1, m, verts=32):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=y1 - y0, location=(x, (y0 + y1) / 2, z),
                                        rotation=(math.pi / 2, 0, 0))
    o = bpy.context.object
    o.name = name
    assign(o, m)
    return o


def strip(name, pts, width, m, notch=True):
    """A flat ribbon along a polyline (each point x, y, z), its width along X, a V notch at the end."""
    bm = bmesh.new()
    left, right = [], []
    for p in pts:
        left.append(bm.verts.new((p[0] - width / 2, p[1], p[2])))
        right.append(bm.verts.new((p[0] + width / 2, p[1], p[2])))
    for i in range(len(pts) - 1):
        bm.faces.new((left[i], right[i], right[i + 1], left[i + 1]))
    if notch:
        last = Vector(pts[-1])
        prev = Vector(pts[-2])
        d = (last - prev).normalized() * (-width * 0.6)
        tip = bm.verts.new(tuple(last + d))
        bm.faces.new((left[-1], right[-1], tip))
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    sol = o.modifiers.new('s', 'SOLIDIFY')
    sol.thickness = 0.012
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.modifier_apply(modifier='s')
    assign(o, m)
    return o


def uv_project(o, fit=()):
    """Box projection. Materials in `fit` get their upward faces stretched over their own bounds (a texture shown whole)."""
    me = o.data
    if not me.uv_layers:
        me.uv_layers.new()
    uv = me.uv_layers.active.data
    mw = o.matrix_world
    bounds = {}
    for f in me.polygons:
        name = me.materials[f.material_index].name
        if name in fit and f.normal.z > 0.3:
            for vi in f.vertices:
                v = mw @ me.vertices[vi].co
                b = bounds.setdefault(name, [1e9, 1e9, -1e9, -1e9])
                b[0], b[1] = min(b[0], v.x), min(b[1], v.y)
                b[2], b[3] = max(b[2], v.x), max(b[3], v.y)
    for f in me.polygons:
        name = me.materials[f.material_index].name
        n = f.normal
        for li in f.loop_indices:
            v = mw @ me.vertices[me.loops[li].vertex_index].co
            if name in bounds and n.z > 0.3:
                b = bounds[name]
                uv[li].uv = ((v.x - b[0]) / (b[2] - b[0]), (v.y - b[1]) / (b[3] - b[1]))
            elif abs(n.z) >= max(abs(n.x), abs(n.y)):
                uv[li].uv = (v.x * 0.6, v.y * 0.6)
            elif abs(n.x) > abs(n.y):
                uv[li].uv = (v.y * 0.6, v.z * 0.6)
            else:
                uv[li].uv = (v.x * 0.6, v.z * 0.6)


def finish(name, fit=()):
    objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    for o in objs:
        bpy.context.view_layer.objects.active = o
        o.select_set(True)
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        uv_project(o, fit)
        o.select_set(False)
    # one mesh per variant, its submeshes by material
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    j = bpy.context.object
    j.name = name
    bpy.ops.object.shade_auto_smooth(angle=math.radians(35))
    lo = Vector((min(v.co.x for v in j.data.vertices), min(v.co.y for v in j.data.vertices), min(v.co.z for v in j.data.vertices)))
    hi = Vector((max(v.co.x for v in j.data.vertices), max(v.co.y for v in j.data.vertices), max(v.co.z for v in j.data.vertices)))
    print(name, 'size', tuple(round(c, 3) for c in hi - lo), 'min', tuple(round(c, 3) for c in lo), [m.name for m in j.data.materials])
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + '.fbx'), use_selection=True, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, axis_forward='-Z', axis_up='Y',
                             mesh_smooth_type='FACE', use_mesh_modifiers=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, name + '.blend'))


RIB = ['Rib0', 'Rib1', 'Rib2', 'Rib3', 'Rib4']


def ribbons(xs, y_out, z_top, y_end, z_floor=0.004):
    """The five ribbons of the rule book's tabs (Règles, Vocabulaire, Anomalie, Élu, Marginal), out of the near edge."""
    for i, x in enumerate(xs):
        spread = (i - 2) * 0.05
        pts = [(x, y_out + 0.12, z_top), (x, y_out, z_top - 0.01), (x + spread * 0.3, y_out - 0.05, z_top * 0.5),
               (x + spread * 0.6, y_out - 0.08, z_floor + 0.01), (x + spread, y_end - i * 0.03 * (1 if i % 2 else -0.5), z_floor)]
        strip('Ribbon%d' % i, pts, 0.1, RIB[i])


# ---------- B1: closed grimoire, five ribbons ----------
def closed_book(z0=0.0):
    w, l, t = 1.3, 1.8, 0.34
    box('Back', -w / 2, w / 2, -l / 2, l / 2, z0, z0 + 0.05, 'Leather', 0.015)
    box('Front', -w / 2, w / 2, -l / 2, l / 2, z0 + t - 0.05, z0 + t, 'Leather', 0.015)
    box('Pages', -w / 2 + 0.06, w / 2 - 0.04, -l / 2 + 0.035, l / 2 - 0.035, z0 + 0.05, z0 + t - 0.05, 'Pages', 0.008)
    cylinder_y('Spine', -w / 2 + 0.02, z0 + t / 2, t / 2, -l / 2, l / 2, 'Leather')
    for y in (-0.6, -0.2, 0.2, 0.6):
        cylinder_y('Band', -w / 2 + 0.02, z0 + t / 2, t / 2 + 0.018, y - 0.035, y + 0.035, 'Leather')
    for sy in (-1, 1):  # brass corners on the fore edge, top and bottom covers
        for zc in (z0 + t - 0.055, z0 - 0.005):
            box('Corner', w / 2 - 0.2, w / 2 + 0.012, sy * l / 2 - (0.2 if sy > 0 else -0.2), sy * l / 2 + sy * 0.012,
                zc, zc + 0.06, 'Gold', 0.01)
    # a brass frame line inlaid on the front cover
    for (a, b, c, d) in ((-0.45, 0.45, -0.72, -0.69), (-0.45, 0.45, 0.69, 0.72), (-0.45, -0.42, -0.72, 0.72), (0.42, 0.45, -0.72, 0.72)):
        box('Fillet', a, b, c, d, z0 + t - 0.005, z0 + t + 0.008, 'Gold')
    ribbons([-0.25, -0.1, 0.05, 0.2, 0.35], -l / 2, z0 + t * 0.55, -l / 2 - 0.45)


reset(); closed_book(); finish('Book_B1')


# ---------- B2: open book on the stand, the first spread of the rules ----------
def open_book(rib=True):
    half, l = 1.0, 1.4
    box('CoverL', -half - 0.03, 0.0, -l / 2 - 0.03, l / 2 + 0.03, 0, 0.04, 'Leather', 0.012)
    box('CoverR', 0.0, half + 0.03, -l / 2 - 0.03, l / 2 + 0.03, 0, 0.04, 'Leather', 0.012)
    # the page blocks, their top curving up from the gutter
    bm = bmesh.new()
    n = 24
    def top(x):
        u = min(abs(x) / half, 1.0)
        return 0.06 + 0.13 * math.sin(min(u * 2.2, 1.0) * math.pi / 2) - 0.03 * u
    for side in (-1, 1):
        xs = [side * half * i / n for i in range(n + 1)]
        rowA = [bm.verts.new((x, -l / 2, top(x))) for x in xs]
        rowB = [bm.verts.new((x, l / 2, top(x))) for x in xs]
        botA = [bm.verts.new((x, -l / 2, 0.04)) for x in xs]
        botB = [bm.verts.new((x, l / 2, 0.04)) for x in xs]
        for i in range(n):
            f = (rowA[i], rowA[i + 1], rowB[i + 1], rowB[i]) if side > 0 else (rowA[i + 1], rowA[i], rowB[i], rowB[i + 1])
            bm.faces.new(f).material_index = 0
            fa = (botA[i], botA[i + 1], rowA[i + 1], rowA[i]) if side > 0 else (botA[i + 1], botA[i], rowA[i], rowA[i + 1])
            bm.faces.new(fa).material_index = 1
            fb = (rowB[i], rowB[i + 1], botB[i + 1], botB[i]) if side > 0 else (rowB[i + 1], rowB[i], botB[i], botB[i + 1])
            bm.faces.new(fb).material_index = 1
        e = (botA[-1], rowA[-1], rowB[-1], botB[-1]) if side > 0 else (rowA[-1], botA[-1], botB[-1], rowB[-1])
        bm.faces.new(e).material_index = 1
    me = bpy.data.meshes.new('Spread')
    bm.to_mesh(me)
    o = bpy.data.objects.new('Spread', me)
    bpy.context.collection.objects.link(o)
    me.materials.append(mat('Spread'))
    me.materials.append(mat('Pages'))
    if rib:
        for i, x in enumerate([-0.12, -0.06, 0.0, 0.06, 0.12]):  # out of the gutter, over the near edge
            pts = [(x * 0.3, 0.2, 0.07), (x * 0.5, -l / 2 + 0.1, 0.075), (x, -l / 2, 0.065), (x * 1.5, -l / 2 - 0.06, 0.02),
                   (x * 3, -l / 2 - 0.35 - (i % 2) * 0.06, 0.004)]
            strip('Ribbon%d' % i, pts, 0.07, RIB[i])


reset(); open_book(); finish('Book_B2', fit=('Spread',))


# ---------- B3: the open book on a small lectern facing the player ----------
reset()
open_book()
book = [o for o in bpy.context.scene.objects]
tilt = math.radians(28)
for o in book:
    o.matrix_world = Matrix.Translation((0, 0.15, 0.57)) @ Matrix.Rotation(tilt, 4, 'X') @ o.matrix_world
# lectern: a sloped board on a block of the stand's dark wood
bpy.ops.mesh.primitive_cube_add(size=1)
lec = bpy.context.object
lec.name = 'Lectern'
lec.scale = (2.0, 1.25, 0.06)
bpy.ops.object.transform_apply(scale=True)
lec.matrix_world = Matrix.Translation((0, 0.15, 0.54)) @ Matrix.Rotation(tilt, 4, 'X')
assign(lec, 'Wood')
box('LecternFoot', -0.75, 0.75, -0.25, 0.65, 0, 0.05, 'Wood', 0.02)
bm = bmesh.new()  # the wedge under the board
c = math.cos(tilt); s = math.sin(tilt)
yb, yf = 0.15 + 0.6 * c, 0.15 - 0.6 * c
zb, zf = 0.51 + 0.6 * s, 0.51 - 0.6 * s
pts = [(-0.6, yf, 0.05), (-0.6, 0.55, 0.05), (-0.6, yb - 0.1, zb - 0.05), (0.6, yf, 0.05), (0.6, 0.55, 0.05), (0.6, yb - 0.1, zb - 0.05)]
v = [bm.verts.new(p) for p in pts]
for f in ((v[0], v[1], v[2]), (v[3], v[5], v[4]), (v[0], v[3], v[4], v[1]), (v[1], v[4], v[5], v[2]), (v[2], v[5], v[3], v[0])):
    bm.faces.new(f)
me = bpy.data.meshes.new('Wedge'); bm.to_mesh(me)
wo = bpy.data.objects.new('Wedge', me); bpy.context.collection.objects.link(wo); assign(wo, 'Wood')
box('Ledge', -0.95, 0.95, yf - 0.1, yf + 0.02, zf - 0.05, zf + 0.06, 'Wood', 0.015)
finish('Book_B3', fit=('Spread',))


# ---------- T1 / T2: the tablet as the game draws it, a cork board in a dark wood frame ----------
def cork_tablet():
    w, l = 1.4, 1.95
    box('Base', -w / 2, w / 2, -l / 2, l / 2, 0, 0.08, 'Frame', 0.015)
    r = 0.1
    box('RimN', -w / 2, w / 2, l / 2 - r, l / 2, 0.08, 0.14, 'Frame', 0.02)
    box('RimS', -w / 2, w / 2, -l / 2, -l / 2 + r, 0.08, 0.14, 'Frame', 0.02)
    box('RimW', -w / 2, -w / 2 + r, -l / 2, l / 2, 0.08, 0.14, 'Frame', 0.02)
    box('RimE', w / 2 - r, w / 2, -l / 2, l / 2, 0.08, 0.14, 'Frame', 0.02)
    box('Face', -w / 2 + r, w / 2 - r, -l / 2 + r, l / 2 - r, 0.07, 0.085, 'Face')


reset(); cork_tablet(); finish('Tablet_T1', fit=('Face',))

reset()
cork_tablet()
parts = list(bpy.context.scene.objects)
tilt = math.radians(55)
for o in parts:  # leaning back on a strut, its near edge on a small ledge
    o.matrix_world = Matrix.Translation((0, -0.6, 0.06)) @ Matrix.Rotation(tilt, 4, 'X') @ Matrix.Translation((0, 0.975, 0)) @ o.matrix_world
box('EaselLedge', -0.75, 0.75, -0.75, -0.48, 0, 0.12, 'Wood', 0.02)
strut = box('Strut', -0.06, 0.06, -0.05, 0.05, 0, 1.4, 'Wood', 0.01)
strut.matrix_world = Matrix.Translation((0, 0.65, 0)) @ Matrix.Rotation(math.radians(-22), 4, 'X') @ strut.matrix_world
finish('Tablet_T2', fit=('Face',))


# ---------- T3: a slim slate whose screen glows with the tablet's cork ----------
reset()
w, l = 1.35, 1.9
o = box('Slate', -w / 2, w / 2, -l / 2, l / 2, 0, 0.07, 'Slate', 0.03, 3)
box('Screen', -w / 2 + 0.08, w / 2 - 0.08, -l / 2 + 0.08, l / 2 - 0.08, 0.06, 0.072, 'Screen')
finish('Tablet_T3', fit=('Screen',))
