import math
import os
from PIL import Image, ImageDraw

GAMEPLAY_DIR = os.path.join("Assets", "_Project", "Art", "Gameplay")
META_DIR = os.path.join("Assets", "_Project", "Art", "Meta")
os.makedirs(GAMEPLAY_DIR, exist_ok=True)
os.makedirs(META_DIR, exist_ok=True)

OUTLINE = (18, 22, 32, 255)


def make_canvas(size):
    s = size * 2
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img), s


def save_downscaled(img, path, size):
    out = img.resize((size, size), Image.Resampling.LANCZOS)
    out.save(path, "PNG")


def draw_shadow(d, s, cx, cy, rx, ry):
    d.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=(0, 0, 0, 85))


def gen_fly(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    draw_shadow(d, s, cx, int(s * 0.78), int(s * 0.22), int(s * 0.08))
    # Translucent iridescent wings
    d.ellipse([cx - 95, cy - 82, cx - 6, cy - 6], fill=(175, 240, 255, 195), outline=OUTLINE, width=7)
    d.ellipse([cx + 6, cy - 82, cx + 95, cy - 6], fill=(175, 240, 255, 195), outline=OUTLINE, width=7)
    d.ellipse([cx - 75, cy - 65, cx - 22, cy - 22], fill=(235, 252, 255, 180))
    d.ellipse([cx + 22, cy - 65, cx + 75, cy - 22], fill=(235, 252, 255, 180))
    # Abdomen + thorax
    d.ellipse([cx - 38, cy - 16, cx + 38, cy + 68], fill=(56, 70, 96, 255), outline=OUTLINE, width=8)
    d.line([cx - 30, cy + 20, cx + 30, cy + 20], fill=(110, 220, 90, 255), width=8)
    d.line([cx - 26, cy + 40, cx + 26, cy + 40], fill=(110, 220, 90, 255), width=8)
    # Head + giant crimson compound eyes
    d.ellipse([cx - 34, cy - 48, cx + 34, cy + 8], fill=(40, 48, 66, 255), outline=OUTLINE, width=8)
    d.ellipse([cx - 36, cy - 42, cx - 2, cy - 4], fill=(245, 58, 72, 255), outline=OUTLINE, width=6)
    d.ellipse([cx + 2, cy - 42, cx + 36, cy - 4], fill=(245, 58, 72, 255), outline=OUTLINE, width=6)
    d.ellipse([cx - 26, cy - 34, cx - 14, cy - 22], fill=(255, 225, 225, 240))
    d.ellipse([cx + 12, cy - 34, cx + 24, cy - 22], fill=(255, 225, 225, 240))
    save_downscaled(img, path, 128)


def gen_goblin_raider(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    draw_shadow(d, s, cx, int(s * 0.84), int(s * 0.28), int(s * 0.09))
    # Pointy ears
    d.polygon([(cx - 42, cy - 28), (cx - 96, cy - 52), (cx - 48, cy - 4)], fill=(125, 210, 68, 255), outline=OUTLINE)
    d.polygon([(cx + 42, cy - 28), (cx + 96, cy - 52), (cx + 48, cy - 4)], fill=(125, 210, 68, 255), outline=OUTLINE)
    # Tunic body
    d.rounded_rectangle([cx - 40, cy + 8, cx + 40, cy + 78], radius=16, fill=(138, 86, 48, 255), outline=OUTLINE, width=8)
    d.rectangle([cx - 40, cy + 38, cx + 40, cy + 54], fill=(64, 46, 36, 255), outline=OUTLINE, width=4)
    # Head
    d.ellipse([cx - 46, cy - 64, cx + 46, cy + 16], fill=(125, 210, 68, 255), outline=OUTLINE, width=8)
    # Fierce yellow eyes
    d.ellipse([cx - 28, cy - 34, cx - 8, cy - 12], fill=(255, 232, 60, 255), outline=OUTLINE, width=5)
    d.ellipse([cx + 8, cy - 34, cx + 28, cy - 12], fill=(255, 232, 60, 255), outline=OUTLINE, width=5)
    d.ellipse([cx - 21, cy - 26, cx - 14, cy - 19], fill=OUTLINE)
    d.ellipse([cx + 15, cy - 26, cx + 22, cy - 19], fill=OUTLINE)
    # Toothy grin
    d.arc([cx - 22, cy - 8, cx + 22, cy + 12], 0, 180, fill=OUTLINE, width=6)
    # Jagged dagger in right hand
    d.polygon([(cx + 46, cy + 28), (cx + 96, cy - 22), (cx + 78, cy + 44)], fill=(215, 228, 240, 255), outline=OUTLINE)
    d.line([(cx + 42, cy + 32), (cx + 62, cy + 46)], fill=(120, 74, 34, 255), width=12)
    save_downscaled(img, path, 128)


def gen_goblin_slinger(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    draw_shadow(d, s, cx, int(s * 0.84), int(s * 0.28), int(s * 0.09))
    # Hooded cloak
    d.rounded_rectangle([cx - 44, cy + 4, cx + 44, cy + 80], radius=18, fill=(84, 118, 62, 255), outline=OUTLINE, width=8)
    d.polygon([(cx - 56, cy - 10), (cx, cy - 84), (cx + 56, cy - 10)], fill=(70, 98, 52, 255), outline=OUTLINE)
    # Face peeking out
    d.ellipse([cx - 36, cy - 48, cx + 36, cy + 14], fill=(138, 218, 78, 255), outline=OUTLINE, width=7)
    d.ellipse([cx - 22, cy - 24, cx - 6, cy - 8], fill=(255, 195, 50, 255), outline=OUTLINE, width=4)
    d.ellipse([cx + 6, cy - 24, cx + 22, cy - 8], fill=(255, 195, 50, 255), outline=OUTLINE, width=4)
    # Slingshot / shortbow on right
    d.arc([cx + 26, cy - 46, cx + 92, cy + 56], -70, 70, fill=(172, 112, 52, 255), width=12)
    d.line([(cx + 58, cy - 42), (cx + 58, cy + 50)], fill=(235, 235, 220, 255), width=4)
    d.ellipse([cx + 56, cy - 6, cx + 76, cy + 14], fill=(255, 130, 50, 255), outline=OUTLINE, width=4)
    save_downscaled(img, path, 128)


def gen_orc_warrior(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    draw_shadow(d, s, cx, int(s * 0.86), int(s * 0.34), int(s * 0.10))
    # Broad muscular torso
    d.rounded_rectangle([cx - 56, cy - 6, cx + 56, cy + 80], radius=22, fill=(76, 134, 62, 255), outline=OUTLINE, width=9)
    # Leather cross-strap + shoulder pauldron
    d.line([(cx - 48, cy + 4), (cx + 48, cy + 72)], fill=(122, 68, 38, 255), width=14)
    d.ellipse([cx - 72, cy - 16, cx - 28, cy + 28], fill=(135, 146, 160, 255), outline=OUTLINE, width=7)
    # Orc head + underbite tusks
    d.rounded_rectangle([cx - 44, cy - 72, cx + 44, cy + 12], radius=24, fill=(88, 154, 70, 255), outline=OUTLINE, width=8)
    d.ellipse([cx - 26, cy - 42, cx - 8, cy - 24], fill=(255, 76, 56, 255), outline=OUTLINE, width=5)
    d.ellipse([cx + 8, cy - 42, cx + 26, cy - 24], fill=(255, 76, 56, 255), outline=OUTLINE, width=5)
    # Tusks
    d.polygon([(cx - 24, cy + 6), (cx - 16, cy - 16), (cx - 8, cy + 6)], fill=(248, 244, 224, 255), outline=OUTLINE)
    d.polygon([(cx + 8, cy + 6), (cx + 16, cy - 16), (cx + 24, cy + 6)], fill=(248, 244, 224, 255), outline=OUTLINE)
    # Heavy Battle Axe
    d.line([(cx + 60, cy - 60), (cx + 60, cy + 68)], fill=(126, 78, 38, 255), width=12)
    d.polygon([(cx + 58, cy - 58), (cx + 104, cy - 72), (cx + 106, cy - 14), (cx + 58, cy - 24)], fill=(195, 210, 224, 255), outline=OUTLINE)
    save_downscaled(img, path, 128)


def gen_orc_tank(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    draw_shadow(d, s, cx, int(s * 0.87), int(s * 0.38), int(s * 0.11))
    # Armored juggernaut body
    d.rounded_rectangle([cx - 66, cy - 20, cx + 66, cy + 84], radius=24, fill=(84, 96, 114, 255), outline=OUTLINE, width=9)
    # Horned steel helm
    d.ellipse([cx - 48, cy - 76, cx + 48, cy + 8], fill=(112, 126, 146, 255), outline=OUTLINE, width=8)
    d.polygon([(cx - 42, cy - 54), (cx - 82, cy - 88), (cx - 32, cy - 30)], fill=(235, 228, 200, 255), outline=OUTLINE)
    d.polygon([(cx + 42, cy - 54), (cx + 82, cy - 88), (cx + 32, cy - 30)], fill=(235, 228, 200, 255), outline=OUTLINE)
    # Glowing visor eyes
    d.rectangle([cx - 32, cy - 38, cx + 32, cy - 18], fill=(24, 28, 38, 255), outline=OUTLINE, width=4)
    d.ellipse([cx - 24, cy - 34, cx - 10, cy - 22], fill=(255, 195, 45, 255))
    d.ellipse([cx + 10, cy - 34, cx + 24, cy - 22], fill=(255, 195, 45, 255))
    # Massive front Tower Shield
    d.rounded_rectangle([cx - 86, cy - 12, cx - 8, cy + 86], radius=16, fill=(148, 162, 182, 255), outline=OUTLINE, width=9)
    d.rounded_rectangle([cx - 72, cy + 4, cx - 22, cy + 70], radius=10, fill=(215, 166, 48, 255), outline=OUTLINE, width=6)
    save_downscaled(img, path, 128)


def gen_orc_warlord(path):
    img, d, s = make_canvas(192)
    cx, cy = s // 2, s // 2
    draw_shadow(d, s, cx, int(s * 0.87), int(s * 0.36), int(s * 0.10))
    # Crimson cape + massive spiky armor
    d.polygon([(cx - 105, cy - 20), (cx + 105, cy - 20), (cx + 130, cy + 120), (cx - 130, cy + 120)], fill=(158, 28, 42, 255), outline=OUTLINE)
    d.rounded_rectangle([cx - 86, cy - 24, cx + 86, cy + 116], radius=30, fill=(68, 128, 58, 255), outline=OUTLINE, width=11)
    # Spiked crimson-gold pauldrons
    d.ellipse([cx - 126, cy - 42, cx - 44, cy + 36], fill=(196, 44, 48, 255), outline=OUTLINE, width=10)
    d.ellipse([cx + 44, cy - 42, cx + 126, cy + 36], fill=(196, 44, 48, 255), outline=OUTLINE, width=10)
    # Crowned Warlord Head
    d.rounded_rectangle([cx - 64, cy - 112, cx + 64, cy + 10], radius=30, fill=(84, 152, 68, 255), outline=OUTLINE, width=10)
    # Golden war crown & giant tusks
    d.polygon([(cx - 56, cy - 92), (cx - 42, cy - 146), (cx - 12, cy - 106), (cx, cy - 156), (cx + 12, cy - 106), (cx + 42, cy - 146), (cx + 56, cy - 92)], fill=(250, 198, 48, 255), outline=OUTLINE)
    d.ellipse([cx - 38, cy - 66, cx - 12, cy - 40], fill=(255, 65, 42, 255), outline=OUTLINE, width=6)
    d.ellipse([cx + 12, cy - 66, cx + 38, cy - 40], fill=(255, 65, 42, 255), outline=OUTLINE, width=6)
    d.polygon([(cx - 38, cy + 6), (cx - 24, cy - 30), (cx - 10, cy + 6)], fill=(255, 250, 232, 255), outline=OUTLINE)
    d.polygon([(cx + 10, cy + 6), (cx + 24, cy - 30), (cx + 38, cy + 6)], fill=(255, 250, 232, 255), outline=OUTLINE)
    # Blazing war cleaver
    d.polygon([(cx + 88, cy - 120), (cx + 158, cy - 92), (cx + 148, cy + 34), (cx + 84, cy + 16)], fill=(255, 118, 42, 255), outline=OUTLINE)
    d.polygon([(cx + 96, cy - 102), (cx + 140, cy - 82), (cx + 132, cy + 14), (cx + 94, cy + 4)], fill=(255, 224, 102, 255))
    save_downscaled(img, path, 192)


def gen_elf_archer(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    draw_shadow(d, s, cx, int(s * 0.84), int(s * 0.26), int(s * 0.08))
    # Emerald ranger cloak
    d.rounded_rectangle([cx - 36, cy + 2, cx + 36, cy + 80], radius=16, fill=(32, 118, 86, 255), outline=OUTLINE, width=8)
    # Long elf ears
    d.polygon([(cx - 34, cy - 30), (cx - 82, cy - 48), (cx - 36, cy - 10)], fill=(198, 178, 226, 255), outline=OUTLINE)
    d.polygon([(cx + 34, cy - 30), (cx + 82, cy - 48), (cx + 36, cy - 10)], fill=(198, 178, 226, 255), outline=OUTLINE)
    # Pale lilac dark-elf head + silver hair
    d.ellipse([cx - 38, cy - 66, cx + 38, cy + 10], fill=(198, 178, 226, 255), outline=OUTLINE, width=8)
    d.pieslice([cx - 42, cy - 76, cx + 42, cy - 8], 180, 360, fill=(230, 238, 250, 255), outline=OUTLINE, width=7)
    # Glowing emerald eyes
    d.ellipse([cx - 22, cy - 34, cx - 8, cy - 20], fill=(64, 255, 168, 255), outline=OUTLINE, width=4)
    d.ellipse([cx + 8, cy - 34, cx + 22, cy - 20], fill=(64, 255, 168, 255), outline=OUTLINE, width=4)
    # Glowing emerald longbow
    d.arc([cx + 24, cy - 64, cx + 94, cy + 68], -75, 75, fill=(64, 245, 165, 255), width=11)
    d.line([(cx + 58, cy - 60), (cx + 58, cy + 64)], fill=(220, 255, 240, 255), width=4)
    save_downscaled(img, path, 128)


def gen_elf_mage(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    draw_shadow(d, s, cx, int(s * 0.85), int(s * 0.28), int(s * 0.09))
    # Violet arcane robe
    d.polygon([(cx - 42, cy - 2), (cx + 42, cy - 2), (cx + 54, cy + 84), (cx - 54, cy + 84)], fill=(104, 46, 178, 255), outline=OUTLINE)
    d.line([(cx, cy + 4), (cx, cy + 80)], fill=(250, 206, 72, 255), width=10)
    # Elf ears + hood + glowing magenta eyes
    d.polygon([(cx - 34, cy - 30), (cx - 78, cy - 44), (cx - 34, cy - 12)], fill=(192, 176, 224, 255), outline=OUTLINE)
    d.polygon([(cx + 34, cy - 30), (cx + 78, cy - 44), (cx + 34, cy - 12)], fill=(192, 176, 224, 255), outline=OUTLINE)
    d.ellipse([cx - 38, cy - 66, cx + 38, cy + 8], fill=(192, 176, 224, 255), outline=OUTLINE, width=8)
    d.polygon([(cx - 48, cy - 44), (cx, cy - 96), (cx + 48, cy - 44)], fill=(86, 36, 156, 255), outline=OUTLINE)
    d.ellipse([cx - 22, cy - 34, cx - 8, cy - 20], fill=(242, 78, 255, 255), outline=OUTLINE, width=4)
    d.ellipse([cx + 8, cy - 34, cx + 22, cy - 20], fill=(242, 78, 255, 255), outline=OUTLINE, width=4)
    # Rune Staff with glowing crystal orb
    d.line([(cx + 68, cy - 50), (cx + 68, cy + 82)], fill=(180, 146, 86, 255), width=10)
    d.ellipse([cx + 46, cy - 86, cx + 90, cy - 42], fill=(215, 76, 255, 255), outline=OUTLINE, width=6)
    d.ellipse([cx + 58, cy - 76, cx + 72, cy - 62], fill=(255, 232, 255, 240))
    save_downscaled(img, path, 128)


def gen_poison_flower(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    draw_shadow(d, s, cx, int(s * 0.84), int(s * 0.34), int(s * 0.10))
    # Vine stem + toxic leaves
    d.ellipse([cx - 72, cy + 32, cx - 4, cy + 78], fill=(48, 168, 72, 255), outline=OUTLINE, width=7)
    d.ellipse([cx + 4, cy + 32, cx + 72, cy + 78], fill=(48, 168, 72, 255), outline=OUTLINE, width=7)
    d.rounded_rectangle([cx - 14, cy + 4, cx + 14, cy + 68], radius=8, fill=(56, 186, 78, 255), outline=OUTLINE, width=7)
    # 5 menacing magenta/violet petals
    for i in range(5):
        ang = (i * 2.0 * math.pi / 5.0) - math.pi / 2.0
        px = cx + int(math.cos(ang) * 44)
        py = (cy - 18) + int(math.sin(ang) * 44)
        d.ellipse([px - 32, py - 32, px + 32, py + 32], fill=(168, 52, 212, 255), outline=OUTLINE, width=7)
        d.ellipse([px - 12, py - 12, px + 12, py + 12], fill=(132, 255, 86, 255))
    # Center glowing toxic maw
    d.ellipse([cx - 34, cy - 52, cx + 34, cy + 16], fill=(96, 238, 68, 255), outline=OUTLINE, width=8)
    d.ellipse([cx - 18, cy - 36, cx + 18, cy], fill=(28, 64, 34, 255), outline=OUTLINE, width=5)
    d.ellipse([cx - 20, cy - 42, cx - 6, cy - 28], fill=(255, 240, 82, 255), outline=OUTLINE, width=4)
    d.ellipse([cx + 6, cy - 42, cx + 20, cy - 28], fill=(255, 240, 82, 255), outline=OUTLINE, width=4)
    save_downscaled(img, path, 128)


def gen_enemy_bolt(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    d.ellipse([cx - 46, cy - 46, cx + 46, cy + 46], fill=(255, 130, 48, 120))
    d.ellipse([cx - 32, cy - 32, cx + 32, cy + 32], fill=(255, 168, 64, 255), outline=OUTLINE, width=8)
    d.ellipse([cx - 14, cy - 18, cx + 2, cy - 2], fill=(255, 244, 198, 255))
    save_downscaled(img, path, 128)


def gen_enemy_arrow(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    # Points +X
    d.line([(cx - 76, cy), (cx + 56, cy)], fill=(86, 255, 168, 255), width=16)
    d.polygon([(cx + 34, cy - 34), (cx + 96, cy), (cx + 34, cy + 34)], fill=(120, 255, 196, 255), outline=OUTLINE)
    d.polygon([(cx - 88, cy - 26), (cx - 48, cy), (cx - 88, cy + 26)], fill=(42, 186, 120, 255), outline=OUTLINE)
    save_downscaled(img, path, 128)


def gen_enemy_arcane(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    d.ellipse([cx - 64, cy - 64, cx + 64, cy + 64], fill=(192, 62, 255, 110))
    d.ellipse([cx - 40, cy - 40, cx + 40, cy + 40], fill=(218, 92, 255, 255), outline=OUTLINE, width=8)
    d.ellipse([cx - 18, cy - 18, cx + 18, cy + 18], fill=(255, 232, 255, 255))
    save_downscaled(img, path, 128)


def gen_poison_puddle(path):
    img, d, s = make_canvas(256)
    cx, cy = s // 2, s // 2
    d.ellipse([28, 28, s - 28, s - 28], fill=(72, 224, 62, 95), outline=(146, 255, 88, 220), width=14)
    d.ellipse([68, 68, s - 68, s - 68], fill=(112, 245, 76, 125))
    for bx, by, br in [(-74, -46, 24), (62, -62, 18), (78, 48, 28), (-56, 70, 20), (12, -16, 16)]:
        d.ellipse([cx + bx - br, cy + by - br, cx + bx + br, cy + by + br], fill=(176, 255, 118, 210), outline=(42, 124, 38, 220), width=5)
    save_downscaled(img, path, 256)


def gen_unlimited_icon(path):
    img, d, s = make_canvas(128)
    cx, cy = s // 2, s // 2
    d.rounded_rectangle([16, 16, s - 16, s - 16], radius=36, fill=(44, 24, 82, 255), outline=(255, 198, 56, 255), width=10)
    # Infinity symbol
    d.ellipse([cx - 78, cy - 36, cx - 2, cy + 36], outline=(92, 242, 255, 255), width=18)
    d.ellipse([cx + 2, cy - 36, cx + 78, cy + 36], outline=(255, 198, 56, 255), width=18)
    save_downscaled(img, path, 128)


def main():
    jobs = [
        (gen_fly, os.path.join(GAMEPLAY_DIR, "spr_enemy_fly.png")),
        (gen_goblin_raider, os.path.join(GAMEPLAY_DIR, "spr_enemy_goblin.png")),
        (gen_goblin_slinger, os.path.join(GAMEPLAY_DIR, "spr_enemy_goblin_slinger.png")),
        (gen_orc_warrior, os.path.join(GAMEPLAY_DIR, "spr_enemy_orc_warrior.png")),
        (gen_orc_tank, os.path.join(GAMEPLAY_DIR, "spr_enemy_orc_tank.png")),
        (gen_orc_warlord, os.path.join(GAMEPLAY_DIR, "spr_enemy_orc_warlord.png")),
        (gen_elf_archer, os.path.join(GAMEPLAY_DIR, "spr_enemy_elf_archer.png")),
        (gen_elf_mage, os.path.join(GAMEPLAY_DIR, "spr_enemy_elf_mage.png")),
        (gen_poison_flower, os.path.join(GAMEPLAY_DIR, "spr_enemy_poison_flower.png")),
        (gen_enemy_bolt, os.path.join(GAMEPLAY_DIR, "spr_eproj_bolt.png")),
        (gen_enemy_arrow, os.path.join(GAMEPLAY_DIR, "spr_eproj_arrow.png")),
        (gen_enemy_arcane, os.path.join(GAMEPLAY_DIR, "spr_eproj_arcane.png")),
        (gen_poison_puddle, os.path.join(GAMEPLAY_DIR, "spr_eproj_poison_puddle.png")),
        (gen_unlimited_icon, os.path.join(META_DIR, "icon_unlimited.png")),
    ]
    for fn, out_path in jobs:
        fn(out_path)
        assert os.path.exists(out_path) and os.path.getsize(out_path) > 0, f"Missing {out_path}"
    print(f"Generated {len(jobs)} enemy/hazard/unlimited sprites successfully.")


if __name__ == "__main__":
    main()
