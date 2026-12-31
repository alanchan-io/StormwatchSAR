"""
Downloads CC0 PBR texture maps (Poly Haven + ambientCG) and 4K pure-sky HDRIs
into Unity Assets/Resources/Textures, and generates seamless ocean ripple
normal maps, foam detail mask, and SAR 104 rescue decal.
"""
import io
import json
import os
import struct
import urllib.request
import zipfile
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = r"C:\Users\alanc\.gemini\antigravity\scratch\StormwatchSAR_Unity\Assets\Resources\Textures"
os.makedirs(ROOT, exist_ok=True)

UA = {"User-Agent": "StormwatchSAR/2.0 (photoreal texture pipeline)"}


def get_json(url):
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=30) as r:
        return json.loads(r.read().decode("utf-8"))


def download(url, dest):
    if os.path.exists(dest) and os.path.getsize(dest) > 1024:
        print("  skip", os.path.basename(dest))
        return
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=120) as r:
        data = r.read()
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    with open(dest, "wb") as f:
        f.write(data)
    print(f"  saved {os.path.basename(dest)} ({len(data)/1024/1024:.2f} MB)")


def fetch_polyhaven_material(asset_id, folder, res="2k"):
    out_dir = os.path.join(ROOT, folder)
    os.makedirs(out_dir, exist_ok=True)
    files = get_json(f"https://api.polyhaven.com/files/{asset_id}")
    mapping = [
        ("Diffuse", "albedo.jpg"),
        ("nor_gl", "normal.jpg"),
        ("arm", "arm.jpg"),
    ]
    for ph_key, out_name in mapping:
        dest = os.path.join(out_dir, out_name)
        if os.path.exists(dest) and os.path.getsize(dest) > 1024:
            print("  skip", folder + "/" + out_name)
            continue
        url = files[ph_key][res]["jpg"]["url"]
        print(f"  downloading {folder}/{out_name} <- {asset_id} {ph_key} {res}")
        download(url, dest)


def write_rgba_normal_from_height(h, strength, dest_path):
    """Convert seamless height array [0..1] to OpenGL tangent normal map PNG."""
    gy, gx = np.gradient(h)
    # Periodic central differences
    gx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * 0.5 * strength
    nx = -gx
    ny = gy  # OpenGL normal +Y up
    nz = np.ones_like(h)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    nx /= ln; ny /= ln; nz /= ln
    rgb = np.stack([(nx * 0.5 + 0.5), (ny * 0.5 + 0.5), (nz * 0.5 + 0.5)], axis=-1)
    im = Image.fromarray(np.clip(rgb * 255.0, 0, 255).astype(np.uint8), "RGB")
    im.save(dest_path)
    print("  generated", os.path.basename(dest_path))


def generate_seamless_fft_height(size, seed, wind_angle_deg, spread, min_wave, max_wave, slope_exp, ripple_amp):
    rng = np.random.default_rng(seed)
    ky = np.fft.fftfreq(size)[:, None]
    kx = np.fft.fftfreq(size)[None, :]
    k = np.sqrt(kx * kx + ky * ky)
    k[0, 0] = 1e-6
    theta = np.arctan2(ky, kx)
    wind = np.deg2rad(wind_angle_deg)
    dtheta = np.arctan2(np.sin(theta - wind), np.cos(theta - wind))
    direction = np.exp(-(dtheta * dtheta) / (2.0 * spread * spread))
    # Band-pass spectrum
    freq = k * size  # cycles per image
    amp = np.exp(-0.5 * ((np.log(np.maximum(freq, 1e-3) / ((min_wave + max_wave) * 0.5))) / 0.55) ** 2)
    # Directional wave power + isotropic short capillary ripples
    power = (direction * 0.82 + 0.18) * amp / np.power(np.maximum(freq, 1.0), slope_exp)
    power[0, 0] = 0.0
    noise = rng.normal(size=(size, size)) + 1j * rng.normal(size=(size, size))
    spec = noise * np.sqrt(power)
    h = np.real(np.fft.ifft2(spec))
    # Add fine capillary details
    h += ripple_amp * np.real(np.fft.ifft2(rng.normal(size=(size, size)) + 1j * rng.normal(size=(size, size))) * np.exp(-(k * size / 60.0) ** 2))
    h = (h - h.min()) / (h.max() - h.min() + 1e-8)
    return h.astype(np.float32)


