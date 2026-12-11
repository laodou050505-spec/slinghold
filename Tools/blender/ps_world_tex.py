# 《木垒》沉浸场景的三张手绘贴图（12-11）：
#   clouds.png        天空全景云（横 = 方位 360°，竖 = 仰角 0～70°）。R 轮廓 G 明暗三层 B 每朵云的编号（云量少的时段只留一部分）
#   ground_field.png  地面色块场（64 m 见方，R/G 可平铺）。R 深浅 G 枯草 B 土路（桌子 → 山岩） A 树影（运行时按树的位置画进去）
#   ground_dab.png    笔触（2.4 m 见方，可平铺）。R 每一笔的随机值（色块边缘靠它变成手绘的笔触边） G 草叶短线
# 用法：python3 ps_world_tex.py <输出目录>
import sys, os, math
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, map_coordinates

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(1211)


def tile_noise(n, f, seed, fy=None):
    """可平铺的平滑噪声（频域外的做法：小随机格点三次插值、环绕）"""
    r = np.random.default_rng(seed)
    fy = fy or f
    g = r.random((fy, f))
    y = np.arange(n) / n * fy
    x = np.arange(n) / n * f
    Y, X = np.meshgrid(y, x, indexing='ij')
    v = map_coordinates(g, [Y, X], order=3, mode='grid-wrap')
    return v


def norm(a):
    lo, hi = np.percentile(a, 1), np.percentile(a, 99)
    return np.clip((a - lo) / (hi - lo), 0, 1)


# ── 地面笔触 ───────────────────────────────────────────────
def dabs(n=1024):
    val = np.full((n, n), 0.5, np.float32)
    ang = norm(tile_noise(n, 3, 5)) * 0.9 - 0.45                # 笔触大致横着走，慢慢转向
    for layer, (cnt, L0, L1, W0, W1) in enumerate(((900, 110, 220, 26, 48), (1500, 60, 130, 12, 26), (1300, 30, 80, 5, 11))):
        for _ in range(cnt):
            cx, cy = rng.random(2) * n
            L, W = rng.uniform(L0, L1) / 2, rng.uniform(W0, W1) / 2
            a = ang[int(cy), int(cx)] + rng.normal(0, 0.12)
            R = int(L + W) + 2
            yy, xx = np.mgrid[-R:R + 1, -R:R + 1]
            u = xx * math.cos(a) + yy * math.sin(a)
            v = -xx * math.sin(a) + yy * math.cos(a) + (u / L) ** 2 * W * rng.uniform(-0.6, 0.6)
            # 干笔触：两头参差（按 v 分成几缕，各缕长短不同）
            k = np.clip(((v / W + 1) * 4).astype(int), 0, 7)
            ends = rng.uniform(0.72, 1.0, 8)[k]
            m = (np.abs(v) < W * np.sqrt(np.clip(1 - (u / L) ** 4 * 0.6, 0, 1))) & (np.abs(u) < L * ends)
            iy, ix = (yy + int(cy)) % n, (xx + int(cx)) % n
            val[iy[m], ix[m]] = rng.random()
    # 草叶短线：一簇 3～6 根，往上挑
    ink = np.zeros((n, n), np.float32)
    for _ in range(230):
        cx, cy = rng.random(2) * n
        for j in range(rng.integers(3, 7)):
            L = rng.uniform(12, 30)
            a = -math.pi / 2 + rng.uniform(-0.5, 0.5)
            x0, y0 = cx + j * rng.uniform(4, 8), cy + rng.uniform(-3, 3)
            for s in np.linspace(0, 1, 40):
                w = 2.4 * (1 - s) + 0.5
                x, y = x0 + math.cos(a) * L * s, y0 + math.sin(a) * L * s
                r = int(w) + 1
                for yy in range(-r, r + 1):
                    for xx in range(-r, r + 1):
                        c = max(0.0, min(1.0, w - math.hypot(xx, yy) + 0.5))
                        Y, X = int(y + yy) % n, int(x + xx) % n
                        ink[Y, X] = max(ink[Y, X], c)
    val = gaussian_filter(val, 0.7, mode='wrap')
    img = np.stack([val, ink, np.zeros_like(val)], -1)
    Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)).save(os.path.join(OUT, 'ground_dab_mask.png'))
    return val, ink


