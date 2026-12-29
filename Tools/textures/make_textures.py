#!/usr/bin/env python3
"""
Gera as texturas PBR procedurais da V6 do "Corrida de Transito Simulador".

Uso:
    python3 Tools/textures/make_textures.py [--out DIR]

Saida padrao: Assets/Resources/Textures/ (relativo a raiz do projeto Unity),
para carregar com Resources.Load<Texture2D>("Textures/<nome>").

Para cada superficie sao gerados:
    <nome>_albedo.png   cor sRGB
    <nome>_normal.png   normal map tangent-space (OpenGL, G para cima)
    <nome>_ms.png       RGBA: R = metallic, G/B = 0, A = smoothness
                        (formato do mapa Metallic do shader Standard)
Excecao: water_normal.png (so o normal map do lago).

Tiling: o ruido e "value noise" periodico (grade aleatoria com wrap nos
dois eixos, somado em oitavas), manchas/patches sao desenhados com wrap,
e todos os padroes em grade dividem o tamanho do tile. Superficies de
chao (asphalt, sidewalk, grass, concrete, roof, curb) repetem sem emenda
nos dois eixos. Fachadas repetem sem emenda na horizontal; na vertical o
tile representa a altura da fachada (terreo embaixo), entao nao deve ser
repetido verticalmente sem aceitar o terreo reaparecendo.

Requer apenas numpy + Pillow. Deterministico (seeds fixas).
"""

import argparse
import math
import os
import sys

import numpy as np
from PIL import Image

# --------------------------------------------------------------------------
# Utilidades de ruido periodico
# --------------------------------------------------------------------------


def _smoothstep(t):
    return t * t * (3.0 - 2.0 * t)


def value_noise(shape, cells_x, cells_y, rng):
    """Value noise bilinear com wrap: periodico nos dois eixos."""
    h, w = shape
    grid = rng.random((cells_y, cells_x)).astype(np.float32)
    xs = np.arange(w, dtype=np.float32) / w * cells_x
    ys = np.arange(h, dtype=np.float32) / h * cells_y
    x0 = np.floor(xs).astype(int)
    y0 = np.floor(ys).astype(int)
    fx = _smoothstep(xs - x0)[None, :]
    fy = _smoothstep(ys - y0)[:, None]
    x1 = (x0 + 1) % cells_x
    y1 = (y0 + 1) % cells_y
    top = grid[np.ix_(y0, x0)] * (1 - fx) + grid[np.ix_(y0, x1)] * fx
    bot = grid[np.ix_(y1, x0)] * (1 - fx) + grid[np.ix_(y1, x1)] * fx
    return top * (1 - fy) + bot * fy


def fbm(shape, base_cells, octaves, seed, aspect=1.0):
    """Soma de oitavas de value noise periodico, normalizada p/ ~[0,1]."""
    rng = np.random.default_rng(seed)
    total = np.zeros(shape, dtype=np.float32)
    amp, norm = 1.0, 0.0
    for i in range(octaves):
        cx = max(1, int(round(base_cells * (2 ** i))))
        cy = max(1, int(round(base_cells * aspect * (2 ** i))))
        total += amp * value_noise(shape, cx, cy, rng)
        norm += amp
        amp *= 0.55
    return total / norm


def smooth_mask(noise, lo, hi):
    """Mascara suave 0..1 a partir de um ruido (para manchas)."""
    t = np.clip((noise - lo) / max(hi - lo, 1e-6), 0.0, 1.0)
    return _smoothstep(t)


# --------------------------------------------------------------------------
# Canvas: albedo (float 0..255) + altura + smoothness + metallic
# --------------------------------------------------------------------------