def generate_water_normals():
    ocean_dir = os.path.join(ROOT, "water")
    os.makedirs(ocean_dir, exist_ok=True)
    if not os.path.exists(os.path.join(ocean_dir, "ocean_normal_a.png")):
        print("Generating seamless FFT ocean normal maps...")
        S = 1024
        h1 = generate_seamless_fft_height(S, 101, 25.0, 0.95, 6.0, 55.0, 1.45, 0.35)
        h2 = generate_seamless_fft_height(S, 202, -35.0, 1.15, 4.0, 34.0, 1.35, 0.55)
        write_rgba_normal_from_height(h1, 7.5, os.path.join(ocean_dir, "ocean_normal_a.png"))
        write_rgba_normal_from_height(h2, 6.5, os.path.join(ocean_dir, "ocean_normal_b.png"))

        # Seamless lacy foam breakup pattern (grayscale)
        # Use ridged FFT noise to create whitecap veins
        hf = generate_seamless_fft_height(S, 303, 15.0, 1.8, 5.0, 42.0, 1.15, 0.5)
        hf2 = generate_seamless_fft_height(S, 404, -20.0, 1.9, 12.0, 90.0, 1.05, 0.5)
        lace = np.clip(1.0 - np.abs(hf * 2.0 - 1.0), 0, 1) ** 2.3 * 0.62 + np.clip(1.0 - np.abs(hf2 * 2.0 - 1.0), 0, 1) ** 3.0 * 0.55
        lace = (lace - lace.min()) / (lace.max() - lace.min() + 1e-8)
        foam_im = Image.fromarray(np.clip(lace * 255, 0, 255).astype(np.uint8), "L")
        foam_im.save(os.path.join(ocean_dir, "foam_mask.png"))
        print("  generated water normals + foam_mask.png")


def fetch_ambientcg_foam():
    out_dir = os.path.join(ROOT, "foam")
    os.makedirs(out_dir, exist_ok=True)
    if os.path.exists(os.path.join(out_dir, "albedo.jpg")):
        print("  skip foam")
        return
    print("Downloading ambientCG Foam003...")
    url = "https://ambientcg.com/get?file=Foam003_2K-JPG.zip"
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=120) as r:
        zbytes = r.read()
    zf = zipfile.ZipFile(io.BytesIO(zbytes))
    print("  zip entries:", zf.namelist())
    wanted = {}
    for n in zf.namelist():
        nl = n.lower()
        if "color" in nl:
            wanted["albedo.jpg"] = n
        elif "normalgl" in nl:
            wanted["normal.jpg"] = n
        elif "roughness" in nl:
            wanted["roughness.jpg"] = n
        elif "displacement" in nl:
            wanted["height.jpg"] = n
    for out_name, member in wanted.items():
        with open(os.path.join(out_dir, out_name), "wb") as f:
            f.write(zf.read(member))
        print("  extracted foam/" + out_name)


def fetch_hdris():
    sky_dir = os.path.join(ROOT, "sky")
    os.makedirs(sky_dir, exist_ok=True)
    hdris = {
        "sky_dawn.hdr": "qwantani_dawn_puresky",
        "sky_fog.hdr": "kloofendal_overcast_puresky",
        "sky_storm.hdr": "wasteland_clouds_puresky",
    }
    info = {}
    for out_name, hid in hdris.items():
        dest = os.path.join(sky_dir, out_name)
        files = get_json(f"https://api.polyhaven.com/files/{hid}")
        url = files["hdri"]["4k"]["hdr"]["url"]
        print(f"  downloading HDRI {out_name} <- {hid}")
        download(url, dest)
        info[out_name] = analyze_hdr(dest)
    print("HDRI sun analysis:", json.dumps(info, indent=2))
    with open(os.path.join(sky_dir, "hdri_info.json"), "w") as f:
        json.dump(info, f, indent=2)


def read_hdr_rgbe(path):
    with open(path, "rb") as f:
        data = f.read()
    # Radiance HDR header ends after blank line, resolution line is "-Y H +X W"
    idx = 0
    width = height = 0
    while idx < len(data):
        end = data.find(b"\n", idx)
        line = data[idx:end].decode("ascii", errors="ignore").strip()
        idx = end + 1
        if line.startswith("-Y") or line.startswith("+Y"):
            parts = line.split()
            height = int(parts[1])
            width = int(parts[3])
            break
    # Read scanlines (RLE or flat)
    channels = []
    cur = idx
    for y in range(height):
        b0, b1, b2, b3 = data[cur], data[cur + 1], data[cur + 2], data[cur + 3]
        cur += 4
        if b0 == 2 and b1 == 2 and (b2 & 0x80) == 0:
            w = (b2 << 8) | b3
            scan = np.zeros((4, w), dtype=np.uint8)
            for c in range(4):
                x = 0
                while x < w:
                    cnt = data[cur]; cur += 1
                    if cnt > 128:
                        cnt -= 128
                        val = data[cur]; cur += 1
                        scan[c, x:x + cnt] = val
                        x += cnt
                    else:
                        scan[c, x:x + cnt] = np.frombuffer(data, dtype=np.uint8, count=cnt, offset=cur)
                        cur += cnt
                        x += cnt
            channels.append(scan)
        else:
            scan = np.frombuffer(data, dtype=np.uint8, count=width * 4, offset=cur - 4)
            cur += width * 4 - 4
            channels.append(scan.reshape(4, width))
    # channels[y][c][x]
    return channels, width, height


