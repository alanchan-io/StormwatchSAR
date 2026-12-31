from PIL import Image, ImageFilter
import numpy as np, os

OUT = r"C:\Users\alanc\.gemini\antigravity\scratch\StormwatchSAR_Unity\Assets\Resources\Textures\lighthouse"
os.makedirs(OUT, exist_ok=True)
W, H = 1024, 2048
rng = np.random.default_rng(20261231)

# coordinate grids: v = 0 bottom, 1 top (flip so PIL row 0 is top)
y_idx = np.arange(H)[:, None]
x_idx = np.arange(W)[None, :]
v = 1.0 - y_idx / (H - 1.0)          # bottom -> top
u = x_idx / (W - 1.0)

def smooth_noise(w, h, seed):
    r = np.random.default_rng(seed)
    base = r.random((h, w)).astype(np.float32)
    img = Image.fromarray((base * 255).astype(np.uint8)).resize((W, H), Image.BICUBIC)
    return np.asarray(img).astype(np.float32) / 255.0

n1 = smooth_noise(16, 32, 1)
n2 = smooth_noise(64, 128, 2)
n3 = smooth_noise(256, 512, 3)
grain = rng.random((H, W)).astype(np.float32)

# Horizontal bands (5 bands): white, red, white, red, white
bands = np.floor(v * 5.0).astype(np.int32)
bands = np.clip(bands, 0, 4)
is_red = (bands % 2) == 1  # band 1,3 red -> white at bottom, red, white, red, white at top

white_col = np.array([0.92, 0.90, 0.85], dtype=np.float32)
red_col = np.array([0.72, 0.16, 0.12], dtype=np.float32)
albedo = np.where(is_red[..., None], red_col[None, None, :], white_col[None, None, :]).astype(np.float32)
albedo = np.ascontiguousarray(np.broadcast_to(albedo, (H, W, 3))).copy()

# Large-scale paint mottling / sun fade
mott = (n1 * 0.6 + n2 * 0.3 + n3 * 0.1)
albedo *= (0.88 + 0.18 * mott)[..., None]

# Plate seams & rivets (structural steel)
cols = 12.0
col_f = u * cols
col_id = np.floor(col_f).astype(np.int32)
col_local = col_f - col_id
row_f = v * 28.0
row_id = np.floor(row_f).astype(np.int32)
row_local = row_f - row_id
vseam = np.exp(-((col_local - 0.0) / 0.010) ** 2) + np.exp(-((col_local - 1.0) / 0.010) ** 2)
hseam = np.exp(-((row_local - 0.0) / 0.018) ** 2) + np.exp(-((row_local - 1.0) / 0.018) ** 2)
seam = np.clip(vseam + hseam, 0, 1)
# rivets along seams
rv_u = np.abs(col_local - 0.045)
rv_v = np.abs(((row_f * 2.0) % 1.0) - 0.5)
rivet = (np.exp(-(rv_u / 0.010) ** 2) * np.exp(-(rv_v / 0.085) ** 2) * (col_local < 0.09))
rv2 = np.abs(((col_f * 2.0) % 1.0) - 0.5)
hv = np.abs(row_local - 0.06)
rivet2 = (np.exp(-(rv2 / 0.035) ** 2) * np.exp(-(hv / 0.011) ** 2) * (row_local < 0.12))
rivet = np.clip(rivet + rivet2, 0, 1)

# Weathering: vertical rust/dirt streaks descending from band edges & seams
streak_seed = smooth_noise(140, 6, 7)
streak_fine = smooth_noise(320, 12, 8)
streak_v = np.clip((streak_seed - 0.52) * 2.4, 0, 1) * np.clip((streak_fine - 0.35) * 2.0, 0, 1)
# modulate descending from top of each band
band_local = v * 5.0 - np.floor(v * 5.0)
top_bias = np.clip(1.0 - band_local * 1.8, 0, 1) * 0.7 + 0.3
vertical_grime = streak_v * top_bias * 0.55
albedo = albedo * (1.0 - vertical_grime[..., None] * 0.45) + np.array([0.42, 0.24, 0.12], dtype=np.float32)[None, None, :] * vertical_grime[..., None] * 0.42

# Rain/sea salt whitening near top & bottom
salt = np.clip((n2 - 0.45) * 1.5, 0, 1) * (np.clip((v - 0.72) / 0.28, 0, 1) * 0.5 + 0.12)
albedo = albedo * (1 - salt[..., None] * 0.25) + 0.86 * salt[..., None] * 0.25

# Green algae / damp tide line at base
algae = np.clip((0.085 - v) / 0.085, 0, 1) ** 1.4 * (0.55 + 0.6 * n2)
albedo = albedo * (1 - algae[..., None] * 0.78) + np.array([0.13, 0.20, 0.11], dtype=np.float32)[None, None, :] * algae[..., None] * 0.78

# Paint chips exposing primer/rust (sparse)
chips = np.clip((n3 - 0.80) * 10.0, 0, 1) * np.clip((n2 - 0.5) * 2.0, 0, 1) * 0.55
albedo = albedo * (1 - chips[..., None]) + np.array([0.33, 0.24, 0.17], dtype=np.float32)[None, None, :] * chips[..., None]

# Seam darkening
albedo *= (1.0 - seam[..., None] * 0.42)
albedo += rivet[..., None] * 0.045
albedo += (grain[..., None] - 0.5) * 0.035
albedo = np.clip(albedo, 0, 1)
Image.fromarray((albedo * 255).astype(np.uint8)).save(os.path.join(OUT, "albedo.jpg"), quality=94)

# Height -> Normal
height = 0.55 + rivet * 0.35 - seam * 0.40 + (n3 - 0.5) * 0.10 + (n2 - 0.5) * 0.05 - chips * 0.18 + algae * 0.05
height = np.clip(height, 0, 1).astype(np.float32)
gx = np.zeros_like(height); gy = np.zeros_like(height)
gx[:, 1:-1] = (height[:, 2:] - height[:, :-2]) * 0.5
gy[1:-1, :] = (height[2:, :] - height[:-2, :]) * 0.5
strength = 6.0
nx = -gx * strength
ny = gy * strength  # image y down; normal map green convention (OpenGL/Unity flips green): keep standard Unity (y up)
nz = np.ones_like(height)
ln = np.sqrt(nx * nx + ny * ny + nz * nz)
nrm = np.stack([(nx / ln) * 0.5 + 0.5, (ny / ln) * 0.5 + 0.5, (nz / ln) * 0.5 + 0.5], axis=-1)
Image.fromarray((np.clip(nrm, 0, 1) * 255).astype(np.uint8)).save(os.path.join(OUT, "normal.jpg"), quality=95)

# ARM: R=AO, G=roughness, B=metallic
ao = np.clip(1.0 - seam * 0.45 - vertical_grime * 0.25 - algae * 0.15, 0, 1)
rough = np.clip(0.46 + vertical_grime * 0.32 + salt * 0.20 + chips * 0.25 + (mott - 0.5) * 0.12 + algae * 0.3, 0, 1)
metal = np.clip(0.10 + seam * 0.1, 0, 1) * (1 - algae) * (1 - vertical_grime * 0.6)
arm = np.stack([ao, rough, metal], axis=-1)
Image.fromarray((np.clip(arm, 0, 1) * 255).astype(np.uint8)).save(os.path.join(OUT, "arm.jpg"), quality=95)
print("generated lighthouse textures", albedo.shape)
