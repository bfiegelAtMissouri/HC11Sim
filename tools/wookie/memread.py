"""Reads hex bytes from a screenshot of Wookie's Memory window (640 wide), using glyph templates from a calibration shot."""
import numpy as np, pickle, os
from PIL import Image
CELLS=[64,94,124,154,184,214,244,274,346,376,406,437,468,499,531,562]
W,H=15,10
TPL=os.path.join(os.path.dirname(os.path.abspath(__file__)),'memglyphs.pkl')

def rows(d):
    ys=d[:,60:600].sum(1); runs=[];cur=None
    for y,v in enumerate(ys):
        if v>0 and cur is None: cur=y
        if v==0 and cur is not None: runs.append((cur,y)); cur=None
    return [r for r in runs if 6<=r[1]-r[0]<=11 and r[0]>50]

def cell(d,y0,x):
    blk=d[y0-1:y0-1+H, x-4:x+18]
    cols=np.where(blk.any(0))[0]
    if len(cols)==0: return None
    l=cols[0]; out=np.zeros((H,W),bool); seg=blk[:,l:l+W]; out[:,:seg.shape[1]]=seg
    return out

def grid(path):
    d=np.array(Image.open(path).convert('L'))<128
    return d,rows(d)

def calibrate(path):
    d,rs=grid(path); t={}
    for r in range(16):
        for c in range(16):
            t[r*16+c]=cell(d,rs[r][0],CELLS[c])
    pickle.dump(t,open(TPL,'wb'))
    return t

def read(path, nrows=None):
    t=pickle.load(open(TPL,'rb')); d,rs=grid(path); out=[]
    for (y0,_) in rs[:nrows]:
        row=[]
        for x in CELLS:
            g=cell(d,y0,x); best=min(t,key=lambda v:(t[v]^g).sum())
            if (t[best]^g).sum()!=0: raise ValueError(f'unmatched glyph at y={y0} x={x}')
            row.append(best)
        out.append(row)
    return out
