#!/usr/bin/env python3
"""
Procedural stylized 2D sprite & UI icon generator for Survivor.io (Unity 6.7 URP Android).
Generates 22 Gameplay sprites (Assets/_Project/Art/Gameplay/) and 24 UI sprites
(Assets/_Project/Art/UI/) with 2x supersampled anti-aliasing, bold dark outlines,
crisp silhouettes, cel shading, and bright specular highlights.
"""

from __future__ import annotations

import math
import os
import random
from pathlib import Path
from typing import Iterable, List, Sequence, Tuple

from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
GAMEPLAY_DIR = ROOT / "Assets" / "_Project" / "Art" / "Gameplay"
UI_DIR = ROOT / "Assets" / "_Project" / "Art" / "UI"

OUTLINE_DARK = (15, 18, 30, 255)
OUTLINE_WARM = (30, 12, 18, 255)
WHITE = (255, 255, 255, 255)
S = 2  # 2x supersampling factor


# ---------------------------------------------------------------------------
# Core Rendering & Compositing Helpers
# ---------------------------------------------------------------------------

def new_canvas(w: int, h: int, color=(0, 0, 0, 0)) -> Image.Image:
    return Image.new("RGBA", (w * S, h * S), color)


def finish(img: Image.Image, target_w: int, target_h: int) -> Image.Image:
    return img.resize((target_w, target_h), Image.Resampling.LANCZOS)


def save_png(img: Image.Image, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    img.save(path, format="PNG", optimize=True)


def add_outline(img: Image.Image, radius: int, color=OUTLINE_DARK) -> Image.Image:
    """Adds a clean circular dark outline around non-transparent pixels."""
    if radius <= 0:
        return img
    alpha = img.split()[3]
    # Build smooth circular dilation by stamping offsets in a disk
    w, h = img.size
    dilated = Image.new("L", (w, h), 0)
    r = radius
    # Use a sampled circle perimeter + interior step for crisp circular stroke
    offsets = []
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            dist_sq = dx * dx + dy * dy
            if dist_sq <= r * r and dist_sq >= max(0, (r - 2) * (r - 2)):
                offsets.append((dx, dy))
    if not offsets:
        offsets = [(0, 0)]
    for dx, dy in offsets:
        shifted = ImageChops.offset(alpha, dx, dy)
        # Clear wrap-around edges
        draw_mask = ImageDraw.Draw(shifted)
        if dx > 0:
            draw_mask.rectangle([0, 0, dx - 1, h], fill=0)
        elif dx < 0:
            draw_mask.rectangle([w + dx, 0, w, h], fill=0)
        if dy > 0:
            draw_mask.rectangle([0, 0, w, dy - 1], fill=0)
        elif dy < 0:
            draw_mask.rectangle([0, h + dy, w, h], fill=0)
        dilated = ImageChops.lighter(dilated, shifted)
    # Threshold softly to keep anti-aliased edge
    outline_layer = Image.new("RGBA", (w, h), (color[0], color[1], color[2], 0))
    outline_layer.putalpha(dilated.point(lambda p: min(255, int(p * 1.35)) if p > 18 else 0))
    return Image.alpha_composite(outline_layer, img)


def add_glow(img: Image.Image, blur_radius: float, color: Tuple[int, int, int], strength: float = 0.85) -> Image.Image:
    """Adds a soft colored outer glow behind the sprite."""
    alpha = img.split()[3]
    blurred = alpha.filter(ImageFilter.GaussianBlur(radius=blur_radius * S))
    glow_alpha = blurred.point(lambda p: min(255, int(p * strength)))
    glow = Image.new("RGBA", img.size, (color[0], color[1], color[2], 0))
    glow.putalpha(glow_alpha)
    return Image.alpha_composite(glow, img)


def draw_radial_glow(size: Tuple[int, int], center: Tuple[float, float], radius: float,
                     inner_rgba: Tuple[int, int, int, int], outer_rgba: Tuple[int, int, int, int]) -> Image.Image:
    """Draws a smooth radial gradient circle using concentric blended rings."""
    w, h = size
    layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(layer)
    steps = max(24, int(radius / 2))
    cx, cy = center
    for i in range(steps, 0, -1):
        t = i / steps
        r = radius * t
        # Smooth ease out
        e = t * t
        col = tuple(int(inner_rgba[c] * (1 - e) + outer_rgba[c] * e) for c in range(4))
        draw.ellipse([cx - r, cy - r, cx + r, cy + r], fill=col)
    return layer


def draw_ring_glow(size: Tuple[int, int], center: Tuple[float, float], inner_r: float, outer_r: float,
                   peak_rgba: Tuple[int, int, int, int], edge_rgba: Tuple[int, int, int, int]) -> Image.Image:
    """Draws a glowing radial ring gradient."""
    w, h = size
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    cx, cy = center
    px = img.load()
    mid_r = (inner_r + outer_r) * 0.5
    half_band = max(1.0, (outer_r - inner_r) * 0.5)
    min_x = max(0, int(cx - outer_r - 2))
    max_x = min(w, int(cx + outer_r + 2))
    min_y = max(0, int(cy - outer_r - 2))
    max_y = min(h, int(cy + outer_r + 2))
    for y in range(min_y, max_y):
        dy = y - cy
        dy2 = dy * dy
        for x in range(min_x, max_x):
            dx = x - cx
            dist = math.sqrt(dx * dx + dy2)
            if inner_r <= dist <= outer_r:
                # Peak near outer 75% of ring
                norm = abs(dist - mid_r) / half_band
                falloff = max(0.0, 1.0 - norm * norm)
                col = tuple(int(edge_rgba[c] * (1 - falloff) + peak_rgba[c] * falloff) for c in range(4))
                px[x, y] = col
    return img


def star_points(cx: float, cy: float, outer_r: float, inner_r: float, points: int = 5,
                angle_offset: float = -math.pi / 2) -> List[Tuple[float, float]]:
    pts = []
    for i in range(points * 2):
        r = outer_r if i % 2 == 0 else inner_r
        a = angle_offset + i * math.pi / points
        pts.append((cx + math.cos(a) * r, cy + math.sin(a) * r))
    return pts


def regular_polygon(cx: float, cy: float, radius: float, sides: int,
                    angle_offset: float = -math.pi / 2) -> List[Tuple[float, float]]:
    return [
        (cx + math.cos(angle_offset + 2 * math.pi * i / sides) * radius,
         cy + math.sin(angle_offset + 2 * math.pi * i / sides) * radius)
        for i in range(sides)
    ]


def rot_pts(pts: Sequence[Tuple[float, float]], cx: float, cy: float, angle_rad: float) -> List[Tuple[float, float]]:
    ca, sa = math.cos(angle_rad), math.sin(angle_rad)
    return [
        (cx + (x - cx) * ca - (y - cy) * sa, cy + (x - cx) * sa + (y - cy) * ca)
        for x, y in pts
    ]


def draw_bevel_round_rect(w: int, h: int, radius: int, border_px: int,
                          fill_top: Tuple[int, int, int, int],
                          fill_bot: Tuple[int, int, int, int],
                          border_outer: Tuple[int, int, int, int],
                          border_inner: Tuple[int, int, int, int],
                          inner_glow: Tuple[int, int, int, int] | None = None) -> Image.Image:
    """
    Draws a 9-slice-safe beveled rounded rectangle with crisp top-to-bottom shading
    and clean border thickness.
    """
    img = new_canvas(w, h)
    W, H = w * S, h * S
    R = radius * S
    B = border_px * S

    # Outer dark/rim frame
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([2, 2, W - 3, H - 3], radius=R, fill=border_outer)

    # Secondary inner rim highlight
    rim_inset = max(S * 2, B // 3)
    d.rounded_rectangle([rim_inset, rim_inset, W - 1 - rim_inset, H - 1 - rim_inset],
                        radius=max(2, R - rim_inset + 2), fill=border_inner)

    # Interior fill with subtle vertical gradient (safe for horizontal 9-slice; gentle vertically)
    in_inset = max(S * 4, int(B * 0.62))
    grad = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(grad)
    for y in range(in_inset, H - in_inset):
        t = (y - in_inset) / max(1, (H - 2 * in_inset - 1))
        col = tuple(int(fill_top[c] * (1 - t) + fill_bot[c] * t) for c in range(4))
        gd.line([(in_inset, y), (W - 1 - in_inset, y)], fill=col)

    mask = Image.new("L", (W, H), 0)
    md = ImageDraw.Draw(mask)
    md.rounded_rectangle([in_inset, in_inset, W - 1 - in_inset, H - 1 - in_inset],
                         radius=max(2, R - in_inset + 2), fill=255)
    img.paste(grad, (0, 0), mask)

    # Crisp top highlight line inside the border (only across top edge, safely inside border)
    d = ImageDraw.Draw(img)
    if inner_glow is not None:
        d.rounded_rectangle([in_inset, in_inset, W - 1 - in_inset, H - 1 - in_inset],
                            radius=max(2, R - in_inset + 2), outline=inner_glow, width=S)

    return finish(img, w, h)


def draw_icon_badge(size: int, bg_top, bg_bot, rim_col, glow_col=None) -> Image.Image:
    """Creates a crisp stylized square-rounded badge backdrop for UI icons."""
    img = new_canvas(size, size)
    W, H = size * S, size * S
    pad = 8 * S
    rad = 22 * S
    d = ImageDraw.Draw(img)
    # Dark outer rim
    d.rounded_rectangle([pad - 3 * S, pad - 3 * S, W - pad + 3 * S, H - pad + 3 * S],
                        radius=rad + 3 * S, fill=OUTLINE_DARK)
    # Metallic/colored border
    d.rounded_rectangle([pad, pad, W - pad, H - pad], radius=rad, fill=rim_col)
    # Inner gradient
    in_pad = pad + 5 * S
    grad = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(grad)
    for y in range(in_pad, H - in_pad):
        t = (y - in_pad) / max(1, (H - 2 * in_pad))
        col = tuple(int(bg_top[c] * (1 - t) + bg_bot[c] * t) for c in range(4))
        gd.line([(in_pad, y), (W - in_pad, y)], fill=col)
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).rounded_rectangle([in_pad, in_pad, W - in_pad, H - in_pad],
                                           radius=max(4, rad - 5 * S), fill=255)
    img.paste(grad, (0, 0), mask)
    if glow_col:
        gl = draw_radial_glow((W, H), (W * 0.5, H * 0.45), W * 0.36,
                              (*glow_col, 110), (*glow_col, 0))
        img = Image.alpha_composite(img, gl)
    # Subtle top glass shine
    shine = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shine)
    sd.rounded_rectangle([in_pad + 4 * S, in_pad + 4 * S, W - in_pad - 4 * S, H * 0.46],
                         radius=max(4, rad - 8 * S), fill=(255, 255, 255, 26))
    img = Image.alpha_composite(img, shine)
    return img


