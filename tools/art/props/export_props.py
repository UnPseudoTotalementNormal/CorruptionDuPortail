# Exports the artist's props ("Corrupted - Assets.blend") as one FBX per object, ready for Unity.
#
#   blender -b --disable-autoexec "Corrupted - Assets.blend" --python export_props.py -- <repo>/Assets/Art/Models/Props
#
# Run it again when the artist updates the file: same names, so Unity keeps every reference (the FBX guid does not move).
# The chain is exported as one link (without its array): CatChains lays the links itself.
# Each prop is moved to the origin (centre of its footprint, on the ground) and keeps the file's real size, so the table,
# the chair and the small objects stay at the artist's relative scale. A prop's front (Blender -Y) comes out facing Unity -Z,
# the player, with an identity root (the half turn below). Modifiers (bevels, solidify, the chain's array) are applied.
import math
import os
import sys

import bpy
import mathutils

OUT = sys.argv[sys.argv.index("--") + 1]

# With these axes Blender -Y lands on Unity +Z: half a turn puts the prop's front towards the player.
FACE_THE_PLAYER = mathutils.Matrix.Rotation(math.pi, 4, "Z")

# FBX name -> root object in the file; its children come along.
PROPS = {
    "Table": "Table",
    "Chair": "Chair NB",  # the chair without a backrest (2026-12-17); "Seat" is the one with a backrest
    "Timer": "Timer",
    "Candle": "Candle Base",
    "CrystalBall": "Crystal Ball Base",
    "PurpleHand": "Purple Hand",
    "Bell": "Bell Base",
    "CrystalSkull": "Red Crystal Skull",
    "WoodenBoard": "Board",
    "Sniper": "Sniper",
    "Corruptor": "Corruptor Rig",  # 2026-12-17: rigged (body, eyes, teeth, wings); see RIGGED
    "ChainPile": "Chain Pile",
    "ChainLink": "Individual Chain",
    "TeddyBear": "Teddy Bear Head",
    "LeafHeart": "Leaf Heart",
    "ArcaneCube": "Arcane Cube",
    "BeaconRobot": "Robot Body",
    "Totem": "Totem",
    "Beacon": "Beacon",
}


ONE_LINK = "ChainLink"
# Exported with its armature, its wing flap (one loop, constraints baked on the bones) and its mouth (shape key "Key 1",
# 1 = closed): the game animates it (objets-animes v1, 2026-12-25). The shape keys forbid applying the modifiers.
RIGGED = {"Corruptor": "Corruptor Wings Flap"}
# Cut into its loose stones, one object each, the biggest first: the game spreads them while the power is cast.
IN_PIECES = "ArcaneCube"

# Moves a prop's origin (Blender units, before the half turn). The chair without a backrest is 0.3335 shallower than the
# one with a backrest it replaces: its origin goes where the old footprint's centre was, so the seat stays under the cat.
PIVOT_SHIFT = {"Chair": mathutils.Vector((0.0, 0.3335, 0.0))}


def tree(root):
    return [root] + list(root.children_recursive)


def bounds(objects):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    low = mathutils.Vector((1e9, 1e9, 1e9))
    high = -low
    for obj in objects:
        if obj.type != "MESH":
            continue
        evaluated = obj.evaluated_get(depsgraph)
        mesh = evaluated.to_mesh()
        for vertex in mesh.vertices:
            world = evaluated.matrix_world @ vertex.co
            for axis in range(3):
                low[axis] = min(low[axis], world[axis])
                high[axis] = max(high[axis], world[axis])
        evaluated.to_mesh_clear()
    return low, high


