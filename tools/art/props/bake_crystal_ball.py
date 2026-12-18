# Bakes the colour of Gloubi's crystal ball into Assets/Art/Textures/Props/Prop_CrystalBall.png. In the .blend the ball is a
# Glass BSDF tinted by a Color Ramp over a 3D Noise Texture (dark to bright blue), which neither FBX nor URP can carry: the
# ramp's colour is baked on the ball's UVs, and PropsAssetBuilder's "Crystal Ball" look turns it into a URP glass.
#
#   blender -b --disable-autoexec "Corrupted - Assets.blend" --python bake_crystal_ball.py -- <repo>/Assets/Art/Textures/Props/Prop_CrystalBall.png
import sys

import bpy

OUT = sys.argv[sys.argv.index("--") + 1]

ball = bpy.data.objects["Crystal Ball"]
tree = bpy.data.materials["Crystal Ball"].node_tree
emission = tree.nodes.new("ShaderNodeEmission")
tree.links.new(tree.nodes["Color Ramp"].outputs["Color"], emission.inputs["Color"])
tree.links.new(emission.outputs[0], tree.nodes["Material Output"].inputs["Surface"])
image = bpy.data.images.new("CrystalBallBake", 1024, 1024)
target = tree.nodes.new("ShaderNodeTexImage")
target.image = image
tree.nodes.active = target

scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = 4
scene.cycles.device = "CPU"
for obj in bpy.context.view_layer.objects:
    obj.select_set(False)
ball.hide_set(False)
ball.select_set(True)
bpy.context.view_layer.objects.active = ball
bpy.ops.object.bake(type="EMIT", margin=8)
image.filepath_raw = OUT
image.file_format = "PNG"
image.save()
print("BAKED", OUT)
