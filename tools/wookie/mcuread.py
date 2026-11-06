"""Reads the register values from a screenshot of Wookie's MCU window (glyphs calibrated with mcu_calibrate)."""
import numpy as np, pickle, os
from PIL import Image
TPL = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'mcuglyphs.pkl')
NAMES = ["A", "B", "D", "X", "Y", "SP", "PC", "CCR"]

def _rows(d):
    ys = d[:, 80:170].sum(1); runs = []; cur = None
    for y, v in enumerate(ys):
        if v > 0 and cur is None: cur = y
        if v == 0 and cur is not None: runs.append((cur, y)); cur = None
    runs = [r for r in runs if 8 <= r[1] - r[0] <= 11]
    return runs[-9:-1]        # the eight register rows, above the "S X H I N Z V C" row

def _glyphs(d, y0, y1):
    xs = d[y0:y1, 78:180].sum(0); segs = []; cur = None
    for x, v in enumerate(xs):
        if v > 0 and cur is None: cur = x
        if v == 0 and cur is not None: segs.append((cur + 78, x + 78)); cur = None
    return [d[y0:y1, a:b].copy() for a, b in segs]

def calibrate(path, texts):
    d = np.array(Image.open(path).convert('L')) < 128
    t = {}
    for (y0, y1), text in zip(_rows(d), texts):
        g = _glyphs(d, y0, y1)
        chars = text.replace(" ", "")
        if len(g) != len(chars):
            continue          # touching glyphs: learn them from other rows
        for img, ch in zip(g, chars):
            t.setdefault(ch, []).append(img)
    old = pickle.load(open(TPL, 'rb')) if os.path.exists(TPL) else {}
    for ch, imgs in t.items():
        for img in imgs:
            if not any(o.shape == img.shape and (o == img).all() for o in old.get(ch, [])):
                old.setdefault(ch, []).append(img)
    pickle.dump(old, open(TPL, 'wb'))
    return sorted(old)

def _row_ink(d, y0, y1):
    return d[y0:y1, 78:180]

def read(path):
    t = pickle.load(open(TPL, 'rb'))
    cands = sorted(((ch, img) for ch, imgs in t.items() for img in imgs), key=lambda c: -c[1].shape[1])
    d = np.array(Image.open(path).convert('L')) < 128
    out = {}
    for (y0, y1), name in zip(_rows(d), NAMES):
        row = _row_ink(d, y0, y1)
        cols = row.any(0)
        x = 0; s = ""
        while x < row.shape[1]:
            if not cols[x]:
                x += 1; continue
            hit = None
            for ch, img in cands:
                w = img.shape[1]
                if img.shape[0] == row.shape[0] and x + w <= row.shape[1] and (row[:, x:x + w] == img).all() \
                        and (x + w == row.shape[1] or True):
                    hit = (ch, w); break
            if hit is None:
                raise ValueError(f"unreadable glyph in {name} at x={x} ({s})")
            s += hit[0]; x += hit[1]
        out[name] = int(s[1:], 16) if name != "CCR" else int(s, 2)
    return out