class Canvas:
    def __init__(self, w, h, color, height=0.5, smooth=0.3, metal=0.0, seed=0):
        self.w, self.h = w, h
        self.rng = np.random.default_rng(seed)
        self.albedo = np.empty((h, w, 3), dtype=np.float32)
        self.albedo[:] = color
        self.height = np.full((h, w), height, dtype=np.float32)
        self.smooth = np.full((h, w), smooth, dtype=np.float32)
        self.metal = np.full((h, w), metal, dtype=np.float32)

    # -- desenho basico (tudo com wrap, logo sem emenda) -------------------
    def rect(self, x, y, w, h, color=None, height=None, smooth=None,
             metal=None, alpha=1.0):
        xs = (int(x) + np.arange(int(w))) % self.w
        ys = (int(y) + np.arange(int(h))) % self.h
        idx = np.ix_(ys, xs)
        if color is not None:
            c = np.asarray(color, dtype=np.float32)
            if alpha >= 1.0:
                self.albedo[idx] = c
            else:
                self.albedo[idx] = self.albedo[idx] * (1 - alpha) + c * alpha
        for arr, val in ((self.height, height), (self.smooth, smooth),
                         (self.metal, metal)):
            if val is not None:
                if alpha >= 1.0:
                    arr[idx] = val
                else:
                    arr[idx] = arr[idx] * (1 - alpha) + val * alpha

    def frame(self, x, y, w, h, t, **kw):
        self.rect(x, y, w, t, **kw)
        self.rect(x, y + h - t, w, t, **kw)
        self.rect(x, y, t, h, **kw)
        self.rect(x + w - t, y, t, h, **kw)

    def ellipse(self, cx, cy, rx, ry, color=None, height=None, smooth=None,
                metal=None, alpha=1.0):
        xs = (int(cx - rx) + np.arange(int(2 * rx) + 1)) % self.w
        ys = (int(cy - ry) + np.arange(int(2 * ry) + 1)) % self.h
        dx = (np.arange(int(2 * rx) + 1) - rx) / max(rx, 1)
        dy = (np.arange(int(2 * ry) + 1) - ry) / max(ry, 1)
        mask = (dx[None, :] ** 2 + dy[:, None] ** 2) <= 1.0
        idx = np.ix_(ys, xs)
        if color is not None:
            sub = self.albedo[idx]
            c = np.asarray(color, dtype=np.float32)
            sub[mask] = sub[mask] * (1 - alpha) + c * alpha
            self.albedo[idx] = sub
        for arr, val in ((self.height, height), (self.smooth, smooth),
                         (self.metal, metal)):
            if val is not None:
                sub = arr[idx]
                sub[mask] = sub[mask] * (1 - alpha) + val * alpha
                arr[idx] = sub

    def points(self, xs, ys, color=None, height=None, smooth=None,
               metal=None, alpha=1.0, size=1):
        xs = np.asarray(xs).astype(int)
        ys = np.asarray(ys).astype(int)
        for dy in range(size):
            for dx in range(size):
                xi = (xs + dx) % self.w
                yi = (ys + dy) % self.h
                if color is not None:
                    c = np.asarray(color, dtype=np.float32)
                    if alpha >= 1.0:
                        self.albedo[yi, xi] = c
                    else:
                        self.albedo[yi, xi] = (self.albedo[yi, xi] * (1 - alpha)
                                                + c * alpha)
                for arr, val in ((self.height, height), (self.smooth, smooth),
                                 (self.metal, metal)):
                    if val is not None:
                        if alpha >= 1.0:
                            arr[yi, xi] = val
                        else:
                            arr[yi, xi] = arr[yi, xi] * (1 - alpha) + val * alpha

    def line(self, x0, y0, x1, y1, color, width=2, alpha=1.0, height=None):
        n = max(int(math.hypot(x1 - x0, y1 - y0)) * 2, 2)
        xs = np.linspace(x0, x1, n)
        ys = np.linspace(y0, y1, n)
        self.points(xs, ys, color=color, alpha=alpha, height=height,
                    size=width)

    def gradient_rect(self, x, y, w, h, c0, c1, vertical=True):
        """Retangulo com gradiente linear (sem wrap: usado dentro de janelas)."""
        t = np.linspace(0, 1, h if vertical else w, dtype=np.float32)
        grad = (np.asarray(c0, np.float32)[None, :] * (1 - t[:, None])
                + np.asarray(c1, np.float32)[None, :] * t[:, None])
        if vertical:
            img = np.repeat(grad[:, None, :], w, axis=1)
        else:
            img = np.repeat(grad[None, :, :], h, axis=0)
        self.albedo[y:y + h, x:x + w] = img

    # -- efeitos globais ----------------------------------------------------
    def variation(self, amount, base_cells, seed, octaves=5, height_add=0.0):
        """Variacao de luminancia por fbm periodico (+ relevo opcional)."""
        n = fbm((self.h, self.w), base_cells, octaves, seed,
                aspect=self.h / self.w)
        factor = 1.0 + (n - 0.5) * amount
        self.albedo *= factor[:, :, None]
        if height_add:
            self.height += (n - 0.5) * height_add

    def grain(self, amount, seed, height_add=0.0):
        """Grao por pixel (tiling invisivel: nao ha correlacao espacial)."""
        rng = np.random.default_rng(seed)
        g = rng.random(((self.h + 1) // 2, (self.w + 1) // 2)).astype(np.float32)
        g = np.repeat(np.repeat(g, 2, axis=0), 2, axis=1)[:self.h, :self.w]
        self.albedo += ((g - 0.5) * amount)[:, :, None]
        if height_add:
            self.height += (g - 0.5) * height_add

    def speckle(self, count, colors, alpha=0.8, size=2, height=None):
        xs = self.rng.integers(0, self.w, count)
        ys = self.rng.integers(0, self.h, count)
        pick = self.rng.integers(0, len(colors), count)
        for i, c in enumerate(colors):
            sel = pick == i
            if sel.any():
                self.points(xs[sel], ys[sel], color=c, alpha=alpha,
                            size=size, height=height)

    def stains(self, seed, lo, hi, color, alpha, base_cells=3,
               smooth_to=None, octaves=4):
        """Manchas organicas (oleo, sujeira) via limiar suave de fbm."""
        n = fbm((self.h, self.w), base_cells, octaves, seed,
                aspect=self.h / self.w)
        mask = smooth_mask(n, lo, hi) * alpha
        c = np.asarray(color, dtype=np.float32)
        self.albedo = self.albedo * (1 - mask[:, :, None]) + c * mask[:, :, None]
        if smooth_to is not None:
            self.smooth = self.smooth * (1 - mask) + smooth_to * mask

    def cracks(self, count, color=(18, 18, 20), alpha=0.55, steps=26):
        for _ in range(count):
            x, y = self.rng.uniform(0, self.w), self.rng.uniform(0, self.h)
            ang = self.rng.uniform(0, 2 * math.pi)
            for _ in range(steps):
                nx = x + math.cos(ang) * self.rng.uniform(6, 16)
                ny = y + math.sin(ang) * self.rng.uniform(6, 16)
                self.line(x, y, nx, ny, color, width=2, alpha=alpha,
                          height=0.32)
                x, y = nx, ny
                ang += self.rng.uniform(-0.38, 0.38)


def height_to_normal(height, strength):
    """Normal tangent-space (OpenGL: G para cima) a partir da altura."""
    dx = np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)
    dy = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    nx = -dx * strength
    ny = dy * strength  # imagem y p/ baixo -> v p/ cima inverte o sinal
    nz = np.ones_like(height)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz)
    normal = np.stack([nx * inv, ny * inv, nz * inv], axis=-1)
    return ((normal * 0.5 + 0.5) * 255).clip(0, 255).astype(np.uint8)


