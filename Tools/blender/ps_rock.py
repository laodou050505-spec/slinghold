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
H = 0.55                                                         # 平台离地高
RX, RY = 1.10, 0.80                                              # 平台严格水平的范围（半宽、半深）
AX, AY = 1.34, 1.04                                              # 草皮外轮廓半轴（超椭圆，包住上面的矩形）

STONES = ['9ea1a3', '8f9397', 'a9aaa8', '969ba2', 'a39f98', '878c93']
EARTH, TURF = '7d5b40', '7f8a53'
ROCK = lambda c: dict(col=c, wear=0.0, grain=0.12)


def selli(a, s=1.0, n=4.0):
    """超椭圆轮廓点（圆角矩形一样的外形）"""
    c, si = math.cos(a), math.sin(a)
    r = (abs(c / AX) ** n + abs(si / AY) ** n) ** (-1.0 / n)
    return c * r * s, si * r * s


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


def course(rng, parts, scale, zc, hgt, width, depth, start):
    """沿轮廓排一圈石头（按弧长，大小不一、略微前后错开）"""
    N = 720
    pts = [selli(i / N * 2 * math.pi, scale) for i in range(N + 1)]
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
        o = rng.uniform(-0.025, 0.045)
        h = hgt * rng.uniform(0.86, 1.14)
        parts.append(tag(hull(rng, (w * 1.1, depth * rng.uniform(0.9, 1.15), h), (x0 + nx * o, y0 + ny * o, zc + rng.uniform(-0.02, 0.02)), yaw), ROCK(rng.choice(STONES))))
        s += w


