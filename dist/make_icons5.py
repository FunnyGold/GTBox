# -*- coding: utf-8 -*-
"""GTBox 图标第 5 版：手柄 / 齿轮 / 扳手 / 字标 —— 单标志物，不做"箱子+十字"。"""
import io, os, math
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT = r"E:\LinShi\DSH\软件\GTBox\dist\icons5"
os.makedirs(OUT, exist_ok=True)

S = 256
A1 = (108, 140, 255)
A2 = (139, 92, 246)
DEEP = (38, 50, 100)
INK = (14, 17, 24)
W = (255, 255, 255, 255)
LATIN = r"C:\Windows\Fonts\seguisb.ttf"
CJK = r"C:\Windows\Fonts\msyh.ttc"


def gradient(size):
    w, h = size
    img = Image.new("RGB", (w, h))
    px = img.load()
    for y in range(h):
        for x in range(w):
            t = (x * 0.55 + y * 0.45) / (w - 1)
            px[x, y] = (int(A1[0] + (A2[0] - A1[0]) * t),
                        int(A1[1] + (A2[1] - A1[1]) * t),
                        int(A1[2] + (A2[2] - A1[2]) * t))
    return img.convert("RGBA")


def rmask(size, radius, inset=0):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).rounded_rectangle([inset, inset, size[0] - 1 - inset, size[1] - 1 - inset],
                                        radius=radius, fill=255)
    return m


def plate(mask=None):
    mask = mask if mask is not None else rmask((S, S), 58, 6)
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    img.paste(gradient((S, S)), (0, 0), mask)
    return img


def shadow(img):
    a = img.split()[3].point(lambda v: int(v * 0.5))
    g = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    g.paste((58, 78, 158, 210), (0, 0), a)
    g = g.filter(ImageFilter.GaussianBlur(9))
    out = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    out.alpha_composite(g)
    out.alpha_composite(img)
    return out


