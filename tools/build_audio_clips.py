import os, wave, numpy as np, miniaudio

DL = r"C:\Users\alanc\.gemini\antigravity\scratch\StormwatchSAR_Unity\tools\audio_dl"
OUT = r"C:\Users\alanc\.gemini\antigravity\scratch\StormwatchSAR_Unity\Assets\Resources\Audio"
os.makedirs(OUT, exist_ok=True)
SR = 44100

def load(sid):
    p = os.path.join(DL, f"{sid}.mp3")
    dec = miniaudio.decode_file(p, output_format=miniaudio.SampleFormat.SIGNED16, nchannels=2, sample_rate=SR)
    a = np.frombuffer(dec.samples, dtype=np.int16).astype(np.float32) / 32768.0
    return a.reshape(-1, 2)

def save(name, a):
    a = np.clip(a, -0.98, 0.98)
    pcm = (a * 32767.0).astype(np.int16)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    rms = float(np.sqrt(np.mean(a**2)))
    print(f"  {name}.wav  dur={len(a)/SR:.2f}s  rms={rms:.3f} peak={float(np.max(np.abs(a))):.2f}")

def make_loop(name, sid, start, dur, fade, target_rms):
    a = load(sid)
    s0 = int(start * SR)
    seg = a[s0:s0 + int((dur + fade) * SR)].copy()
    n_out = int(dur * SR); n_f = int(fade * SR)
    out = seg[:n_out].copy()
    t = np.linspace(0, np.pi / 2, n_f, dtype=np.float32)
    fin = np.sin(t)[:, None]; fout = np.cos(t)[:, None]
    out[:n_f] = seg[:n_f] * fin + seg[n_out:n_out + n_f] * fout
    rms = float(np.sqrt(np.mean(out**2)))
    # Soft-limit transients so dense ambience reaches its target loudness without harsh clipping
    for _ in range(3):
        out *= target_rms / max(rms, 1e-5)
        out = np.tanh(out * 1.25) / 1.25
        rms = float(np.sqrt(np.mean(out**2)))
    pk = float(np.max(np.abs(out)))
    if pk > 0.95:
        out *= 0.95 / pk
    save(name, out)

def make_shot(name, sid, start, dur, fade_in, fade_out, peak=0.92):
    a = load(sid)
    s0 = int(start * SR)
    seg = a[s0:s0 + int(dur * SR)].copy()
    ni = int(fade_in * SR); no = int(fade_out * SR)
    if ni > 0:
        seg[:ni] *= np.linspace(0, 1, ni, dtype=np.float32)[:, None]
    if no > 0:
        seg[-no:] *= np.linspace(1, 0, no, dtype=np.float32)[:, None]
    # remove DC
    seg -= seg.mean(axis=0, keepdims=True)
    pk = float(np.max(np.abs(seg)))
    if pk > 1e-5:
        seg *= peak / pk
    save(name, seg)

def make_synth(name, fn):
    t = np.arange(int(fn["dur"] * SR), dtype=np.float32) / SR
    if name == "click":
        env = np.exp(-t * 85.0)
        mono = (np.sin(2 * np.pi * 960 * t) * 0.65 + np.sin(2 * np.pi * 1920 * t) * 0.22) * env * 0.55
    else:  # radio_chirp
        hz = np.where(t < 0.07, 1480.0, 1120.0)
        phase = 2 * np.pi * np.cumsum(hz) / SR
        mono = np.sin(phase) * np.clip((fn["dur"] - t) / 0.03, 0, 1) * 0.42
        mono[: int(0.004 * SR)] *= np.linspace(0, 1, int(0.004 * SR))
    save(name, np.stack([mono, mono], axis=1))

print("Building real CC0 audio clips ->", OUT)
make_loop("ocean_loop", "517945", 11.0, 24.0, 1.5, 0.17)
make_loop("storm_sea_loop", "867645", 0.0, 24.0, 1.6, 0.22)
make_loop("rain_loop", "671409", 1.0, 18.0, 0.6, 0.16)
make_loop("wind_loop", "876000", 0.0, 20.0, 1.5, 0.14)
make_loop("gulls_loop", "512099", 0.5, 19.0, 0.8, 0.12)
make_loop("engine_idle_loop", "264864", 5.0, 12.0, 0.35, 0.24)
make_loop("engine_drive_loop", "637744", 6.0, 10.0, 0.35, 0.26)
make_loop("wake_loop", "454201", 10.0, 10.0, 0.5, 0.20)
make_loop("winch_loop", "683806", 2.5, 8.0, 0.4, 0.22)
make_shot("horn", "570906", 14.85, 6.15, 0.20, 1.0, 0.93)
make_shot("horn_echo", "507471", 0.0, 8.2, 0.3, 1.8, 0.80)
make_shot("thunder", "675991", 9.6, 7.5, 0.08, 1.8, 0.92)
make_shot("impact", "674105", 6.85, 2.2, 0.02, 1.3, 0.92)
make_shot("slam", "560886", 0.75, 2.2, 0.02, 1.0, 0.85)
make_shot("flare", "675773", 0.0, 2.4, 0.02, 1.0, 0.88)
make_shot("bell", "498676", 0.0, 4.6, 0.01, 1.2, 0.88)
make_synth("click", {"dur": 0.055})
make_synth("radio_chirp", {"dur": 0.18})
print("Done.")