def save_surface(out_dir, name, canvas, normal_strength=2.2):
    os.makedirs(out_dir, exist_ok=True)
    albedo = canvas.albedo.clip(0, 255).astype(np.uint8)
    Image.fromarray(albedo, "RGB").save(os.path.join(out_dir, f"{name}_albedo.png"), optimize=True)
    normal = height_to_normal(canvas.height, normal_strength)
    Image.fromarray(normal, "RGB").save(os.path.join(out_dir, f"{name}_normal.png"), optimize=True)
    ms = np.zeros((canvas.h, canvas.w, 4), dtype=np.uint8)
    ms[:, :, 0] = (canvas.metal.clip(0, 1) * 255).astype(np.uint8)
    ms[:, :, 3] = (canvas.smooth.clip(0, 1) * 255).astype(np.uint8)
    Image.fromarray(ms, "RGBA").save(os.path.join(out_dir, f"{name}_ms.png"), optimize=True)
    print(f"  {name}: {canvas.w}x{canvas.h} (albedo/normal/ms)")


def vary(rng, color, amount):
    f = 1.0 + rng.uniform(-amount, amount)
    return tuple(min(255, max(0, c * f)) for c in color)


def glass_pane(c, x, y, w, h, base, rng, smooth=0.88):
    """Vidro com gradiente diagonal de reflexo e variacao por janela."""
    top = vary(rng, tuple(min(255, v * 1.45 + 28) for v in base), 0.10)
    bot = vary(rng, tuple(v * 0.55 for v in base), 0.10)
    c.gradient_rect(x, y, w, h, top, bot, vertical=True)
    # faixa diagonal clara de reflexo
    yy, xx = np.mgrid[y:y + h, x:x + w]
    centre = rng.uniform(0.25, 0.85)
    band = np.abs((xx - x) * 0.7 + (yy - y) - w * centre) < w * rng.uniform(0.10, 0.20)
    sub = c.albedo[y:y + h, x:x + w]
    sub[band] = sub[band] * 0.72 + np.array([210, 228, 240], np.float32) * 0.28
    c.albedo[y:y + h, x:x + w] = sub
    c.rect(x, y, w, h, height=0.34, smooth=smooth, metal=0.0)


# --------------------------------------------------------------------------
# Superficies de chao
# --------------------------------------------------------------------------


def asphalt():
    c = Canvas(1024, 1024, (52, 54, 57), height=0.5, smooth=0.22, seed=11)
    c.variation(0.34, 3, seed=101, octaves=6, height_add=0.05)
    c.variation(0.20, 24, seed=102, octaves=4, height_add=0.04)
    # remendos retangulares de recapeamento (com wrap)
    for i in range(6):
        x, y = c.rng.uniform(0, 1024), c.rng.uniform(0, 1024)
        w, h = c.rng.uniform(180, 420), c.rng.uniform(120, 300)
        tone = c.rng.choice([(44, 46, 49), (60, 61, 63), (48, 47, 45)])
        c.rect(x, y, w, h, color=tone, alpha=0.62, height=0.47, smooth=0.18)
        c.frame(x, y, w, h, 4, color=(30, 30, 32), alpha=0.55, height=0.36)
    # manchas de oleo: escuras e mais lisas (brilham)
    c.stains(seed=103, lo=0.62, hi=0.80, color=(22, 22, 24), alpha=0.75,
             base_cells=4, smooth_to=0.55)
    c.stains(seed=104, lo=0.66, hi=0.85, color=(38, 36, 33), alpha=0.5,
             base_cells=7, smooth_to=0.35)
    # agregado fino: pedrinhas claras/escuras
    c.speckle(26000, [(86, 88, 90), (70, 68, 64), (34, 34, 36), (102, 100, 94)],
              alpha=0.85, size=2)
    c.speckle(9000, [(120, 118, 110), (26, 26, 28)], alpha=0.9, size=1)
    c.cracks(9)
    c.grain(26, seed=105, height_add=0.10)
    return c, 1.6