# ── 地面色块场 ─────────────────────────────────────────────
def field(n=512):
    # 横向拉长（纵向频率高一倍多），像概念图里一道一道的大笔触
    a = tile_noise(n, 13, 11, 34) + tile_noise(n, 29, 12, 74) * 0.5 + tile_noise(n, 5, 13, 9) * 0.7
    b = tile_noise(n, 10, 21, 27) + tile_noise(n, 24, 22, 62) * 0.45
    a, b = norm(a), norm(b)
    # 挑一块好看的放在玩家脚边：5 米内以绿草为主、枯草两三成、深浅都有（图可平铺，整体平移不影响接缝）
    best = None
    c = n // 2
    r = int(5 * n / 64)
    yy, xx = np.mgrid[-r:r + 1, -r:r + 1]
    disk = (xx ** 2 + yy ** 2) < r * r
    for sy in range(0, n, 16):
        for sx in range(0, n, 16):
            wa = np.roll(a, (sy, sx), (0, 1))[c - r:c + r + 1, c - r:c + r + 1][disk]
            wb = np.roll(b, (sy, sx), (0, 1))[c - r:c + r + 1, c - r:c + r + 1][disk]
            dry, dark, light = (wb > 0.66).mean(), (wa < 0.40).mean(), (wa > 0.68).mean()
            sc = abs(dry - 0.20) * 2 + abs(dark - 0.32) + abs(light - 0.20)
            if best is None or sc < best[0]:
                best = (sc, sy, sx, dry, dark, light)
    print('脚边色块：枯草 %.2f 深草 %.2f 浅草 %.2f' % best[3:])
    a, b = np.roll(a, best[1:3], (0, 1)), np.roll(b, best[1:3], (0, 1))
    # 土路：贴图中心 = 桌子，上方（+v）= 敌城；图像第 0 行是 v=1
    m = 64.0 / n
    yy, xx = np.mgrid[0:n, 0:n]
    X, Z = (xx + 0.5 - n / 2) * m, (n / 2 - yy - 0.5) * m
    cx = 0.12 * np.sin(Z * 1.5) + 0.2 * np.clip(Z / 3, 0, 1)
    w = 0.42 + 0.22 * np.clip((Z - 1.2) / 1.2, 0, 1) + 0.12 * np.sin(Z * 2.3 + 1)
    d = np.abs(X - cx) / w
    path = np.clip(1.5 - d, 0, 1) * np.clip((Z + 0.9) / 0.6, 0, 1) * np.clip((3.4 - Z) / 0.6, 0, 1)
    ring = np.exp(-((np.hypot((X - 0.2) / 1.9, (Z - 2.9) / 1.55) - 1) / 0.13) ** 2) * 0.62   # 山岩脚下踩出来的一圈
    path = np.maximum(path, ring)
    img = np.stack([a, b, path, np.zeros_like(a)], -1)
    Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8), 'RGBA').save(os.path.join(OUT, 'ground_field_mask.png'))
    return a, b, path


