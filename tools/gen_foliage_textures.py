"""Generates high-resolution alpha-cutout foliage cards (spruce/fir boughs, coastal grass,
shrub sprays) plus matching tangent-space normal maps for Stormwatch SAR's photoreal forest."""
import os
import math
import random
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = r"C:\Users\alanc\.gemini\antigravity\scratch\StormwatchSAR_Unity\Assets\Resources\Textures\foliage"
os.makedirs(ROOT, exist_ok=True)


def bezier(p0, p1, p2, t):
    u = 1.0 - t
    return (u * u * p0[0] + 2 * u * t * p1[0] + t * t * p2[0],
            u * u * p0[1] + 2 * u * t * p1[1] + t * t * p2[1])


def downsample_rgba_premultiplied(img, out_size):
    a = np.asarray(img, dtype=np.float32) / 255.0
    rgb = a[:, :, :3] * a[:, :, 3:4]
    out = []
    for c in range(3):
        ch = Image.fromarray(np.clip(rgb[:, :, c] * 255.0, 0, 255).astype(np.uint8), "L").resize(out_size, Image.LANCZOS)
        out.append(np.asarray(ch, dtype=np.float32) / 255.0)
    al = Image.fromarray(np.clip(a[:, :, 3] * 255.0, 0, 255).astype(np.uint8), "L").resize(out_size, Image.LANCZOS)
    alpha = np.asarray(al, dtype=np.float32) / 255.0
    rgb_out = np.stack(out, axis=-1)
    rgb_out = np.where(alpha[:, :, None] > 1e-4, rgb_out / np.maximum(alpha[:, :, None], 1e-4), 0.0)
    final = np.dstack([np.clip(rgb_out, 0, 1), np.clip(alpha, 0, 1)])
    return Image.fromarray((final * 255.0 + 0.5).astype(np.uint8), "RGBA")


