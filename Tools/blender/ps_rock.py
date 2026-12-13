# 《木垒》山岩 / 远山 / 石块 / 积木树 / 草丛（12-11 第二版，按概念图：凿面大石块垒成的小石山 + 草皮顶 + 背后不整齐的岩脊）
# 用法：Blender -b -P ps_rock.py -- <输出目录> [分辨率]      产物：rock.fbx + tex/rock_{albedo,mask,normal}.png + report.txt
# 和积木城同一条流程（ps_props.py）：部件 → 体素高模 → 几何磨损 → 减面低模 → 烘 albedo / mask（AO、笔触、棱线）/ normal，
# 所以在 Unity 里用同一个 PaperSiege/Block 着色器（手绘明暗 + 细描边 + 棱线），和积木城是一套画风。
# 石头基准色取自灰石积木在游戏里的实际颜色（stone_albedo × _BareTint ≈ #9EA1A3）。
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
src = open(os.path.join(HERE, 'ps_props.py'), encoding='utf-8').read()
assert src.rstrip().endswith('main()')
src = src.rstrip()[:-len('main()')]                              # 只借函数，不跑它的 main
src = src.replace("bump.inputs['Distance'].default_value = 0.0018", "bump.inputs['Distance'].default_value = 0.005")
exec(compile(src, os.path.join(HERE, 'ps_props.py'), 'exec'), globals())

g = 0.25                                                         # 笔触 / 磕碰的尺度：石山比单块积木大 5 倍，笔触跟着放大
PREFIX = 'rock'
SHOTS = os.path.abspath(os.path.join(HERE, '../../Docs/进度截图/1211_山岩'))
H = 0.55                                                         # 敌方山岩平台离地高
# 12-12 用户：敌方平台不要太平 → 平地只留 18 关敌城 + 投石机实际占的范围（Blender 坐标：x = −Unity x，y = −Unity z，+y 朝玩家），
# 城外一圈做小丘 / 岩脊前的坡 / 朝玩家缓缓下降的前坡；草皮单独建网格（不进体素高模），边缘往下翻成圆唇
FX0, FX1, FY0, FY1 = -1.02, 0.98, -0.74, 0.74                    # 敌方平地（城 x[−0.92,0.52]、投石机到 0.85，各留 5 cm）
AX, AY = 1.44, 1.08                                              # 草皮外轮廓半轴（超椭圆）
HH = {}                                                          # 每个模型的岩体高度（patches 里山脚上色用）

STONES = ['9ea1a3', '8f9397', 'a9aaa8', '969ba2', 'a39f98', '878c93']
EARTH, TURF = '4b3b2d', '7f8a53'   # 12-12：土芯压暗（石缝里露出来像阴影里的泥土，不抢眼）
ROCK = lambda c: dict(col=c, wear=0.0, grain=0.12)


def sstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


class Outline:
    """超椭圆外轮廓 + 低频起伏；front 不为空时朝玩家那边（+y）切直（我方石山正面是一堵直壁，不往玩家脚下伸）"""
    def __init__(s, ax, ay, n=4.0, wob=0.0, front=None, seed=0):
        s.ax, s.ay, s.n, s.wob, s.front = ax, ay, n, wob, front
        r = random.Random(seed)
        s.ph = [r.uniform(0, 6.28) for _ in range(4)]

    def pt(s, a, scale=1.0):
        c, si = math.cos(a), math.sin(a)
        r = (abs(c / s.ax) ** s.n + abs(si / s.ay) ** s.n) ** (-1.0 / s.n)
        w = 1 + s.wob * (math.sin(a * 3 + s.ph[0]) * 0.55 + math.sin(a * 7 + s.ph[1]) * 0.3 + math.sin(a * 13 + s.ph[2]) * 0.15)
        x, y = c * r * scale * w, si * r * scale * w
        if s.front is not None:
            y = min(y, s.front)
        return x, y


OL = Outline(AX, AY, 3.4, 0.045, None, 3)


def selli(a, s=1.0, n=4.0):
    return OL.pt(a, s)