def sidewalk():
    c = Canvas(1024, 1024, (168, 166, 160), height=0.55, smooth=0.30, seed=21)
    slab = 512
    for sy in range(2):
        for sx in range(2):
            tone = vary(c.rng, (172, 170, 163), 0.07)
            c.rect(sx * slab, sy * slab, slab, slab, color=tone,
                   height=0.55 + c.rng.uniform(-0.02, 0.02),
                   smooth=0.28 + c.rng.uniform(0, 0.08))
    c.variation(0.20, 4, seed=201, octaves=6, height_add=0.03)
    c.stains(seed=202, lo=0.60, hi=0.82, color=(128, 124, 114), alpha=0.45,
             base_cells=5, smooth_to=0.22)
    c.speckle(15000, [(140, 138, 130), (196, 194, 186), (116, 114, 108)],
              alpha=0.7, size=2)
    # rejunte escuro nas bordas das lajotas (2x2 por tile, com wrap)
    for p in (0, slab):
        c.rect(p - 6, 0, 12, 1024, color=(84, 82, 78), height=0.30, smooth=0.20)
        c.rect(0, p - 6, 1024, 12, color=(84, 82, 78), height=0.30, smooth=0.20)
        # bisel: luz de um lado, sombra do outro
        c.rect(p + 6, 0, 5, 1024, color=(198, 196, 188), alpha=0.7, height=0.58)
        c.rect(p - 11, 0, 5, 1024, color=(132, 130, 124), alpha=0.7, height=0.50)
        c.rect(0, p + 6, 1024, 5, color=(198, 196, 188), alpha=0.7, height=0.58)
        c.rect(0, p - 11, 1024, 5, color=(132, 130, 124), alpha=0.7, height=0.50)
    # sujeira acumulada junto ao rejunte
    yy, xx = np.mgrid[0:1024, 0:1024]
    dist = np.minimum(np.minimum(xx % slab, slab - xx % slab),
                      np.minimum(yy % slab, slab - yy % slab))
    dirt = np.clip(1.0 - dist / 90.0, 0, 1) ** 2 * 0.22
    c.albedo *= (1 - dirt[:, :, None])
    c.cracks(5, color=(96, 94, 88), alpha=0.5, steps=16)
    c.grain(20, seed=203, height_add=0.07)
    return c, 2.4


def curb():
    c = Canvas(512, 512, (150, 148, 142), height=0.5, smooth=0.32, seed=31)
    # blocos alternados branco/amarelo desgastados ao longo do meio-fio
    block = 128
    for i in range(4):
        paint = (224, 222, 214) if i % 2 == 0 else (222, 172, 42)
        c.rect(i * block, 56, block, 400, color=vary(c.rng, paint, 0.05),
               height=0.56, smooth=0.38)
    c.variation(0.22, 4, seed=301, octaves=5, height_add=0.03)
    # lascas: concreto aparecendo sob a tinta
    c.speckle(1700, [(150, 148, 142), (132, 130, 124), (112, 110, 104)],
              alpha=0.65, size=3)
    c.speckle(1100, [(96, 94, 90), (186, 184, 176)], alpha=0.55, size=2)
    # bordas superior/inferior de concreto + juntas entre blocos
    c.rect(0, 0, 512, 56, color=(158, 156, 150), height=0.62, smooth=0.30)
    c.rect(0, 456, 512, 56, color=(128, 126, 120), height=0.44, smooth=0.26)
    c.rect(0, 52, 512, 6, color=(90, 88, 84), height=0.40)
    for i in range(4):
        c.rect(i * block - 4, 0, 8, 512, color=(82, 80, 76), height=0.34,
               smooth=0.22)
    # sujeira embaixo
    grad = np.linspace(0, 0.35, 512, dtype=np.float32)[:, None]
    c.albedo *= (1 - np.clip(grad - 0.12, 0, None)[:, :, None])
    c.grain(22, seed=302, height_add=0.08)
    return c, 2.2


def grass():
    c = Canvas(1024, 1024, (74, 116, 52), height=0.5, smooth=0.16, seed=41)
    c.variation(0.42, 3, seed=401, octaves=6, height_add=0.06)
    # manchas amareladas / verde-escuro
    c.stains(seed=402, lo=0.58, hi=0.80, color=(128, 140, 62), alpha=0.55,
             base_cells=4)
    c.stains(seed=403, lo=0.60, hi=0.82, color=(44, 82, 40), alpha=0.55,
             base_cells=5)
    # terra aparecendo
    n = fbm((1024, 1024), 6, 5, seed=404)
    dirt = smooth_mask(n, 0.66, 0.80)
    c.albedo = (c.albedo * (1 - dirt[:, :, None] * 0.85)
                + np.array([104, 82, 56], np.float32) * dirt[:, :, None] * 0.85)
    c.smooth = c.smooth * (1 - dirt) + 0.24 * dirt
    c.height -= dirt * 0.08
    # fios de grama: tracinhos curtos em varios verdes
    greens = [(96, 150, 66), (64, 120, 52), (126, 168, 78), (48, 96, 44),
              (150, 176, 92)]
    for gi, col in enumerate(greens):
        count = 5200
        xs = c.rng.uniform(0, 1024, count)
        ys = c.rng.uniform(0, 1024, count)
        ln = c.rng.uniform(6, 15, count)
        lean = c.rng.uniform(-3.5, 3.5, count)
        # desenha cada fio como sequencia de pontos (vetorizado por passo)
        for t in np.linspace(0, 1, 7):
            c.points(xs + lean * t, ys - ln * t, color=col, alpha=0.9,
                     size=2, height=0.58)
    c.speckle(3000, [(120, 96, 64), (88, 70, 48)], alpha=0.7, size=2)
    c.grain(18, seed=405, height_add=0.06)
    return c, 1.8


