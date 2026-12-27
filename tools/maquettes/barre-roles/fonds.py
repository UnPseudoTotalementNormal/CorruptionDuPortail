"""fonds.py : the images the page reads (barre-roles/tex), made from the game's own art. Run from the repository's root."""
from PIL import Image
import os
O = 'tools/maquettes/barre-roles/tex/'
A = 'Assets/Art/Sprites/'
# portrait: file, centre x, centre y and width of the 3:4 crop, in shares of the picture's width
CROPS = {
    'abyss': ('Abyss.jpg', .5, .58, .82), 'chasseuse': ('ChasseuseDePrime.jpg', .53, .62, .8), 'gloubi': ('DrGloubi.png', .47, .7, .94),
    'dryade': ('Dryade.jpg', .5, .5, .75), 'incomplet': ('Incomplet.jpg', .43, .5, .72), 'luma': ('LumaLaCroupiere.png', .5, .66, .94),
    'messager': ('Messager.jpg', .53, 1.06, .8), 'orpheline': ('Orpheline.jpg', .5, .66, .94), 'repenti': ('Repenti.jpg', .5, .55, .8),
    'robot': ('Robot.jpg', .5, .66, .94), 'technomancien': ('Technomancien.jpg', .53, .66, .94), 'uges': ('Uges.jpg', .5, .5, .74), 'vahal': ('Vahal.jpg', .5, .66, .94)}
for k, (f, cx, cy, w) in CROPS.items():
    im = Image.open(A + 'Portraits/' + f).convert('RGB'); W = im.width
    h = w * 4 / 3; x0 = min(max(0, cx - w / 2), 1 - w); y0 = min(max(0, cy - h / 2), im.height / W - h)
    im.crop((round(x0 * W), round(y0 * W), round((x0 + w) * W), round((y0 + h) * W))).resize((288, 384), Image.LANCZOS).save(O + k + '.webp', quality=88)
for k, f in {'logo_innocent': 'Cards/LogoElu.png', 'logo_anomalie': 'Cards/LogoAnomalie.png', 'logo_solitaire': 'Cards/LogoMarginaux.png',
             'm_corrompu': 'T9/Icon_Corrompu.png'}.items():
    im = Image.open(A + f).convert('RGBA'); im = im.crop(im.getbbox()); s = max(im.size); q = Image.new('RGBA', (s, s)); q.paste(im, ((s - im.width) // 2, (s - im.height) // 2))
    q.resize((192, 192), Image.LANCZOS).save(O + k + '.webp', quality=90); print(k, im.size)
Image.open('Assets/Art/Textures/DetectiveWall.png').convert('RGB').save(O + 'liege.webp', quality=90)
Image.open('Assets/Art/Textures/DetectiveWall_Normal.png').convert('RGB').save(O + 'liege_n.webp', quality=92)
Image.open('Assets/Art/Textures/seamless-wood-texture-free-22.jpg').convert('RGB').resize((512, 512), Image.LANCZOS).save(O + 'bois.webp', quality=88)