def make_normal_from_image(img, strength=3.2, blur_radius=1.4):
    """Derives a tangent-space normal map from alpha coverage + luminance shading."""
    rgba = np.asarray(img, dtype=np.float32) / 255.0
    lum = 0.2126 * rgba[:, :, 0] + 0.7152 * rgba[:, :, 1] + 0.0722 * rgba[:, :, 2]
    h = rgba[:, :, 3] * 0.55 + lum * rgba[:, :, 3] * 0.45
    h_img = Image.fromarray(np.clip(h * 255.0, 0, 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(blur_radius))
    h = np.asarray(h_img, dtype=np.float32) / 255.0
    gx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * 0.5 * strength
    nx = -gx
    ny = gy
    nz = np.ones_like(h)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    rgb = np.stack([nx / ln * 0.5 + 0.5, ny / ln * 0.5 + 0.5, nz / ln * 0.5 + 0.5], axis=-1)
    return Image.fromarray((np.clip(rgb, 0, 1) * 255.0 + 0.5).astype(np.uint8), "RGB")


def mix_col(a, b, t):
    return (int(a[0] + (b[0] - a[0]) * t), int(a[1] + (b[1] - a[1]) * t), int(a[2] + (b[2] - a[2]) * t))


def draw_needle_spray(draw, x0, y0, ang, length, rng, width_px, palette, density=1.0, droop=0.18):
    """Draws a single conifer sub-branch: thin brown twig + dense radial needles on both sides."""
    ss_x = math.cos(ang)
    ss_y = math.sin(ang)
    # twig curve (slight droop toward tip)
    segs = 5
    pts = []
    for i in range(segs + 1):
        t = i / segs
        px = x0 + ss_x * length * t
        py = y0 + ss_y * length * t + droop * length * t * t
        pts.append((px, py))
    twig_col = (58, 44, 30, 255)
    for i in range(segs):
        w = max(1, int(width_px * (1.0 - 0.55 * i / segs)))
        draw.line([pts[i], pts[i + 1]], fill=twig_col, width=w)

    # needles along sub-branch
    n_needles = int(length / (4.2 * width_px) * density)
    n_needles = max(12, min(260, n_needles))
    for k in range(n_needles):
        t = rng.random()
        # interpolate along twig
        fi = t * segs
        i0 = min(segs - 1, int(fi))
        ft = fi - i0
        bx = pts[i0][0] + (pts[i0 + 1][0] - pts[i0][0]) * ft
        by = pts[i0][1] + (pts[i0 + 1][1] - pts[i0][1]) * ft
        side = -1 if (k % 2 == 0) else 1
        # needles fan forward strongly on conifers
        n_ang = ang + side * (0.62 + rng.random() * 0.62) + (rng.random() - 0.5) * 0.22
        n_len = (0.20 + 0.26 * rng.random()) * length * (1.0 - 0.25 * t) + 10.0 * width_px * 0.35
        # layered palette: darker deeper inside
        depth_pick = rng.random()
        if depth_pick < 0.30:
            col = palette["deep"]
        elif depth_pick < 0.68:
            col = palette["mid"]
        elif depth_pick < 0.90:
            col = palette["light"]
        else:
            col = palette["hi"]
        col = mix_col(col, (rng.randint(-8, 8), rng.randint(-8, 8), rng.randint(-8, 8)), 0.0)
        # curved needle (2 segments)
        mx = bx + math.cos(n_ang) * n_len * 0.55
        my = by + math.sin(n_ang) * n_len * 0.55 + n_len * 0.06
        ex = bx + math.cos(n_ang + side * 0.10) * n_len
        ey = by + math.sin(n_ang + side * 0.10) * n_len + n_len * 0.15
        w = max(1, int(width_px * (1.25 - 0.75 * rng.random())))
        a = 255 if depth_pick > 0.12 else 225
        draw.line([(bx, by), (mx, my)], fill=(col[0], col[1], col[2], a), width=w)
        draw.line([(mx, my), (ex, ey)], fill=(col[0], col[1], col[2], a), width=max(1, w - 1))


def gen_spruce_branch(out_name, seed, style="spruce"):
    SS = 2
    W, H = 1024 * SS, 512 * SS
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img, "RGBA")
    rng = random.Random(seed)
    pal = {
        "deep": (18, 38, 25),
        "mid": (34, 62, 35),
        "light": (58, 92, 45),
        "hi": (92, 122, 60),
    }
    if style == "fir":
        pal = {
            "deep": (16, 36, 28),
            "mid": (30, 58, 40),
            "light": (50, 86, 52),
            "hi": (82, 114, 66),
        }
    # main stem centerline from left-middle to right with drooping arc
    base_x, base_y = 28 * SS, int(H * 0.42)
    tip_x, tip_y = W - 34 * SS, int(H * 0.60)
    ctrl_x, ctrl_y = int(W * 0.52), int(H * 0.44)
    # main stem twig
    prev = (base_x, base_y)
    for i in range(1, 13):
        t = i / 12.0
        p = bezier((base_x, base_y), (ctrl_x, ctrl_y), (tip_x, tip_y), t)
        w = int(SS * (10 - 6.5 * t))
        draw.line([prev, p], fill=(62, 46, 31, 255), width=max(2, w))
        prev = p

    # sub-branches alternating sides along the stem, shorter toward tip
    n_subs = 46 if style == "spruce" else 42
    for k in range(n_subs):
        t = 0.06 + 0.92 * (k / (n_subs - 1.0))
        stem = bezier((base_x, base_y), (ctrl_x, ctrl_y), (tip_x, tip_y), t)
        side = 1 if (k % 2 == 0) else -1
        # sub-branch length peaks mid-late and tapers at tip
        taper = math.pow(max(0.0, 1.0 - t * 0.78), 0.72) * (0.62 + 0.38 * math.sin(math.pi * min(1.0, t * 1.5)))
        L = (300 if style == "spruce" else 340) * SS * (0.42 + 0.58 * taper) * (0.86 + rng.random() * 0.28)
        # angle relative to main direction: splay outward
        ang = side * (0.60 + 0.28 * rng.random() - 0.14 * t) + 0.05
        # in image coords, y grows downward; side +1 = down (front), -1 = up (back)
        draw_needle_spray(draw, stem[0], stem[1], ang, L, rng, SS, pal, density=1.05, droop=0.20)
        # occasional secondary fork
        if rng.random() < 0.55 and t < 0.86:
            ang2 = ang + side * (0.38 + rng.random() * 0.25)
            draw_needle_spray(draw, stem[0] + math.cos(ang) * L * 0.30, stem[1] + math.sin(ang) * L * 0.30,
                              ang2, L * (0.48 + rng.random() * 0.16), rng, SS, pal, density=1.0, droop=0.16)

    # needles hugging main stem, plus tip fan
    for k in range(70):
        t = rng.random() * 0.96
        stem = bezier((base_x, base_y), (ctrl_x, ctrl_y), (tip_x, tip_y), t)
        side = 1 if k % 2 == 0 else -1
        ang = side * (0.75 + rng.random() * 0.45)
        draw_needle_spray(draw, stem[0], stem[1], ang, (42 + 46 * rng.random()) * SS, rng, max(1, SS - 1), pal, density=1.2, droop=0.25)
    # terminal tip spray
    draw_needle_spray(draw, tip_x - 12 * SS, tip_y - 4 * SS, -0.12, 70 * SS, rng, SS, pal, density=1.4, droop=0.1)

    final = downsample_rgba_premultiplied(img, (1024, 512))
    final.save(os.path.join(ROOT, out_name + ".png"))
    nrm = make_normal_from_image(final, strength=3.6, blur_radius=1.3)
    nrm.save(os.path.join(ROOT, out_name + "_normal.png"))
    cov = (np.asarray(final)[:, :, 3] > 64).mean()
    print(f"generated {out_name}.png coverage={cov:.2f}")