# ---------------------------------------------------------------------------
# GAMEPLAY SPRITES (22)
# ---------------------------------------------------------------------------

def gen_spr_player() -> Image.Image:
    """Stylized tactical survivor hero: cyan/teal jacket, headband, crisp bright silhouette."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 134

    # Ground drop shadow
    d.ellipse([cx - 58, 208, cx + 58, 240], fill=(10, 14, 24, 115))

    # Headband trailing tails (fluttering left)
    d.polygon([(cx - 42, 72), (cx - 88, 60), (cx - 78, 80), (cx - 42, 84)], fill=(255, 72, 86, 255))
    d.polygon([(cx - 44, 82), (cx - 78, 94), (cx - 66, 108), (cx - 38, 92)], fill=(215, 42, 62, 255))

    # Boots
    d.rounded_rectangle([cx - 38, 194, cx - 8, 226], radius=10, fill=(36, 46, 62, 255))
    d.rounded_rectangle([cx + 8, 194, cx + 38, 226], radius=10, fill=(36, 46, 62, 255))
    d.rounded_rectangle([cx - 36, 212, cx - 10, 224], radius=6, fill=(72, 225, 245, 255))
    d.rounded_rectangle([cx + 10, 212, cx + 36, 224], radius=6, fill=(72, 225, 245, 255))

    # Tactical Cyan/Teal Jacket Torso
    d.rounded_rectangle([cx - 48, 122, cx + 48, 202], radius=24, fill=(18, 168, 196, 255))
    # Darker lower jacket shading
    d.rounded_rectangle([cx - 46, 164, cx + 46, 200], radius=16, fill=(12, 122, 150, 255))
    # Bright chest armor plate + center zip
    d.polygon([(cx - 30, 128), (cx + 30, 128), (cx + 22, 178), (cx - 22, 178)], fill=(45, 228, 248, 255))
    d.rectangle([cx - 4, 126, cx + 4, 198], fill=(22, 46, 66, 255))
    # Glowing core chest emblem
    d.polygon([(cx, 138), (cx + 12, 152), (cx, 166), (cx - 12, 152)], fill=(255, 232, 92, 255))
    # Belt with buckle
    d.rectangle([cx - 46, 178, cx + 46, 192], fill=(42, 48, 64, 255))
    d.rounded_rectangle([cx - 12, 175, cx + 12, 195], radius=4, fill=(255, 208, 64, 255))

    # Tactical Shoulder pads & arms
    d.ellipse([cx - 66, 124, cx - 32, 168], fill=(24, 195, 220, 255))
    d.ellipse([cx + 32, 124, cx + 66, 168], fill=(24, 195, 220, 255))
    # Bright arm gauntlets
    d.rounded_rectangle([cx - 62, 156, cx - 36, 186], radius=10, fill=(245, 200, 162, 255))
    d.rounded_rectangle([cx + 36, 156, cx + 62, 186], radius=10, fill=(245, 200, 162, 255))
    d.rounded_rectangle([cx - 64, 168, cx - 34, 182], radius=6, fill=(46, 58, 78, 255))
    d.rounded_rectangle([cx + 34, 168, cx + 64, 182], radius=6, fill=(46, 58, 78, 255))

    # Head (stylized chibi/heroic proportions so readable top-down)
    d.ellipse([cx - 48, 36, cx + 48, 132], fill=(255, 214, 176, 255))
    # Chin shadow
    d.pieslice([cx - 46, 40, cx + 46, 130], 20, 160, fill=(235, 182, 142, 255))
    d.ellipse([cx - 44, 42, cx + 44, 122], fill=(255, 214, 176, 255))

    # Spiky dark navy hair top
    hair_pts = [
        (cx - 50, 72), (cx - 54, 46), (cx - 32, 24), (cx - 14, 34),
        (cx, 16), (cx + 18, 30), (cx + 40, 22), (cx + 54, 48), (cx + 50, 72)
    ]
    d.polygon(hair_pts, fill=(32, 42, 68, 255))
    # Hair specular highlight
    d.polygon([(cx - 26, 36), (cx, 26), (cx + 22, 38), (cx, 44)], fill=(78, 108, 158, 255))

    # Crimson Headband across forehead + metallic front plate
    d.rounded_rectangle([cx - 50, 62, cx + 50, 84], radius=8, fill=(245, 58, 76, 255))
    d.rounded_rectangle([cx - 18, 60, cx + 18, 86], radius=6, fill=(210, 232, 248, 255))
    d.rectangle([cx - 12, 66, cx + 12, 72], fill=(255, 255, 255, 255))

    # Expressive determined eyes
    for ex in (cx - 20, cx + 20):
        d.ellipse([ex - 10, 90, ex + 10, 112], fill=(24, 32, 48, 255))
        d.ellipse([ex - 5, 93, ex + 4, 103], fill=(92, 244, 255, 255))
        d.ellipse([ex - 4, 92, ex + 1, 97], fill=WHITE)

    # Shoulder specular highlights
    d.arc([cx - 60, 128, cx - 36, 154], 200, 320, fill=(190, 252, 255, 255), width=5)
    d.arc([cx + 36, 128, cx + 60, 154], 220, 340, fill=(190, 252, 255, 255), width=5)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=5.0, color=(60, 230, 255), strength=0.35)
    return finish(img, 128, 128)


def gen_spr_player_dir_arrow() -> Image.Image:
    """Crisp bright yellow/cyan directional chevron indicator pointing +X."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    # Outer cyan chevron
    outer = [(64, 42), (186, 128), (64, 214), (104, 128)]
    d.polygon(outer, fill=(40, 235, 255, 255))
    # Bright golden-yellow inner chevron
    inner = [(86, 68), (168, 128), (86, 188), (118, 128)]
    d.polygon(inner, fill=(255, 230, 62, 255))
    # Specular white tip core
    core = [(118, 96), (156, 128), (118, 160), (134, 128)]
    d.polygon(core, fill=(255, 255, 230, 255))

    img = add_outline(img, radius=6, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=7.0, color=(255, 224, 64), strength=0.65)
    return finish(img, 128, 128)


