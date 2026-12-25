# Turns the artist's textures (Drive folder "Textures/") into the game's: Assets/Art/Textures/Props/Prop_<Object>[_Kind].png,
# 8-bit, 2048 at most (16-bit PNGs and EXRs saved as .png weigh up to 270 MB on the Drive).
#
#   python prepare_textures.py <drive folder> <repo>/Assets/Art/Textures/Props
#
# Needs ffmpeg on the PATH. Per object, from the .blend's Principled BSDF (tools/art/props/README.md):
#   base        Base Color, sRGB (the board's Alpha map goes in its alpha)
#   _Normal     Normal Map node (OpenGL, same as Unity)
#   _Gloss      URP's metallic-smoothness map: black, smoothness in alpha = 1 - roughness. The file reads its roughness
#               maps as sRGB, so they are linearised first (the look the artist sees in Blender); "rough_linear" is a
#               map the file already reads as Non-Color, taken as is.
#   _Emission   Emission Color, sRGB
# "unlit_cracks": what glows (the emission map, or a texel paler than any stone) is painted black in the base.
import os
import subprocess
import sys

TEXTURES = {
    "ArcaneCube": {"base": "Arcane Cube/Arcane Cube Texture.png", "normal": "Arcane Cube/Arcane Cube Normals.png",
                   "rough_linear": "Arcane Cube/Arcane Cube Roughness.png", "emission": "Arcane Cube/Arcane Cube Emission.png",
                   # its Hue/Saturation node: hue 0.46 (-14.4 degrees), saturation 2
                   "emission_filter": "hue=h=-14.4:s=2",
                   # its pink cracks go black: their light is the emission alone, that the game lowers and puts out (2026-12-25)
                   "unlit_cracks": True},
    "Bell": {"base": "Bell/Bell Texture.png"},
    "ChainPile": {"base": "Chain/Chain Pile Texture.png"},
    "ChainLink": {"base": "Chain/Single Chain.png"},
    "Chair": {"base": "Table/Chair Texture.png"},
    # The rigged corruptor (2026-12-17) reads its diffuse alone: its other maps are on nodes wired to nothing.
    "Corruptor": {"base": "Corruptor/Corruptor Diffuse.png"},
    "CrystalBallBase": {"base": "Crystal Ball/Crystal Ball Base Texture.png"},
    "CrystalSkull": {"base": "Skull/Crystal Skull Texture.png", "normal": "Skull/Crystal Skull Normals.png",
                     "rough": "Skull/Crystal Skull Roughness.png"},
    "LeafHeart": {"base": "Heart/Heart Texture.png", "alpha": "Heart/Heart Transparency.png",
                  "emission": "Heart/Heart Emission.png"},
    "PurpleHand": {"base": "Purple Hand/Purple Hand Diffuse.png", "normal": "Purple Hand/Purple Hand Normals.png",
                   "rough": "Purple Hand/Purple Hand Roughness.png"},
    "Sniper": {"base": "Sniper/Sniper Texture.png"},
    "Table": {"base": "Table/Table Texture.png"},
    "TeddyBear": {"base": "Teddy Bear/Teddy Bear Texture.png"},
    "Timer": {"base": "Timer/Timer Texture.png"},
    "WoodenBoard": {"base": "Wooden Board/Wooden Board Texture.png", "alpha": "Wooden Board/Wooden Board Alpha.png",
                    "normal": "Wooden Board/Wooden Board Normals.png", "rough": "Wooden Board/Wooden Board Roughness.png"},
    "BeaconRobot": {"base": "Robot/Robot Diffuse.png", "normal": "Robot/Robot Normals.png", "rough": "Robot/Robot Roughness.png",
              "emission": "Robot/Robot Eyes Open Emission.png"},
    "Beacon": {"base": "Robot/Beacon Texture.png", "emission": "Robot/Beacon Emission.png"},
    "Totem": {"base": "Totem/Totem Diffuse.png", "normal": "Totem/Totem Normals.png", "rough": "Totem/Totem Roughness.png",
              "emission": "Totem/Totem Emission.png"},
}

