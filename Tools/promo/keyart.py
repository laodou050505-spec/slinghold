#!/usr/bin/env python3
"""《木垒》海报：AI 主视觉（banana_pro，以选定图标插画 + 游戏积木城实拍为参考）+ 游戏里的积木拼字标题 + TRIPO 署名。
用法：keyart.py <主视觉图> <输出.jpg>
字不让生成模型画：标题用游戏封面同一张积木拼字（ArtSource/Cover/title/title_zh.png），署名照品牌规则（图标 + “Tripo XR 出品”）。"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
sys.path.insert(0, os.path.join(os.path.dirname(__file__), '..', 'cover'))
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
src, out = sys.argv[1:3]
W, H = 2560, 1440
bg = Image.open(src).convert('RGB').resize((W, H), Image.LANCZOS)
img = bg.convert('RGBA')

def soft_shadow(layer, dx, dy, blur, alpha):
    a = layer.split()[3].point(lambda v: v * alpha)
    sh = Image.new('RGBA', layer.size, (60, 34, 24, 0)); sh.putalpha(a)
    return sh.filter(ImageFilter.GaussianBlur(blur)), (dx, dy)

# 标题：竖排积木字，贴在左侧墙面上（台灯右边、敌城左边）
t = Image.open(os.path.join(ROOT, 'ArtSource/Cover/title/title_zh.png')).convert('RGBA')
th = 820; tw = round(t.width * th / t.height)
t = t.resize((tw, th), Image.LANCZOS)
tx, ty = 470, 120
sh, (dx, dy) = soft_shadow(t, 0, 0, 14, 0.45)
img.alpha_composite(sh, (tx + 14, ty + 20))
img.alpha_composite(t, (tx, ty))

# 副标题：竖排一列小字（弹弓攻城），在标题右侧；英文名横排在标题下
d = ImageDraw.Draw(img)
sans = os.path.join(ROOT, 'Assets/_PaperSiege/Resources/Fonts/NotoSansSC-Medium.otf')
outfit = os.path.join(ROOT, 'Assets/_PaperSiege/Resources/Fonts/Outfit.ttf')
ink = (74, 46, 34, 255)
f = ImageFont.truetype(sans, 46)
x = tx + tw + 34; y = ty + 30
for ch in '弹弓攻城':
    d.text((x, y), ch, font=f, fill=ink); y += 62
fo = ImageFont.truetype(outfit, 50)
try: fo.set_variation_by_axes([600])
except Exception: pass
name = 'SLINGHOLD'
bb = d.textbbox((0, 0), name, font=fo)
d.text((tx + (tw - (bb[2] - bb[0])) / 2 - bb[0], ty + th + 26), name, font=fo, fill=ink)

# 署名：左下角，TRIPO 图标 + “Tripo XR 出品”（品牌规则：只有 TRIPO 一个标志）
from banner import tripo_mark
m = tripo_mark(78).convert('RGBA')
mx, my = 80, H - 80 - m.height
plate = Image.new('RGBA', (W, H), (0, 0, 0, 0))
pd = ImageDraw.Draw(plate)
fc = ImageFont.truetype(sans, 34)
cw = d.textbbox((0, 0), 'Tripo XR 出品', font=fc)[2]
# 底下垫一层很淡的暖白晕（不是色块），保证在深色扶手椅上也看得清
glow = Image.new('L', (W, H), 0); gd = ImageDraw.Draw(glow)
gd.rounded_rectangle((mx - 30, my - 24, mx + m.width + 26 + cw + 30, my + m.height + 24), 40, fill=150)
glow = glow.filter(ImageFilter.GaussianBlur(26))
wl = Image.new('RGBA', (W, H), (250, 236, 220, 0)); wl.putalpha(glow)
img.alpha_composite(wl)
img.alpha_composite(m, (mx, my))
d = ImageDraw.Draw(img)
d.text((mx + m.width + 22, my + (m.height - 44) / 2), 'Tripo XR 出品', font=fc, fill=(52, 40, 34, 255))
img.convert('RGB').save(out, quality=94)
print(out)