def pieces_of(root):
    """The object's loose parts as objects of their own, origins at their centres, the biggest first."""
    if root.data.shape_keys:
        root.shape_key_clear()
    bpy.ops.object.select_all(action="DESELECT")
    root.hide_set(False)
    root.select_set(True)
    bpy.context.view_layer.objects.active = root
    for modifier in list(root.modifiers):
        bpy.ops.object.modifier_apply(modifier=modifier.name)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.separate(type="LOOSE")
    bpy.ops.object.mode_set(mode="OBJECT")
    parts = sorted(bpy.context.selected_objects, key=lambda part: -len(part.data.vertices))
    bpy.ops.object.origin_set(type="ORIGIN_GEOMETRY", center="BOUNDS")
    for index, part in enumerate(parts):
        part.name = f"Stone{index:02d}"
    return parts


def export_rigged(name, root, objects):
    """The armature and its skins, moved like the other props (its root alone carries the move), one loop of its action."""
    low, high = bounds(objects)
    pivot = mathutils.Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
    root.matrix_world = FACE_THE_PLAYER @ mathutils.Matrix.Translation(-pivot) @ root.matrix_world
    action = bpy.data.actions[RIGGED[name]]
    # The file's own track repeats the loop. The wings' constraints lag by a frame, so the first turn does not close on
    # itself (the wing tip jumps 0.69 at the seam); from the second turn on it does, exactly: that one is baked.
    scene = bpy.context.scene
    first, last = (int(frame) for frame in action.frame_range)
    scene.frame_start, scene.frame_end = last, 2 * last - first
    bpy.ops.object.select_all(action="DESELECT")
    root.hide_set(False)
    root.select_set(True)
    bpy.context.view_layer.objects.active = root
    for frame in range(first, last):  # reaches the steady state: a pose depends on the one evaluated before it
        scene.frame_set(frame)
    bpy.ops.object.mode_set(mode="POSE")
    bpy.ops.pose.select_all(action="SELECT")
    bpy.ops.nla.bake(frame_start=scene.frame_start, frame_end=scene.frame_end, only_selected=False, visual_keying=True,
                     clear_constraints=True, use_current_action=False, bake_types={"POSE"})
    bpy.ops.object.mode_set(mode="OBJECT")
    for track in root.animation_data.nla_tracks:
        track.mute = True
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.hide_set(False)
        obj.hide_viewport = False
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(OUT, name + ".fbx"),
        use_selection=True,
        object_types={"ARMATURE", "MESH"},
        use_mesh_modifiers=False,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=True,
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=False,
        bake_anim_simplify_factor=0.0,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        path_mode="STRIP",
    )
    print("EXPORTED", name, "size (m)", [round(v, 3) for v in (high - low)], "frames", scene.frame_start, scene.frame_end)


os.makedirs(OUT, exist_ok=True)
ONLY = [name for name in os.environ.get("ONLY", "").split(",") if name]  # ONLY=Corruptor,ArcaneCube: just these
for name, root_name in PROPS.items():
    if ONLY and name not in ONLY:
        continue
    root = bpy.data.objects[root_name]
    objects = tree(root)
    if name in RIGGED:
        export_rigged(name, root, objects)
        continue
    if name == IN_PIECES:
        objects = pieces_of(root)
        root = objects[0]
    if name == ONE_LINK:
        for modifier in root.modifiers:
            modifier.show_viewport = False
            modifier.show_render = False
        bpy.context.view_layer.update()
    low, high = bounds(objects)
    pivot = mathutils.Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z)) + PIVOT_SHIFT.get(name, mathutils.Vector())
    # Flat, every part at the root: the export's baked axes misplace nested parts (the clock's ring and centre). Unity
    # still finds a part by name (the clock's hands).
    moved = FACE_THE_PLAYER @ mathutils.Matrix.Translation(-pivot)
    saved = {obj: obj.matrix_world.copy() for obj in objects}
    for obj in objects:
        obj.parent = None
    for obj, world in saved.items():
        obj.matrix_world = moved @ world
    bpy.context.view_layer.update()

    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.hide_set(False)
        obj.hide_viewport = False
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root

    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={"MESH"},
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=False,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        path_mode="STRIP",
    )
    print("EXPORTED", name, "size (m)", [round(v, 3) for v in (high - low)])