def gen_spr_enemy_zombie() -> Image.Image:
    """Classic toxic green swarm zombie with menacing red eyes and ragged coat."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    # Shadow
    d.ellipse([cx - 52, 206, cx + 52, 236], fill=(8, 14, 12, 110))

    # Tattered dark-brown/olive torso
    d.rounded_rectangle([cx - 44, 128, cx + 44, 208], radius=20, fill=(68, 76, 56, 255))
    d.polygon([(cx - 42, 178), (cx - 24, 214), (cx - 6, 196), (cx + 12, 216), (cx + 34, 194), (cx + 42, 210), (cx + 42, 174)],
              fill=(50, 56, 42, 255))
    # Exposed toxic rib/slime splotch
    d.ellipse([cx - 18, 142, cx + 18, 174], fill=(116, 232, 76, 255))

    # Outstretched zombie arms
    d.rounded_rectangle([cx - 72, 128, cx - 34, 160], radius=12, fill=(102, 204, 72, 255))
    d.rounded_rectangle([cx + 34, 128, cx + 72, 160], radius=12, fill=(102, 204, 72, 255))
    # Darker claw tips
    d.ellipse([cx - 76, 134, cx - 56, 158], fill=(74, 156, 52, 255))
    d.ellipse([cx + 56, 134, cx + 76, 158], fill=(74, 156, 52, 255))

    # Oversized bulbous toxic green head
    d.ellipse([cx - 52, 34, cx + 52, 138], fill=(118, 224, 78, 255))
    # Head shadow bottom
    d.pieslice([cx - 50, 38, cx + 50, 136], 15, 165, fill=(76, 168, 52, 255))
    d.ellipse([cx - 46, 38, cx + 46, 124], fill=(118, 224, 78, 255))
    # Forehead highlight & toxic pustules
    d.ellipse([cx - 28, 46, cx + 14, 68], fill=(172, 252, 124, 255))
    d.ellipse([cx + 22, 56, cx + 36, 70], fill=(196, 255, 110, 255))
    # Stitch scar
    d.line([(cx - 28, 60), (cx - 6, 72)], fill=(38, 82, 34, 255), width=5)

    # Glowing menacing yellow-red eyes
    for ex in (cx - 22, cx + 22):
        d.ellipse([ex - 14, 78, ex + 14, 104], fill=(28, 20, 24, 255))
        d.ellipse([ex - 8, 84, ex + 8, 98], fill=(255, 76, 48, 255))
        d.ellipse([ex - 3, 86, ex + 3, 92], fill=(255, 244, 120, 255))

    # Jagged grin mouth
    d.rounded_rectangle([cx - 26, 110, cx + 26, 126], radius=6, fill=(32, 18, 24, 255))
    for tx in range(cx - 18, cx + 20, 12):
        d.polygon([(tx, 110), (tx + 8, 110), (tx + 4, 120)], fill=(235, 245, 200, 255))

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    return finish(img, 128, 128)


def gen_spr_enemy_runner() -> Image.Image:
    """Lean crimson/orange fast runner with angular swept-back crest & blazing eyes."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    # Shadow
    d.ellipse([cx - 46, 208, cx + 46, 234], fill=(16, 8, 12, 110))

    # Swept-back speed spikes/fins
    d.polygon([(cx - 44, 96), (cx - 88, 64), (cx - 56, 122)], fill=(255, 122, 34, 255))
    d.polygon([(cx + 44, 96), (cx + 88, 64), (cx + 56, 122)], fill=(255, 122, 34, 255))

    # Lean agile body
    d.polygon([(cx - 34, 126), (cx + 34, 126), (cx + 22, 204), (cx - 22, 204)], fill=(214, 42, 48, 255))
    # Bright orange chest stripe
    d.polygon([(cx, 132), (cx + 22, 160), (cx, 196), (cx - 22, 160)], fill=(255, 152, 42, 255))
    # Legs (agile stance)
    d.polygon([(cx - 24, 192), (cx - 6, 192), (cx - 18, 224), (cx - 34, 224)], fill=(158, 26, 36, 255))
    d.polygon([(cx + 6, 192), (cx + 24, 192), (cx + 34, 224), (cx + 18, 224)], fill=(158, 26, 36, 255))

    # Sharp angular predator head
    head_pts = [
        (cx, 24), (cx + 44, 62), (cx + 40, 114), (cx, 138), (cx - 40, 114), (cx - 44, 62)
    ]
    d.polygon(head_pts, fill=(238, 52, 54, 255))
    # Crest highlight
    d.polygon([(cx, 26), (cx + 18, 72), (cx, 84), (cx - 18, 72)], fill=(255, 192, 62, 255))

    # Fierce slanted glowing yellow eyes
    d.polygon([(cx - 32, 82), (cx - 8, 92), (cx - 12, 104), (cx - 34, 96)], fill=(255, 248, 120, 255))
    d.polygon([(cx + 32, 82), (cx + 8, 92), (cx + 12, 104), (cx + 34, 96)], fill=(255, 248, 120, 255))
    d.polygon([(cx - 24, 88), (cx - 14, 94), (cx - 22, 98)], fill=WHITE)
    d.polygon([(cx + 24, 88), (cx + 14, 94), (cx + 22, 98)], fill=WHITE)

    # Sharp clawed arms
    d.polygon([(cx - 36, 132), (cx - 72, 168), (cx - 44, 174)], fill=(255, 96, 42, 255))
    d.polygon([(cx + 36, 132), (cx + 72, 168), (cx + 44, 174)], fill=(255, 96, 42, 255))

    img = add_outline(img, radius=7, color=OUTLINE_WARM)
    img = add_glow(img, blur_radius=4.0, color=(255, 100, 30), strength=0.35)
    return finish(img, 128, 128)


def gen_spr_enemy_brute() -> Image.Image:
    """Heavy purple armored tank brute with bulky spiked pauldrons and visor."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    # Heavy ground shadow
    d.ellipse([cx - 82, 206, cx + 82, 242], fill=(12, 8, 22, 125))

    # Massive blocky legs
    d.rounded_rectangle([cx - 56, 184, cx - 12, 228], radius=12, fill=(68, 42, 112, 255))
    d.rounded_rectangle([cx + 12, 184, cx + 56, 228], radius=12, fill=(68, 42, 112, 255))

    # Bulky armored torso
    d.rounded_rectangle([cx - 72, 96, cx + 72, 202], radius=28, fill=(104, 58, 178, 255))
    # Chest steel-violet plate
    d.polygon([(cx - 54, 108), (cx + 54, 108), (cx + 44, 184), (cx - 44, 184)], fill=(138, 86, 222, 255))
    # Glowing magenta reactor core
    d.ellipse([cx - 18, 130, cx + 18, 166], fill=(255, 72, 210, 255))
    d.ellipse([cx - 9, 139, cx + 9, 157], fill=(255, 220, 250, 255))

    # Massive spiked pauldrons
    for side in (-1, 1):
        px = cx + side * 66
        d.ellipse([px - 32, 84, px + 32, 156], fill=(82, 46, 146, 255))
        d.ellipse([px - 24, 92, px + 24, 142], fill=(156, 104, 240, 255))
        # Steel shoulder spikes
        d.polygon([(px + side * 12, 96), (px + side * 42, 74), (px + side * 28, 118)], fill=(214, 220, 240, 255))
        d.polygon([(px + side * 16, 124), (px + side * 46, 120), (px + side * 22, 144)], fill=(182, 192, 218, 255))

    # Heavy armored helmeted head
    d.rounded_rectangle([cx - 44, 42, cx + 44, 114], radius=20, fill=(92, 52, 162, 255))
    d.rounded_rectangle([cx - 36, 48, cx + 36, 86], radius=14, fill=(164, 118, 246, 255))
    # Glowing magenta visor slit
    d.rounded_rectangle([cx - 30, 74, cx + 30, 94], radius=6, fill=(24, 14, 40, 255))
    d.rounded_rectangle([cx - 24, 79, cx + 24, 89], radius=4, fill=(255, 92, 214, 255))
    d.rectangle([cx - 16, 81, cx + 16, 84], fill=WHITE)

    # Metallic specular shine on helmet
    d.rounded_rectangle([cx - 26, 52, cx + 14, 62], radius=4, fill=(224, 200, 255, 255))

    img = add_outline(img, radius=8, color=OUTLINE_DARK)
    return finish(img, 128, 128)


def gen_spr_enemy_boss() -> Image.Image:
    """256x256 horned crimson/gold mech-mutant boss with imposing silhouette."""
    img = new_canvas(256, 256)
    d = ImageDraw.Draw(img)
    cx = 256

    # Ground shadow
    d.ellipse([cx - 160, 424, cx + 160, 486], fill=(16, 6, 12, 130))

    # Back energy spikes / golden halo crest
    for ang_deg in (-65, -40, 40, 65):
        a = math.radians(ang_deg - 90)
        p1 = (cx + math.cos(a) * 110, 175 + math.sin(a) * 110)
        p2 = (cx + math.cos(a) * 218, 175 + math.sin(a) * 218)
        pa = (cx + math.cos(a - 0.16) * 140, 175 + math.sin(a - 0.16) * 140)
        pb = (cx + math.cos(a + 0.16) * 140, 175 + math.sin(a + 0.16) * 140)
        d.polygon([p1, pa, p2, pb], fill=(255, 196, 48, 255))

    # Massive armored legs
    d.rounded_rectangle([cx - 118, 360, cx - 26, 464], radius=24, fill=(92, 18, 30, 255))
    d.rounded_rectangle([cx + 26, 360, cx + 118, 464], radius=24, fill=(92, 18, 30, 255))
    d.rounded_rectangle([cx - 108, 412, cx - 36, 456], radius=12, fill=(240, 176, 40, 255))
    d.rounded_rectangle([cx + 36, 412, cx + 108, 456], radius=12, fill=(240, 176, 40, 255))

    # Heavy crimson mech-mutant torso
    d.rounded_rectangle([cx - 144, 182, cx + 144, 392], radius=54, fill=(164, 22, 38, 255))
    # Gold chest ribcage armor
    d.polygon([(cx - 116, 206), (cx + 116, 206), (cx + 88, 356), (cx - 88, 356)], fill=(214, 36, 52, 255))
    d.polygon([(cx - 104, 212), (cx - 46, 212), (cx - 32, 336), (cx - 82, 336)], fill=(248, 188, 46, 255))
    d.polygon([(cx + 104, 212), (cx + 46, 212), (cx + 32, 336), (cx + 82, 336)], fill=(248, 188, 46, 255))

    # Glowing furnace reactor core
    d.ellipse([cx - 48, 236, cx + 48, 332], fill=(42, 12, 24, 255))
    d.ellipse([cx - 38, 246, cx + 38, 322], fill=(255, 118, 24, 255))
    d.ellipse([cx - 24, 260, cx + 24, 308], fill=(255, 236, 98, 255))
    d.ellipse([cx - 12, 272, cx + 12, 296], fill=WHITE)

    # Giant armored pauldrons + claw fists
    for side in (-1, 1):
        px = cx + side * 148
        d.ellipse([px - 68, 168, px + 68, 304], fill=(138, 18, 32, 255))
        d.ellipse([px - 54, 182, px + 54, 286], fill=(228, 44, 58, 255))
        # Gold trim band
        d.arc([px - 58, 178, px + 58, 290], 200, 340, fill=(255, 212, 68, 255), width=16)
        # Mechanical claw gauntlets
        d.rounded_rectangle([px - 44, 292, px + 44, 384], radius=20, fill=(76, 22, 36, 255))
        for ci in (-24, 0, 24):
            d.polygon([(px + ci - 10, 376), (px + ci + 10, 376), (px + ci, 418)], fill=(255, 206, 68, 255))

    # Massive curved golden bull/demon horns
    for side in (-1, 1):
        horn = [
            (cx + side * 54, 118),
            (cx + side * 120, 86),
            (cx + side * 150, 44),
            (cx + side * 134, 116),
            (cx + side * 70, 154),
        ]
        d.polygon(horn, fill=(255, 198, 48, 255))
        horn_hi = [
            (cx + side * 68, 118),
            (cx + side * 122, 90),
            (cx + side * 142, 56),
            (cx + side * 112, 110),
        ]
        d.polygon(horn_hi, fill=(255, 244, 158, 255))

    # Crowned Head
    d.rounded_rectangle([cx - 82, 74, cx + 82, 214], radius=38, fill=(196, 28, 44, 255))
    # Brow crest
    d.polygon([(cx - 88, 112), (cx, 82), (cx + 88, 112), (cx + 68, 140), (cx, 124), (cx - 68, 140)],
              fill=(248, 188, 46, 255))
    # Blazing visor eyes
    d.polygon([(cx - 62, 134), (cx - 14, 148), (cx - 22, 170), (cx - 66, 156)], fill=(255, 242, 88, 255))
    d.polygon([(cx + 62, 134), (cx + 14, 148), (cx + 22, 170), (cx + 66, 156)], fill=(255, 242, 88, 255))
    d.ellipse([cx - 44, 144, cx - 28, 158], fill=WHITE)
    d.ellipse([cx + 28, 144, cx + 44, 158], fill=WHITE)

    # Mechanical jaw grille
    d.rounded_rectangle([cx - 48, 176, cx + 48, 206], radius=10, fill=(46, 16, 26, 255))
    for gx in range(cx - 34, cx + 38, 16):
        d.rectangle([gx, 180, gx + 8, 202], fill=(255, 202, 74, 255))

    img = add_outline(img, radius=10, color=OUTLINE_WARM)
    img = add_glow(img, blur_radius=9.0, color=(255, 84, 36), strength=0.45)
    return finish(img, 256, 256)


def gen_spr_proj_kunai() -> Image.Image:
    """Silver-blue sleek throwing kunai pointing right +X."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cy = 128

    # Pommel ring (left)
    d.ellipse([22, cy - 22, 66, cy + 22], outline=(190, 218, 240, 255), width=10)
    # Wrapped tactical grip
    d.rounded_rectangle([58, cy - 12, 108, cy + 12], radius=6, fill=(42, 62, 92, 255))
    for gx in range(66, 104, 12):
        d.line([(gx, cy - 11), (gx + 6, cy + 11)], fill=(90, 220, 255, 255), width=4)
    # Cross collar
    d.rounded_rectangle([100, cy - 22, 118, cy + 22], radius=6, fill=(140, 174, 210, 255))

    # Sleek diamond kunai blade pointing +X
    blade_top = [(114, cy), (156, cy - 36), (236, cy)]
    blade_bot = [(114, cy), (156, cy + 36), (236, cy)]
    d.polygon(blade_top, fill=(224, 246, 255, 255))
    d.polygon(blade_bot, fill=(116, 172, 218, 255))
    # Crisp specular ridge
    d.line([(120, cy), (230, cy)], fill=WHITE, width=4)
    d.polygon([(148, cy - 24), (218, cy - 3), (156, cy - 6)], fill=WHITE)

    img = add_outline(img, radius=6, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=6.0, color=(110, 224, 255), strength=0.55)
    return finish(img, 128, 128)


