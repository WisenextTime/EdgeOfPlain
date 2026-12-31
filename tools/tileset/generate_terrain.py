#!/usr/bin/env python3
"""
Deterministic pixel-art terrain tileset generator for Edge of Plain.

Outputs:
  - res/base/Textures/Tiles/terrain.png      (1024x736, 32x23 tiles of 32x32)
  - res/base/Textures/Tiles/terrain.atlas
  - res/base/Contents/Tilesets/terrain.toml
  - res/base/Map/terrainShowcase.toml
  - res/base/Map/terrainShowcase.png
  - optional preview PNGs for visual inspection
"""

from __future__ import annotations

import argparse
import base64
import math
import random
import struct
import zlib
from pathlib import Path
from typing import Callable

from PIL import Image, ImageDraw

TILE = 32
COLS = 32
ROWS = 23
ATLAS_W = COLS * TILE
ATLAS_H = ROWS * TILE

# Bitmask constants matching EdgeOfPlain.Core.Game.Maps.AutoTileBitmask
CARD_N, CARD_E, CARD_S, CARD_W = 1, 2, 4, 8
BLOB_N, BLOB_NE, BLOB_E, BLOB_SE, BLOB_S, BLOB_SW, BLOB_W, BLOB_NW = 1, 2, 4, 8, 16, 32, 64, 128

def normalize_blob_mask(mask8: int) -> int:
    result = mask8 & (BLOB_N | BLOB_E | BLOB_S | BLOB_W)
    if (mask8 & BLOB_N) and (mask8 & BLOB_E) and (mask8 & BLOB_NE):
        result |= BLOB_NE
    if (mask8 & BLOB_S) and (mask8 & BLOB_E) and (mask8 & BLOB_SE):
        result |= BLOB_SE
    if (mask8 & BLOB_S) and (mask8 & BLOB_W) and (mask8 & BLOB_SW):
        result |= BLOB_SW
    if (mask8 & BLOB_N) and (mask8 & BLOB_W) and (mask8 & BLOB_NW):
        result |= BLOB_NW
    return result

CANONICAL_BLOB_47 = sorted({normalize_blob_mask(m) for m in range(256)})
assert len(CANONICAL_BLOB_47) == 47
BLOB_LOOKUP = {mask: i for i, mask in enumerate(CANONICAL_BLOB_47)}

# Row layout (index = row * 32 + col)
ROCK_BASE = 0
GRASS_BASE = 8
SAND_BASE = 16
SNOW_BASE = 24
WATER_BASE = 32
LAVA_BASE = 40

ROCK_HIGH_ICON = 48
GRASS_HIGH_ICON = 49
SAND_HIGH_ICON = 50
SNOW_HIGH_ICON = 51
ROCK_COAST_CLIFF_ICON = 52
GRASS_COAST_CLIFF_ICON = 53
SAND_COAST_CLIFF_ICON = 54
SNOW_COAST_CLIFF_ICON = 55

ROCK_CLIFF_BASE = 2 * COLS   # 64  (uses rows 2-3, 64..110 + 111 interior var)
GRASS_CLIFF_BASE = 4 * COLS  # 128 (uses rows 4-5)
SAND_CLIFF_BASE = 6 * COLS   # 192 (uses rows 6-7)
SNOW_CLIFF_BASE = 8 * COLS   # 256 (uses rows 8-9)

TR_SAND_TO_ROCK = 10 * COLS          # 320
TR_GRASS_TO_LAND = 11 * COLS         # 352
TR_SNOW_TO_LAND = 12 * COLS          # 384
TR_ROCK_WATER = 13 * COLS            # 416
TR_GRASS_WATER = 14 * COLS           # 448
TR_SAND_WATER = 15 * COLS            # 480
TR_SNOW_WATER = 16 * COLS            # 512
TR_ROCK_CLIFF_WATER = 17 * COLS      # 544
TR_GRASS_CLIFF_WATER = 18 * COLS     # 576
TR_SAND_CLIFF_WATER = 19 * COLS      # 608
TR_SNOW_CLIFF_WATER = 20 * COLS      # 640
TR_CLIFF_SHADOW = 21 * COLS          # 672
TR_SOLID_TO_LAVA = 22 * COLS         # 704

# Color helpers
def hex_rgb(s: str) -> tuple[int, int, int]:
    s = s.lstrip("#")
    return (int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16))

def lerp_c(a: tuple[int, int, int], b: tuple[int, int, int], t: float) -> tuple[int, int, int]:
    t = max(0.0, min(1.0, t))
    return (
        int(round(a[0] + (b[0] - a[0]) * t)),
        int(round(a[1] + (b[1] - a[1]) * t)),
        int(round(a[2] + (b[2] - a[2]) * t)),
    )

def scale_c(c: tuple[int, int, int], f: float) -> tuple[int, int, int]:
    return (
        max(0, min(255, int(round(c[0] * f)))),
        max(0, min(255, int(round(c[1] * f)))),
        max(0, min(255, int(round(c[2] * f)))),
    )

def rgba(c: tuple[int, int, int], a: int = 255) -> tuple[int, int, int, int]:
    return (c[0], c[1], c[2], max(0, min(255, a)))

