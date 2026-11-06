"""Runs wookie-tests/quirks programs in Wookie and checks their *@ wookie and *@ both lines. Copy the programs to wookie/tests first."""
import re, sys, time, os, wk, mcuread
names = sys.argv[1:]
for name in names:
    src = open(f"{wk.TESTS}/{name}.asm").read()
    exp = [(m.group(1), m.group(2).strip()) for m in re.finditer(r"^\*@\s*(\w+):\s*(.*)$", src, re.M)]
    exp = [e for k, e in exp if k in ("wookie", "both")]
    wk.restart(); time.sleep(2); wk.sh("wmctrl -c 'Memory'")
    wk.set_mode("FullMemory"); wk.assemble_only(name + ".asm"); asm = wk.close_dialogs(name + "_asm")
    s19 = open(f"{wk.TESTS}/~tmp.s19").read() if os.path.exists(f"{wk.TESTS}/~tmp.s19") else ""
    wk.reset(); wk.start_stop(); time.sleep(4)
    shots = wk.close_dialogs(name)
    mcu = wk.find("MCU"); wk.activate(mcu); _, x, y, w, h = mcu; wk.click(x + 40, y + h - 27); time.sleep(0.8)
    mcu = wk.find("MCU"); _, x, y, w, h = mcu
    p = f"{wk.S}/shots/{name}_mcu.png"; wk.sh(f"import -window root -crop {w}x{h}+{x}+{y} +repage '{p}'")
    regs = mcuread.read(p)
    out = []
    for e in exp:
        wds = e.split()
        if wds[0] == "register":
            got = regs[wds[1]]; ok = got == int(wds[2], 16); out.append(f"{'OK ' if ok else 'BAD'} {e} (Wookie {got:X})")
        elif wds[0] == "memory":
            a = int(wds[1], 16); want = [int(v, 16) for v in wds[2:]]
            if a >= 0xC000:
                # assembled bytes: from S19
                img = {}
                for l in s19.split():
                    if l.startswith("S1"):
                        n = int(l[2:4], 16) - 3; ad = int(l[4:8], 16)
                        for k in range(n): img[ad + k] = int(l[8 + 2 * k:10 + 2 * k], 16)
                got = [img.get(a + k, -1) for k in range(len(want))]
            else:
                got = wk.read_memory(a, len(want), tag=name)
                wk.sh("wmctrl -c 'Memory'")
            ok = got == want; out.append(f"{'OK ' if ok else 'BAD'} {e} (Wookie {' '.join('%02X' % g for g in got)})")
        else:
            out.append(f"??  {e} (dialogs: {[os.path.basename(s) for s in asm + shots]})")
    print(name, flush=True)
    for o in out: print("   ", o, flush=True)
