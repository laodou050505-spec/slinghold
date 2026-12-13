#!/usr/bin/env python3
"""《木垒》全部音效 + 背景音乐离线合成（原创，无任何第三方采样 / 音乐素材，可商用）。

用法（在工程根目录）：
  python3 Tools/audio/make_audio.py            # 全部重新生成
  python3 Tools/audio/make_audio.py sfx        # 只生成音效
  python3 Tools/audio/make_audio.py music tod2 # 只生成某几首音乐

输出：
  Assets/_PaperSiege/Resources/Audio/Sfx/<名字>_<变体>.wav   （单声道 44.1k / 16-bit，运行时按名字随机挑变体）
  Assets/_PaperSiege/Resources/Audio/Music/<名字>.ogg        （立体声 Vorbis，无缝循环）
  Docs/音频试听/频谱/*.png                                     （频谱图，用来检查刺耳的高频 / 低频轰鸣）

11-26 用户：弹弓的声音很难听，所有音效和 BGM 都要合适 → 整套重做：
  旧版是运行时的简易合成（拉弓 = 330 Hz 持续音 + 窄带噪声循环，越拉音越高 → 一直“吱——”）。
  这版按真实发声原理做：木块 / 石块用模态合成（几组按材料比例排开、各自衰减的共振），
  皮筋用“粘滑摩擦”（一串不规则的小冲击经共振滤波 → 零星的“咯吱”，不是持续尖音），
  松手 = 皮兜抽打的“啪” + 皮筋低频回弹 + 弹丸带起的风声；全部过一个小房间混响（游戏在真实房间里的桌面上）。
"""
import os
import sys

import numpy as np
import soundfile as sf
from scipy import signal

SR = 44100
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
SFX_DIR = os.path.join(ROOT, 'Assets/_PaperSiege/Resources/Audio/Sfx')
MUS_DIR = os.path.join(ROOT, 'Assets/_PaperSiege/Resources/Audio/Music')
SPEC_DIR = os.path.join(ROOT, 'Docs/音频试听/频谱')


# ─────────────────────────────────────────── 基础 DSP

def T(dur):
    return np.arange(int(dur * SR)) / SR


def _sos(kind, f, order):
    if kind == 'band':
        lo, hi = f
        hi = min(hi, SR / 2 * 0.95)
        return signal.butter(order, [lo, hi], btype='band', fs=SR, output='sos')
    return signal.butter(order, min(f, SR / 2 * 0.95), btype=kind, fs=SR, output='sos')


def bp(x, lo, hi, order=2):
    return signal.sosfilt(_sos('band', (lo, hi), order), x)


def lp(x, f, order=2):
    return signal.sosfilt(_sos('low', f, order), x)


def hp(x, f, order=2):
    return signal.sosfilt(_sos('high', f, order), x)


def env(n, a, d, hold=0.0):
    """起音 a 秒线性上升，保持 hold 秒，再按时间常数 d 指数衰减"""
    t = np.arange(n) / SR
    e = np.exp(-np.maximum(t - a - hold, 0) / max(d, 1e-5))
    if a > 0:
        e = np.where(t < a, t / a, e)
    return e


def svf(x, fc, q=1.2, mode='bp'):
    """状态变量滤波器（截止频率可以逐采样变化，用来做风声扫频）"""
    fc = np.broadcast_to(np.asarray(fc, dtype=float), x.shape)
    y = np.zeros_like(x)
    low = band = 0.0
    damp = 1.0 / q
    for i in range(len(x)):
        f = 2 * np.sin(np.pi * min(fc[i], SR * 0.22) / SR)
        high = x[i] - low - damp * band
        band += f * high
        low += f * band
        y[i] = band if mode == 'bp' else low
    return y


def modal(dur, modes, rng, attack=0.0008):
    """模态合成：modes = [(频率, 振幅, 衰减时间常数)]"""
    t = T(dur)
    out = np.zeros_like(t)
    for f, a, d in modes:
        if f >= SR * 0.45:
            continue
        out += a * np.sin(2 * np.pi * f * t + rng.uniform(0, 2 * np.pi)) * np.exp(-t / d)
    return out * np.clip(t / attack, 0, 1)


def put(buf, x, t0, gain=1.0):
    i = int(round(t0 * SR))
    if i >= len(buf):
        return
    k = int(0.01 * SR)
    if len(x) > 3 * k:      # 每个音结尾 10 ms 淡出：音还在响就被截断会“咔”一声（11-26 接住音效频谱上看到的竖线）
        x = x.copy()
        x[-k:] *= np.linspace(1, 0, k)
    j = min(len(buf), i + len(x))
    buf[i:j] += x[: j - i] * gain


def sweep_sine(dur, f0, f1, tau):
    """频率从 f0 指数滑到 f1 的正弦（相位积分，不会断）"""
    t = T(dur)
    f = f1 + (f0 - f1) * np.exp(-t / tau)
    return np.sin(2 * np.pi * np.cumsum(f) / SR)


_IR = {}


def room_ir(rt60, size, seed, stereo=False, bright=5500):
    key = (rt60, size, seed, stereo, bright)
    if key in _IR:
        return _IR[key]
    rng = np.random.default_rng(seed)
    n = int(rt60 * 1.2 * SR)
    t = np.arange(n) / SR
    chans = []
    for c in range(2 if stereo else 1):
        x = rng.standard_normal(n) * np.exp(-6.91 * t / rt60)
        x = lp(x, bright, 1)
        x *= np.clip(t / (0.004 + size * 0.01), 0, 1)       # 混响尾巴慢慢长起来
        for k in range(8):                                     # 早期反射
            d = 0.002 + size * rng.uniform(0.004, 0.03)
            x[int(d * SR)] += rng.uniform(0.25, 0.6) * (1 if k % 2 else -1)
        chans.append(x / np.sqrt(np.sum(x ** 2)))
    _IR[key] = chans
    return chans


def add_reverb(x, wet, rt60=0.35, size=0.6, seed=7):
    ir = room_ir(rt60, size, seed)[0]
    y = signal.fftconvolve(x, ir)
    out = np.zeros(len(y))
    out[: len(x)] += x
    out += y * wet
    return out


def finish(x, rms_db=-20.0, peak_db=-1.0, fade_ms=3, tail_db=-62):
    """响度对齐（按有声部分的 RMS）+ 软限幅 + 去掉尾部静音 + 首尾淡入淡出"""
    x = np.asarray(x, dtype=float)
    a = np.abs(x)
    thr = a.max() * 10 ** (tail_db / 20)
    nz = np.nonzero(a > thr)[0]
    if len(nz):
        x = x[: nz[-1] + int(0.02 * SR)]
    act = x[np.abs(x) > np.abs(x).max() * 0.05]
    rms = np.sqrt(np.mean(act ** 2)) if len(act) else 1e-6
    x = x * (10 ** (rms_db / 20) / max(rms, 1e-9))
    pk = 10 ** (peak_db / 20)
    over = np.abs(x) > pk * 0.7
    if over.any():   # 软限幅：0.7 倍以上用 tanh 压到峰值以内
        s = np.sign(x)
        m = np.abs(x)
        k = pk * 0.7
        m = np.where(m > k, k + (pk - k) * np.tanh((m - k) / (pk - k)), m)
        x = s * m
    f = int(fade_ms / 1000 * SR)
    if len(x) > 2 * f:
        x[:f] *= np.linspace(0, 1, f)
        x[-f:] *= np.linspace(1, 0, f)
    return x


# ─────────────────────────────────────────── 音效

def gen_sling_stretch(i):
    """拉弓：皮筋被拉长时零星的“咯吱”（粘滑摩擦）+ 皮兜皮革轻轻的摩擦。很轻，不是持续音。"""
    rng = np.random.default_rng(100 + i)
    dur = 0.26
    n = int(dur * SR)
    imp = np.zeros(n)
    t = 0.008
    rate = rng.uniform(55, 85)
    while t < dur - 0.04:
        a = np.sin(np.pi * t / (dur - 0.03)) ** 1.4
        imp[int(t * SR)] += a * rng.uniform(0.5, 1.0) * (1 if rng.random() < 0.8 else -1)
        t += rng.uniform(0.6, 1.5) / rate
        rate *= 1.006
    rub = bp(imp, 600, 1150, 2) * 1.0 + bp(imp, 1500, 2100, 2) * 0.15 + lp(imp, 260, 2) * 0.6
    rub = rub + 0.3 * modal(dur, [(rng.uniform(180, 230), 0.3, 0.05)], rng) * lp(imp, 80, 1).cumsum().clip(-1, 1)
    leather = bp(rng.standard_normal(n), 600, 2000, 2) * np.sin(np.pi * np.linspace(0, 1, n)) ** 2 * 0.025
    x = lp(rub + leather, 2400, 2)   # 拉弓是背景里的小声音，高频全部收掉（第一版刺耳区占 30～40%）
    return finish(add_reverb(x, 0.08), rms_db=-24)


def gen_sling_grab(i):
    """捏住皮兜：皮革被捏的一声轻“嚓” + 弹丸碰皮兜的小“嗒”"""
    rng = np.random.default_rng(200 + i)
    dur = 0.2
    n = int(dur * SR)
    x = bp(rng.standard_normal(n), 500, 2600, 2) * env(n, 0.004, 0.035) * 0.7
    tap = modal(dur, [(rng.uniform(380, 460), 0.5, 0.02), (rng.uniform(1100, 1300), 0.2, 0.01)], rng)
    x += np.roll(tap, int(0.012 * SR)) * 0.6
    return finish(add_reverb(x, 0.08), rms_db=-24)


