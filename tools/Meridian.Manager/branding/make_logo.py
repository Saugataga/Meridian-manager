"""
Generates the Meridian mark (v3).

A meridian is a channel qi flows through, and acupuncture charts draw it as one line passing
through numbered points. The mark is exactly that: one channel line through three points, in
cobalt and porcelain white (blue-and-white ware).

Variants (all written to ./out):
  meridian-a-channel-tile.svg   A: porcelain channel on a cobalt tile          (chosen: app icon + in-app mark)
  meridian-b-open-channel.svg   B: cobalt channel on nothing, the last point still open
  meridian-c-meridian-globe.svg C: a globe's meridian arc carrying the points
  meridian.svg                  = A;  meridian-dark.svg = A for dark backgrounds (periwinkle tile, indigo channel)
  meridian-dark-<size>.png for 32, 64, 256, 512
  meridian-<size>.png for 16, 32, 64, 256, 512 and meridian.ico (16-256)

Run:  python make_logo.py        (needs Pillow)
"""

from __future__ import annotations

import os
from PIL import Image, ImageChops, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")

COBALT = "#2348A0"      # cobalt blue of blue-and-white porcelain
PORCELAIN = "#F7F9FC"   # bluish glaze white
# Dark theme (indigo cloth): the tile lifts to periwinkle and the channel takes the cloth colour,
# so the mark stays the brightest thing on a dark window.
DARK_TILE = "#8FAAF0"
DARK_LINE = "#111A33"

# Everything is drawn in a 64 x 64 box.
TILE = (4, 4, 60, 60)
TILE_RADIUS = 14

# A: the channel enters at the tile's top edge and leaves at the bottom edge, as an S.
CHANNEL_A = [
    ((22, 4), (22, 20), (42, 17), (42, 32)),
    ((42, 32), (42, 47), (22, 44), (22, 60)),
]


def cubic(p0, p1, p2, p3, t):
    u = 1 - t
    return (
        u**3 * p0[0] + 3 * u * u * t * p1[0] + 3 * u * t * t * p2[0] + t**3 * p3[0],
        u**3 * p0[1] + 3 * u * u * t * p1[1] + 3 * u * t * t * p2[1] + t**3 * p3[1],
    )


def points_a():
    return [cubic(*CHANNEL_A[0], 0.5), CHANNEL_A[0][3], cubic(*CHANNEL_A[1], 0.5)]


def path_d(segments):
    p0 = segments[0][0]
    d = f"M{p0[0]:g} {p0[1]:g}"
    for _, c1, c2, end in segments:
        d += f" C{c1[0]:g} {c1[1]:g} {c2[0]:g} {c2[1]:g} {end[0]:g} {end[1]:g}"
    return d


# ------------------------------------------------------------------ SVG

def svg_a(tile_color: str = COBALT, line_color: str = PORCELAIN) -> str:
    x0, y0, x1, y1 = TILE
    dots = "".join(f'<circle cx="{x:.2f}" cy="{y:.2f}" r="5.4" fill="{line_color}"/>' for x, y in points_a())
    return (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" width="64" height="64">'
        f'<rect id="Tile" x="{x0}" y="{y0}" width="{x1 - x0}" height="{y1 - y0}" rx="{TILE_RADIUS}" fill="{tile_color}"/>'
        f'<path id="Channel" d="{path_d(CHANNEL_A)}" fill="none" stroke="{line_color}" stroke-width="4"/>'
        f'<g id="Points">{dots}</g>'
        "</svg>"
    )


def svg_b() -> str:
    d = "M4 40 C14 40 16 24 26 24 C36 24 38 40 48 40"
    dots = "".join(f'<circle cx="{x}" cy="{y}" r="4.6" fill="{COBALT}"/>' for x, y in [(4, 40), (26, 24), (48, 40)])
    return (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" width="64" height="64">'
        f'<path id="Channel" d="{d}" fill="none" stroke="{COBALT}" stroke-width="3.5" stroke-linecap="round"/>'
        f'{dots}<circle id="Open point" cx="59" cy="40" r="4" fill="none" stroke="{COBALT}" stroke-width="2.5"/>'
        "</svg>"
    )