def gen_spr_proj_shuriken_evo() -> Image.Image:
    """Glowing magenta/gold 4-blade Spirit Shuriken."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # 4 curved scythe-like blades
    base_blade = [(cx, cy - 24), (cx + 28, cy - 52), (cx + 104, cy - 22), (cx + 42, cy + 8), (cx, cy)]
    base_hi = [(cx + 12, cy - 20), (cx + 34, cy - 42), (cx + 94, cy - 20), (cx + 36, cy - 4)]
    for k in range(4):
        ang = k * math.pi / 2
        d.polygon(rot_pts(base_blade, cx, cy, ang), fill=(224, 48, 210, 255))
        d.polygon(rot_pts(base_hi, cx, cy, ang), fill=(255, 206, 72, 255))

    # Gold outer hub ring
    d.ellipse([cx - 38, cy - 38, cx + 38, cy + 38], fill=(255, 198, 48, 255))
    d.ellipse([cx - 24, cy - 24, cx + 24, cy + 24], fill=(42, 16, 68, 255))
    # Glowing spirit core
    d.ellipse([cx - 14, cy - 14, cx + 14, cy + 14], fill=(255, 118, 248, 255))
    d.ellipse([cx - 7, cy - 7, cx + 7, cy + 7], fill=WHITE)

    img = add_outline(img, radius=6, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=8.0, color=(255, 72, 226), strength=0.8)
    return finish(img, 128, 128)


def gen_spr_vfx_forcefield() -> Image.Image:
    """256x256 translucent cyan glowing ring aura."""
    W, H = 256 * S, 256 * S
    cx, cy = W * 0.5, H * 0.5

    # Soft translucent interior fill
    img = draw_radial_glow((W, H), (cx, cy), W * 0.45,
                           (40, 220, 255, 26), (40, 220, 255, 64))
    # Clear outside radius
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).ellipse([cx - W * 0.45, cy - W * 0.45, cx + W * 0.45, cy + W * 0.45], fill=255)
    img.putalpha(ImageChops.multiply(img.split()[3], mask))

    # Bright glowing ring band
    ring = draw_ring_glow((W, H), (cx, cy), W * 0.36, W * 0.48,
                          (90, 245, 255, 220), (30, 180, 255, 0))
    img = Image.alpha_composite(img, ring)

    # Crisp energy rim & subtle hex/tech pulse arcs
    d = ImageDraw.Draw(img)
    r_main = W * 0.42
    d.ellipse([cx - r_main, cy - r_main, cx + r_main, cy + r_main],
              outline=(210, 252, 255, 235), width=6)
    r_inner = W * 0.37
    for a0 in range(0, 360, 45):
        d.arc([cx - r_inner, cy - r_inner, cx + r_inner, cy + r_inner],
              a0, a0 + 24, fill=(130, 245, 255, 165), width=4)

    return finish(img, 256, 256)


def gen_spr_vfx_pressurefield_evo() -> Image.Image:
    """256x256 intense violet/gold Pressure Field energy ring."""
    W, H = 256 * S, 256 * S
    cx, cy = W * 0.5, H * 0.5

    img = draw_radial_glow((W, H), (cx, cy), W * 0.46,
                           (160, 50, 255, 38), (210, 70, 255, 86))
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).ellipse([cx - W * 0.46, cy - W * 0.46, cx + W * 0.46, cy + W * 0.46], fill=255)
    img.putalpha(ImageChops.multiply(img.split()[3], mask))

    # Intense violet outer glow + golden energy ring
    ring_v = draw_ring_glow((W, H), (cx, cy), W * 0.34, W * 0.49,
                            (196, 68, 255, 235), (120, 24, 210, 0))
    ring_g = draw_ring_glow((W, H), (cx, cy), W * 0.40, W * 0.455,
                            (255, 224, 88, 245), (255, 160, 30, 0))
    img = Image.alpha_composite(img, ring_v)
    img = Image.alpha_composite(img, ring_g)

    d = ImageDraw.Draw(img)
    r1 = W * 0.428
    d.ellipse([cx - r1, cy - r1, cx + r1, cy + r1], outline=(255, 246, 180, 250), width=7)
    # Pressure wave inner chevron ticks
    for k in range(12):
        ang = k * math.pi / 6
        p_in = (cx + math.cos(ang) * W * 0.34, cy + math.sin(ang) * W * 0.34)
        p_out = (cx + math.cos(ang) * W * 0.40, cy + math.sin(ang) * W * 0.40)
        d.line([p_in, p_out], fill=(255, 216, 86, 200), width=5)

    return finish(img, 256, 256)


def gen_spr_proj_guardian() -> Image.Image:
    """Spinning metallic blue saw/blade disc."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # 8 angled saw teeth
    tooth = [(cx - 10, cy - 68), (cx + 26, cy - 104), (cx + 30, cy - 66)]
    for k in range(8):
        ang = k * math.pi / 4
        d.polygon(rot_pts(tooth, cx, cy, ang), fill=(196, 236, 255, 255))

    # Outer steel-blue disc
    d.ellipse([cx - 76, cy - 76, cx + 76, cy + 76], fill=(56, 148, 232, 255))
    d.ellipse([cx - 64, cy - 64, cx + 64, cy + 64], fill=(116, 206, 255, 255))
    # Motion arc accents
    for a0 in (15, 135, 255):
        d.arc([cx - 56, cy - 56, cx + 56, cy + 56], a0, a0 + 68, fill=WHITE, width=7)

    # Center mechanical hub
    d.ellipse([cx - 32, cy - 32, cx + 32, cy + 32], fill=(32, 58, 96, 255))
    d.ellipse([cx - 18, cy - 18, cx + 18, cy + 18], fill=(96, 236, 255, 255))
    d.ellipse([cx - 8, cy - 8, cx + 8, cy + 8], fill=WHITE)

    img = add_outline(img, radius=6, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=6.0, color=(72, 198, 255), strength=0.6)
    return finish(img, 128, 128)


