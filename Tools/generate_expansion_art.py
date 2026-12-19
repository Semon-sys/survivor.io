#!/usr/bin/env python3
"""
Procedural stylized 2D expansion sprite & UI/Meta icon generator for Survivor.io (Unity 6.7 URP Android).
Generates 62 new crisp RGBA PNGs matching Tools/generate_sprites.py:
  - 28 Gameplay sprites in Assets/_Project/Art/Gameplay/
  - 12 UI weapon/evo/passive icons in Assets/_Project/Art/UI/
  - 22 Meta gacha/currency/pet/survivor/tech icons in Assets/_Project/Art/Meta/

All assets use 2x supersampling with LANCZOS downsampling, bold dark outlines,
vibrant cel shading, and bright specular highlights.
"""

from __future__ import annotations

import math
from pathlib import Path
from typing import List, Sequence, Tuple

from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
GAMEPLAY_DIR = ROOT / "Assets" / "_Project" / "Art" / "Gameplay"
UI_DIR = ROOT / "Assets" / "_Project" / "Art" / "UI"
META_DIR = ROOT / "Assets" / "_Project" / "Art" / "Meta"

OUTLINE_DARK = (15, 18, 30, 255)
OUTLINE_WARM = (30, 12, 18, 255)
WHITE = (255, 255, 255, 255)
S = 2  # 2x supersampling factor


# ---------------------------------------------------------------------------
# Core Rendering & Compositing Helpers (matching Tools/generate_sprites.py)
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
    w, h = img.size
    dilated = Image.new("L", (w, h), 0)
    r = radius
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
    w, h = size
    layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(layer)
    steps = max(24, int(radius / 2))
    cx, cy = center
    for i in range(steps, 0, -1):
        t = i / steps
        r = radius * t
        e = t * t
        col = tuple(int(inner_rgba[c] * (1 - e) + outer_rgba[c] * e) for c in range(4))
        draw.ellipse([cx - r, cy - r, cx + r, cy + r], fill=col)
    return layer


def draw_ring_glow(size: Tuple[int, int], center: Tuple[float, float], inner_r: float, outer_r: float,
                   peak_rgba: Tuple[int, int, int, int], edge_rgba: Tuple[int, int, int, int]) -> Image.Image:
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


def draw_icon_badge(size: int, bg_top, bg_bot, rim_col, glow_col=None,
                    border_extra_rim=None) -> Image.Image:
    """Creates a crisp stylized square-rounded badge backdrop for UI/Meta icons."""
    img = new_canvas(size, size)
    W, H = size * S, size * S
    pad = 8 * S
    rad = 22 * S
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([pad - 3 * S, pad - 3 * S, W - pad + 3 * S, H - pad + 3 * S],
                        radius=rad + 3 * S, fill=OUTLINE_DARK)
    d.rounded_rectangle([pad, pad, W - pad, H - pad], radius=rad, fill=rim_col)
    if border_extra_rim is not None:
        d.rounded_rectangle([pad + 2 * S, pad + 2 * S, W - pad - 2 * S, H - pad - 2 * S],
                            radius=max(4, rad - 2 * S), outline=border_extra_rim, width=2 * S)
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
                              (*glow_col, 115), (*glow_col, 0))
        img = Image.alpha_composite(img, gl)
    shine = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shine)
    sd.rounded_rectangle([in_pad + 4 * S, in_pad + 4 * S, W - in_pad - 4 * S, int(H * 0.46)],
                         radius=max(4, rad - 8 * S), fill=(255, 255, 255, 26))
    img = Image.alpha_composite(img, shine)
    return img


def compose_in_badge(sprite_2x: Image.Image, bg_top, bg_bot, rim_col, glow_col,
                     rotate_deg: float = 0.0, scale: float = 0.72,
                     crop_frac_y: Tuple[float, float] | None = None,
                     y_offset: int = 0) -> Image.Image:
    """Composes a crisp 2x sprite inside a styled 128x128 badge."""
    badge = draw_icon_badge(128, bg_top, bg_bot, rim_col, glow_col)
    W, H = badge.size
    src = sprite_2x.copy()
    bbox = src.getbbox()
    if bbox:
        src = src.crop(bbox)
    if crop_frac_y is not None:
        y0 = int(src.height * crop_frac_y[0])
        y1 = max(y0 + 1, int(src.height * crop_frac_y[1]))
        src = src.crop((0, y0, src.width, y1))
    if rotate_deg != 0.0:
        src = src.rotate(rotate_deg, resample=Image.Resampling.BICUBIC, expand=True)
        bbox2 = src.getbbox()
        if bbox2:
            src = src.crop(bbox2)
    max_dim = int(W * scale)
    ratio = min(max_dim / max(1, src.width), max_dim / max(1, src.height))
    new_w = max(1, int(round(src.width * ratio)))
    new_h = max(1, int(round(src.height * ratio)))
    src = src.resize((new_w, new_h), Image.Resampling.LANCZOS)
    ox = (W - src.width) // 2
    oy = (H - src.height) // 2 + y_offset
    # Clip cleanly inside badge inner area
    in_pad = 13 * S
    clip_mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(clip_mask).rounded_rectangle(
        [in_pad, in_pad, W - in_pad, H - in_pad], radius=17 * S, fill=255)
    fg_layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    fg_layer.alpha_composite(src, (ox, oy))
    fg_layer.putalpha(ImageChops.multiply(fg_layer.split()[3], clip_mask))
    badge = Image.alpha_composite(badge, fg_layer)
    return finish(badge, 128, 128)


def draw_sparkle(draw: ImageDraw.ImageDraw, cx: float, cy: float, r: float, color=WHITE) -> None:
    pts = star_points(cx, cy, r, r * 0.28, points=4, angle_offset=0.0)
    draw.polygon(pts, fill=color)


# ---------------------------------------------------------------------------
# A. GAMEPLAY SPRITES (28)
# ---------------------------------------------------------------------------

# --- A1. Weapons / Projectiles / VFX (8) ---

def gen_spr_proj_soccer_2x() -> Image.Image:
    """Classic white/black pentagon soccer ball."""
    img = new_canvas(128, 128)
    cx, cy = 128, 128
    r = 86

    ball = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(ball)
    # Base shaded white leather sphere
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(212, 224, 238, 255))
    d.ellipse([cx - r + 4, cy - r + 2, cx + r - 10, cy + r - 14], fill=(246, 250, 255, 255))

    # Seam lines radiating from center pentagon
    center_p = regular_polygon(cx, cy, 31, 5, -math.pi / 2)
    outer_patches = []
    for i in range(5):
        vx, vy = center_p[i]
        ang = math.atan2(vy - cy, vx - cx)
        ex, ey = cx + math.cos(ang) * (r + 8), cy + math.sin(ang) * (r + 8)
        d.line([(vx, vy), (ex, ey)], fill=(68, 82, 102, 255), width=5)
        # Outer black pentagon patches near rim
        px, py = cx + math.cos(ang) * (r - 6), cy + math.sin(ang) * (r - 6)
        outer_patches.append(regular_polygon(px, py, 28, 5, ang + math.pi))

    for patch in outer_patches:
        d.polygon(patch, fill=(28, 34, 48, 255))
    # Center black pentagon with crisp highlight
    d.polygon(center_p, fill=(26, 32, 46, 255))
    d.polygon(regular_polygon(cx - 2, cy - 3, 22, 5, -math.pi / 2), fill=(48, 58, 78, 255))

    # Lower crescent shading & upper glossy specular
    shade = Image.new("RGBA", img.size, (0, 0, 0, 0))
    sd = ImageDraw.Draw(shade)
    sd.pieslice([cx - r, cy - r, cx + r, cy + r], 15, 165, fill=(32, 48, 74, 58))
    ball = Image.alpha_composite(ball, shade)
    d2 = ImageDraw.Draw(ball)
    d2.ellipse([cx - 56, cy - 64, cx - 12, cy - 32], fill=(255, 255, 255, 195))
    d2.ellipse([cx - 46, cy - 58, cx - 26, cy - 42], fill=WHITE)

    # Mask strictly to sphere circle
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).ellipse([cx - r, cy - r, cx + r, cy + r], fill=255)
    ball.putalpha(ImageChops.multiply(ball.split()[3], mask))

    img = add_outline(ball, radius=7, color=OUTLINE_DARK)
    return img


def gen_spr_proj_quantumball_evo_2x() -> Image.Image:
    """Glowing neon cyan/magenta quantum energy sphere."""
    img = new_canvas(128, 128)
    W, H = img.size
    cx, cy = 128, 128

    # Outer quantum plasma halo
    halo = draw_radial_glow((W, H), (cx, cy), 116, (255, 58, 220, 200), (42, 232, 255, 0))
    img = Image.alpha_composite(img, halo)

    core = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(core)
    # Deep violet-magenta outer shell
    d.ellipse([cx - 72, cy - 72, cx + 72, cy + 72], fill=(142, 28, 224, 255))
    d.ellipse([cx - 60, cy - 60, cx + 60, cy + 60], fill=(246, 56, 212, 255))
    # Hex/pentagon quantum lattice lines
    poly = regular_polygon(cx, cy, 36, 5, -math.pi / 2)
    d.polygon(poly, outline=(96, 250, 255, 255), width=6)
    for vx, vy in poly:
        ang = math.atan2(vy - cy, vx - cx)
        d.line([(vx, vy), (cx + math.cos(ang) * 68, cy + math.sin(ang) * 68)],
               fill=(96, 250, 255, 255), width=5)

    # Bright cyan-white energy core
    d.ellipse([cx - 28, cy - 28, cx + 28, cy + 28], fill=(82, 248, 255, 255))
    d.ellipse([cx - 15, cy - 15, cx + 15, cy + 15], fill=WHITE)

    core = add_outline(core, radius=6, color=OUTLINE_DARK)
    img = Image.alpha_composite(img, core)

    # Twin tilted glowing orbital rings
    for ang_deg, col in ((-28, (76, 248, 255, 245)), (32, (255, 108, 240, 245))):
        ring = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        rd = ImageDraw.Draw(ring)
        rd.ellipse([cx - 98, cy - 34, cx + 98, cy + 34], outline=col, width=7)
        ring = ring.rotate(ang_deg, resample=Image.Resampling.BICUBIC, center=(cx, cy))
        img = Image.alpha_composite(img, ring)

    d_top = ImageDraw.Draw(img)
    draw_sparkle(d_top, cx - 58, cy - 58, 20, (255, 255, 255, 240))
    draw_sparkle(d_top, cx + 64, cy + 48, 16, (126, 252, 255, 240))
    return img


def gen_spr_proj_brick_2x() -> Image.Image:
    """Chunky isometric red clay brick with recessed mortar frog & bevels."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # Chunky 3D red clay brick angled dynamically
    # Top face
    top_face = [(cx - 78, cy - 12), (cx - 14, cy - 64), (cx + 82, cy - 18), (cx + 18, cy + 34)]
    # Front-left face
    left_face = [(cx - 78, cy - 12), (cx + 18, cy + 34), (cx + 18, cy + 78), (cx - 78, cy + 32)]
    # Front-right face
    right_face = [(cx + 18, cy + 34), (cx + 82, cy - 18), (cx + 82, cy + 26), (cx + 18, cy + 78)]

    d.polygon(left_face, fill=(198, 52, 36, 255))
    d.polygon(right_face, fill=(144, 34, 28, 255))
    d.polygon(top_face, fill=(238, 76, 48, 255))

    # Recessed clay dimples / brick holes on top face
    for t in (0.28, 0.52, 0.76):
        hx = (cx - 56) * (1 - t) + (cx + 52) * t
        hy = (cy - 18) * (1 - t) + (cy - 22) * t + (t - 0.5) * 14
        # Better aligned along brick center axis (-46,-18) -> (50,-16)
    p0 = (cx - 40, cy - 28)
    p1 = (cx + 42, cy - 12)
    for frac in (0.18, 0.50, 0.82):
        hx = p0[0] * (1 - frac) + p1[0] * frac
        hy = p0[1] * (1 - frac) + p1[1] * frac
        d.ellipse([hx - 14, hy - 9, hx + 14, hy + 9], fill=(152, 36, 28, 255))
        d.arc([hx - 13, hy - 8, hx + 13, hy + 8], 180, 360, fill=(102, 22, 18, 255), width=4)

    # Crisp edge highlight lines & clay speckle cracks
    d.line([(cx - 74, cy - 12), (cx - 14, cy - 60), (cx + 78, cy - 18)], fill=(255, 152, 108, 255), width=6)
    d.line([(cx - 76, cy - 12), (cx + 18, cy + 34), (cx + 80, cy - 18)], fill=(255, 190, 148, 220), width=5)
    d.line([(cx + 18, cy + 34), (cx + 18, cy + 74)], fill=(112, 24, 22, 255), width=5)
    # Tiny gritty corner chip
    d.polygon([(cx - 42, cy + 28), (cx - 24, cy + 38), (cx - 34, cy + 48)], fill=(152, 38, 28, 255))

    img = add_outline(img, radius=7, color=OUTLINE_WARM)
    return img


def gen_spr_proj_ironweight_evo_2x() -> Image.Image:
    """Heavy spiked dark-steel 1-ton iron dumbbell weight."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # Heavy steel bar connecting both dumbbell heads
    d.rounded_rectangle([cx - 64, cy - 18, cx + 64, cy + 18], radius=8, fill=(78, 88, 108, 255))
    d.rounded_rectangle([cx - 56, cy - 14, cx + 56, cy - 2], radius=4, fill=(148, 164, 188, 255))

    # Left & right heavy hexagonal/rounded-plate iron heads with fierce steel spikes
    for side in (-1, 1):
        hx = cx + side * 62
        # Outer spikes protruding from each weight head
        for sy in (-44, 0, 44):
            tip_x = hx + side * 46
            base_x = hx + side * 14
            d.polygon([(base_x, cy + sy - 14), (tip_x, cy + sy), (base_x, cy + sy + 14)],
                      fill=(216, 230, 246, 255))
            d.polygon([(base_x, cy + sy), (tip_x, cy + sy), (base_x, cy + sy + 12)],
                      fill=(132, 146, 170, 255))
        # Top and bottom spikes
        for dir_y in (-1, 1):
            d.polygon([(hx - 14, cy + dir_y * 62), (hx, cy + dir_y * 92), (hx + 14, cy + dir_y * 62)],
                      fill=(210, 224, 242, 255))

        # Main chunky dark-iron dumbbell weight plate
        d.rounded_rectangle([hx - 30, cy - 68, hx + 30, cy + 68], radius=16, fill=(40, 46, 62, 255))
        d.rounded_rectangle([hx - 24, cy - 60, hx + 24, cy + 54], radius=12, fill=(64, 74, 96, 255))
        # Crimson-gold danger stripe band
        d.rectangle([hx - 28, cy - 12, hx + 28, cy + 12], fill=(235, 56, 48, 255))
        d.rectangle([hx - 28, cy - 5, hx + 28, cy + 5], fill=(255, 206, 62, 255))
        # Bright metallic rim specular
        d.rounded_rectangle([hx - 20, cy - 54, hx - 6, cy - 18], radius=5, fill=(198, 214, 236, 220))

    # Center glowing golden "1T" badge plate on bar
    d.rounded_rectangle([cx - 24, cy - 26, cx + 24, cy + 26], radius=10, fill=(255, 198, 42, 255))
    d.rounded_rectangle([cx - 18, cy - 20, cx + 18, cy + 20], radius=7, fill=(46, 36, 56, 255))
    # Stylized "1T" strokes
    d.rectangle([cx - 11, cy - 11, cx - 5, cy + 11], fill=(255, 226, 92, 255))
    d.rectangle([cx - 1, cy - 11, cx + 13, cy - 5], fill=(255, 226, 92, 255))
    d.rectangle([cx + 3, cy - 11, cx + 9, cy + 11], fill=(255, 226, 92, 255))

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=5.0, color=(255, 118, 42), strength=0.45)
    return img