SIZE = 2048
SCALE = f"scale='min({SIZE},iw)':'min({SIZE},ih)':flags=lanczos"
# sRGB -> linear, close enough for a roughness or an alpha mask.
LINEAR = "pow(lum(X,Y)/255,2.2)"


def ffmpeg(inputs, graph, out, pix_fmt):
    command = ["ffmpeg", "-v", "error", "-y"]
    for path in inputs:
        command += ["-i", path]
    command += ["-filter_complex", graph, "-frames:v", "1", "-pix_fmt", pix_fmt, out]
    subprocess.run(command, check=True)


def unlit_cracks(target):
    """Prop_X.png in place: black where Prop_X_Emission.png glows or where the base is pale."""
    # f = how much of a crack this texel is, from linear values: the glow's red, or a luminance between 0.42 and 0.62.
    def lin(value):
        return f"pow({value}/255,2.2)"
    pale = f"clip(({lin('r(X,Y)')}*0.4+{lin('g(X,Y)')}*0.3+{lin('b(X,Y)')}*0.3-0.42)/0.2,0,1)"
    crack = f"st(0,{pale});st(1,max({lin('alpha(X,Y)')},ld(0)*ld(0)*(3-2*ld(0))))"
    def channel(name, black):  # 0.85 on the stones, almost nothing in the cracks (linear factors on an sRGB value)
        return f"{crack};{name}(X,Y)*pow(0.85+({black}-0.85)*ld(1),1/2.2)"
    graph = (f"[1]format=gbrp,extractplanes=r[e];[0]format=gbrp[c];[c][e]alphamerge,format=gbrap,"
             f"geq=r='{channel('r', 0.05)}':g='{channel('g', 0.012)}':b='{channel('b', 0.012)}':a='255',format=rgb24")
    ffmpeg([target + ".png", target + "_Emission.png"], graph, target + "_tmp.png", "rgb24")
    os.replace(target + "_tmp.png", target + ".png")


def main(drive, out):
    textures = os.path.join(drive, "Textures")
    os.makedirs(out, exist_ok=True)
    only = [name for name in os.environ.get("ONLY", "").split(",") if name]  # ONLY=ArcaneCube,Totem: just these
    for name, maps in TEXTURES.items():
        if only and name not in only:
            continue
        src = {kind: os.path.join(textures, path) for kind, path in maps.items() if kind not in ("emission_filter", "unlit_cracks")}
        target = os.path.join(out, f"Prop_{name}")
        if "alpha" in src:
            ffmpeg([src["base"], src["alpha"]],
                   f"[0]{SCALE},format=rgb24[c];[1]{SCALE},format=gray,geq=lum='255*{LINEAR}'[a];[c][a]alphamerge",
                   target + ".png", "rgba")
        else:
            ffmpeg([src["base"]], f"[0]{SCALE},format=rgb24", target + ".png", "rgb24")
        if "normal" in src:
            ffmpeg([src["normal"]], f"[0]{SCALE},format=rgb24", target + "_Normal.png", "rgb24")
        if "rough" in src:
            ffmpeg([src["rough"]],
                   f"[0]{SCALE},format=gray,geq=lum='255*(1-{LINEAR})'[g];"
                   f"color=black:s={SIZE}x{SIZE},format=rgb24[k];[k][g]scale2ref[k2][g2];[k2][g2]alphamerge",
                   target + "_Gloss.png", "rgba")
        if "rough_linear" in src:
            ffmpeg([src["rough_linear"]],
                   f"[0]{SCALE},format=gray,geq=lum='255-lum(X,Y)'[g];"
                   f"color=black:s={SIZE}x{SIZE},format=rgb24[k];[k][g]scale2ref[k2][g2];[k2][g2]alphamerge",
                   target + "_Gloss.png", "rgba")
        if "emission" in src:
            tint = "," + maps["emission_filter"] if "emission_filter" in maps else ""
            ffmpeg([src["emission"]], f"[0]{SCALE},format=rgb24{tint}", target + "_Emission.png", "rgb24")
        if "unlit_cracks" in maps:
            unlit_cracks(target)
        print("PREPARED", name, sorted(maps))


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