# ── 云 ────────────────────────────────────────────────────
def clouds(W=4096, H=1024, EL=70.0):
    ppd = W / 360.0
    alpha = np.zeros((H, W), np.float32)
    tone = np.zeros((H, W), np.float32)
    ident = np.zeros((H, W), np.float32)
    # 手绘边：整张图共用的两层扰动
    wob = np.stack([norm(tile_noise(W, 220, 41))[:H] * 2 - 1, norm(tile_noise(W, 220, 42))[:H] * 2 - 1])
    wob2 = np.stack([norm(tile_noise(W, 620, 43))[:H] * 2 - 1, norm(tile_noise(W, 620, 44))[:H] * 2 - 1])
    wob3 = np.stack([norm(tile_noise(W, 70, 45))[:H] * 2 - 1, norm(tile_noise(W, 70, 46))[:H] * 2 - 1])
    # 横向宽笔触：明暗交界不走圆弧，走一笔一笔
    stroke = norm(tile_noise(W, 60, 47, 260))[:H] * 2 - 1
    light = np.array([-0.55, 0.62, 0.56])
    light /= np.linalg.norm(light)

    def paint(az, el, width, height, cid, rows=3, flat=0.16):
        """一朵积云：底平、顶上一团团鼓起。从后往前画球，每个球三层明度；球是按天上的角度画的（高处横向拉宽）"""
        st = 1.0 / max(0.35, math.cos(math.radians(el)))
        w, h = width * ppd * st, height / EL * H
        cx, base = az / 360 * W, H - el / EL * H
        puffs = []
        for r in range(rows):
            f = r / max(1, rows - 1)
            cnt = int(3 + 2 * f + width / 16)
            for i in range(cnt):
                t = (i + rng.uniform(0.2, 0.8)) / cnt * 2 - 1
                env = (1 - abs(t) ** 2.2) ** 0.8 * (0.62 + 0.38 * math.sin(t * 2.6 + cid * 40)) 
                rad = h * rng.uniform(0.34, 0.52) * (0.42 + 0.78 * env) * (1.08 - 0.30 * f)
                top = h * env * (1 - f) * rng.uniform(0.55, 0.85)
                puffs.append((f, cx + t * w / 2 * (0.82 + 0.18 * f), base - top - rad * 0.25, rad * st ** 0.5, rad))
        puffs.sort(key=lambda p: p[0])
        x0, x1 = int(cx - w * 0.75), int(cx + w * 0.75)
        y0, y1 = max(0, int(base - h * 1.9)), min(H, int(base + h * 0.5))
        yy, xx = np.mgrid[y0:y1, x0:x1]
        wx = xx % W
        dx = wob3[0][yy, wx] * 20 + wob[0][yy, wx] * 6 + wob2[0][yy, wx] * 1.2
        dy = wob3[1][yy, wx] * 13 + wob[1][yy, wx] * 4 + wob2[1][yy, wx] * 0.9
        X, Y = xx + dx, yy + dy
        A = np.zeros(X.shape, np.float32)
        T = np.zeros(X.shape, np.float32)
        bb = base + dy * 0.6 + np.sin(xx * 0.013 + cid * 9) * 5
        for f, px, py, rx, ry in puffs:
            u, v = (X - px) / rx, (py - Y) / ry
            rr = u * u + v * v
            m = (rr < 1) & (yy < bb)
            if not m.any():
                continue
            z = np.sqrt(np.clip(1 - rr, 0, 1))
            s = u * light[0] + v * light[1] + z * light[2]
            hgt = np.clip((base - Y) / h, 0, 1)                  # 整朵云：上亮下暗
            s = s * 0.60 + hgt * 0.55 - 0.17 + stroke[yy, wx] * 0.085
            q = np.where(s > 0.60, 1.0, np.where(s > 0.42, 0.66, np.where(s > 0.20, 0.30, 0.0)))
            T[m] = q[m]
            A[m] = 1
        # 底下拖一条薄的横笔触
        for _ in range(3):
            lx, ly, ll, lt = cx + rng.uniform(-.4, .4) * w, base + rng.uniform(-0.02, 0.10) * h, w * rng.uniform(0.18, 0.4), h * rng.uniform(0.025, 0.05)
            m = (np.abs(X - lx) < ll) & (np.abs(Y - ly) < lt * np.sqrt(np.clip(1 - ((X - lx) / ll) ** 2, 0, 1)))
            T[m & (A < 0.5)] = 0.28
            A[m] = 1
        m = A > 0.5
        alpha[yy[m], wx[m]] = 1
        tone[yy[m], wx[m]] = T[m]
        ident[yy[m], wx[m]] = cid

    def wisp(az, el, width, cid):
        st = 1.0 / max(0.35, math.cos(math.radians(el)))
        for k in range(4):
            lx, ly = az / 360 * W + rng.uniform(-.3, .3) * width * ppd * st, H - (el + rng.uniform(-1.2, 1.2)) / EL * H
            ll, lt = width * ppd * st * rng.uniform(0.2, 0.5), rng.uniform(8, 24)
            x0, x1, y0, y1 = int(lx - ll * 1.1), int(lx + ll * 1.1), max(0, int(ly - lt * 3)), min(H, int(ly + lt * 3))
            yy, xx = np.mgrid[y0:y1, x0:x1]
            wx = xx % W
            X, Y = xx + wob3[0][yy, wx] * 20, yy + wob3[1][yy, wx] * 9 + wob[1][yy, wx] * 1.6
            m = (np.abs(X - lx) < ll) & (np.abs(Y - ly) < lt * np.clip(1 - ((X - lx) / ll) ** 2, 0, 1))
            alpha[yy[m], wx[m]] = 1
            tone[yy[m], wx[m]] = np.where(Y < ly + lt * 0.1, 1.0, 0.62)[m]
            ident[yy[m], wx[m]] = cid

    # 先画高处的薄云，再画远处贴地平线的一排小云，最后画大积云（方位 0 = 敌城方向，正前方留出干净的天）
    for az, el, w in ((20, 46, 26), (75, 55, 30), (140, 44, 34), (205, 52, 30), (262, 48, 28), (322, 57, 30), (345, 35, 18)):
        wisp(az, el, w, rng.uniform(0.35, 1))
    for i in range(13):
        az = i / 13 * 360 + rng.uniform(-9, 9)
        paint(az, rng.uniform(3, 8), rng.uniform(16, 34), rng.uniform(3.5, 6.5), rng.uniform(0.1, 1), rows=2)
    big = ((318, 13, 38, 15, .05), (41, 15, 44, 17, .12), (88, 10, 40, 14, .5), (128, 20, 34, 12, .25), (172, 12, 50, 18, .08), (222, 21, 36, 13, .6), (262, 10, 46, 17, .2), (292, 27, 22, 7, .8), (8, 26, 24, 7.5, .45), (70, 33, 22, 7, .75), (150, 36, 26, 8, .7))
    for az, el, w, h, cid in big:
        paint(az, el, w, h, cid, rows=4)
    # 编号往外扩 12 像素：云边缘半透明的那一圈也要带着这朵云的编号，不然被藏掉的云会留一圈亮边
    from scipy.ndimage import distance_transform_edt
    dist, (iy, ix) = distance_transform_edt(alpha < 0.5, return_indices=True)
    ident = np.where(dist < 12, ident[iy, ix], 0.5)
    img = np.stack([gaussian_filter(alpha, 1.1, mode=('nearest', 'wrap')), gaussian_filter(tone, 0.9, mode=('nearest', 'wrap')), ident], -1)
    Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)).save(os.path.join(OUT, 'clouds_mask.png'))
    return img


val, ink = dabs()
a, b, path = field()
c = clouds()


# ── 预览：按“上午”配色合成一张，先离线看一眼再进 Unity ─────────────
def hexc(h):
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)]) / 255.0


H, W, _ = c.shape
up = np.sin(np.radians((1 - np.arange(H) / H) * 70))[:, None, None]
sky = hexc('d9e6ee') * (1 - up ** 0.55) + hexc('6f9fd8') * up ** 0.55
t = c[..., 1:2]
cl = hexc('b9bfd2') * (1 - t) + hexc('fffaf0') * t
A = np.clip((c[..., :1] - 0.35) / 0.3, 0, 1) * 0.96
Image.fromarray(((sky * (1 - A) + cl * A) * 255).astype(np.uint8)).resize((2048, 512)).save('/tmp/rocklog/sky_prev.png')
