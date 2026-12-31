"""Generates a bespoke 2048x1024 photoreal PBR texture set for the SAR 104 rescue vessel hull
(multi-panel painted marine aluminium with rivets, seams, reflective band, hull lettering,
waterline boot-top, antifouling bottom, salt streaks and scuffs) + matching normal & ARM maps."""
import os
import math
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = r"C:\Users\alanc\.gemini\antigravity\scratch\StormwatchSAR_Unity\Assets\Resources\Textures"
OUT = os.path.join(ROOT, "rescue_hull")
os.makedirs(OUT, exist_ok=True)
W, H = 2048, 1024
rng = np.random.default_rng(20261231)

# ---------- helpers ----------
def fbm(h, w, seed, octaves=4, base=4):
    r = np.random.default_rng(seed)
    acc = np.zeros((h, w), np.float32)
    amp = 1.0; tot = 0.0
    for o in range(octaves):
        gh = base * (2 ** o) + 1; gw = base * (2 ** o) + 1
        g = r.random((gh, gw)).astype(np.float32)
        im = Image.fromarray((g * 255).astype(np.uint8), "L").resize((w, h), Image.BICUBIC)
        acc += np.asarray(im, np.float32) / 255.0 * amp
        tot += amp; amp *= 0.5
    return acc / tot

def to_img(arr):
    return Image.fromarray(np.clip(arr * 255.0 + 0.5, 0, 255).astype(np.uint8))

def load_font(cands, size):
    for c in cands:
        if os.path.exists(c):
            try:
                return ImageFont.truetype(c, size)
            except Exception:
                pass
    return ImageFont.load_default()

# ---------- base paint masks in numpy (row 0 = TOP = v=1) ----------
y_norm = (1.0 - (np.arange(H, dtype=np.float32) + 0.5) / H)[:, None]  # v from bottom(0) to top(1)
x_norm = (np.arange(W, dtype=np.float32) / W)[None, :]
yy = np.broadcast_to(y_norm, (H, W))
xx = np.broadcast_to(x_norm, (H, W))

C_ORANGE = np.array([232, 86, 18], np.float32) / 255.0
C_ORANGE_D = np.array([196, 66, 12], np.float32) / 255.0
C_NAVY = np.array([16, 38, 62], np.float32) / 255.0
C_WHITE = np.array([236, 240, 242], np.float32) / 255.0
C_BOTTOM = np.array([26, 32, 40], np.float32) / 255.0

rgb = np.zeros((H, W, 3), np.float32)
# main orange hull
rgb[:] = C_ORANGE
# subtle vertical tone gradient (slightly darker toward waterline)
grad = 0.88 + 0.14 * np.clip((yy - 0.25) / 0.55, 0, 1)
rgb *= grad[..., None]

# ---- panel plates: vertical seams at these u positions, per-panel tint ----
seams_u = [0.035, 0.155, 0.275, 0.395, 0.515, 0.635, 0.755, 0.865, 0.965]
panel_tint = np.ones((H, W), np.float32)
for i in range(len(seams_u) - 1):
    u0, u1 = seams_u[i], seams_u[i + 1]
    m = (xx >= u0) & (xx < u1)
    r = np.random.default_rng(100 + i)
    t = 1.0 + (r.random() - 0.5) * 0.06
    panel_tint[m] *= t
rgb *= panel_tint[..., None]

# ---- bottom antifouling & waterline boot top & sheer strake ----
def band(v0, v1):
    return np.clip((yy - v0) * H / 2.0 + 0.5, 0, 1) * np.clip((v1 - yy) * H / 2.0 + 0.5, 0, 1)

m_bottom = band(0.0, 0.215)
m_boot = band(0.215, 0.285)
m_sheer_navy = band(0.755, 0.805)
m_cap_orange = band(0.805, 1.0)
rgb = rgb * (1 - m_bottom[..., None]) + C_BOTTOM * m_bottom[..., None]
rgb = rgb * (1 - m_boot[..., None]) + C_NAVY * m_boot[..., None]
rgb = rgb * (1 - m_sheer_navy[..., None]) + C_NAVY * m_sheer_navy[..., None]
rgb = rgb * (1 - m_cap_orange[..., None]) + (C_ORANGE_D * 0.92) * m_cap_orange[..., None]

# white reflective band (with thin navy edge lines) across hull side
m_stripe = band(0.63, 0.673)
m_stripe_line = band(0.622, 0.632) + band(0.671, 0.681)
rgb = rgb * (1 - 0.30 * np.clip(m_stripe_line, 0, 1)[..., None])
rgb = rgb * (1 - m_stripe[..., None]) + C_WHITE * m_stripe[..., None]
# white pinstripes on boot top and sheer navy
for v0, v1 in [(0.272, 0.279), (0.792, 0.798)]:
    mm = band(v0, v1)
    rgb = rgb * (1 - mm[..., None]) + C_WHITE * 0.92 * mm[..., None]