def gen_spr_proj_boomerang_2x() -> Image.Image:
    """Wood/gold curved boomerang with tribal gold tip caps."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)

    # Classic sweeping V-curved boomerang polygon
    outer = [
        (46, 188), (66, 134), (104, 86), (154, 52), (208, 42),
        (216, 62), (186, 86), (144, 114), (114, 152), (88, 204), (62, 206)
    ]
    # Better symmetric curved L-boomerang centered nicely
    # Let's build from smooth arc points around (158, 158)
    pts_out = []
    pts_in = []
    cx, cy = 158, 160
    for i in range(17):
        t = i / 16.0
        ang = math.radians(168 + t * 114)  # sweeping top-left arc
        # Slight widening at elbow (t=0.5)
        w_half = 24 - 7 * abs(t - 0.5) * 2
        r_mid = 104
        ro = r_mid + w_half
        ri = r_mid - w_half
        pts_out.append((cx + math.cos(ang) * ro, cy + math.sin(ang) * ro))
        pts_in.append((cx + math.cos(ang) * ri, cy + math.sin(ang) * ri))
    poly = pts_out + list(reversed(pts_in))
    d.polygon(poly, fill=(196, 114, 46, 255))

    # Inner lighter wood bevel stripe
    pts_hi_out = []
    pts_hi_in = []
    for i in range(17):
        t = i / 16.0
        ang = math.radians(172 + t * 106)
        r_mid = 109
        pts_hi_out.append((cx + math.cos(ang) * (r_mid + 10), cy + math.sin(ang) * (r_mid + 10)))
        pts_hi_in.append((cx + math.cos(ang) * (r_mid - 4), cy + math.sin(ang) * (r_mid - 4)))
    d.polygon(pts_hi_out + list(reversed(pts_hi_in)), fill=(238, 158, 72, 255))

    # Golden end tips & crimson tribal bands
    for tip_slice in ((0, 3), (13, 17)):
        s0, s1 = tip_slice
        tip_poly = pts_out[s0:s1] + list(reversed(pts_in[s0:s1]))
        d.polygon(tip_poly, fill=(255, 206, 52, 255))
    for band_idx in (3, 12):
        band_poly = pts_out[band_idx:band_idx + 2] + list(reversed(pts_in[band_idx:band_idx + 2]))
        d.polygon(band_poly, fill=(224, 52, 46, 255))

    # Elbow gold diamond medallion
    mid_ang = math.radians(225)
    ex, ey = cx + math.cos(mid_ang) * 104, cy + math.sin(mid_ang) * 104
    d.polygon(regular_polygon(ex, ey, 16, 4, 0.0), fill=(255, 232, 104, 255))
    d.polygon(regular_polygon(ex, ey, 8, 4, 0.0), fill=WHITE)

    img = add_outline(img, radius=7, color=OUTLINE_WARM)
    return img


def gen_spr_proj_magdart_evo_2x() -> Image.Image:
    """Glowing red/blue polarity twin magnetic dart (Magnetic Rebounder)."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # Twin swept-wing red (top/left) & electric-blue (bottom/right) magnetic boomerang-dart blades
    red_wing = [(cx - 16, cy - 16), (cx - 102, cy - 78), (cx - 24, cy - 82), (cx + 86, cy - 28), (cx + 24, cy + 4)]
    blue_wing = [(cx + 16, cy + 16), (cx + 102, cy + 78), (cx + 24, cy + 82), (cx - 86, cy + 28), (cx - 24, cy - 4)]

    d.polygon(red_wing, fill=(242, 44, 62, 255))
    d.polygon([(cx - 12, cy - 22), (cx - 78, cy - 66), (cx - 20, cy - 68), (cx + 66, cy - 26)],
              fill=(255, 134, 122, 255))

    d.polygon(blue_wing, fill=(32, 132, 255, 255))
    d.polygon([(cx + 12, cy + 22), (cx + 78, cy + 66), (cx + 20, cy + 68), (cx - 66, cy + 26)],
              fill=(108, 224, 255, 255))

    # Metallic silver magnetic tips
    d.polygon([(cx - 102, cy - 78), (cx - 66, cy - 80), (cx - 74, cy - 52)], fill=(230, 240, 252, 255))
    d.polygon([(cx + 102, cy + 78), (cx + 66, cy + 80), (cx + 74, cy + 52)], fill=(230, 240, 252, 255))

    # Center spinning polarity reactor core
    d.ellipse([cx - 34, cy - 34, cx + 34, cy + 34], fill=(32, 38, 56, 255))
    d.pieslice([cx - 26, cy - 26, cx + 26, cy + 26], 180, 360, fill=(255, 68, 78, 255))
    d.pieslice([cx - 26, cy - 26, cx + 26, cy + 26], 0, 180, fill=(52, 212, 255, 255))
    d.ellipse([cx - 12, cy - 12, cx + 12, cy + 12], fill=WHITE)

    # Electric arc sparks bridging poles
    d.arc([cx - 74, cy - 74, cx + 74, cy + 74], 20, 75, fill=(134, 248, 255, 255), width=6)
    d.arc([cx - 74, cy - 74, cx + 74, cy + 74], 200, 255, fill=(255, 186, 124, 255), width=6)

    img = add_outline(img, radius=6, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=7.0, color=(96, 192, 255), strength=0.75)
    return img


def gen_spr_vfx_firepuddle_2x() -> Image.Image:
    """256x256 bright orange/yellow flame puddle ring."""
    W, H = 256 * S, 256 * S
    cx, cy = W * 0.5, H * 0.5

    # Warm translucent ember pool center
    img = draw_radial_glow((W, H), (cx, cy), W * 0.46,
                           (255, 198, 42, 110), (255, 64, 18, 0))
    # Bright fiery outer ring
    ring = draw_ring_glow((W, H), (cx, cy), W * 0.28, W * 0.46,
                          (255, 114, 24, 235), (255, 42, 12, 0))
    img = Image.alpha_composite(img, ring)

    flames = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(flames)
    # 12 stylized flickering flame tongues around the ring
    for i in range(12):
        ang = i * (2 * math.pi / 12)
        r_base = W * 0.34
        r_tip = W * (0.47 if i % 2 == 0 else 0.43)
        p_l = (cx + math.cos(ang - 0.16) * r_base, cy + math.sin(ang - 0.16) * r_base)
        p_r = (cx + math.cos(ang + 0.16) * r_base, cy + math.sin(ang + 0.16) * r_base)
        p_tip = (cx + math.cos(ang + 0.05) * r_tip, cy + math.sin(ang + 0.05) * r_tip)
        p_in = (cx + math.cos(ang) * (r_base - 24), cy + math.sin(ang) * (r_base - 24))
        d.polygon([p_in, p_l, p_tip, p_r], fill=(255, 92, 20, 225))
        # Inner golden flame tongue
        p_tip2 = (cx + math.cos(ang + 0.03) * (r_tip - 24), cy + math.sin(ang + 0.03) * (r_tip - 24))
        p_l2 = (cx + math.cos(ang - 0.09) * (r_base + 4), cy + math.sin(ang - 0.09) * (r_base + 4))
        p_r2 = (cx + math.cos(ang + 0.09) * (r_base + 4), cy + math.sin(ang + 0.09) * (r_base + 4))
        d.polygon([p_l2, p_tip2, p_r2], fill=(255, 226, 68, 240))

    # Hot inner plasma ring & ember sparks
    r_hot = W * 0.34
    d.ellipse([cx - r_hot, cy - r_hot, cx + r_hot, cy + r_hot], outline=(255, 238, 128, 215), width=9)
    for k in range(8):
        a = k * math.pi / 4 + 0.2
        ex, ey = cx + math.cos(a) * W * 0.22, cy + math.sin(a) * W * 0.22
        d.ellipse([ex - 10, ey - 10, ex + 10, ey + 10], fill=(255, 242, 152, 210))

    flames = add_glow(flames, blur_radius=6.0, color=(255, 118, 20), strength=0.7)
    img = Image.alpha_composite(img, flames)
    return img


def gen_spr_vfx_napalm_evo_2x() -> Image.Image:
    """256x256 intense electric blue/cyan fuel-barrel napalm ring."""
    W, H = 256 * S, 256 * S
    cx, cy = W * 0.5, H * 0.5

    img = draw_radial_glow((W, H), (cx, cy), W * 0.47,
                           (72, 236, 255, 120), (16, 72, 235, 0))
    ring_outer = draw_ring_glow((W, H), (cx, cy), W * 0.26, W * 0.48,
                                (36, 158, 255, 245), (14, 52, 210, 0))
    ring_inner = draw_ring_glow((W, H), (cx, cy), W * 0.32, W * 0.42,
                                (168, 252, 255, 245), (42, 208, 255, 0))
    img = Image.alpha_composite(img, ring_outer)
    img = Image.alpha_composite(img, ring_inner)

    flames = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(flames)
    for i in range(14):
        ang = i * (2 * math.pi / 14)
        r_base = W * 0.33
        r_tip = W * (0.48 if i % 2 == 0 else 0.44)
        p_l = (cx + math.cos(ang - 0.14) * r_base, cy + math.sin(ang - 0.14) * r_base)
        p_r = (cx + math.cos(ang + 0.14) * r_base, cy + math.sin(ang + 0.14) * r_base)
        p_tip = (cx + math.cos(ang + 0.06) * r_tip, cy + math.sin(ang + 0.06) * r_tip)
        p_in = (cx + math.cos(ang) * (r_base - 26), cy + math.sin(ang) * (r_base - 26))
        d.polygon([p_in, p_l, p_tip, p_r], fill=(28, 152, 255, 235))
        p_tip2 = (cx + math.cos(ang + 0.03) * (r_tip - 22), cy + math.sin(ang + 0.03) * (r_tip - 22))
        p_l2 = (cx + math.cos(ang - 0.08) * (r_base + 6), cy + math.sin(ang - 0.08) * (r_base + 6))
        p_r2 = (cx + math.cos(ang + 0.08) * (r_base + 6), cy + math.sin(ang + 0.08) * (r_base + 6))
        d.polygon([p_l2, p_tip2, p_r2], fill=(196, 254, 255, 248))

    r_hot = W * 0.35
    d.ellipse([cx - r_hot, cy - r_hot, cx + r_hot, cy + r_hot], outline=(232, 254, 255, 245), width=10)
    for k in range(10):
        a = k * (2 * math.pi / 10)
        ex, ey = cx + math.cos(a) * W * 0.21, cy + math.sin(a) * W * 0.21
        draw_sparkle(d, ex, ey, 16, (216, 254, 255, 235))

    flames = add_glow(flames, blur_radius=7.0, color=(42, 212, 255), strength=0.85)
    img = Image.alpha_composite(img, flames)
    return img


# --- A2. Pickups / Crates / VFX (7) ---

