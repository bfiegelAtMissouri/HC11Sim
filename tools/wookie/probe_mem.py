"""python3 probe_mem.py NAME MODE SECONDS START:COUNT ...  -> prints memory (hex) and registers after a run"""
import sys, time, wk, mcuread
name, mode, secs = sys.argv[1], sys.argv[2], float(sys.argv[3])
wk.restart(); time.sleep(2); wk.sh("wmctrl -c 'Memory'")
wk.set_mode(mode); wk.assemble_only(name + ".asm"); a = wk.close_dialogs(name + "_asm")
wk.reset(); wk.start_stop(); time.sleep(secs)
d = wk.close_dialogs(name)
print("dialogs", d, flush=True)       # screenshots of any message boxes
m = wk.find("MCU"); wk.activate(m); _, x, y, w, h = m; wk.click(x + 40, y + h - 27); time.sleep(0.8)
m = wk.find("MCU"); _, x, y, w, h = m
p = f"{wk.S}/shots/{name}_mcu.png"; wk.sh(f"import -window root -crop {w}x{h}+{x}+{y} +repage '{p}'")
try: print("regs", {k: f"{v:X}" for k, v in mcuread.read(p).items()}, flush=True)
except Exception as e: print("regs unreadable", e)
for spec in sys.argv[4:]:
    s, n = spec.split(":"); s = int(s, 16); n = int(n)
    data = wk.read_memory(s, n, tag=name)
    for i in range(0, n, 16): print(f"{s+i:04X}: " + " ".join(f"{b:02X}" for b in data[i:i+16]), flush=True)
    wk.sh("wmctrl -c 'Memory'")