def gen_sling_release(i):
    """松手：皮兜抽打的“啪”（宽带短冲击）+ 皮筋回弹的低频“嘣”（很快收住，不嗡）+ 弹丸带起的风声（扫频带通噪声）"""
    rng = np.random.default_rng(300 + i)
    dur = 0.7
    n = int(dur * SR)
    t = T(dur)
    nz = rng.standard_normal(n)
    slap = bp(nz, 900, 5200, 2) * env(n, 0.0004, 0.006) * 0.9
    slap += lp(nz, 1600, 2) * env(n, 0.0006, 0.018) * 0.6
    thwack = sweep_sine(dur, rng.uniform(190, 220), 105, 0.03) * env(n, 0.001, 0.05) * 0.9
    band = (np.sin(2 * np.pi * rng.uniform(88, 100) * t) + 0.35 * np.sin(2 * np.pi * rng.uniform(176, 200) * t)) * env(n, 0.002, 0.07) * 0.45
    fc = 1500 * np.exp(-t / 0.18) + 380
    whoosh = lp(svf(rng.standard_normal(n), fc, q=0.9), 3500, 2) * env(n, 0.025, 0.14) * 0.6
    whoosh = np.roll(whoosh, int(0.01 * SR))
    x = slap + thwack + band + whoosh
    return finish(add_reverb(x, 0.1), rms_db=-17)


def wood_modes(rng, f1, dmul=1.0):
    return [(f1, 1.0, 0.055 * dmul), (f1 * rng.uniform(2.3, 2.5), 0.5, 0.03 * dmul),
            (f1 * rng.uniform(3.8, 4.1), 0.28, 0.016 * dmul), (f1 * rng.uniform(5.4, 5.9), 0.14, 0.009 * dmul)]


def gen_wood_hit(i):
    """木块被弹丸打中：木头的“笃”（模态）+ 撞击瞬间的“咔” + 一下厚实的低频（块被撞得一晃）"""
    rng = np.random.default_rng(400 + i)
    dur = 0.45
    n = int(dur * SR)
    x = modal(dur, wood_modes(rng, rng.uniform(480, 760)), rng)
    x += lp(rng.standard_normal(n), 4500, 2) * env(n, 0.0003, 0.004) * 0.7
    x += sweep_sine(dur, 170, 120, 0.04) * env(n, 0.001, 0.06) * 0.7
    x += bp(rng.standard_normal(n), 250, 900, 2) * env(n, 0.001, 0.03) * 0.35
    return finish(add_reverb(x, 0.1), rms_db=-17)


def gen_stone_hit(i):
    """石块被打：更硬更短的“咔”（密集的非谐共振）+ 颗粒感的碎屑声"""
    rng = np.random.default_rng(500 + i)
    dur = 0.45
    n = int(dur * SR)
    f1 = rng.uniform(950, 1300)
    x = modal(dur, [(f1, 1, 0.022), (f1 * 1.73, 0.7, 0.016), (f1 * 2.9, 0.45, 0.01), (f1 * 4.4, 0.25, 0.007), (f1 * 0.52, 0.5, 0.03)], rng)
    grit = np.zeros(n)
    for k in range(rng.integers(14, 22)):
        tt = abs(rng.normal(0.0, 0.03))
        grit[int(tt * SR)] += rng.uniform(0.2, 1.0) * np.exp(-tt / 0.04)
    x += bp(grit, 1500, 6000, 2) * 2.0
    x += lp(rng.standard_normal(n), 3000, 2) * env(n, 0.0003, 0.005) * 0.8
    x += sweep_sine(dur, 150, 100, 0.03) * env(n, 0.001, 0.045) * 0.6
    return finish(add_reverb(x, 0.1), rms_db=-18)


def small_tap(rng, f=None, dmul=1.0):
    f = f or rng.uniform(850, 1600)
    dur = 0.12
    n = int(dur * SR)
    x = modal(dur, wood_modes(rng, f, 0.55 * dmul), rng)
    x += lp(rng.standard_normal(n), 5000, 1) * env(n, 0.0002, 0.002) * 0.6
    return x


def table_thump(rng):
    dur = 0.15
    n = int(dur * SR)
    return sweep_sine(dur, rng.uniform(140, 180), 90, 0.02) * env(n, 0.001, 0.035) + lp(rng.standard_normal(n), 600, 2) * env(n, 0.0005, 0.012) * 0.5


def gen_clatter(i):
    """积木倒下：一串越来越稀、越来越轻的小磕碰（像积木在桌上弹两下）+ 偶尔一下桌面闷响"""
    rng = np.random.default_rng(600 + i)
    dur = 1.0
    buf = np.zeros(int(dur * SR))
    t = 0.0
    amp = 1.0
    for k in range(rng.integers(9, 14)):
        put(buf, small_tap(rng), t, amp * rng.uniform(0.6, 1.0))
        if rng.random() < 0.3:
            put(buf, table_thump(rng), t + 0.004, amp * 0.5)
        t += rng.uniform(0.025, 0.06) + k * 0.008
        amp *= rng.uniform(0.78, 0.92)
    return finish(add_reverb(buf, 0.12), rms_db=-20)


def gen_collapse(i):
    """整座城塌下来（结局）：一声木头断裂 + 低沉的隆隆 + 两秒多密密麻麻的积木滚落，越来越稀"""
    rng = np.random.default_rng(700 + i)
    dur = 3.4
    n = int(dur * SR)
    buf = np.zeros(n)
    put(buf, gen_wood_hit(9) * 1.2, 0.0)
    rumble = lp(rng.standard_normal(n), 140, 2) * env(n, 0.25, 0.9) * 0.9
    buf += rumble
    t = 0.05
    while t < 2.9:
        dens = np.exp(-t / 0.9)
        f = rng.uniform(380, 1300)
        put(buf, small_tap(rng, f, 1.4 if f < 700 else 1.0), t, rng.uniform(0.4, 1.0) * (0.35 + 0.65 * dens))
        if rng.random() < 0.18:
            put(buf, table_thump(rng), t, 0.6 * (0.3 + dens))
        t += rng.uniform(0.006, 0.04) / max(dens, 0.12)
    return finish(add_reverb(buf, 0.16, rt60=0.6, size=1.0), rms_db=-15)


def gen_tremble(i):
    """王城晃动（结局）：1.6 秒越来越响的低沉隆隆 + 一阵阵木头吱嘎 + 几下小积木互相磕"""
    rng = np.random.default_rng(750 + i)
    dur = 1.8
    n = int(dur * SR)
    t = T(dur)
    grow = np.clip(t / 1.6, 0, 1) ** 1.5
    rumble = lp(rng.standard_normal(n), 120, 2) * (0.3 + 0.7 * grow) * (1 + 0.4 * np.sin(2 * np.pi * 7 * t))
    buf = hp(rumble, 45, 2) * 1.4
    for k in range(6):
        t0 = 0.15 + k * 0.25 + rng.uniform(-0.05, 0.05)
        m = int(0.22 * SR)
        imp = np.zeros(m)
        s0 = 0.0
        while s0 < 0.2:
            imp[int(s0 * SR)] += rng.uniform(0.4, 1.0)
            s0 += rng.uniform(0.008, 0.025)
        put(buf, bp(imp, 350, 1000, 2) * (0.3 + 0.7 * min(1, t0 / 1.6)), t0, 0.7)
    for k in range(5):
        put(buf, small_tap(rng), rng.uniform(0.6, 1.6), 0.25)
    return finish(add_reverb(buf, 0.14, rt60=0.6), rms_db=-19)


def gen_fuse(i):
    """火药桶引信：嗤嗤的火星声（中频噪声颗粒，越烧越密），约 1.3 秒"""
    rng = np.random.default_rng(760 + i)
    dur = 1.35
    n = int(dur * SR)
    t = T(dur)
    imp = np.zeros(n)
    tt = 0.0
    while tt < dur - 0.05:
        imp[int(tt * SR)] += rng.uniform(0.3, 1.0)
        tt += rng.exponential(0.03 * (1.2 - 0.7 * tt / dur))
    crack = bp(imp, 1500, 4200, 2) * 1.5
    hiss = bp(rng.standard_normal(n), 900, 2600, 2) * 0.18 * np.clip(t / 0.15, 0, 1)
    x = lp(crack + hiss, 4500, 2)
    return finish(add_reverb(x, 0.08), rms_db=-23)


def gen_bell(i):
    """铜钟：青铜钟的非谐泛音（嗡音 0.5、基音 1、小三度 1.2、五度 1.5、八度 2……），长余音"""
    rng = np.random.default_rng(770 + i)
    dur = 3.2
    f0 = [392.0, 466.16, 523.25][i % 3]
    modes = [(f0 * 0.5, 0.55, 2.4), (f0, 1.0, 1.6), (f0 * 1.19, 0.5, 1.1), (f0 * 1.5, 0.35, 0.9), (f0 * 2.0, 0.3, 0.7), (f0 * 2.51, 0.16, 0.45), (f0 * 3.0, 0.1, 0.3)]
    x = modal(dur, modes, rng, attack=0.002)
    n = len(x)
    x += lp(rng.standard_normal(n), 2500, 2) * env(n, 0.0005, 0.006) * 0.5   # 锤子敲上去的“咔”
    x *= 1 + 0.06 * np.sin(2 * np.pi * 4.5 * T(dur))[:n]                     # 嗡嗡的拍音
    return finish(add_reverb(x, 0.2, rt60=1.2, size=1.5), rms_db=-20)


def gen_bomb(i):
    """炸丸：卡通的“嘭”（低频下滑 + 闷的噪声团），后面跟一阵碎木屑落下；不刺耳、不吓人"""
    rng = np.random.default_rng(800 + i)
    dur = 1.6
    n = int(dur * SR)
    t = T(dur)
    boom = sweep_sine(dur, 135, 62, 0.15) * env(n, 0.002, 0.3)
    burst = lp(rng.standard_normal(n), 700, 2) * env(n, 0.002, 0.11) * 1.2
    crack = bp(rng.standard_normal(n), 500, 2500, 2) * env(n, 0.0005, 0.025) * 0.5
    buf = boom + burst + crack
    tt = 0.12
    while tt < 1.1:
        put(buf, small_tap(rng), tt, rng.uniform(0.15, 0.4) * np.exp(-tt / 0.6))
        tt += rng.uniform(0.03, 0.12)
    buf = hp(np.tanh(buf * 1.3), 50, 2)
    return finish(add_reverb(buf, 0.18, rt60=0.7, size=1.2), rms_db=-15)


