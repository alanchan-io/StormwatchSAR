import os, wave, numpy as np, miniaudio
DL = r"C:\Users\alanc\.gemini\antigravity\scratch\StormwatchSAR_Unity\tools\audio_dl"
OUT = r"C:\Users\alanc\.gemini\antigravity\scratch\StormwatchSAR_Unity\Assets\Resources\Audio"
SR = 44100

def load(sid):
    dec = miniaudio.decode_file(os.path.join(DL, f"{sid}.mp3"), output_format=miniaudio.SampleFormat.SIGNED16, nchannels=2, sample_rate=SR)
    a = np.frombuffer(dec.samples, dtype=np.int16).astype(np.float32) / 32768.0
    return a.reshape(-1, 2)

def seg(sid, start, dur, fade, target_rms):
    a = load(sid)
    s0 = int(start * SR)
    n_out = int(dur * SR); n_f = int(fade * SR)
    raw = a[s0:s0 + n_out + n_f].copy()
    out = raw[:n_out].copy()
    t = np.linspace(0, np.pi / 2, n_f, dtype=np.float32)
    out[:n_f] = raw[:n_f] * np.sin(t)[:, None] + raw[n_out:n_out + n_f] * np.cos(t)[:, None]
    out -= out.mean(axis=0, keepdims=True)
    rms = float(np.sqrt(np.mean(out**2)))
    return out * (target_rms / max(rms, 1e-6))

def save(name, a, target_rms=0.13):
    a = a - a.mean(axis=0, keepdims=True)
    rms = float(np.sqrt(np.mean(a**2)))
    a *= target_rms / max(rms, 1e-6)
    pk = float(np.max(np.abs(a)))
    if pk > 0.95:
        a *= 0.95 / pk
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((np.clip(a, -0.98, 0.98) * 32767).astype(np.int16).tobytes())
    m = a.mean(axis=1); sr = SR
    spec = np.abs(np.fft.rfft(m[:min(len(m), sr * 20)])); fr = np.fft.rfftfreq(min(len(m), sr * 20), 1 / sr); e = spec**2; tot = e.sum()
    low = e[fr < 300].sum() / tot; mid = e[(fr >= 300) & (fr < 2500)].sum() / tot; high = e[fr >= 2500].sum() / tot
    w2 = sr; env = [round(float(np.sqrt((m[i*w2:(i+1)*w2]**2).mean())), 3) for i in range(len(m)//w2)]
    crest = float(np.abs(m).max() / (np.sqrt((m**2).mean()) + 1e-9))
    print(f"{name}.wav dur={len(a)/sr:.1f}s rms={np.sqrt((a**2).mean()):.3f} peak={np.abs(a).max():.2f} crest={crest:.2f} low={low*100:.0f}% mid={mid*100:.0f}% high={high*100:.0f}% env1s={env[:24]}")

# Rich ocean surf: breaking waves (384359) + deep rolling Elba ocean swells (828668, 81% low end)
# + beach surf rumble (426076), chosen for regular 5-7s wave swell cycles.
a = seg("384359", 25.5, 30.0, 2.0, 0.095)
b = seg("828668", 0.0, 29.5, 2.0, 0.085)
c = seg("426076", 20.0, 30.0, 2.0, 0.065)
n = min(len(a), len(b), len(c))
a = a[:n]; b = b[:n]; c = c[:n]
ocean = a * 0.68 + b * 0.80 + c * 0.55
save("ocean_loop", ocean, 0.15)

# Storm surf: heavy storm breakers (867645) + deep roaring beach surf (426076) for gale force waves
c = seg("867645", 30.0, 30.0, 2.2, 0.10)
d = seg("426076", 40.0, 30.0, 2.0, 0.09)
storm = c * 0.75 + d * 0.75
save("storm_sea_loop", storm, 0.17)

# Gentle wave wash layer reused? keep existing rain/wind/engine/wake/winch untouched.
print("done ocean + storm loops")
