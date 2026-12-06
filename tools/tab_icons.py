"""Pixel-art tab icons of the Admin Kit window (players, ranks, bans, whitelist).

Same recipe as the game's own Tools/UI/menu_pixel_icons.py. Each icon is a
text grid drawn on a 16x16 texel canvas, gets a 1-texel dark outline baked
in (8-neighbour) and is upscaled 8x nearest-neighbour to 128x128 RGBA. The
icons are coloured; the game does not tint them.

    python tab_icons.py            write the PNGs into AdminKit/Icons
    python tab_icons.py --sheet    also write the contact sheet
    python tab_icons.py --dry      only the contact sheet, no repo files

Grid rules: '.' = transparent, any other character is looked up in the
icon's palette (falling back to COMMON). Grids may be smaller than 16x16;
they are centred. Every icon sits on the same icon-only folder tab, so
every drawing is about the same size: 9x9 to 12x10 texels of fill. A
one-texel gap between two shapes closes into an outline line, which is how
heads, bodies and badges are kept apart. No letters, no half-transparent
texels. The contact sheet goes to the system temp folder, never the repo.
"""
import os
import sys
import tempfile
from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT_DIR = os.path.join(ROOT, "AdminKit", "Icons")
SHEET = os.path.join(tempfile.gettempdir(), "admin_kit_tab_icons_sheet.png")

GRID = 16
SCALE = 8
OUTLINE = "#070907"
SURFACE = "#1f2620"    # the window surface, also the active tab
TAB = "#2c362a"        # an inactive tab
PAGE = "#121613"

COMMON = {
    "K": OUTLINE,
    "W": "#ece6d6",    # UI text cream
}

# The game's palettes: people (cream, its shade, the UI muted tone and a
# deeper shade), green and red.
PEOPLE = {"M": "#b9b3a0", "D": "#8e8b7c", "B": "#6a685c"}
GREEN = {"L": "#b4e89c", "M": "#7fc46a", "D": "#4c8a42"}
RED = {"L": "#ff7a70", "M": "#e6524c", "D": "#a8302c"}
# Rank stripes: the UI accent ember with a light and a deep shade.
EMBER = {"L": "#ffb873", "M": "#f08a3c", "D": "#b85c24"}
# A person plus a red sign: the people shades, and the reds as L / R / E.
BANNED = dict(PEOPLE, L=RED["L"], R=RED["M"], E=RED["D"])
# A sheet of paper plus a green check: paper shades, greens as L / G / E.
LIST = dict(PEOPLE, L=GREEN["L"], G=GREEN["M"], E=GREEN["D"])
# An ember banner on a cream pole, on green ground (the greens as G / E).
SPAWN = dict(EMBER, G=GREEN["M"], E=GREEN["D"])

ICONS = {
    # three people, the middle one in front and lit, one behind each side
    "Players": (PEOPLE, [
        ".....WW.....",
        "....WWWW....",
        ".MM.WWWM.MD.",
        "MMM.WWMM.MDD",
        "MMD......DDD",
        "....WWWW....",
        ".M..WWWW..D.",
        "MM.WWWWWM.DD",
        "MD.WWWWMM.DB",
        "MD.WWWMMM.DB",
    ]),
    # two rank chevrons
    "Ranks": (EMBER, [
        "....LL....",
        "...LLMM...",
        "..LLMMMM..",
        ".LLM..MMD.",
        "LLM.LL.MMD",
        "LM.LLMM.MD",
        "..LLMMMM..",
        ".LLM..MMD.",
        "LLM....MMD",
        "LM......MD",
    ]),
    # a person with a red no-entry sign in front
    "Bans": (BANNED, [
        "..WW.......",
        ".WWWW......",
        ".WWWM......",
        "..WM.......",
        "......LRRR.",
        "..WW.LRRRRR",
        ".WWW.RWWWWE",
        "WWWW.RWWWWE",
        "WWWM.RRRREE",
        "WWWM..REEE.",
    ]),
    # a list on a clipboard with a green check in front
    "Whitelist": (LIST, [
        "..DDD......",
        "WWDDDWM....",
        "WWWWWWM....",
        "WBBBBWM....",
        "WWWWWWM....",
        "WBBBWW...LL",
        "WWWWW...LGE",
        "WBBB.L.LGE.",
        "WWWW.GLGE..",
        "WWWW..GE...",
    ]),
    # a banner on a pole, planted on a green mound: the spawn
    "Spawn": (SPAWN, [
        "..WLLLLL..",
        "..WLLMMMM.",
        "..WLMMMMMD",
        "..WMMMMDD.",
        "..WMMDD...",
        "..W.......",
        "..W.......",
        "..W.......",
        ".GGGGGGE..",
        "GGGGGGEEE.",
    ]),
    # the copy button (not a tab): two overlapping sheets, the back one shaded
    "Copy": (PEOPLE, [
        "MMMMMMD....",
        "MMMMMMD....",
        "MMD........",
        "MMD.WWWWWWW",
        "MMD.WBBBBBW",
        "MMD.WWWWWWW",
        "DDD.WBBBBBW",
        "....WWWWWWW",
        "....WBBBWWW",
        "....WWWWWWW",
    ]),
}