def gen_spr_pickup_luckychest() -> Image.Image:
    """Gleaming golden lucky treasure chest."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 134

    # Ground shadow
    d.ellipse([cx - 80, 198, cx + 80, 228], fill=(24, 14, 8, 110))

    # Rich ruby-gold lower chest box
    d.rounded_rectangle([cx - 78, cy - 16, cx + 78, cy + 72], radius=16, fill=(196, 52, 34, 255))
    d.rounded_rectangle([cx - 74, cy - 12, cx + 74, cy + 52], radius=12, fill=(232, 72, 42, 255))

    # Gleaming domed golden lid
    d.rounded_rectangle([cx - 84, cy - 72, cx + 84, cy - 8], radius=24, fill=(255, 198, 38, 255))
    d.rounded_rectangle([cx - 78, cy - 66, cx + 78, cy - 26], radius=18, fill=(255, 234, 102, 255))
    # Lid top glossy highlight
    d.rounded_rectangle([cx - 60, cy - 60, cx + 38, cy - 44], radius=8, fill=(255, 252, 206, 255))

    # Twin vertical gleaming gold straps
    for sx in (cx - 50, cx + 50):
        d.rounded_rectangle([sx - 12, cy - 72, sx + 12, cy + 72], radius=5, fill=(255, 204, 48, 255))
        d.rectangle([sx - 6, cy - 66, sx + 2, cy + 66], fill=(255, 244, 152, 255))

    # Horizontal seam trim
    d.rounded_rectangle([cx - 84, cy - 22, cx + 84, cy - 4], radius=6, fill=(242, 168, 26, 255))

    # Ornate center star-gem clasp
    d.rounded_rectangle([cx - 24, cy - 30, cx + 24, cy + 20], radius=10, fill=(255, 224, 72, 255))
    d.polygon(star_points(cx, cy - 5, 17, 7, points=5), fill=(96, 246, 255, 255))
    d.ellipse([cx - 5, cy - 10, cx + 5, cy], fill=WHITE)

    # Floating lucky sparkles
    draw_sparkle(d, cx - 68, cy - 78, 22, WHITE)
    draw_sparkle(d, cx + 74, cy - 58, 16, (255, 246, 152, 255))

    img = add_outline(img, radius=7, color=OUTLINE_WARM)
    img = add_glow(img, blur_radius=8.0, color=(255, 206, 48), strength=0.75)
    return finish(img, 128, 128)


def gen_spr_pickup_overdrive() -> Image.Image:
    """Glowing gold/crimson frenzy overdrive pill."""
    img = new_canvas(128, 128)
    pill = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(pill)
    cx, cy = 128, 128

    # Vertical capsule drawn upright then rotated 38 deg
    # Top crimson half
    d.rounded_rectangle([cx - 44, cy - 92, cx + 44, cy + 16], radius=44, fill=(238, 36, 52, 255))
    d.rounded_rectangle([cx - 38, cy - 86, cx + 28, cy + 6], radius=36, fill=(255, 76, 86, 255))
    # Bottom golden half
    d.rounded_rectangle([cx - 44, cy - 16, cx + 44, cy + 92], radius=44, fill=(246, 166, 22, 255))
    d.rounded_rectangle([cx - 38, cy - 6, cx + 28, cy + 84], radius=36, fill=(255, 218, 68, 255))
    # Center metallic energy ring divider
    d.rectangle([cx - 45, cy - 8, cx + 45, cy + 8], fill=(255, 246, 186, 255))
    d.rectangle([cx - 45, cy - 3, cx + 45, cy + 3], fill=WHITE)
    # Lightning frenzy bolt across center
    bolt = [(cx + 8, cy - 42), (cx - 18, cy + 4), (cx - 2, cy + 4), (cx - 10, cy + 44),
            (cx + 20, cy - 4), (cx + 4, cy - 4)]
    d.polygon(bolt, fill=WHITE)
    # Glossy curved capsule highlight
    d.rounded_rectangle([cx - 30, cy - 70, cx - 16, cy + 54], radius=7, fill=(255, 255, 255, 145))

    pill = pill.rotate(-35, resample=Image.Resampling.BICUBIC, center=(cx, cy))
    pill = add_outline(pill, radius=7, color=OUTLINE_WARM)
    pill = add_glow(pill, blur_radius=8.0, color=(255, 92, 42), strength=0.75)
    return finish(pill, 128, 128)


def gen_spr_pickup_shield() -> Image.Image:
    """Electric cyan aegis shield emblem."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # Outer bold heater shield silhouette
    outer = [
        (cx, cy - 92), (cx + 76, cy - 64), (cx + 70, cy + 16),
        (cx + 42, cy + 68), (cx, cy + 96), (cx - 42, cy + 68),
        (cx - 70, cy + 16), (cx - 76, cy - 64)
    ]
    d.polygon(outer, fill=(186, 246, 255, 255))

    # Inner deep cyan-blue shield body
    inner = [
        (cx, cy - 76), (cx + 60, cy - 52), (cx + 56, cy + 12),
        (cx + 32, cy + 54), (cx, cy + 78), (cx - 32, cy + 54),
        (cx - 56, cy + 12), (cx - 60, cy - 52)
    ]
    d.polygon(inner, fill=(18, 138, 224, 255))
    # Left half brighter bevel
    left_half = [
        (cx, cy - 76), (cx, cy + 78), (cx - 32, cy + 54),
        (cx - 56, cy + 12), (cx - 60, cy - 52)
    ]
    d.polygon(left_half, fill=(46, 210, 255, 255))

    # Glowing white-cyan hex aegis core emblem
    d.polygon(regular_polygon(cx, cy - 4, 34, 6, -math.pi / 2), fill=(162, 252, 255, 255))
    d.polygon(regular_polygon(cx, cy - 4, 20, 6, -math.pi / 2), fill=WHITE)

    # Top specular shine
    d.polygon([(cx - 44, cy - 48), (cx - 6, cy - 64), (cx - 10, cy - 44), (cx - 40, cy - 32)],
              fill=(255, 255, 255, 190))

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=8.0, color=(56, 228, 255), strength=0.75)
    return finish(img, 128, 128)


def gen_spr_pickup_goldpouch() -> Image.Image:
    """Plump gold coin sack tied with crimson ribbon and golden coin emblem."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 136

    # Shadow
    d.ellipse([cx - 68, 204, cx + 68, 232], fill=(24, 16, 10, 110))

    # Ruffled top cloth neck
    d.polygon([(cx - 38, cy - 92), (cx - 10, cy - 78), (cx + 4, cy - 96),
               (cx + 22, cy - 78), (cx + 42, cy - 88), (cx + 28, cy - 46), (cx - 28, cy - 46)],
              fill=(228, 174, 92, 255))

    # Plump tan/golden canvas pouch belly
    d.ellipse([cx - 76, cy - 42, cx + 76, cy + 84], fill=(198, 136, 56, 255))
    d.ellipse([cx - 68, cy - 38, cx + 62, cy + 72], fill=(238, 184, 88, 255))
    # Specular highlight on upper-left belly
    d.ellipse([cx - 50, cy - 22, cx - 8, cy + 12], fill=(255, 224, 148, 200))

    # Crimson tie rope + trailing knot tails
    d.rounded_rectangle([cx - 34, cy - 54, cx + 34, cy - 34], radius=9, fill=(224, 42, 54, 255))
    d.polygon([(cx + 22, cy - 44), (cx + 58, cy - 60), (cx + 52, cy - 40)], fill=(238, 56, 66, 255))
    d.polygon([(cx + 22, cy - 38), (cx + 54, cy - 22), (cx + 42, cy - 12)], fill=(194, 32, 44, 255))

    # Shiny embossed gold coin emblem on front of sack
    d.ellipse([cx - 34, cy - 10, cx + 34, cy + 58], fill=(246, 176, 24, 255))
    d.ellipse([cx - 26, cy - 2, cx + 26, cy + 50], fill=(255, 224, 68, 255))
    d.polygon(star_points(cx, cy + 24, 16, 7, points=4, angle_offset=0), fill=WHITE)

    # Extra spilled gold coins peeking at base
    for ox, oy in ((cx + 58, cy + 62), (cx - 56, cy + 66)):
        d.ellipse([ox - 20, oy - 14, ox + 20, oy + 14], fill=(255, 206, 46, 255))
        d.ellipse([ox - 13, oy - 9, ox + 13, oy + 5], fill=(255, 242, 138, 255))

    img = add_outline(img, radius=7, color=OUTLINE_WARM)
    img = add_glow(img, blur_radius=6.0, color=(255, 212, 56), strength=0.55)
    return finish(img, 128, 128)


def gen_spr_supply_crate() -> Image.Image:
    """Breakable wooden/metal supply crate with yellow hazard stripe."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # Ground shadow
    d.rounded_rectangle([34, 214, 222, 236], radius=10, fill=(14, 12, 18, 115))

    # Wooden crate body
    d.rounded_rectangle([38, 38, 218, 218], radius=16, fill=(154, 94, 42, 255))
    # Horizontal wooden planks
    for py in (68, 108, 148, 188):
        d.line([(46, py), (210, py)], fill=(104, 58, 24, 255), width=5)
    # Upper plank highlight
    d.rectangle([48, 48, 208, 118], fill=(184, 116, 52, 120))

    # Diagonal wooden cross brace
    d.polygon([(52, 188), (188, 52), (206, 70), (70, 206)], fill=(176, 108, 48, 255))
    d.polygon([(52, 70), (70, 52), (206, 188), (188, 206)], fill=(166, 98, 44, 255))

    # Center bold yellow/black hazard stripe band across middle
    band_top, band_bot = 104, 152
    d.rectangle([40, band_top, 216, band_bot], fill=(255, 208, 38, 255))
    for sx in range(20, 230, 36):
        pts = [(sx, band_bot), (sx + 16, band_bot), (sx + 34, band_top), (sx + 18, band_top)]
        # Clip manually inside x=[42..214]
        clipped = [(max(42, min(214, x)), y) for x, y in pts]
        d.polygon(clipped, fill=(32, 34, 46, 255))
    d.rectangle([40, band_top - 4, 216, band_top + 2], fill=(42, 46, 62, 255))
    d.rectangle([40, band_bot - 2, 216, band_bot + 4], fill=(42, 46, 62, 255))

    # Reinforced steel border frame & corner brackets
    d.rounded_rectangle([38, 38, 218, 218], radius=16, outline=(112, 126, 148, 255), width=14)
    for bx, by in ((42, 42), (182, 42), (42, 182), (182, 182)):
        d.rounded_rectangle([bx, by, bx + 32, by + 32], radius=6, fill=(164, 180, 204, 255))
        d.ellipse([bx + 11, by + 11, bx + 21, by + 21], fill=(72, 84, 104, 255))

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    return finish(img, 128, 128)


def gen_spr_vfx_spark() -> Image.Image:
    """64x64 bright soft star/spark particle for pooled bursts (tintable white)."""
    W, H = 64 * S, 64 * S
    cx, cy = W * 0.5, H * 0.5
    img = draw_radial_glow((W, H), (cx, cy), W * 0.44,
                           (255, 255, 255, 240), (255, 255, 255, 0))
    d = ImageDraw.Draw(img)
    d.polygon(star_points(cx, cy, W * 0.44, W * 0.11, points=4, angle_offset=0.0), fill=(255, 255, 255, 255))
    d.polygon(star_points(cx, cy, W * 0.28, W * 0.08, points=4, angle_offset=math.pi / 4), fill=(255, 255, 255, 205))
    d.ellipse([cx - 12, cy - 12, cx + 12, cy + 12], fill=WHITE)
    return finish(img, 64, 64)


def gen_spr_vfx_shield_bubble() -> Image.Image:
    """256x256 translucent cyan hex energy barrier ring."""
    W, H = 256 * S, 256 * S
    cx, cy = W * 0.5, H * 0.5

    # Soft translucent sphere interior
    img = draw_radial_glow((W, H), (cx, cy), W * 0.45,
                           (48, 224, 255, 18), (64, 238, 255, 92))
    mask = Image.new("L", (W, H), 0)
    r_max = W * 0.455
    ImageDraw.Draw(mask).ellipse([cx - r_max, cy - r_max, cx + r_max, cy + r_max], fill=255)
    img.putalpha(ImageChops.multiply(img.split()[3], mask))

    # Subtle hexagonal honeycomb grid clipped inside bubble
    hex_layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    hd = ImageDraw.Draw(hex_layer)
    hr = 34
    dx = hr * 1.5
    dy = hr * math.sqrt(3)
    for row in range(-5, 6):
        for col in range(-5, 6):
            hx = cx + col * dx
            hy = cy + row * dy + (dy * 0.5 if col % 2 != 0 else 0)
            dist = math.hypot(hx - cx, hy - cy)
            if dist < r_max + hr:
                # Stronger hex lines near perimeter for 3D bubble feel
                edge_boost = max(0.25, min(1.0, (dist / r_max) ** 1.3))
                a = int(135 * edge_boost)
                pts = regular_polygon(hx, hy, hr - 2, 6, 0.0)
                hd.polygon(pts, outline=(126, 248, 255, a), width=3)
    hex_layer.putalpha(ImageChops.multiply(hex_layer.split()[3], mask))
    img = Image.alpha_composite(img, hex_layer)

    # Crisp glowing cyan energy rim
    ring = draw_ring_glow((W, H), (cx, cy), W * 0.39, W * 0.485,
                          (122, 248, 255, 240), (36, 186, 255, 0))
    img = Image.alpha_composite(img, ring)

    d = ImageDraw.Draw(img)
    r_rim = W * 0.44
    d.ellipse([cx - r_rim, cy - r_rim, cx + r_rim, cy + r_rim],
              outline=(226, 254, 255, 245), width=7)
    # Curved glass specular highlight arc top-left
    d.arc([cx - r_rim + 22, cy - r_rim + 22, cx + r_rim - 22, cy + r_rim - 22],
          205, 275, fill=(255, 255, 255, 200), width=12)

    return finish(img, 256, 256)


# --- A3. Survivors (World + Innate VFX) (5) ---

def gen_spr_hero_common_2x() -> Image.Image:
    """2x replica of Common Survivor hero (cyan/teal jacket, crimson headband) for Meta portrait."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    d.polygon([(cx - 42, 72), (cx - 88, 60), (cx - 78, 80), (cx - 42, 84)], fill=(255, 72, 86, 255))
    d.polygon([(cx - 44, 82), (cx - 78, 94), (cx - 66, 108), (cx - 38, 92)], fill=(215, 42, 62, 255))
    d.rounded_rectangle([cx - 48, 122, cx + 48, 202], radius=24, fill=(18, 168, 196, 255))
    d.polygon([(cx - 30, 128), (cx + 30, 128), (cx + 22, 178), (cx - 22, 178)], fill=(45, 228, 248, 255))
    d.rectangle([cx - 4, 126, cx + 4, 198], fill=(22, 46, 66, 255))
    d.polygon([(cx, 138), (cx + 12, 152), (cx, 166), (cx - 12, 152)], fill=(255, 232, 92, 255))
    d.ellipse([cx - 66, 124, cx - 32, 168], fill=(24, 195, 220, 255))
    d.ellipse([cx + 32, 124, cx + 66, 168], fill=(24, 195, 220, 255))
    d.ellipse([cx - 48, 36, cx + 48, 132], fill=(255, 214, 176, 255))
    d.pieslice([cx - 46, 40, cx + 46, 130], 20, 160, fill=(235, 182, 142, 255))
    d.ellipse([cx - 44, 42, cx + 44, 122], fill=(255, 214, 176, 255))
    hair_pts = [
        (cx - 50, 72), (cx - 54, 46), (cx - 32, 24), (cx - 14, 34),
        (cx, 16), (cx + 18, 30), (cx + 40, 22), (cx + 54, 48), (cx + 50, 72)
    ]
    d.polygon(hair_pts, fill=(32, 42, 68, 255))
    d.polygon([(cx - 26, 36), (cx, 26), (cx + 22, 38), (cx, 44)], fill=(78, 108, 158, 255))
    d.rounded_rectangle([cx - 50, 62, cx + 50, 84], radius=8, fill=(245, 58, 76, 255))
    d.rounded_rectangle([cx - 18, 60, cx + 18, 86], radius=6, fill=(210, 232, 248, 255))
    d.rectangle([cx - 12, 66, cx + 12, 72], fill=WHITE)
    for ex in (cx - 20, cx + 20):
        d.ellipse([ex - 10, 90, ex + 10, 112], fill=(24, 32, 48, 255))
        d.ellipse([ex - 5, 93, ex + 4, 103], fill=(92, 244, 255, 255))
        d.ellipse([ex - 4, 92, ex + 1, 97], fill=WHITE)
    return add_outline(img, radius=7, color=OUTLINE_DARK)


def gen_spr_hero_tsukuyomi_2x() -> Image.Image:
    """Violet/crimson moonblade kunoichi ninja hero."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    # Ground shadow
    d.ellipse([cx - 56, 208, cx + 56, 238], fill=(16, 8, 26, 115))

    # Flowing crimson shinobi scarf tail + diagonal katana scabbard behind back
    d.polygon([(cx - 32, 116), (cx - 94, 98), (cx - 82, 130), (cx - 32, 134)], fill=(238, 42, 78, 255))
    d.polygon([(cx + 38, 86), (cx + 96, 34), (cx + 104, 46), (cx + 46, 98)], fill=(72, 44, 118, 255))
    d.ellipse([cx + 88, 30, cx + 108, 50], fill=(255, 212, 72, 255))  # hilt guard

    # Ninja boots
    d.rounded_rectangle([cx - 36, 194, cx - 8, 226], radius=9, fill=(44, 28, 72, 255))
    d.rounded_rectangle([cx + 8, 194, cx + 36, 226], radius=9, fill=(44, 28, 72, 255))
    d.rectangle([cx - 34, 204, cx - 10, 212], fill=(238, 48, 84, 255))
    d.rectangle([cx + 10, 204, cx + 34, 212], fill=(238, 48, 84, 255))

    # Sleek violet kunoichi armor tunic + crimson sash
    d.rounded_rectangle([cx - 44, 124, cx + 44, 202], radius=22, fill=(92, 42, 164, 255))
    d.polygon([(cx - 28, 128), (cx + 28, 128), (cx, 174)], fill=(154, 86, 238, 255))
    d.rectangle([cx - 44, 174, cx + 44, 190], fill=(238, 46, 82, 255))
    # Crescent moon chest emblem
    d.pieslice([cx - 12, 140, cx + 12, 164], 40, 320, fill=(255, 232, 118, 255))
    # Crimson scarf wrap at neck
    d.rounded_rectangle([cx - 40, 118, cx + 40, 138], radius=10, fill=(232, 42, 76, 255))

    # Shoulder pads & gloved arms
    d.ellipse([cx - 62, 126, cx - 32, 166], fill=(122, 58, 204, 255))
    d.ellipse([cx + 32, 126, cx + 62, 166], fill=(122, 58, 204, 255))
    d.rounded_rectangle([cx - 58, 158, cx - 34, 186], radius=9, fill=(56, 32, 92, 255))
    d.rounded_rectangle([cx + 34, 158, cx + 58, 186], radius=9, fill=(56, 32, 92, 255))

    # High flowing violet ponytail behind head
    d.polygon([(cx + 28, 44), (cx + 82, 26), (cx + 96, 62), (cx + 68, 92), (cx + 38, 72)],
              fill=(114, 52, 196, 255))

    # Head with ninja face mask
    d.ellipse([cx - 46, 36, cx + 46, 128], fill=(255, 218, 188, 255))
    # Violet kunoichi mouth mask over lower face
    d.pieslice([cx - 46, 40, cx + 46, 128], 10, 170, fill=(68, 34, 124, 255))
    # Sleek violet hair bangs
    hair = [(cx - 50, 74), (cx - 48, 40), (cx - 20, 22), (cx + 18, 22), (cx + 48, 42),
            (cx + 50, 74), (cx + 26, 62), (cx, 74), (cx - 26, 62)]
    d.polygon(hair, fill=(76, 32, 146, 255))
    d.polygon([(cx - 24, 34), (cx + 6, 28), (cx + 24, 40), (cx, 44)], fill=(184, 118, 255, 255))

    # Golden crescent moon hairpin / headband crest
    d.rounded_rectangle([cx - 48, 58, cx + 48, 72], radius=6, fill=(228, 42, 78, 255))
    d.ellipse([cx - 14, 48, cx + 14, 76], fill=(255, 226, 86, 255))
    d.ellipse([cx - 7, 46, cx + 13, 66], fill=(76, 32, 146, 255))

    # Sharp glowing crimson-violet eyes
    for ex in (cx - 19, cx + 19):
        d.ellipse([ex - 10, 82, ex + 10, 102], fill=(24, 16, 42, 255))
        d.ellipse([ex - 6, 85, ex + 5, 96], fill=(255, 86, 152, 255))
        d.ellipse([ex - 4, 85, ex + 1, 90], fill=WHITE)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=5.0, color=(184, 72, 255), strength=0.4)
    return img


