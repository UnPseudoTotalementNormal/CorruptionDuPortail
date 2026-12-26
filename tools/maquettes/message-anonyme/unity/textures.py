"""textures.py : the plain envelope paper and the letter sheet of the game, from the envelope's own texture (run from the project root)."""
from PIL import Image, ImageDraw, ImageFilter, ImageChops

D = "Assets/Art/Models/stamp-envelope/"
e = Image.open(D + "envelope_BaseColor.png").convert("RGB")
k = e.size[0] / 1932
plain = e.crop(tuple(int(v * k) for v in (110, 80, 1640, 905))).resize((1024, 580), Image.LANCZOS)
plain.save(D + "LetterEnvelopePlain.png")

W, H = 1240, 900
paper = Image.blend(plain.resize((W, H), Image.LANCZOS), Image.new("RGB", (W, H), (255, 246, 224)), .55)


def side(axis, size, reach):
    """0 far from the edge, 1 on it: the browned border, two slopes as in the mockup."""
    ramp = Image.new("L", (size, 1))
    for i in range(size):
        t = min(i, size - 1 - i) / reach
        a = .34 + (.10 - .34) * t / .35 if t < .35 else .10 * (1 - (t - .35) / .65) if t < 1 else 0
        ramp.putpixel((i, 0), round(a * 255))
    return (ramp if axis == "x" else ramp.transpose(Image.ROTATE_90)).resize((W, H))


brown = Image.new("RGB", (W, H), (132, 88, 40))
for m in (side("x", W, 92), side("y", H, 84)):
    paper = Image.composite(brown, paper, m)
fold = Image.new("RGBA", (W, H), (0, 0, 0, 0))
d = ImageDraw.Draw(fold)
d.line((0, H // 2, W, H // 2), fill=(120, 82, 40, 66), width=3)
d.line((0, H // 2 + 4, W, H // 2 + 4), fill=(255, 250, 232, 128), width=3)
paper.paste(fold, (0, 0), fold)
paper.save(D + "LetterSheet.png")
print(plain.size, paper.size)