def gen_grass_tuft(out_name, seed):
    SS = 2
    W, H = 512 * SS, 512 * SS
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img, "RGBA")
    rng = random.Random(seed)
    blades = 120
    palettes = [
        (48, 82, 38), (66, 102, 44), (88, 120, 52), (112, 132, 62),
        (92, 102, 52), (130, 128, 74), (58, 88, 40), (74, 108, 46),
    ]
    for i in range(blades):
        base_x = W * (0.5 + (rng.random() - 0.5) * 0.34)
        base_y = H - 4 * SS
        # fan outward; taller blades near center
        spread = (base_x / W - 0.5) * 2.0
        lean = spread * 1.15 + (rng.random() - 0.5) * 0.85
        height = H * (0.34 + 0.54 * rng.random()) * (1.0 - 0.25 * abs(spread))
        tip_x = base_x + math.sin(lean) * height * 0.62 + (rng.random() - 0.5) * 40 * SS
        tip_y = base_y - math.cos(lean) * height
        ctrl_x = base_x + math.sin(lean * 0.45) * height * 0.30
        ctrl_y = base_y - height * 0.55
        col = palettes[rng.randrange(len(palettes))]
        shade = 0.72 + 0.55 * rng.random()
        # darker toward base
        base_col = (int(col[0] * 0.55), int(col[1] * 0.6), int(col[2] * 0.5), 255)
        tip_col = (int(min(255, col[0] * shade)), int(min(255, col[1] * shade)), int(min(255, col[2] * shade)), 255)
        w0 = (7 + rng.random() * 6) * SS
        segs = 10
        prev = (base_x, base_y)
        for s in range(1, segs + 1):
            t = s / segs
            p = bezier((base_x, base_y), (ctrl_x, ctrl_y), (tip_x, tip_y), t)
            w = max(1, int(w0 * (1.0 - t * 0.92)))
            c = mix_col(base_col, tip_col, t)
            draw.line([prev, p], fill=c, width=w)
            prev = p
        # occasional seed head
        if rng.random() < 0.12:
            sx, sy = tip_x, tip_y
            for j in range(10):
                ox = (rng.random() - 0.5) * 16 * SS
                oy = j * 4.5 * SS
                draw.ellipse([sx + ox - 3 * SS, sy + oy - 4 * SS, sx + ox + 3 * SS, sy + oy + 4 * SS],
                             fill=(126, 112, 68, 235))
    final = downsample_rgba_premultiplied(img, (512, 512))
    final.save(os.path.join(ROOT, out_name + ".png"))
    nrm = make_normal_from_image(final, strength=2.6, blur_radius=1.0)
    nrm.save(os.path.join(ROOT, out_name + "_normal.png"))
    print(f"generated {out_name}.png coverage={(np.asarray(final)[:,:,3]>64).mean():.2f}")