def gen_spr_hero_king_2x() -> Image.Image:
    """Gold/black elite combat operative with shades & tactical beret."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    # Shadow
    d.ellipse([cx - 58, 208, cx + 58, 238], fill=(14, 12, 16, 115))

    # Heavy tactical combat boots
    d.rounded_rectangle([cx - 38, 194, cx - 8, 226], radius=9, fill=(32, 34, 44, 255))
    d.rounded_rectangle([cx + 8, 194, cx + 38, 226], radius=9, fill=(32, 34, 44, 255))
    d.rectangle([cx - 36, 212, cx - 10, 222], fill=(255, 198, 46, 255))
    d.rectangle([cx + 10, 212, cx + 36, 222], fill=(255, 198, 46, 255))

    # Black & gold elite tactical vest torso
    d.rounded_rectangle([cx - 48, 122, cx + 48, 202], radius=22, fill=(34, 38, 50, 255))
    # Gold chevron vest plating + glowing gold dogtag
    d.polygon([(cx - 34, 126), (cx + 34, 126), (cx + 26, 178), (cx - 26, 178)], fill=(54, 60, 78, 255))
    d.polygon([(cx - 26, 132), (cx, 156), (cx + 26, 132), (cx + 26, 146), (cx, 170), (cx - 26, 146)],
              fill=(255, 198, 42, 255))
    d.rectangle([cx - 46, 178, cx + 46, 192], fill=(24, 26, 34, 255))
    d.rounded_rectangle([cx - 14, 175, cx + 14, 195], radius=5, fill=(255, 214, 64, 255))

    # Gold-trimmed armored shoulders & gauntlets
    d.ellipse([cx - 66, 124, cx - 32, 168], fill=(42, 46, 60, 255))
    d.ellipse([cx + 32, 124, cx + 66, 168], fill=(42, 46, 60, 255))
    d.arc([cx - 64, 126, cx - 34, 164], 180, 340, fill=(255, 206, 56, 255), width=7)
    d.arc([cx + 34, 126, cx + 64, 164], 200, 360, fill=(255, 206, 56, 255), width=7)
    d.rounded_rectangle([cx - 62, 158, cx - 36, 186], radius=9, fill=(244, 196, 154, 255))
    d.rounded_rectangle([cx + 36, 158, cx + 62, 186], radius=9, fill=(244, 196, 154, 255))

    # Head
    d.ellipse([cx - 46, 40, cx + 46, 130], fill=(252, 206, 168, 255))
    d.pieslice([cx - 44, 44, cx + 44, 128], 20, 160, fill=(228, 174, 134, 255))
    d.ellipse([cx - 42, 44, cx + 42, 120], fill=(252, 206, 168, 255))
    # Blonde spiky hair peeking under beret
    d.polygon([(cx - 46, 68), (cx - 42, 46), (cx + 42, 46), (cx + 46, 68), (cx + 22, 62), (cx - 22, 62)],
              fill=(242, 196, 64, 255))

    # Tilted Elite Black/Gold Tactical Beret with golden crown badge
    d.ellipse([cx - 56, 22, cx + 58, 70], fill=(32, 36, 48, 255))
    d.ellipse([cx - 46, 26, cx + 46, 56], fill=(56, 62, 82, 255))
    d.rounded_rectangle([cx - 48, 54, cx + 48, 68], radius=6, fill=(255, 198, 42, 255))
    # Mini gold crown emblem on beret
    d.polygon([(cx - 14, 52), (cx - 14, 38), (cx - 6, 44), (cx, 34), (cx + 6, 44), (cx + 14, 38), (cx + 14, 52)],
              fill=(255, 224, 78, 255))

    # Cool golden-reflective tactical sunglasses / shades
    d.rounded_rectangle([cx - 42, 76, cx - 4, 102], radius=8, fill=(24, 26, 36, 255))
    d.rounded_rectangle([cx + 4, 76, cx + 42, 102], radius=8, fill=(24, 26, 36, 255))
    d.rectangle([cx - 8, 82, cx + 8, 90], fill=(255, 206, 56, 255))
    # Sleek golden lens sheen
    d.polygon([(cx - 36, 80), (cx - 12, 80), (cx - 24, 98), (cx - 38, 98)], fill=(255, 212, 64, 255))
    d.polygon([(cx + 10, 80), (cx + 34, 80), (cx + 22, 98), (cx + 8, 98)], fill=(255, 212, 64, 255))
    d.line([(cx - 32, 82), (cx - 22, 94)], fill=WHITE, width=4)
    d.line([(cx + 14, 82), (cx + 24, 94)], fill=WHITE, width=4)

    # Confident smirk
    d.arc([cx - 14, 102, cx + 18, 118], 15, 155, fill=(142, 76, 52, 255), width=4)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=5.0, color=(255, 198, 46), strength=0.45)
    return img


def gen_spr_hero_yang_s_2x() -> Image.Image:
    """S-Grade black/white/gold Master Yang martial arts panda hero."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    # Shadow
    d.ellipse([cx - 64, 208, cx + 64, 240], fill=(20, 14, 12, 120))

    # Radiant S-Grade golden ki halo ring behind Master Yang
    d.ellipse([cx - 72, 34, cx + 72, 178], outline=(255, 212, 62, 220), width=8)

    # Martial arts boots
    d.rounded_rectangle([cx - 40, 194, cx - 8, 226], radius=10, fill=(32, 34, 44, 255))
    d.rounded_rectangle([cx + 8, 194, cx + 40, 226], radius=10, fill=(32, 34, 44, 255))
    d.rectangle([cx - 38, 196, cx - 10, 206], fill=(255, 206, 52, 255))
    d.rectangle([cx + 10, 196, cx + 38, 206], fill=(255, 206, 52, 255))

    # Imperial Black/White/Gold Kung-Fu Gi Torso
    d.rounded_rectangle([cx - 52, 120, cx + 52, 202], radius=26, fill=(246, 248, 252, 255))
    # Dark martial vest lapels crossing in V
    d.polygon([(cx - 50, 124), (cx - 8, 124), (cx + 14, 180), (cx - 50, 180)], fill=(30, 34, 48, 255))
    d.polygon([(cx + 50, 124), (cx + 8, 124), (cx - 14, 180), (cx + 50, 180)], fill=(38, 42, 58, 255))
    # Gold lapel trim & yin-yang medallion belt
    d.line([(cx - 24, 126), (cx + 12, 178)], fill=(255, 204, 46, 255), width=7)
    d.line([(cx + 24, 126), (cx - 12, 178)], fill=(255, 204, 46, 255), width=7)
    d.rectangle([cx - 50, 176, cx + 50, 192], fill=(224, 46, 46, 255))
    d.ellipse([cx - 14, 170, cx + 14, 198], fill=(255, 212, 54, 255))
    d.pieslice([cx - 9, 175, cx + 9, 193], 90, 270, fill=(24, 28, 40, 255))
    d.pieslice([cx - 9, 175, cx + 9, 193], 270, 90, fill=WHITE)

    # Sturdy black panda arms & golden wrist wraps
    d.ellipse([cx - 70, 126, cx - 34, 174], fill=(28, 32, 44, 255))
    d.ellipse([cx + 34, 126, cx + 70, 174], fill=(28, 32, 44, 255))
    d.rounded_rectangle([cx - 66, 162, cx - 36, 186], radius=8, fill=(255, 204, 48, 255))
    d.rounded_rectangle([cx + 36, 162, cx + 66, 186], radius=8, fill=(255, 204, 48, 255))

    # Round black panda ears
    d.ellipse([cx - 58, 24, cx - 22, 60], fill=(26, 30, 42, 255))
    d.ellipse([cx + 22, 24, cx + 58, 60], fill=(26, 30, 42, 255))
    d.ellipse([cx - 48, 34, cx - 30, 50], fill=(64, 72, 92, 255))
    d.ellipse([cx + 30, 34, cx + 48, 50], fill=(64, 72, 92, 255))

    # Iconic bright white panda head
    d.ellipse([cx - 52, 34, cx + 52, 132], fill=(246, 250, 255, 255))
    d.pieslice([cx - 50, 38, cx + 50, 130], 20, 160, fill=(214, 224, 238, 255))
    d.ellipse([cx - 48, 38, cx + 48, 122], fill=(250, 252, 255, 255))

    # Golden martial arts headband across brow
    d.rounded_rectangle([cx - 50, 52, cx + 50, 68], radius=7, fill=(255, 198, 42, 255))
    d.polygon([(cx, 46), (cx + 12, 60), (cx, 74), (cx - 12, 60)], fill=(255, 76, 48, 255))

    # Classic panda black eye patches + fierce glowing golden eyes
    d.ellipse([cx - 38, 72, cx - 8, 108], fill=(26, 30, 42, 255))
    d.ellipse([cx + 8, 72, cx + 38, 108], fill=(26, 30, 42, 255))
    for ex in (cx - 22, cx + 22):
        d.ellipse([ex - 8, 82, ex + 8, 98], fill=(255, 206, 52, 255))
        d.ellipse([ex - 4, 84, ex + 2, 90], fill=WHITE)

    # Cute panda nose & resolute expression
    d.ellipse([cx - 10, 100, cx + 10, 112], fill=(32, 36, 48, 255))
    d.arc([cx - 14, 108, cx + 14, 122], 20, 160, fill=(32, 36, 48, 255), width=4)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=7.0, color=(255, 206, 56), strength=0.65)
    return img


def gen_spr_vfx_moonshade() -> Image.Image:
    """256x128 glowing violet crescent sword wave pointing +X."""
    img = new_canvas(256, 128)
    W, H = img.size  # 512 x 256
    d = ImageDraw.Draw(img)
    cy = H * 0.5

    # Sweeping crescent moonblade wave facing +X (leading edge near x=460, tips trailing left)
    outer_pts = []
    inner_pts = []
    for i in range(25):
        t = (i / 24.0) * 2.0 - 1.0  # -1..1
        ang = t * (math.pi * 0.48)
        ox = 230 + math.cos(ang) * 235
        oy = cy + math.sin(ang) * 116
        ix = 165 + math.cos(ang) * 185
        iy = cy + math.sin(ang) * 112
        outer_pts.append((ox, oy))
        inner_pts.append((ix, iy))

    crescent = outer_pts + list(reversed(inner_pts))
    d.polygon(crescent, fill=(164, 48, 255, 240))

    # Bright magenta-lavender mid energy band
    mid_in = []
    for i in range(25):
        t = (i / 24.0) * 2.0 - 1.0
        ang = t * (math.pi * 0.45)
        mx = 205 + math.cos(ang) * 208
        my = cy + math.sin(ang) * 108
        mid_in.append((mx, my))
    d.polygon(outer_pts[1:-1] + list(reversed(mid_in[1:-1])), fill=(226, 126, 255, 250))

    # Blinding white-violet leading blade edge
    d.line(outer_pts[2:-2], fill=WHITE, width=10)

    # Trailing speed slash streaks behind crescent
    for sy, x0, x1 in ((cy - 54, 64, 240), (cy, 36, 290), (cy + 54, 64, 240)):
        d.line([(x0, sy), (x1, sy)], fill=(214, 126, 255, 190), width=7)
        d.line([(x0 + 40, sy), (x1 - 10, sy)], fill=(255, 232, 255, 220), width=3)

    img = add_glow(img, blur_radius=9.0, color=(184, 56, 255), strength=0.9)
    return finish(img, 256, 128)


