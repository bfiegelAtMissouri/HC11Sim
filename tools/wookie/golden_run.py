"""Runs a generated program in Wookie and saves the result rows: python3 golden_run.py NAME ROWS [seconds] [start]"""
import sys, time, os, wk
name, rows = sys.argv[1], int(sys.argv[2])
seconds = float(sys.argv[3]) if len(sys.argv) > 3 else 20
start = int(sys.argv[4], 16) if len(sys.argv) > 4 else 0x1100
wk.restart(); time.sleep(2); wk.sh("wmctrl -c 'Memory'"); time.sleep(0.5)
wk.set_mode("FullMemory")
wk.assemble_only(name + ".asm")
wk.close_dialogs(name + "_asm")
wk.reset()
wk.start_stop()          # run; the program ends at STOP (no second press, which would run on past STOP)
time.sleep(seconds)
shots = wk.close_dialogs(name)
print("dialogs", shots, flush=True)
data = wk.read_memory(start, rows * 16 + 1, tag=name)
os.makedirs(f"{wk.S}/goldens", exist_ok=True)
open(f"{wk.S}/goldens/{name}.mem", "w").write(f"{start:04X}\n" + "\n".join(
    " ".join(f"{b:02X}" for b in data[i:i + 16]) for i in range(0, len(data), 16)) + "\n")
print(name, "sentinel", hex(data[-1]), flush=True)
wk.sh("wmctrl -c 'Memory'")