def hull(rng, size, c, yaw=0.0, n=16, tilt=0.12, flat=0.35):
    """一块凿出来的石头：在长方体表面附近撒点取凸包 → 大平面 + 利落的棱，不圆也不方"""
    sx, sy, sz = size
    bm = bmesh.new()
    for i in range(n):
        p = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1)))
        k = max(abs(p.x), abs(p.y), abs(p.z))
        p /= k                                                  # 推到立方体表面
        p *= rng.uniform(0.86, 1.0)
        # 角往里收，免得是个盒子
        q = (abs(p.x) ** 4 + abs(p.y) ** 4 + abs(p.z) ** 4) ** 0.25
        p *= 1.0 / max(1.0, q * (1.0 - flat * 0.2))
        bm.verts.new((p.x * sx / 2, p.y * sy / 2, p.z * sz / 2))
    r = bmesh.ops.convex_hull(bm, input=bm.verts)
    bmesh.ops.delete(bm, geom=list({e for e in r['geom_interior'] + r['geom_unused'] if isinstance(e, bmesh.types.BMVert)}), context='VERTS')
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(9), verts=bm.verts, edges=bm.edges)
    m = Matrix.Translation(Vector(c)) @ Matrix.Rotation(yaw, 4, 'Z') @ Matrix.Rotation(rng.uniform(-tilt, tilt), 4, 'X') @ Matrix.Rotation(rng.uniform(-tilt, tilt), 4, 'Y')
    bmesh.ops.transform(bm, verts=bm.verts, matrix=m)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = obj_from_bm('stone', bm)
    md = ob.modifiers.new('b', 'BEVEL')
    md.width = min(size) * 0.045
    md.segments = 2
    md.limit_method = 'ANGLE'
    md.angle_limit = math.radians(22)
    apply_mods(ob)
    return ob