def concrete():
    c = Canvas(1024, 1024, (158, 157, 152), height=0.52, smooth=0.34, seed=51)
    c.variation(0.20, 3, seed=501, octaves=6, height_add=0.03)
    c.stains(seed=502, lo=0.58, hi=0.82, color=(122, 120, 114), alpha=0.5,
             base_cells=4, smooth_to=0.26)
    c.stains(seed=503, lo=0.64, hi=0.85, color=(176, 174, 166), alpha=0.4,
             base_cells=6)
    c.speckle(16000, [(132, 131, 126), (184, 182, 176), (108, 107, 102)],
              alpha=0.65, size=2)
    # furos de forma (tie holes) em grade, bem sutis
    for gy in range(4):
        for gx in range(4):
            c.ellipse(gx * 256 + 128, gy * 256 + 128, 9, 9,
                      color=(118, 117, 112), alpha=0.55, height=0.42)
    # juntas grandes 2x2
    for p in (0, 512):
        c.rect(p - 4, 0, 8, 1024, color=(96, 95, 90), height=0.34, smooth=0.24)
        c.rect(0, p - 4, 1024, 8, color=(96, 95, 90), height=0.34, smooth=0.24)
        c.rect(p + 4, 0, 4, 1024, color=(186, 184, 178), alpha=0.6, height=0.55)
        c.rect(0, p + 4, 1024, 4, color=(186, 184, 178), alpha=0.6, height=0.55)
    c.cracks(4, color=(104, 103, 98), alpha=0.45, steps=18)
    c.grain(20, seed=504, height_add=0.07)
    return c, 2.2


def roof():
    c = Canvas(1024, 1024, (150, 84, 58), height=0.5, smooth=0.40, seed=61)
    row_h, tile_w = 128, 128
    for ry in range(8):
        for tx in range(8):
            tone = vary(c.rng, (156, 86, 58), 0.13)
            if c.rng.random() < 0.08:  # telha trocada, mais nova
                tone = vary(c.rng, (178, 104, 70), 0.06)
            x, y = tx * tile_w, ry * row_h
            # curvatura da telha: luz no meio, sombra nas bordas
            t = np.linspace(0, 1, tile_w, dtype=np.float32)
            shade = 0.66 + 0.50 * np.clip(np.sin(t * math.pi), 0, None) ** 1.2
            img = np.asarray(tone, np.float32)[None, None, :] * shade[None, :, None]
            c.albedo[y:y + row_h, x:x + tile_w] = np.repeat(img, row_h, axis=0)
            c.height[y:y + row_h, x:x + tile_w] = (
                0.42 + 0.30 * np.sin(t * math.pi)[None, :])
            # sombra da sobreposicao da fileira de cima
            grad = np.linspace(0.62, 1.0, 22, dtype=np.float32)
            c.albedo[y:y + 22, x:x + tile_w] *= grad[:, None, None]
            c.rect(x, y + row_h - 5, tile_w, 5, color=(84, 44, 30),
                   alpha=0.85, height=0.36)
            c.rect(x, y, 3, row_h, color=(96, 52, 36), alpha=0.35, height=0.40)
    c.variation(0.18, 5, seed=601, octaves=5)
    # musgo/sujeira
    c.stains(seed=602, lo=0.62, hi=0.84, color=(92, 104, 64), alpha=0.4,
             base_cells=6, smooth_to=0.20)
    c.speckle(7000, [(110, 60, 42), (186, 116, 84), (70, 66, 52)],
              alpha=0.7, size=2)
    c.grain(20, seed=603, height_add=0.06)
    return c, 2.6


def zebra():
    c = Canvas(512, 256, (52, 54, 57), height=0.5, smooth=0.22, seed=71)
    c.variation(0.30, 3, seed=701, octaves=5, height_add=0.04)
    c.speckle(7000, [(86, 88, 90), (34, 34, 36), (102, 100, 94)],
              alpha=0.85, size=2)
    # listras brancas verticais (ao longo da altura), gastas
    wear = fbm((256, 512), 10, 5, seed=702, aspect=0.5)
    for i in range(4):
        x = i * 128 + 28
        c.rect(x, 0, 72, 256, color=(226, 226, 220), height=0.56, smooth=0.36)
    # desgaste: asfalto reaparecendo onde o ruido passa do limiar
    stripe = np.zeros((256, 512), bool)
    for i in range(4):
        stripe[:, i * 128 + 28:i * 128 + 100] = True
    worn = stripe & (wear > 0.64)
    alpha = np.clip((wear - 0.64) * 3, 0, 0.75)
    asphalt_col = np.array([58, 59, 61], np.float32)
    c.albedo[worn] = (c.albedo[worn] * (1 - alpha[worn][:, None])
                      + asphalt_col * alpha[worn][:, None])
    c.smooth[worn] = 0.24
    c.height[worn] = 0.50
    # sujeira de pneu sobre a tinta
    c.stains(seed=703, lo=0.62, hi=0.85, color=(86, 84, 80), alpha=0.22,
             base_cells=4)
    c.grain(24, seed=704, height_add=0.08)
    return c, 1.8


