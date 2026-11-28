"""The Admin Kit mod's icon (the picture in the game's mod list and on its website), 256 px.

    python tools/mod_icon.py            writes AdminKit/icon.png
    python tools/mod_icon.py <folder>   also a sheet there, at 256 and 64 px, to judge it by

Made as the game's example mods have theirs (Tools/ModIcons/example_icons.py in the game project): one picture
drawn by hand on 32 px, scaled up by whole pixels, with a shadow on a ground of eight flat bands. The picture is
a shield with a crown on it: the staff of a server. No letters.

Needs Python 3 with Pillow.
"""
import os
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "AdminKit", "icon.png")
SIZE = 256
GROUND = ((84, 88, 100), (26, 28, 36))          # graphite: none of the example mods has it


def scaled(im, size):
    return im.resize((size, size), Image.NEAREST)


def ground(top, bottom):
    """A flat two-tone ground in 8 px steps (pixel look, no smooth gradient)."""
    im = Image.new("RGBA", (SIZE, SIZE))
    d = ImageDraw.Draw(im)
    bands = 8
    for i in range(bands):
        t = i / (bands - 1)
        c = tuple(round(top[k] + (bottom[k] - top[k]) * t) for k in range(3)) + (255,)
        d.rectangle([0, i * SIZE // bands, SIZE, (i + 1) * SIZE // bands], fill=c)
    return im


def shadow(im, alpha=110):
    """The picture as a dark shape, to put under it."""
    a = im.split()[3].point(lambda v: alpha if v > 40 else 0)
    s = Image.new("RGBA", im.size, (0, 0, 0, 0))
    s.putalpha(a)
    return s


def put(base, im, x, y, drop=6):
    base.alpha_composite(shadow(im), (x + drop, y + drop))
    base.alpha_composite(im, (x, y))


def smaller(mask, steps=1):
    """A shape with `steps` pixels taken off all round."""
    grown = Image.new("L", (mask.width + 2, mask.height + 2), 0)       # so the picture's edge counts as outside
    grown.paste(mask, (1, 1))
    for _ in range(steps):
        grown = grown.filter(ImageFilter.MinFilter(3))
    return grown.crop((1, 1, mask.width + 1, mask.height + 1))


def fill(im, mask, colour):
    im.paste(colour, (0, 0), mask)


def half(mask, x0):
    """The part of a shape from column x0 on."""
    out = Image.new("L", mask.size, 0)
    out.paste(mask.crop((x0, 0, mask.width, mask.height)), (x0, 0))
    return out


def shield_art():
    """A shield with a gold rim and a crown on its blue field, 32 px drawn by hand."""
    s = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    edge = (30, 26, 36, 255)
    gold, gold_dark, gold_light = (244, 190, 64, 255), (196, 126, 40, 255), (255, 232, 140, 255)
    blue, blue_dark, blue_light = (62, 110, 196, 255), (40, 72, 150, 255), (110, 160, 232, 255)
    red, red_light = (214, 60, 48, 255), (255, 140, 120, 255)

    # The shield's shape, row by row: half its width from the middle (between columns 15 and 16).
    widths = [12] * 14 + [11, 11, 10, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1]
    shape = Image.new("L", (32, 32), 0)
    d = ImageDraw.Draw(shape)
    for i, w in enumerate(widths):
        d.rectangle([16 - w, 3 + i, 15 + w, 3 + i], fill=255)
    rim, field = smaller(shape), smaller(shape, 3)

    fill(s, shape, edge)
    fill(s, rim, gold)
    fill(s, half(rim, 16), gold_dark)                       # the right half in shade
    lit = ImageChops.subtract(rim, smaller(shape, 2))       # the rim's outer line, lit top and left
    top_left = Image.new("L", (32, 32), 0)
    ImageDraw.Draw(top_left).polygon([(0, 0), (27, 0), (27, 4), (5, 4), (5, 19), (0, 19)], fill=255)
    fill(s, ImageChops.multiply(lit, top_left), gold_light)
    fill(s, field, blue)
    fill(s, half(field, 16), blue_dark)
    d = ImageDraw.Draw(s)
    d.line([(7, 6), (15, 6)], fill=blue_light)              # light along the field's top
    d.line([(7, 6), (7, 15)], fill=blue_light)

    # The crown: three points over a band with jewels, an outline round it.
    crown = Image.new("L", (32, 32), 0)
    c = ImageDraw.Draw(crown)
    c.rectangle([11, 13, 20, 17], fill=255)
    for x0, x1, y in ((11, 12, 11), (15, 16, 9), (19, 20, 11)):
        c.rectangle([x0, y, x1, 13], fill=255)
    c.rectangle([14, 12, 17, 12], fill=255)
    c.point((11, 10), fill=255)
    c.point((20, 10), fill=255)
    fill(s, crown.filter(ImageFilter.MaxFilter(3)), edge)
    fill(s, crown, gold)
    fill(s, half(crown, 16), gold_dark)
    d.line([(11, 10), (11, 14)], fill=gold_light)
    d.line([(15, 9), (15, 12)], fill=gold_light)
    d.point((19, 11), fill=gold)
    d.rectangle([11, 15, 15, 15], fill=gold_light)          # the band
    d.rectangle([16, 15, 20, 15], fill=gold)
    d.rectangle([11, 17, 20, 17], fill=gold_dark)
    d.rectangle([15, 16, 16, 16], fill=red)                 # the jewels
    d.point((15, 16), fill=red_light)
    for x in (12, 19):
        d.point((x, 16), fill=blue_light)
    return s


def mod_icon():
    im = ground(*GROUND)
    put(im, scaled(shield_art(), 224), 16, 16)
    return im.convert("RGB")


def sheet(im, folder):
    """The icon at its own size and at 64 px (as lists show it), on the website's dark page."""
    os.makedirs(folder, exist_ok=True)
    out = Image.new("RGB", (256 + 64 + 72, 256 + 48), (18, 22, 19))
    out.paste(im, (24, 24))
    out.paste(im.resize((64, 64), Image.LANCZOS), (256 + 48, 24))
    path = os.path.join(folder, "admin_kit_mod_icon.png")
    out.save(path)
    return path


def main():
    im = mod_icon()
    im.save(OUT)
    print(OUT)
    if len(sys.argv) > 1:
        print(sheet(im, sys.argv[1]))


if __name__ == "__main__":
    main()
