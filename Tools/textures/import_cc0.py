#!/usr/bin/env python3
"""Importa assets CC0 gratuitos (V7) e converte p/ o formato do jogo.

Fontes oficiais (licenca CC0 1.0, sem atribuicao obrigatoria; creditamos
mesmo assim no README):
- Poly Haven HDRI "Kloofendal 48d Partly Cloudy (Pure Sky)" 2K .hdr
  https://polyhaven.com/a/kloofendal_48d_partly_cloudy_puresky
- ambientCG Asphalt012 (asfalto), PavingStones092 (calcada),
  Concrete034 (concreto/patio) 1K JPG
  https://ambientcg.com/a/Asphalt012 etc.

Uso: python3 Tools/textures/import_cc0.py [--cache DIR]
Baixa os zips/hdr p/ o cache (padrao /tmp/assets-v7) se nao existirem e
gera em Assets/Resources/Textures/: asphalt_*, sidewalk_*, concrete_*
(albedo/normal/ms) e sky_hdri.hdr. Os binarios nao viajam no snapshot do
GitHub; clone limpo roda este script (ou cai no fallback procedural).
Requer Pillow (pip install pillow).
"""
import io
import os
import sys
import urllib.request
import zipfile

from PIL import Image, ImageChops, ImageEnhance

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
OUT = os.path.join(ROOT, "Assets", "Resources", "Textures")
CACHE = sys.argv[sys.argv.index("--cache") + 1] if "--cache" in sys.argv else "/tmp/assets-v7"

SKY_URL = ("https://dl.polyhaven.org/file/ph-assets/HDRIs/hdr/2k/"
           "kloofendal_48d_partly_cloudy_puresky_2k.hdr")
# nome no jogo -> (asset ambientCG, fator de smoothness, clarear albedo)
SETS = {
    "asphalt": ("Asphalt012", 0.38, 1.18),
    "sidewalk": ("PavingStones092", 0.32, 1.05),
    "concrete": ("Concrete034", 0.35, 1.0),
}


def fetch(url, path):
    if os.path.exists(path) and os.path.getsize(path) > 10000:
        return path
    print("baixando", url)
    urllib.request.urlretrieve(url, path)
    return path


def main():
    os.makedirs(CACHE, exist_ok=True)
    os.makedirs(OUT, exist_ok=True)
    sky = fetch(SKY_URL, os.path.join(CACHE, "sky_2k.hdr"))
    with open(sky, "rb") as f, open(os.path.join(OUT, "sky_hdri.hdr"), "wb") as g:
        g.write(f.read())
    print("sky_hdri.hdr ok")
    for game_name, (asset, smooth_k, brighten) in SETS.items():
        zpath = fetch("https://ambientcg.com/get?file=%s_1K-JPG.zip" % asset,
                      os.path.join(CACHE, asset + ".zip"))
        z = zipfile.ZipFile(zpath)

        def img(suffix):
            name = [n for n in z.namelist() if n.endswith(suffix)][0]
            return Image.open(io.BytesIO(z.read(name))).convert("RGB")

        albedo = img("_Color.jpg")
        # Asphalt012/PavingStones092 tem veios/tijolo avermelhados que brigam
        # com a paleta cartoon: dessatura p/ cinza urbano (conferido em print).
        if game_name in ("asphalt", "sidewalk"):
            albedo = ImageEnhance.Color(albedo).enhance(0.3)
        if brighten != 1.0:
            albedo = albedo.point(lambda v: min(255, int(v * brighten)))
        try:  # AO embutido no albedo (sombra de contato barata, Gemini V7)
            ao = img("_AmbientOcclusion.jpg")
            albedo = ImageChops.multiply(albedo, ao.point(lambda v: 140 + v * 115 // 255))
        except IndexError:
            pass
        albedo.save(os.path.join(OUT, game_name + "_albedo.jpg"), quality=88)
        img("_NormalGL.jpg").save(os.path.join(OUT, game_name + "_normal.jpg"), quality=90)
        rough = img("_Roughness.jpg").convert("L")
        smooth = rough.point(lambda v: max(0, min(255, int((255 - v) * smooth_k))))
        ms = Image.merge("RGBA", (Image.new("L", rough.size, 0),
                                  Image.new("L", rough.size, 0),
                                  Image.new("L", rough.size, 0), smooth))
        ms.save(os.path.join(OUT, game_name + "_ms.png"))
        print(game_name, "<-", asset, "ok")


if __name__ == "__main__":
    main()