def gen_shrub(out_name, seed):
    SS = 2
    W, H = 512 * SS, 512 * SS
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img, "RGBA")
    rng = random.Random(seed)
    # multiple woody stems fanning from bottom-center with small rounded leaves
    n_stems = 9
    leaf_palette = [(34, 64, 32), (46, 78, 38), (62, 96, 44), (80, 112, 52), (96, 118, 50), (54, 72, 34)]
    for s in range(n_stems):
        base_x = W * (0.5 + (rng.random() - 0.5) * 0.24)
        base_y = H - 6 * SS
        ang = -math.pi / 2 + (base_x / W - 0.5) * 1.5 + (rng.random() - 0.5) * 0.5
        length = H * (0.42 + 0.46 * rng.random())
        tip = (base_x + math.cos(ang) * length, base_y + math.sin(ang) * length)
        ctrl = (base_x + math.cos(ang) * length * 0.45 + (rng.random() - 0.5) * 40 * SS,
                base_y + math.sin(ang) * length * 0.55)
        # twig
        prev = (base_x, base_y)
        pts = []
        for i in range(1, 13):
            t = i / 12.0
            p = bezier((base_x, base_y), ctrl, tip, t)
            draw.line([prev, p], fill=(58, 44, 30, 255), width=max(2, int(SS * (5 - 3.5 * t))))
            prev = p
            pts.append(p)
        # leaves along twig
        n_leaves = int(46 + rng.random() * 34)
        for k in range(n_leaves):
            t = 0.10 + 0.9 * rng.random()
            fi = t * (len(pts) - 1)
            i0 = int(min(len(pts) - 2, fi)); ft = fi - i0
            bx = pts[i0][0] + (pts[i0 + 1][0] - pts[i0][0]) * ft
            by = pts[i0][1] + (pts[i0 + 1][1] - pts[i0][1]) * ft
            side = 1 if k % 2 == 0 else -1
            la = ang + side * (0.55 + rng.random() * 0.8)
            ll = (16 + rng.random() * 20) * SS * (1.0 - 0.35 * t)
            lw = ll * (0.34 + rng.random() * 0.16)
            cx = bx + math.cos(la) * ll * 0.5
            cy = by + math.sin(la) * ll * 0.5
            col = leaf_palette[rng.randrange(len(leaf_palette))]
            shade = 0.75 + 0.5 * rng.random()
            lc = (min(255, int(col[0] * shade)), min(255, int(col[1] * shade)), min(255, int(col[2] * shade)), 255)
            # rotated ellipse leaf polygon
            dx, dy = math.cos(la), math.sin(la)
            px, py = -dy, dx
            poly = []
            for q in range(10):
                th = q / 10.0 * 2 * math.pi
                rx = math.cos(th) * ll * 0.5
                ry = math.sin(th) * lw * 0.5
                poly.append((cx + dx * rx + px * ry, cy + dy * rx + py * ry))
            draw.polygon(poly, fill=lc)
            # central vein highlight
            draw.line([(bx, by), (bx + dx * ll, by + dy * ll)], fill=(int(lc[0] * 1.18), int(lc[1] * 1.18), int(lc[2] * 1.12), 255), width=max(1, SS // 2))
    final = downsample_rgba_premultiplied(img, (512, 512))
    final.save(os.path.join(ROOT, out_name + ".png"))
    nrm = make_normal_from_image(final, strength=2.8, blur_radius=1.1)
    nrm.save(os.path.join(ROOT, out_name + "_normal.png"))
    print(f"generated {out_name}.png coverage={(np.asarray(final)[:,:,3]>64).mean():.2f}")


if __name__ == "__main__":
    gen_spruce_branch("spruce_branch", 1207, "spruce")
    gen_spruce_branch("fir_branch", 4411, "fir")
    gen_grass_tuft("grass_tuft", 88)
    gen_shrub("shrub_branch", 303)
    print("FOLIAGE DONE")