# Deterministic integer hashing & seamless periodic noise
def hash2(x: int, y: int, seed: int) -> float:
    n = (x * 374761393 + y * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    n = n ^ (n >> 16)
    return n / 4294967296.0

def smoothstep(t: float) -> float:
    t = max(0.0, min(1.0, t))
    return t * t * (3.0 - 2.0 * t)

def periodic_value_noise(x: int, y: int, period: int, seed: int) -> float:
    fx = x / period
    fy = y / period
    x0 = math.floor(fx)
    y0 = math.floor(fy)
    tx = smoothstep(fx - x0)
    ty = smoothstep(fy - y0)
    cells = max(1, TILE // period)
    ix0 = x0 % cells
    iy0 = y0 % cells
    ix1 = (ix0 + 1) % cells
    iy1 = (iy0 + 1) % cells
    v00 = hash2(ix0, iy0, seed)
    v10 = hash2(ix1, iy0, seed)
    v01 = hash2(ix0, iy1, seed)
    v11 = hash2(ix1, iy1, seed)
    a = v00 + (v10 - v00) * tx
    b = v01 + (v11 - v01) * tx
    return a + (b - a) * ty

def periodic_fbm(x: int, y: int, seed: int, octaves: tuple[tuple[int, float], ...] = ((16, 0.55), (8, 0.30), (4, 0.15))) -> float:
    total = 0.0
    wsum = 0.0
    for i, (p, w) in enumerate(octaves):
        total += periodic_value_noise(x, y, p, seed + i * 97) * w
        wsum += w
    return total / wsum if wsum > 0 else 0.5

def edge_periodic_fbm(x: int, y: int, seed: int) -> float:
    """FBM that tiles smoothly across 32px borders; identical values at opposite edges."""
    return periodic_fbm(x, y, seed, ((16, 0.52), (8, 0.33), (4, 0.15)))

def periodic_worley(x: int, y: int, cells: int, seed: int) -> tuple[float, float, int]:
    """Returns (d1, d2, cell_id) for seamless tileable Voronoi on a 32x32 grid."""
    step = TILE / cells
    fx = (x + 0.5) / step
    fy = (y + 0.5) / step
    cx = int(math.floor(fx)) % cells
    cy = int(math.floor(fy)) % cells
    d1 = 1e9
    d2 = 1e9
    best_id = 0
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            nx = (cx + dx) % cells
            ny = (cy + dy) % cells
            px = (math.floor(fx) + dx) + 0.22 + 0.56 * hash2(nx, ny, seed)
            py = (math.floor(fy) + dy) + 0.22 + 0.56 * hash2(nx, ny, seed + 53)
            ddx = fx - px
            ddy = fy - py
            d = math.sqrt(ddx * ddx + ddy * ddy)
            if d < d1:
                d2 = d1
                d1 = d
                best_id = nx + ny * cells
            elif d < d2:
                d2 = d
    return d1, d2, best_id

# Restrained, high-readability RTS biome palettes
PALETTES = {
    "rock": {
        "base": [hex_rgb("#6F7277"), hex_rgb("#76797E"), hex_rgb("#7E8186"), hex_rgb("#86898D")],
        "dark": hex_rgb("#5D6065"),
        "deep": hex_rgb("#484A4F"),
        "pebble_hi": hex_rgb("#989B9F"),
        "pebble_lo": hex_rgb("#52555A"),
        "cliff_cap": [hex_rgb("#6F7277"), hex_rgb("#7A7D82"), hex_rgb("#86898D")],
        "cliff_face": [hex_rgb("#404349"), hex_rgb("#50535A"), hex_rgb("#60636A"), hex_rgb("#72757C")],
        "cliff_outline": hex_rgb("#24262B"),
        "rim_wet": hex_rgb("#484B52"),
    },
    "grass": {
        "base": [hex_rgb("#546B41"), hex_rgb("#5C7448"), hex_rgb("#647D4F"), hex_rgb("#6D8656")],
        "dark": hex_rgb("#475B37"),
        "deep": hex_rgb("#3A4C2E"),
        "tuft_hi": hex_rgb("#7C9460"),
        "tuft_lo": hex_rgb("#415433"),
        "soil": hex_rgb("#6E604A"),
        "cliff_cap": [hex_rgb("#546B41"), hex_rgb("#60784B"), hex_rgb("#6D8656")],
        "cliff_face": [hex_rgb("#4B4339"), hex_rgb("#5F5648"), hex_rgb("#726757"), hex_rgb("#857966")],
        "cliff_outline": hex_rgb("#26211C"),
        "rim_wet": hex_rgb("#4B5038"),
    },
    "sand": {
        "base": [hex_rgb("#B49C70"), hex_rgb("#BC9F74"), hex_rgb("#C4AA7C"), hex_rgb("#CCB486")],
        "dark": hex_rgb("#9E865C"),
        "deep": hex_rgb("#846E4A"),
        "ripple_hi": hex_rgb("#D5BE90"),
        "ripple_lo": hex_rgb("#A68E62"),
        "cliff_cap": [hex_rgb("#B49C70"), hex_rgb("#C0A576"), hex_rgb("#CCB486")],
        "cliff_face": [hex_rgb("#6A5237"), hex_rgb("#846847"), hex_rgb("#9D7E5A"), hex_rgb("#B4946C")],
        "cliff_outline": hex_rgb("#36281A"),
        "rim_wet": hex_rgb("#826E4D"),
    },
    "snow": {
        "base": [hex_rgb("#C2CED9"), hex_rgb("#C9D5DF"), hex_rgb("#D1DCE5"), hex_rgb("#D8E2EA")],
        "dark": hex_rgb("#AEBCC9"),
        "deep": hex_rgb("#96A7B7"),
        "ice": hex_rgb("#B5C6D6"),
        "drift_hi": hex_rgb("#E1E9F0"),
        "cliff_cap": [hex_rgb("#C2CED9"), hex_rgb("#CDD9E2"), hex_rgb("#D8E2EA")],
        "cliff_face": [hex_rgb("#465261"), hex_rgb("#5A6778"), hex_rgb("#707E90"), hex_rgb("#8997A8")],
        "cliff_outline": hex_rgb("#262D38"),
        "rim_wet": hex_rgb("#6E7E8F"),
    },
    "water": {
        "deep": hex_rgb("#214968"),
        "mid": hex_rgb("#275476"),
        "light": hex_rgb("#2E6084"),
        "glint": hex_rgb("#467B9C"),
        "shallow": hex_rgb("#4E8DA8"),
        "foam": hex_rgb("#E1EFF4"),
        "foam_soft": hex_rgb("#A5CFD9"),
    },
    "lava": {
        "crust_deep": hex_rgb("#262022"),
        "crust_mid": hex_rgb("#332B2D"),
        "crust_hi": hex_rgb("#43383A"),
        "cool_red": hex_rgb("#7D2612"),
        "orange": hex_rgb("#C84E17"),
        "amber": hex_rgb("#EC8525"),
        "hot": hex_rgb("#F8C858"),
    },
}

def paste_tile(atlas: Image.Image, tile_index: int, tile_img: Image.Image) -> None:
    col = tile_index % COLS
    row = tile_index // COLS
    atlas.paste(tile_img, (col * TILE, row * TILE))

def quantize_step(v: float, steps: list[tuple[int, int, int]]) -> tuple[int, int, int]:
    idx = int(max(0.0, min(0.9999, v)) * len(steps))
    return steps[idx]

# ============================================================
# Base ground tiles (8 seamless, border-harmonized variants each)
# ============================================================

def border_fade(x: int, y: int, width: float = 5.0) -> float:
    """Smooth 0 at tile border -> 1 in interior so distinct random variants never show grid seams."""
    d = min(x, y, TILE - 1 - x, TILE - 1 - y)
    return smoothstep(d / width)

def biome_mid(pal: dict) -> tuple[int, int, int]:
    return lerp_c(pal["base"][0], pal["base"][3], 0.5)

def biome_surface_color(pal: dict, v: float) -> tuple[int, int, int]:
    return lerp_c(pal["base"][0], pal["base"][3], max(0.0, min(1.0, v)))

def _draw_unified_ground_base(pal: dict, seed: int) -> Image.Image:
    """Unified clean low-noise matte ground style (no period-16 blotches or directional highlight bands)."""
    base_mid = biome_mid(pal)
    img = Image.new("RGBA", (TILE, TILE))
    px = img.load()
    for y in range(TILE):
        for x in range(TILE):
            fade = border_fade(x, y, 7.0)
            micro = periodic_fbm(x, y, seed, ((8, 0.55), (4, 0.45)))
            v = 0.5 + (micro - 0.5) * 0.48
            c = biome_surface_color(pal, v)
            h = hash2(x, y, seed + 827)
            if h < 0.03:
                c = scale_c(c, 0.96)
            elif h > 0.97:
                c = scale_c(c, 1.03)
            c = lerp_c(base_mid, c, 0.62 + 0.38 * fade)
            px[x, y] = rgba(c)
    return img

def draw_rock_tile(variant: int) -> Image.Image:
    """Clean, low-noise granite/slate ground with soft non-repeating variation across variants."""
    pal = PALETTES["rock"]
    img = _draw_unified_ground_base(pal, 1100 + variant * 53)
    px = img.load()

    rng = random.Random(1500 + variant * 131)
    if variant == 4:
        for _ in range(2):
            ox, oy = rng.randint(5, 23), rng.randint(5, 23)
            px[ox, oy] = rgba(pal["pebble_hi"])
            px[ox + 1, oy] = rgba(pal["base"][3])
            px[ox, oy + 1] = rgba(pal["pebble_lo"])
            px[ox + 1, oy + 1] = rgba(pal["pebble_lo"])
    elif variant == 5:
        for _ in range(3):
            ox, oy = rng.randint(5, 25), rng.randint(5, 25)
            px[ox, oy] = rgba(pal["pebble_lo"])
            px[ox - 1, oy - 1] = rgba(pal["pebble_hi"])
    elif variant == 6:
        ox, oy = rng.randint(7, 19), rng.randint(7, 19)
        for dy in range(4):
            for dx in range(5):
                if (dx, dy) in ((0, 0), (4, 0), (0, 3), (4, 3)):
                    continue
                if dy == 0 or dx == 0:
                    px[ox + dx, oy + dy] = rgba(pal["pebble_hi"])
                elif dy == 3 or dx == 4:
                    px[ox + dx, oy + dy] = rgba(pal["pebble_lo"])
                else:
                    px[ox + dx, oy + dy] = rgba(pal["base"][2])
    elif variant == 7:
        ox, oy = rng.randint(8, 17), rng.randint(8, 20)
        for i in range(6):
            yy = oy + (i // 3)
            px[ox + i, yy] = rgba(pal["dark"])
            px[ox + i, yy + 1] = rgba(pal["base"][3])
        sx, sy = rng.randint(5, 25), rng.randint(5, 25)
        px[sx, sy] = rgba(pal["pebble_lo"])
        px[sx - 1, sy - 1] = rgba(pal["pebble_hi"])
    return img

def draw_grass_tile(variant: int) -> Image.Image:
    pal = PALETTES["grass"]
    img = _draw_unified_ground_base(pal, 2100 + variant * 61)
    px = img.load()

    rng = random.Random(2500 + variant * 137)
    tuft_count = 1 if variant < 4 else (2 if variant < 6 else 3)
    for _ in range(tuft_count):
        tx, ty = rng.randint(5, 25), rng.randint(6, 25)
        px[tx, ty] = rgba(pal["tuft_lo"])
        px[tx + 1, ty] = rgba(pal["tuft_lo"])
        px[tx, ty - 1] = rgba(lerp_c(pal["base"][2], pal["tuft_hi"], 0.6))
    if variant == 6:
        fx, fy = rng.randint(6, 24), rng.randint(6, 24)
        px[fx, fy] = rgba(lerp_c(pal["base"][3], hex_rgb("#B9B990"), 0.55))
        px[fx, fy + 1] = rgba(pal["tuft_lo"])
    elif variant == 7:
        dx, dy = rng.randint(8, 20), rng.randint(8, 20)
        for oy in range(3):
            for ox in range(4):
                if (ox, oy) in ((0, 0), (3, 0), (0, 2), (3, 2)):
                    continue
                px[dx + ox, dy + oy] = rgba(lerp_c(pal["base"][1], pal["soil"], 0.55) if (ox + oy) % 2 == 0 else pal["dark"])
    return img

def draw_sand_tile(variant: int) -> Image.Image:
    pal = PALETTES["sand"]
    img = _draw_unified_ground_base(pal, 3100 + variant * 67)
    px = img.load()

    rng = random.Random(3500 + variant * 149)
    if variant in (4, 5):
        sy = rng.randint(7, 23)
        sx = rng.randint(5, 16)
        hi = lerp_c(pal["base"][2], pal["ripple_hi"], 0.55)
        lo = lerp_c(pal["base"][1], pal["ripple_lo"], 0.65)
        for i in range(8):
            yy = sy + int(round(math.sin(i * 0.5) * 0.7))
            px[sx + i, yy] = rgba(hi)
            px[sx + i, yy + 1] = rgba(lo)
    elif variant == 6:
        for _ in range(2):
            sx, sy = rng.randint(6, 25), rng.randint(6, 25)
            px[sx, sy] = rgba(pal["dark"])
            px[sx - 1, sy - 1] = rgba(lerp_c(pal["base"][2], pal["ripple_hi"], 0.55))
    elif variant == 7:
        sx, sy = rng.randint(6, 16), rng.randint(7, 15)
        hi = lerp_c(pal["base"][2], pal["ripple_hi"], 0.55)
        lo = lerp_c(pal["base"][1], pal["ripple_lo"], 0.65)
        for i in range(7):
            px[sx + i, sy] = rgba(hi)
            px[sx + i, sy + 1] = rgba(lo)
        px[rng.randint(8, 24), rng.randint(19, 25)] = rgba(pal["dark"])
    return img

def draw_snow_tile(variant: int) -> Image.Image:
    pal = PALETTES["snow"]
    img = _draw_unified_ground_base(pal, 4100 + variant * 71)
    px = img.load()

    rng = random.Random(4500 + variant * 157)
    if variant in (4, 5):
        sx, sy = rng.randint(5, 15), rng.randint(7, 23)
        hi = lerp_c(pal["base"][2], pal["drift_hi"], 0.55)
        lo = lerp_c(pal["base"][1], pal["dark"], 0.65)
        for i in range(8):
            yy = sy + int(round(math.sin(i * 0.4) * 0.7))
            px[sx + i, yy] = rgba(hi)
            px[sx + i, yy + 1] = rgba(lo)
    elif variant == 6:
        cx, cy = rng.randint(9, 22), rng.randint(9, 22)
        for oy in range(-2, 3):
            for ox in range(-3, 4):
                if ox * ox / 10.0 + oy * oy / 5.0 <= 1.0:
                    px[cx + ox, cy + oy] = rgba(lerp_c(pal["base"][1], pal["ice"], 0.65))
        px[cx - 1, cy - 1] = rgba(lerp_c(pal["base"][2], pal["drift_hi"], 0.55))
    elif variant == 7:
        cx, cy = rng.randint(8, 22), rng.randint(8, 22)
        px[cx, cy] = rgba(hex_rgb("#8896A6"))
        px[cx + 1, cy] = rgba(hex_rgb("#738191"))
        px[cx, cy + 1] = rgba(pal["dark"])
    return img

# ============================================================
# Liquid tiles (8 seamless, border-harmonized variants each)
# ============================================================

def draw_water_tile(variant: int) -> Image.Image:
    pal = PALETTES["water"]
    img = Image.new("RGBA", (TILE, TILE))
    px = img.load()
    for y in range(TILE):
        for x in range(TILE):
            fade = border_fade(x, y, 7.0)
            micro = periodic_fbm(x, y, 5100 + variant * 43, ((8, 0.60), (4, 0.40)))
            v = 0.5 + (micro - 0.5) * 0.48
            c = lerp_c(pal["deep"], pal["light"], v)
            c = lerp_c(pal["mid"], c, 0.55 + 0.45 * fade)
            px[x, y] = rgba(c)

    rng = random.Random(5500 + variant * 163)
    glints = 2 if variant < 4 else 3
    for _ in range(glints):
        gx, gy = rng.randint(4, 24), rng.randint(4, 27)
        for i in range(rng.randint(2, 4)):
            px[gx + i, gy] = rgba(pal["glint"])
    return img

def draw_lava_tile(variant: int) -> Image.Image:
    """Rich, instantly readable glowing magma with smooth dark cooled crust islands (zero grid symbols!)."""
    pal = PALETTES["lava"]
    img = Image.new("RGBA", (TILE, TILE))
    px = img.load()
    rng = random.Random(6700 + variant * 227)

    # Interior floating basalt crust islands of varied sizes (never clip borders sharply)
    blobs = []
    count = 1 if variant in (0, 1) else (2 if variant < 5 else 3)
    for _ in range(count):
        cx = rng.uniform(9.5, 22.5)
        cy = rng.uniform(9.5, 22.5)
        rx = rng.uniform(4.2, 6.8)
        ry = rng.uniform(3.4, 5.8)
        blobs.append((cx, cy, rx, ry))

    for y in range(TILE):
        for x in range(TILE):
            n = periodic_fbm(x, y, 6100 + variant * 79, ((8, 0.58), (4, 0.42)))
            # Smooth undulating molten base across entire tile (seamless border color!)
            molten = 0.48 + (n - 0.5) * 0.44 + math.sin((x + y) * (math.tau / 32.0)) * 0.06
            fade = border_fade(x, y, 6.0)
            molten = 0.52 + (molten - 0.52) * (0.45 + 0.55 * fade)

            # Determine distance to cooled basalt crust islands
            crust = 0.0
            for cx, cy, rx, ry in blobs:
                dx = (x - cx) / rx
                dy = (y - cy) / ry
                d = math.sqrt(dx * dx + dy * dy) + (n - 0.5) * 0.34
                if d < 1.0:
                    crust = max(crust, 1.0 - d)

            # Only form solid crust well inside the tile
            crust *= smoothstep(border_fade(x, y, 5.0))

            if crust > 0.36:
                c = pal["crust_deep"] if n < 0.44 else (pal["crust_mid"] if n < 0.78 else pal["crust_hi"])
            elif crust > 0.16:
                c = pal["cool_red"]
            elif crust > 0.05:
                c = pal["orange"]
            elif molten > 0.68:
                c = pal["hot"] if molten > 0.80 else pal["amber"]
            elif molten > 0.46:
                c = pal["amber"]
            elif molten > 0.30:
                c = pal["orange"]
            else:
                c = pal["cool_red"]
            px[x, y] = rgba(c)
    return img

# ============================================================
# Cliff 47-tile Blob AutoTile generator (Pure Top-Down / 0 deg)
# ============================================================

def _cliff_sdf_and_normal(x: int, y: int, mask8: int) -> tuple[float, float, float]:
    """
    Symmetric pure top-down signed distance field from exposed cliff perimeter,
    plus unit outward normal (nx, ny) pointing down-slope toward lower terrain.
    """
    n = bool(mask8 & BLOB_N)
    e = bool(mask8 & BLOB_E)
    s = bool(mask8 & BLOB_S)
    w = bool(mask8 & BLOB_W)
    ne = bool(mask8 & BLOB_NE)
    se = bool(mask8 & BLOB_SE)
    sw = bool(mask8 & BLOB_SW)
    nw = bool(mask8 & BLOB_NW)

    best_d = 999.0
    best_nx = 0.0
    best_ny = 0.0

    def consider(d: float, nx: float, ny: float) -> None:
        nonlocal best_d, best_nx, best_ny
        if d < best_d:
            best_d = d
            best_nx = nx
            best_ny = ny

    # Exposed cardinal edges (identical width on all 4 sides!)
    if not n:
        consider(float(y), 0.0, -1.0)
    if not s:
        consider(float(TILE - 1 - y), 0.0, 1.0)
    if not w:
        consider(float(x), -1.0, 0.0)
    if not e:
        consider(float(TILE - 1 - x), 1.0, 0.0)

    # Rounded convex outer corners (continuous with cardinal distances)
    r = 6.0
    if not n and not w and x < r and y < r:
        vx, vy = x - r, y - r
        dist = math.sqrt(vx * vx + vy * vy)
        if dist > 1e-4:
            consider(r - dist, vx / dist, vy / dist)
    if not n and not e and x > TILE - 1 - r and y < r:
        vx, vy = x - (TILE - 1 - r), y - r
        dist = math.sqrt(vx * vx + vy * vy)
        if dist > 1e-4:
            consider(r - dist, vx / dist, vy / dist)
    if not s and not w and x < r and y > TILE - 1 - r:
        vx, vy = x - r, y - (TILE - 1 - r)
        dist = math.sqrt(vx * vx + vy * vy)
        if dist > 1e-4:
            consider(r - dist, vx / dist, vy / dist)
    if not s and not e and x > TILE - 1 - r and y > TILE - 1 - r:
        vx, vy = x - (TILE - 1 - r), y - (TILE - 1 - r)
        dist = math.sqrt(vx * vx + vy * vy)
        if dist > 1e-4:
            consider(r - dist, vx / dist, vy / dist)

    # Concave inner corners (distance from empty diagonal tile corner)
    if n and w and not nw:
        dist = math.sqrt(x * x + y * y)
        if dist > 1e-4:
            consider(dist, -x / dist, -y / dist)
        else:
            consider(0.0, -0.7071, -0.7071)
    if n and e and not ne:
        dx = TILE - 1 - x
        dist = math.sqrt(dx * dx + y * y)
        if dist > 1e-4:
            consider(dist, dx / dist, -y / dist)
        else:
            consider(0.0, 0.7071, -0.7071)
    if s and w and not sw:
        dy = TILE - 1 - y
        dist = math.sqrt(x * x + dy * dy)
        if dist > 1e-4:
            consider(dist, -x / dist, dy / dist)
        else:
            consider(0.0, -0.7071, 0.7071)
    if s and e and not se:
        dx = TILE - 1 - x
        dy = TILE - 1 - y
        dist = math.sqrt(dx * dx + dy * dy)
        if dist > 1e-4:
            consider(dist, dx / dist, dy / dist)
        else:
            consider(0.0, 0.7071, 0.7071)

    return best_d, best_nx, best_ny

CLIFF_RIM_END = 1.4
CLIFF_SLOPE_END = 7.6
CLIFF_LIP_END = 9.6

def _cliff_cap_color(pal: dict, biome_seed: int, x: int, y: int, noise: float) -> tuple[int, int, int]:
    base_mid = biome_mid(pal)
    fade = border_fade(x, y, 7.0)
    c = biome_surface_color(pal, 0.5 + (noise - 0.5) * 0.44)
    h = hash2(x, y, biome_seed * 19 + 404)
    if h < 0.03:
        c = scale_c(c, 0.96)
    elif h > 0.97:
        c = scale_c(c, 1.03)
    return lerp_c(base_mid, c, 0.62 + 0.38 * fade)

def _shade_cliff_pixel(
    pal: dict,
    biome_seed: int,
    x: int,
    y: int,
    d_raw: float,
    nx: float,
    ny: float,
    noise: float,
    extra_wob_damp: float = 1.0,
) -> tuple[int, int, int]:
    cap_steps = pal["cliff_cap"]
    face_steps = pal["cliff_face"]
    outline = pal["cliff_outline"]
    lx, ly = -0.7071, -0.7071

    rim_damp = smoothstep(min(1.0, max(0.0, (d_raw - 0.9) / 2.4))) * extra_wob_damp
    wob = (periodic_fbm(x, y, biome_seed * 13 + 31, ((16, 0.55), (8, 0.45))) - 0.5) * 2.0 * rim_damp
    d_edge = d_raw + wob
    ndotl = nx * lx + ny * ly

    if d_raw <= 0.0:
        return lerp_c(outline, face_steps[0], 0.45)
    elif d_edge <= CLIFF_RIM_END:
        # Softened rocky base rim blending naturally into surrounding terrain without harsh dark stripe
        base_blend = 0.42 + 0.34 * (d_edge / CLIFF_RIM_END)
        return lerp_c(outline, face_steps[0], base_blend)
    elif d_edge <= CLIFF_SLOPE_END:
        span = CLIFF_SLOPE_END - CLIFF_RIM_END
        t = (d_edge - CLIFF_RIM_END) / span
        if t < 0.34:
            band_bias = -0.20
        elif t < 0.68:
            band_bias = 0.02
        else:
            band_bias = 0.20

        crease = periodic_fbm(x, y, biome_seed * 23 + 17, ((4, 0.65), (8, 0.35)))
        is_crack = crease < 0.22 and 0.12 < t < 0.88
        if is_crack:
            return lerp_c(face_steps[0], face_steps[1], 0.25)

        lit = ndotl * 0.5 + 0.5 + band_bias + (noise - 0.5) * 0.16
        if lit < 0.28:
            return face_steps[0]
        elif lit < 0.54:
            return face_steps[1]
        elif lit < 0.78:
            return face_steps[2]
        return face_steps[3]
    elif d_edge <= CLIFF_LIP_END:
        # Organic feathered biome overhang lip overlapping rock slope top
        t = (d_edge - CLIFF_SLOPE_END) / (CLIFF_LIP_END - CLIFF_SLOPE_END)
        lip_base = cap_steps[2] if ndotl > 0.15 else (cap_steps[0] if ndotl < -0.15 else cap_steps[1])
        lip_col = scale_c(lip_base, 1.05 if ndotl > 0.25 else (0.91 if ndotl < -0.25 else 0.99))
        cap_col = _cliff_cap_color(pal, biome_seed, x, y, noise)
        return lerp_c(lip_col, cap_col, smoothstep(t))
    else:
        return _cliff_cap_color(pal, biome_seed, x, y, noise)

def draw_cliff_blob_tile(biome: str, mask8: int, interior_variant: int = 0) -> Image.Image:
    pal = PALETTES[biome]
    cap_steps = pal["cliff_cap"]

    img = Image.new("RGBA", (TILE, TILE))
    px = img.load()
    biome_seed = {"rock": 100, "grass": 200, "sand": 300, "snow": 400}[biome]

    for y in range(TILE):
        for x in range(TILE):
            noise = periodic_fbm(x, y, biome_seed * 11 + 7, ((8, 0.55), (4, 0.45)))
            d_raw, nx, ny = _cliff_sdf_and_normal(x, y, mask8)
            c = _shade_cliff_pixel(pal, biome_seed, x, y, d_raw, nx, ny, noise)
            px[x, y] = rgba(c)

    if interior_variant > 0:
        rng = random.Random(biome_seed * 97 + 911)
        ox, oy = rng.randint(8, 20), rng.randint(8, 20)
        if biome == "grass":
            px[ox, oy] = rgba(pal["tuft_lo"])
            px[ox + 1, oy] = rgba(pal["tuft_lo"])
            px[ox, oy - 1] = rgba(pal["tuft_hi"])
        else:
            for dy in range(3):
                for dx in range(4):
                    if (dx, dy) in ((0, 0), (3, 0), (0, 2), (3, 2)):
                        continue
                    px[ox + dx, oy + dy] = rgba(cap_steps[2] if dy == 0 else cap_steps[0])

    return img

# Taper index order matches AutoTileBitmask.cs:
# 0: N_W, 1: N_E, 2: S_W, 3: S_E, 4: W_N, 5: W_S, 6: E_N, 7: E_S
_TAPER_SPECS = (
    ("N", "W"),
    ("N", "E"),
    ("S", "W"),
    ("S", "E"),
    ("W", "N"),
    ("W", "S"),
    ("E", "N"),
    ("E", "S"),
)

def draw_cliff_taper_tile(biome: str, taper_index: int) -> Image.Image:
    """
    Seamless half-tile end-cap overlay that tapers an exposed cliff edge smoothly into
    adjacent flat ground (0..1.0 across 16px) so open ramps and coastal transitions feel natural.
    """
    pal = PALETTES[biome]
    biome_seed = {"rock": 100, "grass": 200, "sand": 300, "snow": 400}[biome]
    exposed, end = _TAPER_SPECS[taper_index]

    img = Image.new("RGBA", (TILE, TILE), (0, 0, 0, 0))
    px = img.load()

    band_h = int(math.ceil(CLIFF_LIP_END)) + 3

    for y in range(TILE):
        for x in range(TILE):
            # Determine distance from exposed edge & progress u in [0..1] along the taper half
            if exposed == "N":
                if end == "W" and x > 15: continue
                if end == "E" and x < 16: continue
                d_perp = float(y)
                u = (15 - x) / 15.0 if end == "W" else (x - 16) / 15.0
                base_nx, base_ny = 0.0, -1.0
                tan_x, tan_y = (-1.0, 0.0) if end == "W" else (1.0, 0.0)
            elif exposed == "S":
                if end == "W" and x > 15: continue
                if end == "E" and x < 16: continue
                d_perp = float(TILE - 1 - y)
                u = (15 - x) / 15.0 if end == "W" else (x - 16) / 15.0
                base_nx, base_ny = 0.0, 1.0
                tan_x, tan_y = (-1.0, 0.0) if end == "W" else (1.0, 0.0)
            elif exposed == "W":
                if end == "N" and y > 15: continue
                if end == "S" and y < 16: continue
                d_perp = float(x)
                u = (15 - y) / 15.0 if end == "N" else (y - 16) / 15.0
                base_nx, base_ny = -1.0, 0.0
                tan_x, tan_y = (0.0, -1.0) if end == "N" else (0.0, 1.0)
            else:  # "E"
                if end == "N" and y > 15: continue
                if end == "S" and y < 16: continue
                d_perp = float(TILE - 1 - x)
                u = (15 - y) / 15.0 if end == "N" else (y - 16) / 15.0
                base_nx, base_ny = 1.0, 0.0
                tan_x, tan_y = (0.0, -1.0) if end == "N" else (0.0, 1.0)

            if d_perp > band_h:
                continue

            noise = periodic_fbm(x, y, biome_seed * 11 + 7, ((8, 0.55), (4, 0.45)))
            cap_col = _cliff_cap_color(pal, biome_seed, x, y, noise)

            # Smooth taper profile finishing at u=0.85 so last 2-3px are pure flat ground (zero blunt stub!)
            u_norm = min(1.0, u / 0.85)
            s = smoothstep(u_norm)
            height_ratio = max(0.0, 1.0 - s * 1.04)

            if u >= 0.85 or height_ratio <= 0.12:
                # Pure seamless flat ground buffer
                if u < 0.86 and d_perp < 3.0 and hash2(x, y, biome_seed + taper_index * 29 + 801) > 0.90:
                    px[x, y] = rgba(lerp_c(cap_col, pal["cliff_face"][1], 0.35), 255)
                else:
                    px[x, y] = rgba(cap_col, 255)
                continue

            # Scale perpendicular distance upward as cliff narrows toward flat ground
            d_scaled = d_perp / height_ratio
            # Tilt outward normal smoothly around the rounded cliff shoulder
            tilt = s * 0.62
            nx = base_nx * (1.0 - tilt) + tan_x * tilt
            ny = base_ny * (1.0 - tilt) + tan_y * tilt
            nlen = math.sqrt(nx * nx + ny * ny)
            if nlen > 1e-4:
                nx /= nlen
                ny /= nlen

            c = _shade_cliff_pixel(pal, biome_seed, x, y, d_scaled, nx, ny, noise, extra_wob_damp=(1.0 - s * 0.65))
            # Softly dissolve tail tip into flat ground
            if u > 0.58:
                blend_t = smoothstep((u - 0.58) / 0.27)
                c = lerp_c(c, cap_col, blend_t * 0.82)

            px[x, y] = rgba(c, 255)

    return img

# ============================================================
# Smooth organic 19-tile Transition overlay builder
# ============================================================

def organic_edge_distance(x: int, y: int, mask4: int, seed: int, corner: str | None = None) -> float:
    """
    Smooth distance field from incoming edges/corner using rounded inner fillets (smooth min)
    so concave water coves, islands, beaches, and cliffs look natural rather than boxy!
    """
    dists: list[float] = []
    if corner is not None:
        if corner == "NE":
            dx, dy = float(TILE - 1 - x), float(y)
        elif corner == "SE":
            dx, dy = float(TILE - 1 - x), float(TILE - 1 - y)
        elif corner == "SW":
            dx, dy = float(x), float(TILE - 1 - y)
        else:
            dx, dy = float(x), float(y)
        d = math.sqrt(dx * dx + dy * dy)
    else:
        n = bool(mask4 & CARD_N)
        e = bool(mask4 & CARD_E)
        s = bool(mask4 & CARD_S)
        w = bool(mask4 & CARD_W)

        if n:
            dists.append(float(y))
        if s:
            dists.append(float(TILE - 1 - y))
        if w:
            dists.append(float(x))
        if e:
            dists.append(float(TILE - 1 - x))

        # Generous rounded diagonal rounding inside concave bends (e.g. N+W, N+E, S+W, S+E)
        # Mathematically seamless with straight edges along shared tile borders!
        if n and w:
            dists.append((x + y) * 0.44)
        if n and e:
            dists.append(((TILE - 1 - x) + y) * 0.44)
        if s and w:
            dists.append((x + (TILE - 1 - y)) * 0.44)
        if s and e:
            dists.append(((TILE - 1 - x) + (TILE - 1 - y)) * 0.44)

        d = min(dists) if dists else 999.0

    # Organic shoreline wave that matches cleanly across tile borders (periodic in 32px!)
    wave_h = math.sin(x * (math.tau / 32.0) + seed * 0.13) * 2.2 + math.cos(x * (math.tau / 16.0) - seed * 0.21) * 1.1
    wave_v = math.sin(y * (math.tau / 32.0) + seed * 0.17) * 2.2 + math.cos(y * (math.tau / 16.0) + seed * 0.09) * 1.1
    fbm = (periodic_fbm(x, y, seed, ((16, 0.55), (8, 0.30), (4, 0.15))) - 0.5) * 4.4

    ex = min(x, TILE - 1 - x) / 6.0
    ey = min(y, TILE - 1 - y) / 6.0
    damp = min(1.0, min(ex, ey) * 0.78 + 0.35)
    return d - (fbm + (wave_h + wave_v) * 0.48) * damp

def make_transition_tile(
    mask4: int,
    corner: str | None,
    pixel_fn: Callable[[int, int, float, float], tuple[int, int, int, int]],
    base_depth: float,
    seed: int,
) -> Image.Image:
    img = Image.new("RGBA", (TILE, TILE), (0, 0, 0, 0))
    px = img.load()
    for y in range(TILE):
        for x in range(TILE):
            dist = organic_edge_distance(x, y, mask4, seed, corner)
            c = pixel_fn(x, y, dist, base_depth)
            if c[3] > 0:
                px[x, y] = c
    return img

def build_land_transition(atlas: Image.Image, base_idx: int, biome: str, seed: int) -> None:
    pal = PALETTES[biome]
    base_mid = biome_mid(pal)

    def px_fn(x: int, y: int, dist: float, max_d: float) -> tuple[int, int, int, int]:
        n = periodic_fbm(x, y, seed + 23, ((8, 0.55), (4, 0.45)))
        col = lerp_c(base_mid, biome_surface_color(pal, 0.5 + (n - 0.5) * 0.48), 0.72)
        if dist <= max_d - 2.6:
            return rgba(col, 255)
        elif dist <= max_d - 0.4:
            bayer = ((x & 1) * 2 + (y & 1)) * 0.25
            return rgba(col, 235 if n + 0.22 > bayer else 0)
        elif dist <= max_d + 1.2:
            c = lerp_c(col, pal["dark"] if biome != "snow" else pal["ice"], 0.45)
            return rgba(c, 115 if hash2(x, y, seed + 91) > 0.48 else 0)
        return (0, 0, 0, 0)

    for mask4 in range(1, 16):
        paste_tile(atlas, base_idx + (mask4 - 1), make_transition_tile(mask4, None, px_fn, 7.2, seed))
    for i, corner in enumerate(("NE", "SE", "SW", "NW")):
        paste_tile(atlas, base_idx + 15 + i, make_transition_tile(0, corner, px_fn, 7.2, seed))

def build_direct_shore(atlas: Image.Image, base_idx: int, biome: str, seed: int) -> None:
    """Gentle, luminance-matched shoreline from land onto water with subtle wet rim, delicate foam & multi-step shallows."""
    pal = PALETTES[biome]
    wpal = PALETTES["water"]
    base_mid = biome_mid(pal)

    def px_fn(x: int, y: int, dist: float, max_d: float) -> tuple[int, int, int, int]:
        n = periodic_fbm(x, y, seed + 41, ((8, 0.55), (4, 0.45)))
        land_col = lerp_c(base_mid, biome_surface_color(pal, 0.5 + (n - 0.5) * 0.48), 0.72)
        if dist <= max_d - 5.0:
            # Smooth dry land lip matching adjacent terrainTile ground
            return rgba(land_col, 255)
        elif dist <= max_d - 3.1:
            # Soft gently dampened shoreline rim (no dark abrupt stripe!)
            t = (dist - (max_d - 5.0)) / 1.9
            wet_col = lerp_c(land_col, pal["rim_wet"], 0.22 + 0.28 * t)
            return rgba(wet_col, 248)
        elif dist <= max_d - 1.5:
            # Delicate broken white-cyan foam flecks right along waterline
            h = hash2(x, y, seed + 17)
            if h > 0.38:
                return rgba(wpal["foam"], 190 if h > 0.62 else 145)
            return rgba(wpal["shallow"], 165)
        elif dist <= max_d + 4.8:
            # Smooth 4-stop turquoise shallow apron fading gently into deep water
            t = (dist - (max_d - 1.5)) / 6.3
            a = int(round(160 * ((1.0 - t) ** 1.25)))
            c = lerp_c(wpal["shallow"], wpal["light"], t * 0.55)
            return rgba(c, a)
        return (0, 0, 0, 0)

    for mask4 in range(1, 16):
        paste_tile(atlas, base_idx + (mask4 - 1), make_transition_tile(mask4, None, px_fn, 10.6, seed))
    for i, corner in enumerate(("NE", "SE", "SW", "NW")):
        paste_tile(atlas, base_idx + 15 + i, make_transition_tile(0, corner, px_fn, 10.6, seed))

def build_coastal_cliff_shore(atlas: Image.Image, base_idx: int, biome: str, seed: int) -> None:
    """Water-side-only coastal cliff overlay: crisp crashing surf & soft deep-blue water shadow (NO duplicate rock wall!)."""
    wpal = PALETTES["water"]

    def px_fn(x: int, y: int, dist: float, max_d: float) -> tuple[int, int, int, int]:
        h = hash2(x, y, seed + 73)
        if dist <= 1.2:
            # Crisp surf hugging the cliff base
            if h > 0.16:
                return rgba(wpal["foam"], 230)
            return rgba(wpal["foam_soft"], 185)
        elif dist <= 2.8:
            # Broken white foam wash fading outward
            t = (dist - 1.2) / 1.6
            if h > 0.28 + t * 0.45:
                return rgba(wpal["foam_soft"], int(round(195 * (1.0 - t * 0.45))))
            return rgba((10, 24, 38), int(round(115 * (1.0 - t * 0.2))))
        elif dist <= 8.5:
            # Soft translucent deep-blue cast shadow in water under the steep cliff
            t = (dist - 2.8) / 5.7
            return rgba((8, 20, 34), int(round(108 * ((1.0 - t) ** 1.35))))
        return (0, 0, 0, 0)

    for mask4 in range(1, 16):
        paste_tile(atlas, base_idx + (mask4 - 1), make_transition_tile(mask4, None, px_fn, 8.5, seed))
    for i, corner in enumerate(("NE", "SE", "SW", "NW")):
        paste_tile(atlas, base_idx + 15 + i, make_transition_tile(0, corner, px_fn, 8.5, seed))

def build_cliff_shadow(atlas: Image.Image, base_idx: int, seed: int) -> None:
    """Symmetric pure top-down drop shadow cast around cliff bases (subtle NW light bias, uniform width)."""
    def make_px_fn(alpha_scale: float) -> Callable[[int, int, float, float], tuple[int, int, int, int]]:
        def px_fn(x: int, y: int, dist: float, max_d: float) -> tuple[int, int, int, int]:
            if dist <= max_d:
                t = max(0.0, dist / max(1.0, max_d))
                if t < 0.34:
                    a = int(round(92 * alpha_scale))
                elif t < 0.70:
                    a = int(round(52 * alpha_scale))
                else:
                    a = int(round(22 * alpha_scale))
                return (16, 18, 22, a)
            return (0, 0, 0, 0)
        return px_fn

    depth = 6.2
    for mask4 in range(1, 16):
        # Shadow slightly stronger on south/east of cliff (CARD_N/CARD_W neighbors), equal width all around
        shade_sides = (1.0 if (mask4 & (CARD_N | CARD_W)) else 0.72)
        paste_tile(atlas, base_idx + (mask4 - 1), make_transition_tile(mask4, None, make_px_fn(shade_sides), depth, seed))
    for i, corner in enumerate(("NE", "SE", "SW", "NW")):
        shade_corner = 1.0 if corner == "NW" else (0.72 if corner == "SE" else 0.86)
        paste_tile(atlas, base_idx + 15 + i, make_transition_tile(0, corner, make_px_fn(shade_corner), depth, seed))

def build_lava_rim(atlas: Image.Image, base_idx: int, seed: int) -> None:
    """Scorched dark basalt shoreline & warm ember glow where solid terrain meets lava."""
    lpal = PALETTES["lava"]

    def px_fn(x: int, y: int, dist: float, max_d: float) -> tuple[int, int, int, int]:
        n = periodic_fbm(x, y, seed + 67, ((16, 0.6), (8, 0.28), (4, 0.12)))
        if dist <= max_d - 3.6:
            return rgba(lpal["crust_mid"] if n > 0.46 else lpal["crust_deep"], 255)
        elif dist <= max_d - 1.6:
            return rgba(lpal["crust_deep"], 244)
        elif dist <= max_d + 0.8:
            if hash2(x, y, seed + 13) > 0.38:
                return rgba(lpal["cool_red"], 200)
            return rgba(lpal["orange"], 155)
        return (0, 0, 0, 0)

    for mask4 in range(1, 16):
        paste_tile(atlas, base_idx + (mask4 - 1), make_transition_tile(mask4, None, px_fn, 8.2, seed))
    for i, corner in enumerate(("NE", "SE", "SW", "NW")):
        paste_tile(atlas, base_idx + 15 + i, make_transition_tile(0, corner, px_fn, 8.2, seed))

# ============================================================
# Editor palette icons (48..55): *High and *CoastCliff
# ============================================================

def draw_high_icon_tile(biome: str, base_tile_img: Image.Image) -> Image.Image:
    """Editor-only palette thumbnail: biome ground with a crisp high-ground chevron badge."""
    img = base_tile_img.copy()
    draw = ImageDraw.Draw(img)
    # Dark rounded pill background in top-right corner
    draw.rectangle((19, 2, 29, 12), fill=(24, 28, 34, 225), outline=(225, 232, 240, 210))
    # Crisp upward chevron (two stepped strokes)
    for ox, oy in ((24, 5), (23, 6), (25, 6), (22, 7), (26, 7), (24, 8), (23, 9), (25, 9)):
        draw.point((ox, oy), fill=(240, 246, 252, 255))
    return img

def draw_coast_cliff_icon_tile(biome: str) -> Image.Image:
    """Editor-only palette thumbnail: flat land above, single exposed cliff face, foam & water below."""
    pal = PALETTES[biome]
    wpal = PALETTES["water"]
    img = Image.new("RGBA", (TILE, TILE))
    px = img.load()
    for y in range(TILE):
        for x in range(TILE):
            n = periodic_fbm(x, y, 9500 + hash(biome) % 100, ((8, 0.6), (4, 0.4)))
            if y < 14:
                c = lerp_c(pal["base"][0], pal["base"][3], 0.45 + (n - 0.5) * 0.4)
            elif y < 16:
                c = scale_c(pal["cliff_cap"][0], 0.92)
            elif y < 21:
                c = pal["cliff_face"][2] if y < 18 else pal["cliff_face"][1]
            elif y == 21:
                c = pal["cliff_outline"]
            elif y < 24:
                c = wpal["foam"] if hash2(x, y, 9123) > 0.2 else wpal["foam_soft"]
            else:
                c = wpal["mid"] if n > 0.4 else wpal["deep"]
            px[x, y] = rgba(c)
    return img

# ============================================================
# Atlas generation & TOML writers
# ============================================================

def generate_atlas() -> Image.Image:
    atlas = Image.new("RGBA", (ATLAS_W, ATLAS_H), (0, 0, 0, 0))

    rock0 = draw_rock_tile(0)
    grass0 = draw_grass_tile(0)
    sand0 = draw_sand_tile(0)
    snow0 = draw_snow_tile(0)

    for v in range(8):
        paste_tile(atlas, ROCK_BASE + v, rock0 if v == 0 else draw_rock_tile(v))
        paste_tile(atlas, GRASS_BASE + v, grass0 if v == 0 else draw_grass_tile(v))
        paste_tile(atlas, SAND_BASE + v, sand0 if v == 0 else draw_sand_tile(v))
        paste_tile(atlas, SNOW_BASE + v, snow0 if v == 0 else draw_snow_tile(v))

    for v in range(8):
        paste_tile(atlas, WATER_BASE + v, draw_water_tile(v))
        paste_tile(atlas, LAVA_BASE + v, draw_lava_tile(v))

    # Row 1 palette icon tiles (48..55)
    paste_tile(atlas, ROCK_HIGH_ICON, draw_high_icon_tile("rock", rock0))
    paste_tile(atlas, GRASS_HIGH_ICON, draw_high_icon_tile("grass", grass0))
    paste_tile(atlas, SAND_HIGH_ICON, draw_high_icon_tile("sand", sand0))
    paste_tile(atlas, SNOW_HIGH_ICON, draw_high_icon_tile("snow", snow0))
    paste_tile(atlas, ROCK_COAST_CLIFF_ICON, draw_coast_cliff_icon_tile("rock"))
    paste_tile(atlas, GRASS_COAST_CLIFF_ICON, draw_coast_cliff_icon_tile("grass"))
    paste_tile(atlas, SAND_COAST_CLIFF_ICON, draw_coast_cliff_icon_tile("sand"))
    paste_tile(atlas, SNOW_COAST_CLIFF_ICON, draw_coast_cliff_icon_tile("snow"))

    cliff_defs = [
        ("rock", ROCK_CLIFF_BASE),
        ("grass", GRASS_CLIFF_BASE),
        ("sand", SAND_CLIFF_BASE),
        ("snow", SNOW_CLIFF_BASE),
    ]
    for biome, base in cliff_defs:
        for i, mask8 in enumerate(CANONICAL_BLOB_47):
            paste_tile(atlas, base + i, draw_cliff_blob_tile(biome, mask8, 0))
        paste_tile(atlas, base + 47, draw_cliff_blob_tile(biome, 255, 1))
        for ti in range(8):
            paste_tile(atlas, base + 48 + ti, draw_cliff_taper_tile(biome, ti))

    build_land_transition(atlas, TR_SAND_TO_ROCK, "sand", 7100)
    build_land_transition(atlas, TR_GRASS_TO_LAND, "grass", 7200)
    build_land_transition(atlas, TR_SNOW_TO_LAND, "snow", 7300)

    build_direct_shore(atlas, TR_ROCK_WATER, "rock", 8100)
    build_direct_shore(atlas, TR_GRASS_WATER, "grass", 8200)
    build_direct_shore(atlas, TR_SAND_WATER, "sand", 8300)
    build_direct_shore(atlas, TR_SNOW_WATER, "snow", 8400)

    build_coastal_cliff_shore(atlas, TR_ROCK_CLIFF_WATER, "rock", 9100)
    build_coastal_cliff_shore(atlas, TR_GRASS_CLIFF_WATER, "grass", 9200)
    build_coastal_cliff_shore(atlas, TR_SAND_CLIFF_WATER, "sand", 9300)
    build_coastal_cliff_shore(atlas, TR_SNOW_CLIFF_WATER, "snow", 9400)

    build_cliff_shadow(atlas, TR_CLIFF_SHADOW, 9700)
    build_lava_rim(atlas, TR_SOLID_TO_LAVA, 9800)

    return atlas

def weighted_random_list(base: int) -> list[int]:
    return [
        base + 0, base + 0, base + 1, base + 1,
        base + 2, base + 2, base + 3, base + 3,
        base + 4, base + 5, base + 6, base + 7,
    ]

def fmt_ints(vals: list[int]) -> str:
    return "[" + ", ".join(str(v) for v in vals) + "]"

def write_tileset_toml(path: Path) -> None:
    palette = [
        ROCK_BASE, GRASS_BASE, SAND_BASE, SNOW_BASE, WATER_BASE, LAVA_BASE,
        ROCK_HIGH_ICON, GRASS_HIGH_ICON, SAND_HIGH_ICON, SNOW_HIGH_ICON,
        ROCK_CLIFF_BASE, GRASS_CLIFF_BASE, SAND_CLIFF_BASE, SNOW_CLIFF_BASE,
        ROCK_COAST_CLIFF_ICON, GRASS_COAST_CLIFF_ICON, SAND_COAST_CLIFF_ICON, SNOW_COAST_CLIFF_ICON,
    ]
    lines: list[str] = [
        'type = "tileset"',
        '',
        'id = "terrain"',
        f'width = {ATLAS_W}',
        f'height = {ATLAS_H}',
        'texture = "Textures/Tiles/terrain#main"',
        f'paletteTiles = {fmt_ints(palette)}',
        '',
    ]

    land_entries = [
        (ROCK_BASE, "rock", "ground", "terrainTile"),
        (GRASS_BASE, "grass", "ground", "terrainTile"),
        (SAND_BASE, "sand", "ground", "terrainTile"),
        (SNOW_BASE, "snow", "ground", "terrainTile"),
        (WATER_BASE, "water", "water", "waterTile"),
        (LAVA_BASE, "lava", "lava", "lavaTile"),
    ]
    for base, group, terrain, renderer in land_entries:
        lines.extend([
            f'[tileData."{base}"]',
            f'terrain = "{terrain}"' if terrain != "ground" else '# default ground terrain',
            f'renderer = "{renderer}"',
            f'group = "{group}"',
            f'random = {fmt_ints(weighted_random_list(base))}',
            '',
        ])

    # Walkable high-ground tiles (reuse seamless base variants at runtime; icons 48..51 are palette-only)
    high_entries = [
        (ROCK_HIGH_ICON, ROCK_BASE, "rockHigh"),
        (GRASS_HIGH_ICON, GRASS_BASE, "grassHigh"),
        (SAND_HIGH_ICON, SAND_BASE, "sandHigh"),
        (SNOW_HIGH_ICON, SNOW_BASE, "snowHigh"),
    ]
    for icon_id, var_base, group in high_entries:
        lines.extend([
            f'[tileData."{icon_id}"]',
            '# default ground terrain (walkable high ground)',
            'renderer = "terrainTile"',
            f'group = "{group}"',
            f'random = {fmt_ints(weighted_random_list(var_base))}',
            '',
        ])

    def fmt_strs(vals: list[str]) -> str:
        return "[" + ", ".join(f'"{v}"' for v in vals) + "]"

    low_groups = ["rock", "grass", "sand", "snow"]
    high_groups = ["rockHigh", "grassHigh", "sandHigh", "snowHigh"]
    cliff_groups = ["rockCliff", "grassCliff", "sandCliff", "snowCliff"]
    coast_groups = ["rockCoastCliff", "grassCoastCliff", "sandCoastCliff", "snowCoastCliff"]

    cliff_connect = fmt_strs(high_groups + cliff_groups + coast_groups)
    coast_connect = fmt_strs(low_groups + high_groups + cliff_groups + coast_groups)

    cliff_entries = [
        (ROCK_CLIFF_BASE, "rockCliff"),
        (GRASS_CLIFF_BASE, "grassCliff"),
        (SAND_CLIFF_BASE, "sandCliff"),
        (SNOW_CLIFF_BASE, "snowCliff"),
    ]
    for base, group in cliff_entries:
        interior_list = [base + 46, base + 46, base + 46, base + 47]
        lines.extend([
            f'[tileData."{base}"]',
            'terrain = "cliff"',
            'renderer = "terrainTile"',
            f'group = "{group}"',
            '',
            f'[tileData."{base}".autoTile]',
            'mode = "Blob47"',
            f'baseTile = {base}',
            f'connectTo = {cliff_connect}',
            'clampToEdge = true',
            f'interiorRandom = {fmt_ints(interior_list)}',
            f'taperBaseTile = {base + 48}',
            f'taperOnGroups = {fmt_strs(high_groups)}',
            'taperRenderer = "terrainTile"',
            '',
        ])

    coast_entries = [
        (ROCK_COAST_CLIFF_ICON, ROCK_CLIFF_BASE, "rockCoastCliff"),
        (GRASS_COAST_CLIFF_ICON, GRASS_CLIFF_BASE, "grassCoastCliff"),
        (SAND_COAST_CLIFF_ICON, SAND_CLIFF_BASE, "sandCoastCliff"),
        (SNOW_COAST_CLIFF_ICON, SNOW_CLIFF_BASE, "snowCoastCliff"),
    ]
    for icon_id, base, group in coast_entries:
        interior_list = [base + 46, base + 46, base + 46, base + 47]
        lines.extend([
            f'[tileData."{icon_id}"]',
            'terrain = "cliff"',
            'renderer = "terrainTile"',
            f'group = "{group}"',
            '',
            f'[tileData."{icon_id}".autoTile]',
            'mode = "Blob47"',
            f'baseTile = {base}',
            f'connectTo = {coast_connect}',
            'clampToEdge = true',
            f'interiorRandom = {fmt_ints(interior_list)}',
            f'taperBaseTile = {base + 48}',
            f'taperOnGroups = {fmt_strs(low_groups + high_groups)}',
            'taperRenderer = "terrainTile"',
            '',
        ])

    transitions = [
        # Land-to-land soft feathering (matched to terrainTile macro shader!)
        (f'sourceGroups = {fmt_strs(["sand", "sandHigh"])}', fmt_strs(["rock", "rockHigh"]), TR_SAND_TO_ROCK, 10, "terrainTile"),
        (f'sourceGroups = {fmt_strs(["grass", "grassHigh"])}', fmt_strs(["rock", "rockHigh", "sand", "sandHigh"]), TR_GRASS_TO_LAND, 20, "terrainTile"),
        (f'sourceGroups = {fmt_strs(["snow", "snowHigh"])}', fmt_strs(["rock", "rockHigh", "sand", "sandHigh", "grass", "grassHigh"]), TR_SNOW_TO_LAND, 30, "terrainTile"),
        # Coastal cliff water surf & shadow FIRST (priority 35..38) so dry land shores cleanly sit above shadows!
        (f'sourceGroups = {fmt_strs(["rockCliff", "rockCoastCliff"])}', '["water"]', TR_ROCK_CLIFF_WATER, 35, "shoreOverlay"),
        (f'sourceGroups = {fmt_strs(["grassCliff", "grassCoastCliff"])}', '["water"]', TR_GRASS_CLIFF_WATER, 36, "shoreOverlay"),
        (f'sourceGroups = {fmt_strs(["sandCliff", "sandCoastCliff"])}', '["water"]', TR_SAND_CLIFF_WATER, 37, "shoreOverlay"),
        (f'sourceGroups = {fmt_strs(["snowCliff", "snowCoastCliff"])}', '["water"]', TR_SNOW_CLIFF_WATER, 38, "shoreOverlay"),
        # Direct shore onto water AFTER coastal shadows (priority 40..43)
        (f'sourceGroups = {fmt_strs(["rock", "rockHigh"])}', '["water"]', TR_ROCK_WATER, 40, "shoreOverlay"),
        (f'sourceGroups = {fmt_strs(["grass", "grassHigh"])}', '["water"]', TR_GRASS_WATER, 41, "shoreOverlay"),
        (f'sourceGroups = {fmt_strs(["sand", "sandHigh"])}', '["water"]', TR_SAND_WATER, 42, "shoreOverlay"),
        (f'sourceGroups = {fmt_strs(["snow", "snowHigh"])}', '["water"]', TR_SNOW_WATER, 43, "shoreOverlay"),
        # Cliff shadow onto low ground ONLY (excludes *CoastCliff & *High so flush sides stay shadow-free!)
        (f'sourceGroups = {fmt_strs(cliff_groups)}', fmt_strs(low_groups), TR_CLIFF_SHADOW, 60, ""),
        # Solid scorched rim onto lava (all solid terrain)
        (f'sourceGroups = {fmt_strs(low_groups + high_groups + cliff_groups + coast_groups)}', '["lava"]', TR_SOLID_TO_LAVA, 70, ""),
    ]

    for src, tgt, base, prio, renderer in transitions:
        lines.extend([
            '[[transitions]]',
            src,
            f'targetGroups = {tgt}',
            f'baseTile = {base}',
            f'priority = {prio}',
        ])
        if renderer:
            lines.append(f'renderer = "{renderer}"')
        lines.append('')

    path.write_text("\n".join(lines), encoding="utf-8", newline="\r\n")

def write_atlas_file(path: Path) -> None:
    content = (
        '[[sprite]]\n'
        'id = "main"\n'
        'x = 0\n'
        'y = 0\n'
        f'width = {ATLAS_W}\n'
        f'height = {ATLAS_H}\n'
    )
    path.write_text(content, encoding="utf-8", newline="\r\n")

# ============================================================
# Showcase map generator (64x64)
# ============================================================

GID_ROCK = 1 + ROCK_BASE
GID_GRASS = 1 + GRASS_BASE
GID_SAND = 1 + SAND_BASE
GID_SNOW = 1 + SNOW_BASE
GID_WATER = 1 + WATER_BASE
GID_LAVA = 1 + LAVA_BASE
GID_ROCK_HIGH = 1 + ROCK_HIGH_ICON
GID_GRASS_HIGH = 1 + GRASS_HIGH_ICON
GID_SAND_HIGH = 1 + SAND_HIGH_ICON
GID_SNOW_HIGH = 1 + SNOW_HIGH_ICON
GID_ROCK_CLIFF = 1 + ROCK_CLIFF_BASE
GID_GRASS_CLIFF = 1 + GRASS_CLIFF_BASE
GID_SAND_CLIFF = 1 + SAND_CLIFF_BASE
GID_SNOW_CLIFF = 1 + SNOW_CLIFF_BASE
GID_ROCK_COAST_CLIFF = 1 + ROCK_COAST_CLIFF_ICON
GID_GRASS_COAST_CLIFF = 1 + GRASS_COAST_CLIFF_ICON
GID_SAND_COAST_CLIFF = 1 + SAND_COAST_CLIFF_ICON
GID_SNOW_COAST_CLIFF = 1 + SNOW_COAST_CLIFF_ICON

def build_showcase_grid(w: int = 64, h: int = 64) -> list[list[int]]:
    grid = [[GID_GRASS for _ in range(h)] for _ in range(w)]

    def noise_blob(x: int, y: int, s: int) -> float:
        return math.sin(x * 0.19 + s) * 0.6 + math.cos(y * 0.21 - s * 0.7) * 0.4

    for y in range(h):
        for x in range(w):
            b = noise_blob(x, y, 1) * 3.0
            if x + (h - 1 - y) * 0.25 > 42 + b and y < 30 + b:
                grid[x][y] = GID_SNOW
            elif x < 26 + b and y > 34 + b:
                grid[x][y] = GID_SAND
            elif x > 36 + b and y > 34 + b:
                grid[x][y] = GID_ROCK

    for y in range(h):
        for x in range(w):
            dx = (x - 31.5) / 13.0
            dy = (y - 31.5) / 11.5
            warp = math.sin(y * 0.23) * 0.16 + math.cos(x * 0.21) * 0.14
            dist = dx * dx + dy * dy + warp
            if dist < 0.76:
                grid[x][y] = GID_WATER

    # Sandy beach strip on SW side of lake (direct sand -> water)
    for y in range(28, 43):
        for x in range(16, 28):
            if grid[x][y] != GID_WATER:
                near_water = any(
                    0 <= x + ox < w and 0 <= y + oy < h and grid[x + ox][y + oy] == GID_WATER
                    for ox in range(-2, 3) for oy in range(-2, 3)
                )
                if near_water:
                    grid[x][y] = GID_SAND

    # Rock cove on NW-North side (direct rock -> water)
    for y in range(17, 25):
        for x in range(24, 33):
            if grid[x][y] != GID_WATER:
                grid[x][y] = GID_ROCK

    # Water-only Coastal Cliffs: cliff edge ONLY faces the water, flush seamlessly with inland ground!
    def mark_coast_cliff(x0: int, y0: int, x1: int, y1: int, gid: int) -> None:
        for yy in range(max(0, y0), min(h, y1 + 1)):
            for xx in range(max(0, x0), min(w, x1 + 1)):
                if grid[xx][yy] == GID_WATER:
                    continue
                touches_water = any(
                    0 <= xx + ox < w and 0 <= yy + oy < h and grid[xx + ox][yy + oy] == GID_WATER
                    for ox, oy in ((0, -1), (1, 0), (0, 1), (-1, 0), (1, -1), (1, 1), (-1, 1), (-1, -1))
                )
                if touches_water:
                    grid[xx][yy] = gid

    mark_coast_cliff(34, 18, 42, 24, GID_SNOW_COAST_CLIFF)
    mark_coast_cliff(41, 25, 47, 34, GID_GRASS_COAST_CLIFF)
    mark_coast_cliff(24, 39, 33, 45, GID_SAND_COAST_CLIFF)

    def stamp_rect(x0: int, y0: int, x1: int, y1: int, gid: int) -> None:
        for yy in range(max(0, y0), min(h, y1 + 1)):
            for xx in range(max(0, x0), min(w, x1 + 1)):
                grid[xx][yy] = gid

    # NW Grass open-sided high-ground terrace with walkable ramp opening on the east side!
    stamp_rect(4, 4, 15, 10, GID_GRASS_HIGH)
    stamp_rect(4, 4, 15, 4, GID_GRASS_CLIFF)
    stamp_rect(4, 10, 11, 10, GID_GRASS_CLIFF)
    stamp_rect(4, 4, 4, 10, GID_GRASS_CLIFF)
    # Ramp opening left open at x=12..15, y=10 (connects grassHigh directly to low grass!)

    # NE Snow single-edge ridge escarpment (high ground extends seamlessly to map north/east edges!)
    stamp_rect(50, 0, 63, 12, GID_SNOW_HIGH)
    stamp_rect(50, 12, 63, 12, GID_SNOW_CLIFF)
    stamp_rect(50, 0, 50, 12, GID_SNOW_CLIFF)
    # Walkable ramp carved through south cliff at x=56..58
    grid[56][12] = GID_SNOW_HIGH
    grid[57][12] = GID_SNOW_HIGH
    grid[58][12] = GID_SNOW_HIGH

    # SW Sand mesa (closed north/west/south cliff rim, open ramp on east!)
    stamp_rect(5, 49, 16, 56, GID_SAND_HIGH)
    stamp_rect(5, 49, 16, 49, GID_SAND_CLIFF)
    stamp_rect(5, 56, 16, 56, GID_SAND_CLIFF)
    stamp_rect(5, 49, 5, 56, GID_SAND_CLIFF)

    # SE Rock fully enclosed classic cliff butte
    stamp_rect(53, 40, 58, 45, GID_ROCK_CLIFF)

    for y in range(46, 61):
        for x in range(42, 60):
            d = ((x - 51.0) / 7.5) ** 2 + ((y - 53.5) / 5.2) ** 2
            wob = math.sin(x * 0.45) * 0.22 + math.cos(y * 0.5) * 0.18
            if d + wob < 0.78:
                grid[x][y] = GID_LAVA
            elif d + wob < 1.25 and grid[x][y] != GID_LAVA:
                grid[x][y] = GID_ROCK

    stamp_rect(30, 30, 33, 32, GID_GRASS)
    grid[31][31] = GID_ROCK

    return grid

def encode_tile_grid_b64(grid: list[list[int]]) -> str:
    rows = len(grid)
    cols = len(grid[0])
    buf = bytearray(8 + rows * cols * 2)
    struct.pack_into("<ii", buf, 0, rows, cols)
    off = 8
    for x in range(rows):
        for y in range(cols):
            struct.pack_into("<H", buf, off, grid[x][y])
            off += 2
    comp = zlib.compressobj(level=9, wbits=-zlib.MAX_WBITS)
    raw = comp.compress(bytes(buf)) + comp.flush()
    return base64.b64encode(raw).decode("ascii")

def write_showcase_map_toml(path: Path, grid: list[list[int]]) -> None:
    b64 = encode_tile_grid_b64(grid)
    text = f'''mapVersion = "1.0.0"
tiles = "{b64}"
width = {len(grid)}
height = {len(grid[0])}
[[tilesets]]
tileSet = "terrain"
firstGid = 1
[[regions]]
id = "player0"
[regions.shape]
position = [432, 624]
type = "point"
[[regions]]
id = "player1"
[regions.shape]
position = [1552, 624]
type = "point"
[[triggers]]
id = "trigger_spawns"
enabled = true
mode = "repeatable"
events = [{{type = "mapStart"}}]
conditions = []
actions = [
  {{at = "player0", owner = 0, rotation = [1, 0], type = "playerSpawnPoint"}},
  {{at = "player1", owner = 1, rotation = [-1, 0], type = "playerSpawnPoint"}}
]
'''
    path.write_text(text, encoding="utf-8", newline="\r\n")

# ============================================================
# Exact Python mirror of AutoTileResolver for preview rendering
# ============================================================

GROUP_BY_GID = {
    GID_ROCK: "rock",
    GID_GRASS: "grass",
    GID_SAND: "sand",
    GID_SNOW: "snow",
    GID_WATER: "water",
    GID_LAVA: "lava",
    GID_ROCK_HIGH: "rockHigh",
    GID_GRASS_HIGH: "grassHigh",
    GID_SAND_HIGH: "sandHigh",
    GID_SNOW_HIGH: "snowHigh",
    GID_ROCK_CLIFF: "rockCliff",
    GID_GRASS_CLIFF: "grassCliff",
    GID_SAND_CLIFF: "sandCliff",
    GID_SNOW_CLIFF: "snowCliff",
    GID_ROCK_COAST_CLIFF: "rockCoastCliff",
    GID_GRASS_COAST_CLIFF: "grassCoastCliff",
    GID_SAND_COAST_CLIFF: "sandCoastCliff",
    GID_SNOW_COAST_CLIFF: "snowCoastCliff",
}

LOW_GROUPS = {"rock", "grass", "sand", "snow"}
HIGH_GROUPS = {"rockHigh", "grassHigh", "sandHigh", "snowHigh"}
CLIFF_GROUPS = {"rockCliff", "grassCliff", "sandCliff", "snowCliff"}
COAST_GROUPS = {"rockCoastCliff", "grassCoastCliff", "sandCoastCliff", "snowCoastCliff"}
CLIFF_CONNECT = HIGH_GROUPS | CLIFF_GROUPS | COAST_GROUPS
COAST_CONNECT = LOW_GROUPS | HIGH_GROUPS | CLIFF_GROUPS | COAST_GROUPS

CLIFF_BASE_BY_GROUP = {
    "rockCliff": ROCK_CLIFF_BASE,
    "grassCliff": GRASS_CLIFF_BASE,
    "sandCliff": SAND_CLIFF_BASE,
    "snowCliff": SNOW_CLIFF_BASE,
    "rockCoastCliff": ROCK_CLIFF_BASE,
    "grassCoastCliff": GRASS_CLIFF_BASE,
    "sandCoastCliff": SAND_CLIFF_BASE,
    "snowCoastCliff": SNOW_CLIFF_BASE,
}
LAND_BASE_BY_GROUP = {
    "rock": ROCK_BASE,
    "grass": GRASS_BASE,
    "sand": SAND_BASE,
    "snow": SNOW_BASE,
    "rockHigh": ROCK_BASE,
    "grassHigh": GRASS_BASE,
    "sandHigh": SAND_BASE,
    "snowHigh": SNOW_BASE,
    "water": WATER_BASE,
    "lava": LAVA_BASE,
}

TRANSITION_RULES = [
    ({"sand", "sandHigh"}, {"rock", "rockHigh"}, TR_SAND_TO_ROCK, 10),
    ({"grass", "grassHigh"}, {"rock", "rockHigh", "sand", "sandHigh"}, TR_GRASS_TO_LAND, 20),
    ({"snow", "snowHigh"}, {"rock", "rockHigh", "sand", "sandHigh", "grass", "grassHigh"}, TR_SNOW_TO_LAND, 30),
    ({"rockCliff", "rockCoastCliff"}, {"water"}, TR_ROCK_CLIFF_WATER, 35),
    ({"grassCliff", "grassCoastCliff"}, {"water"}, TR_GRASS_CLIFF_WATER, 36),
    ({"sandCliff", "sandCoastCliff"}, {"water"}, TR_SAND_CLIFF_WATER, 37),
    ({"snowCliff", "snowCoastCliff"}, {"water"}, TR_SNOW_CLIFF_WATER, 38),
    ({"rock", "rockHigh"}, {"water"}, TR_ROCK_WATER, 40),
    ({"grass", "grassHigh"}, {"water"}, TR_GRASS_WATER, 41),
    ({"sand", "sandHigh"}, {"water"}, TR_SAND_WATER, 42),
    ({"snow", "snowHigh"}, {"water"}, TR_SNOW_WATER, 43),
    (CLIFF_GROUPS, LOW_GROUPS, TR_CLIFF_SHADOW, 60),
    (LOW_GROUPS | HIGH_GROUPS | CLIFF_GROUPS | COAST_GROUPS, {"lava"}, TR_SOLID_TO_LAVA, 70),
]

def csharp_hash_variant(x: int, y: int, variants: list[int]) -> int:
    h = ((x * 73856093) ^ (y * 19349663)) & 0xFFFFFFFF
    h ^= h >> 13
    h = (h * 1274126177) & 0xFFFFFFFF
    h ^= h >> 16
    return variants[h % len(variants)]

def render_map_preview(atlas: Image.Image, grid: list[list[int]], scale: int = 1, infantry_path: Path | None = None, draw_spawns: bool = False) -> Image.Image:
    w, h = len(grid), len(grid[0])
    out = Image.new("RGBA", (w * TILE, h * TILE), (13, 18, 25, 255))

    def crop_tile(idx: int) -> Image.Image:
        c, r = idx % COLS, idx // COLS
        return atlas.crop((c * TILE, r * TILE, c * TILE + TILE, r * TILE + TILE))

    tile_cache: dict[int, Image.Image] = {}
    def get_tile(idx: int) -> Image.Image:
        t = tile_cache.get(idx)
        if t is None:
            t = crop_tile(idx)
            tile_cache[idx] = t
        return t

    def grp(x: int, y: int) -> str | None:
        if 0 <= x < w and 0 <= y < h:
            return GROUP_BY_GID.get(grid[x][y])
        return None

    for y in range(h):
        for x in range(w):
            g = grp(x, y)
            if g is None:
                continue
            if g in CLIFF_GROUPS or g in COAST_GROUPS:
                connect_set = CLIFF_CONNECT if g in CLIFF_GROUPS else COAST_CONNECT
                def conn(nx: int, ny: int) -> bool:
                    if not (0 <= nx < w and 0 <= ny < h):
                        return True
                    return grp(nx, ny) in connect_set
                n, e, s, ww = conn(x, y - 1), conn(x + 1, y), conn(x, y + 1), conn(x - 1, y)
                m = (BLOB_N if n else 0) | (BLOB_E if e else 0) | (BLOB_S if s else 0) | (BLOB_W if ww else 0)
                if n and e and conn(x + 1, y - 1): m |= BLOB_NE
                if s and e and conn(x + 1, y + 1): m |= BLOB_SE
                if s and ww and conn(x - 1, y + 1): m |= BLOB_SW
                if n and ww and conn(x - 1, y - 1): m |= BLOB_NW
                off = BLOB_LOOKUP[normalize_blob_mask(m)]
                base = CLIFF_BASE_BY_GROUP[g]
                local = csharp_hash_variant(x, y, [base + 46, base + 46, base + 46, base + 47]) if off == 46 else base + off
            else:
                base = LAND_BASE_BY_GROUP[g]
                local = csharp_hash_variant(x, y, weighted_random_list(base))

            out.alpha_composite(get_tile(local), (x * TILE, y * TILE))

            # Cliff taper end-caps (drawn underneath transition overlays, matching AutoTileResolver priority -10)
            if g in CLIFF_GROUPS or g in COAST_GROUPS:
                connect_set = CLIFF_CONNECT if g in CLIFF_GROUPS else COAST_CONNECT
                taper_set = HIGH_GROUPS if g in CLIFF_GROUPS else (LOW_GROUPS | HIGH_GROUPS)
                tbase_cap = CLIFF_BASE_BY_GROUP[g] + 48
                def is_exp(nx: int, ny: int) -> bool:
                    return (0 <= nx < w and 0 <= ny < h) and (grp(nx, ny) not in connect_set)
                def is_tap(nx: int, ny: int) -> bool:
                    return (0 <= nx < w and 0 <= ny < h) and (grp(nx, ny) in taper_set)
                ne_, ee_, se_, we_ = is_exp(x, y - 1), is_exp(x + 1, y), is_exp(x, y + 1), is_exp(x - 1, y)
                nt_, et_, st_, wt_ = is_tap(x, y - 1), is_tap(x + 1, y), is_tap(x, y + 1), is_tap(x - 1, y)
                if ne_ and wt_: out.alpha_composite(get_tile(tbase_cap + 0), (x * TILE, y * TILE))
                if ne_ and et_: out.alpha_composite(get_tile(tbase_cap + 1), (x * TILE, y * TILE))
                if se_ and wt_: out.alpha_composite(get_tile(tbase_cap + 2), (x * TILE, y * TILE))
                if se_ and et_: out.alpha_composite(get_tile(tbase_cap + 3), (x * TILE, y * TILE))
                if we_ and nt_: out.alpha_composite(get_tile(tbase_cap + 4), (x * TILE, y * TILE))
                if we_ and st_: out.alpha_composite(get_tile(tbase_cap + 5), (x * TILE, y * TILE))
                if ee_ and nt_: out.alpha_composite(get_tile(tbase_cap + 6), (x * TILE, y * TILE))
                if ee_ and st_: out.alpha_composite(get_tile(tbase_cap + 7), (x * TILE, y * TILE))

            for srcs, tgts, tbase, _prio in TRANSITION_RULES:
                if g not in tgts:
                    continue
                gn, ge, gs, gw = grp(x, y - 1), grp(x + 1, y), grp(x, y + 1), grp(x - 1, y)
                gne, gse, gsw, gnw = grp(x + 1, y - 1), grp(x + 1, y + 1), grp(x - 1, y + 1), grp(x - 1, y - 1)
                n = gn in srcs
                e = ge in srcs
                s = gs in srcs
                ww = gw in srcs
                m4 = (CARD_N if n else 0) | (CARD_E if e else 0) | (CARD_S if s else 0) | (CARD_W if ww else 0)
                if m4:
                    out.alpha_composite(get_tile(tbase + (m4 - 1)), (x * TILE, y * TILE))
                if not n and not e and gne in srcs:
                    out.alpha_composite(get_tile(tbase + 15), (x * TILE, y * TILE))
                if not s and not e and gse in srcs:
                    out.alpha_composite(get_tile(tbase + 16), (x * TILE, y * TILE))
                if not s and not ww and gsw in srcs:
                    out.alpha_composite(get_tile(tbase + 17), (x * TILE, y * TILE))
                if not n and not ww and gnw in srcs:
                    out.alpha_composite(get_tile(tbase + 18), (x * TILE, y * TILE))

    if infantry_path and infantry_path.exists():
        sheet = Image.open(infantry_path).convert("RGBA")
        frame = sheet.crop((0, 0, 24, 24))
        spots = [
            (13, 18), (14, 19), (15, 18),
            (46, 17), (47, 18),
            (15, 42), (16, 43),
            (43, 39), (44, 40),
            (31, 31),
            (7, 7),
            (54, 8),
        ]
        for sx, sy in spots:
            out.alpha_composite(frame, (sx * TILE + 4, sy * TILE + 4))

    if draw_spawns:
        draw = ImageDraw.Draw(out)
        for wx, wy, col in [(432, 624, (45, 140, 255)), (1552, 624, (235, 68, 68))]:
            r = 22
            draw.ellipse((wx - r, wy - r, wx + r, wy + r), fill=col, outline=(10, 14, 19), width=4)

    if scale != 1:
        out = out.resize((out.width * scale, out.height * scale), Image.Resampling.NEAREST)
    return out

def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--repo", default=".")
    parser.add_argument("--preview-dir", default="")
    args = parser.parse_args()

    repo = Path(args.repo).resolve()
    tiles_dir = repo / "res" / "base" / "Textures" / "Tiles"
    tileset_dir = repo / "res" / "base" / "Contents" / "Tilesets"
    map_dir = repo / "res" / "base" / "Map"
    tiles_dir.mkdir(parents=True, exist_ok=True)
    tileset_dir.mkdir(parents=True, exist_ok=True)
    map_dir.mkdir(parents=True, exist_ok=True)

    atlas = generate_atlas()
    atlas.save(tiles_dir / "terrain.png")
    write_atlas_file(tiles_dir / "terrain.atlas")
    write_tileset_toml(tileset_dir / "terrain.toml")

    grid = build_showcase_grid(64, 64)
    write_showcase_map_toml(map_dir / "terrainShowcase.toml", grid)

    preview_512 = render_map_preview(atlas, grid, scale=1, infantry_path=None, draw_spawns=True)
    preview_512 = preview_512.resize((512, 512), Image.Resampling.NEAREST)
    preview_512.save(map_dir / "terrainShowcase.png")

    if args.preview_dir:
        pdir = Path(args.preview_dir)
        pdir.mkdir(parents=True, exist_ok=True)
        infantry = repo / "resraw" / "base" / "Textures" / "Units" / "Union" / "Infantries" / "infantry.png"
        full = render_map_preview(atlas, grid, scale=1, infantry_path=infantry, draw_spawns=False)
        full.save(pdir / "terrain_preview.png")
        crop = full.crop((14 * TILE, 14 * TILE, 48 * TILE, 46 * TILE))
        crop.resize((crop.width * 2, crop.height * 2), Image.Resampling.NEAREST).save(pdir / "terrain_closeup.png")
        lava_crop = full.crop((40 * TILE, 42 * TILE, 62 * TILE, 62 * TILE))
        lava_crop.resize((lava_crop.width * 2, lava_crop.height * 2), Image.Resampling.NEAREST).save(pdir / "terrain_lava.png")
        # 4x zoomed corner closeup matching user's sand + water + sandCoastCliff corner!
        corner_crop = full.crop((22 * TILE, 37 * TILE, 27 * TILE, 42 * TILE))
        corner_crop.resize((corner_crop.width * 4, corner_crop.height * 4), Image.Resampling.NEAREST).save(pdir / "shore_corner_4x.png")

    print(f"Generated polished terrain atlas ({ATLAS_W}x{ATLAS_H}), tileset TOML, and showcase map.")

if __name__ == "__main__":
    main()
