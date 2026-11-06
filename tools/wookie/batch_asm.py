import os, sys, time, wk
out = f"{wk.S}/results/asm"
os.makedirs(out, exist_ok=True)
files = sorted(f for f in os.listdir(wk.TESTS) if f.endswith(".asm") and not f.startswith("~"))
if len(sys.argv) > 1: files = sys.argv[1:]
for f in files:
    stem = f[:-4]
    wk.load(f)
    for p in ("~tmp.lst", "~tmp.s19"):
        if os.path.exists(f"{wk.TESTS}/{p}"): os.remove(f"{wk.TESTS}/{p}")
    v = wk.find("Source Code View")
    wk.activate(v)
    _, x, y, w, h = v
    wk.click(x + w // 2, y + h - 27)
    time.sleep(2.5)
    dialogs = []
    for i in range(3):
        d = None
        for title, info in wk.windows().items():
            if title in ("HCWookie",) or title.startswith("Wookie") or title in ("Error", "Warning"):
                d = (title, info)
        if not d: break
        wk.activate(d[1])
        wk.screenshot(f"asm_{stem}_dialog{i}", d[1])
        dialogs.append(d[0])
        wk.key("Return"); time.sleep(0.7)
    for p, ext in (("~tmp.lst", "lst"), ("~tmp.s19", "s19")):
        src = f"{wk.TESTS}/{p}"
        if os.path.exists(src):
            os.replace(src, f"{out}/{stem}.{ext}")
    print(f, dialogs, flush=True)