def cross(d, cx, cy, arm, w, fill):
    d.rounded_rectangle([cx - w, cy - arm, cx + w, cy + arm], radius=w // 2, fill=fill)
    d.rounded_rectangle([cx - arm, cy - w, cx + arm, cy + w], radius=w // 2, fill=fill)


def gamepad(d, cx, cy, k, body, detail):
    """经典手柄轮廓：机身 + 左右握把鼓起。"""
    bw, bh = 74 * k, 34 * k
    d.rounded_rectangle([cx - bw, cy - bh, cx + bw, cy + bh], radius=int(30 * k), fill=body)
    gr = 36 * k
    d.ellipse([cx - 62 * k - gr / 2, cy + 6 * k, cx - 62 * k + gr * 3 / 2, cy + 6 * k + gr * 2],
              fill=body)
    d.ellipse([cx + 62 * k - gr * 3 / 2, cy + 6 * k, cx + 62 * k + gr / 2, cy + 6 * k + gr * 2],
              fill=body)
    cross(d, cx - 42 * k, cy + 2 * k, int(14 * k), int(6 * k), detail)
    d.ellipse([cx + 24 * k, cy - 18 * k, cx + 42 * k, cy], fill=detail)
    d.ellipse([cx + 44 * k, cy + 2 * k, cx + 62 * k, cy + 20 * k], fill=detail)


def gear(d, cx, cy, r, tooth_r, hole_r, fill, hole=W):
    for k in range(6):
        ang = math.radians(k * 60 + 30)
        d.regular_polygon((cx + math.cos(ang) * r, cy + math.sin(ang) * r, tooth_r), 4,
                          rotation=k * 60 + 30, fill=fill)
    d.ellipse([cx - r + 2, cy - r + 2, cx + r - 2, cy + r - 2], fill=fill)
    if hole_r:
        d.ellipse([cx - hole_r, cy - hole_r, cx + hole_r, cy + hole_r], fill=hole)


# ───────── 1：手柄 ─────────
def i1():
    img = plate()
    d = ImageDraw.Draw(img)
    gamepad(d, 128, 118, 1.05, W, DEEP + (255,))
    return img


# ───────── 2：手柄 + 齿轮徽标 ─────────
def i2():
    img = plate()
    d = ImageDraw.Draw(img)
    gamepad(d, 108, 100, 0.74, W, DEEP + (255,))
    gear(d, 190, 190, 38, 20, 24, W, W)
    d.ellipse([166, 166, 214, 214], fill=DEEP + (255,))
    gear(d, 190, 190, 38, 20, 14, W, W)
    d.ellipse([176, 176, 204, 204], fill=DEEP + (255,))
    return img


# ───────── 3：齿轮 ─────────
def i3():
    img = plate()
    d = ImageDraw.Draw(img)
    gear(d, 128, 128, 66, 26, 26, W, W)
    d.ellipse([102, 102, 154, 154], fill=DEEP + (255,))
    d.ellipse([117, 117, 139, 139], fill=W)
    return img


# ───────── 4：扳手 ─────────
def i4():
    """竖放的大螺丝刀：柄 + 杆 + 扁头。"""
    img = plate()
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([98, 40, 158, 150], radius=26, fill=W)
    for y in (64, 84, 104, 124):
        d.line([(106, y), (150, y)], fill=DEEP + (255,), width=5)
    d.rectangle([120, 148, 136, 206], fill=W)
    d.polygon([(112, 206), (144, 206), (144, 218), (112, 218)], fill=W)
    return img


# ───────── 5：GT 字标 ─────────
def i5():
    img = plate()
    d = ImageDraw.Draw(img)
    f = ImageFont.truetype(LATIN, 128)
    l, t, r, b = d.textbbox((0, 0), "GT", font=f)
    d.text((128 - (r - l) / 2 - l, 112 - (b - t) / 2 - t), "GT", font=f, fill=W)
    d.rounded_rectangle([62, 168, 194, 184], radius=8, fill=(255, 255, 255, 190))
    return img


# ───────── 6：像素手柄 ─────────
def i6():
    img = plate()
    d = ImageDraw.Draw(img)
    cell = 14
    ox, oy = 44, 76
    art = [
        "............",
        "..11111111..",
        ".1111111111.",
        "111111111111",
        "111111111111",
        "111111111111",
        "112111111211",
        "112111111211",
        "111111111111",
        ".1111111111.",
        "..11111111..",
        "............",
    ]
    for gy, row in enumerate(art):
        for gx, ch in enumerate(row):
            if ch == ".":
                continue
            color = W if ch == "1" else DEEP + (255,)
            x, y = ox + gx * cell, oy + gy * cell
            d.rectangle([x, y, x + cell - 1, y + cell - 1], fill=color)
    return img


ICONS = {
    "1_手柄": i1,
    "2_手柄加齿轮": i2,
    "3_齿轮": i3,
    "4_螺丝刀": i4,
    "5_GT字标": i5,
    "6_像素手柄": i6,
}

made = {}
for name, fn in ICONS.items():
    img = shadow(fn())
    img.save(os.path.join(OUT, name + ".png"))
    img.save(os.path.join(OUT, name + ".ico"),
             sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    made[name] = os.path.join(OUT, name + ".png")
    print("生成", name)

cols, cw, ch = len(made), 300, 420
sheet = Image.new("RGB", (cw * cols, ch), (16, 19, 26))
d = ImageDraw.Draw(sheet)
f_name, f_small = ImageFont.truetype(CJK, 19), ImageFont.truetype(CJK, 13)
for i, (name, path) in enumerate(made.items()):
    img = Image.open(path).convert("RGBA")
    big = img.resize((176, 176), Image.LANCZOS)
    sheet.paste(big, (i * cw + (cw - 176) // 2, 22), big)
    for j, sz in enumerate((48, 32, 16)):
        s = img.resize((sz, sz), Image.LANCZOS)
        sheet.paste(s, (i * cw + 34 + j * 76, 220), s)
    d.text((i * cw + 34, 288), name, font=f_name, fill=(233, 237, 245))
    d.text((i * cw + 34, 318), "176 / 48 / 32 / 16 px", font=f_small, fill=(150, 160, 178))
sheet.save(os.path.join(OUT, "候选图标总览5.png"))
print("总览:", os.path.join(OUT, "候选图标总览5.png"))
