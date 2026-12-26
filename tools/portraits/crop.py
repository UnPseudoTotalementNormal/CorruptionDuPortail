"""Cuts the full drawings of the roles (tools/portraits/<artist>/) into the portraits the game shows.

    python tools/portraits/crop.py            writes Assets/Art/Sprites/Portraits/<name>
    python tools/portraits/crop.py --preview sheet.jpg   only a sheet: card, book / tablet, roles bar

The card stretches its portrait over its whole face (Card.prefab, 630 x 880, Preserve Aspect off): a drawing of another
shape comes out squashed, so every portrait is cut to that shape here. The book, the tablet and the night sheet crop it a
little more, around the centre. File names, extensions and .meta stay: the portrait enum and every reference hang on them.
"""
import pathlib
import sys

from PIL import Image, ImageDraw

HERE = pathlib.Path(__file__).resolve().parent
OUT = HERE.parents[1] / "Assets/Art/Sprites/Portraits"
SIZE = (732, 1024)  # the card's shape (630 x 880) at the 1024 the .meta allow, in multiples of 4: else Unity rescales it to
#                     733 and can no longer compress it

# drawing -> (portrait file, width kept, left edge, top edge), as shares of the drawing's width, width and height
CUTS = {
    "fishiibo/Vahal.jpg": ("Vahal.jpg", 1.0, 0.0, 0.085),
    "fishiibo/Orpheline.jpg": ("Orpheline.jpg", 1.0, 0.0, 0.06),
    "fishiibo/Robot.jpg": ("Robot.jpg", 1.0, 0.0, 0.06),
    "fishiibo/Technomancien.jpg": ("Technomancien.jpg", 1.0, 0.0, 0.02),
    "fishiibo/Luma.jpg": ("LumaLaCroupiere.png", 1.0, 0.0, 0.08),
    "fishiibo/DrGloubi.jpg": ("DrGloubi.png", 0.893, 0.0, 0.0),
}


def cut(source, width, left, top):
    image = Image.open(HERE / source).convert("RGB")
    w = image.width * width
    h = w * SIZE[1] / SIZE[0]
    x, y = image.width * left, image.height * top
    if h > image.height - y + 1:
        raise SystemExit(f"{source}: the cut is {h:.0f} px high, only {image.height - y:.0f} left under {y:.0f}")
    return image.resize(SIZE, Image.LANCZOS, box=(x, y, x + w, min(image.height, y + h)))


def preview(path):
    sheet = Image.new("RGB", (len(CUTS) * 320, 760), (24, 20, 18))
    draw = ImageDraw.Draw(sheet)
    for i, (source, (name, *box)) in enumerate(CUTS.items()):
        portrait, x = cut(source, *box), i * 320 + 10
        sheet.paste(portrait.resize((300, 419), Image.LANCZOS), (x, 24))
        for share, px, w in ((0.80, x, 150), (0.88, x + 160, 140)):  # book / tablet: one-line name, two-line name
            keep = SIZE[0] / share
            y = (SIZE[1] - keep) / 2
            sheet.paste(portrait.resize((w, round(w / share)), Image.LANCZOS, box=(0, y, SIZE[0], y + keep)), (px, 454))
        sheet.paste(portrait.resize((75, 75), Image.LANCZOS), (x, 660))
        draw.text((x, 6), name, fill="white")
    sheet.save(path, quality=92)


def main():
    if len(sys.argv) == 3 and sys.argv[1] == "--preview":
        return preview(sys.argv[2])
    for source, (name, *box) in CUTS.items():
        portrait = cut(source, *box)
        if name.endswith(".jpg"):
            portrait.save(OUT / name, quality=95, subsampling=0)
        else:
            portrait.save(OUT / name, optimize=True)
        print(name, (OUT / name).stat().st_size // 1024, "KB")


if __name__ == "__main__":
    main()