# --------------------------------------------------------------------------
# Fachadas (tile = altura da fachada; repetem sem emenda na horizontal)
# --------------------------------------------------------------------------


def facade_centro():
    # torre de vidro: grade 8x8, janela = 1/8 da largura do tile
    c = Canvas(1024, 1024, (46, 52, 58), height=0.6, smooth=0.55, metal=0.7,
               seed=81)
    cell = 128
    for gy in range(8):
        for gx in range(8):
            x, y = gx * cell, gy * cell
            ground = gy == 7  # terreo mais escuro
            r = c.rng.random()
            if ground:
                base = (38, 52, 64)
            elif r < 0.10:
                base = (150, 124, 84)      # janela acesa (quente)
            elif r < 0.24:
                base = (30, 44, 58)        # janela escura
            else:
                base = (72, 116, 152)      # vidro azulado
            glass_pane(c, x + 13, y + 13, cell - 26, cell - 26, base, c.rng,
                       smooth=0.90 if not ground else 0.80)
            # montante central + travessa
            c.rect(x + cell // 2 - 3, y + 13, 6, cell - 26,
                   color=(58, 64, 70), height=0.62, smooth=0.55, metal=0.75)
            if c.rng.random() < 0.3:  # persiana entreaberta
                for ly in range(y + 20, y + cell - 34, 9):
                    c.rect(x + 16, ly, cell - 32, 3, color=(196, 200, 202),
                           alpha=0.35)
            # peitoril / sombra sob a laje
            c.rect(x, y + cell - 10, cell, 10, color=(34, 38, 42),
                   height=0.66, smooth=0.5, metal=0.7)
            c.rect(x, y, 6, cell, color=(62, 68, 74), height=0.66,
                   smooth=0.55, metal=0.75)
    c.variation(0.10, 6, seed=801, octaves=4)
    c.grain(10, seed=802, height_add=0.02)
    return c, 2.4


def facade_comercial():
    c = Canvas(1024, 1024, (214, 200, 176), height=0.5, smooth=0.26, seed=91)
    c.variation(0.14, 4, seed=901, octaves=5, height_add=0.02)
    # janelas dos andares superiores: 4 colunas x 2 fileiras
    for gy in range(2):
        for gx in range(4):
            x, y = gx * 256 + 58, gy * 256 + 52
            c.frame(x - 10, y - 10, 160, 180, 10, color=(238, 232, 220),
                    height=0.58, smooth=0.4)
            glass_pane(c, x, y, 140, 160, (66, 96, 118), c.rng, smooth=0.85)
            c.rect(x + 66, y, 7, 160, color=(90, 88, 84), height=0.56,
                   smooth=0.5, metal=0.6)
            c.rect(x - 14, y + 172, 168, 10, color=(196, 184, 160),
                   height=0.6)  # peitoril
            if c.rng.random() < 0.55:  # ar-condicionado
                ax, ay = x + 96, y + 186
                c.rect(ax, ay, 62, 44, color=(206, 208, 206), height=0.72,
                       smooth=0.45, metal=0.3)
                for ly in range(ay + 8, ay + 40, 8):
                    c.rect(ax + 6, ly, 50, 3, color=(140, 142, 140), alpha=0.8)
    # faixa de letreiro colorida (sem texto), em segmentos
    sign_cols = [(28, 128, 140), (214, 110, 44), (44, 84, 150), (168, 44, 56)]
    for i in range(4):
        c.rect(i * 256, 560, 256, 84, color=sign_cols[i], height=0.64,
               smooth=0.5)
        c.rect(i * 256, 560, 256, 10, color=(255, 255, 255), alpha=0.25)
        c.rect(i * 256, 634, 256, 10, color=(0, 0, 0), alpha=0.25)
    # vitrines do terreo: 4 lojas
    for i in range(4):
        x = i * 256
        c.rect(x, 644, 256, 380, color=(70, 66, 60), height=0.52, smooth=0.4,
               metal=0.4)
        glass_pane(c, x + 16, 664, 224, 300, (58, 92, 110), c.rng, smooth=0.88)
        # interior sugerido: prateleiras/balcao escuros atras do vidro
        for sy in (740, 820, 900):
            c.rect(x + 24, sy, 208, 12, color=(40, 44, 48), alpha=0.45)
        c.rect(x + 118, 664, 8, 300, color=(52, 52, 54), height=0.58,
               smooth=0.5, metal=0.7)  # porta
        c.rect(x, 964, 256, 60, color=(96, 92, 86), height=0.46, smooth=0.3)
    c.stains(seed=902, lo=0.64, hi=0.86, color=(150, 138, 116), alpha=0.35,
             base_cells=5)
    c.grain(14, seed=903, height_add=0.03)
    return c, 2.4


