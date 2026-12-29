# -*- coding: utf-8 -*-
"""
生成 ACE 硬盘监控 图标 (ICO)
盾牌 + 硬盘读写信号 主题，深色背景。
纯标准库实现，无需 PIL。
输出多尺寸 ICO（256/128/64/48/32/16）。
"""
import struct, zlib, math

SIZE = 256

def new_canvas(w, h, bg=(0, 0, 0, 0)):
    # 返回像素矩阵（RGBA 列表的列表）
    return [[bg for _ in range(w)] for _ in range(h)]

def in_rounded_rect(x, y, x0, y0, x1, y1, r):
    if x < x0 or x > x1 or y < y0 or y > y1:
        return False
    # 四角圆角判断
    cx = min(max(x, x0 + r), x1 - r)
    cy = min(max(y, y0 + r), y1 - r)
    dx = x - cx
    dy = y - cy
    return (dx * dx + dy * dy) <= r * r or (x0 + r <= x <= x1 - r) or (y0 + r <= y <= y1 - r)

def in_circle(x, y, cx, cy, r):
    dx = x - cx; dy = y - cy
    return dx * dx + dy * dy <= r * r

def in_shield(x, y, cx, cy, size):
    # 盾牌：顶部窄、底部尖的经典形状（用参数方程近似）
    # 归一化坐标
    nx = (x - cx) / size
    ny = (y - cy) / size
    # 盾牌上半部分：圆角矩形；下半部分：收窄到尖底
    half_w = 0.42
    top = -0.55
    bottom = 0.6
    if ny < top or ny > bottom:
        return False
    # 宽度随高度变化：顶部圆角，中部最宽，底部收尖
    if ny <= 0.15:
        w = half_w
    else:
        # 底部收窄
        t = (ny - 0.15) / (bottom - 0.15)  # 0..1
        w = half_w * (1 - t * 1.0)
    # 顶部圆角
    if ny < top + 0.25:
        # 圆角区
        corner_cy = top + 0.25
        d = math.sqrt(nx * nx + (ny - corner_cy) * (ny - corner_cy))
        if ny < corner_cy and d > (half_w):
            return False
        if ny < corner_cy:
            return abs(nx) <= half_w
    return abs(nx) <= w

def blend(dst, src, alpha):
    a = alpha / 255.0
    r = int(dst[0] * (1 - a) + src[0] * a)
    g = int(dst[1] * (1 - a) + src[1] * a)
    b = int(dst[2] * (1 - a) + src[2] * a)
    return (r, g, b, 255)

def draw(cv, w, h):
    # 使用归一化坐标（基于 256 基准），按实际尺寸缩放
    k = w / 256.0

    def put(x, y, col):
        xi, yi = int(x), int(y)
        if 0 <= xi < w and 0 <= yi < h:
            cv[yi][xi] = col

    # 背景：深色圆角方块
    bg_col = (24, 30, 44, 255)
    for y in range(h):
        for x in range(w):
            if in_rounded_rect(x, y, 4 * k, 4 * k, w - 5 * k, h - 5 * k, 48 * k):
                cv[y][x] = bg_col

    # 渐变高光（顶部稍亮）
    for y in range(int(20 * k), int(120 * k)):
        for x in range(int(20 * k), int(w - 20 * k)):
            if in_rounded_rect(x, y, 20 * k, 20 * k, w - 21 * k, 120 * k, 40 * k):
                t = (y - 20 * k) / (100.0 * k)
                r = int(24 + (56 - 24) * (1 - t))
                g = int(30 + (70 - 30) * (1 - t))
                b = int(44 + (90 - 44) * (1 - t))
                put(x, y, (r, g, b, 255))

    # 盾牌主体
    cx, cy = w / 2.0, h / 2.0 + 6 * k
    shield_size = 0.72 * w / 2.0
    shield_col = (56, 130, 246, 255)
    shield_dark = (30, 90, 200, 255)
    for y in range(h):
        for x in range(w):
            if in_shield(x, y, cx, cy, shield_size):
                t = (y - (cy - 0.5 * shield_size)) / (shield_size * 1.1)
                t = max(0, min(1, t))
                r = int(shield_col[0] * (1 - t) + shield_dark[0] * t)
                g = int(shield_col[1] * (1 - t) + shield_dark[1] * t)
                b = int(shield_col[2] * (1 - t) + shield_dark[2] * t)
                put(x, y, (r, g, b, 255))

    # 盾牌内：硬盘（浅色圆角矩形）
    hd_x0, hd_x1 = cx - 0.30 * shield_size, cx + 0.30 * shield_size
    hd_y0, hd_y1 = cy - 0.22 * shield_size, cy + 0.05 * shield_size
    hd_col = (230, 238, 255, 255)
    for y in range(int(hd_y0), int(hd_y1)):
        for x in range(int(hd_x0), int(hd_x1)):
            if in_rounded_rect(x, y, hd_x0, hd_y0, hd_x1, hd_y1, 6 * k):
                put(x, y, hd_col)

    # 硬盘指示灯（绿色圆点）
    led_cx, led_cy = hd_x1 - 14 * k, (hd_y0 + hd_y1) / 2.0
    for y in range(h):
        for x in range(w):
            if in_circle(x, y, led_cx, led_cy, 5 * k):
                put(x, y, (74, 222, 128, 255))

    # 读取箭头（向上的小三角，青色）
    ax = cx
    for i in range(int(12 * k)):
        for j in range(int(12 * k) - i):
            xx = ax - 8 * k + i + j
            yy = cy - 28 * k + i
            put(xx, yy, (56, 189, 248, 255))

def make_png(cv, w, h):
    # 将像素矩阵编码为 PNG（8-bit RGBA）
    raw = b''
    for y in range(h):
        raw += b'\x00'  # filter type 0
        for x in range(w):
            r, g, b, a = cv[y][x]
            raw += bytes((r, g, b, a))
    def chunk(typ, data):
        c = struct.pack('>I', len(data)) + typ + data
        c += struct.pack('>I', zlib.crc32(typ + data) & 0xffffffff)
        return c
    sig = b'\x89PNG\r\n\x1a\n'
    ihdr = struct.pack('>IIBBBBB', w, h, 8, 6, 0, 0, 0)  # 8bit RGBA
    idat = zlib.compress(raw, 9)
    return sig + chunk(b'IHDR', ihdr) + chunk(b'IDAT', idat) + chunk(b'IEND', b'')

def build_ico(sizes):
    images = []
    for s in sizes:
        cv = new_canvas(s, s)
        draw(cv, s, s)
        png = make_png(cv, s, s)
        images.append((s, png))
    # ICO 头部
    count = len(images)
    header = struct.pack('<HHH', 0, 1, count)
    entries = b''
    offset = 6 + 16 * count
    datas = b''
    for s, png in images:
        dim = 0 if s >= 256 else s
        entries += struct.pack('<BBBBHHII', dim, dim, 0, 0, 1, 32, len(png), offset)
        datas += png
        offset += len(png)
    return header + entries + datas

import os as _os
sizes = [256, 128, 64, 48, 32, 16]
ico = build_ico(sizes)
# 输出到脚本所在目录，便于直接重新生成图标
out = _os.path.join(_os.path.dirname(_os.path.abspath(__file__)), 'ace-monitor.ico')
with open(out, 'wb') as f:
    f.write(ico)
print('OK wrote', out, len(ico), 'bytes')
