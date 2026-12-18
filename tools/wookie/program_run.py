"""Runs a program in Wookie and writes Golden/programs/NAME.asm and NAME.wookie:
python3 program_run.py <file.asm> [mode] [seconds]
The memory ranges read are those HC11Sim finds in use after running the same program; the registers are read from
Wookie's MCU window."""
import os, re, shutil, subprocess, sys, time, wk, mcuread
REPO = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
G = os.path.join(REPO, "tests", "HC11Sim.Tests", "Golden", "programs")
CLI = os.environ.get("HC11_CLI", os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), "out", "cli", "hc11"))
src = sys.argv[1]
mode = sys.argv[2] if len(sys.argv) > 2 else "FullMemory"
seconds = float(sys.argv[3]) if len(sys.argv) > 3 else 8
name = os.path.splitext(os.path.basename(src))[0]
out = subprocess.run([CLI, "run", src, "--used", "--wookie"] + (["--briefcase"] if mode == "Briefcase" else []), capture_output=True, text=True).stdout
ranges = [tuple(int(x, 16) for x in m) for m in re.findall(r"used ([0-9A-F]{4})-([0-9A-F]{4})", out)]
# merge into 16-byte-aligned blocks
blocks = []
for a, b in ranges:
    a &= 0xFFF0; b |= 0xF
    if blocks and a <= blocks[-1][1] + 1 + 64:
        blocks[-1] = (blocks[-1][0], max(b, blocks[-1][1]))
    else:
        blocks.append((a, b))
shutil.copy(src, f"{wk.TESTS}/{name}.asm")
wk.restart(); time.sleep(2); wk.sh("wmctrl -c 'Memory'"); time.sleep(0.5)
wk.set_mode(mode)
wk.assemble_only(name + ".asm")
wk.close_dialogs(name + "_asm")
wk.reset()
wk.start_stop()          # run to STOP (no second press, which would run on past STOP)
time.sleep(seconds)
shots = wk.close_dialogs(name)
msgs = []
print("dialogs", shots, flush=True)
mcu = wk.find("MCU")
wk.activate(mcu); _, x, y, w, h = mcu
wk.click(x + 40, y + h - 27)   # Update
time.sleep(0.8)
mcu = wk.find("MCU"); _, x, y, w, h = mcu
path = f"{wk.S}/shots/{name}_mcu.png"
wk.sh(f"import -window root -crop {w}x{h}+{x}+{y} +repage '{path}'")
regs = mcuread.read(path)
mem = [(a, wk.read_memory(a, b - a + 1, tag=name)) for a, b in blocks]
os.makedirs(G, exist_ok=True)
shutil.copy(src, f"{G}/{name}.asm")
lines = [f"# {name}.asm run in Wookie 2.3.6 ({mode} mode); registers from the MCU window, memory from the Memory window.",
         f"mode {mode}"]
for r in ("A", "B", "X", "Y", "SP", "PC", "CCR"):
    lines.append(f"register {r} {regs[r]:X}")
for a, data in mem:
    lines.append(f"memory {a:04X}")
    lines += [" ".join(f"{v:02X}" for v in data[i:i + 16]) for i in range(0, len(data), 16)]
open(f"{G}/{name}.wookie", "w").write("\n".join(lines) + "\n")
print(name, regs, [(hex(a), len(d)) for a, d in mem], flush=True)
wk.sh("wmctrl -c 'Memory'")