def analyze_hdr(path):
    channels, w, h = read_hdr_rgbe(path)
    # Subsample every 8 rows/cols for speed
    ys = np.arange(0, h, 8)
    xs = np.arange(0, w, 8)
    r = np.array([channels[y][0][xs] for y in ys], dtype=np.float32)
    g = np.array([channels[y][1][xs] for y in ys], dtype=np.float32)
    b = np.array([channels[y][2][xs] for y in ys], dtype=np.float32)
    e = np.array([channels[y][3][xs] for y in ys], dtype=np.float32)
    scale = np.where(e > 0, np.power(2.0, e - 136.0), 0.0)
    R = r * scale; G = g * scale; B = b * scale
    lum = 0.2126 * R + 0.7152 * G + 0.0722 * B
    # Exclude horizon bottom band below elevation -10deg
    elev = (0.5 - ys / h) * 180.0  # top=+90, center=0, bottom=-90
    sky_mask = elev > 2
    lum_sky = np.where(sky_mask[:, None], lum, 0)
    iy, ix = np.unravel_index(np.argmax(lum_sky), lum_sky.shape)
    az = (xs[ix] / w) * 360.0 - 180.0
    el = elev[iy]
    avg_r = float(R[sky_mask].mean()); avg_g = float(G[sky_mask].mean()); avg_b = float(B[sky_mask].mean())
    return {
        "width": w, "height": h,
        "sun_az_deg": round(float(az), 1),
        "sun_el_deg": round(float(el), 1),
        "sun_luminance": round(float(lum_sky[iy, ix]), 1),
        "avg_sky_rgb": [round(avg_r, 2), round(avg_g, 2), round(avg_b, 2)],
    }


def generate_rescue_decal():
    out_dir = os.path.join(ROOT, "decals")
    os.makedirs(out_dir, exist_ok=True)
    dest = os.path.join(out_dir, "rescue_decal.png")
    W, H = 1024, 256
    im = Image.new("RGBA", (W, H), (240, 244, 248, 255))
    d = ImageDraw.Draw(im)
    # Navy block + orange rescue slash
    d.rectangle([0, 0, 300, H], fill=(18, 48, 86, 255))
    d.polygon([(300, 0), (350, 0), (320, H), (270, H)], fill=(246, 98, 30, 255))
    # Subtle border lines
    d.rectangle([0, 0, W - 1, H - 1], outline=(30, 48, 68, 255), width=6)

    def load_font(size, bold=True):
        candidates = [
            r"C:\Windows\Fonts\msjhbd.ttc" if bold else r"C:\Windows\Fonts\msjh.ttc",
            r"C:\Windows\Fonts\NotoSansTC-VF.ttf",
            r"C:\Windows\Fonts\arialbd.ttf",
        ]
        for c in candidates:
            if os.path.exists(c):
                try:
                    return ImageFont.truetype(c, size)
                except Exception:
                    pass
        return ImageFont.load_default()

    f_num = load_font(170, True)
    f_txt = load_font(112, True)
    f_sub = load_font(42, False)
    d.text((34, 34), "104", font=f_num, fill=(248, 250, 252, 255))
    d.text((392, 46), "海巡搜救 SAR", font=f_txt, fill=(16, 38, 64, 255))
    d.text((398, 174), "COAST GUARD · RESCUE UNIT 104", font=f_sub, fill=(38, 68, 98, 255))
    im.save(dest)
    print("  generated decals/rescue_decal.png")


def main():
    materials = [
        ("rock_face_03", "rock_cliff"),
        ("coast_rocks_02", "shore_rock"),
        ("mossy_rock", "mossy_rock"),
        ("leafy_grass", "grass"),
        ("rusty_metal_02", "rust_metal"),
        ("metal_plate", "metal_plate"),
        ("corrugated_iron_02", "corrugated"),
        ("brown_planks_03", "wood_planks"),
        ("anti_slip_concrete", "concrete"),
        ("red_brick_03", "brick"),
        ("rubber_tiles", "rubber"),
    ]
    for pid, folder in materials:
        print(f"=== Poly Haven material: {pid} -> {folder} ===")
        fetch_polyhaven_material(pid, folder)
    fetch_ambientcg_foam()
    generate_water_normals()
    fetch_hdris()
    generate_rescue_decal()
    print("ALL ASSETS READY.")


if __name__ == "__main__":
    main()
