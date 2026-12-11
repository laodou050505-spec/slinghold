# 木桌台面补手绘木纹（12-11）：台面四块板在图集里竖着放（板长 = 竖向），原图只有平涂色。
# 用法：python3 ps_table_grain.py <ArtSource/Models/table/tex>   （第一次会把原图备份成 table_albedo_flat.png，之后都从备份重算）
import sys, os, shutil
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, map_coordinates
D = sys.argv[1]
src, bak = os.path.join(D, 'table_albedo.png'), os.path.join(D, 'table_albedo_flat.png')
if not os.path.exists(bak):
    shutil.copy(src, bak)
im = Image.open(bak)
a = np.asarray(im.convert('RGB')).astype(np.float32) / 255
H, W, _ = a.shape
k = W / 800.0
out = a.copy()
rng = np.random.default_rng(7)


def plank(x0, x1, y0, y1, seed):
    """一块板：随板弯曲的长木纹（年轮线）+ 宽笔触色带 + 一两个节疤"""
    r = np.random.default_rng(seed)
    x0, x1, y0, y1 = [int(v * k) for v in (x0, x1, y0, y1)]
    h, w = y1 - y0, x1 - x0
    Y, X = np.mgrid[0:h, 0:w].astype(np.float32)
    def low(fx, fy, sd):
        g = np.random.default_rng(sd).random((fy + 3, fx + 3))
        return map_coordinates(g, [Y / h * fy + 1, X / w * fx + 1], order=3) * 2 - 1
    u = X / w * 9 + low(2, 3, seed + 1) * 1.3 + low(4, 7, seed + 2) * 0.35
    for _ in range(r.integers(1, 3)):                           # 节疤：木纹绕过去
        kx, ky = r.uniform(0.25, 0.75) * w, r.uniform(0.15, 0.85) * h
        d2 = ((X - kx) / (0.13 * w)) ** 2 + ((Y - ky) / (0.40 * w)) ** 2
        u += 1.5 * np.exp(-d2) * np.sign(X - kx)
    f = u - np.floor(u)
    per = np.random.default_rng(seed + 3).random(64)[(np.floor(u).astype(int)) % 64]
    broken = low(5, 14, seed + 4)
    line = np.clip(1 - np.abs(f - 0.5) / (0.05 + 0.05 * per), 0, 1) * (broken > -0.35)
    band = np.where(per > 0.66, 1.10, np.where(per > 0.33, 1.0, 0.90))
    fine = low(60, 5, seed + 5)
    m = band * (1 + 0.05 * (fine > 0.25) - 0.06 * (fine < -0.3)) * (1 - 0.34 * line) * r.uniform(0.93, 1.06)
    m = gaussian_filter(m, 0.6)
    reg = out[y0:y1, x0:x1]
    flat = (reg.mean(-1) > 0.30)[..., None]                     # 板缝的深色线不动
    warm = np.stack([m, m ** 1.12, m ** 1.28], -1)
    out[y0:y1, x0:x1] = np.where(flat, np.clip(reg * warm, 0, 1), reg)


for i, (p, q) in enumerate(((0, 124), (124, 221), (221, 318.5), (318.5, 424))):
    plank(p, q, 420, 800, 100 + i * 10)
for i in range(4):
    plank(462 + i * 54, 462 + (i + 1) * 54, 66, 402, 300 + i * 10)
img = (out * 255).astype(np.uint8)
if im.mode == 'RGBA':
    img = np.dstack([img, np.asarray(im)[..., 3]])
Image.fromarray(img).save(src)
Image.fromarray(img[..., :3]).resize((900, 900)).save('/tmp/rocklog/table2.png')