def crag(rng):
    parts = [tag(slab(rng, 0.93, -0.05, -H, taper=1.06), dict(col=EARTH, wear=0.0, grain=0.1))]     # 土芯（石缝里露出来的土）
    course(rng, parts, 1.03, -0.40, 0.33, (0.36, 0.58), 0.36, 0.0)
    course(rng, parts, 0.965, -0.165, 0.27, (0.28, 0.50), 0.34, 0.21)
    # 脚下几块半埋的
    for a, s in ((0.5, 0.2), (1.25, 0.26), (1.72, 0.18), (2.3, 0.22), (3.0, 0.2), (4.1, 0.24), (5.6, 0.22)):
        x, y = selli(a, 1.14)
        parts.append(tag(hull(rng, (s * 1.3, s, s * 0.9), (x, y, -H + s * 0.28), rng.uniform(0, 3)), ROCK(rng.choice(STONES))))
    # 背后的岩脊（Blender −Y = Unity +Z，背着玩家那边）：左高右低、中间有缺口，不是一堵墙
    ridge = ((-1.10, 0.30, 0.34), (-0.82, 0.52, 0.42), (-0.50, 0.40, 0.40), (-0.20, 0.22, 0.36), (0.12, 0.15, 0.34), (0.44, 0.27, 0.38), (0.76, 0.38, 0.40), (1.06, 0.20, 0.34))
    for x, top, w in ridge:
        y = -1.10 + 0.10 * abs(x) ** 3 + rng.uniform(-0.02, 0.02)
        ht = top + 0.40
        parts.append(tag(hull(rng, (w * 1.12, 0.36, ht), (x, y, top - ht / 2), rng.uniform(-0.25, 0.25), n=18, tilt=0.07), ROCK(rng.choice(STONES))))
    for x, top, w in ((-0.62, 0.17, 0.26), (0.28, 0.09, 0.2), (0.62, 0.14, 0.24), (0.95, 0.1, 0.2)):   # 贴着岩脊放，别留细缝（细缝里贴图会采歪发黑）
        parts.append(tag(hull(rng, (w, 0.20, top + 0.16), (x, -0.95, (top - 0.16) / 2), rng.uniform(-0.3, 0.3), tilt=0.1), ROCK(rng.choice(STONES))))
    parts.append(tag(slab(rng, 0.985, 0.0, -0.05, wob=0.022, drip=0.05), dict(col=TURF, wear=0.0, grain=0.15)))
    return parts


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
]
# 分两张图集：rock = 近处看的山岩和石块，world = 远山、树、草
SET = sys.argv[-1] if sys.argv[-1] in ('rock', 'world') else 'rock'
ITEMS = [it for it in ITEMS if it[0].startswith(('M_Rock', 'M_Boulder')) == (SET == 'rock')]
PREFIX = SET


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
    if name.startswith(('M_Rock', 'M_Boulder', 'M_Mesa')):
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
    if name == 'M_Rock':
        turf = (pcol[:, 1] > pcol[:, 2] * 1.5) & (co[:, 2] > -0.12) & (np.abs(pcol[:, 0] - np.float32(lin(TURF)[0])) < 0.02)
        s = np.column_stack([co[:, 0] * 0.8, co[:, 1] * 1.7, co[:, 2]])
        a, b = nz(s, 2.2, 3.0) + nz(s, 7.0, 5.0) * 0.35, nz(s, 2.6, 21.0) + nz(s, 8.0, 2.0) * 0.35
        pcol[turf & (a > 0.16), :3] = np.array(lin('978f58'))
        pcol[turf & (a < -0.2), :3] = np.array(lin('6c7a4a'))
        # 城门前踩出来的土：朝玩家那边（Blender +Y）中间一条
        path = turf & (up > 0.5) & (np.abs(co[:, 0] - 0.2 + 0.05 * np.sin(co[:, 1] * 6)) < 0.17 + b * 0.10) & (co[:, 1] > 0.30)
        pcol[path, :3] = np.array(lin('9c8058'))
        # 山脚草色爬上来一点
        low = (co[:, 2] < -H + 0.05 + 0.05 * n1) & (np.abs(up) < 0.9)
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
        if name == 'M_Rock':
            flatten(hi)
        co, pcol, pmat, idx = transfer_attrs(hi, s, fp, attrs)
        _, nr = arrays(hi.data)
        patches(name, co, nr, pcol)
        set_attrs(hi, pcol, pmat)
        bpy.data.objects.remove(s, do_unlink=True)
        lo = make_low(hi, name, target)
        if name == 'M_Rock':
            flatten(lo)
        tris, nonman = mesh_report(lo)
        v = np.array([p.co[:] for p in lo.data.vertices])
        line = f'{name:10s} 低模 {tris:5d} 非流形边 {nonman} 高模面 {len(hi.data.polygons)} 包围盒 {v.min(0).round(3).tolist()} ~ {v.max(0).round(3).tolist()}'
        if name == 'M_Rock':
            tree_ = BVHTree.FromPolygons([p.co for p in lo.data.vertices], [list(p.vertices) for p in lo.data.polygons])
            hs = [tree_.ray_cast(Vector((x, y, 2)), Vector((0, 0, -1)))[0].z for x in np.linspace(-RX, RX, 45) for y in np.linspace(-RY, RY, 33)]
            line += f'\n  平台 {len(hs)} 个采样点高度 {min(hs):.4f} ~ {max(hs):.4f}（要求 ±0.003）'
            # 底面永远看不到：删掉，贴图面积留给石头
            bm = bmesh.new()
            bm.from_mesh(lo.data)
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -0.9 and f.calc_center_median().z < -H + 0.01], context='FACES')
            # 平台顶面的草皮拆成单独一片（M_Turf）：Unity 里用草地着色器画（笔触清楚、和外面的草地一样），也不占图集面积。边缘顶点和岩体完全重合，没有缝
            top = [f for f in bm.faces if f.normal.z > 0.9 and all(abs(v.co.z) < 0.0035 for v in f.verts)]
            cm = bmesh.new()
            vm = {}
            for f in top:
                cm.faces.new([vm.setdefault(v.index, None) or vm.__setitem__(v.index, cm.verts.new(v.co)) or vm[v.index] for v in f.verts])
            bmesh.ops.delete(bm, geom=top, context='FACES')
            turf = obj_from_bm('M_Turf', cm)
            uvl = turf.data.uv_layers.new(name='UVMap')
            for lp in turf.data.loops:
                c = turf.data.vertices[lp.vertex_index].co
                uvl.data[lp.index].uv = (c.x, c.y)
            for pl in turf.data.polygons:
                pl.use_smooth = True
            extra.append(turf)
            print('草皮片', len(turf.data.polygons), '面', flush=True)
            bm.to_mesh(lo.data)
            bm.free()
        report.append(line)
        print(line, flush=True)
        pairs.append((lo, hi))
    bake(pairs)
    lows = [l for l, h in pairs]
    lods = [make_lod(l, it[5]) for l, it in zip(lows, ITEMS)]
    if SET == 'rock':
        flatten(lods[0])
    for lod in lods:
        report.append(f'{lod.name:16s} {mesh_report(lod)[0]}')
    for l, h in pairs:
        bpy.data.objects.remove(h, do_unlink=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, PREFIX + '.blend'))
    export(lows + lods + extra)
    open(os.path.join(OUT, 'report.txt'), 'w').write('\n'.join(report) + '\n')
    render_tiles(lows)


main()
