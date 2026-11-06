"""Writes Golden/<suite>/NAME.asm and NAME.wookie from a Wookie run (goldens/NAME.mem)."""
import os, shutil, sys
import wk
S = wk.S
G = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), "tests", "HC11Sim.Tests", "Golden")
def write(suite, name, src_asm, mode="FullMemory", extra=(), stop=None):
    os.makedirs(f"{G}/{suite}", exist_ok=True)
    shutil.copy(src_asm, f"{G}/{suite}/{name}.asm")
    lines = open(f"{S}/goldens/{name}.mem").read().split("\n")
    out = [f"# {name}.asm run to STOP in Wookie 2.3.6; memory read from Wookie's Memory window.",
           f"mode {mode}"] + list(extra)
    if stop: out.append(f"stop {stop}")
    out.append(f"memory {lines[0]}")
    out += [l for l in lines[1:] if l.strip()]
    open(f"{G}/{suite}/{name}.wookie", "w").write("\n".join(out) + "\n")
if __name__ == "__main__":
    suite, folder = sys.argv[1], sys.argv[2]
    for name in sys.argv[3:]:
        write(suite, name, f"{folder}/{name}.asm")
