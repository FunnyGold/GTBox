from PIL import Image, ImageDraw, ImageFont, ImageFilter
from pathlib import Path

OUT = Path(__file__).resolve().parent
S = 2
W = 1024 * S
PAPER = (239, 230, 212, 255)
CARD = (245, 238, 224, 255)
INK = (23, 20, 15, 255)
RED = (200, 37, 28, 255)
OCHRE = (216, 160, 58, 255)
CREAM = (255, 248, 235, 255)
WHITE = (255, 255, 255, 255)

FONT_DISPLAY = r"C:\Windows\Fonts\ariblk.ttf"
FONT_CN = r"C:\Windows\Fonts\msyhbd.ttc"
FONT_MONO = r"C:\Windows\Fonts\consolab.ttf"


def font(path, size):
    return ImageFont.truetype(path, int(size * S))


def rect(d, x, y, w, h, fill=None, outline=None, width=0):
    d.rectangle([x * S, y * S, (x + w) * S, (y + h) * S], fill=fill, outline=outline, width=int(width * S))


def poly(d, pts, fill=None, outline=None, width=0):
    ps = [(int(x * S), int(y * S)) for x, y in pts]
    d.polygon(ps, fill=fill)
    if outline:
        ps2 = ps + [ps[0]]
        d.line(ps2, fill=outline, width=int(width * S), joint="curve")


def text(d, xy, txt, fnt, fill, anchor="mm"):
    d.text((xy[0] * S, xy[1] * S), txt, font=fnt, fill=fill, anchor=anchor)


def new_canvas():
    im = Image.new("RGBA", (W, W), PAPER)
    return im, ImageDraw.Draw(im)


def save(im, name):
    im = im.resize((1024, 1024), Image.Resampling.LANCZOS)
    im.save(OUT / name)


def base_paper(d, border=26, inset=38):
    rect(d, 0, 0, 1024, 1024, PAPER)
    rect(d, inset, inset, 1024 - 2 * inset, 1024 - 2 * inset, None, INK, border)


# 01 译印 —— 红色“译”印章 + 墨色硬阴影
def concept_01():
    im, d = new_canvas()
    base_paper(d, border=26, inset=42)
    # 硬阴影
    rect(d, 238, 236, 600, 600, INK)
    # 红印
    rect(d, 206, 204, 600, 600, RED)
    # 印内细线（构造主义印章格）
    rect(d, 232, 230, 548, 548, None, CREAM, 10)
    text(d, (506, 494), "译", font(FONT_CN, 390), WHITE)
    # 左上角品牌小牌
    rect(d, 74, 74, 180, 78, INK)
    text(d, (164, 113), "GTBOX", font(FONT_DISPLAY, 34), CARD)
    # 右下角小章
    rect(d, 770, 842, 180, 78, INK)
    text(d, (860, 881), "TRANSLATE", font(FONT_MONO, 17), CARD)
    save(im, "01-译印.png")


# 02 A→文 —— 原文框与译文红块并排，中间粗箭头
def concept_02():
    im, d = new_canvas()
    base_paper(d, border=28, inset=44)
    # 左：原文纸框
    rect(d, 118, 270, 350, 486, CARD, INK, 34)
    # 左框内小标签
    text(d, (166, 318), "A", font(FONT_MONO, 30), RED, "mm")
    rect(d, 154, 352, 276, 12, INK)
    text(d, (293, 555), "A", font(FONT_DISPLAY, 285), INK)
    # 右：译文红块（硬阴影）
    rect(d, 588, 296, 346, 486, INK)
    rect(d, 560, 270, 346, 486, RED, INK, 20)
    text(d, (733, 555), "文", font(FONT_CN, 290), WHITE)
    # 中间箭头（赭黄，穿过两块之间）
    rect(d, 448, 492, 118, 32, OCHRE)
    poly(d, [(552, 450), (626, 508), (552, 566)], OCHRE)
    # 箭头墨线压边增强小尺寸识别
    rect(d, 448, 500, 118, 16, INK)
    poly(d, [(552, 466), (600, 508), (552, 550)], INK)
    # 底部品牌条
    rect(d, 118, 830, 786, 80, INK)
    text(d, (255, 870), "GTBOX", font(FONT_DISPLAY, 40), CARD, "mm")
    text(d, (740, 872), "原文 → 译文", font(FONT_CN, 30), CARD, "mm")
    save(im, "02-原文到译文.png")


# 03 GTBOX 双块 —— 墨底 + 红色 GT 块 + 纸色“译”块
def concept_03():
    im, d = new_canvas()
    rect(d, 0, 0, 1024, 1024, INK)
    rect(d, 38, 38, 948, 948, None, PAPER, 16)
    # 红色 GT 块
    rect(d, 182, 188, 482, 482, OCHRE)
    rect(d, 154, 160, 482, 482, RED)
    text(d, (395, 398), "GT", font(FONT_DISPLAY, 226), WHITE)
    # 纸色 译 块（硬阴影赭）
    rect(d, 444, 450, 482, 482, OCHRE)
    rect(d, 416, 422, 482, 482, PAPER, INK, 22)
    text(d, (663, 680), "译", font(FONT_CN, 300), INK)
    # 小信号线
    rect(d, 74, 880, 156, 22, RED)
    rect(d, 74, 914, 92, 10, PAPER)
    save(im, "03-GTBOX双块.png")