# ---- large noise variation, dirt, salt, scuffs ----
n_big = fbm(H, W, 11, 4, 3)
n_mid = fbm(H, W, 12, 4, 8)
n_fine = fbm(H, W, 13, 3, 48)
# paint orange peel & mottling
rgb *= (0.92 + 0.14 * n_big[..., None]) * (0.97 + 0.05 * n_mid[..., None])

# salt / grime streaks running downward from seams & stripe
streak = np.zeros((H, W), np.float32)
r2 = np.random.default_rng(77)
for _ in range(90):
    sx = int(r2.random() * W)
    sy = int((0.30 + 0.55 * r2.random()) * H)
    length = int((40 + 260 * r2.random() ** 2))
    wid = int(2 + 10 * r2.random() ** 2)
    strength = 0.05 + 0.13 * r2.random()
    x0 = max(0, sx - wid); x1 = min(W, sx + wid)
    y1 = min(H, sy + length)
    prof = np.linspace(strength, 0.0, max(1, y1 - sy), dtype=np.float32)[:, None]
    xs = np.arange(x0, x1)
    gx = np.exp(-((xs - sx) / max(1.0, wid * 0.55)) ** 2)
    streak[sy:y1, x0:x1] += prof * gx[None, :] * (0.6 + 0.6 * n_mid[sy:y1, x0:x1])
streak = np.clip(streak, 0, 1)
# salt whitening & grime darkening
rgb = rgb * (1 - 0.25 * streak[..., None]) + np.array([0.72, 0.74, 0.74]) * (0.30 * streak[..., None])

# waterline algae & brown grime band
scum = band(0.19, 0.29) * np.clip(0.25 + 1.1 * (n_mid - 0.35), 0, 1)
rgb = rgb * (1 - 0.55 * scum[..., None]) + np.array([0.13, 0.15, 0.12]) * (0.55 * scum[..., None])
# bottom paint mottling / scratches
rgb = rgb * (1 - (0.35 * m_bottom)[..., None]) + (C_BOTTOM * (0.65 + 0.65 * n_fine[..., None])) * (0.35 * m_bottom[..., None])
# rust/primer tiny patches near boot top
rust = np.clip((n_mid - 0.66) * 6.0, 0, 1) * band(0.20, 0.40)
rgb = rgb * (1 - 0.4 * rust[..., None]) + np.array([0.42, 0.22, 0.10]) * (0.4 * rust[..., None])

# scuffs & scratches
sc = Image.new("L", (W, H), 0)
sd = ImageDraw.Draw(sc)
for _ in range(150):
    x0 = r2.random() * W; y0 = (0.25 + 0.7 * r2.random()) * H
    ang = (r2.random() - 0.5) * 0.9 + (0.0 if r2.random() < 0.5 else math.pi * 0.06)
    ln = 12 + r2.random() ** 2 * 130
    sd.line([(x0, y0), (x0 + math.cos(ang) * ln, y0 + math.sin(ang) * ln)],
            fill=int(40 + r2.random() * 120), width=1 if r2.random() < 0.8 else 2)
sc_arr = np.asarray(sc.filter(ImageFilter.GaussianBlur(0.5)), np.float32) / 255.0
rgb = np.clip(rgb + sc_arr[..., None] * 0.18 * (1 - m_bottom[..., None] * 0.5), 0, 1)
# dark scratches
sc2 = Image.new("L", (W, H), 0)
sd2 = ImageDraw.Draw(sc2)
for _ in range(90):
    x0 = r2.random() * W; y0 = (0.22 + 0.75 * r2.random()) * H
    ang = (r2.random() - 0.5) * 0.5
    ln = 8 + r2.random() ** 2 * 70
    sd2.line([(x0, y0), (x0 + math.cos(ang) * ln, y0 + math.sin(ang) * ln)], fill=int(60 + r2.random() * 100), width=1)
sc2_arr = np.asarray(sc2.filter(ImageFilter.GaussianBlur(0.5)), np.float32) / 255.0
rgb *= (1 - 0.28 * sc2_arr[..., None])

# ---------- lettering & graphics via PIL at 2x supersample ----------
SS = 2
overlay = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
od = ImageDraw.Draw(overlay)

def v_to_py(v):
    return int((1.0 - v) * H * SS)
def u_to_px(u):
    return int(u * W * SS)

