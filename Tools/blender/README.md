# Assets 3D V6 — pipeline Blender → FBX → Unity

Todos os modelos são gerados por código (`make_assets.py`, Python headless do
Blender 4.5), sem nenhum asset externo. Os FBX ficam em
`Assets/Resources/Models/` e podem ser carregados com `Resources.Load`.

## Pipeline: model → preview → integrate

1. **Model** — edite `make_assets.py` (carrocerias são lofts de perfil lateral
   com seções arredondadas; props usam lathe/tube/boxes com bevel; vidros da
   van/ônibus/caminhão são vãos reais abertos com boolean para o interior
   aparecer). Regenere tudo:
   ```
   blender -b --factory-startup --python make_assets.py -- \
       --out <pasta-dos-fbx> --manifest manifest.json
   ```
   Sem `--out`, o destino padrão é `../../Assets/Resources/Models` relativo
   ao script. `--only car_sedan,prop_tree` gera um subconjunto.
   No PC do Wagner o Blender portátil fica em
   `C:\Users\wagne\Tools\blender-4.5.3-windows-x64\blender.exe` e a cópia de
   trabalho em `C:\Users\wagne\Tools\corrida-v6\`.
2. **Preview** — renderiza os FBX **reimportados** (valida o arquivo, não a
   cena de origem) em 5 cenas: carros juntos, sedan close, props, prédio e
   checkpoint+posto:
   ```
   blender -b --factory-startup --python make_assets.py -- \
       --fbxdir <pasta-dos-fbx> --preview <pasta-dos-pngs>
   ```
3. **Validate** — reimporta cada FBX e confere objetos, tris, bounds, UVs,
   pivôs das rodas e orientação (farol em +Y, lanterna em −Y no Blender):
   ```
   blender -b --factory-startup --python make_assets.py -- \
       --validate <pasta-dos-fbx> --manifest validate.json
   ```
4. **Integrate** — copie os `.fbx` para `Assets/Resources/Models/` (local e
   PC). O Unity gera os `.meta` na primeira importação.

## Escala e orientação (confirmado por reimportação)

- Metros, origem no centro do asset ao nível do chão (contato do pneu /
  piso em 0). Cada FBX tem um nó raiz vazio com o nome do asset
  (ex.: `car_sedan`) e os meshes como filhos.
- No Blender: X = largura (esquerda −X, direita +X), Y = comprimento com a
  **frente em +Y**, Z = cima.
- Exportação FBX com `axis_forward='-Z'`, `axis_up='Y'`,
  `apply_unit_scale=True`, `apply_scale_options='FBX_SCALE_ALL'`.
  Resultado esperado no Unity: **frente +Z, cima +Y, esquerda −X, escala
  1 unidade = 1 m, raiz com scale 1** (sem rotação −90°).
  Conferência rápida do integrador: bounds do `car_sedan` no Unity devem ser
  aprox. X 1,95 × Y 1,47 × Z 4,37 m, com `Headlight_L` em Z positivo e
  `Wheel_FL` em (−0,825; 0,33; +1,35).
- Rodas são objetos separados (`Wheel_FL/FR/RL/RR`) com **pivô no centro da
  roda** e eixo de giro transversal (X no Unity): girar em X anda, girar o
  pai em Y esterça.

## Nomes de objetos (contrato de integração)

Veículos: `Body*` (carroceria, teto, pilares), `Glass*`, `Wheel_FL/FR/RL/RR`,
`Headlight_L/R` (+ `Headlight*` faróis de neblina), `Taillight_L/R`,
`Turn_LF/RF/LR/RR`, `Trim*` (para-choques, grade, espelhos, arcos de roda),
`Chrome*`, `Interior` (bancos/painel/volante, objeto único), `Driver`
(motorista, objeto único), `Plate*`, `TaxiSign` (só no táxi),
`PaintAlt*` (cor secundária: teto/faixa do ônibus, baú do caminhão).
Props: `Trunk`/`Canopy*` (árvore), `LampPole`/`LampArm`/`LampHead`/`LampGlow`
(poste — o braço avança para **+X**; rotacione para ficar sobre a pista),
`Bench*`, `Trash*`, `Hydrant*`, `BusStop*` + `Glass*`/`Sign*` (abertura para
+Y), `ConeBody`/`ConeStripe`/`ConeBase`, `PumpBody`/`PumpScreen`/`PumpHose`
(tela para +Y), `Arch*` (passagem ao longo de Y no Blender / Z no Unity;
vão livre 11 m × 6 m), `Building*` (entrada e marquise para +Y).

Os materiais do Blender (`Paint`, `PaintAlt`, `Glass`, `Tire`, `Trim`,
`Chrome`, `LightF`, `LightR`, `Turn`, `Interior`, `Plate`, …) são só
referência de cor — o Unity deve trocar o material pelo **prefixo do nome do
objeto**. UVs simples e válidos em tudo (smart/box/loft), pensados para
material por cor, não para textura pintada.

## Assets gerados (tris e bounds totais, incl. espelhos/acessórios)

| Asset | Tris | Larg. × Comp. × Alt. (m) | Observação |
|---|---:|---|---|
| car_hatch | 8.540 | 1,95 × 4,22 × 1,49 | carroceria 1,85 × 4,15; aerofólio |
| car_sedan | 8.500 | 1,95 × 4,37 × 1,47 | carroceria 1,85 × 4,30 × 1,45 |
| car_taxi | 8.852 | 1,95 × 4,37 × 1,72 | sedan + `TaxiSign` + faixa xadrez |
| car_van | 8.255 | 2,32 × 4,99 × 1,95 | carroceria 1,95 × 4,90; largura é dos espelhos |
| car_bus | 8.370 | 2,99 × 10,20 × 3,22 | carroceria 2,50 × 10,0 × 3,10; porta na direita |
| car_truck | 8.136 | 2,58 × 6,72 × 2,94 | baú 2,30 de largura; altura é do escapamento |
| prop_tree | 648 | 3,78 × 3,41 × 5,02 | tronco + 5 copas low-poly |
| prop_lamp | 596 | 3,11 × 0,60 × 6,08 | braço curvo para +X, luminária a 6,0 m |
| prop_bench | 468 | 1,80 × 0,83 × 1,13 | frente para +Y |
| prop_trash | 1.012 | 0,73 × 0,72 × 0,88 | |
| prop_hydrant | 1.056 | 0,61 × 0,55 × 0,82 | |
| prop_busstop | 676 | 4,39 × 1,56 × 3,03 | abrigo 3,85 m + placa; abertura +Y |
| prop_cone | 364 | 0,42 × 0,42 × 0,75 | faixa branca `ConeStripe` |
| prop_gaspump | 864 | 0,97 × 0,58 × 1,72 | tela +Y, mangueira no lado direito |
| prop_checkpoint | 2.272 | 12,85 × 1,15 × 6,94 | vão livre 11 × 6 m, viga xadrez |
| prop_building | 3.332 | 21,11 × 23,00 × 32,40 | módulo 20 × 20 × 30 m; marquise +Y, platibanda, caixa d'água e casa de máquinas acima dos 30 m |

## Ressalvas para a integração

- Bounds incluem espelhos (carros/van/ônibus), placa do táxi, pods de ar do
  ônibus e marquise/caixa d'água do prédio — não normalize a escala pelos
  bounds totais sem considerar isso; as dimensões de carroceria estão na
  tabela.
- O vidro (`Glass*`) é uma casca transparente: com backface culling do
  Unity, as paredes internas da carroceria somem e o interior
  (`Interior`/`Driver`) aparece — comportamento esperado e desejado.
- O motorista fica do lado esquerdo (−X), como no Brasil.
- Sombras: os meshes são fechados (lofts com tampa, boolean aplicado);
  servem para shadow casting sem ajustes.