def gen_ice(i):
    """冰丸：一下清脆的碎裂（密集小冲击，高频不过分）+ 玻璃样的短共振 + 几点细碎的结冰声"""
    rng = np.random.default_rng(900 + i)
    dur = 1.1
    n = int(dur * SR)
    imp = np.zeros(n)
    for k in range(28):
        tt = abs(rng.normal(0, 0.018))
        imp[int(tt * SR)] += rng.uniform(0.3, 1.0)
    x = bp(imp, 2200, 6000, 2) * 0.8 + bp(imp, 900, 2200, 2) * 0.9
    glass = modal(dur, [(rng.uniform(1700, 1950), 0.5, 0.16), (rng.uniform(2800, 3050), 0.3, 0.1), (rng.uniform(4000, 4300), 0.12, 0.06)], rng)
    x += np.roll(glass, int(0.004 * SR)) * 0.5
    for k in range(6):
        ping = modal(0.15, [(rng.uniform(3000, 5200), 1, 0.03)], rng)
        put(x, ping, rng.uniform(0.08, 0.55), 0.12)
    x += sweep_sine(dur, 160, 110, 0.03) * env(n, 0.001, 0.04) * 0.4
    x = lp(x, 6000, 2)
    return finish(add_reverb(x, 0.14), rms_db=-19)


def gen_fire(i):
    """着火：“呼”地一下烧起来（低通噪声，截止频率先升后落）+ 一串噼啪"""
    rng = np.random.default_rng(1000 + i)
    dur = 1.5
    n = int(dur * SR)
    t = T(dur)
    fc = 250 + 1300 * np.exp(-((t - 0.12) / 0.12) ** 2) + 350 * np.exp(-t / 0.6)
    whoomph = svf(rng.standard_normal(n), fc, q=0.7, mode='lp') * env(n, 0.07, 0.4) * 1.0
    crack = np.zeros(n)
    tt = 0.05
    while tt < 1.4:
        crack[int(tt * SR)] += rng.uniform(0.3, 1.0) * np.exp(-tt / 0.8)
        tt += rng.exponential(0.05)
    crack = bp(crack, 1200, 5000, 2) * 2.2
    x = whoomph + crack
    return finish(add_reverb(x, 0.1), rms_db=-21)


def gen_extinguish(i):
    """灭火：手拍上去的一下 + 蒸汽“嗤——”（高频但柔，往下收）"""
    rng = np.random.default_rng(1100 + i)
    dur = 1.0
    n = int(dur * SR)
    t = T(dur)
    pat = bp(rng.standard_normal(n), 250, 1600, 2) * env(n, 0.0008, 0.02) + sweep_sine(dur, 180, 120, 0.02) * env(n, 0.001, 0.03) * 0.6
    fc = 1100 + 1000 * np.exp(-t / 0.25)
    hiss = svf(rng.standard_normal(n), fc, q=0.8) * env(n, 0.03, 0.3) * 0.55
    sizzle = np.zeros(n)
    for k in range(25):
        tt = abs(rng.normal(0.05, 0.12))
        if tt < dur:
            sizzle[int(tt * SR)] += rng.uniform(0.2, 0.7)
    x = pat + np.roll(hiss, int(0.02 * SR)) + bp(sizzle, 2000, 4500, 2) * 0.5
    x = lp(x, 3400, 2)   # 第一版重心 9 kHz，太尖；蒸汽声放在 1～2 kHz，像“噗嗤”而不是“嘶”
    return finish(add_reverb(x, 0.1), rms_db=-21)


def gen_windup(i):
    """投石机上弦：木棘轮一格一格“咔、咔”（越来越紧）+ 中间绳子绷紧的低“吱”"""
    rng = np.random.default_rng(1200 + i)
    dur = 1.35
    buf = np.zeros(int(dur * SR))
    for k in range(6):
        tt = k * 0.19
        f = 1500 + k * 60
        click = modal(0.08, [(f, 1, 0.009), (f * 2.1, 0.5, 0.005), (f * 0.45, 0.6, 0.015)], rng)
        click += lp(rng.standard_normal(len(click)), 5000, 1) * env(len(click), 0.0002, 0.002) * 0.5
        put(buf, click, tt, 0.6 + 0.08 * k)
        m = int(0.12 * SR)
        imp = np.zeros(m)
        s = 0.01
        while s < 0.11:
            imp[int(s * SR)] += rng.uniform(0.4, 1)
            s += rng.uniform(0.014, 0.03)
        creak = bp(imp, 300, 900, 2) * 0.5
        put(buf, creak, tt + 0.04, 0.4 + 0.05 * k)
    return finish(add_reverb(buf, 0.1), rms_db=-21)


def gen_throw(i):
    """投石机抛出：抛臂“嗵”地撞在横梁上（低频木头）+ 抛出去的风声"""
    rng = np.random.default_rng(1300 + i)
    dur = 0.9
    n = int(dur * SR)
    t = T(dur)
    knock = modal(dur, [(rng.uniform(125, 145), 1, 0.09), (rng.uniform(310, 340), 0.5, 0.05), (rng.uniform(600, 650), 0.3, 0.025)], rng)
    knock += lp(rng.standard_normal(n), 1500, 2) * env(n, 0.0005, 0.02) * 0.8
    fc = 900 * np.exp(-t / 0.25) + 280
    whoosh = svf(rng.standard_normal(n), fc, q=0.8) * env(n, 0.02, 0.22) * 0.6
    x = knock + np.roll(whoosh, int(0.015 * SR))
    return finish(add_reverb(x, 0.12, rt60=0.5), rms_db=-18)


def mallet(f, vel, rng, dur=1.2, dscale=1.0):
    """马林巴 / 木琴的一个音：基频 + 3.93 倍泛音（木琴条的调律比例）+ 槌子软起音"""
    d1 = np.clip(0.55 * (440 / f) ** 0.5, 0.18, 1.3) * dscale
    x = modal(dur, [(f, 1.0, d1), (f * 3.93, 0.28 * vel, d1 * 0.22), (f * 9.2, 0.06 * vel, d1 * 0.07)], rng, attack=0.0015)
    n = len(x)
    x += lp(rng.standard_normal(n), 3000, 1) * env(n, 0.0003, 0.003) * 0.04 * vel
    return x * vel


def kalimba(f, vel, rng, dur=1.6):
    d1 = np.clip(0.9 * (523 / f) ** 0.4, 0.35, 1.6)
    x = modal(dur, [(f, 1.0, d1), (f * 5.93, 0.14 * vel, 0.07), (f * 2.0, 0.05, d1 * 0.5)], rng, attack=0.001)
    n = len(x)
    x += bp(rng.standard_normal(n), 2000, 5000, 1) * env(n, 0.0002, 0.002) * 0.03
    return x * vel


def gen_catch(i):
    """接住：手掌“噗”地兜住 + 一个温和的上行双音（木琴，五度）——奖励感，但不尖"""
    rng = np.random.default_rng(1400 + i)
    dur = 1.0
    n = int(dur * SR)
    buf = lp(rng.standard_normal(n), 1100, 2) * env(n, 0.0008, 0.022) * 0.8 + sweep_sine(dur, 200, 140, 0.02) * env(n, 0.001, 0.035) * 0.6
    base = [659.26, 783.99][i % 2]
    put(buf, mallet(base, 0.9, rng, 0.9), 0.035, 0.5)
    put(buf, mallet(base * 1.5, 0.9, rng, 0.9), 0.1, 0.45)
    return finish(add_reverb(buf, 0.14), rms_db=-19)


def gen_block(i):
    """挡开：手背把弹丸拨开的“啪”（比接住干、短）+ 弹丸飞走的一小下风声"""
    rng = np.random.default_rng(1500 + i)
    dur = 0.45
    n = int(dur * SR)
    t = T(dur)
    x = bp(rng.standard_normal(n), 600, 3200, 2) * env(n, 0.0004, 0.012) * 0.9
    x += sweep_sine(dur, 230, 150, 0.02) * env(n, 0.001, 0.03) * 0.6
    fc = 700 + 1200 * (1 - np.exp(-t / 0.1))
    x += np.roll(svf(rng.standard_normal(n), fc, q=0.9) * env(n, 0.01, 0.08) * 0.3, int(0.01 * SR))
    return finish(add_reverb(x, 0.1), rms_db=-19)


def gen_place(i):
    """放积木：木块落到位的“嗒”（清楚、短）"""
    rng = np.random.default_rng(1600 + i)
    dur = 0.3
    n = int(dur * SR)
    x = modal(dur, wood_modes(rng, rng.uniform(820, 1050), 0.9), rng)
    th = table_thump(rng)
    x[: len(th)] += th * 0.45
    x += lp(rng.standard_normal(n), 5000, 1) * env(n, 0.0002, 0.002) * 0.5
    return finish(add_reverb(x, 0.1), rms_db=-21)


def gen_button(i):
    """按木签：低一点、圆一点的“笃”+ 木签晃一下的轻“哒”"""
    rng = np.random.default_rng(1700 + i)
    dur = 0.35
    buf = np.zeros(int(dur * SR))
    put(buf, modal(0.25, wood_modes(rng, rng.uniform(480, 560), 1.1), rng), 0.0, 1.0)
    put(buf, small_tap(rng, rng.uniform(1300, 1500)), 0.07, 0.25)
    return finish(add_reverb(buf, 0.1), rms_db=-22)


def gen_star(i):
    """结算钉星：一声小铜钉的“叮”（短、暖）"""
    rng = np.random.default_rng(1800 + i)
    x = kalimba([1046.5, 1174.66, 1318.5][i % 3], 1.0, rng, 1.0)
    n = len(x)
    x += lp(rng.standard_normal(n), 4000, 1) * env(n, 0.0002, 0.002) * 0.1
    return finish(add_reverb(x, 0.12), rms_db=-23)


def gen_firework(i):
    """烟花（隔着天花板开口、在远处）：闷闷的“嘭”+ 一阵细碎的噼啪，混响更大更远"""
    rng = np.random.default_rng(1900 + i)
    dur = 2.4
    n = int(dur * SR)
    pop = lp(rng.standard_normal(n), 700, 2) * env(n, 0.002, 0.06) * 1.0 + sweep_sine(dur, 140, 85, 0.05) * env(n, 0.002, 0.1) * 0.5
    crack = np.zeros(n)
    tt = 0.12
    while tt < 2.0:
        dens = np.exp(-((tt - 0.35) / 0.5) ** 2) + 0.1
        crack[int(tt * SR)] += rng.uniform(0.2, 1.0) * dens
        tt += rng.exponential(0.018 / dens)
    crack = bp(crack, 1600, 5500, 2) * 4.0
    x = hp(lp(pop + crack, 7000, 1), 70, 2)
    return finish(add_reverb(x, 0.35, rt60=1.4, size=2.0, seed=11), rms_db=-22)