def facade_residencial():
    c = Canvas(1024, 1024, (227, 189, 166), height=0.5, smooth=0.24, seed=111)
    c.variation(0.12, 4, seed=1101, octaves=6, height_add=0.02)
    c.variation(0.10, 32, seed=1102, octaves=3, height_add=0.03)  # reboco fino
    for gy in range(4):
        for gx in range(4):
            x, y = gx * 256, gy * 256
            # janela com moldura
            wx, wy = x + 68, y + 34
            c.frame(wx - 10, wy - 10, 140, 150, 10, color=(244, 238, 228),
                    height=0.58, smooth=0.4)
            if c.rng.random() < 0.45:
                # persiana fechada
                c.rect(wx, wy, 120, 130, color=(206, 200, 188), height=0.44,
                       smooth=0.35)
                for ly in range(wy + 6, wy + 126, 10):
                    c.rect(wx + 4, ly, 112, 4, color=(160, 152, 138),
                           alpha=0.85, height=0.40)
            else:
                glass_pane(c, wx, wy, 120, 130, (84, 112, 128), c.rng,
                           smooth=0.85)
                c.rect(wx + 56, wy, 7, 130, color=(120, 116, 110), height=0.56,
                       smooth=0.5, metal=0.5)
                if c.rng.random() < 0.5:  # cortina
                    c.rect(wx + 6, wy + 6, 34, 118, color=(238, 232, 220),
                           alpha=0.75)
            # varanda simples: laje + guarda-corpo
            c.rect(x + 34, y + 196, 188, 14, color=(236, 224, 208),
                   height=0.74, smooth=0.35)
            c.rect(x + 34, y + 210, 188, 8, color=(150, 124, 106),
                   alpha=0.8, height=0.6)  # sombra sob a laje
            for bx in range(x + 40, x + 216, 18):
                c.rect(bx, y + 150, 5, 48, color=(92, 92, 96), height=0.7,
                       smooth=0.5, metal=0.7)
            c.rect(x + 34, y + 146, 188, 7, color=(92, 92, 96), height=0.72,
                   smooth=0.5, metal=0.7)
            # faixa entre andares
            c.rect(x, y + 248, 256, 8, color=(204, 164, 140), alpha=0.8,
                   height=0.54)
    c.stains(seed=1103, lo=0.66, hi=0.88, color=(176, 140, 116), alpha=0.3,
             base_cells=5)
    c.grain(14, seed=1104, height_add=0.03)
    return c, 2.4


def facade_industrial():
    c = Canvas(1024, 1024, (138, 150, 156), height=0.5, smooth=0.45, metal=0.55,
               seed=121)
    # chapa corrugada vertical (periodo 32px -> tiling perfeito)
    t = np.linspace(0, 2 * math.pi, 32, endpoint=False, dtype=np.float32)
    wave = np.sin(t)
    shade = 0.78 + 0.30 * (wave * 0.5 + 0.5)
    c.albedo *= np.tile(shade, 32)[None, :, None]
    c.height[:] = 0.5 + 0.22 * np.tile(wave, 32)[None, :]
    c.variation(0.16, 4, seed=1201, octaves=5)
    # emendas horizontais das chapas + parafusos
    for py in (0, 256, 512, 768):
        c.rect(0, py - 3, 1024, 7, color=(92, 102, 108), alpha=0.85,
               height=0.38, smooth=0.4, metal=0.5)
        c.rect(0, py + 4, 1024, 4, color=(178, 188, 194), alpha=0.6,
               height=0.58)
        for px in range(16, 1024, 64):
            c.ellipse(px, py + 18, 4, 4, color=(80, 88, 94), alpha=0.9,
                      height=0.62, metal=0.8, smooth=0.5)
    # janelas altas pequenas
    for i in range(6):
        x = i * 170 + 42
        c.frame(x - 8, 84, 104, 76, 8, color=(70, 78, 84), height=0.6,
                smooth=0.45, metal=0.7)
        glass_pane(c, x, 92, 88, 60, (70, 96, 108), c.rng, smooth=0.8)
        for mx in range(x + 20, x + 84, 22):
            c.rect(mx, 92, 5, 60, color=(70, 78, 84), height=0.58, metal=0.7)
    # ferrugem: escorrido vertical + base
    streak = fbm((1024, 1024), 26, 3, seed=1202, aspect=0.08)
    base_grad = np.clip(np.linspace(-0.95, 1.0, 1024, dtype=np.float32), 0, 1)
    rust = smooth_mask(streak * 0.55 + base_grad[:, None] * 0.55, 0.68, 0.98)
    rust_col = np.array([140, 82, 48], np.float32)
    c.albedo = c.albedo * (1 - rust[:, :, None] * 0.62) + rust_col * rust[:, :, None] * 0.62
    c.smooth = c.smooth * (1 - rust) + 0.22 * rust
    c.metal = c.metal * (1 - rust * 0.8)
    c.stains(seed=1203, lo=0.66, hi=0.88, color=(104, 66, 42), alpha=0.45,
             base_cells=6, smooth_to=0.2)
    c.grain(16, seed=1204, height_add=0.03)
    return c, 2.0