def rgba(hex_):
    h = hex_.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), 255)


def render16(palette, rows):
    """Text grid -> 16x16 RGBA with the outline baked in."""
    w = len(rows[0])
    h = len(rows)
    assert all(len(r) == w for r in rows), "ragged grid: %r" % rows
    assert w <= GRID - 2 and h <= GRID - 2, "grid too big: %dx%d" % (w, h)
    ox = (GRID - w) // 2
    oy = (GRID - h) // 2
    im = Image.new("RGBA", (GRID, GRID), (0, 0, 0, 0))
    px = im.load()
    filled = set()
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch == ".":
                continue
            col = palette.get(ch) or COMMON[ch]
            px[ox + x, oy + y] = rgba(col)
            filled.add((ox + x, oy + y))
    edge = rgba(OUTLINE)
    for (x, y) in filled:
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                p = (x + dx, y + dy)
                if p not in filled:
                    px[p] = edge
    return im


def render(name):
    palette, rows = ICONS[name]
    small = render16(palette, rows)
    return small.resize((GRID * SCALE, GRID * SCALE), Image.NEAREST)


def save_png(im, path):
    """Hidden files cannot be opened with "wb" on Windows; reuse the file."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    mode = "r+b" if os.path.exists(path) else "wb"
    with open(path, mode) as f:
        f.truncate(0)
        im.save(f, "PNG")


def write_icons():
    written = []
    for name in ICONS:
        path = os.path.join(OUT_DIR, name + ".png")
        save_png(render(name), path)
        written.append(path)
    return written


def write_sheet():
    """Each icon on its tab, once on the window surface (active tab) and
    once on the inactive tab colour: a row at 4x (176 px tab, 128 px icon),
    then a row at the tab's own size (44 px tab, 32 px icon)."""
    names = list(ICONS)
    pad = 24
    sizes = [(176, 128), (44, 32)]
    grounds = [SURFACE, TAB]
    w = pad + len(names) * (sizes[0][0] + pad)
    h = pad + len(grounds) * sum(b + pad for b, _ in sizes)
    sheet = Image.new("RGBA", (w, h), rgba(PAGE))
    y = pad
    for ground in grounds:
        for button, icon in sizes:
            for i, name in enumerate(names):
                x = pad + i * (sizes[0][0] + pad)
                sheet.paste(Image.new("RGBA", (button, button), rgba(ground)),
                            (x, y))
                im = render16(*ICONS[name]).resize((icon, icon), Image.NEAREST)
                off = (button - icon) // 2
                sheet.paste(im, (x + off, y + off), im)
            y += button + pad
    save_png(sheet, SHEET)
    return SHEET


if __name__ == "__main__":
    if "--dry" not in sys.argv:
        for p in write_icons():
            print(p)
    for name in ICONS:      # drawing size in texels, outline included
        x0, y0, x1, y1 = render16(*ICONS[name]).getbbox()
        print("%-14s %2dx%-2d" % (name, x1 - x0, y1 - y0))
    if "--sheet" in sys.argv or "--dry" in sys.argv:
        print(write_sheet())
