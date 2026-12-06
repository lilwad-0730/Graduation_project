# -*- coding: utf-8 -*-
"""
★1205 手把改版：B＝點燭火＋硬撐（石化）。產生兩組 B 圓鈕按鍵圖（同線條風格、同尺寸、up／down 兩張）：
  ・Assets/Resources/Hints/CandleKey_B_up／down.png   （玻璃館燭火提示，底圖＝原 CandleKey_Y，把 Y 字換成 B）
  ・Assets/Resources/Hints/PetrifyKey_Pad_up／down.png（荒原頭上硬撐圖示，底圖＝PetrifyKey_Pad 的圓圈，把箭頭換成 B）
做法：量出圓圈中央原本那個圖案（Y 或箭頭）的範圍與顏色，整塊擦掉，在同一位置畫圓角粗線的 B（粗細、顏色跟原本一致）。
外圈、內圈、按下去的小火花全部保留。

用法（專案根目錄）： python Tools/make_b_buttons.py
需要 Pillow 與 numpy。PetrifyKey_Pad 要先存在（已存在就會被這支覆蓋成 B 版；底圖改放在 Tools/_src_petrify_arrow_*.png 備份，下次重跑用備份）。
"""
import os, math, shutil
import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
HINTS = os.path.join(HERE, '..', 'Assets', 'Resources', 'Hints')
SS = 4

def glyph_region(arr, ring_cx, ring_cy, rx, ry, frac=0.60):
    """圓圈內側（橢圓 frac 倍）裡有東西的像素＝中央圖案；回傳 (遮罩, bbox, 顏色rgba)。"""
    h, w = arr.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w]
    inside = ((xx - ring_cx) / (rx * frac)) ** 2 + ((yy - ring_cy) / (ry * frac)) ** 2 <= 1.0
    m = inside & (arr[..., 3] > 40)
    ys, xs = np.where(m)
    bbox = (xs.min(), ys.min(), xs.max() + 1, ys.max() + 1)
    sel = arr[m]
    strong = sel[sel[:, 3] >= np.percentile(sel[:, 3], 60)]
    col = tuple(int(v) for v in np.median(strong, axis=0))
    return inside, bbox, col

def draw_B(size, bbox, col, stroke):
    """在 size 大小的透明圖上畫一個 B：高度＝bbox 高，置中於 bbox，圓角粗線。"""
    W, H = size
    im = Image.new('RGBA', (W * SS, H * SS), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    x0, y0, x1, y1 = bbox
    cx, cy = (x0 + x1) / 2.0, (y0 + y1) / 2.0
    hh = (y1 - y0) * 0.5          # 半高（含線粗）
    r = stroke / 2.0
    top, bot = cy - hh + r, cy + hh - r
    mid = (top + bot) / 2.0
    R1 = (mid - top) / 2.0        # 上肚半徑
    R2 = (bot - mid) / 2.0        # 下肚半徑（略大一點，像真的 B）
    R2 = R1
    stem = cx
    # 整個 B 的寬度置中：stem 到最右肚邊
    rightmost = stem + max(R1 * 0.9 + R1, R2 * 0.9 + R2)
    shift = cx - (stem + rightmost) / 2.0
    stem += shift
    ink = col

    def pt(p): return (p[0] * SS, p[1] * SS)
    def line(a, b):
        d.line([pt(a), pt(b)], fill=ink, width=int(stroke * SS))
        for p in (a, b):
            d.ellipse([p[0] * SS - r * SS, p[1] * SS - r * SS, p[0] * SS + r * SS, p[1] * SS + r * SS], fill=ink)
    def arc(cxx, cyy, rad, a0, a1, n=24):
        pts = [(cxx + rad * math.cos(math.radians(a0 + (a1 - a0) * i / n)), cyy + rad * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]
        for i in range(n):
            line(pts[i], pts[i + 1])

    sx = stem
    # 直線
    line((sx, top), (sx, bot))
    # 上肚
    ux = sx + R1 * 0.9
    line((sx, top), (ux, top))
    arc(ux, top + R1, R1, -90, 90)
    line((ux, mid), (sx, mid))
    # 下肚
    lx = sx + R2 * 0.9
    line((sx, mid), (lx, mid))
    arc(lx, mid + R2, R2, -90, 90)
    line((lx, bot), (sx, bot))
    return im.resize((W, H), Image.LANCZOS)

def make(src_path, dst_path, ring_cx, ring_cy, rx, ry, stroke_scale=1.0):
    im = Image.open(src_path).convert('RGBA')
    arr = np.array(im)
    inside, bbox, col = glyph_region(arr, ring_cx, ring_cy, rx, ry)
    # 擦掉中央圖案（用略大的圓形範圍，但不碰內圈）
    erase = Image.new('L', im.size, 0)
    ImageDraw.Draw(erase).ellipse([ring_cx - rx * 0.62, ring_cy - ry * 0.62, ring_cx + rx * 0.62, ring_cy + ry * 0.62], fill=255)
    a = np.array(im)
    em = np.array(erase) > 0
    a[em] = (0, 0, 0, 0)
    out = Image.fromarray(a, 'RGBA')
    gh = bbox[3] - bbox[1]
    stroke = max(12, gh * 0.15) * stroke_scale
    # B 比原圖案略小一點（B 比 Y 寬）：高度縮成 0.92
    cx, cy = (bbox[0] + bbox[2]) / 2.0, (bbox[1] + bbox[3]) / 2.0
    hh = gh * 1.0 / 2.0
    b = draw_B(im.size, (cx - 40, cy - hh, cx + 40, cy + hh), col, stroke)
    out.alpha_composite(b)
    out.save(dst_path)
    print('wrote', os.path.basename(dst_path), 'glyph bbox', bbox, 'color', col)

if __name__ == '__main__':
    # 燭火：底圖＝CandleKey_Y（圓圈約 x12..312、y10..319）
    for st in ('up', 'down'):
        src = os.path.join(HINTS, 'CandleKey_Y_%s.png' % st)
        if not os.path.exists(src):
            src = os.path.join(HERE, '_src_CandleKey_Y_%s.png' % st)
        shutil.copyfile(src, os.path.join(HERE, '_src_CandleKey_Y_%s.png' % st)) if os.path.dirname(src) != HERE else None
        if st == 'up':
            make(src, os.path.join(HINTS, 'CandleKey_B_up.png'), 162, 164.5, 150, 154)
        else:
            make(src, os.path.join(HINTS, 'CandleKey_B_down.png'), 162.5, 176.5, 152, 142)
    # 荒原硬撐：底圖＝PetrifyKey_Pad（圓圈＋箭頭）
    for st in ('up', 'down'):
        bak = os.path.join(HERE, '_src_petrify_arrow_%s.png' % st)
        cur = os.path.join(HINTS, 'PetrifyKey_Pad_%s.png' % st)
        if not os.path.exists(bak):
            shutil.copyfile(cur, bak)
        if st == 'up':
            make(bak, cur, 166.5, 163.5, 153, 153)
        else:
            make(bak, cur, 166.5, 167.0, 157, 150)
