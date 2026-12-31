import os, sys, struct, subprocess, shutil, time

PROJ = r"C:\Users\alanc\.gemini\antigravity\scratch\StormwatchSAR_Unity"
SRC = os.path.join(PROJ, "Builds", "StormwatchSAR")
ONEFILE = r"C:\Users\alanc\.gemini\antigravity\scratch\StormwatchSAR_OneFile"
STUB_SRC = os.path.join(PROJ, "tools", "onefile", "Launcher.cs")
STUB_EXE = os.path.join(ONEFILE, "stub.exe")
OUT_EXE = os.path.join(ONEFILE, "StormwatchSAR_OneFile.exe")
ICON = os.path.join(PROJ, "Assets", "AppIcon.ico")
CSC = r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

print("[1/3] Compiling launcher stub...")
cmd = [CSC, "/nologo", "/target:winexe", "/optimize+", "/utf8output", "/codepage:65001", "/r:System.Windows.Forms.dll", "/r:System.dll",
       f"/win32icon:{ICON}", f"/out:{STUB_EXE}", STUB_SRC]
r = subprocess.run(cmd, capture_output=True, text=True)
if r.returncode != 0:
    print(r.stdout, r.stderr)
    sys.exit(1)

print("[2/3] Collecting payload...")
files = []
for root, dirs, fnames in os.walk(SRC):
    # skip Unity debug symbols folder if present
    dirs[:] = [d for d in dirs if not d.startswith("BackUpThisFolder")]
    for fn in fnames:
        if fn.lower().endswith(".pdb"):
            continue
        full = os.path.join(root, fn)
        rel = os.path.relpath(full, SRC).replace("\\", "/")
        files.append((rel, full, os.path.getsize(full)))
files.sort(key=lambda x: x[0])
total = sum(f[2] for f in files)
print(f"  files={len(files)} payload={total/1048576:.1f} MB")

print("[3/3] Writing single-file EXE...")
stub = open(STUB_EXE, "rb").read()
manifest = "\n".join(f"{rel}\t{size}" for rel, full, size in files).encode("utf-8")
payload_start = len(stub)
tmp = OUT_EXE + ".tmp"
with open(tmp, "wb") as out:
    out.write(stub)
    written = 0
    for rel, full, size in files:
        with open(full, "rb") as f:
            while True:
                buf = f.read(1 << 20)
                if not buf:
                    break
                out.write(buf)
                written += len(buf)
    assert written == total, (written, total)
    manifest_offset = out.tell()
    out.write(manifest)
    manifest_len = len(manifest)
    out.write(b"SWPACK02")
    out.write(struct.pack("<qqq", payload_start, manifest_offset, manifest_len))
out_size = os.path.getsize(tmp)
os.replace(tmp, OUT_EXE)
print(f"  wrote {OUT_EXE} ({out_size/1048576:.1f} MB)")

