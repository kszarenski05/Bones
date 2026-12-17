# SPDX-License-Identifier: CC-BY-NC-SA-4.0
# Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
# Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
# Draws the app icon: a jolly roger (skull over crossed bones) in cream on the dark rounded tile.
# Writes it twice: as the PNG named (app/icon.png, the icon Godot shows) and, beside it with the
# same name, as a Windows .ico of every usual size (app/icon.ico: Bones.exe's icon, and the one
# on the window's title bar and the taskbar).
#   python tools/icon/make_icon.py app/icon.png
from PIL import Image, ImageDraw, ImageFilter
import math, os, sys
S = 4                      # supersampling
N = 256 * S
img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
# tile, with the same top-to-bottom shade as before
tile = Image.new("RGBA", (N, N), (0, 0, 0, 0))
top, bottom = (36, 41, 54), (24, 28, 38)
grad = Image.new("RGBA", (N, N))
gd = ImageDraw.Draw(grad)
for y in range(N):
    t = y / (N - 1)
    gd.line([(0, y), (N, y)], fill=tuple(round(top[i] + (bottom[i] - top[i]) * t) for i in range(3)) + (255,))
mask = Image.new("L", (N, N), 0)
ImageDraw.Draw(mask).rounded_rectangle([6 * S, 6 * S, N - 6 * S, N - 6 * S], radius=44 * S, fill=255)
img.paste(grad, (0, 0), mask)
d = ImageDraw.Draw(img)
cream, dark = (236, 229, 211, 255), (28, 32, 43, 255)
def P(x, y): return (x * S, y * S)
def bone(x0, y0, x1, y1, w=15, knob=12.5):
    d.line([P(x0, y0), P(x1, y1)], fill=cream, width=int(w * S))
    ang = math.atan2(y1 - y0, x1 - x0)
    for (x, y, sgn) in ((x0, y0, -1), (x1, y1, 1)):
        for side in (-1, 1):
            cx = x + sgn * math.cos(ang) * 3 + side * -math.sin(ang) * 8.5
            cy = y + sgn * math.sin(ang) * 3 + side * math.cos(ang) * 8.5
            d.ellipse([P(cx - knob, cy - knob), P(cx + knob, cy + knob)], fill=cream)
# crossed bones behind the skull
bone(52, 150, 204, 214)
bone(204, 150, 52, 214)
# a dark rim so the skull reads in front of the bones
def skull(fill, grow):
    g = grow
    d.ellipse([P(70 - g, 38 - g), P(186 + g, 150 + g)], fill=fill)                       # cranium
    d.rounded_rectangle([P(96 - g, 128 - g), P(160 + g, 184 + g)], radius=int((12 + g) * S), fill=fill)   # jaw
skull(dark, 7)
skull(cream, 0)
# eye sockets, nose, teeth
d.ellipse([P(88, 86), P(120, 122)], fill=dark)
d.ellipse([P(136, 86), P(168, 122)], fill=dark)
d.polygon([P(128, 120), P(118, 142), P(138, 142)], fill=dark)
for x in (112, 128, 144):
    d.line([P(x, 156), P(x, 184)], fill=dark, width=int(4.5 * S))
d.line([P(100, 156), P(156, 156)], fill=dark, width=int(4 * S))
out = img.resize((256, 256), Image.LANCZOS)
out.save(sys.argv[1])
# Each size of the .ico is drawn down from the large drawing, so the small ones stay sharp.
ICO_SIZES = (16, 24, 32, 48, 64, 128, 256)
ico = os.path.splitext(sys.argv[1])[0] + ".ico"
out.save(ico, format="ICO", sizes=[(s, s) for s in ICO_SIZES],
         append_images=[img.resize((s, s), Image.LANCZOS) for s in ICO_SIZES if s != 256])
print("Drew " + sys.argv[1] + " and " + ico)
