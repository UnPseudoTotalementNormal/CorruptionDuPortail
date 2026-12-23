"""Blender sans fenêtre : FBX -> GLB léger, plus ses mesures. Usage : blender -b --python fbx2glb.py -- <in.fbx> <out.glb> [faces max]"""
import sys, bpy
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]; src, dst = a[0], a[1]; cap = int(a[2]) if len(a) > 2 else 12000
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src) if hasattr(bpy.ops.import_scene, "fbx") else bpy.ops.wm.fbx_import(filepath=src)
ms = [o for o in bpy.data.objects if o.type == "MESH"]; n = sum(len(o.data.polygons) for o in ms)
if n > cap:
    for o in ms:
        m = o.modifiers.new("d", "DECIMATE"); m.ratio = cap / n
pts = [o.matrix_world @ Vector(c) for o in ms for c in o.bound_box]
print("MESURES", src.split("/")[-1], "objets", [o.name for o in ms][:12], "faces", n, "taille", [round(max(p[i] for p in pts) - min(p[i] for p in pts), 3) for i in range(3)], "matières", [m.name for m in bpy.data.materials][:8],
      "images", [(i.name, tuple(i.size)) for i in bpy.data.images][:6])
bpy.ops.export_scene.gltf(filepath=dst, export_format="GLB", export_apply=True, export_animations=False, export_image_format="JPEG", export_jpeg_quality=80)