def slab(rng, scale, z1, z0, n=88, wob=0.02, drip=0.0, taper=1.0):
    """超椭圆薄片：顶面 z1、底面 z0；drip = 草皮边缘往下垂的参差"""
    bm = bmesh.new()
    top, bot = [], []
    ph = [rng.uniform(0, 6.28) for _ in range(4)]
    for i in range(n):
        a = i / n * 2 * math.pi
        w = 1 + wob * (math.sin(a * 5 + ph[0]) * 0.5 + math.sin(a * 11 + ph[1]) * 0.3 + math.sin(a * 23 + ph[2]) * 0.25)
        x, y = selli(a, scale * w)
        top.append(bm.verts.new((x, y, z1)))
        d = drip * max(0.0, math.sin(a * 17 + ph[3]) * 0.6 + math.sin(a * 31 + ph[1]) * 0.5) + rng.uniform(0, drip * 0.25)
        bot.append(bm.verts.new((x * taper, y * taper, z0 - d)))
    bm.faces.new(top)
    bm.faces.new(list(reversed(bot)))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((top[i], bot[i], bot[j], top[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return obj_from_bm('slab', bm)


def course(rng, parts, scale, zc, hgt, width, depth, start, ol=None, hf=None, follow=0.0, jit=(-0.025, 0.045), top=None):
    """沿轮廓排一圈石头（按弧长，大小不一、略微前后错开）；follow > 0 时石头高度跟着轮廓处草皮的高低走。
    top 不为空：石头顶面 = 该处草皮边高度 + top + 1.5～4.5 cm（12-12 用户：平台别像桌布——顶层石头要高出草皮边，把土和草圈在里面）"""
    ol = ol or OL
    N = 720
    pts = [ol.pt(i / N * 2 * math.pi, scale) for i in range(N + 1)]
    acc = [0.0]
    for i in range(N):
        acc.append(acc[-1] + math.hypot(pts[i + 1][0] - pts[i][0], pts[i + 1][1] - pts[i][1]))
    L = acc[-1]
    s, end = start, start + L
    while s < end - width[0] * 0.5:
        w = min(rng.uniform(*width), max(width[0] * 0.8, end - s))
        m = (s + w / 2) % L
        i = next(k for k in range(N) if acc[k + 1] >= m)
        (x0, y0), (x1, y1) = pts[i], pts[(i + 1) % N]
        yaw = math.atan2(y1 - y0, x1 - x0)
        nx, ny = math.sin(yaw), -math.cos(yaw)                  # 朝外
        o = rng.uniform(*jit)
        if ol.front is not None and ny > 0.6:
            o = -depth * rng.uniform(0.36, 0.5)                 # 我方石山正面：石头往里收，整面不往玩家脚下伸
        h = hgt * rng.uniform(0.86, 1.14)
        lift = hf(x0 / scale, y0 / scale) * follow if hf else 0.0
        z = zc + lift + rng.uniform(-0.02, 0.02)
        if top is not None:
            z = lift + top - h * 0.5 + rng.uniform(0.035, 0.065)     # 凸包削角后顶面约低 2 cm，这里先补上
        parts.append(tag(hull(rng, (w * 1.1, depth * rng.uniform(0.9, 1.15), h), (x0 + nx * o, y0 + ny * o, z), yaw), ROCK(rng.choice(STONES))))
        s += w


def nz2(x, y, f, o):
    return noise.noise(Vector((x * f + o, y * f - o * 0.7, o * 0.31)))


KNOLLS = ((1.20, -0.10, 0.34, 0.12), (0.72, -0.96, 0.30, 0.09), (-0.88, -0.93, 0.32, 0.08), (-1.28, 0.28, 0.26, 0.06), (1.05, 0.62, 0.22, 0.04))


def h_enemy(x, y):
    """敌方岩顶高度场：平地内严格为 0；两侧和背后起小丘、朝玩家（+y）缓缓往下"""
    dx = max(0.0, x - FX1, FX0 - x)
    dyb, dyf = max(0.0, FY0 - y), max(0.0, y - FY1)
    d = max(dx, dyb, dyf)
    if d <= 0.0:
        return 0.0
    n = nz2(x, y, 2.3, 7.7) + 0.4 * nz2(x, y, 6.1, 3.1)
    hu = sstep(0.0, 0.25, math.hypot(dx, dyb)) * (0.045 + 0.03 * n)
    for cx, cy, r, hh in KNOLLS:
        q = math.hypot(x - cx, y - cy) / r
        if q < 1.0:
            hu += hh * (1 - q * q) ** 2
    wf = sstep(0.0, 0.10, dyf) * (1.0 - 0.6 * sstep(0.0, 0.2, dx))
    hf = -0.06 * sstep(0.0, 0.32, dyf) + 0.008 * n
    return sstep(0.0, 0.08, d) * (hu * (1.0 - wf) + hf * wf)


def turf_mesh(name, ol, hf, rings=30, segs=144, lip=0.012, lipw=0.035, skirt=0.02, drip=0.0, seed=0):
    """草皮网格：中心一点 + 一圈圈沿轮廓的环，高度取高度场；外缘下翻 4～5 cm（地面着色器把陡面画成深褐色泥土 = 草皮下的土层），藏在高出草皮的顶层石头后面
    （12-12 用户：别像桌布——原来 4～6 cm 的垂边盖在石头上，像一块布）。
    UV = Blender xy（米），裙边按“往外翻开”展开，草地着色器在侧面不拉伸"""
    rng = random.Random(seed)
    bm = bmesh.new()
    uv = {}
    c = bm.verts.new((0.0, 0.0, hf(0.0, 0.0)))
    uv[c] = (0.0, 0.0)
    ph = [rng.uniform(0, 6.28) for _ in range(3)]
    rows = []
    for r in range(1, rings + 1):
        sc = r / rings
        row = []
        for k in range(segs):
            a = k / segs * 2 * math.pi
            x, y = ol.pt(a, sc)
            ex, ey = ol.pt(a, 1.0)
            dist = (1.0 - sc) * math.hypot(ex, ey)
            z = hf(x, y) - lip * (1.0 - sstep(0.0, lipw, dist)) ** 2
            v = bm.verts.new((x, y, z))
            uv[v] = (x, y)
            row.append(v)
        rows.append(row)
    # 裙边：唇边外 1 cm 往下一圈，再往下垂参差
    for step, (grow, dz) in enumerate(((1.006, skirt * 0.6), (1.008, None))):
        row = []
        for k in range(segs):
            a = k / segs * 2 * math.pi
            x, y = ol.pt(a, 1.0)
            ez = rows[-1][k].co.z
            nx, ny = x * (grow - 1.0), y * (grow - 1.0)
            if dz is None:
                d = drip * max(0.0, math.sin(a * 17 + ph[0]) * 0.6 + math.sin(a * 31 + ph[1]) * 0.5) + rng.uniform(0, drip * 0.25)
                dz = skirt + d
            z = ez - dz
            v = bm.verts.new((x + nx, y + ny, z))
            L = math.hypot(x, y) or 1.0
            uv[v] = (x + x / L * (ez - z), y + y / L * (ez - z))
            row.append(v)
            if step == 1:
                dz = None
        rows.append(row)
    for k in range(segs):
        bm.faces.new((c, rows[0][k], rows[0][(k + 1) % segs]))
    for i in range(len(rows) - 1):
        for k in range(segs):
            j = (k + 1) % segs
            bm.faces.new((rows[i][k], rows[i + 1][k], rows[i + 1][j], rows[i][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:                                           # 统一朝上 / 朝外
        if f.normal.z < -0.2:
            f.normal_flip()
    co2uv = {tuple(round(q, 6) for q in v.co): uv[v] for v in uv}   # obj_from_bm 会释放 bmesh，先记下
    ob = obj_from_bm(name, bm)
    uvl = ob.data.uv_layers.new(name='UVMap')
    for lp in ob.data.loops:
        co = ob.data.vertices[lp.vertex_index].co
        uvl.data[lp.index].uv = co2uv.get(tuple(round(q, 6) for q in co), (co.x, co.y))
    for pl in ob.data.polygons:
        pl.use_smooth = True
    return ob


TURFS = {}                                                       # 模型名 → 草皮网格构造函数（和岩体一起导出）


def crag(rng):
    HH['M_Rock'] = H
    TURFS['M_Rock'] = lambda: turf_mesh('M_Turf', OL, h_enemy, lip=0.014, lipw=0.04, skirt=0.05, drip=0.012, seed=11)
    parts = [tag(slab(rng, 0.93, -0.13, -H, taper=1.06), dict(col=EARTH, wear=0.0, grain=0.1))]     # 土芯（石缝里露出来的土）；顶面压在前坡草皮最低处以下
    course(rng, parts, 1.03, -0.37, 0.38, (0.36, 0.58), 0.36, 0.0, hf=h_enemy, follow=0.45)
    course(rng, parts, 0.965, -0.175, 0.36, (0.28, 0.50), 0.34, 0.21, hf=h_enemy, follow=1.0, top=0.0)   # 顶层加高往下伸，和下一层之间不留缝
    # 脚下几块半埋的
    for a, s in ((0.5, 0.2), (1.25, 0.26), (1.72, 0.18), (2.3, 0.22), (3.0, 0.2), (4.1, 0.24), (5.6, 0.22)):
        x, y = selli(a, 1.14)
        parts.append(tag(hull(rng, (s * 1.3, s, s * 0.9), (x, y, -H + s * 0.28), rng.uniform(0, 3)), ROCK(rng.choice(STONES))))
    # 背后的岩脊（Blender −Y = Unity +Z，背着玩家那边）：左高右低、中间有缺口，从草皮小丘里长出来
    ridge = ((-1.10, 0.30, 0.34), (-0.82, 0.52, 0.42), (-0.50, 0.40, 0.40), (-0.20, 0.22, 0.36), (0.12, 0.15, 0.34), (0.44, 0.27, 0.38), (0.76, 0.38, 0.40), (1.06, 0.20, 0.34))
    for x, top, w in ridge:
        y = -1.12 + 0.10 * abs(x) ** 3 + rng.uniform(-0.02, 0.02)
        ht = top + 0.40
        parts.append(tag(hull(rng, (w * 1.12, 0.36, ht), (x, y, top - ht / 2), rng.uniform(-0.25, 0.25), n=18, tilt=0.07), ROCK(rng.choice(STONES))))
    # 穿出草皮的石头：小丘上、两侧边上（露出 4～10 cm），让岩顶不像一块平板
    for x, y, s in ((1.24, -0.18, 0.20), (1.12, 0.05, 0.13), (0.70, -0.88, 0.16), (-0.90, -0.84, 0.15), (-1.30, 0.20, 0.14), (1.30, 0.48, 0.11), (-1.20, -0.55, 0.12), (0.30, -0.86, 0.10), (-0.40, -0.90, 0.12)):
        z = h_enemy(x, y)
        parts.append(tag(hull(rng, (s * 1.35, s * 1.1, s * 1.1), (x, y, z - s * 0.12), rng.uniform(0, 3), tilt=0.2), ROCK(rng.choice(STONES))))
    return parts


# ── 我方石山（12-12 用户：我们的桌子也换成和敌方一样的小石山平台）──────────────────────────────
# 岩顶 = 桌面（0.9 × 0.6 m，原点在顶面中心）；正面（+y 朝玩家）切成直壁不往脚下伸，两侧和背后往下散开；背后矮、不挡看敌城。
# 三种高度（0.65 / 0.8 / 0.95 m），Unity 按实际桌高挑最近的一种，再在 ±10% 内微调，石头不会被压扁
PX, PY = 0.45, 0.30
OLP = Outline(0.555, 0.405, 5.0, 0.02, 0.315, 5)
OLPC = Outline(0.555, 0.405, 5.0, 0.02, 0.21, 5)       # 土芯正面再往里退一截，正面露的是石头不是土


def h_player(x, y):
    dx = max(0.0, abs(x) - PX)
    dyb, dyf = max(0.0, -PY - y), max(0.0, y - PY)
    d = max(dx, dyb, dyf)
    if d <= 0.0:
        return 0.0
    n = nz2(x, y, 5.0, 2.2)
    hu = 0.022 + 0.012 * n
    for cx, cy, r, hh in ((-0.50, -0.36, 0.16, 0.05), (0.52, -0.30, 0.13, 0.035), (0.0, -0.40, 0.12, 0.02)):
        q = math.hypot(x - cx, y - cy) / r
        if q < 1.0:
            hu += hh * (1 - q * q) ** 2
    wf = sstep(0.0, 0.02, dyf)
    return sstep(0.0, 0.045, d) * (hu * (1 - wf) - 0.012 * wf)


def hill(Hh):
    def f(rng):
        name = f'M_Hill{int(round(Hh * 100))}'
        HH[name] = Hh
        TURFS[name] = lambda: turf_mesh(name.replace('M_Hill', 'M_HillTurf'), OLP, h_player, rings=16, segs=112, lip=0.01, lipw=0.025, skirt=0.04, drip=0.01, seed=int(Hh * 100))
        parts = [tag(slab_ol(rng, OLPC, 0.93, -0.04, -Hh, taper=1.08), dict(col=EARTH, wear=0.0, grain=0.1))]
        zc, hgt, sc, k = -0.135, 0.28, 0.985, 0
        while True:
            # 越往下石头越大、越往外散（正面被 Outline.front 限住，只多出一点），石头前后错落大，不像一只石头箱子
            course(rng, parts, sc, zc, hgt, (0.17 + 0.03 * k, 0.30 + 0.05 * k), 0.20 + 0.03 * k, rng.uniform(0, 0.3), ol=OLP, hf=h_player if k == 0 else None, follow=1.0,
                   jit=(-0.02, 0.04) if k == 0 else (-0.03, 0.09), top=0.0 if k == 0 else None)
            if zc - hgt * 0.5 <= -Hh + 0.01:
                break
            k += 1
            hgt = 0.23 + 0.03 * k
            zc = max(zc - 0.175 - 0.012 * k, -Hh + hgt * 0.5 - 0.03)
            sc += 0.07
        for a, s in ((0.2, 0.12), (1.0, 0.10), (2.6, 0.13), (3.4, 0.11), (4.3, 0.12), (5.5, 0.10)):
            x, y = OLP.pt(a, sc + 0.08)
            parts.append(tag(hull(rng, (s * 1.3, s, s * 0.9), (x, y, -Hh + s * 0.28), rng.uniform(0, 3)), ROCK(rng.choice(STONES))))
        for x, y, s in ((-0.52, -0.34, 0.09), (0.54, -0.27, 0.07), (-0.53, 0.05, 0.06), (0.55, 0.12, 0.06)):
            parts.append(tag(hull(rng, (s * 1.35, s * 1.1, s * 1.1), (x, y, h_player(x, y) - s * 0.15), rng.uniform(0, 3), tilt=0.2), ROCK(rng.choice(STONES))))
        return parts
    return f


def slab_ol(rng, ol, scale, z1, z0, n=96, taper=1.0):
    """沿给定轮廓的实心厚片（土芯）"""
    bm = bmesh.new()
    top, bot = [], []
    for i in range(n):
        a = i / n * 2 * math.pi
        x, y = ol.pt(a, scale)
        bx, by = ol.pt(a, scale * taper)
        top.append(bm.verts.new((x, y, z1)))
        bot.append(bm.verts.new((bx, by, z0)))
    bm.faces.new(top)
    bm.faces.new(list(reversed(bot)))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((top[i], bot[i], bot[j], top[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return obj_from_bm('slab', bm)


def boulder(k):
    def f(rng):
        c = STONES[k * 2]
        p = [tag(hull(rng, (0.62, 0.48, 0.42), (0, 0, 0.16), 0.3, n=18), ROCK(c))]
        p.append(tag(hull(rng, (0.30, 0.26, 0.22), (0.36 if k else -0.34, -0.14, 0.07), 1.1), ROCK(STONES[k * 2 + 1])))
        return p
    return f


def mesa(k):
    """远山：竖向大石柱咬合成的平顶台地（按 1 m 宽建，Unity 里放大十几倍）。柱子都从地下长出来，不叠石头，所以没有缝也没有悬空"""
    def f(rng):
        p = []
        # x, y, 宽, 顶高
        cols = (((-0.40, 0.02, 0.30, 0.30), (-0.20, -0.02, 0.36, 0.50), (0.04, 0.02, 0.38, 0.56), (0.27, -0.02, 0.32, 0.40), (0.45, 0.03, 0.26, 0.22),
                  (-0.28, 0.20, 0.30, 0.26), (0.0, 0.22, 0.34, 0.33), (0.25, 0.20, 0.28, 0.20), (-0.10, -0.22, 0.32, 0.30), (0.18, -0.21, 0.30, 0.22)),
                ((-0.30, 0.02, 0.30, 0.28), (-0.10, 0.0, 0.32, 0.58), (0.10, -0.01, 0.34, 0.80), (0.29, 0.03, 0.28, 0.46), (0.43, 0.0, 0.22, 0.22),
                  (-0.14, 0.18, 0.28, 0.32), (0.10, 0.20, 0.30, 0.42), (-0.06, -0.19, 0.28, 0.30), (0.20, -0.18, 0.28, 0.36)),
                ((-0.52, 0.0, 0.28, 0.16), (-0.32, 0.02, 0.34, 0.29), (-0.08, -0.02, 0.36, 0.36), (0.17, 0.02, 0.36, 0.33), (0.40, 0.0, 0.30, 0.22), (0.56, 0.02, 0.22, 0.13),
                  (-0.18, 0.20, 0.32, 0.20), (0.12, 0.20, 0.30, 0.17), (-0.05, -0.20, 0.32, 0.18), (0.26, -0.18, 0.28, 0.15)))[k]
        for x, y, w, h in cols:
            ht = h + 0.14
            p.append(tag(hull(rng, (w * 1.16, w * 1.02, ht), (x, y, h - ht / 2), rng.uniform(-0.35, 0.35), n=26, tilt=0.04), ROCK(rng.choice(STONES))))
        for i in range(9):                                      # 山脚一圈半埋的碎石，贴着柱脚
            a = i / 9 * 6.28 + rng.uniform(-.2, .2)
            s = rng.uniform(0.13, 0.20)
            ex = 0.60 if k == 2 else 0.46
            p.append(tag(hull(rng, (s * 1.4, s * 1.1, s), (math.cos(a) * ex, math.sin(a) * 0.30, s * 0.16), a), ROCK(rng.choice(STONES))))
        return p
    return f


def tree(tiers, cols, R, hT):
    """积木树：和积木城尖塔顶同样的做法（一层层瓦檐似的树冠、檐口参差），上漆、棱上磨出裸木"""
    def f(rng):
        tr = cylinder('trunk', 0.062, 0.40, verts=10, r_top=0.05)
        p = [tag(finish(tr, rng, 0.008, seg=2), dict(col='8d6746', wear=0.0, grain=0.9, bare=0.0))]
        z = 0.26
        for k in range(tiers):
            t = k / tiers
            r0 = R * (1 - t) ** 0.85
            h = hT / tiers * 1.5
            for j in range(2):                                  # 每层两道檐
                rr, zz = r0 * (1.0 - 0.36 * j), z + h * 0.36 * j
                c = cylinder('tier', rr, h * 0.62, verts=20, c=(0, 0, zz), r_top=rr * 0.34)
                for v in c.data.vertices:
                    if v.co.z < zz + 0.002:
                        i = int(round(math.atan2(v.co.y, v.co.x) / (2 * math.pi / 20)))
                        q = 1.0 + (0.07 if i % 2 else -0.04) + rng.uniform(-0.02, 0.02)
                        v.co.x *= q
                        v.co.y *= q
                        v.co.z -= 0.012 if i % 2 else 0.0
                p.append(tag(finish(c, rng, 0.008, seg=2, angle=40), dict(col=cols[(k + j) % len(cols)], wear=0.6, grain=0.45)))
            z += hT / tiers
        p.append(tag(cylinder('tip', 0.035, 0.12, verts=8, c=(0, 0, z - 0.02), r_top=0.012), dict(col='8d6746', wear=0.0, grain=0.8)))
        return p
    return f


def tuft(rng):
    """一丛草：十来片削出来的细长草叶，根部散开成一小圈，中间高、外圈矮而外弯。按 0.5 m 高建，Unity 里缩到十几厘米"""
    p = []
    for i in range(12):
        inner = i < 4
        a = i / (4 if inner else 8) * 6.28 + rng.uniform(-.35, .35)
        L = rng.uniform(0.36, 0.50) if inner else rng.uniform(0.20, 0.36)
        lean = rng.uniform(0.05, 0.22) if inner else rng.uniform(0.35, 0.75)
        w = rng.uniform(0.024, 0.032)
        r0 = rng.uniform(0.01, 0.04) if inner else rng.uniform(0.05, 0.10)
        bm = bmesh.new()
        ring = []
        for k, (t, ww) in enumerate(((0, 0.75), (0.35, 1.0), (0.7, 0.72), (1.0, 0.25))):
            c = Vector((math.sin(lean * t) * L * t, 0, L * t * math.cos(lean * t)))
            ring.append([bm.verts.new(c + Vector((sx * 0.013 * (1 - t * 0.3), sy * w * ww, 0))) for sx, sy in ((-1, 0), (0, -1), (1, 0), (0, 1))])
        for k in range(3):
            for j in range(4):
                bm.faces.new((ring[k][j], ring[k][(j + 1) % 4], ring[k + 1][(j + 1) % 4], ring[k + 1][j]))
        bm.faces.new(list(reversed(ring[0])))
        bm.faces.new(ring[3])
        bmesh.ops.transform(bm, verts=bm.verts, matrix=Matrix.Rotation(a, 4, 'Z') @ Matrix.Translation((r0, 0, -0.015)))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        p.append(tag(obj_from_bm('blade', bm), dict(col=rng.choice(['7d8a55', '6f7f4c', '8f9460', 'a39a5e']), wear=0.0, grain=0.3)))
    return p


ITEMS = [   # 名字、函数、体素（米）、磨损、低模面数、LOD1 比例
    ('M_Rock',     crag,        0.0085, 0.8, 13000, 0.3),
    ('M_Boulder',  boulder(0),  0.0075, 0.7, 700, 0.35),
    ('M_BoulderB', boulder(1),  0.0075, 0.7, 700, 0.35),
    ('M_MesaA',    mesa(0),     0.0085, 0.5, 2200, 0.4),
    ('M_MesaB',    mesa(1),     0.0085, 0.5, 2200, 0.4),
    ('M_MesaC',    mesa(2),     0.0085, 0.5, 2200, 0.4),
    ('M_TreeA',    tree(3, ['7f8f63', '6f8458'], 0.36, 0.78), 0.0065, 0.35, 1900, 0.3),
    ('M_TreeB',    tree(2, ['5f877c', '6d958e'], 0.34, 0.58), 0.0065, 0.35, 1500, 0.3),
    ('M_TreeC',    tree(4, ['74875c', '8d9773'], 0.33, 1.06), 0.0065, 0.35, 2300, 0.3),
    ('M_Tuft',     tuft,        0.0042, 0.0, 420, 0.45),
    ('M_Hill65',   hill(0.65),  0.0065, 0.8, 6500, 0.3),
    ('M_Hill80',   hill(0.80),  0.0065, 0.8, 7200, 0.3),
    ('M_Hill95',   hill(0.95),  0.0065, 0.8, 7900, 0.3),
]
# 分三张图集：rock = 近处看的敌方山岩和石块，hill = 我方石山（三种高度），world = 远山、树、草
SET = sys.argv[-1] if sys.argv[-1] in ('rock', 'world', 'hill') else 'rock'
GROUP = lambda n: 'rock' if n.startswith(('M_Rock', 'M_Boulder')) else 'hill' if n.startswith('M_Hill') else 'world'
ITEMS = [it for it in ITEMS if GROUP(it[0]) == SET]
PREFIX = SET


def press_flat(ob, name):
    """平地范围内的岩体一律压到草皮下 6 mm（被草皮盖着看不见；防止石头顶穿草皮）"""
    if name not in TURFS:
        return
    for v in ob.data.vertices:
        x, y = v.co.x, v.co.y
        inside = (FX0 - 0.01 <= x <= FX1 + 0.01 and FY0 - 0.01 <= y <= FY1 + 0.01) if name == 'M_Rock' else (abs(x) <= PX + 0.01 and abs(y) <= PY + 0.01)
        if inside and v.co.z > -0.006:
            v.co.z = -0.006
    ob.data.update()


def flatten(ob):
    """平台范围内严格压平到 0；最低不低于 −H"""
    for v in ob.data.vertices:
        q = (abs(v.co.x / AX) ** 4 + abs(v.co.y / AY) ** 4) ** 0.25
        if v.co.z > -0.045 and ((abs(v.co.x) < RX + 0.03 and abs(v.co.y) < RY + 0.02) or (q < 0.965 and abs(v.co.z) < 0.014)):
            v.co.z = 0.0
        if v.co.z < -H + 0.004:
            v.co.z = -H
    ob.data.update()


def patches(name, co, nr, pcol):
    """按位置 / 朝向上色：顶上和凹处的苔、草皮深浅色块、土路痕迹。边界是硬的笔触形状，不做渐变"""
    def nz(p, f, o=0.0):
        return np.array([noise.noise(Vector(q) * f + Vector((o, o * 1.7, o * 0.3))) for q in p])
    stone = np.abs(pcol[:, 0] - pcol[:, 2]) < 0.06
    up = nr[:, 2]
    if name.startswith(('M_Rock', 'M_Boulder', 'M_Mesa', 'M_Hill')):
        f = 4.5 if name != 'M_Rock' else 5.0
        n1, n2 = nz(co, f), nz(co, f * 3.2, 9.0)
        v = n1 + n2 * 0.4
        moss = stone & (up > 0.45) & (v > (-0.12 if 'Mesa' in name else 0.10))
        pcol[moss, :3] = np.array(lin('758050'))
        pcol[stone & (up > 0.55) & (v > 0.30), :3] = np.array(lin('8b9059'))
        # 同一块石头里也有两三个明度的大色块（凿面感）
        sh = stone & ~moss & (n2 > 0.18)
        pcol[sh, :3] *= 1.14
        sh = stone & ~moss & (n2 < -0.22)
        pcol[sh, :3] *= 0.86
    if name in HH:
        # 山脚草色爬上来一点
        low = (co[:, 2] < -HH[name] + 0.05 + 0.05 * n1) & (np.abs(up) < 0.9)
        pcol[low, :3] = np.array(lin('758050'))


def main():
    reset()
    setup_cycles()
    report, pairs, extra = [], [], []
    for k, (name, fn, vox, level, target, _) in enumerate(ITEMS):
        rng = random.Random(1211 + k * 7)
        s, fp, attrs = join_parts(fn(rng), name + '_SRC')
        hi = s.copy()
        hi.data = s.data.copy()
        hi.name = name + '_HI'
        link(hi)
        damage_p(hi, rng, vox, level)
        press_flat(hi, name)
        co, pcol, pmat, idx = transfer_attrs(hi, s, fp, attrs)
        _, nr = arrays(hi.data)
        patches(name, co, nr, pcol)
        set_attrs(hi, pcol, pmat)
        bpy.data.objects.remove(s, do_unlink=True)
        lo = make_low(hi, name, target)
        press_flat(lo, name)
        tris, nonman = mesh_report(lo)
        v = np.array([p.co[:] for p in lo.data.vertices])
        line = f'{name:10s} 低模 {tris:5d} 非流形边 {nonman} 高模面 {len(hi.data.polygons)} 包围盒 {v.min(0).round(3).tolist()} ~ {v.max(0).round(3).tolist()}'
        if name in TURFS:
            Hh = HH[name]
            # 底面永远看不到：删掉，贴图面积留给石头
            bm = bmesh.new()
            bm.from_mesh(lo.data)
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -0.9 and f.calc_center_median().z < -Hh + 0.01], context='FACES')
            bm.to_mesh(lo.data)
            bm.free()
            # 草皮单独一片（Unity 里用草地着色器画、也当碰撞面）
            turf = TURFS[name]()
            extra.append(turf)
            tv = turf.data.vertices
            if name == 'M_Rock':
                flat = [v.co.z for v in tv if FX0 <= v.co.x <= FX1 and FY0 <= v.co.y <= FY1]
            else:
                flat = [v.co.z for v in tv if abs(v.co.x) <= PX and abs(v.co.y) <= PY]
            zs = [v.co.z for v in tv]
            line += f'\n  草皮 {turf.name} {len(turf.data.polygons)} 面，平地 {len(flat)} 点高度 {min(flat):.4f} ~ {max(flat):.4f}，整体 {min(zs):.3f} ~ {max(zs):.3f}'
            # 岩体不能从平地里冒出来（会顶穿草皮）
            tree_ = BVHTree.FromPolygons([p.co for p in lo.data.vertices], [list(p.vertices) for p in lo.data.polygons])
            if name == 'M_Rock':
                grid = [(x, y) for x in np.linspace(FX0, FX1, 41) for y in np.linspace(FY0, FY1, 31)]
            else:
                grid = [(x, y) for x in np.linspace(-PX, PX, 31) for y in np.linspace(-PY, PY, 21)]
            pok = [tree_.ray_cast(Vector((x, y, 2)), Vector((0, 0, -1)))[0] for x, y in grid]
            pz = [h.z for h in pok if h is not None]
            line += f'\n  平地下岩体最高 {max(pz):.4f}（要求 < -0.004）'
        report.append(line)
        print(line, flush=True)
        pairs.append((lo, hi))
    bake(pairs)
    lows = [l for l, h in pairs]
    lods = [make_lod(l, it[5]) for l, it in zip(lows, ITEMS)]
    for lod, it in zip(lods, ITEMS):
        press_flat(lod, it[0])
    for lod in lods:
        report.append(f'{lod.name:16s} {mesh_report(lod)[0]}')
    for l, h in pairs:
        bpy.data.objects.remove(h, do_unlink=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, PREFIX + '.blend'))
    export(lows + lods + extra)
    open(os.path.join(OUT, 'report.txt'), 'w').write('\n'.join(report) + '\n')
    render_tiles(lows)


main()
