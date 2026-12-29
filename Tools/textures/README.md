# Texturas PBR procedurais (V6)

Geradas por `make_textures.py` (Python + numpy + Pillow, seeds fixas —
a saída é determinística). Os PNGs vivem em `Assets/Resources/Textures/`
e são carregados com `Resources.Load<Texture2D>("Textures/<nome>")`.

## Como regenerar

```bash
# a partir da raiz do projeto Unity; leva ~1 min (PNG otimizado)
python3 Tools/textures/make_textures.py

# só algumas superfícies
python3 Tools/textures/make_textures.py --only asphalt,grass,water

# outra pasta de saída
python3 Tools/textures/make_textures.py --out /tmp/texturas
```

## O que cada mapa é

Para cada superfície `<nome>`:

| Arquivo | Conteúdo |
|---|---|
| `<nome>_albedo.png` | Cor base (sRGB), com sujeira/AO falso pintado nas juntas e bases |
| `<nome>_normal.png` | Normal map tangent-space (convenção OpenGL, canal G para cima), derivado de um mapa de altura coerente com o albedo (rejunte/janela afundada, corrugado ondulado etc.) |
| `<nome>_ms.png` | RGBA no formato do mapa *Metallic* do shader Standard: **R = metallic**, G/B = 0, **A = smoothness** |

Exceção: `water_normal.png` é só o normal map de ondulação do lago
(o material usa cor própria, sem albedo/ms).

Valores típicos de smoothness: asfalto 0,22 (manchas de óleo até ~0,55),
calçada/concreto 0,30–0,34, grama 0,16, telha 0,40, vidro das fachadas
0,85–0,90, parede 0,24–0,28, chapa industrial 0,45 (ferrugem 0,22).
Metallic só onde há metal de verdade: montantes/guarda-corpo 0,5–0,75,
chapa corrugada 0,55; vidro e o resto = 0.

## Import settings no Unity

Os PNGs são salvos "crus"; quem configura é o import:

- `*_albedo.png` → Texture Type **Default**, **sRGB (Color Texture) ligado**.
- `*_normal.png` e `water_normal.png` → Texture Type **Normal map**
  (isso também desliga o sRGB).
- `*_ms.png` → Texture Type **Default**, **sRGB desligado** (dado linear).
- Wrap Mode **Repeat** em todas (são tiles).
- Compression: deixar a padrão da plataforma; os PNGs somam ~17 MB no
  repositório por causa do grão fino, mas o Unity comprime na importação.

Se as texturas forem configuradas por código/Editor script, aplicar o
mesmo: albedo sRGB, normal como NormalMap, ms linear.

## Tiling e orientação

- Ruído periódico (value noise com wrap somado em oitavas), manchas e
  remendos desenhados com wrap, grades que dividem o tile: as
  superfícies de chão (`asphalt`, `sidewalk`, `curb`, `grass`,
  `concrete`, `roof`) repetem sem emenda nos dois eixos.
- **Fachadas** repetem sem emenda na **horizontal**; na vertical o tile
  é a altura da fachada (térreo embaixo, letreiro/vitrines no
  `facade_comercial`, ferrugem na base do `facade_industrial`). Não
  repetir verticalmente, ou o térreo reaparece no meio do prédio.
- `facade_centro`: grade 8×8, janela = 1/8 da largura do tile; última
  fileira é o térreo, mais escuro.
- `zebra` (512×256): listras **verticais** no arquivo (ao longo da
  altura). Se a faixa no jogo ficar girada, rotacionar o UV 90° ou
  trocar tiling x/y no material.
- `curb` (512×512): blocos branco/amarelo alternados ao longo do eixo
  X, com faixas de concreto nas bordas superior/inferior do arquivo.
- `roof`: fileiras de telha ao longo do eixo X, sombra de sobreposição
  no topo de cada fileira.

## Superfícies

`asphalt`, `sidewalk` (lajotas 2×2), `curb`, `facade_centro`,
`facade_comercial`, `facade_residencial`, `facade_industrial`,
`facade_universitario`, `grass`, `concrete`, `roof`, `zebra`
(512×256) e `water_normal` — todas 1024×1024 salvo `curb` (512×512)
e `zebra`.