def gen_spr_proj_defender_evo() -> Image.Image:
    """Fiery gold/red Defender blazing blade."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # 10 blazing curved flame-saw teeth
    tooth_outer = [(cx - 14, cy - 64), (cx + 32, cy - 110), (cx + 38, cy - 60)]
    tooth_inner = [(cx - 4, cy - 68), (cx + 24, cy - 98), (cx + 26, cy - 66)]
    for k in range(10):
        ang = k * (2 * math.pi / 10)
        d.polygon(rot_pts(tooth_outer, cx, cy, ang), fill=(255, 68, 32, 255))
        d.polygon(rot_pts(tooth_inner, cx, cy, ang), fill=(255, 214, 58, 255))

    # Fiery crimson & gold core ring
    d.ellipse([cx - 72, cy - 72, cx + 72, cy + 72], fill=(224, 38, 32, 255))
    d.ellipse([cx - 58, cy - 58, cx + 58, cy + 58], fill=(255, 168, 32, 255))
    for a0 in (0, 120, 240):
        d.arc([cx - 48, cy - 48, cx + 48, cy + 48], a0, a0 + 75, fill=(255, 252, 196, 255), width=8)

    d.ellipse([cx - 28, cy - 28, cx + 28, cy + 28], fill=(64, 16, 18, 255))
    d.ellipse([cx - 16, cy - 16, cx + 16, cy + 16], fill=(255, 232, 92, 255))
    d.ellipse([cx - 7, cy - 7, cx + 7, cy + 7], fill=WHITE)

    img = add_outline(img, radius=6, color=OUTLINE_WARM)
    img = add_glow(img, blur_radius=8.0, color=(255, 108, 24), strength=0.85)
    return finish(img, 128, 128)


def gen_spr_vfx_lightning() -> Image.Image:
    """128x256 jagged electric cyan lightning bolt."""
    img = new_canvas(128, 256)
    d = ImageDraw.Draw(img)

    # Outer jagged cyan bolt polygon
    bolt = [
        (146, 36), (82, 194), (138, 194), (74, 336), (126, 336), (96, 474),
        (194, 298), (136, 298), (192, 154), (136, 154), (178, 36)
    ]
    d.polygon(bolt, fill=(52, 232, 255, 255))

    # Bright white electric core
    core = [
        (152, 52), (104, 180), (154, 180), (98, 322), (144, 322), (112, 448),
        (174, 308), (120, 308), (170, 168), (122, 168), (164, 52)
    ]
    d.polygon(core, fill=(236, 254, 255, 255))

    # Side electric crackles
    d.line([(106, 224), (56, 266), (76, 294)], fill=(116, 244, 255, 255), width=6)
    d.line([(170, 210), (212, 252), (194, 286)], fill=(116, 244, 255, 255), width=6)

    img = add_glow(img, blur_radius=10.0, color=(42, 216, 255), strength=0.95)
    return finish(img, 128, 256)


def gen_spr_vfx_supercell_evo() -> Image.Image:
    """128x256 intense gold/violet Supercell bolt + glow."""
    img = new_canvas(128, 256)
    d = ImageDraw.Draw(img)

    # Violet plasma aura shell
    outer_bolt = [
        (144, 32), (62, 198), (128, 198), (56, 348), (118, 348), (86, 476),
        (210, 294), (142, 294), (208, 148), (144, 148), (190, 32)
    ]
    d.polygon(outer_bolt, fill=(186, 58, 255, 255))

    # Gold lightning core
    mid_bolt = [
        (150, 46), (84, 186), (144, 186), (80, 334), (134, 334), (102, 456),
        (190, 304), (128, 304), (188, 160), (132, 160), (174, 46)
    ]
    d.polygon(mid_bolt, fill=(255, 214, 52, 255))

    # Blinding white center filament
    inner_bolt = [
        (154, 62), (106, 178), (154, 178), (102, 322), (144, 322), (114, 428),
        (170, 310), (122, 310), (168, 168), (126, 168), (162, 62)
    ]
    d.polygon(inner_bolt, fill=WHITE)

    # Crackling golden-violet side arcs + impact star at bottom
    d.line([(92, 216), (38, 266), (62, 302)], fill=(255, 218, 86, 255), width=7)
    d.line([(178, 196), (226, 248), (202, 290)], fill=(214, 122, 255, 255), width=7)
    d.polygon(star_points(116, 438, 52, 20, points=6), fill=(255, 238, 140, 220))

    img = add_glow(img, blur_radius=12.0, color=(190, 72, 255), strength=0.95)
    img = add_glow(img, blur_radius=6.0, color=(255, 210, 60), strength=0.65)
    return finish(img, 128, 256)


def gen_spr_gem_small() -> Image.Image:
    """Bright cyan diamond XP gem."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    top = (cx, cy - 86)
    right = (cx + 62, cy)
    bot = (cx, cy + 86)
    left = (cx - 62, cy)
    mid = (cx, cy)

    # Faceted diamond
    d.polygon([top, right, mid], fill=(82, 236, 255, 255))
    d.polygon([top, mid, left], fill=(156, 248, 255, 255))
    d.polygon([mid, right, bot], fill=(18, 154, 214, 255))
    d.polygon([left, mid, bot], fill=(38, 198, 242, 255))

    # Inner diamond crown facet
    inner = [(cx, cy - 48), (cx + 32, cy), (cx, cy + 48), (cx - 32, cy)]
    d.polygon(inner, fill=(196, 254, 255, 255))
    # Specular glint
    d.polygon([(cx - 10, cy - 44), (cx - 28, cy - 8), (cx - 8, cy - 16)], fill=WHITE)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=7.0, color=(56, 232, 255), strength=0.65)
    return finish(img, 128, 128)


def gen_spr_gem_medium() -> Image.Image:
    """Emerald green hexagonal XP gem."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    outer = regular_polygon(cx, cy, 86, 6, -math.pi / 2)
    inner = regular_polygon(cx, cy, 52, 6, -math.pi / 2)
    colors = [
        (134, 252, 134, 255), (56, 224, 96, 255), (24, 174, 74, 255),
        (16, 136, 62, 255), (38, 196, 86, 255), (92, 242, 118, 255)
    ]
    for i in range(6):
        j = (i + 1) % 6
        d.polygon([outer[i], outer[j], inner[j], inner[i]], fill=colors[i])
    d.polygon(inner, fill=(116, 252, 138, 255))
    # Bright specular facet
    d.polygon([inner[5], inner[0], (cx, cy), inner[4]], fill=(214, 255, 218, 255))
    d.ellipse([cx - 26, cy - 38, cx - 8, cy - 20], fill=WHITE)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=7.0, color=(64, 242, 112), strength=0.65)
    return finish(img, 128, 128)


def gen_spr_gem_large() -> Image.Image:
    """Radiant gold/magenta star XP gem."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # Outer golden 6-point radiant star
    outer = star_points(cx, cy, 94, 48, points=6)
    d.polygon(outer, fill=(255, 196, 38, 255))
    # Bright inner magenta crystal star
    mid = star_points(cx, cy, 68, 34, points=6)
    d.polygon(mid, fill=(255, 62, 206, 255))
    # Bright glowing gold-white core
    core = star_points(cx, cy, 38, 20, points=6)
    d.polygon(core, fill=(255, 238, 122, 255))
    d.ellipse([cx - 14, cy - 14, cx + 14, cy + 14], fill=WHITE)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=9.0, color=(255, 168, 52), strength=0.8)
    return finish(img, 128, 128)


def gen_spr_pickup_magnet() -> Image.Image:
    """Red/silver horseshoe magnet."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 126

    # Red U-arch outer body
    d.pieslice([cx - 82, cy - 82, cx + 82, cy + 82], 180, 360, fill=(232, 42, 54, 255))
    # Legs
    d.rectangle([cx - 82, cy, cx - 38, cy + 68], fill=(232, 42, 54, 255))
    d.rectangle([cx + 38, cy, cx + 82, cy + 68], fill=(232, 42, 54, 255))

    # Cut out inner U-hole
    d.pieslice([cx - 38, cy - 38, cx + 38, cy + 38], 180, 360, fill=(0, 0, 0, 0))
    d.rectangle([cx - 38, cy - 2, cx + 38, cy + 72], fill=(0, 0, 0, 0))

    # Specular red highlight arc
    d.arc([cx - 68, cy - 68, cx + 68, cy + 68], 200, 320, fill=(255, 126, 126, 255), width=10)

    # Silver magnetic tips
    d.rounded_rectangle([cx - 82, cy + 34, cx - 38, cy + 76], radius=6, fill=(214, 228, 242, 255))
    d.rounded_rectangle([cx + 38, cy + 34, cx + 82, cy + 76], radius=6, fill=(214, 228, 242, 255))
    d.rectangle([cx - 76, cy + 40, cx - 64, cy + 70], fill=WHITE)
    d.rectangle([cx + 44, cy + 40, cx + 56, cy + 70], fill=WHITE)

    # Subtle electric attraction arcs between tips
    d.arc([cx - 42, cy + 42, cx + 42, cy + 92], 20, 160, fill=(92, 240, 255, 255), width=5)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=6.0, color=(90, 220, 255), strength=0.45)
    return finish(img, 128, 128)


def gen_spr_pickup_meat() -> Image.Image:
    """Stylized cartoon drumstick heal meat."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)

    # Diagonal bone handle (bottom-left to center)
    d.line([(62, 194), (132, 124)], fill=(246, 238, 218, 255), width=26)
    d.ellipse([36, 174, 74, 212], fill=(246, 238, 218, 255))
    d.ellipse([54, 188, 92, 226], fill=(232, 220, 196, 255))

    # Juicy roasted meat bulb (top-right)
    meat_layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    md = ImageDraw.Draw(meat_layer)
    md.ellipse([76, 46, 216, 174], fill=(198, 86, 44, 255))
    md.ellipse([86, 52, 210, 160], fill=(228, 108, 52, 255))
    # Grill sear stripes
    for offset in (-20, 10, 40):
        md.line([(114 + offset, 64), (144 + offset, 120)], fill=(134, 48, 24, 255), width=8)
    # Glossy highlight
    md.ellipse([120, 66, 176, 98], fill=(255, 178, 114, 255))
    md.ellipse([132, 72, 160, 86], fill=(255, 244, 222, 255))

    img = Image.alpha_composite(img, meat_layer)
    img = add_outline(img, radius=7, color=OUTLINE_WARM)
    img = add_glow(img, blur_radius=6.0, color=(98, 245, 134), strength=0.4)
    return finish(img, 128, 128)


