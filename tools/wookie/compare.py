"""Compare Wookie's listings and S-records (results/asm) with HC11Sim's for the same sources."""
import os, re, subprocess, sys

S = os.environ.get("WOOKIE_WORK", os.path.expanduser("~/wookie-work"))   # holds wookie/ (wookie.exe, tests/) and wineprefix/
TESTS = f"{S}/wookie/tests"
WK = f"{S}/results/asm"
HC = f"{S}/results/hc"
CLI = os.environ.get("HC11_CLI", os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), "out", "cli", "hc11"))
os.makedirs(HC, exist_ok=True)


def parse(text):
    """(code lines: [(lineno, addr, bytes)], messages: [(lineno, text)], symbols, trailer)"""
    code, msgs, syms, trailer = [], [], [], []
    pending = []
    in_syms = False
    for raw in text.replace("\r", "").split("\n"):
        m = re.match(r"^(\d{4}) (.{4}) ((?:[0-9a-f]{2} ?)*)", raw)
        if m and not in_syms:
            n = int(m.group(1))
            code.append((n, m.group(2).strip(), m.group(3).split()))
            for p in pending: msgs.append((n, p))
            pending = []
            continue
        mm = re.match(r"^\s*line no\. (\d+): (.*)$", raw)
        if mm:
            pending.append(mm.group(2).strip())
            continue
        ms = re.match(r"^(\S+)\s+([0-9a-f]{4})\s*$", raw)
        if ms and code:
            in_syms = True
            syms.append((ms.group(1), ms.group(2)))
            continue
        if raw.strip():
            trailer.append(raw.strip())
    return code, msgs, syms, trailer


def main(names):
    for stem in names:
        src = f"{TESTS}/{stem}.asm"
        wl = f"{WK}/{stem}.lst"
        if not os.path.exists(wl):
            print(f"{stem}: no Wookie listing")
            continue
        subprocess.run(["cp", src, f"{HC}/{stem}.asm"])
        for ext in ("lst", "s19"):
            if os.path.exists(f"{HC}/{stem}.{ext}"): os.remove(f"{HC}/{stem}.{ext}")
        r = subprocess.run([CLI, "asm", f"{HC}/{stem}.asm", "--wookie"], capture_output=True, text=True)
        if "Unhandled exception" in r.stderr:
            print(f"{stem}: HC11Sim CRASHED\n{r.stderr[:600]}")
            continue
        w = parse(open(wl, encoding="latin-1").read())
        h = parse(open(f"{HC}/{stem}.lst", encoding="latin-1").read())
        diffs = []
        wc = {n: (a, b) for n, a, b in w[0]}
        hc = {n: (a, b) for n, a, b in h[0]}
        for n in sorted(set(wc) | set(hc)):
            if wc.get(n) != hc.get(n):
                diffs.append(f"  line {n}: Wookie {wc.get(n)}  HC11Sim {hc.get(n)}")
        wm = sorted(w[1]); hm = sorted(h[1])
        if wm != hm:
            for x in wm:
                if x not in hm: diffs.append(f"  Wookie message   line {x[0]}: {x[1]}")
            for x in hm:
                if x not in wm: diffs.append(f"  HC11Sim message  line {x[0]}: {x[1]}")
        if w[2] != h[2]:
            diffs.append(f"  symbols Wookie {w[2]}\n          HC11Sim {h[2]}")
        if w[3] != h[3]:
            diffs.append(f"  trailer Wookie {w[3]}  HC11Sim {h[3]}")
        ws = f"{WK}/{stem}.s19"; hs = f"{HC}/{stem}.s19"
        wsr = open(ws).read().replace("\r", "").strip() if os.path.exists(ws) else None
        hsr = open(hs).read().replace("\r", "").strip() if os.path.exists(hs) else None
        if wsr != hsr:
            diffs.append(f"  S19 differs (Wookie {'none' if wsr is None else len(wsr.splitlines())} lines, HC11Sim {'none' if hsr is None else len(hsr.splitlines())})")
        print(f"{stem}: {'same' if not diffs else 'DIFFERENT'}")
        for d in diffs[:40]: print(d)


if __name__ == "__main__":
    names = sys.argv[1:] or sorted(f[:-4] for f in os.listdir(WK) if f.endswith(".lst"))
    main(names)