def svg_c() -> str:
    return (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" width="64" height="64">'
        f'<circle id="Globe" cx="32" cy="32" r="26" fill="none" stroke="{COBALT}" stroke-width="3.5"/>'
        f'<path id="Meridian" d="M32 6 C18 18 18 46 32 58" fill="none" stroke="{COBALT}" stroke-width="3.5"/>'
        f'<circle cx="25.2" cy="18" r="4.4" fill="{COBALT}"/><circle cx="21.5" cy="32" r="4.4" fill="{COBALT}"/>'
        f'<circle cx="25.2" cy="46" r="4.4" fill="{COBALT}"/>'
        "</svg>"
    )


# ------------------------------------------------------------------ PNG / ICO (variant A)

def rgba(h, a=255):
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


def render_a(size: int, tile_color: str = COBALT, line_color: str = PORCELAIN) -> Image.Image:
    ss = 16 if size <= 64 else 4  # supersampling
    big = size * ss
    k = big / 64.0
    # Small sizes get a heavier line and points so the channel survives at 16 px.
    stroke = 4.0 if size >= 64 else (5.0 if size >= 32 else 6.2)
    point_r = 5.4 if size >= 64 else (6.0 if size >= 32 else 6.6)

    x0, y0, x1, y1 = TILE
    tile = Image.new("L", (big, big), 0)
    ImageDraw.Draw(tile).rounded_rectangle((x0 * k, y0 * k, x1 * k - 1, y1 * k - 1), radius=TILE_RADIUS * k, fill=255)

    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    img.paste(Image.new("RGBA", (big, big), rgba(tile_color)), (0, 0), tile)

    line = Image.new("L", (big, big), 0)
    d = ImageDraw.Draw(line)
    # Stamp discs densely along the curve: smoother than a polyline with joints.
    half = stroke * k / 2
    for seg in CHANNEL_A:
        for i in range(1201):
            x, y = cubic(*seg, i / 1200)
            d.ellipse((x * k - half, y * k - half, x * k + half, y * k + half), fill=255)
    for x, y in points_a():
        r = point_r * k
        d.ellipse((x * k - r, y * k - r, x * k + r, y * k + r), fill=255)
    line = ImageChops.darker(line, tile)  # keep the channel inside the tile
    img.paste(Image.new("RGBA", (big, big), rgba(line_color)), (0, 0), line)
    return img.resize((size, size), Image.LANCZOS)


def main():
    os.makedirs(OUT, exist_ok=True)
    for old in os.listdir(OUT):
        os.remove(os.path.join(OUT, old))
    files = {
        "meridian-a-channel-tile.svg": svg_a(),
        "meridian-b-open-channel.svg": svg_b(),
        "meridian-c-meridian-globe.svg": svg_c(),
        "meridian.svg": svg_a(),
        "meridian-dark.svg": svg_a(DARK_TILE, DARK_LINE),
    }
    for name, svg in files.items():
        with open(os.path.join(OUT, name), "w", encoding="utf-8") as f:
            f.write(svg)

    sizes = (16, 24, 32, 48, 64, 128, 256, 512)
    images = {s: render_a(s) for s in sizes}
    for s in (16, 32, 64, 256, 512):
        images[s].save(os.path.join(OUT, f"meridian-{s}.png"))
    for s in (32, 64, 256, 512):
        render_a(s, DARK_TILE, DARK_LINE).save(os.path.join(OUT, f"meridian-dark-{s}.png"))
    # The .ico (taskbar, Explorer) keeps the cobalt tile: it reads on both light and dark taskbars.
    ico_sizes = (16, 24, 32, 48, 64, 128, 256)
    images[256].save(os.path.join(OUT, "meridian.ico"), sizes=[(s, s) for s in ico_sizes],
                     append_images=[images[s] for s in ico_sizes if s != 256])
    print("wrote", OUT)


if __name__ == "__main__":
    main()