SFX = {
    'sling_stretch': (gen_sling_stretch, 4),
    'sling_grab': (gen_sling_grab, 2),
    'sling_release': (gen_sling_release, 3),
    'wood_hit': (gen_wood_hit, 4),
    'stone_hit': (gen_stone_hit, 3),
    'clatter': (gen_clatter, 3),
    'collapse': (gen_collapse, 1),
    'tremble': (gen_tremble, 1),
    'fuse': (gen_fuse, 1),
    'bell': (gen_bell, 3),
    'bomb': (gen_bomb, 2),
    'ice': (gen_ice, 2),
    'fire': (gen_fire, 2),
    'extinguish': (gen_extinguish, 2),
    'windup': (gen_windup, 1),
    'throw': (gen_throw, 2),
    'catch': (gen_catch, 2),
    'block': (gen_block, 2),
    'place': (gen_place, 3),
    'button': (gen_button, 2),
    'star': (gen_star, 3),
    'firework': (gen_firework, 3),
}


# ─────────────────────────────────────────── 乐器

def midi(m):
    return 440.0 * 2 ** ((m - 69) / 12)


def pluck(f, vel, rng, dur=2.0, bright=0.5, decay=0.996):
    """拨弦（Karplus–Strong）：一段噪声在延迟线里来回、每圈被平均一下 → 越来越圆润的拨弦声；按块向量化算"""
    n = int(dur * SR)
    L = max(2, int(round(SR / f - 0.5)))
    y = np.zeros(n + L + 1)
    exc = rng.uniform(-1, 1, L)
    exc = lp(exc, 800 + 7000 * bright, 1)
    exc -= exc.mean()
    y[1: L + 1] = exc
    a = 0.5 * decay
    s = L + 1
    while s < len(y):
        e = min(len(y), s + L)
        y[s:e] = a * (y[s - L:e - L] + y[s - L - 1:e - L - 1])
        s = e
    x = y[1: n + 1]
    x = x * np.clip(np.arange(n) / (0.002 * SR), 0, 1)
    body = bp(x, 90, 400, 1) * 0.4      # 琴身共鸣
    return (x + body) * vel


def bass(f, vel, rng, dur=1.4):
    n = int(dur * SR)
    t = T(dur)
    x = (np.sin(2 * np.pi * f * t) + 0.35 * np.sin(4 * np.pi * f * t) + 0.12 * np.sin(6 * np.pi * f * t)) * env(n, 0.006, 0.45)
    x += pluck(f, 0.25, rng, dur, bright=0.15, decay=0.993)
    return lp(x, 900, 2) * vel


def flute(f, vel, rng, dur):
    """木笛：正弦 + 少量二三次谐波，晚起的颤音，起音带一点气声"""
    rel = 0.09
    n = int((dur + rel) * SR)
    t = np.arange(n) / SR
    vib = 1 + 0.0045 * np.sin(2 * np.pi * 5.2 * t + rng.uniform(0, 6)) * np.clip((t - 0.18) / 0.25, 0, 1)
    ph = 2 * np.pi * np.cumsum(f * vib) / SR
    tone = np.sin(ph) + 0.22 * np.sin(2 * ph) + 0.07 * np.sin(3 * ph)
    a = np.clip(t / 0.05, 0, 1)
    r = np.clip((dur + rel - t) / rel, 0, 1)
    swell = 1 - 0.12 * np.exp(-t / 0.15)
    e = a * r * swell
    breath = bp(rng.standard_normal(n), f * 0.9, min(f * 4, 15000), 1) * (0.06 * np.exp(-t / 0.08) + 0.012)
    return (tone + breath) * e * vel