def gen_spr_vfx_taichi_orb() -> Image.Image:
    """128x128 glowing yin-yang sunfire/frost ki orb."""
    img = new_canvas(128, 128)
    W, H = img.size
    cx, cy = 128, 128
    r = 78

    # Dual aura glow (warm sunfire left/top, cool frost right/bottom)
    g1 = draw_radial_glow((W, H), (cx - 18, cy - 18), 112, (255, 148, 36, 185), (255, 86, 24, 0))
    g2 = draw_radial_glow((W, H), (cx + 18, cy + 18), 112, (64, 228, 255, 185), (28, 132, 255, 0))
    img = Image.alpha_composite(img, g1)
    img = Image.alpha_composite(img, g2)

    orb = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(orb)
    # Sunfire half (gold-orange) & Frost half (electric cyan-blue)
    d.pieslice([cx - r, cy - r, cx + r, cy + r], 90, 270, fill=(255, 146, 32, 255))
    d.pieslice([cx - r, cy - r, cx + r, cy + r], 270, 90, fill=(46, 206, 255, 255))
    # Yin-Yang interlocking semicircles
    r_half = r // 2
    d.ellipse([cx - r_half, cy - r, cx + r_half, cy], fill=(255, 146, 32, 255))
    d.ellipse([cx - r_half, cy, cx + r_half, cy + r], fill=(46, 206, 255, 255))
    # Bright inner highlights
    d.ellipse([cx - r_half + 10, cy - r + 10, cx + r_half - 10, cy - 10], fill=(255, 228, 92, 255))
    d.ellipse([cx - r_half + 10, cy + 10, cx + r_half - 10, cy + r - 10], fill=(154, 248, 255, 255))
    # Contrasting Yin-Yang dots
    d.ellipse([cx - 14, cy - r_half - 14, cx + 14, cy - r_half + 14], fill=(42, 198, 255, 255))
    d.ellipse([cx - 7, cy - r_half - 7, cx + 7, cy - r_half + 7], fill=WHITE)
    d.ellipse([cx - 14, cy + r_half - 14, cx + 14, cy + r_half + 14], fill=(255, 138, 28, 255))
    d.ellipse([cx - 7, cy + r_half - 7, cx + 7, cy + r_half + 7], fill=WHITE)
    # Golden rim
    d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=(255, 242, 178, 255), width=7)

    orb = add_outline(orb, radius=6, color=OUTLINE_DARK)
    img = Image.alpha_composite(img, orb)
    return finish(img, 128, 128)


# --- A4. Pets (World + Projectiles) (8) ---

def gen_spr_pet_croaky_2x() -> Image.Image:
    """Cute bright toxic-green frog companion."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    # Shadow
    d.ellipse([cx - 66, 198, cx + 66, 232], fill=(10, 20, 12, 110))

    # Frog webbed feet
    d.ellipse([cx - 68, 174, cx - 22, 214], fill=(56, 178, 52, 255))
    d.ellipse([cx + 22, 174, cx + 68, 214], fill=(56, 178, 52, 255))

    # Plump bright toxic-green body + creamy yellow belly
    d.ellipse([cx - 72, 82, cx + 72, 208], fill=(78, 224, 62, 255))
    d.ellipse([cx - 48, 124, cx + 48, 200], fill=(214, 252, 138, 255))
    # Cute green spots on cheeks/sides
    d.ellipse([cx - 62, 132, cx - 44, 152], fill=(42, 168, 44, 255))
    d.ellipse([cx + 44, 132, cx + 62, 152], fill=(42, 168, 44, 255))

    # Red bandana collar around frog neck for Survivor.io charm
    d.polygon([(cx - 48, 132), (cx + 48, 132), (cx, 164)], fill=(238, 52, 68, 255))

    # Big cute bulging frog eyes on top of head
    for side in (-1, 1):
        ex = cx + side * 38
        d.ellipse([ex - 28, 44, ex + 28, 102], fill=(92, 238, 72, 255))
        d.ellipse([ex - 20, 52, ex + 20, 94], fill=WHITE)
        d.ellipse([ex - 12, 58, ex + 12, 84], fill=(24, 28, 38, 255))
        d.ellipse([ex - 8, 60, ex + 1, 69], fill=WHITE)

    # Wide cheerful frog smile + rosy cheeks
    d.ellipse([cx - 50, 106, cx - 32, 120], fill=(255, 136, 146, 190))
    d.ellipse([cx + 32, 106, cx + 50, 120], fill=(255, 136, 146, 190))
    d.arc([cx - 38, 96, cx + 38, 130], 15, 165, fill=(24, 72, 28, 255), width=6)

    # Top head specular highlight
    d.ellipse([cx - 22, 80, cx + 18, 96], fill=(176, 255, 136, 200))

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=5.0, color=(96, 248, 86), strength=0.45)
    return img


def gen_spr_pet_murica_2x() -> Image.Image:
    """Heroic bald eagle companion with golden wings."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    # Shadow
    d.ellipse([cx - 56, 204, cx + 56, 232], fill=(18, 14, 10, 105))

    # Majestic spread golden-amber wings
    for side in (-1, 1):
        wing = [
            (cx + side * 26, 114),
            (cx + side * 108, 68),
            (cx + side * 104, 114),
            (cx + side * 88, 142),
            (cx + side * 66, 166),
            (cx + side * 28, 162),
        ]
        d.polygon(wing, fill=(238, 162, 34, 255))
        wing_hi = [
            (cx + side * 34, 114),
            (cx + side * 98, 78),
            (cx + side * 92, 106),
            (cx + side * 36, 134),
        ]
        d.polygon(wing_hi, fill=(255, 224, 86, 255))

    # Golden talons
    d.rounded_rectangle([cx - 30, 186, cx - 8, 214], radius=7, fill=(255, 196, 38, 255))
    d.rounded_rectangle([cx + 8, 186, cx + 30, 214], radius=7, fill=(255, 196, 38, 255))

    # Brown feathered chest torso + armored gold chest crest
    d.ellipse([cx - 46, 104, cx + 46, 198], fill=(122, 68, 36, 255))
    d.polygon([(cx - 28, 122), (cx + 28, 122), (cx, 174)], fill=(255, 206, 56, 255))
    d.polygon(star_points(cx, 142, 12, 5, points=5), fill=WHITE)

    # Iconic crisp white eagle head with spiky crown feathers
    head_pts = [
        (cx - 46, 98), (cx - 46, 56), (cx - 24, 34), (cx - 8, 44),
        (cx + 2, 24), (cx + 18, 42), (cx + 38, 36), (cx + 46, 62), (cx + 46, 98),
        (cx + 24, 118), (cx, 112), (cx - 24, 118)
    ]
    d.polygon(head_pts, fill=(248, 250, 255, 255))

    # Fierce eagle eyes & brow
    for side in (-1, 1):
        ex = cx + side * 20
        d.ellipse([ex - 11, 68, ex + 11, 90], fill=(24, 28, 38, 255))
        d.ellipse([ex - 6, 72, ex + 5, 83], fill=(255, 206, 48, 255))
        d.ellipse([ex - 4, 72, ex + 1, 77], fill=WHITE)
        d.line([(ex - side * 12, 74), (ex + side * 12, 64)], fill=(42, 48, 66, 255), width=6)

    # Sharp hooked golden beak
    d.polygon([(cx - 18, 88), (cx + 18, 88), (cx, 120)], fill=(255, 194, 36, 255))
    d.polygon([(cx - 12, 90), (cx + 8, 90), (cx - 2, 108)], fill=(255, 236, 112, 255))

    img = add_outline(img, radius=7, color=OUTLINE_WARM)
    img = add_glow(img, blur_radius=5.0, color=(255, 206, 56), strength=0.45)
    return img


def gen_spr_pet_rex_2x() -> Image.Image:
    """Armored brown/gold hound companion."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    # Shadow
    d.ellipse([cx - 64, 202, cx + 64, 234], fill=(18, 12, 10, 115))

    # Sturdy paws
    d.rounded_rectangle([cx - 44, 184, cx - 12, 218], radius=10, fill=(142, 86, 42, 255))
    d.rounded_rectangle([cx + 12, 184, cx + 44, 218], radius=10, fill=(142, 86, 42, 255))

    # Muscular hound chest + golden plate armor collar
    d.ellipse([cx - 56, 114, cx + 56, 204], fill=(168, 102, 48, 255))
    d.ellipse([cx - 36, 134, cx + 36, 194], fill=(228, 178, 112, 255))
    # Armored gold shoulder guard & spiked dog collar
    d.rounded_rectangle([cx - 56, 116, cx + 56, 146], radius=14, fill=(248, 186, 38, 255))
    for sx in (cx - 32, cx, cx + 32):
        d.polygon([(sx - 8, 142), (sx + 8, 142), (sx, 158)], fill=(232, 240, 252, 255))

    # Floppy/alert brown hound ears
    d.polygon([(cx - 50, 56), (cx - 74, 34), (cx - 76, 98), (cx - 44, 88)], fill=(122, 68, 32, 255))
    d.polygon([(cx + 50, 56), (cx + 74, 34), (cx + 76, 98), (cx + 44, 88)], fill=(122, 68, 32, 255))

    # Head with golden forehead armor crest
    d.ellipse([cx - 50, 40, cx + 50, 130], fill=(186, 114, 54, 255))
    d.ellipse([cx - 34, 86, cx + 34, 130], fill=(238, 196, 136, 255))
    # Golden helmet brow guard
    d.polygon([(cx - 34, 44), (cx, 32), (cx + 34, 44), (cx + 22, 66), (cx, 58), (cx - 22, 66)],
              fill=(255, 206, 52, 255))

    # Expressive loyal dog eyes
    for ex in (cx - 20, cx + 20):
        d.ellipse([ex - 10, 70, ex + 10, 92], fill=(26, 22, 28, 255))
        d.ellipse([ex - 5, 73, ex + 4, 83], fill=(92, 228, 255, 255))
        d.ellipse([ex - 4, 72, ex + 1, 77], fill=WHITE)

    # Glossy dark hound nose & happy tongue
    d.ellipse([cx - 14, 90, cx + 14, 108], fill=(32, 26, 30, 255))
    d.ellipse([cx - 6, 93, cx + 2, 99], fill=(138, 146, 162, 255))
    d.rounded_rectangle([cx - 10, 110, cx + 10, 128], radius=6, fill=(255, 98, 122, 255))

    img = add_outline(img, radius=7, color=OUTLINE_WARM)
    return img


def gen_spr_pet_cheshire_2x() -> Image.Image:
    """Neon purple/cyan cyber cat companion."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx = 128

    # Shadow
    d.ellipse([cx - 58, 202, cx + 58, 232], fill=(18, 8, 30, 115))

    # Curled neon cyber tail
    d.arc([cx + 20, 124, cx + 98, 206], 270, 95, fill=(142, 54, 232, 255), width=18)
    d.ellipse([cx + 72, 122, cx + 96, 146], fill=(72, 244, 255, 255))

    # Sleek purple cat body + cyan cyber stripes
    d.ellipse([cx - 46, 118, cx + 46, 206], fill=(122, 46, 208, 255))
    d.ellipse([cx - 26, 136, cx + 26, 192], fill=(184, 112, 255, 255))
    # Glowing cyan cyber collar
    d.rounded_rectangle([cx - 38, 122, cx + 38, 138], radius=8, fill=(42, 236, 255, 255))
    d.ellipse([cx - 10, 130, cx + 10, 150], fill=(255, 212, 64, 255))

    # Pointed neon cat ears
    d.polygon([(cx - 48, 72), (cx - 56, 22), (cx - 14, 48)], fill=(134, 52, 224, 255))
    d.polygon([(cx - 44, 62), (cx - 48, 34), (cx - 24, 50)], fill=(72, 244, 255, 255))
    d.polygon([(cx + 48, 72), (cx + 56, 22), (cx + 14, 48)], fill=(134, 52, 224, 255))
    d.polygon([(cx + 44, 62), (cx + 48, 34), (cx + 24, 50)], fill=(72, 244, 255, 255))

    # Cat head + neon cyan cheek whiskers
    d.ellipse([cx - 50, 44, cx + 50, 130], fill=(146, 62, 236, 255))
    d.ellipse([cx - 42, 48, cx + 42, 114], fill=(174, 88, 252, 255))
    # Cyber forehead diamond
    d.polygon([(cx, 48), (cx + 10, 62), (cx, 76), (cx - 10, 62)], fill=(76, 248, 255, 255))

    # Glowing mischievous cyan cat eyes
    for side in (-1, 1):
        ex = cx + side * 21
        d.ellipse([ex - 12, 74, ex + 12, 98], fill=(20, 14, 38, 255))
        d.ellipse([ex - 9, 77, ex + 9, 95], fill=(64, 248, 255, 255))
        d.ellipse([ex - 3, 79, ex + 3, 93], fill=(22, 16, 42, 255))  # slit pupil
        d.ellipse([ex - 6, 78, ex - 1, 83], fill=WHITE)

    # Mischievous wide Cheshire grin
    d.arc([cx - 28, 92, cx + 28, 122], 12, 168, fill=(255, 255, 255, 255), width=6)
    # Neon whisker lines
    for wy in (92, 104):
        d.line([(cx - 56, wy), (cx - 36, wy + 2)], fill=(92, 248, 255, 255), width=4)
        d.line([(cx + 36, wy + 2), (cx + 56, wy)], fill=(92, 248, 255, 255), width=4)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=6.0, color=(178, 72, 255), strength=0.55)
    return img


def gen_spr_petproj_acid() -> Image.Image:
    """Bubbling toxic green acid glob."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # Main irregular slimy glob cluster
    d.ellipse([cx - 64, cy - 58, cx + 64, cy + 62], fill=(56, 208, 42, 255))
    d.ellipse([cx - 54, cy - 52, cx + 52, cy + 48], fill=(122, 248, 68, 255))
    # Trailing toxic splash droplets
    d.ellipse([cx - 84, cy - 30, cx - 48, cy + 6], fill=(96, 236, 56, 255))
    d.ellipse([cx + 42, cy - 72, cx + 76, cy - 38], fill=(116, 246, 68, 255))
    d.ellipse([cx + 44, cy + 36, cx + 78, cy + 70], fill=(78, 224, 52, 255))

    # Bubbling inner acid pockets & glossy speculars
    for bx, by, br in ((cx - 18, cy - 16, 22), (cx + 22, cy + 8, 18), (cx - 8, cy + 26, 13)):
        d.ellipse([bx - br, by - br, bx + br, by + br], fill=(196, 255, 118, 255))
        d.ellipse([bx - br * 0.55, by - br * 0.55, bx, by], fill=WHITE)

    img = add_outline(img, radius=6, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=7.0, color=(96, 248, 68), strength=0.75)
    return finish(img, 128, 128)


def gen_spr_petproj_feather() -> Image.Image:
    """Sharp glowing golden eagle feather pointing +X."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cy = 128

    # Quill stem on left
    d.line([(24, cy), (218, cy)], fill=(255, 248, 206, 255), width=10)

    # Aerodynamic razor-sharp golden feather vane pointing +X
    upper_vane = [(56, cy), (98, cy - 42), (168, cy - 36), (236, cy)]
    lower_vane = [(56, cy), (98, cy + 42), (168, cy + 36), (236, cy)]
    d.polygon(upper_vane, fill=(255, 214, 58, 255))
    d.polygon(lower_vane, fill=(232, 146, 26, 255))
    # Bright white-gold inner core & notches
    d.polygon([(78, cy), (124, cy - 22), (222, cy), (124, cy + 12)], fill=(255, 248, 174, 255))
    d.line([(68, cy), (228, cy)], fill=WHITE, width=5)

    img = add_outline(img, radius=6, color=OUTLINE_WARM)
    img = add_glow(img, blur_radius=7.0, color=(255, 208, 52), strength=0.75)
    return finish(img, 128, 128)


