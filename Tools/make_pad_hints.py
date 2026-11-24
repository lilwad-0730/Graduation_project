# -*- coding: utf-8 -*-
"""
產生「手把版」線條畫提示（Assets/Resources/Hints/*_Pad.png）。

做法：讀原本的鍵盤版線條畫，把鍵盤按鍵圖（A / D / W / S / SHIFT / 空白鍵）那一塊擦掉，
原地畫上同樣粗細、同樣顏色的手把圖示（雙圈外框，裡面是 A / X / Y 按鈕字母或搖桿方向箭頭）。
角色、箭頭、巨石、虛線、「按下去」的小箭頭全部保留，所以畫面感覺不變。
尺寸與原圖完全相同（程式靠這點直接換貼圖）。

搖桿「none」：只擦掉鍵盤按鍵、不畫圖示——這兩處（移動的左右、水下的上下）由 LineHintSign 放 3D 搖桿動畫（Tools/make_prompt_frames.py）。

用法（專案根目錄）： python Tools/make_pad_hints.py
需要 Pillow 與 numpy。
"""
import os, sys, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont

HINTS = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'Assets', 'Resources', 'Hints')
SS = 4  # 超取樣倍率

# 每張圖：(檔名, [(找按鍵的粗略範圍 x0,y0,x1,y1, 要畫的圖示), ...])
# 圖示：'btnA' 'btnX' 'btnY' 或 'stick:left|right|up|down'
JOBS = [
    ('Tut_Move',              [((10, 98, 128, 214), 'none'), ((452, 98, 570, 214), 'none')]),
    ('Tut_Jump',              [((8, 286, 268, 398), 'btnA')]),
    ('Tut_Grab',              [((8, 122, 202, 232), 'btnX')]),
    ('Ruins_Push',            [((22, 256, 138, 372), 'stick:right')]),
    ('Ruins_PushShift',       [((6, 244, 250, 376), 'btnX'), ((298, 244, 432, 376), 'stick:right')]),
    ('Desert_Brace',          [((14, 306, 138, 430), 'stick:down'), ((534, 306, 658, 430), 'stick:down')]),
    ('Desert_Bird',           [((578, 306, 702, 430), 'stick:down')]),
    ('Swim_WS_light',         [((460, 90, 577, 206), 'none'), ((460, 314, 577, 430), 'none')]),
    ('Glass_CratePush_light', [((25, 247, 253, 368), 'btnX'), ((292, 247, 412, 368), 'stick:right')]),
    ('Glass_Candles_light',   [((392, 119, 512, 238), 'btnY')]),
]

def find_font(size):
    for f in ('arialbd.ttf', 'segoeuib.ttf', 'calibrib.ttf'):
        p = os.path.join(os.environ.get('WINDIR', 'C:\Windows'), 'Fonts', f)
        if os.path.exists(p):
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()

def bbox_of_alpha(a, rect, thr=2):
    x0, y0, x1, y1 = rect
    sub = a[y0:y1, x0:x1] > thr
    ys, xs = np.where(sub)
    return (x0 + xs.min(), y0 + ys.min(), x0 + xs.max() + 1, y0 + ys.max() + 1)