def pad(fs, vel, rng, dur):
    """柔和的弦乐垫底：每个音三根略微失谐的锯齿（加法合成、只到 12 次谐波）→ 低通"""
    att, rel = 0.6, 0.8
    n = int((dur + rel) * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for f in fs:
        for det in (-0.004, 0.0, 0.0045):
            ff = f * (1 + det)
            ph = 2 * np.pi * ff * t + rng.uniform(0, 6)
            for h in range(1, 13):
                if ff * h > 6000:
                    break
                out += np.sin(h * ph) / h * (0.92 ** h)
    e = np.clip(t / att, 0, 1) * np.clip((dur + rel - t) / rel, 0, 1)
    return lp(out * e, 1400, 2) * vel / max(1, len(fs))


def drum_low(vel, rng):
    dur = 0.45
    n = int(dur * SR)
    x = sweep_sine(dur, 120, 58, 0.04) * env(n, 0.002, 0.18)
    x += lp(rng.standard_normal(n), 900, 2) * env(n, 0.001, 0.015) * 0.3
    return x * vel


def drum_slap(vel, rng):
    dur = 0.25
    n = int(dur * SR)
    x = bp(rng.standard_normal(n), 700, 3500, 2) * env(n, 0.0005, 0.03) + modal(dur, [(rng.uniform(290, 320), 0.6, 0.04)], rng)
    return x * vel * 0.7


def shaker(vel, rng):
    dur = 0.12
    n = int(dur * SR)
    return bp(rng.standard_normal(n), 4500, 11000, 2) * env(n, 0.012, 0.03) * vel * 0.5


def woodblock(vel, rng, f=1250):
    return modal(0.12, [(f, 1, 0.035), (f * 2.4, 0.4, 0.015)], rng) * vel * 0.5


def tamb(vel, rng):
    dur = 0.3
    n = int(dur * SR)
    x = hp(rng.standard_normal(n), 6000, 2) * env(n, 0.002, 0.07) * 0.5
    x += modal(dur, [(5300, 0.2, 0.08), (7150, 0.15, 0.06), (8900, 0.1, 0.05)], rng)
    return x * vel * 0.45


# ─────────────────────────────────────────── 作曲

CH = {'': (0, 4, 7), 'm': (0, 3, 7), 'sus2': (0, 2, 7), '7': (0, 4, 7, 10), 'm7': (0, 3, 7, 10), 'maj7': (0, 4, 7, 11), 'add9': (0, 4, 7, 14)}
NAMES = {'C': 0, 'C#': 1, 'Db': 1, 'D': 2, 'Eb': 3, 'E': 4, 'F': 5, 'F#': 6, 'Gb': 6, 'G': 7, 'Ab': 8, 'A': 9, 'Bb': 10, 'B': 11}


def chord(sym):
    root = sym[:2] if len(sym) > 1 and sym[1] in '#b' else sym[:1]
    return NAMES[root], CH[sym[len(root):]]


class Song:
    def __init__(self, name, bpm, bars, seed):
        self.name, self.bpm, self.bars = name, bpm, bars
        self.beat = 60.0 / bpm
        self.length = bars * 4 * self.beat
        self.rng = np.random.default_rng(seed)
        self.tracks = {}

    def tr(self, name, pan=0.0, gain=1.0, rev=0.2):
        if name not in self.tracks:
            self.tracks[name] = [np.zeros(int((self.length + 6) * SR)), pan, gain, rev]
        return self.tracks[name][0]

    def at(self, bar, beat):
        return (bar * 4 + beat) * self.beat

    def add(self, name, x, bar, beat, human=0.008):
        t = self.at(bar, beat) + self.rng.normal(0, human)
        put(self.tr(name), x, max(0.0, t))

    def render(self, rt60=1.9, master_rms=-19.0):
        n = int(self.length * SR)
        total = len(next(iter(self.tracks.values()))[0])
        dry = np.zeros((2, total))
        send = np.zeros(total)
        for name, (buf, pan, gain, rev) in self.tracks.items():
            l, r = np.cos((pan + 1) * np.pi / 4), np.sin((pan + 1) * np.pi / 4)
            dry[0] += buf * gain * l
            dry[1] += buf * gain * r
            send += buf * gain * rev
        irl, irr = room_ir(rt60, 3.0, 21, stereo=True, bright=4500)
        wl = signal.fftconvolve(send, irl)[:total]
        wr = signal.fftconvolve(send, irr)[:total]
        mix = dry + np.stack([wl, wr]) * 0.55
        # 无缝循环：循环点之后的余音（最后的混响尾巴、长音）卷回开头叠加
        out = mix[:, :n].copy()
        tail = mix[:, n:]
        out[:, : tail.shape[1]] += tail[:, : n]
        # 轻压缩：按 50 ms 的包络把突出的峰压一压
        mono = np.abs(out).max(axis=0)
        envl = signal.filtfilt(*signal.butter(1, 3, fs=SR), mono)
        rms = np.sqrt(np.mean(out ** 2))
        thr = rms * 2.2
        g = np.where(envl > thr, (thr / np.maximum(envl, 1e-9)) ** 0.5, 1.0)
        out *= g
        rms = np.sqrt(np.mean(out ** 2))
        out *= 10 ** (master_rms / 20) / rms
        pk = np.abs(out).max()
        if pk > 0.89:
            out *= 0.89 / pk
        return out


def melody(song, inst, chords, bars, rng, lo, hi, motifs, plan, scale_pcs, vel=0.8, legato=0.95, start_bar=0):
    """旋律：按乐句计划（每 2 小节一个动机）生成。强拍落和弦音、弱拍走音阶级进；乐句最后一个音落主音或三音收住。
    同一个动机编号重复出现时用同样的随机种子 → 听起来是同一个乐思在不同和弦上再出现一次。"""
    pool = [m for m in range(lo, hi + 1) if m % 12 in scale_pcs]
    prev = pool[len(pool) // 2]
    for p, mot in enumerate(plan):
        if mot is None:
            continue
        rhythm = motifs[mot]
        r2 = np.random.default_rng(hash((song.name, mot)) % (2 ** 31))
        last_phrase = p == len(plan) - 1
        for k, (b, L) in enumerate(rhythm):
            bar = start_bar + p * 2 + int(b // 4)
            if bar >= start_bar + bars:
                break
            root, q = chords[bar % len(chords)]
            ct = {(root + iv) % 12 for iv in q}
            strong = abs(b % 2) < 1e-6
            cands = [m for m in pool if (m % 12 in ct if strong else True)]
            cands.sort(key=lambda m: abs(m - prev))
            if strong:
                pick = cands[min(len(cands) - 1, int(r2.integers(0, 3)))]
            else:
                step = int(r2.choice([-2, -1, -1, 1, 1, 2]))
                idx = pool.index(min(pool, key=lambda m: abs(m - prev)))
                pick = pool[int(np.clip(idx + step, 0, len(pool) - 1))]
            if k == len(rhythm) - 1:
                tonic = [m for m in pool if m % 12 in ({root % 12, (root + q[1]) % 12} if last_phrase or p % 2 else ct)]
                pick = min(tonic, key=lambda m: abs(m - prev))
            prev = pick
            dur = L * song.beat * legato
            v = vel * (1.0 if strong else 0.82) * rng.uniform(0.9, 1.05)
            song.add(inst[0], inst[1](midi(pick), v, rng, dur), bar, b % 4)


def make_title():
    """封面：清晨的薄雾，安静。拇指琴分解和弦 + 木笛 + 很淡的弦乐，不加鼓。"""
    s = Song('title', 76, 32, 1)
    r = s.rng
    prog = [chord(c) for c in ['D', 'Bm', 'G', 'A', 'D', 'F#m', 'G', 'A',
                               'D', 'Bm', 'G', 'A', 'G', 'A', 'D', 'D',
                               'Bm', 'G', 'D', 'A', 'Bm', 'G', 'Em', 'A',
                               'D', 'Bm', 'G', 'A', 'G', 'A', 'D', 'D']]
    for bar, (root, q) in enumerate(prog):
        notes = [62 + ((root - 2) % 12) + iv for iv in q] + [74 + ((root - 2) % 12)]
        for k, b in enumerate([0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5]):
            m = notes[[0, 1, 2, 3, 2, 1, 2, 3][k] % len(notes)]
            s.add('kal', kalimba(midi(m), 0.55 if k % 2 else 0.7, r, 1.4), bar, b)
        s.add('pad', pad([midi(50 + (root - 2) % 12 + iv) for iv in q], 0.5, r, s.beat * 4), bar, 0)
        if bar % 2 == 0:
            s.add('bass', bass(midi(38 + (root - 2) % 12), 0.6, r, 2.2), bar, 0)
    motifs = {0: [(0, 1.5), (1.5, 0.5), (2, 2), (4, 3)], 1: [(0, 1), (1, 1), (2, 1), (3, 1), (4, 4)], 2: [(0.5, 0.5), (1, 1.5), (2.5, 1.5), (4, 1), (5, 3)]}
    plan = [None, None, 0, 1, 0, 2, 1, None, None, 2, 0, 1, 0, 1, 2, None]
    melody(s, ('flute', flute), prog, 32, r, 69, 86, motifs, plan, {2, 4, 6, 7, 9, 11, 1}, vel=0.5)
    s.tracks['kal'][1:] = [-0.35, 0.8, 0.35]
    s.tracks['pad'][1:] = [0.0, 0.5, 0.5]
    s.tracks['bass'][1:] = [0.0, 0.7, 0.1]
    s.tracks['flute'][1:] = [0.25, 0.75, 0.4]
    return s.render(rt60=2.3, master_rms=-21)


def battle_song(name, bpm, seed, prog_syms, key_root, scale_pcs, lead, lead_rng, accomp, drums, energy, motifs, plan, rt60=1.7):
    s = Song(name, bpm, len(prog_syms), seed)
    r = s.rng
    prog = [chord(c) for c in prog_syms]
    for bar, (root, q) in enumerate(prog):
        sec = bar // 8                       # 0 A, 1 A', 2 B, 3 A''
        rel = (root - key_root) % 12
        accomp(s, bar, root, q, rel, sec, r)
        broot = 36 + (root % 12)
        if broot > 45:
            broot -= 12
        bpat = [(0, 0.95), (2, 0.8)] if energy < 2 else [(0, 0.95), (1.5, 0.55), (2, 0.85), (3.5, 0.5)]
        for b, v in bpat:
            m = broot + (7 if (b == 2 and energy >= 2 and bar % 2) else 0)
            s.add('bass', bass(midi(m), v * 0.8, r, s.beat * 1.6), bar, b)
        drums(s, bar, sec, r)
    melody(s, lead, prog, len(prog), r, lead_rng[0], lead_rng[1], motifs, plan, scale_pcs, vel=0.62)
    return s


def acc_pluck_arp(pattern=(0, 1, 2, 1, 3, 2, 1, 2), steps=8, vel=0.5, octave=55):
    def f(s, bar, root, q, rel, sec, r):
        notes = sorted(octave + ((root - octave) % 12) + iv for iv in q)
        notes = notes + [notes[0] + 12]
        for k in range(steps):
            b = k * 4 / steps
            m = notes[pattern[k % len(pattern)] % len(notes)]
            s.add('pluck', pluck(midi(m), vel * (1.0 if k % 2 == 0 else 0.75), r, 1.6, bright=0.45), bar, b)
        if sec == 2:
            s.add('pad', pad([midi(60 + ((root - 60) % 12) + iv) for iv in q], 0.35, r, s.beat * 4), bar, 0)
    return f


def acc_marimba(vel=0.5):
    def f(s, bar, root, q, rel, sec, r):
        notes = sorted(60 + ((root - 60) % 12) + iv for iv in q)
        pat = [(0, 0), (0.5, 2), (1, 1), (1.5, 2), (2, 0), (2.5, 2), (3, 1), (3.5, 2)]
        for b, k in pat:
            s.add('mar', mallet(midi(notes[k % len(notes)]), vel * (1 if b % 1 == 0 else 0.7), r, 0.9), bar, b)
        if sec >= 2:
            for k, nn in enumerate(notes):
                s.add('pluck', pluck(midi(nn - 12), 0.35, r, 1.2, bright=0.35), bar, 0 + k * 0.02)
                s.add('pluck', pluck(midi(nn - 12), 0.28, r, 1.0, bright=0.35), bar, 2 + k * 0.02)
    return f


def acc_strum(vel=0.45, rhythm=((0, 1), (1.5, 0.6), (2, 0.9), (3, 0.6), (3.5, 0.5))):
    def f(s, bar, root, q, rel, sec, r):
        notes = sorted(52 + ((root - 52) % 12) + iv for iv in q)
        notes = notes + [notes[0] + 12, notes[1] + 12]
        for b, v in rhythm:
            down = (b % 1) == 0
            order = notes if down else notes[::-1]
            for k, nn in enumerate(order):
                s.add("pluck", pluck(midi(nn), vel * v * (1 if down else 0.7), r, 1.3, bright=0.3), bar, b + k * 0.012 / s.beat, human=0.003)
    return f


def drums_folk(level):
    def f(s, bar, sec, r):
        lv = level + (0.25 if sec == 2 else 0)
        s.add('drum', drum_low(0.9, r), bar, 0)
        if lv >= 1:
            s.add('drum', drum_low(0.6, r), bar, 2.5 if bar % 2 else 2)
            s.add('drum', drum_slap(0.6, r), bar, 1)
            s.add('drum', drum_slap(0.6, r), bar, 3)
        for k in range(8 if lv >= 1 else 4):
            b = k * (0.5 if lv >= 1 else 1)
            s.add('shk', shaker(0.55 if k % 2 else 0.8, r), bar, b, human=0.005)
        if lv >= 1.5 and sec != 0:
            s.add('tamb', tamb(0.5, r), bar, 1)
            s.add('tamb', tamb(0.5, r), bar, 3)
        if lv >= 2 and bar % 4 == 3:
            for k in range(4):
                s.add('drum', drum_slap(0.45 + 0.1 * k, r), bar, 3 + k * 0.25)
    return f


def drums_soft(s, bar, sec, r):
    if bar % 2 == 0:
        s.add('drum', drum_low(0.55, r), bar, 0)
    s.add('wb', woodblock(0.35, r, 900), bar, 3)
    for k in range(4):
        s.add('shk', shaker(0.35, r), bar, k + 0.5)


def mixdown(s, settings, rt60, rms):
    for k, v in settings.items():
        if k in s.tracks:
            s.tracks[k][1:] = list(v)
    return s.render(rt60=rt60, master_rms=rms)


MOT_A = {0: [(0, 1), (1, 0.5), (1.5, 0.5), (2, 1), (3, 1), (4, 1.5), (5.5, 0.5), (6, 2)],
         1: [(0, 0.5), (0.5, 0.5), (1, 1), (2, 0.5), (2.5, 0.5), (3, 1), (4, 3)],
         2: [(0, 1.5), (1.5, 0.5), (2, 0.5), (2.5, 0.5), (3, 1), (4, 1), (5, 1), (6, 2)],
         3: [(0, 1), (1, 1), (2, 2), (4, 0.5), (4.5, 0.5), (5, 1), (6, 2)]}
PLAN_32 = [0, 1, 0, 2, 0, 1, 3, 2, 3, 2, 3, 1, 0, 1, 2, 3]

MIX_STD = {'pluck': (-0.3, 0.75, 0.22), 'mar': (0.3, 0.8, 0.22), 'bass': (0.0, 0.85, 0.06), 'drum': (0.0, 0.7, 0.12), 'shk': (0.45, 0.35, 0.15),
           'tamb': (-0.45, 0.35, 0.2), 'wb': (0.3, 0.5, 0.2), 'pad': (0.0, 0.45, 0.5), 'flute': (0.15, 0.7, 0.35), 'kal': (-0.25, 0.75, 0.3), 'lead_mar': (0.2, 0.8, 0.25)}

MAJOR = lambda r: {(r + i) % 12 for i in (0, 2, 4, 5, 7, 9, 11)}
MINOR = lambda r: {(r + i) % 12 for i in (0, 2, 3, 5, 7, 8, 10)}
MIXO = lambda r: {(r + i) % 12 for i in (0, 2, 4, 5, 7, 9, 10)}
DORIAN = lambda r: {(r + i) % 12 for i in (0, 2, 3, 5, 7, 9, 10)}


def make_tod0():
    """清晨（第 1～2 关）：G 大调 96 拍，吉他分解和弦 + 木笛旋律 + 轻沙锤，晨间小调，从容"""
    prog = ['G', 'D', 'Em', 'C', 'G', 'D', 'C', 'D'] * 2 + ['Em', 'C', 'G', 'D', 'Em', 'C', 'Am', 'D'] + ['G', 'D', 'Em', 'C', 'C', 'D', 'G', 'G']
    s = battle_song('tod0', 96, 10, prog, 7, MAJOR(7), ('flute', flute), (67, 84), acc_pluck_arp(vel=0.5), drums_folk(0.5), 1, MOT_A, PLAN_32)
    return mixdown(s, MIX_STD, 1.8, -19.5)


def make_tod1():
    """上午（第 3～4 关）：D 大调 112 拍，马林巴主旋律 + 吉他扫弦 + 手鼓，轻快"""
    prog = ['D', 'A', 'Bm', 'G', 'D', 'A', 'G', 'A'] * 2 + ['Bm', 'G', 'D', 'A', 'Bm', 'G', 'Em', 'A'] + ['D', 'A', 'Bm', 'G', 'G', 'A', 'D', 'D']
    s = battle_song('tod1', 112, 20, prog, 2, MAJOR(2), ('lead_mar', lambda f, v, r, d: mallet(f, v, r, max(0.6, d + 0.4))), (66, 86), acc_strum(vel=0.38), drums_folk(1), 1, MOT_A, PLAN_32)
    return mixdown(s, MIX_STD, 1.6, -19)


def make_tod2():
    """午后（第 5～6 关）：A 混合利底亚 120 拍，集市味道：木笛 + 马林巴琶音 + 铃鼓，最热闹"""
    prog = ['A', 'G', 'D', 'A', 'A', 'G', 'E', 'A'] * 2 + ['D', 'A', 'G', 'A', 'D', 'A', 'Bm', 'E'] + ['A', 'G', 'D', 'A', 'G', 'G', 'A', 'A']
    s = battle_song('tod2', 120, 30, prog, 9, MIXO(9), ('flute', flute), (69, 88), acc_marimba(vel=0.42), drums_folk(1.6), 2, MOT_A, PLAN_32)
    return mixdown(s, MIX_STD, 1.5, -18.5)


def make_tod3():
    """黄昏（第 7～8 关）：E 多利亚 100 拍，暖、带一点不舍：吉他分解 + 低音区马林巴旋律 + 弦乐垫底"""
    prog = ['Em', 'D', 'C', 'D', 'Em', 'D', 'A', 'Em'] * 2 + ['C', 'G', 'D', 'A', 'C', 'G', 'D', 'D'] + ['Em', 'D', 'C', 'D', 'A', 'C', 'Em', 'Em']
    def acc(s, bar, root, q, rel, sec, r):
        acc_pluck_arp(pattern=(0, 2, 1, 3, 2, 1, 3, 2), vel=0.45)(s, bar, root, q, rel, sec, r)
        s.add('pad', pad([midi(52 + ((root - 52) % 12) + iv) for iv in q], 0.32, r, s.beat * 4), bar, 0)
    s = battle_song('tod3', 100, 40, prog, 4, DORIAN(4), ('lead_mar', lambda f, v, r, d: mallet(f, v, r, max(0.8, d + 0.6), 1.4)), (59, 79), acc, drums_folk(1), 1, MOT_A, PLAN_32)
    return mixdown(s, MIX_STD, 2.0, -19.5)


def make_tod4():
    """入夜（第 9 关）：A 小调 88 拍，神秘但不吓人：拇指琴固定音型 + 低音 + 木鱼，木笛在低音区"""
    prog = ['Am', 'F', 'G', 'Am', 'Am', 'F', 'Dm', 'E'] * 2 + ['F', 'G', 'Am', 'Em', 'F', 'G', 'E', 'E'] + ['Am', 'F', 'G', 'Am', 'Dm', 'E', 'Am', 'Am']
    def acc(s, bar, root, q, rel, sec, r):
        notes = sorted(57 + ((root - 57) % 12) + iv for iv in q) + [69 + ((root - 57) % 12)]
        for k, b in enumerate([0, 0.75, 1.5, 2, 2.75, 3.5]):
            s.add('kal', kalimba(midi(notes[[0, 2, 1, 3, 2, 1][k] % len(notes)]), 0.5, r, 1.2), bar, b)
        s.add('pad', pad([midi(45 + ((root - 45) % 12) + iv) for iv in q], 0.3, r, s.beat * 4), bar, 0)
    s = battle_song('tod4', 88, 50, prog, 9, MINOR(9), ('flute', flute), (64, 81), acc, drums_soft, 1, MOT_A, PLAN_32)
    return mixdown(s, MIX_STD, 2.2, -20.5)


def make_tod5():
    """烟火夜 · 王城（第 10 关）：D 小调 116 拍，最后一战：手鼓更密、马林巴快速琶音、木笛在高处，副歌转到关系大调"""
    prog = ['Dm', 'Bb', 'C', 'Dm', 'Dm', 'Bb', 'Gm', 'A'] * 2 + ['F', 'C', 'Bb', 'F', 'Gm', 'Dm', 'A', 'A'] + ['Dm', 'Bb', 'C', 'Dm', 'Bb', 'C', 'Dm', 'Dm']
    def acc(s, bar, root, q, rel, sec, r):
        notes = sorted(62 + ((root - 62) % 12) + iv for iv in q)
        for k in range(8):
            s.add('mar', mallet(midi(notes[[0, 1, 2, 1, 0, 2, 1, 2][k] % len(notes)]), 0.42 if k % 2 else 0.55, r, 0.6), bar, k * 0.5)
        s.add('pad', pad([midi(50 + ((root - 50) % 12) + iv) for iv in q], 0.38 if sec == 2 else 0.28, r, s.beat * 4), bar, 0)
    s = battle_song('tod5', 116, 60, prog, 2, MINOR(2), ('flute', flute), (69, 88), acc, drums_folk(2), 2, MOT_A, PLAN_32)
    return mixdown(s, MIX_STD, 1.7, -18.5)


def make_ending():
    """结局（天亮了）：G 大调 80 拍，弦乐慢慢铺开 + 拇指琴分解 + 木笛唱一段完整的旋律，温暖、松一口气"""
    s = Song('ending', 80, 24, 70)
    r = s.rng
    syms = ['G', 'D', 'Em', 'C', 'G', 'D', 'C', 'D', 'Em', 'C', 'G', 'D', 'C', 'D', 'G', 'G', 'C', 'D', 'Bm', 'Em', 'C', 'D', 'G', 'G']
    prog = [chord(c) for c in syms]
    for bar, (root, q) in enumerate(prog):
        notes = sorted(67 + ((root - 67) % 12) + iv for iv in q)
        for k, b in enumerate([0, 1, 2, 3]):
            s.add('kal', kalimba(midi(notes[k % len(notes)] + (12 if k == 3 else 0)), 0.55, r, 1.6), bar, b + 0.5 * (k % 2))
        s.add('pad', pad([midi(55 + ((root - 55) % 12) + iv) for iv in q], 0.4 + 0.2 * (bar / len(prog)), r, s.beat * 4), bar, 0)
        s.add('bass', bass(midi(43 + ((root - 43) % 12)), 0.7, r, s.beat * 3.5), bar, 0)
        if bar >= 8:
            s.add('drum', drum_low(0.45, r), bar, 0)
            s.add('shk', shaker(0.3, r), bar, 2)
    motifs = {0: [(0, 1), (1, 1), (2, 2), (4, 1.5), (5.5, 0.5), (6, 2)], 1: [(0, 0.5), (0.5, 0.5), (1, 1), (2, 2), (4, 4)], 2: [(0, 2), (2, 1), (3, 1), (4, 4)]}
    melody(s, ('flute', flute), prog, 24, r, 67, 86, motifs, [None, 0, 1, 0, 2, 0, 1, 0, 2, 1, 2, None], MAJOR(7), vel=0.55)
    return mixdown(s, MIX_STD, 2.4, -20)


# ─────────────────────────────────────────── 12-13 结局声音跟上画面

def gen_fw_launch(i):
    """烟花升空（12-13）：发射筒一声闷“咚”+ 一路往上的“咻——”气流声（带通噪声中心频率往上扫）；第 1 个变体带一点很轻的哨音"""
    rng = np.random.default_rng(2100 + i)
    dur = 1.5
    n = int(dur * SR)
    t = T(dur)
    thump = sweep_sine(dur, 150, 70, 0.04) * env(n, 0.002, 0.05) * 0.8 + lp(rng.standard_normal(n), 500, 2) * env(n, 0.001, 0.03) * 0.6
    fc = 500 + 1900 * (1 - np.exp(-t / 0.55))
    shape = np.clip(t / 0.08, 0, 1) * np.exp(-np.maximum(t - 0.5, 0) / 0.35)
    whoosh = svf(rng.standard_normal(n), fc, q=2.2) * shape * 0.55
    x = thump + whoosh
    if i == 0:
        f = 1100 + 900 * (1 - np.exp(-t / 0.6))
        x += np.sin(2 * np.pi * np.cumsum(f) / SR) * shape * 0.05
    x = lp(hp(x, 60, 2), 4500, 2)
    return finish(add_reverb(x, 0.3, rt60=1.2, size=2.0, seed=13), rms_db=-24)


def gen_firework_big(i):
    """大烟花（12-13，开场齐射 / 金柳）：更沉的“轰”+ 更长的噼啪 + 远处山谷两次回声"""
    rng = np.random.default_rng(2200 + i)
    dur = 4.2
    n = int(dur * SR)
    pop = lp(rng.standard_normal(n), 420, 2) * env(n, 0.003, 0.12) * 1.2 + sweep_sine(dur, 120, 58, 0.08) * env(n, 0.003, 0.22) * 0.9
    crack = np.zeros(n)
    tt = 0.15
    while tt < 3.2:
        dens = np.exp(-((tt - 0.6) / 0.9) ** 2) + 0.08
        crack[int(tt * SR)] += rng.uniform(0.2, 1.0) * dens
        tt += rng.exponential(0.012 / dens)
    crack = bp(crack, 1400, 5000, 2) * 3.2
    x = pop + crack
    for d, g in ((0.38, 0.32), (0.85, 0.16)):
        k = int(d * SR)
        x[k:] += lp(x[: n - k], 900, 2) * g
    x = hp(lp(x, 6500, 1), 55, 2)   # 头显喇叭放不出 60 Hz 以下，留着只会糊
    return finish(add_reverb(x, 0.45, rt60=2.4, size=3.0, seed=17), rms_db=-19)


def gen_sparkle(i):
    """积木化成金色光点（12-13）：一小串轻轻的高音叮（五声音阶、很短）+ 一层细细的气声，安静不刺"""
    rng = np.random.default_rng(2300 + i)
    dur = 1.4
    n = int(dur * SR)
    buf = np.zeros(n)
    pent = [0, 2, 4, 7, 9]
    t0 = 0.0
    for k in range(rng.integers(4, 7)):
        m = 76 + pent[rng.integers(0, 5)] + (12 if rng.random() < 0.35 else 0)   # 最高约 2.2 kHz，不进刺耳区
        put(buf, kalimba(midi(m), rng.uniform(0.35, 0.7), rng, 0.8) * 0.5, t0)
        t0 += rng.uniform(0.04, 0.12)
    air = bp(rng.standard_normal(n), 3000, 9000, 1) * env(n, 0.08, 0.25) * 0.05
    x = lp(buf + air, 7000, 2)
    return finish(add_reverb(x, 0.35, rt60=1.0, size=1.0, seed=19), rms_db=-27)


def gen_flutter(i):
    """一群鸟被惊起（12-13）：十几只鸟错开起飞，每只一阵翅膀拍打（短促的宽带“扑”），越飞越远越轻"""
    rng = np.random.default_rng(2400 + i)
    dur = 2.8
    n = int(dur * SR)
    buf = np.zeros(n)
    for b in range(14):
        st = b * 0.07 + rng.uniform(0, 0.25)
        rate = rng.uniform(9, 13)
        g0 = rng.uniform(0.5, 1.0)
        tt = st
        while tt < dur - 0.1:
            age = tt - st
            g = g0 * np.exp(-age / 0.8)
            if g < 0.03:
                break
            m = int(0.035 * SR)
            flap = bp(rng.standard_normal(m), 350, 2600, 2) * env(m, 0.004, 0.009)
            put(buf, flap, tt, g)
            tt += 1.0 / rate * rng.uniform(0.9, 1.1)
    x = lp(buf, 5000, 2)
    return finish(add_reverb(x, 0.2, rt60=0.8, size=2.0, seed=23), rms_db=-21)


def gen_wind_loop(i):
    """大风（12-13，沉浸模式失败的风暴）：低沉的风 + 一阵阵带呼啸的高频（慢扫的带通），8 秒无缝循环"""
    rng = np.random.default_rng(2500 + i)
    dur = 8.0
    n = int(dur * SR)
    t = T(dur)
    # 周期 = 8 秒的整数分之一 → 循环点处调制正好接上
    gust = 0.6 + 0.4 * np.sin(2 * np.pi * t / 8 * 2 + 0.7) * np.sin(2 * np.pi * t / 8 * 3 + 1.9)
    brown = np.cumsum(rng.standard_normal(n + SR))
    brown = hp(brown, 70, 2)[SR:]
    low = lp(brown, 400, 2)
    low /= np.abs(low).max()
    fc = 500 + 450 * (0.5 + 0.5 * np.sin(2 * np.pi * t / 8 * 2))
    howl = svf(rng.standard_normal(n), fc, q=3.0)
    howl /= np.abs(howl).max()
    x = (low * 0.9 + howl * 0.35) * gust
    # 首尾交叉淡化 1 秒 → 无缝
    k = SR
    head, tail = x[:k].copy(), x[-k:].copy()
    w = np.linspace(0, 1, k)
    x = x[: n - k]
    x[:k] = head * w + tail * (1 - w)
    x = x / np.abs(x).max() * 0.6
    return x


SFX.update({'fw_launch': (gen_fw_launch, 3), 'firework_big': (gen_firework_big, 2), 'sparkle': (gen_sparkle, 3), 'flutter': (gen_flutter, 2), 'wind_loop': (gen_wind_loop, 1)})


def render_once(s, rt60=2.0, master_rms=-19.0, tail=3.0):
    """一次性的曲子（不循环）：混音同 Song.render，但余音接在后面、不卷回开头；末尾淡出"""
    total = len(next(iter(s.tracks.values()))[0])
    dry = np.zeros((2, total))
    send = np.zeros(total)
    for name, (buf, pan, gain, rev) in s.tracks.items():
        l, r = np.cos((pan + 1) * np.pi / 4), np.sin((pan + 1) * np.pi / 4)
        dry[0] += buf * gain * l
        dry[1] += buf * gain * r
        send += buf * gain * rev
    irl, irr = room_ir(rt60, 3.0, 21, stereo=True, bright=4500)
    out = dry + np.stack([signal.fftconvolve(send, irl)[:total], signal.fftconvolve(send, irr)[:total]]) * 0.55
    n = min(total, int((s.length + tail) * SR))
    out = out[:, :n]
    mono = np.abs(out).max(axis=0)
    envl = signal.filtfilt(*signal.butter(1, 3, fs=SR), mono)
    rms = np.sqrt(np.mean(out[:, : int(s.length * SR)] ** 2))
    thr = rms * 2.4
    out *= np.where(envl > thr, (thr / np.maximum(envl, 1e-9)) ** 0.5, 1.0)
    rms = np.sqrt(np.mean(out[:, : int(s.length * SR)] ** 2))
    out *= 10 ** (master_rms / 20) / rms
    pk = np.abs(out).max()
    if pk > 0.89:
        out *= 0.89 / pk
    f = int(tail * 0.8 * SR)
    out[:, -f:] *= np.linspace(1, 0, f) ** 2
    return out


def cymbal(vel, rng, dur=2.2):
    """轻的吊镲（不刺：高通噪声 + 几组高频模态，衰减慢）"""
    n = int(dur * SR)
    x = hp(rng.standard_normal(n), 5000, 2) * env(n, 0.003, 0.5) * 0.35
    x += modal(dur, [(3150, 0.1, 0.9), (4420, 0.08, 0.7), (5870, 0.06, 0.5)], rng)
    return lp(x, 9000, 1) * vel * 0.5


def make_finale_build():
    """结局铺垫（12-13，帅旗倒下 → 第一朵烟花炸开前）：低音鼓滚越来越密 + 弦乐从 D 小调慢慢推到属和弦 A，
       约 5 秒推到顶，之后一直停在属和弦上“悬着”（第一朵烟花在 5～7.5 秒之间炸开，什么时候切都不突兀）。
       开头 3 秒压得很轻：让王城晃、塌的声音在前面"""
    s = Song('finale_build', 60, 3, 81)
    s.length = 9.0          # 按秒排（一拍 = 1 秒），总长 9 秒
    r = s.rng
    for sym, b0, nb in (('Dm', 0, 2), ('Bb', 2, 2), ('A', 4, 5)):
        root, q = chord(sym)
        fs = [midi(50 + ((root - 50) % 12) + iv) for iv in q] + [midi(38 + ((root - 38) % 12))]
        s.add('pad', pad(fs, 0.35 + 0.15 * b0 / 4, r, nb * 1.0 + 0.4), 0, b0)
        s.add('bass', bass(midi(38 + ((root - 38) % 12)), 0.5 + 0.1 * b0 / 4, r, nb * 1.0), 0, b0)
    tt = 0.3
    while tt < 8.8:
        k = min(1.0, tt / 5.0)
        rate = 3 + 11 * k * k
        v = 0.15 + 0.6 * k ** 1.5
        put(s.tr('drum'), drum_low(v * r.uniform(0.85, 1.0), r), tt)
        tt += 1.0 / rate * r.uniform(0.92, 1.08)
    for b in (4.0, 4.5, 5.0, 5.5, 6.0, 7.0, 8.0):
        s.add('tamb', cymbal(0.25 if b > 5 else 0.12 + 0.05 * (b - 4) * 2, r, 2.0), 0, b)
    s.tracks['pad'][1:] = [0.0, 0.8, 0.5]
    s.tracks['bass'][1:] = [0.0, 0.8, 0.1]
    s.tracks['drum'][1:] = [0.0, 0.75, 0.25]
    s.tracks['tamb'][1:] = [0.2, 0.5, 0.4]
    return render_once(s, rt60=2.2, master_rms=-21, tail=1.0)


def make_finale():
    """结局烟花段（12-13）：从第一朵烟花炸开那一刻起播，和烟花节对拍（120 拍，一小节 2 秒）：
       0 s 全体重音 + 吊镲（开场齐射）→ 0～7.5 s D 大调欢庆（马林巴琶音 + 手鼓 + 铃鼓 + 木笛号角动机）
       → 7.5 s 加花 → 8～11 s 高潮（鼓点加倍、旋律到最高、IV-V 往上推，最后一拍停在属和弦上鼓滚）
       → 11 s（金柳炸开）最后一个 D 大和弦 + 一串往下落的铃音（金柳垂下来）→ 慢慢散去，交给天亮的结局曲（G 大调）。
       D 小调的最后一战 → 同主音大调的胜利，再到 G 大调的天亮（D 是 G 的属音，接得顺）"""
    s = Song('finale', 120, 7, 91)
    r = s.rng
    syms = ['D', 'G', 'Bm', 'A', 'G', 'D']
    for bar in range(4):
        root, q = chord(['D', 'G', 'Bm', 'A'][bar])
        notes = sorted(62 + ((root - 62) % 12) + iv for iv in q) + [74 + ((root - 62) % 12)]
        for k in range(8):
            s.add('mar', mallet(midi(notes[[0, 1, 2, 3, 2, 1, 2, 3][k] % len(notes)]), 0.5 if k % 2 else 0.62, r, 0.7), bar, k * 0.5)
        s.add('pad', pad([midi(54 + ((root - 54) % 12) + iv) for iv in q], 0.38, r, s.beat * 4), bar, 0)
        broot = 38 + ((root - 38) % 12)
        for b, v in ((0, 0.95), (1.5, 0.55), (2, 0.85), (3.5, 0.5)):
            s.add('bass', bass(midi(broot + (7 if b == 2 and bar % 2 else 0)), v * 0.8, r, s.beat * 1.4), bar, b)
        s.add('drum', drum_low(0.95, r), bar, 0)
        s.add('drum', drum_low(0.65, r), bar, 2.5 if bar % 2 else 2)
        s.add('drum', drum_slap(0.65, r), bar, 1)
        s.add('drum', drum_slap(0.65, r), bar, 3)
        for k in range(8):
            s.add('shk', shaker(0.55 if k % 2 else 0.8, r), bar, k * 0.5, human=0.005)
        s.add('tamb', tamb(0.5, r), bar, 1)
        s.add('tamb', tamb(0.5, r), bar, 3)
    # 开场重音：两记低鼓叠在一起 + 吊镲 + 满和弦
    s.add('drum', drum_low(1.0, r), 0, 0, human=0)
    s.add('drum', drum_low(0.9, r) * 0.8, 0, 0.02, human=0)
    s.add('cym', cymbal(0.9, r, 3.0), 0, 0, human=0)
    for k, m in enumerate((50, 57, 62, 66, 69, 74)):
        s.add('pluck', pluck(midi(m), 0.55, r, 2.4, bright=0.5), 0, k * 0.015, human=0.002)
    # 木笛号角动机（每小节一句，第 4 小节往上走）
    fan = [[(0, 0.5, 74), (0.5, 0.5, 78), (1, 1, 81), (2, 1.5, 78), (3.5, 0.5, 74)],
              [(0, 1, 79), (1, 0.5, 78), (1.5, 0.5, 76), (2, 2, 74)],
              [(0, 0.5, 78), (0.5, 0.5, 79), (1, 1, 81), (2, 1, 83), (3, 1, 81)],
              [(0, 1, 81), (1, 1, 83), (2, 1, 85), (3, 0.5, 86), (3.5, 0.5, 88)]]
    for bar, phrase in enumerate(fan):
        for b, L, m in phrase:
            s.add('flute', flute(midi(m), 0.6, r, L * s.beat * 0.92), bar, b)
    # 第 4 小节最后一拍：手鼓加花进高潮
    for k in range(8):
        s.add('drum', drum_slap(0.4 + 0.06 * k, r), 3, 2 + k * 0.25)
    # 高潮（第 5 小节，8～10 s）：G → A，鼓点加倍
    for half, sym in ((0, 'G'), (2, 'A')):
        root, q = chord(sym)
        notes = sorted(62 + ((root - 62) % 12) + iv for iv in q) + [74 + ((root - 62) % 12), 78 + ((root - 62) % 12)]
        for k in range(8):
            s.add('mar', mallet(midi(notes[k % len(notes)]), 0.55 + 0.04 * k, r, 0.5), 4, half + k * 0.25)
        s.add('pad', pad([midi(54 + ((root - 54) % 12) + iv) for iv in q], 0.5, r, s.beat * 2), 4, half)
        s.add('bass', bass(midi(43 + ((root - 43) % 12)), 0.9, r, s.beat * 1.8), 4, half)
    for k in range(8):
        s.add('drum', drum_low(0.6 + 0.04 * k, r), 4, k * 0.5)
        s.add('drum', drum_slap(0.5 + 0.04 * k, r), 4, k * 0.5 + 0.25)
        s.add('tamb', tamb(0.45, r), 4, k * 0.5 + 0.25)
    s.add('flute', flute(midi(86), 0.65, r, s.beat * 3.6), 4, 0)
    # 10～11 s：停在属和弦 A 上再推一拍（鼓滚 + 马林巴颤音），等金柳
    root, q = chord('A')
    for k in range(8):
        s.add('drum', drum_low(0.6 + 0.05 * k, r), 5, k * 0.25)
        s.add('mar', mallet(midi(69 + [0, 4, 7, 12][k % 4]), 0.6 + 0.03 * k, r, 0.4), 5, k * 0.25)
    s.add('pad', pad([midi(57), midi(61), midi(64), midi(69)], 0.55, r, s.beat * 2), 5, 0)
    s.add('bass', bass(midi(45), 0.9, r, s.beat * 2), 5, 0)
    # 11 s（= 金柳炸开）：最后的 D 大和弦 + 往下落的铃音
    s.add('drum', drum_low(1.0, r), 5, 2, human=0)
    s.add('cym', cymbal(0.7, r, 4.0), 5, 2, human=0)
    s.add('pad', pad([midi(m) for m in (50, 57, 62, 66, 69)], 0.6, r, 4.2), 5, 2)
    s.add('bass', bass(midi(38), 0.9, r, 4.0), 5, 2)
    s.add('flute', flute(midi(81), 0.55, r, 2.6), 5, 2)
    fall = [98, 95, 93, 90, 88, 86, 83, 81, 78, 76, 74, 71, 69]
    tt = 0.15
    for k, m in enumerate(fall):
        s.add('kal', kalimba(midi(m), 0.55 - 0.02 * k, r, 1.6), 5, 2 + tt / s.beat)
        tt += 0.12 + 0.012 * k
    mix = {'mar': (0.3, 0.75, 0.22), 'bass': (0.0, 0.85, 0.06), 'drum': (0.0, 0.75, 0.14), 'shk': (0.45, 0.35, 0.15), 'tamb': (-0.45, 0.4, 0.2),
           'pad': (0.0, 0.5, 0.5), 'flute': (0.15, 0.75, 0.35), 'kal': (-0.2, 0.8, 0.45), 'cym': (0.25, 0.6, 0.35), 'pluck': (-0.3, 0.7, 0.3)}
    for k, v in mix.items():
        if k in s.tracks:
            s.tracks[k][1:] = list(v)
    return render_once(s, rt60=2.2, master_rms=-18.5, tail=4.0)


MUSIC = {'title': make_title, 'tod0': make_tod0, 'tod1': make_tod1, 'tod2': make_tod2, 'tod3': make_tod3, 'tod4': make_tod4, 'tod5': make_tod5, 'ending': make_ending, 'finale_build': make_finale_build, 'finale': make_finale}


# ─────────────────────────────────────────── 检查 / 输出

def report(name, x):
    """频谱指标：刺耳区（2.5～6 kHz）占比、低频轰鸣（< 60 Hz）占比、峰值、有声部分 RMS"""
    m = x if x.ndim == 1 else x.mean(axis=0)
    f, P = signal.welch(m, SR, nperseg=4096)
    tot = P.sum() + 1e-20
    harsh = P[(f > 2500) & (f < 6000)].sum() / tot
    boom = P[f < 60].sum() / tot
    cen = (f * P).sum() / tot
    pk = 20 * np.log10(np.abs(x).max() + 1e-9)
    act = m[np.abs(m) > np.abs(m).max() * 0.05]
    rms = 20 * np.log10(np.sqrt(np.mean(act ** 2)) + 1e-9)
    print(f'  {name:<18} {len(m)/SR:5.2f}s  峰 {pk:5.1f} dB  RMS {rms:5.1f} dB  重心 {cen:6.0f} Hz  刺耳区 {harsh*100:4.1f}%  <60Hz {boom*100:4.1f}%')
    return harsh


def spectrogram(name, x):
    """频谱图（scipy 算、PIL 画；横轴时间、纵轴 0～12 kHz、亮 = 能量大），存到 Docs/音频试听/频谱/"""
    from PIL import Image, ImageDraw
    os.makedirs(SPEC_DIR, exist_ok=True)
    m = x if x.ndim == 1 else x.mean(axis=0)
    f, t, S = signal.spectrogram(m, SR, nperseg=1024, noverlap=768)
    S = S[f <= 12000]
    db = 10 * np.log10(S + 1e-14)
    db = np.clip((db - (db.max() - 60)) / 60, 0, 1)[::-1]
    img = Image.fromarray((np.stack([db ** 0.8, db ** 1.6, db ** 3 * 0.6 + db * 0.2], -1) * 255).astype(np.uint8)).resize((640, 240))
    d = ImageDraw.Draw(img)
    for k in (2, 4, 6, 8, 10):
        y = int(240 * (1 - k / 12))
        d.line([(0, y), (12, y)], fill=(120, 120, 120))
        d.text((14, y - 6), f'{k}k', fill=(160, 160, 160))
    d.text((4, 4), name, fill=(255, 255, 255))
    img.save(os.path.join(SPEC_DIR, name + '.png'))


def build_sfx(only):
    os.makedirs(SFX_DIR, exist_ok=True)
    print('音效：')
    for name, (fn, count) in SFX.items():
        if only and name not in only:
            continue
        for i in range(count):
            x = fn(i)
            path = os.path.join(SFX_DIR, f'{name}_{i + 1}.wav')
            sf.write(path, x.astype(np.float32), SR, subtype='PCM_16')
            report(f'{name}_{i + 1}', x)
            if i == 0:
                spectrogram(f'sfx_{name}', x)


def build_music(only):
    os.makedirs(MUS_DIR, exist_ok=True)
    print('音乐：')
    for name, fn in MUSIC.items():
        if only and name not in only:
            continue
        x = fn()
        path = os.path.join(MUS_DIR, f'{name}.ogg')
        data = np.ascontiguousarray(x.T.astype(np.float32))
        with sf.SoundFile(path, 'w', SR, 2, format='OGG', subtype='VORBIS') as fo:   # 一次写整首会让 libsndfile 崩溃 → 分块写
            for k in range(0, len(data), 8192):
                fo.write(data[k:k + 8192])
        report(name, x)
        spectrogram(f'music_{name}', x[:, : SR * 30])


if __name__ == '__main__':
    args = sys.argv[1:]
    what = args[0] if args else 'all'
    only = set(args[1:])
    if what in ('all', 'sfx'):
        build_sfx(only)
    if what in ('all', 'music'):
        build_music(only)