def gen_spr_petproj_sonic() -> Image.Image:
    """Expanding cyan/gold sonic bark wave ring."""
    W, H = 128 * S, 128 * S
    cx, cy = W * 0.5, H * 0.5
    img = draw_ring_glow((W, H), (cx, cy), 56, 114,
                         (68, 232, 255, 240), (36, 152, 255, 0))
    ring_gold = draw_ring_glow((W, H), (cx, cy), 72, 98,
                               (255, 224, 78, 240), (255, 168, 28, 0))
    img = Image.alpha_composite(img, ring_gold)

    d = ImageDraw.Draw(img)
    # Concentric crisp sonic shockwave arcs
    d.ellipse([cx - 92, cy - 92, cx + 92, cy + 92], outline=(228, 254, 255, 245), width=7)
    d.ellipse([cx - 62, cy - 62, cx + 62, cy + 62], outline=(255, 232, 118, 220), width=6)
    for a0 in range(0, 360, 60):
        d.arc([cx - 108, cy - 108, cx + 108, cy + 108], a0, a0 + 34, fill=(116, 246, 255, 210), width=5)

    return finish(img, 128, 128)


def gen_spr_petproj_claw() -> Image.Image:
    """Neon violet crescent claw slash pointing +X."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cy = 128

    # 3 sharp curved parallel neon claw slash arcs pointing +X
    for offset_y, scale_x in ((-46, 0.86), (0, 1.0), (46, 0.86)):
        sy = cy + offset_y
        x_tip = int(232 * scale_x)
        slash = [
            (38, sy - 6), (118, sy - 22), (x_tip, sy),
            (122, sy + 14), (48, sy + 6)
        ]
        d.polygon(slash, fill=(186, 54, 255, 255))
        core = [
            (64, sy - 3), (124, sy - 11), (x_tip - 12, sy),
            (126, sy + 6)
        ]
        d.polygon(core, fill=(134, 248, 255, 255))
        d.line([(86, sy - 2), (x_tip - 18, sy)], fill=WHITE, width=4)

    img = add_outline(img, radius=5, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=7.0, color=(196, 68, 255), strength=0.85)
    return finish(img, 128, 128)


# ---------------------------------------------------------------------------
# B. UI ICONS (12) — 8 Weapon/Evo + 4 Passive
# ---------------------------------------------------------------------------

def gen_spr_molotov_bottle_2x() -> Image.Image:
    """Flaming Molotov glass bottle for icon_wpn_molotov."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 146

    # Glass bottle body with glowing orange fuel inside
    d.rounded_rectangle([cx - 38, cy - 42, cx + 38, cy + 68], radius=18, fill=(136, 206, 224, 255))
    d.rounded_rectangle([cx - 32, cy - 12, cx + 32, cy + 62], radius=14, fill=(255, 118, 26, 255))
    d.rounded_rectangle([cx - 26, cy + 4, cx + 26, cy + 56], radius=10, fill=(255, 206, 56, 255))
    # Bottle neck
    d.rounded_rectangle([cx - 16, cy - 82, cx + 16, cy - 36], radius=6, fill=(156, 220, 236, 255))
    # Cloth rag wick
    d.polygon([(cx - 12, cy - 78), (cx + 12, cy - 78), (cx + 22, cy - 108), (cx - 2, cy - 102)],
              fill=(242, 232, 204, 255))
    # Blazing flame at top of wick
    d.polygon([(cx - 16, cy - 92), (cx + 6, cy - 134), (cx + 28, cy - 118),
               (cx + 38, cy - 92), (cx + 12, cy - 78)], fill=(255, 76, 24, 255))
    d.polygon([(cx - 4, cy - 92), (cx + 12, cy - 122), (cx + 24, cy - 92)], fill=(255, 234, 82, 255))
    # Glass shine
    d.rounded_rectangle([cx - 26, cy - 30, cx - 16, cy + 46], radius=4, fill=(255, 255, 255, 175))

    img = img.rotate(-22, resample=Image.Resampling.BICUBIC, center=(128, 128))
    img = add_outline(img, radius=6, color=OUTLINE_WARM)
    img = add_glow(img, blur_radius=6.0, color=(255, 114, 24), strength=0.65)
    return img


def gen_spr_fuelbarrel_evo_2x() -> Image.Image:
    """Blue-flame Fuel Barrel for icon_wpn_molotov_evo."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 144

    # Electric blue flames erupting behind/above barrel
    d.polygon([(cx - 56, cy - 32), (cx - 32, cy - 104), (cx - 6, cy - 72), (cx + 14, cy - 118),
               (cx + 42, cy - 76), (cx + 60, cy - 98), (cx + 58, cy - 28)], fill=(32, 162, 255, 255))
    d.polygon([(cx - 36, cy - 38), (cx - 16, cy - 86), (cx + 12, cy - 96), (cx + 38, cy - 38)],
              fill=(178, 252, 255, 255))

    # Heavy red/blue-rimmed steel fuel barrel
    d.rounded_rectangle([cx - 48, cy - 48, cx + 48, cy + 68], radius=14, fill=(212, 42, 48, 255))
    d.rounded_rectangle([cx - 42, cy - 42, cx + 22, cy + 62], radius=10, fill=(242, 68, 66, 255))
    # Steel barrel ribs
    for ry in (cy - 44, cy - 8, cy + 28, cy + 60):
        d.rounded_rectangle([cx - 52, ry - 5, cx + 52, ry + 7], radius=4, fill=(182, 206, 228, 255))
    # Glowing cyan flame emblem on barrel front
    d.polygon([(cx, cy - 22), (cx + 22, cy + 12), (cx, cy + 36), (cx - 22, cy + 12)],
              fill=(96, 248, 255, 255))
    d.polygon([(cx, cy - 8), (cx + 11, cy + 12), (cx, cy + 24), (cx - 11, cy + 12)], fill=WHITE)

    img = add_outline(img, radius=6, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=7.0, color=(48, 212, 255), strength=0.75)
    return img


def gen_icon_pas_shoes() -> Image.Image:
    """Winged sneakers passive icon (Movement Speed)."""
    badge = draw_icon_badge(128, (26, 72, 114, 255), (14, 34, 68, 255), (96, 232, 255, 255), (68, 220, 255))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)

    # Golden-white speed wing swept behind heel
    d.polygon([(88, 108), (34, 58), (82, 76), (48, 92), (86, 126)], fill=(255, 232, 102, 255))
    d.polygon([(84, 108), (48, 70), (80, 84)], fill=WHITE)

    # Sporty red/white sneaker body
    d.rounded_rectangle([78, 86, 134, 168], radius=16, fill=(238, 52, 64, 255))
    d.rounded_rectangle([74, 128, 204, 178], radius=22, fill=(246, 62, 72, 255))
    # Bright cyan speed stripe + white toe cap
    d.polygon([(92, 146), (176, 134), (186, 152), (96, 162)], fill=(76, 242, 255, 255))
    # Thick white cushioned sole
    d.rounded_rectangle([70, 166, 208, 190], radius=10, fill=(242, 248, 255, 255))
    d.rounded_rectangle([74, 180, 204, 190], radius=5, fill=(64, 196, 248, 255))
    # Laces
    for ly in (104, 118, 130):
        d.line([(122, ly), (142, ly + 4)], fill=WHITE, width=6)

    fg = add_outline(fg, radius=6, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_pas_fitness() -> Image.Image:
    """Red heart fitness book passive icon (Max HP)."""
    badge = draw_icon_badge(128, (98, 26, 46, 255), (52, 12, 28, 255), (255, 112, 128, 255), (255, 68, 92))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)

    # Hardcover crimson fitness manual book
    d.rounded_rectangle([60, 48, 196, 208], radius=14, fill=(214, 38, 56, 255))
    # White page edge on right & bottom
    d.rounded_rectangle([180, 56, 198, 200], radius=6, fill=(244, 242, 234, 255))
    # Spine band on left
    d.rounded_rectangle([58, 48, 86, 208], radius=10, fill=(148, 22, 38, 255))
    d.line([(86, 52), (86, 204)], fill=(255, 206, 64, 255), width=6)

    # Bright golden-white glowing heart emblem on cover
    hx, hy = 136, 126
    d.ellipse([hx - 36, hy - 30, hx + 4, hy + 10], fill=(255, 228, 92, 255))
    d.ellipse([hx - 4, hy - 30, hx + 36, hy + 10], fill=(255, 228, 92, 255))
    d.polygon([(hx - 34, hy - 4), (hx + 34, hy - 4), (hx, hy + 42)], fill=(255, 228, 92, 255))
    # Inner bright crimson heart highlight
    d.ellipse([hx - 26, hy - 22, hx + 2, hy + 6], fill=(255, 82, 104, 255))
    d.ellipse([hx - 2, hy - 22, hx + 26, hy + 6], fill=(255, 82, 104, 255))
    d.polygon([(hx - 24, hy - 2), (hx + 24, hy - 2), (hx, hy + 30)], fill=(255, 82, 104, 255))
    d.ellipse([hx - 20, hy - 16, hx - 8, hy - 6], fill=WHITE)

    fg = add_outline(fg, radius=6, color=OUTLINE_WARM)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_pas_magnet() -> Image.Image:
    """High-power neon coil magnet passive icon (Pickup Radius)."""
    badge = draw_icon_badge(128, (30, 52, 108, 255), (14, 24, 58, 255), (96, 226, 255, 255), (68, 212, 255))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    cx, cy = 128, 122

    # Heavy red/blue split high-power horseshoe magnet
    d.pieslice([cx - 72, cy - 72, cx + 72, cy + 72], 180, 270, fill=(238, 44, 62, 255))
    d.pieslice([cx - 72, cy - 72, cx + 72, cy + 72], 270, 360, fill=(38, 134, 255, 255))
    d.rectangle([cx - 72, cy, cx - 34, cy + 56], fill=(238, 44, 62, 255))
    d.rectangle([cx + 34, cy, cx + 72, cy + 56], fill=(38, 134, 255, 255))
    # Cut inner arch
    d.pieslice([cx - 34, cy - 34, cx + 34, cy + 34], 180, 360, fill=(0, 0, 0, 0))
    d.rectangle([cx - 34, cy - 2, cx + 34, cy + 62], fill=(0, 0, 0, 0))

    # Copper-gold energy coils wrapped on legs
    for ly in (cy + 4, cy + 18):
        d.rounded_rectangle([cx - 76, ly, cx - 30, ly + 10], radius=4, fill=(255, 206, 56, 255))
        d.rounded_rectangle([cx + 30, ly, cx + 76, ly + 10], radius=4, fill=(255, 206, 56, 255))
    # Silver poles
    d.rounded_rectangle([cx - 72, cy + 34, cx - 34, cy + 64], radius=6, fill=(224, 238, 252, 255))
    d.rounded_rectangle([cx + 34, cy + 34, cx + 72, cy + 64], radius=6, fill=(224, 238, 252, 255))
    # Neon cyan magnetic field waves between tips
    d.arc([cx - 36, cy + 36, cx + 36, cy + 82], 15, 165, fill=(96, 252, 255, 255), width=6)
    d.arc([cx - 24, cy + 44, cx + 24, cy + 74], 15, 165, fill=WHITE, width=4)

    fg = add_outline(fg, radius=6, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_pas_hefuel() -> Image.Image:
    """Red high-explosive fuel canister passive icon (Area / Range)."""
    badge = draw_icon_badge(128, (104, 34, 26, 255), (52, 14, 16, 255), (255, 168, 56, 255), (255, 112, 32))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    cx, cy = 128, 134

    # Jerrycan top handle & angled pouring spout
    d.rounded_rectangle([cx - 44, cy - 82, cx + 26, cy - 52], radius=10, fill=(198, 34, 42, 255))
    d.rounded_rectangle([cx - 28, cy - 72, cx + 10, cy - 58], radius=5, fill=(0, 0, 0, 0))
    d.polygon([(cx + 22, cy - 66), (cx + 50, cy - 88), (cx + 62, cy - 74), (cx + 36, cy - 52)],
              fill=(255, 206, 56, 255))

    # Red fuel canister body
    d.rounded_rectangle([cx - 56, cy - 54, cx + 56, cy + 72], radius=18, fill=(228, 38, 46, 255))
    d.rounded_rectangle([cx - 48, cy - 46, cx + 36, cy + 58], radius=12, fill=(252, 68, 56, 255))

    # Embossed yellow hazard flame/explosion diamond emblem
    d.polygon([(cx, cy - 26), (cx + 36, cy + 10), (cx, cy + 46), (cx - 36, cy + 10)],
              fill=(255, 208, 48, 255))
    d.polygon([(cx, cy - 12), (cx + 16, cy + 12), (cx, cy + 28), (cx - 16, cy + 12)],
              fill=(238, 48, 38, 255))
    d.polygon([(cx, cy - 2), (cx + 8, cy + 12), (cx, cy + 20), (cx - 8, cy + 12)], fill=WHITE)

    fg = add_outline(fg, radius=6, color=OUTLINE_WARM)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


# ---------------------------------------------------------------------------
# C. META ICONS (22) — 8 Gacha/Currencies, 4 Pet Icons, 4 Survivor Portraits, 6 Tech Parts
# ---------------------------------------------------------------------------

def gen_chest_pet() -> Image.Image:
    """Emerald/gold pet egg crate with paw emblem."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 134

    # Crate lower emerald body
    d.rounded_rectangle([cx - 78, cy - 20, cx + 78, cy + 74], radius=18, fill=(24, 146, 76, 255))
    d.rounded_rectangle([cx - 72, cy - 14, cx + 72, cy + 56], radius=14, fill=(44, 198, 102, 255))
    # Rounded emerald/gold pet carrier lid
    d.rounded_rectangle([cx - 84, cy - 72, cx + 84, cy - 10], radius=24, fill=(64, 228, 118, 255))
    d.rounded_rectangle([cx - 74, cy - 66, cx + 74, cy - 30], radius=16, fill=(134, 252, 162, 255))
    # Twin vertical gold reinforcement bands
    for sx in (cx - 50, cx + 50):
        d.rounded_rectangle([sx - 11, cy - 72, sx + 11, cy + 74], radius=5, fill=(255, 204, 46, 255))
    # Horizontal gold trim
    d.rounded_rectangle([cx - 84, cy - 22, cx + 84, cy - 6], radius=6, fill=(244, 178, 28, 255))

    # Glowing golden paw-print clasp emblem in center
    d.ellipse([cx - 32, cy - 12, cx + 32, cy + 52], fill=(255, 212, 56, 255))
    # Paw pad + 3 toes in crisp emerald-white
    d.ellipse([cx - 16, cy + 16, cx + 16, cy + 38], fill=(22, 112, 58, 255))
    for tx, ty in ((cx - 16, cy + 6), (cx, cy - 2), (cx + 16, cy + 6)):
        d.ellipse([tx - 7, ty - 8, tx + 7, ty + 8], fill=(22, 112, 58, 255))
    draw_sparkle(d, cx - 64, cy - 76, 20, WHITE)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=7.0, color=(64, 242, 126), strength=0.6)
    return finish(img, 128, 128)