def facade_universitario():
    c = Canvas(1024, 1024, (150, 96, 72), height=0.5, smooth=0.28, seed=131)
    # tijolo aparente: fiadas de 32px, tijolo 128px com junta desencontrada
    brick_w, brick_h = 128, 32
    for row in range(1024 // brick_h):
        offset = (brick_w // 2) if row % 2 else 0
        for bx in range(-1, 9):
            x = bx * brick_w + offset
            tone = vary(c.rng, (156, 98, 72), 0.14)
            if c.rng.random() < 0.06:
                tone = vary(c.rng, (126, 74, 56), 0.08)
            c.rect(x + 3, row * brick_h + 3, brick_w - 6, brick_h - 6,
                   color=tone, height=0.54, smooth=0.28)
    c.variation(0.16, 6, seed=1301, octaves=5, height_add=0.02)
    c.speckle(12000, [(120, 74, 54), (184, 124, 92), (98, 62, 46)],
              alpha=0.6, size=2)
    # faixa de concreto (cornija) no topo e no meio
    for fy in (0, 496):
        c.rect(0, fy, 1024, 34, color=(206, 200, 188), height=0.68,
               smooth=0.38)
        c.rect(0, fy + 34, 1024, 8, color=(120, 92, 72), alpha=0.75,
               height=0.5)
    # janelas em arco: 4 colunas x 2 fileiras
    for gy in range(2):
        for gx in range(4):
            cx = gx * 256 + 128
            top = gy * 512 + 92
            w, h = 132, 300
            x = cx - w // 2
            # moldura de pedra (retangulo + semicirculo)
            c.rect(x - 14, top + 52, w + 28, h - 52, color=(216, 208, 192),
                   height=0.66, smooth=0.4)
            c.ellipse(cx, top + 52, w // 2 + 14, 66, color=(216, 208, 192),
                      height=0.66, smooth=0.4)
            # vidro
            glass_pane(c, x, top + 52, w, h - 52, (62, 88, 104), c.rng,
                       smooth=0.85)
            c.ellipse(cx, top + 52, w // 2, 54, color=(96, 128, 148),
                      height=0.34, smooth=0.85)
            # caixilhos
            c.rect(cx - 4, top + 6, 8, h - 6, color=(84, 78, 70), height=0.56,
                   smooth=0.45, metal=0.4)
            for my in (top + 130, top + 216):
                c.rect(x, my, w, 7, color=(84, 78, 70), height=0.56,
                       smooth=0.45, metal=0.4)
            # peitoril
            c.rect(x - 22, top + h, w + 44, 16, color=(216, 208, 192),
                   height=0.7, smooth=0.4)
    c.stains(seed=1302, lo=0.66, hi=0.88, color=(110, 72, 54), alpha=0.35,
             base_cells=5)
    c.grain(16, seed=1303, height_add=0.04)
    return c, 2.6


# --------------------------------------------------------------------------
# Agua (so normal map)
# --------------------------------------------------------------------------


def water_normal(out_dir):
    size = 1024
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    height = np.zeros((size, size), dtype=np.float32)
    # senos com numero inteiro de ciclos -> periodicos (sem emenda)
    rng = np.random.default_rng(141)
    for _ in range(26):
        kx = rng.integers(-14, 15)
        ky = rng.integers(-14, 15)
        if kx == 0 and ky == 0:
            continue
        phase = rng.uniform(0, 2 * math.pi)
        amp = 1.0 / (1.0 + math.hypot(kx, ky))
        height += amp * np.sin(2 * math.pi * (kx * xx + ky * yy) / size + phase)
    height += (fbm((size, size), 6, 4, seed=1401) - 0.5) * 1.6
    normal = height_to_normal(height, strength=0.85)
    os.makedirs(out_dir, exist_ok=True)
    Image.fromarray(normal, "RGB").save(os.path.join(out_dir, "water_normal.png"), optimize=True)
    print(f"  water_normal: {size}x{size} (so normal)")


SURFACES = [
    ("asphalt", asphalt),
    ("sidewalk", sidewalk),
    ("curb", curb),
    ("facade_centro", facade_centro),
    ("facade_comercial", facade_comercial),
    ("facade_residencial", facade_residencial),
    ("facade_industrial", facade_industrial),
    ("facade_universitario", facade_universitario),
    ("grass", grass),
    ("concrete", concrete),
    ("roof", roof),
    ("zebra", zebra),
]


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    default_out = os.path.normpath(
        os.path.join(here, "..", "..", "Assets", "Resources", "Textures"))
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--out", default=default_out, help="pasta de saida")
    ap.add_argument("--only", default="",
                    help="lista separada por virgula (ex.: asphalt,grass,water)")
    args = ap.parse_args()
    print(f"Gerando texturas em {args.out}")
    only = {t.strip() for t in args.only.split(",") if t.strip()}
    for name, fn in SURFACES:
        if only and name not in only:
            continue
        canvas, strength = fn()
        save_surface(args.out, name, canvas, normal_strength=strength)
    if not only or "water" in only or "water_normal" in only:
        water_normal(args.out)
    print("Pronto.")


if __name__ == "__main__":
    sys.exit(main())