def stroke_width(a, box):
    x0, y0, x1, y1 = box
    row = a[(y0 + y1) // 2, x0:x1] > 128
    i = 0
    while i < len(row) and not row[i]:
        i += 1          # 跳過邊緣的半透明暈邊
    n = 0
    while i < len(row) and row[i]:
        n += 1
        i += 1
    return max(4, n)

def ink_color(arr, box):
    x0, y0, x1, y1 = box
    sub = arr[y0:y1, x0:x1]
    m = sub[..., 3] > 200
    if m.sum() == 0:
        m = sub[..., 3] > 100
    c = np.median(sub[m][:, :3], axis=0)
    return tuple(int(v) for v in c)


CLEAR = (0, 0, 0, 0)

def draw_stick_side(box, dirn, ink, t):
    """側視搖桿（參考翊安給的手繪角度）：底座橢圓、桿身、扁圓的搖桿帽，帽子往 dirn 方向傾斜，旁邊加一支方向箭頭。
    畫法是「後面先畫、前面蓋掉」：每一塊先用透明填滿蓋掉後面的線，再描外框。"""
    w, h = box[2] - box[0], box[3] - box[1]
    W, H = w * SS, h * SS
    im = Image.new('RGBA', (W, H), CLEAR)
    d = ImageDraw.Draw(im)
    cx = W / 2
    tt = int(t * SS * 0.8)
    ink_a = ink + (255,)
    ink_soft = ink + (150,)
    u = H                                  # 以高度為單位
    horizontal = dirn in ('left', 'right')
    sgn = {'left': -1, 'right': 1, 'up': 0, 'down': 0}[dirn]

    k = 1.45                               # 整體放大（畫布比按鍵略寬，搖桿要看得清楚）
    # 底座
    by = 0.62 * u if horizontal else 0.68 * u
    brx, bry = 0.34 * u * k, 0.115 * u * k
    d.ellipse([cx - brx, by - bry, cx + brx, by + bry], fill=CLEAR, outline=ink_a, width=tt)
    d.ellipse([cx - brx * 0.60, by - bry * 0.60, cx + brx * 0.60, by + bry * 0.60], outline=ink_soft, width=max(2, tt // 2))

    # 搖桿帽的位置
    th = 0.10 * u * k                      # 帽子厚度
    rx, ry = 0.20 * u * k, 0.075 * u * k
    if horizontal:
        ccx, ctop = cx + sgn * 0.17 * u * k, 0.18 * u
    elif dirn == 'up':
        ccx, ctop, rx, ry = cx, 0.08 * u, 0.185 * u * k, 0.065 * u * k    # 往後推：帽子升高、略小
    else:
        ccx, ctop, rx, ry = cx, 0.26 * u, 0.215 * u * k, 0.085 * u * k    # 往前推：帽子靠近、略大
    cbot = ctop + th

    # 桿身（梯形，上窄下寬）：先畫，會被帽子蓋住上端
    sw_b, sw_t = 0.065 * u * k, 0.055 * u * k
    poly = [(cx - sw_b, by), (ccx - sw_t, cbot), (ccx + sw_t, cbot), (cx + sw_b, by)]
    d.polygon(poly, fill=CLEAR)
    d.line([poly[0], poly[1]], fill=ink_a, width=tt)
    d.line([poly[3], poly[2]], fill=ink_a, width=tt)
    # 底座前緣（蓋在桿身下端前面）
    d.arc([cx - brx, by - bry, cx + brx, by + bry], 20, 160, fill=ink_a, width=tt)

    # 帽子（像蕈菇：上面寬、下面窄的圓台）：下橢圓 → 中間蓋掉 → 兩側斜邊 → 上橢圓（凹面）
    rxb, ryb = rx * 0.74, ry * 0.74
    d.ellipse([ccx - rxb, cbot - ryb, ccx + rxb, cbot + ryb], fill=CLEAR, outline=ink_a, width=tt)
    d.polygon([(ccx - rx, ctop), (ccx + rx, ctop), (ccx + rxb, cbot), (ccx - rxb, cbot)], fill=CLEAR)
    d.line([(ccx - rx, ctop), (ccx - rxb, cbot)], fill=ink_a, width=tt)
    d.line([(ccx + rx, ctop), (ccx + rxb, cbot)], fill=ink_a, width=tt)
    d.ellipse([ccx - rx, ctop - ry, ccx + rx, ctop + ry], fill=CLEAR, outline=ink_a, width=tt)
    d.ellipse([ccx - rx * 0.58, ctop - ry * 0.52, ccx + rx * 0.58, ctop + ry * 0.52], outline=ink_soft, width=max(2, tt // 2))

    # 方向箭頭
    r = tt * 0.5
    def arrow(x0, y0, x1, y1, head):
        import math
        d.line([x0, y0, x1, y1], fill=ink_a, width=tt)
        ang = math.atan2(y1 - y0, x1 - x0)
        pts = [(x1, y1)]
        for s2 in (-1, 1):
            a2 = ang + math.pi + s2 * math.radians(40)
            px, py = x1 + head * math.cos(a2), y1 + head * math.sin(a2)
            d.line([x1, y1, px, py], fill=ink_a, width=tt)
            pts.append((px, py))
        pts.append((x0, y0))
        for px, py in pts:
            d.ellipse([px - r, py - r, px + r, py + r], fill=ink_a)
    if horizontal:
        ay = 0.93 * u
        arrow(cx - sgn * 0.18 * u, ay, cx + sgn * 0.46 * u, ay, 0.13 * u)
    elif dirn == 'up':
        ax = cx + 0.55 * u
        arrow(ax, 0.62 * u, ax, 0.10 * u, 0.13 * u)
    else:
        ax = cx + 0.55 * u
        arrow(ax, 0.16 * u, ax, 0.70 * u, 0.13 * u)
    return im.resize((w, h), Image.LANCZOS)

def draw_glyph(box, kind, ink, t):
    """回傳一張大小等於 box 的 RGBA 圖（已縮回原解析度）。"""
    if kind.startswith('stick'):
        return draw_stick_side(box, kind.split(':')[1], ink, t)
    w, h = box[2] - box[0], box[3] - box[1]
    W, H = w * SS, h * SS
    outer = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    inner = Image.new('RGBA', (W, H), (0, 0, 0, 0))   # 淡一點的線（內圈）
    d = ImageDraw.Draw(outer)
    di = ImageDraw.Draw(inner)
    cx, cy = W / 2, H / 2
    R = min(W, H) / 2 - 1
    tt = t * SS
    ink_a = ink + (255,)
    # 外圈（粗）
    d.ellipse([cx - R, cy - R, cx + R, cy + R], outline=ink_a, width=int(tt))
    # 內圈（細、淡）
    Ri = R - tt - 0.09 * R * 2
    di.ellipse([cx - Ri, cy - Ri, cx + Ri, cy + Ri], outline=ink + (150,), width=max(2, int(tt * 0.42)))

    if kind.startswith('btn'):
        letter = kind[3:]
        f = find_font(int(R * 1.15))
        bb = d.textbbox((0, 0), letter, font=f)
        tx = cx - (bb[0] + bb[2]) / 2
        ty = cy - (bb[1] + bb[3]) / 2
        d.text((tx, ty), letter, font=f, fill=ink_a)
    else:
        dirn = kind.split(':')[1]
        vx, vy = {'left': (-1, 0), 'right': (1, 0), 'up': (0, -1), 'down': (0, 1)}[dirn]
        # 搖桿方向：一支置中的粗箭頭（外圈＋淡內圈＝搖桿的樣子）
        sx, sy = cx - vx * R * 0.46, cy - vy * R * 0.46
        ex, ey = cx + vx * R * 0.46, cy + vy * R * 0.46
        d.line([sx, sy, ex, ey], fill=ink_a, width=int(tt * 0.9))
        ang = math.atan2(vy, vx)
        hl = R * 0.38
        for s2 in (-1, 1):
            a2 = ang + math.pi + s2 * math.radians(40)
            d.line([ex, ey, ex + hl * math.cos(a2), ey + hl * math.sin(a2)], fill=ink_a, width=int(tt * 0.9))
        r = tt * 0.45
        for px, py in ((sx, sy), (ex, ey)):
            d.ellipse([px - r, py - r, px + r, py + r], fill=ink_a)
        for s2 in (-1, 1):
            a2 = ang + math.pi + s2 * math.radians(40)
            px, py = ex + hl * math.cos(a2), ey + hl * math.sin(a2)
            d.ellipse([px - r, py - r, px + r, py + r], fill=ink_a)

    layer = Image.alpha_composite(inner, outer)
    return layer.resize((w, h), Image.LANCZOS)

def process(name, items):
    src = os.path.join(HINTS, name + '.png')
    dst = os.path.join(HINTS, name + '_Pad.png')
    im = Image.open(src).convert('RGBA')
    arr = np.array(im)
    a = arr[..., 3]
    out = im.copy()
    for rect, kind in items:
        box = bbox_of_alpha(a, rect)
        ink = ink_color(arr, box)
        t = stroke_width(a, box)
        # 擦掉原本的按鍵
        clear = Image.new('RGBA', (box[2] - box[0], box[3] - box[1]), (0, 0, 0, 0))
        out.paste(clear, (box[0], box[1]))
        if kind == 'none':
            print('  %s: key %s erased (animation overlay placed by LineHintSign)' % (name, tuple(int(v) for v in box)))
            continue
        # 圖示放在原本按鍵的正中央，大小＝按鍵高度
        h = box[3] - box[1]
        side = h
        gw = int(h * 1.35) if kind.startswith('stick') else side     # 側視搖桿比圓形按鈕寬一點
        cxm = (box[0] + box[2]) // 2
        cym = (box[1] + box[3]) // 2
        gbox = (cxm - gw // 2, cym - side // 2, cxm - gw // 2 + gw, cym - side // 2 + side)
        g = draw_glyph(gbox, kind, ink, t)
        out.alpha_composite(g, (gbox[0], gbox[1]))
        print('  %s: key %s -> %s, stroke %d, color %s' % (name, tuple(int(v) for v in box), kind, t, ink))
    assert out.size == im.size
    out.save(dst)
    print('wrote', os.path.basename(dst))

if __name__ == '__main__':
    only = sys.argv[1:]
    for name, items in JOBS:
        if only and name not in only:
            continue
        process(name, items)