# 04 红色对话框 —— 对话气泡里的“译”
def concept_04():
    im, d = new_canvas()
    base_paper(d, border=26, inset=42)
    # 墨色硬阴影气泡
    rect(d, 190, 222, 660, 490, INK)
    poly(d, [(270, 706), (430, 706), (270, 872)], INK)
    # 红色气泡
    rect(d, 156, 188, 660, 490, RED)
    poly(d, [(236, 672), (396, 672), (236, 838)], RED)
    # 气泡内描边
    rect(d, 184, 216, 604, 434, None, CREAM, 12)
    text(d, (486, 425), "译", font(FONT_CN, 330), WHITE)
    # 小对话点
    for i, x in enumerate((724, 780, 836)):
        rect(d, x, 836, 34, 34, [INK, RED, OCHRE][i])
    # 顶部小字
    text(d, (572, 112), "GTBOX · 说你的语言", font(FONT_CN, 30), INK)
    save(im, "04-红色对话框.png")


# 05 译盒 —— 等轴盒子：纸面 + 墨面 A + 红面 文
def concept_05():
    im, d = new_canvas()
    base_paper(d, border=26, inset=42)
    # 盒子投影（硬阴影）
    poly(d, [(544, 834), (564, 864), (268, 716), (228, 694), (544, 826)], INK)
    # 顶面
    top = [(512, 154), (838, 322), (512, 490), (186, 322)]
    left = [(186, 322), (512, 490), (512, 842), (186, 674)]
    right = [(512, 490), (838, 322), (838, 674), (512, 842)]
    poly(d, top, CARD, INK, 26)
    poly(d, left, INK, INK, 26)
    poly(d, right, RED, INK, 26)
    # 顶面红条装饰
    poly(d, [(512, 196), (738, 315), (512, 434), (286, 315)], None, RED, 14)
    text(d, (512, 315), "GTBOX", font(FONT_DISPLAY, 55), RED)
    # 左面 A
    text(d, (348, 586), "A", font(FONT_DISPLAY, 250), CARD)
    # 右面 文
    text(d, (676, 586), "文", font(FONT_CN, 250), WHITE)
    save(im, "05-译盒.png")


# 预览联系表：每个图标大图 + 256/64/32 小尺寸（浅底/深底）
def make_contact_sheet(names):
    cell_w, cell_h = 560, 450
    margin = 26
    cols = 3
    rows = 2
    sheet = Image.new("RGBA", (margin + cols * (cell_w + margin), margin + rows * (cell_h + margin)), (235, 228, 214, 255))
    sd = ImageDraw.Draw(sheet)
    f_title = ImageFont.truetype(FONT_CN, 26)
    f_small = ImageFont.truetype(FONT_MONO, 20)
    for idx, (name, title) in enumerate(names):
        r, c = divmod(idx, cols)
        x0 = margin + c * (cell_w + margin)
        y0 = margin + r * (cell_h + margin)
        sd.rectangle([x0, y0, x0 + cell_w, y0 + cell_h], fill=(239, 230, 212, 255), outline=(23, 20, 15, 255), width=3)
        sd.text((x0 + 20, y0 + 16), title, font=f_title, fill=(23, 20, 15, 255))
        im = Image.open(OUT / name).convert("RGBA")
        big = im.resize((256, 256), Image.Resampling.LANCZOS)
        sheet.alpha_composite(big, (x0 + 20, y0 + 70))
        # small sizes on light
        yy = y0 + 80
        for sz in (64, 32):
            small = im.resize((sz, sz), Image.Resampling.LANCZOS)
            sheet.alpha_composite(small, (x0 + 310, yy))
            sd.text((x0 + 310 + sz + 10, yy + sz // 2 - 10), f"{sz}px", font=f_small, fill=(110, 103, 88, 255))
            yy += max(sz, 44) + 14
        # dark strip
        sd.rectangle([x0 + 300, y0 + 250, x0 + cell_w - 18, y0 + 402], fill=(23, 20, 15, 255))
        for j, sz in enumerate((48, 32)):
            small = im.resize((sz, sz), Image.Resampling.LANCZOS)
            sheet.alpha_composite(small, (x0 + 320 + j * 100, y0 + 300))
        note = "纸张 · 墨 · 信号红 · 赭黄 · 直角" if idx < 5 else "旧版蓝图齿轮：与当前前端语言不一致"
        sd.text((x0 + 20, y0 + 372), note, font=ImageFont.truetype(FONT_CN, 19), fill=(110, 103, 88, 255))
    sheet.convert("RGB").save(OUT / "00-全部概念预览.png")


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    concept_01()
    concept_02()
    concept_03()
    concept_04()
    concept_05()
    make_contact_sheet([
        ("01-译印.png", "01 译印 · 红色印章"),
        ("02-原文到译文.png", "02 原文 → 译文 · 双框"),
        ("03-GTBOX双块.png", "03 GTBOX 双块 · 墨底"),
        ("04-红色对话框.png", "04 红色对话框 · 译"),
        ("05-译盒.png", "05 译盒 · 等轴盒子"),
        ("06-当前旧图标.png", "当前图标 · 旧蓝图齿轮"),
    ])
    print("done")
