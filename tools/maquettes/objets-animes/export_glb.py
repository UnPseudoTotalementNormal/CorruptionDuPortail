"""Alex's .blend -> the light .glb of the objets-animes mockups, with what the file animates (mouth shape key, wing flap).
blender -b --disable-autoexec "Corrupted - Assets.blend" --python export_glb.py -- <out dir>"""
import math, os, sys
import bpy, mathutils
OUT = sys.argv[sys.argv.index("--") + 1]
ROOTS = {"corrupteur": "Corruptor Rig", "crane": "Red Crystal Skull", "cube": "Arcane Cube", "totem": "Totem", "balise": "Beacon",
         "horloge": "Timer", "coeur": "Leaf Heart", "main": "Purple Hand", "ours": "Teddy Bear Head", "boule": "Crystal Ball Base"}
bpy.context.preferences.edit.use_global_undo = False
for o in bpy.data.objects:
    if o.type == "MESH":
        for m in list(o.modifiers):
            if m.type == "PARTICLE_SYSTEM": o.modifiers.remove(m)
def bounds(objs):
    dg = bpy.context.evaluated_depsgraph_get(); lo = mathutils.Vector((1e9,) * 3); hi = -lo
    for o in objs:
        if o.type != "MESH": continue
        e = o.evaluated_get(dg); me = e.to_mesh()
        for v in me.vertices:
            w = e.matrix_world @ v.co
            lo = mathutils.Vector(map(min, lo, w)); hi = mathutils.Vector(map(max, hi, w))
        e.to_mesh_clear()
    return lo, hi
ONLY = os.environ.get("ONLY", "")
for name, rn in ROOTS.items():
    if ONLY and name not in ONLY.split(","): continue
    root = bpy.data.objects[rn]; objs = [root] + list(root.children_recursive)
    for o in objs: o.hide_set(False); o.hide_viewport = False
    if root.animation_data:
        for t in root.animation_data.nla_tracks: t.mute = True
    lo, hi = bounds(objs); piv = (lo + hi) / 2
    root.matrix_world = mathutils.Matrix.Translation(-piv) @ root.matrix_world
    bpy.context.view_layer.update()
    if name == "cube":  # each stone its own node, so the pieces can come apart
        root.shape_key_clear(); bpy.ops.object.select_all(action="DESELECT"); root.select_set(True); bpy.context.view_layer.objects.active = root
        bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.separate(type="LOOSE"); bpy.ops.object.mode_set(mode="OBJECT")
        objs = [o for o in bpy.context.selected_objects]; bpy.ops.object.origin_set(type="ORIGIN_GEOMETRY", center="BOUNDS")
        print("CUBE", len(objs), sorted((len(o.data.vertices) for o in objs), reverse=True)[:40])
    if root.animation_data:
        for t in root.animation_data.nla_tracks: t.mute = False
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    rig = name == "corrupteur"
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + ".glb"), export_format="GLB", use_selection=True, export_apply=not rig,
        export_animations=rig, export_animation_mode="NLA_TRACKS", export_morph=rig, export_skins=rig, export_image_format="NONE", export_yup=True)
    print("GLB", name, [round(v, 3) for v in hi - lo], os.path.getsize(os.path.join(OUT, name + ".glb")))