def gen_chest_tech() -> Image.Image:
    """Electric cyan cyber tech cube crate."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # Isometric sci-fi tech cube
    top = [(cx, cy - 86), (cx + 84, cy - 42), (cx, cy + 2), (cx - 84, cy - 42)]
    left = [(cx - 84, cy - 42), (cx, cy + 2), (cx, cy + 88), (cx - 84, cy + 44)]
    right = [(cx + 84, cy - 42), (cx, cy + 2), (cx, cy + 88), (cx + 84, cy + 44)]

    d.polygon(top, fill=(76, 198, 255, 255))
    d.polygon(left, fill=(32, 92, 186, 255))
    d.polygon(right, fill=(22, 58, 134, 255))

    # Glowing cyan energy seams along cube edges
    d.line([(cx, cy - 86), (cx + 84, cy - 42), (cx, cy + 2), (cx - 84, cy - 42), (cx, cy - 86)],
           fill=(152, 250, 255, 255), width=7)
    d.line([(cx, cy + 2), (cx, cy + 88)], fill=(122, 246, 255, 255), width=7)

    # Top glowing circuit diamond core
    d.polygon([(cx, cy - 62), (cx + 38, cy - 42), (cx, cy - 22), (cx - 38, cy - 42)],
              fill=(196, 254, 255, 255))
    # Side cyber core panels
    d.polygon([(cx - 56, cy - 4), (cx - 24, cy + 12), (cx - 24, cy + 46), (cx - 56, cy + 30)],
              fill=(72, 236, 255, 255))
    d.polygon([(cx + 56, cy - 4), (cx + 24, cy + 12), (cx + 24, cy + 46), (cx + 56, cy + 30)],
              fill=(54, 206, 255, 255))
    draw_sparkle(d, cx, cy - 42, 20, WHITE)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=8.0, color=(56, 224, 255), strength=0.7)
    return finish(img, 128, 128)


def gen_chest_survivor() -> Image.Image:
    """Radiant gold/violet hero recruitment capsule."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 128

    # Pedestal base
    d.rounded_rectangle([cx - 64, cy + 56, cx + 64, cy + 84], radius=12, fill=(242, 178, 34, 255))
    # Glassy violet-gold cryo/recruitment pod body
    d.rounded_rectangle([cx - 56, cy - 76, cx + 56, cy + 66], radius=46, fill=(104, 38, 198, 255))
    d.rounded_rectangle([cx - 46, cy - 66, cx + 46, cy + 56], radius=38, fill=(172, 72, 255, 255))
    # Inner radiant golden hero star silhouette inside capsule
    d.polygon(star_points(cx, cy - 4, 38, 17, points=5), fill=(255, 224, 72, 255))
    d.polygon(star_points(cx, cy - 4, 22, 10, points=5), fill=WHITE)
    # Ornate gold top dome cap & side ribs
    d.rounded_rectangle([cx - 62, cy - 86, cx + 62, cy - 52], radius=16, fill=(255, 204, 48, 255))
    d.rounded_rectangle([cx - 54, cy - 80, cx + 54, cy - 64], radius=8, fill=(255, 242, 148, 255))
    # Curved glass shine
    d.rounded_rectangle([cx - 38, cy - 44, cx - 26, cy + 38], radius=6, fill=(255, 255, 255, 165))
    draw_sparkle(d, cx + 56, cy - 68, 22, WHITE)

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=8.0, color=(212, 118, 255), strength=0.75)
    return finish(img, 128, 128)


def _gen_meta_key(head_top, head_bot, shaft_col, gem_col, glow_col) -> Image.Image:
    """Shared stylized angled gacha key matching MetaAtlasBuilder DrawKeyBase."""
    img = new_canvas(128, 128)
    key = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(key)
    cx, cy = 128, 128

    # Vertical key shaft pointing up, then rotated -45 deg (pointing up-right)
    d.rounded_rectangle([cx - 12, cy - 94, cx + 12, cy + 28], radius=10, fill=shaft_col)
    # Teeth on right
    d.rounded_rectangle([cx + 6, cy - 86, cx + 44, cy - 68], radius=6, fill=shaft_col)
    d.rounded_rectangle([cx + 6, cy - 60, cx + 36, cy - 42], radius=6, fill=shaft_col)
    # Highlight stripe on shaft
    d.rectangle([cx - 6, cy - 86, cx, cy + 20], fill=(255, 255, 255, 160))

    # Hexagonal ornate key bow at bottom
    d.polygon(regular_polygon(cx, cy + 52, 44, 6, 0.0), fill=head_bot)
    d.polygon(regular_polygon(cx, cy + 48, 36, 6, 0.0), fill=head_top)
    # Gem center
    d.polygon(regular_polygon(cx, cy + 50, 18, 4, 0.0), fill=gem_col)
    d.ellipse([cx - 6, cy + 44, cx + 6, cy + 56], fill=WHITE)

    key = key.rotate(-45, resample=Image.Resampling.BICUBIC, center=(cx, cy))
    key = add_outline(key, radius=6, color=OUTLINE_DARK)
    key = add_glow(key, blur_radius=6.0, color=glow_col, strength=0.6)
    return finish(key, 128, 128)


def gen_icon_key_pet() -> Image.Image:
    return _gen_meta_key((92, 246, 134, 255), (28, 158, 76, 255), (255, 212, 62, 255),
                         (255, 238, 112, 255), (68, 242, 126))


def gen_icon_key_tech() -> Image.Image:
    return _gen_meta_key((96, 244, 255, 255), (26, 118, 232, 255), (218, 238, 255, 255),
                         (164, 254, 255, 255), (56, 224, 255))


def gen_icon_ticket_survivor() -> Image.Image:
    """Radiant gold/violet hero recruitment ticket."""
    img = new_canvas(128, 128)
    tkt = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(tkt)
    cx, cy = 128, 128

    # Ticket stub rectangle with side semicircular notches
    d.rounded_rectangle([38, 74, 218, 182], radius=16, fill=(255, 206, 48, 255))
    d.rounded_rectangle([46, 82, 210, 174], radius=12, fill=(138, 52, 232, 255))
    # Perforation line on right stub
    for py in range(88, 170, 16):
        d.rectangle([168, py, 174, py + 8], fill=(255, 224, 96, 255))
    # Side ticket notches
    d.ellipse([26, cy - 16, 54, cy + 16], fill=(0, 0, 0, 0))
    d.ellipse([202, cy - 16, 230, cy + 16], fill=(0, 0, 0, 0))
    # Golden hero star emblem in center-left
    d.polygon(star_points(112, cy, 34, 15, points=5), fill=(255, 222, 68, 255))
    d.polygon(star_points(112, cy, 18, 8, points=5), fill=WHITE)

    tkt = tkt.rotate(22, resample=Image.Resampling.BICUBIC, center=(cx, cy))
    tkt = add_outline(tkt, radius=6, color=OUTLINE_DARK)
    tkt = add_glow(tkt, blur_radius=6.0, color=(212, 112, 255), strength=0.65)
    return finish(tkt, 128, 128)


def gen_icon_pet_cookie() -> Image.Image:
    """Cute bone-shaped golden pet treat."""
    img = new_canvas(128, 128)
    bone = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(bone)
    cx, cy = 128, 128

    # Bone shaft & 4 plump knobs
    col_base = (224, 152, 46, 255)
    col_hi = (255, 208, 92, 255)
    d.rounded_rectangle([cx - 64, cy - 22, cx + 64, cy + 22], radius=12, fill=col_base)
    for bx in (cx - 62, cx + 62):
        for by in (cy - 22, cy + 22):
            d.ellipse([bx - 28, by - 28, bx + 28, by + 28], fill=col_base)
    # Lighter baked biscuit inner fill
    d.rounded_rectangle([cx - 58, cy - 16, cx + 58, cy + 14], radius=9, fill=col_hi)
    for bx in (cx - 62, cx + 62):
        for by in (cy - 22, cy + 22):
            d.ellipse([bx - 21, by - 21, bx + 21, by + 18], fill=col_hi)
    # Cute baked cookie dots / chocolate-gold chips + specular
    for sx, sy in ((cx - 24, cy - 4), (cx + 16, cy + 4), (cx - 4, cy + 6)):
        d.ellipse([sx - 6, sy - 6, sx + 6, sy + 6], fill=(176, 102, 28, 255))
    d.ellipse([cx - 72, cy - 34, cx - 54, cy - 20], fill=(255, 246, 204, 220))

    bone = bone.rotate(28, resample=Image.Resampling.BICUBIC, center=(cx, cy))
    bone = add_outline(bone, radius=7, color=OUTLINE_WARM)
    bone = add_glow(bone, blur_radius=5.0, color=(255, 204, 68), strength=0.45)
    return finish(bone, 128, 128)


def gen_icon_essence() -> Image.Image:
    """Glowing blue energy essence drop."""
    img = new_canvas(128, 128)
    d = ImageDraw.Draw(img)
    cx, cy = 128, 138

    # Smooth teardrop energy droplet
    d.ellipse([cx - 64, cy - 36, cx + 64, cy + 84], fill=(24, 138, 248, 255))
    d.polygon([(cx, cy - 104), (cx + 58, cy + 8), (cx - 58, cy + 8)], fill=(24, 138, 248, 255))
    # Inner radiant cyan core
    d.ellipse([cx - 46, cy - 16, cx + 46, cy + 72], fill=(82, 232, 255, 255))
    d.polygon([(cx, cy - 78), (cx + 40, cy + 12), (cx - 40, cy + 12)], fill=(82, 232, 255, 255))
    # Bright white-cyan energy heart & curved gloss
    d.ellipse([cx - 24, cy + 6, cx + 24, cy + 54], fill=(214, 254, 255, 255))
    d.ellipse([cx - 12, cy + 18, cx + 12, cy + 42], fill=WHITE)
    d.polygon([(cx - 32, cy + 10), (cx - 14, cy - 42), (cx - 6, cy - 12), (cx - 20, cy + 18)],
              fill=(255, 255, 255, 205))

    img = add_outline(img, radius=7, color=OUTLINE_DARK)
    img = add_glow(img, blur_radius=8.0, color=(48, 216, 255), strength=0.8)
    return finish(img, 128, 128)


# --- Tech Part Icons (6) ---

def _draw_tech_housing(bg_top, bg_bot, rim_col, glow_col) -> Image.Image:
    """Creates a hexagonal sci-fi tech part socket badge."""
    badge = draw_icon_badge(128, bg_top, bg_bot, rim_col, glow_col)
    d = ImageDraw.Draw(badge)
    cx, cy = 128, 128
    # Metallic octagonal tech module casing behind emblem
    d.polygon(regular_polygon(cx, cy, 86, 8, math.pi / 8), fill=(36, 48, 72, 255), outline=(146, 178, 214, 255))
    d.polygon(regular_polygon(cx, cy, 74, 8, math.pi / 8), fill=(22, 30, 48, 255))
    # Corner connector pins
    for ang in (45, 135, 225, 315):
        r = math.radians(ang)
        px, py = cx + math.cos(r) * 78, cy + math.sin(r) * 78
        d.ellipse([px - 8, py - 8, px + 8, py + 8], fill=rim_col)
    return badge