def gen_spr_pickup_bomb() -> Image.Image:
    """Glossy black/red glowing bomb with bright sparking fuse."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 122, 146

    # Fuse cord curving top-right
    d.arc([cx - 8, cy - 118, cx + 88, cy - 22], 210, 350, fill=(214, 178, 118, 255), width=10)

    # Fuse collar
    d.rounded_rectangle([cx - 24, cy - 88, cx + 24, cy - 58], radius=8, fill=(84, 92, 110, 255))

    # Glossy charcoal/black spherical bomb body
    d.ellipse([cx - 72, cy - 72, cx + 72, cy + 72], fill=(28, 32, 44, 255))
    d.ellipse([cx - 64, cy - 64, cx + 58, cy + 58], fill=(48, 54, 72, 255))

    # Glowing crimson hazard emblem / core glow
    d.ellipse([cx - 28, cy - 18, cx + 28, cy + 38], fill=(238, 38, 48, 255))
    d.polygon(star_points(cx, cy + 10, 22, 10, points=4), fill=(255, 212, 74, 255))

    # Glossy white rim highlight
    d.ellipse([cx - 48, cy - 52, cx - 14, cy - 24], fill=(168, 186, 214, 255))
    d.ellipse([cx - 42, cy - 46, cx - 26, cy - 32], fill=WHITE)

    # Bright spark burst at fuse tip
    sx, sy = cx + 78, cy - 78
    d.polygon(star_points(sx, sy, 34, 12, points=6), fill=(255, 118, 32, 255))
    d.polygon(star_points(sx, sy, 22, 8, points=6), fill=(255, 240, 96, 255))
    d.ellipse([sx - 8, sy - 8, sx + 8, sy + 8], fill=WHITE)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=7.0, color=(255, 76, 36), strength=0.6)
    return finish(img, 128, 128)


def gen_spr_arena_boundary() -> Image.Image:
    """128x128 hazard red/yellow glowing laser barrier segment."""
    img = new_canvas(128, 128)
    W, H = 128 * S, 128 * S
    d = ImageDraw.Draw(img)

    # Soft crimson laser glow across middle band
    for y in range(44, H - 44):
        dist = abs(y - H * 0.5) / (H * 0.5 - 44)
        a = int(max(0.0, (1.0 - dist * dist)) * 185)
        d.line([(0, y), (W, y)], fill=(255, 36, 48, a))

    # Solid core hazard beam with diagonal yellow/red warning stripes
    beam_top, beam_bot = 92, H - 92
    d.rectangle([0, beam_top, W, beam_bot], fill=(224, 28, 42, 245))
    stripe_w = 32
    for sx in range(-H, W + H, stripe_w * 2):
        pts = [(sx, beam_bot), (sx + stripe_w, beam_bot),
               (sx + stripe_w + 36, beam_top), (sx + 36, beam_top)]
        d.polygon(pts, fill=(255, 214, 42, 240))

    # Dark frame borders top & bottom of hazard bar
    d.rectangle([0, beam_top - 6, W, beam_top + 4], fill=OUTLINE_WARM)
    d.rectangle([0, beam_bot - 4, W, beam_bot + 6], fill=OUTLINE_WARM)

    # Glowing white-hot laser filament down the exact center
    d.rectangle([0, H // 2 - 6, W, H // 2 + 6], fill=(255, 240, 210, 235))
    d.rectangle([0, H // 2 - 2, W, H // 2 + 2], fill=WHITE)

    return finish(img, 128, 128)


def gen_spr_ground_chunk() -> Image.Image:
    """
    1024x1024 seamless dark-slate urban asphalt/tech tile grid with subtle road markings
    & clean contrast so bright gameplay sprites pop clearly (at PPU 100 = 10.24x10.24 world units).
    """
    SIZE = 1024
    img = Image.new("RGBA", (SIZE, SIZE), (30, 36, 48, 255))
    rng = random.Random(4207)

    # 1. Subtle seamless asphalt speckle noise (periodic modulo SIZE)
    px = img.load()
    for y in range(SIZE):
        for x in range(SIZE):
            # Low-amplitude subtle tonal variation
            n = rng.randint(-6, 6)
            r = max(18, min(58, 31 + n))
            g = max(22, min(64, 37 + n))
            b = max(30, min(78, 49 + n))
            px[x, y] = (r, g, b, 255)

    d = ImageDraw.Draw(img)

    # 2. Subtle asphalt aggregate patches (wrapped cleanly across edges)
    for _ in range(180):
        rx = rng.randint(0, SIZE - 1)
        ry = rng.randint(0, SIZE - 1)
        rad = rng.randint(10, 34)
        shade = rng.choice([(25, 30, 41, 48), (40, 48, 62, 42), (22, 26, 36, 52)])
        for ox in (-SIZE, 0, SIZE):
            for oy in (-SIZE, 0, SIZE):
                if -rad <= rx + ox <= SIZE + rad and -rad <= ry + oy <= SIZE + rad:
                    d.ellipse([rx + ox - rad, ry + oy - rad, rx + ox + rad, ry + oy + rad], fill=shade)

    # 3. 8x8 urban concrete/tech paving slab grid (each slab = 128x128 px)
    tile = 128
    for gx in range(0, SIZE, tile):
        # Soft bevel highlight next to seam
        d.line([(gx + 2, 0), (gx + 2, SIZE)], fill=(44, 53, 69, 255), width=2)
        d.line([(gx, 0), (gx, SIZE)], fill=(19, 23, 32, 255), width=3)
    for gy in range(0, SIZE, tile):
        d.line([(0, gy + 2), (SIZE, gy + 2)], fill=(44, 53, 69, 255), width=2)
        d.line([(0, gy), (SIZE, gy)], fill=(19, 23, 32, 255), width=3)

    # 4. Subtle recessed tech conduit lines every 512px (cross-roads)
    for pos in (256, 768):
        # Muted slate-cyan tech groove
        d.rectangle([pos - 5, 0, pos + 5, SIZE], fill=(22, 28, 39, 255))
        d.line([(pos, 0), (pos, SIZE)], fill=(46, 76, 98, 180), width=2)
        d.rectangle([0, pos - 5, SIZE, pos + 5], fill=(22, 28, 39, 255))
        d.line([(0, pos), (SIZE, pos)], fill=(46, 76, 98, 180), width=2)

    # 5. Subtle urban road lane dashes (centered along x=512 and y=512, muted ochre/slate so not distracting)
    dash_col = (76, 74, 58, 170)
    for y in range(24, SIZE, 128):
        d.rounded_rectangle([506, y, 518, y + 72], radius=3, fill=dash_col)
    for x in range(24, SIZE, 128):
        d.rounded_rectangle([x, 506, x + 72, 518], radius=3, fill=dash_col)

    # 6. Corner bolts / drainage grates on alternating slabs for tactical city feel
    for gx in range(0, SIZE, 256):
        for gy in range(0, SIZE, 256):
            # Junction node plate
            d.rounded_rectangle([gx + 8, gy + 8, gx + 28, gy + 28], radius=4,
                                fill=(36, 44, 58, 255), outline=(20, 25, 35, 255), width=2)
            d.ellipse([gx + 15, gy + 15, gx + 21, gy + 21], fill=(56, 86, 108, 255))

    # 7. Subtle urban drainage grate in center of one quadrant (clean, low-contrast)
    for (mx, my) in [(192, 192), (704, 704)]:
        d.rounded_rectangle([mx - 22, my - 22, mx + 22, my + 22], radius=5,
                            fill=(24, 29, 39, 255), outline=(44, 54, 70, 255), width=2)
        for sl in range(mx - 14, mx + 18, 9):
            d.line([(sl, my - 15), (sl, my + 15)], fill=(16, 20, 28, 255), width=4)

    return img


# ---------------------------------------------------------------------------
# UI ICONS & PANELS (24)
# ---------------------------------------------------------------------------

def make_weapon_icon(sprite_img: Image.Image, bg_top, bg_bot, rim_col, glow_col,
                     rotate_deg: float = 0.0, scale: float = 0.72) -> Image.Image:
    """Composes a crisp weapon icon inside a styled 128x128 badge."""
    badge = draw_icon_badge(128, bg_top, bg_bot, rim_col, glow_col)
    W, H = badge.size
    src = sprite_img.copy()
    # Crop transparent margins first so the actual silhouette fills the target icon scale cleanly
    bbox = src.getbbox()
    if bbox:
        src = src.crop(bbox)
    if rotate_deg != 0.0:
        src = src.rotate(rotate_deg, resample=Image.Resampling.BICUBIC, expand=True)
        bbox2 = src.getbbox()
        if bbox2:
            src = src.crop(bbox2)
    # Resize preserving aspect ratio (allows scaling both up and down cleanly)
    max_dim = int(W * scale)
    ratio = min(max_dim / max(1, src.width), max_dim / max(1, src.height))
    new_w = max(1, int(round(src.width * ratio)))
    new_h = max(1, int(round(src.height * ratio)))
    src = src.resize((new_w, new_h), Image.Resampling.LANCZOS)
    ox = (W - src.width) // 2
    oy = (H - src.height) // 2
    badge.alpha_composite(src, (ox, oy))
    return finish(badge, 128, 128)


def gen_icon_pas_scroll() -> Image.Image:
    """Koga Ninja Scroll passive icon (XP gain)."""
    badge = draw_icon_badge(128, (32, 68, 86, 255), (16, 36, 52, 255), (86, 226, 232, 255), (56, 230, 240))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    # Rolled parchment scroll angled slightly
    d.rounded_rectangle([62, 64, 194, 192], radius=14, fill=(248, 232, 184, 255))
    d.rounded_rectangle([62, 150, 194, 192], radius=12, fill=(224, 198, 142, 255))
    # Top & bottom wooden scroll rollers with gold end caps
    for ry in (56, 184):
        d.rounded_rectangle([46, ry, 210, ry + 20], radius=9, fill=(138, 72, 38, 255))
        d.rounded_rectangle([42, ry - 2, 62, ry + 22], radius=6, fill=(255, 206, 62, 255))
        d.rounded_rectangle([194, ry - 2, 214, ry + 22], radius=6, fill=(255, 206, 62, 255))
    # Bright cyan XP upward chevron rune on scroll
    d.polygon([(128, 92), (162, 134), (142, 134), (142, 166), (114, 166), (114, 134), (94, 134)],
              fill=(32, 206, 238, 255))
    fg = add_outline(fg, radius=6, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_pas_energydrink() -> Image.Image:
    """Energy Drink passive icon (HP Regen)."""
    badge = draw_icon_badge(128, (28, 78, 52, 255), (14, 42, 30, 255), (86, 242, 132, 255), (72, 245, 118))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    # Stylized soda/energy can
    d.rounded_rectangle([78, 54, 178, 204], radius=20, fill=(38, 214, 112, 255))
    # Metallic top & bottom rims
    d.rounded_rectangle([84, 46, 172, 68], radius=8, fill=(214, 228, 240, 255))
    d.rounded_rectangle([84, 192, 172, 210], radius=8, fill=(170, 188, 206, 255))
    # Dark wrap stripe
    d.rectangle([78, 94, 178, 168], fill=(24, 52, 42, 255))
    # Bright glowing green/white plus / regen cross
    d.rounded_rectangle([116, 104, 140, 158], radius=5, fill=(116, 255, 148, 255))
    d.rounded_rectangle([101, 119, 155, 143], radius=5, fill=(116, 255, 148, 255))
    # Specular highlight bar
    d.rounded_rectangle([90, 72, 102, 184], radius=5, fill=(255, 255, 255, 150))
    fg = add_outline(fg, radius=6, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_pas_exobracer() -> Image.Image:
    """Exo-Bracer passive icon (Duration / Mechanical gauntlet)."""
    badge = draw_icon_badge(128, (32, 56, 98, 255), (16, 28, 58, 255), (96, 182, 255, 255), (68, 166, 255))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    # Armored futuristic bracer cuff
    d.polygon([(66, 78), (190, 58), (204, 176), (80, 198)], fill=(68, 146, 232, 255))
    d.polygon([(74, 86), (184, 68), (190, 122), (80, 140)], fill=(124, 206, 255, 255))
    # Steel knuckle plates
    for kx in (92, 124, 156):
        d.rounded_rectangle([kx, 96, kx + 22, 156], radius=6, fill=(214, 232, 248, 255))
    # Glowing cyan energy conduit stripe
    d.polygon([(84, 146), (194, 128), (198, 150), (88, 168)], fill=(52, 245, 255, 255))
    fg = add_outline(fg, radius=6, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_pas_energycube() -> Image.Image:
    """Energy Cube passive icon (Cooldown reduction)."""
    badge = draw_icon_badge(128, (64, 34, 108, 255), (30, 16, 60, 255), (206, 118, 255, 255), (174, 82, 255))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    cx, cy = 128, 128
    # Isometric glowing neon cube
    top = [(cx, cy - 72), (cx + 66, cy - 34), (cx, cy + 4), (cx - 66, cy - 34)]
    left = [(cx - 66, cy - 34), (cx, cy + 4), (cx, cy + 78), (cx - 66, cy + 40)]
    right = [(cx + 66, cy - 34), (cx, cy + 4), (cx, cy + 78), (cx + 66, cy + 40)]
    d.polygon(top, fill=(138, 248, 255, 255))
    d.polygon(left, fill=(68, 166, 255, 255))
    d.polygon(right, fill=(166, 76, 255, 255))
    # Inner glowing core diamond
    d.polygon([(cx, cy - 34), (cx + 30, cy - 16), (cx, cy + 2), (cx - 30, cy - 16)], fill=WHITE)
    # Crisp edge highlights
    d.line([(cx, cy + 4), (cx, cy + 78)], fill=(224, 248, 255, 255), width=5)
    d.line([(cx - 66, cy - 34), (cx, cy + 4), (cx + 66, cy - 34)], fill=WHITE, width=5)

    fg = add_outline(fg, radius=6, color=OUTLINE_DARK)
    fg = add_glow(fg, blur_radius=6.0, color=(130, 210, 255), strength=0.6)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_ui_joystick_outer() -> Image.Image:
    """256x256 clean translucent ring for virtual joystick."""
    img = new_canvas(256, 256)
    W, H = 256 * S, 256 * S
    cx, cy = W * 0.5, H * 0.5
    d = ImageDraw.Draw(img)

    # Subtle translucent dark fill
    r_out = W * 0.44
    d.ellipse([cx - r_out, cy - r_out, cx + r_out, cy + r_out], fill=(16, 24, 38, 72))
    # Outer crisp cyan-white ring
    d.ellipse([cx - r_out, cy - r_out, cx + r_out, cy + r_out], outline=(190, 240, 255, 195), width=10)
    # Inner subtle ring
    r_in = W * 0.38
    d.ellipse([cx - r_in, cy - r_in, cx + r_in, cy + r_in], outline=(90, 220, 255, 95), width=4)

    # Subtle 4 cardinal ticks
    for ang in (0, 90, 180, 270):
        rad = math.radians(ang)
        p1 = (cx + math.cos(rad) * W * 0.34, cy + math.sin(rad) * W * 0.34)
        p2 = (cx + math.cos(rad) * W * 0.41, cy + math.sin(rad) * W * 0.41)
        d.line([p1, p2], fill=(210, 248, 255, 165), width=6)

    return finish(img, 256, 256)


def gen_ui_joystick_knob() -> Image.Image:
    """128x128 bright glowing thumb knob."""
    img = new_canvas(128, 128)
    W, H = 128 * S, 128 * S
    cx, cy = W * 0.5, H * 0.5

    glow = draw_radial_glow((W, H), (cx, cy), W * 0.46, (82, 232, 255, 175), (82, 232, 255, 0))
    img = Image.alpha_composite(img, glow)

    d = ImageDraw.Draw(img)
    r = W * 0.34
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(32, 198, 236, 235), outline=(228, 252, 255, 255), width=8)
    r2 = W * 0.25
    d.ellipse([cx - r2, cy - r2, cx + r2, cy + r2], fill=(128, 244, 255, 245))
    # Specular highlight
    d.ellipse([cx - 38, cy - 42, cx + 10, cy - 10], fill=(255, 255, 255, 200))

    return finish(img, 128, 128)


def gen_ui_panel_9slice() -> Image.Image:
    """128x128 dark slate rounded panel with subtle rim, 24px 9-slice border."""
    return draw_bevel_round_rect(
        128, 128, radius=16, border_px=6,
        fill_top=(30, 38, 54, 242),
        fill_bot=(20, 26, 38, 245),
        border_outer=(12, 16, 26, 255),
        border_inner=(82, 108, 146, 255),
        inner_glow=(128, 164, 206, 85),
    )


def gen_ui_card_normal() -> Image.Image:
    """128x128 navy/slate card with crisp cyan/white border, 24px 9-slice border."""
    return draw_bevel_round_rect(
        128, 128, radius=16, border_px=7,
        fill_top=(32, 52, 86, 252),
        fill_bot=(18, 30, 56, 252),
        border_outer=(12, 22, 42, 255),
        border_inner=(92, 232, 255, 255),
        inner_glow=(224, 252, 255, 165),
    )


def gen_ui_card_evo() -> Image.Image:
    """128x128 rich royal gold/crimson card with bright gold rim, 24px 9-slice border."""
    return draw_bevel_round_rect(
        128, 128, radius=16, border_px=8,
        fill_top=(148, 30, 52, 254),
        fill_bot=(78, 14, 34, 254),
        border_outer=(48, 12, 18, 255),
        border_inner=(255, 206, 56, 255),
        inner_glow=(255, 246, 178, 215),
    )


def gen_ui_bar_bg() -> Image.Image:
    """64x64 rounded dark bar background, 16px border."""
    return draw_bevel_round_rect(
        64, 64, radius=11, border_px=4,
        fill_top=(18, 22, 34, 238),
        fill_bot=(26, 32, 46, 242),
        border_outer=(10, 12, 20, 255),
        border_inner=(64, 78, 106, 255),
        inner_glow=None,
    )


def gen_ui_bar_fill() -> Image.Image:
    """64x64 bright white rounded bar fill for tinting, 16px border."""
    img = new_canvas(64, 64)
    W, H = 64 * S, 64 * S
    d = ImageDraw.Draw(img)
    pad = 4 * S
    rad = 9 * S
    # Clean pure white body with very gentle top shine so Unity Image.color tints cleanly
    d.rounded_rectangle([pad, pad, W - 1 - pad, H - 1 - pad], radius=rad, fill=(242, 246, 252, 255))
    d.rounded_rectangle([pad + 2 * S, pad + 2 * S, W - 1 - pad - 2 * S, H // 2], radius=max(2, rad - 3 * S),
                        fill=WHITE)
    return finish(img, 64, 64)


def gen_ui_slot_frame() -> Image.Image:
    """96x96 rounded square loadout slot frame, 16px border."""
    return draw_bevel_round_rect(
        96, 96, radius=12, border_px=5,
        fill_top=(24, 32, 48, 232),
        fill_bot=(16, 22, 34, 238),
        border_outer=(10, 14, 24, 255),
        border_inner=(104, 140, 184, 255),
        inner_glow=(182, 218, 255, 100),
    )


def gen_ui_star_filled() -> Image.Image:
    """64x64 bright golden star."""
    img = new_canvas(64, 64)
    d = ImageDraw.Draw(img)
    cx, cy = 64, 66
    pts = star_points(cx, cy, 50, 22, points=5)
    d.polygon(pts, fill=(255, 198, 36, 255))
    inner = star_points(cx, cy - 2, 36, 15, points=5)
    d.polygon(inner, fill=(255, 236, 110, 255))
    d.ellipse([cx - 10, cy - 18, cx + 6, cy - 4], fill=WHITE)
    img = add_outline(img, radius=5, color=OUTLINE_WARM)
    img = add_glow(img, blur_radius=4.0, color=(255, 206, 56), strength=0.55)
    return finish(img, 64, 64)


def gen_ui_star_empty() -> Image.Image:
    """64x64 muted dark star outline."""
    img = new_canvas(64, 64)
    d = ImageDraw.Draw(img)
    cx, cy = 64, 66
    pts = star_points(cx, cy, 50, 22, points=5)
    d.polygon(pts, fill=(44, 52, 72, 210))
    inner = star_points(cx, cy, 38, 16, points=5)
    d.polygon(inner, fill=(26, 32, 46, 225))
    img = add_outline(img, radius=4, color=(86, 100, 128, 235))
    return finish(img, 64, 64)


def gen_ui_icon_pause() -> Image.Image:
    """64x64 crisp pause bars."""
    img = new_canvas(64, 64)
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([26, 20, 54, 108], radius=9, fill=WHITE)
    d.rounded_rectangle([74, 20, 102, 108], radius=9, fill=WHITE)
    # Subtle light-cyan bottom tint
    d.rounded_rectangle([26, 76, 54, 108], radius=7, fill=(208, 238, 255, 255))
    d.rounded_rectangle([74, 76, 102, 108], radius=7, fill=(208, 238, 255, 255))
    img = add_outline(img, radius=5, color=OUTLINE_DARK)
    return finish(img, 64, 64)


def gen_ui_icon_skull() -> Image.Image:
    """64x64 crisp kill counter skull icon."""
    img = new_canvas(64, 64)
    d = ImageDraw.Draw(img)
    cx = 64

    # Cranium
    d.ellipse([cx - 42, 16, cx + 42, 92], fill=(244, 248, 255, 255))
    # Jaw
    d.rounded_rectangle([cx - 26, 76, cx + 26, 110], radius=10, fill=(224, 234, 246, 255))
    # Cheek indentation highlights
    d.ellipse([cx - 32, 22, cx + 18, 52], fill=WHITE)

    # Dark eye sockets
    d.ellipse([cx - 28, 46, cx - 8, 70], fill=OUTLINE_DARK)
    d.ellipse([cx + 8, 46, cx + 28, 70], fill=OUTLINE_DARK)
    # Nasal cavity
    d.polygon([(cx, 66), (cx + 8, 82), (cx - 8, 82)], fill=OUTLINE_DARK)
    # Teeth dividers
    for tx in (cx - 12, cx, cx + 12):
        d.line([(tx, 90), (tx, 108)], fill=OUTLINE_DARK, width=5)

    img = add_outline(img, radius=5, color=OUTLINE_DARK)
    return finish(img, 64, 64)


# ---------------------------------------------------------------------------
# Main Pipeline
# ---------------------------------------------------------------------------

def main() -> None:
    GAMEPLAY_DIR.mkdir(parents=True, exist_ok=True)
    UI_DIR.mkdir(parents=True, exist_ok=True)

    # Generate Gameplay sprites
    spr_kunai = gen_spr_proj_kunai()
    spr_shuriken = gen_spr_proj_shuriken_evo()
    spr_forcefield = gen_spr_vfx_forcefield()
    spr_pressure = gen_spr_vfx_pressurefield_evo()
    spr_guardian = gen_spr_proj_guardian()
    spr_defender = gen_spr_proj_defender_evo()
    spr_lightning = gen_spr_vfx_lightning()
    spr_supercell = gen_spr_vfx_supercell_evo()

    gameplay_assets = {
        "spr_player.png": gen_spr_player(),
        "spr_player_dir_arrow.png": gen_spr_player_dir_arrow(),
        "spr_enemy_zombie.png": gen_spr_enemy_zombie(),
        "spr_enemy_runner.png": gen_spr_enemy_runner(),
        "spr_enemy_brute.png": gen_spr_enemy_brute(),
        "spr_enemy_boss.png": gen_spr_enemy_boss(),
        "spr_proj_kunai.png": spr_kunai,
        "spr_proj_shuriken_evo.png": spr_shuriken,
        "spr_vfx_forcefield.png": spr_forcefield,
        "spr_vfx_pressurefield_evo.png": spr_pressure,
        "spr_proj_guardian.png": spr_guardian,
        "spr_proj_defender_evo.png": spr_defender,
        "spr_vfx_lightning.png": spr_lightning,
        "spr_vfx_supercell_evo.png": spr_supercell,
        "spr_gem_small.png": gen_spr_gem_small(),
        "spr_gem_medium.png": gen_spr_gem_medium(),
        "spr_gem_large.png": gen_spr_gem_large(),
        "spr_pickup_magnet.png": gen_spr_pickup_magnet(),
        "spr_pickup_meat.png": gen_spr_pickup_meat(),
        "spr_pickup_bomb.png": gen_spr_pickup_bomb(),
        "spr_arena_boundary.png": gen_spr_arena_boundary(),
        "spr_ground_chunk.png": gen_spr_ground_chunk(),
    }

    for filename, img in gameplay_assets.items():
        save_png(img, GAMEPLAY_DIR / filename)

    # Generate UI icons & panels
    ui_assets = {
        "icon_wpn_kunai.png": make_weapon_icon(
            spr_kunai, (26, 58, 92, 255), (14, 30, 56, 255), (112, 222, 255, 255), (76, 214, 255),
            rotate_deg=45.0, scale=0.68
        ),
        "icon_wpn_kunai_evo.png": make_weapon_icon(
            spr_shuriken, (92, 24, 96, 255), (44, 10, 56, 255), (255, 206, 62, 255), (255, 72, 220),
            rotate_deg=15.0, scale=0.68
        ),
        "icon_wpn_forcefield.png": make_weapon_icon(
            spr_forcefield, (18, 62, 86, 255), (10, 32, 52, 255), (86, 240, 255, 255), (62, 232, 255),
            rotate_deg=0.0, scale=0.68
        ),
        "icon_wpn_forcefield_evo.png": make_weapon_icon(
            spr_pressure, (74, 24, 112, 255), (34, 10, 62, 255), (255, 208, 64, 255), (192, 72, 255),
            rotate_deg=0.0, scale=0.68
        ),
        "icon_wpn_guardian.png": make_weapon_icon(
            spr_guardian, (24, 54, 96, 255), (12, 28, 56, 255), (104, 204, 255, 255), (74, 186, 255),
            rotate_deg=12.0, scale=0.68
        ),
        "icon_wpn_guardian_evo.png": make_weapon_icon(
            spr_defender, (118, 28, 26, 255), (58, 12, 18, 255), (255, 206, 56, 255), (255, 104, 32),
            rotate_deg=10.0, scale=0.68
        ),
        "icon_wpn_lightning.png": make_weapon_icon(
            spr_lightning, (22, 56, 98, 255), (10, 26, 54, 255), (96, 242, 255, 255), (62, 230, 255),
            rotate_deg=-10.0, scale=0.70
        ),
        "icon_wpn_lightning_evo.png": make_weapon_icon(
            spr_supercell, (72, 24, 108, 255), (34, 12, 58, 255), (255, 212, 62, 255), (196, 86, 255),
            rotate_deg=-10.0, scale=0.70
        ),
        "icon_pas_scroll.png": gen_icon_pas_scroll(),
        "icon_pas_energydrink.png": gen_icon_pas_energydrink(),
        "icon_pas_exobracer.png": gen_icon_pas_exobracer(),
        "icon_pas_energycube.png": gen_icon_pas_energycube(),
        "ui_joystick_outer.png": gen_ui_joystick_outer(),
        "ui_joystick_knob.png": gen_ui_joystick_knob(),
        "ui_panel_9slice.png": gen_ui_panel_9slice(),
        "ui_card_normal.png": gen_ui_card_normal(),
        "ui_card_evo.png": gen_ui_card_evo(),
        "ui_bar_bg.png": gen_ui_bar_bg(),
        "ui_bar_fill.png": gen_ui_bar_fill(),
        "ui_slot_frame.png": gen_ui_slot_frame(),
        "ui_star_filled.png": gen_ui_star_filled(),
        "ui_star_empty.png": gen_ui_star_empty(),
        "ui_icon_pause.png": gen_ui_icon_pause(),
        "ui_icon_skull.png": gen_ui_icon_skull(),
    }

    for filename, img in ui_assets.items():
        save_png(img, UI_DIR / filename)

    print(f"Generated {len(gameplay_assets)} gameplay sprites in {GAMEPLAY_DIR}")
    print(f"Generated {len(ui_assets)} UI sprites in {UI_DIR}")


if __name__ == "__main__":
    main()