f_big = load_font([r"C:\Windows\Fonts\ariblk.ttf", r"C:\Windows\Fonts\impact.ttf", r"C:\Windows\Fonts\arialbd.ttf"], 250 * SS)
f_zh = load_font([r"C:\Windows\Fonts\msjhbd.ttc", r"C:\Windows\Fonts\msyhbd.ttc", r"C:\Windows\Fonts\arialbd.ttf"], 104 * SS)
f_en = load_font([r"C:\Windows\Fonts\arialbd.ttf", r"C:\Windows\Fonts\arial.ttf"], 48 * SS)

def draw_text_outlined(draw, xy, text, font, fill, outline=(10, 22, 36, 210), ow=4):
    x, y = xy
    for dx in range(-ow, ow + 1, max(1, ow // 2)):
        for dy in range(-ow, ow + 1, max(1, ow // 2)):
            if dx == 0 and dy == 0:
                continue
            draw.text((x + dx, y + dy), text, font=font, fill=outline)
    draw.text((x, y), text, font=font, fill=fill)

# Big "104" centered around u=0.56..0.68, v center ~0.47 (between boot stripe and white band)
big = "104"
bb = od.textbbox((0, 0), big, font=f_big)
bw, bh = bb[2] - bb[0], bb[3] - bb[1]
bx = u_to_px(0.575) - bb[0]
by = v_to_py(0.545) - bb[1]
draw_text_outlined(od, (bx, by), big, f_big, (244, 247, 250, 255), (172, 52, 8, 220), 5 * SS)
# 海巡搜救 to the left
zh = "海巡搜救"
zb = od.textbbox((0, 0), zh, font=f_zh)
zx = u_to_px(0.305) - zb[0]
zy = v_to_py(0.54) - zb[1]
draw_text_outlined(od, (zx, zy), zh, f_zh, (244, 247, 250, 255), (172, 52, 8, 220), 3 * SS)
# COAST GUARD · SAR RESCUE below
en = "COAST GUARD  ·  SAR RESCUE"
eb = od.textbbox((0, 0), en, font=f_en)
ex = u_to_px(0.309) - eb[0]
ey = v_to_py(0.40) - eb[1]
draw_text_outlined(od, (ex, ey), en, f_en, (244, 247, 250, 255), (160, 48, 6, 220), 2 * SS)
# small white cross/stripe emblem in navy block near bow
od.rectangle([u_to_px(0.855), v_to_py(0.60), u_to_px(0.925), v_to_py(0.36)], fill=(236, 240, 242, 235))
od.rectangle([u_to_px(0.862), v_to_py(0.58), u_to_px(0.918), v_to_py(0.38)], outline=(18, 44, 76, 255), width=3 * SS)
# orange rescue cross inside emblem
hx = int(0.890 * W * SS); hy = int((1.0 - 0.48) * H * SS)
od.rectangle([hx - 30 * SS, hy - 8 * SS, hx + 30 * SS, hy + 8 * SS], fill=(232, 86, 18, 255))
od.rectangle([hx - 8 * SS, hy - 30 * SS, hx + 8 * SS, hy + 30 * SS], fill=(232, 86, 18, 255))

# downscale overlay premultiplied and composite
ov = np.asarray(overlay.resize((W, H), Image.LANCZOS), np.float32) / 255.0
# (overlay resize premultiply issue minimal for opaque text)
a_ov = ov[:, :, 3:4]
# slight weathering on lettering: break up with noise
a_ov = a_ov * np.clip(0.80 + 0.25 * n_fine[..., None], 0, 1)
rgb = rgb * (1 - a_ov) + ov[:, :, :3] * a_ov
rgb = np.clip(rgb, 0, 1)

# subtle spray-paint edge noise
rgb *= (0.985 + 0.03 * n_fine[..., None])
albedo = to_img(rgb)
albedo.save(os.path.join(OUT, "albedo.jpg"), quality=95, subsampling=0)

# ---------- height field -> normal map ----------
height = np.zeros((H, W), np.float32)
# panel seams (vertical) recessed
seam_mask = np.zeros((H, W), np.float32)
for su in seams_u:
    d = np.abs(xx - su) * W
    seam_mask = np.maximum(seam_mask, np.clip(1.0 - d / 3.2, 0, 1))
# horizontal seams at boot/sheer/chine
for sv in [0.215, 0.285, 0.34, 0.63, 0.673, 0.755, 0.805]:
    d = np.abs(yy - sv) * H
    seam_mask = np.maximum(seam_mask, np.clip(1.0 - d / 2.8, 0, 1))
# rivets along vertical & horizontal seams
h_im = Image.new("F", (W, H), 0.0)
hd = ImageDraw.Draw(h_im)
for su in seams_u:
    for side in (-1, 1):
        x = su * W + side * 13
        for y in range(26, H - 20, 30):
            r = 3.4
            hd.ellipse([x - r, y - r, x + r, y + r], fill=1.0)
for sv in [0.215, 0.285, 0.34, 0.63, 0.673, 0.755, 0.805]:
    y = (1 - sv) * H
    for side in (-1, 1):
        yy0 = y + side * 12
        for x in range(18, W - 14, 30):
            r = 3.2
            hd.ellipse([x - r, yy0 - r, x + r, yy0 + r], fill=1.0)
rivet = np.asarray(Image.fromarray(np.clip(np.asarray(h_im, np.float32) * 255.0, 0, 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(1.1)), np.float32) / 255.0
height = -0.55 * np.asarray(Image.fromarray((seam_mask * 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(1.0)), np.float32) / 255.0
height += 0.75 * rivet
height += 0.10 * (n_fine - 0.5) + 0.16 * (n_mid - 0.5)
# incorporate dab of real metal_plate normal detail (from Poly Haven) as fine surface relief
mp_n_path = os.path.join(ROOT, "metal_plate", "normal.jpg")
if os.path.exists(mp_n_path):
    mp = Image.open(mp_n_path).convert("RGB").resize((1024, 512), Image.LANCZOS)
    tiled = Image.new("RGB", (W, H))
    for ix in (0, 1024):
        for iy in (0, 512):
            tiled.paste(mp, (ix, iy))
    ma = np.asarray(tiled, np.float32) / 255.0 * 2.0 - 1.0
    # add its height-ish gradient contribution via x/y slopes directly later
    mp_slopes = (ma[:, :, 0], ma[:, :, 1])
else:
    mp_slopes = (np.zeros((H, W), np.float32), np.zeros((H, W), np.float32))

h_enc = np.clip(height * 0.25 + 0.5, 0, 1)
h_img = Image.fromarray((h_enc * 255.0).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(0.6))
height = np.asarray(h_img, np.float32) / 255.0 * 4.0 - 2.0
gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * 5.2
gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * 5.2
# add subtle real metal micro-relief
gx += mp_slopes[0] * 0.16 * (1 - m_bottom * 0.5)
gy += mp_slopes[1] * 0.16 * (1 - m_bottom * 0.5)
nx = -gx
ny = gy  # OpenGL +Y up (image y down -> negate? Unity normal map +Y is up in texture space; our gy computed with y down, so ny = gy works same convention as sheet)
nz = np.ones_like(nx)
ln = np.sqrt(nx * nx + ny * ny + nz * nz)
nrm = np.stack([nx / ln * 0.5 + 0.5, ny / ln * 0.5 + 0.5, nz / ln * 0.5 + 0.5], axis=-1)
to_img(nrm).save(os.path.join(OUT, "normal.jpg"), quality=94, subsampling=0)

# ---------- ARM map (R=AO, G=Roughness, B=Metallic) ----------
ao = np.ones((H, W), np.float32)
ao -= 0.45 * np.clip(np.asarray(Image.fromarray((seam_mask * 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(1.5)), np.float32) / 255.0, 0, 1)
ao -= 0.25 * np.clip(rivet * 1.2, 0, 1) * 0.0  # rivets bright not dark
ao -= 0.10 * scum
ao += 0.06 * (n_fine - 0.5)
ao = np.clip(ao, 0.35, 1.0)

rough = np.full((H, W), 0.36, np.float32)  # glossy marine polyurethane paint
rough += 0.10 * (n_mid - 0.5) + 0.06 * (n_fine - 0.5)
rough += 0.22 * streak + 0.20 * scum + 0.14 * sc_arr + 0.10 * sc2_arr
rough += 0.26 * seam_mask
rough = np.where(m_bottom > 0.5, 0.68 + 0.15 * (n_mid - 0.5), rough)
rough = np.where((m_stripe > 0.5) | (m_boot > 0.5) | (m_sheer_navy > 0.5), rough * 0.92, rough)
rough = np.clip(rough, 0.16, 0.92)

metal = np.full((H, W), 0.02, np.float32)
metal += 0.22 * np.clip(rivet * 1.5, 0, 1) + 0.18 * seam_mask
metal = np.clip(metal, 0, 1)

arm = np.stack([ao, rough, metal], axis=-1)
to_img(arm).save(os.path.join(OUT, "arm.jpg"), quality=93, subsampling=0)
print("generated rescue_hull albedo/normal/arm", W, H)