def gen_icon_tech_lightning() -> Image.Image:
    """Phase Converter (Lightning tech part)."""
    badge = _draw_tech_housing((24, 56, 108, 255), (12, 24, 58, 255), (92, 238, 255, 255), (64, 224, 255))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    cx, cy = 128, 128
    # Dual phase coils + central golden-cyan bolt
    d.arc([cx - 56, cy - 56, cx + 56, cy + 56], 20, 160, fill=(72, 224, 255, 255), width=10)
    d.arc([cx - 56, cy - 56, cx + 56, cy + 56], 200, 340, fill=(72, 224, 255, 255), width=10)
    bolt = [(cx + 12, cy - 56), (cx - 26, cy + 4), (cx - 2, cy + 4),
            (cx - 14, cy + 56), (cx + 28, cy - 6), (cx + 4, cy - 6)]
    d.polygon(bolt, fill=(255, 218, 62, 255))
    d.polygon([(cx + 6, cy - 38), (cx - 12, cy), (cx + 10, cy - 4), (cx - 4, cy + 36)], fill=WHITE)
    fg = add_outline(fg, radius=5, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_tech_kunai() -> Image.Image:
    """Precision Device (Kunai homing tech part)."""
    badge = _draw_tech_housing((26, 62, 92, 255), (12, 28, 52, 255), (124, 228, 255, 255), (82, 214, 255))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    cx, cy = 128, 128
    # Precision targeting reticle rings
    d.ellipse([cx - 54, cy - 54, cx + 54, cy + 54], outline=(255, 76, 86, 255), width=8)
    for dx, dy in ((0, -64), (0, 64), (-64, 0), (64, 0)):
        d.line([(cx + dx * 0.55, cy + dy * 0.55), (cx + dx, cy + dy)], fill=(255, 92, 96, 255), width=7)
    # Diagonal kunai blade locked in center
    blade = [(cx - 42, cy + 42), (cx - 6, cy - 16), (cx + 48, cy - 48), (cx + 16, cy + 6)]
    d.polygon(blade, fill=(224, 246, 255, 255))
    d.line([(cx - 32, cy + 32), (cx + 42, cy - 42)], fill=WHITE, width=5)
    fg = add_outline(fg, radius=5, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_tech_soccer() -> Image.Image:
    """Quantum Polarizer (Soccer Ball tech part)."""
    badge = _draw_tech_housing((68, 26, 108, 255), (30, 12, 58, 255), (236, 112, 255, 255), (212, 72, 255))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    cx, cy = 128, 128
    # Polarizer orbital rings + cyan/magenta core
    d.ellipse([cx - 56, cy - 26, cx + 56, cy + 26], outline=(82, 248, 255, 255), width=8)
    d.ellipse([cx - 26, cy - 56, cx + 26, cy + 56], outline=(255, 86, 224, 255), width=8)
    d.ellipse([cx - 28, cy - 28, cx + 28, cy + 28], fill=(246, 250, 255, 255))
    d.polygon(regular_polygon(cx, cy, 14, 5, -math.pi / 2), fill=(48, 36, 82, 255))
    fg = add_outline(fg, radius=5, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_tech_guardian() -> Image.Image:
    """Exo-Skeleton Core (Guardian tech part)."""
    badge = _draw_tech_housing((26, 52, 98, 255), (14, 24, 54, 255), (104, 198, 255, 255), (72, 178, 255))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    cx, cy = 128, 128
    # Heavy mechanical gear/blade servo core
    tooth = [(cx - 12, cy - 42), (cx + 12, cy - 42), (cx + 8, cy - 64), (cx - 8, cy - 64)]
    for k in range(8):
        d.polygon(rot_pts(tooth, cx, cy, k * math.pi / 4), fill=(196, 224, 248, 255))
    d.ellipse([cx - 46, cy - 46, cx + 46, cy + 46], fill=(54, 146, 232, 255))
    d.ellipse([cx - 30, cy - 30, cx + 30, cy + 30], fill=(255, 206, 58, 255))
    d.ellipse([cx - 14, cy - 14, cx + 14, cy + 14], fill=WHITE)
    fg = add_outline(fg, radius=5, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_tech_forcefield() -> Image.Image:
    """Subverter (Forcefield tech part)."""
    badge = _draw_tech_housing((24, 72, 92, 255), (12, 34, 52, 255), (86, 248, 214, 255), (56, 242, 206))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    cx, cy = 128, 128
    # Concentric wave emitter prism
    d.polygon(regular_polygon(cx, cy, 56, 6, -math.pi / 2), outline=(92, 252, 224, 255), width=8)
    d.polygon(regular_polygon(cx, cy, 36, 6, -math.pi / 2), fill=(42, 198, 238, 255))
    d.polygon(regular_polygon(cx, cy, 18, 6, -math.pi / 2), fill=WHITE)
    fg = add_outline(fg, radius=5, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


def gen_icon_tech_molotov() -> Image.Image:
    """Nanobot Fuel Cell (Molotov tech part)."""
    badge = _draw_tech_housing((102, 34, 24, 255), (48, 14, 18, 255), (255, 168, 52, 255), (255, 108, 32))
    fg = new_canvas(128, 128)
    d = ImageDraw.Draw(fg)
    cx, cy = 128, 128
    # Pressurized glowing thermal canister with flame core
    d.rounded_rectangle([cx - 34, cy - 54, cx + 34, cy + 54], radius=14, fill=(198, 214, 232, 255))
    d.rounded_rectangle([cx - 26, cy - 38, cx + 26, cy + 38], radius=10, fill=(255, 96, 26, 255))
    # Flame silhouette inside glass cell
    d.polygon([(cx, cy - 28), (cx + 18, cy + 8), (cx, cy + 28), (cx - 18, cy + 8)],
              fill=(255, 226, 72, 255))
    d.polygon([(cx, cy - 10), (cx + 9, cy + 10), (cx, cy + 20), (cx - 9, cy + 10)], fill=WHITE)
    # Metallic end caps
    d.rounded_rectangle([cx - 38, cy - 58, cx + 38, cy - 40], radius=6, fill=(78, 92, 118, 255))
    d.rounded_rectangle([cx - 38, cy + 40, cx + 38, cy + 58], radius=6, fill=(78, 92, 118, 255))
    fg = add_outline(fg, radius=5, color=OUTLINE_DARK)
    badge.alpha_composite(fg)
    return finish(badge, 128, 128)


# ---------------------------------------------------------------------------
# Main Pipeline
# ---------------------------------------------------------------------------

def main() -> None:
    GAMEPLAY_DIR.mkdir(parents=True, exist_ok=True)
    UI_DIR.mkdir(parents=True, exist_ok=True)
    META_DIR.mkdir(parents=True, exist_ok=True)

    # Pre-generate 2x master sprites shared between Gameplay world & UI/Meta icons
    spr_soccer_2x = gen_spr_proj_soccer_2x()
    spr_quantum_2x = gen_spr_proj_quantumball_evo_2x()
    spr_brick_2x = gen_spr_proj_brick_2x()
    spr_ironweight_2x = gen_spr_proj_ironweight_evo_2x()
    spr_boomerang_2x = gen_spr_proj_boomerang_2x()
    spr_magdart_2x = gen_spr_proj_magdart_evo_2x()
    spr_firepuddle_2x = gen_spr_vfx_firepuddle_2x()
    spr_napalm_2x = gen_spr_vfx_napalm_evo_2x()

    spr_hero_common_2x = gen_spr_hero_common_2x()
    spr_hero_tsukuyomi_2x = gen_spr_hero_tsukuyomi_2x()
    spr_hero_king_2x = gen_spr_hero_king_2x()
    spr_hero_yang_s_2x = gen_spr_hero_yang_s_2x()

    spr_pet_croaky_2x = gen_spr_pet_croaky_2x()
    spr_pet_murica_2x = gen_spr_pet_murica_2x()
    spr_pet_rex_2x = gen_spr_pet_rex_2x()
    spr_pet_cheshire_2x = gen_spr_pet_cheshire_2x()

    # A. Gameplay (28 PNGs)
    gameplay_assets = {
        # Weapons / Projectiles / VFX (8)
        "spr_proj_soccer.png": finish(spr_soccer_2x, 128, 128),
        "spr_proj_quantumball_evo.png": finish(spr_quantum_2x, 128, 128),
        "spr_proj_brick.png": finish(spr_brick_2x, 128, 128),
        "spr_proj_ironweight_evo.png": finish(spr_ironweight_2x, 128, 128),
        "spr_proj_boomerang.png": finish(spr_boomerang_2x, 128, 128),
        "spr_proj_magdart_evo.png": finish(spr_magdart_2x, 128, 128),
        "spr_vfx_firepuddle.png": finish(spr_firepuddle_2x, 256, 256),
        "spr_vfx_napalm_evo.png": finish(spr_napalm_2x, 256, 256),
        # Pickups / Crates / VFX (7)
        "spr_pickup_luckychest.png": gen_spr_pickup_luckychest(),
        "spr_pickup_overdrive.png": gen_spr_pickup_overdrive(),
        "spr_pickup_shield.png": gen_spr_pickup_shield(),
        "spr_pickup_goldpouch.png": gen_spr_pickup_goldpouch(),
        "spr_supply_crate.png": gen_spr_supply_crate(),
        "spr_vfx_spark.png": gen_spr_vfx_spark(),
        "spr_vfx_shield_bubble.png": gen_spr_vfx_shield_bubble(),
        # Survivors (World + Innate VFX) (5)
        "spr_hero_tsukuyomi.png": finish(spr_hero_tsukuyomi_2x, 128, 128),
        "spr_hero_king.png": finish(spr_hero_king_2x, 128, 128),
        "spr_hero_yang_s.png": finish(spr_hero_yang_s_2x, 128, 128),
        "spr_vfx_moonshade.png": gen_spr_vfx_moonshade(),
        "spr_vfx_taichi_orb.png": gen_spr_vfx_taichi_orb(),
        # Pets (World + Projectiles) (8)
        "spr_pet_croaky.png": finish(spr_pet_croaky_2x, 128, 128),
        "spr_pet_murica.png": finish(spr_pet_murica_2x, 128, 128),
        "spr_pet_rex.png": finish(spr_pet_rex_2x, 128, 128),
        "spr_pet_cheshire.png": finish(spr_pet_cheshire_2x, 128, 128),
        "spr_petproj_acid.png": gen_spr_petproj_acid(),
        "spr_petproj_feather.png": gen_spr_petproj_feather(),
        "spr_petproj_sonic.png": gen_spr_petproj_sonic(),
        "spr_petproj_claw.png": gen_spr_petproj_claw(),
    }

    for filename, img in gameplay_assets.items():
        save_png(img, GAMEPLAY_DIR / filename)

    # B. UI (12 PNGs)
    spr_molotov_2x = gen_spr_molotov_bottle_2x()
    spr_fuelbarrel_2x = gen_spr_fuelbarrel_evo_2x()

    ui_assets = {
        # New Weapon & Evo Icons (8)
        "icon_wpn_soccer.png": compose_in_badge(
            spr_soccer_2x, (26, 78, 52, 255), (12, 40, 28, 255), (112, 242, 152, 255), (72, 232, 122),
            scale=0.66
        ),
        "icon_wpn_soccer_evo.png": compose_in_badge(
            spr_quantum_2x, (82, 24, 118, 255), (36, 10, 64, 255), (255, 208, 62, 255), (232, 72, 255),
            scale=0.72
        ),
        "icon_wpn_brick.png": compose_in_badge(
            spr_brick_2x, (96, 38, 28, 255), (48, 18, 16, 255), (255, 138, 92, 255), (242, 92, 52),
            scale=0.68
        ),
        "icon_wpn_brick_evo.png": compose_in_badge(
            spr_ironweight_2x, (108, 28, 34, 255), (46, 12, 20, 255), (255, 208, 62, 255), (255, 112, 42),
            rotate_deg=-18.0, scale=0.72
        ),
        "icon_wpn_boomerang.png": compose_in_badge(
            spr_boomerang_2x, (88, 54, 24, 255), (44, 24, 12, 255), (255, 198, 72, 255), (242, 168, 52),
            scale=0.70
        ),
        "icon_wpn_boomerang_evo.png": compose_in_badge(
            spr_magdart_2x, (32, 42, 108, 255), (16, 18, 58, 255), (255, 208, 62, 255), (92, 208, 255),
            scale=0.72
        ),
        "icon_wpn_molotov.png": compose_in_badge(
            spr_molotov_2x, (108, 42, 22, 255), (54, 18, 14, 255), (255, 162, 58, 255), (255, 112, 28),
            scale=0.72
        ),
        "icon_wpn_molotov_evo.png": compose_in_badge(
            spr_fuelbarrel_2x, (22, 58, 112, 255), (10, 24, 62, 255), (255, 208, 62, 255), (56, 218, 255),
            scale=0.72
        ),
        # New Passive Icons (4)
        "icon_pas_shoes.png": gen_icon_pas_shoes(),
        "icon_pas_fitness.png": gen_icon_pas_fitness(),
        "icon_pas_magnet.png": gen_icon_pas_magnet(),
        "icon_pas_hefuel.png": gen_icon_pas_hefuel(),
    }

    for filename, img in ui_assets.items():
        save_png(img, UI_DIR / filename)

    # C. Meta (22 PNGs)
    meta_assets = {
        # Gacha Banners & Currencies (8)
        "chest_pet.png": gen_chest_pet(),
        "chest_tech.png": gen_chest_tech(),
        "chest_survivor.png": gen_chest_survivor(),
        "icon_key_pet.png": gen_icon_key_pet(),
        "icon_key_tech.png": gen_icon_key_tech(),
        "icon_ticket_survivor.png": gen_icon_ticket_survivor(),
        "icon_pet_cookie.png": gen_icon_pet_cookie(),
        "icon_essence.png": gen_icon_essence(),
        # Pet Icons (4)
        "icon_pet_croaky.png": compose_in_badge(
            spr_pet_croaky_2x, (24, 82, 42, 255), (12, 42, 24, 255), (96, 246, 118, 255), (72, 242, 92),
            scale=0.74
        ),
        "icon_pet_murica.png": compose_in_badge(
            spr_pet_murica_2x, (96, 56, 22, 255), (48, 26, 12, 255), (255, 212, 68, 255), (255, 192, 46),
            scale=0.76
        ),
        "icon_pet_rex.png": compose_in_badge(
            spr_pet_rex_2x, (88, 48, 26, 255), (44, 22, 14, 255), (255, 196, 72, 255), (242, 152, 52),
            scale=0.74
        ),
        "icon_pet_cheshire.png": compose_in_badge(
            spr_pet_cheshire_2x, (72, 26, 114, 255), (32, 12, 62, 255), (196, 118, 255, 255), (168, 76, 255),
            scale=0.74
        ),
        # Survivor Portraits (4) — zoomed heroic head/shoulder busts
        "icon_surv_common.png": compose_in_badge(
            spr_hero_common_2x, (22, 64, 96, 255), (12, 30, 56, 255), (92, 232, 255, 255), (64, 216, 255),
            scale=0.80, crop_frac_y=(0.0, 0.72), y_offset=6
        ),
        "icon_surv_tsukuyomi.png": compose_in_badge(
            spr_hero_tsukuyomi_2x, (76, 24, 112, 255), (34, 10, 58, 255), (218, 96, 255, 255), (186, 64, 255),
            scale=0.80, crop_frac_y=(0.0, 0.72), y_offset=6
        ),
        "icon_surv_king.png": compose_in_badge(
            spr_hero_king_2x, (86, 58, 22, 255), (38, 24, 12, 255), (255, 208, 56, 255), (255, 192, 42),
            scale=0.80, crop_frac_y=(0.0, 0.72), y_offset=6
        ),
        "icon_surv_yang_s.png": compose_in_badge(
            spr_hero_yang_s_2x, (124, 34, 38, 255), (56, 14, 26, 255), (255, 222, 68, 255), (255, 206, 52),
            scale=0.82, crop_frac_y=(0.0, 0.72), y_offset=6
        ),
        # Tech Part Icons (6)
        "icon_tech_lightning.png": gen_icon_tech_lightning(),
        "icon_tech_kunai.png": gen_icon_tech_kunai(),
        "icon_tech_soccer.png": gen_icon_tech_soccer(),
        "icon_tech_guardian.png": gen_icon_tech_guardian(),
        "icon_tech_forcefield.png": gen_icon_tech_forcefield(),
        "icon_tech_molotov.png": gen_icon_tech_molotov(),
    }

    for filename, img in meta_assets.items():
        save_png(img, META_DIR / filename)

    total = len(gameplay_assets) + len(ui_assets) + len(meta_assets)
    print(f"Generated {len(gameplay_assets)} Gameplay sprites in {GAMEPLAY_DIR}")
    print(f"Generated {len(ui_assets)} UI sprites in {UI_DIR}")
    print(f"Generated {len(meta_assets)} Meta sprites in {META_DIR}")
    print(f"Total expansion sprites generated: {total}")


if __name__ == "__main__":
    main()
