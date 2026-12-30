# Corrida de Trânsito Simulador

Jogo de corrida em que **não vence quem chega primeiro — vence quem chega com mais pontos respeitando as leis de trânsito**. Você corre contra 3 bots (Marina, Carlos e Beatriz) num circuito pela cidade 3D com modelos do Blender e texturas PBR geradas por código (sem assets externos), do sinal de largada, passando por **8 checkpoints**, até o arco de chegada. Você pode escolher qualquer caminho entre os checkpoints — o GPS recalcula a rota.

> **V4:** cidade ainda maior (**10×10 cruzamentos**, ruas a cada 76 m) com **6 distritos** de identidade própria (Centro de torres de vidro, Comercial de lojas/toldos/letreiros, Residencial de casinhas/cercas, Industrial de galpões/chaminés/contêineres, Parque com lago e verde denso, Universitário com campus/quadra), **semáforos flutuantes gigantes** (~4 m, tamanho de um carro, sobre a faixa, sem colisão, balançando/pulsando como ícone de mapa), **zonas de trânsito intenso** (Centro e Av. Comercial, manchas laranja no minimapa conforme a densidade real de NPCs), **multidão de pedestres nas calçadas dos bloqueios** (cortar pela calçada é arriscado e multa), circuito pelos distritos com **bônus de novidade no GPS** (rota quase sem repetir ruas: ~3% de repetição nos testes) e **pontuação rebalanceada** (recompensa bem maior, multas mais leves, extrato ganhos × multas no fim). Rota com desvios de ~4,8–5,2 km (mínimo teórico flat-out ~4 min; ruas comuns a 50 km/h e avenidas a 60 para a corrida típica ficar em ~7–9 min). **Multiplayer real ainda não existe** — é o próximo passo planejado.

## V10.1 — correção urgente: chão da cidade (2026-12-30)

- **Bug:** na V10, a limpeza do corredor do trem destruía a "Grama" (caixa 1700×1×1700 cujo colisor é o chão dos carros) porque ela cruza o corredor e tem altura 1. Sem chão, todos os carros caíam pelo asfalto na largada e ficavam invisíveis/imóveis.
- **Correção:** terreno/chão nunca entra na limpeza nem na contagem do corredor (exclusão por nome — Grama/Colina/Nuvem —, por tamanho >80 m e por estar abaixo do nível da rua). Rede de segurança extra: carro abaixo de y=-0,8 volta p/ y=0,4 com velocidade vertical zerada.
- **Testes:** asserts novos provam que a Grama com colisor existe após a limpeza e que jogador/bots estão sobre o chão no grid. Fuel pass=149 fail=0, ambulance pass=139 fail=0.

## V8 — dinâmicas brasileiras (2026-12-30)

- **Camelô na rua:** 6 barracas em calçadas movimentadas com balões vendendo ("Água gelada, 2 reais!"). Passar devagar perto = +15 Direção Defensiva; bater na barraca = -60 e mercadoria no chão.
- **Cachorro latindo:** 8 cachorros (Parque/Residencial/ruas) latem (procedural) e correm paralelo ao carro por alguns segundos, nunca na frente do para-choque e nunca atropeláveis (fogem p/ casa). Manter a calma = +20 Amigo dos Animais.
- **Outdoors:** 10 placas de publicidade fictícias engraçadas em pt-BR (sem marcas reais), dupla-face legível, algumas luminosas, longe da sinalização oficial.
- **Avião com faixa:** cruza o céu periodicamente com faixa "DESAFIO: 20s sem multa = +100" — o Desafio Relâmpago vale p/ o jogador (multa durante o desafio cancela).
- **Perseguição policial:** infrações acumuladas/graves sobem o nível de procurado (1–3 estrelas, com tolerância p/ infrações leves isoladas). Viatura com giroflex/sirene persegue pelas ruas; **encostar e cooperar** (parado perto dela por 3 s) paga multa reduzida; fugir custa mais se for alcançado; ficar sem novas infrações despista e o nível cai. Bots também são perseguidos e multados (visível no feed).
- **Personagens melhorados:** proporções novas (ombros/quadril/pescoço/nariz/sorriso), tons de pele e cabelo variados, gola/faixa/bolso/cinto/tênis, boné p/ alguns — procedural leve, sem quebrar animações/balões.
- **Skins/personalização:** garagem no menu (tecla **V**) ou pelo celular com carro parado — 10 cores de carro, 4 faixas/adesivos, 4 roupas do personagem, **tudo liberado** (sem grind), só cosmético, salvo em PlayerPrefs.
- **Trem:** linha leste-oeste com trilhos/dormentes, passagens de nível com cancela, luzes piscantes, campainha e placas "PARE OLHE ESCUTE". Trem longo (locomotiva + 6 vagões) a cada ~3,5–5 min, com aviso no HUD, nunca nos últimos 30 s da contagem final; esperar parado = +30 Paciência Exemplar; furar a cancela com trem vindo = -80.
- **Extras brasileiros:** lombadas (devagar = +10 Preservação do Veículo; voando = -20) e malabarista no semáforo (pare e aperte E: -5 e buff Bom Karma perdoa a próxima multa leve).
- Ideias das IAs do Wagner: Gemini (direção defensiva no camelô, Amigo dos Animais, Desafio Relâmpago, cooperar × fugir, Paciência Exemplar, lombada/malabarista), Claude (só perde pelo que escolheu e viu chegando, um evento grande por vez, skins sem vantagem mecânica), Codex (estrelas com motivo, aviso antecipado do trem, não premiar furar no último instante).

## V9 — interações 3D flutuantes, velocímetro, celular e guardas (2026-12-30)

- **Painéis 3D flutuantes:** discussão de acidente e puzzle de abastecimento ganharam painel 3D billboard flutuando sobre o carro (moldura luminosa, balanço suave, título + opções), dimensionado pelo texto com quebra automática — sem cortar palavra. HUD essencial (pontos/ranking/minimapa) continua em tela.
- **Velocímetro bonito:** arco segmentado com agulha, trecho acima do limite em vermelho, km/h grande, limite da via e gasolina integrados.
- **Celular do jogador:** tecla **M** ou clique do analógico direito (**RS/R3**) abre o celular com 6 funções navegáveis (setas/WASD + Enter, ou D-pad/A/B): GPS posto/checkpoint, socorro de gasolina, objetivo, placar ao vivo, personalizar (só parado) e fechar. Usar dirigindo é permitido, mas arriscado…
- **Guardas de trânsito:** 6 guardas em cruzamentos estratégicos (uniforme azul, colete refletivo amarelo, boné, apito, ícone "!" pulsante). Mexer no celular dirigindo na frente do guarda = **-70 uso de celular ao volante** (com apito e balão). Parado ou a pé é seguro; longe do guarda não multa. Guarda também apita p/ quem passa voando.
- **Interagíveis visíveis:** ícone "!" pulsante sobre camelô/guarda/malabarista e adesivos na tela apontando quem pode interagir perto (com distância), sem mostrar quem está longe.
- Ideias das IAs: Codex (painel com largura fixa e quebra automática, persistente fica no HUD, celular com poucas funções e multa só interagindo em movimento diante do guarda, velocímetro em arco segmentado), Gemini/Claude (avisos priorizados, um evento grande por vez).

## V5 — fim de corrida sem farm, socorro/galão, balões e visual novo

- **Placar congelado na chegada (anti-farm):** quem cruza a chegada trava os pontos (com bônus de chegada/tempo). Depois pode continuar dirigindo em modo livre, mas nenhum ponto muda — nem ganho nem multa — com aviso "VOCÊ TERMINOU! Placar final: X". Quando o **primeiro** corredor chega, começa uma **contagem final de 90 s** visível no HUD; ao zerar, a corrida encerra para todos e quem não terminou fica com os pontos que tinha, sem bônus, marcado **DNF** na tela final (tempo, pontos, extrato ganhos × multas, terminou/DNF). Bots idem.
- **Bônus do sinal uma vez só:** parar de verdade (≥1 s, <0,5 m/s) antes da linha durante o vermelho da sua aproximação **e** atravessar no verde = +60, uma única vez por ciclo daquele semáforo. Parar-creep-parar não repete; parar e furar não ganha; ciclo novo libera de novo. Mesma máquina de estados para os bots. (A causa do bônus dobrado era a chave usar o índice global do ciclo, e o vermelho atravessava a virada do relógio.)
- **Sem gasolina tem saída:** avisos em 25% e 10% com a distância do posto mais próximo (G/LB = GPS até lá). Se zerar: **(a) galão** — desça (F), vá a pé até a bomba, compre o galão (-30), volte carregando o galão visível na mão e despeje no carro com E (+35% de tanque); **(b) socorro** — tecla **T** ou clique do analógico esquerdo (**LS/L3**): uma picape laranja "SOCORRO" vem pelas ruas até o carro, o motorista desce e entrega combustível (+40%, -150 pts na entrega, com teto de tempo/watchdog igual à ambulância). Bot que ficar sem gasolina chama o socorro também, visível e com custo. O carro sem gasolina liga o pisca-alerta.
- **Balões nos pedestres da faixa:** quem quer atravessar pede passagem ("Posso atravessar?", "Com licença!", acenando), agradece se você parar ("Obrigado!") e reclama se passar sem esperar ("Ei! Quase me atropelou!"). Some ao terminar de atravessar; só aparece perto (culling).
- **Visual (procedural, sem assets):** luz ambiente Trilight + sol quente, céu em gradiente, fog alinhado ao culling, sombras mais nítidas; asfalto com ruído/remendos, calçada de lajotas com meio-fio elevado, fachadas com janelas de reflexo/apagadas/acesas e recuo no topo das torres, árvores com copas em verdes variados; carros com chassi baixo, capô inclinado, cabine recuada, vidro escuro brilhante, lataria com brilho, variantes hatch/sedan/van, rodas salientes com aro, placa, maçanetas, motorista-silhueta em carro próximo, **luz de freio e setas reativas** (seta pisca p/ o lado da curva, pisca-alerta em acidente/sem gasolina/socorro), blob shadow e FOV punch em alta velocidade. HUD com escala global (nada cortado/sobreposto em janela menor) e painel do GPS refeito (o "CHECKPOINT 1/8" não fica mais sob a seta). Ideias visuais cruzadas das IAs do Wagner (Gemini, Claude e Codex) — ver histórico do projeto.

## V6 — salto visual: modelos Blender, texturas PBR, pós-processamento e mais tráfego

- **Mais tráfego:** de 24 para **68 carros NPC** (quase o triplo), concentrados no Centro e na Av. Comercial e espalhados pelo resto da cidade, com **6 tipos** (hatch, sedan, táxi amarelo, van, ônibus e caminhão baú) em 10 cores. Congestionamento do minimapa continua derivado da contagem real de NPCs e o GPS penaliza ruas cheias. Carro longe (>205 m) esconde o visual e não atualiza luzes/rodas; nenhuma luz real por carro.
- **Modelos 3D do Blender:** 16 assets modelados por script Python headless no Blender 4.5.3 (`Tools/blender/make_assets.py`, pipeline model→preview→integrate→screenshot em `Tools/blender/README.md`), exportados em FBX para `Assets/Resources/Models/`: 6 carros (hatch 8.540 tris, sedan 8.500, táxi 8.852, van 8.255, ônibus 8.370, caminhão 8.136 — silhueta curva com capô/para-brisa inclinados, bevel, rodas separadas `Wheel_FL/FR/RL/RR` com pivô no centro, vidros/faróis/lanternas/setas separados e reativos, interior e motorista) e 10 props (árvore, poste de luz curvo, banco, lixeira, hidrante, ponto de ônibus, cone, bomba de gasolina, arco de checkpoint com vão livre 11×6 m e prédio modular com platibanda/marquise/caixa d'água/AC usado nas torres do Centro). Se um FBX faltar, o jogo cai para o visual procedural — não quebra. Tudo nosso, sem assets externos nem licença de terceiros.
- **Texturas PBR geradas por código:** 13 superfícies 1024² (asfalto com remendos/óleo/rachaduras, calçada de lajotas, meio-fio, fachadas por distrito — Centro/Comercial/Residencial/Industrial/Universitário —, grama, concreto, telha, faixa de pedestre e normal de água), cada uma com albedo + normal map + metallic/smoothness (`Tools/textures/make_textures.py`, determinístico). Marcações viárias novas (faixa central tracejada e bordas), lataria com smoothness 0,82/metallic 0,35, vidro escuro reflexivo e **6 reflection probes baked por distrito** para lataria/vidro refletirem a cidade.
- **Luz e pós-processamento:** espaço de cor **Linear**, pacote gratuito **Post Processing v2** (UPM) com color grading HDR + tonemapper **ACES**, bloom discreto (0,55, limiar 1,05), vinheta leve, AO (MSVO médio) e SMAA; motion blur desligado. Se o pacote falhar, o jogo roda sem pós.
- **Efeitos fluidos:** suspensão visual amortecida (rolagem nas curvas, mergulho na freada, balanço na aceleração), rodas que viram e giram, câmera com look-ahead e FOV dinâmico, fumaça de escapamento, marcas de pneu temporárias em derrapagem, árvores balançando, água do lago animada, balões de fala com pop-in suave.
- **Textos sem corte:** auditoria do HUD/menus/calibração/tela final — painéis dimensionados pelo texto real (`CalcSize`/`CalcHeight`/wordWrap), fonte que encolhe até caber, sombra para legibilidade, acentos nos textos principais; balões 3D dimensionam largura/altura pelo texto medido. Teste automatizado de layout nas resoluções 1920×1080, 1366×768 e 1024×640 com as strings mais longas do jogo.
- **Créditos das IAs do Wagner:** **Codex** (ordem materiais/luz→textos→props→probes/pós leve→efeitos→tráfego gradual, probes baked por distrito, tráfego 60–80 medindo, painel que cresce), **Claude** (Linear + Pós v2 ACES, bevel + Weighted Normal, smoothness calibrado, AO MSVO, pitch/roll em filho visual, NPC por distância, textos com escala/CalcHeight) e **Gemini** (silhueta/bevel primeiro, módulos de fachada, vidro opaco reflexivo, FOV dinâmico, marcas só derrapando, culling de NPC >200 m). Divergências de valores resolvidas por screenshot/performance. **ArtCraft** foi verificado: apps gratuitos em alpha sem uso headless claro e geração 3D por IA exige conta/créditos pagos — não usado; Blender + texturas por código fizeram o trabalho, sem gastar nada.
- **Multiplayer real continua fora** — single-player contra 3 bots + tráfego NPC.

## V6.1 — correções do playtest real (2026-12-29)

- **HUD sem sobreposição:** contador FPS saiu de cima do painel PONTOS e foi para cima do minimapa, com fundo próprio; painel do GPS refeito com seta menor à esquerda e texto em faixa própria (a causa era `RotateAroundPivot` ignorar a escala global da UI e deslocar a seta sobre o texto — corrigido também na bússola/minimapa).
- **Letreiros legíveis dos dois lados:** posto, lojas, distritos, placas, checkpoint/chegada, ambulância e socorro ganharam face frente/verso corretas (`U.TextDouble`); nada de texto espelhado de costas.
- **Bots disputáveis:** perfis humanos por piloto (aceleração/freada/curva/limite da via/erro de rota), freada antecipada no vermelho, eventos sintéticos bem mais raros, bot também paga acidente, parar no vermelho +60 → **+30** e chegada +500 → **+250 + bônus de tempo até +150**. Meta provada em simulação: bots ~10–12 min e ~1.800–2.300 pts; humano cuidadoso consegue vencer, descuidado fica atrás.
- **Print sem engasgo:** captura leve em JPEG qualidade 75, largura máxima 1280 px, `AsyncGPUReadback` e escrita em thread separada (antes PNG tela cheia síncrono derrubava o FPS mínimo para ~10 no segundo do print). HUD continua legível; fallback PNG se o readback não estiver disponível.

## V7 — ponto de ônibus na calçada, câmera de rotação e assets CC0 (2026-12-30)

- **Ponto de ônibus fora da pista:** a causa era aritmética — os pontos andavam de -266 em passos de 152, caindo exatamente nas coordenadas das ruas transversais, ou seja, no meio dos cruzamentos. Agora ficam no meio da quadra, sobre a calçada. Todos os props de calçada (ponto de ônibus, lixeira, hidrante, poste, placa, banco) são registrados e um teste automatizado garante **nenhum sobre a pista**.
- **Câmera de rotação (olhar ao redor):** segure o **botão direito do mouse** e mova, ou use o **analógico direito** do controle, para girar a câmera ao redor do carro (e do personagem a pé). Ao soltar, ela volta suavemente para trás. Pitch limitado (não atravessa o chão), colisão da câmera com prédios ao orbitar, sem conflito com look-ahead/FOV dinâmico; em diálogo/abastecimento/menu a câmera livre desliga. A reserva de pedal no analógico direito foi removida (ele é da câmera agora; gatilhos/calibração continuam valendo).
- **Assets CC0 gratuitos** (licença CC0 1.0, fontes oficiais, script regenerável `Tools/textures/import_cc0.py`): céu **HDRI Poly Haven "Kloofendal 48d Partly Cloudy (Pure Sky)" 2K** (skybox + reflexo; nuvens de esfera removidas quando o HDRI está presente; sem o arquivo cai no gradiente procedural) e texturas **ambientCG 1K** — Asphalt012 (asfalto), PavingStones092 (calçada, AO embutido) e Concrete034 (concreto/pátio) — convertidas para albedo/normal/metallic-smoothness do jogo. Sombra de contato (blob) sob props de rua. Luz/fog/pós recalibrados com valores cruzados das IAs do Wagner (Gemini, Claude e Codex consultados com prints/descrição): sol quente 1,3, sombras 120 m, anisotropic forçado, ACES exposição 0,12, bloom 0,3, AO 0,5. O semáforo flutuante grande foi mantido (pedido do Wagner na V4, legibilidade), apesar de duas IAs sugerirem poste em escala real.
- Binários dos assets (HDRI/texturas) podem não viajar no snapshot do GitHub: clone limpo roda `python3 Tools/textures/import_cc0.py` (baixa das fontes oficiais) ou usa o fallback procedural.

## Prints e telemetria do playtest (monitoramento)

Para o Mestre acompanhar o playtest remotamente (via SSH) sem o Wagner precisar mandar screenshot: o jogo salva **prints automáticos da tela inteira (com HUD, JPEG leve de até 1280 px) a cada 20 s durante a corrida** (mais um na largada) e um **log de telemetria** na pasta de **Imagens do usuário** (`Pictures\CorridaTransito`; no PC do Wagner, cuja pasta Imagens é redirecionada para o OneDrive: `C:\Users\wagne\OneDrive\Imagens\CorridaTransito\`):

- Prints: `corrida_AAAAMMDD_HHMMSS_NNN.jpg` (ex.: `corrida_20261229_113000_001.jpg`; prints PNG antigos continuam contando); mantém no máximo ~200, apagando os mais antigos (só os do jogo, pelo padrão de nome).
- `telemetria.log`: uma linha JSON a cada 5 s durante a corrida (hora, tempo de corrida, FPS médio/mínimo do intervalo, posição, km/h, pontos, checkpoint, gasolina %, estado, a pé ou dirigindo, NPCs próximos) e linhas de evento com hora (largada, checkpoint, multa/bônus, abastecimento, acidente, contagem final, fim de corrida — tudo que aparece no feed do HUD). Cada escrita é fechada na hora (flush), então dá para ler em tempo real.
- Teclas: **F9** print manual agora · **F10** liga/desliga o print automático (começa ligado) · **F11** liga/desliga o contador **FPS** pequeno acima do minimapa (começa ligado). Aviso discreto "Print salvo" no canto inferior esquerdo.

## Como abrir / jogar

- **Build Windows:** rode `CorridaTransito.exe` (pasta `Builds/Windows` ou o zip entregue).
- **No Unity:** abra a pasta do projeto no **Unity 2022.3.20f1**, abra `Assets/Scenes/Main.unity` e aperte Play. A cena tem só um objeto bootstrap; cidade, carros, HUD e regras são montados por código.

## Controles

| Tecla | Ação |
|---|---|
| W / ↑ | Acelerar |
| S / ↓ | Frear / ré |
| A D / ← → | Virar |
| Espaço | Freio de mão |
| H | Buzina (pedestres fogem!) |
| C | Trocar câmera (atrás / perto / de cima) |
| Botão direito do mouse (segurar) + mover | Girar a câmera ao redor do carro/personagem (soltar = volta) |
| Analógico direito | Girar a câmera ao redor do carro/personagem (soltar = volta) |
| F | Descer / subir do carro |
| E | Interagir (bomba de gasolina) |
| G | Alternar GPS: rota da corrida ⇄ posto mais próximo |
| T | Chamar SOCORRO de combustível (tanque crítico: +40%, -150 pts) |
| F9 | Print manual (salva em `Pictures\CorridaTransito`) |
| F10 | Liga/desliga print automático a cada 20 s (começa ligado) |
| F11 | Liga/desliga contador de FPS no HUD (começa ligado) |
| WASD (a pé) | Andar (Shift corre) |
| J / clique (a pé) | Soco |
| 1 / 2 / 3 | Escolhas no evento de acidente |
| Esc / P | Pausa |

### Controle (gamepad Xbox / PlayStation)

O layout é detectado pelo nome do controle (o menu mostra **"Controle detectado: \<nome\>"**). A posição física dos botões pode variar por modelo/driver.

| Controle | Ação |
|---|---|
| Analógico esquerdo | Virar o carro / andar a pé (com deadzone e curva de sensibilidade) |
| RT / R2 | Acelerar (analógico) |
| LT / L2 | Frear / ré (analógico) |
| X / Quadrado | Freio de mão (dirigindo) / soco (a pé) |
| A / X | Interagir (bomba), confirmar, parar o marcador do abastecimento |
| B / Círculo | Descer / subir do carro, voltar |
| Y / Triângulo | Trocar câmera |
| LB / L1 | GPS ⇄ posto mais próximo (a pé: correr) |
| RB / R1 | Buzina |
| Start / Options | Pausa / começar corrida |
| A/X · X/Quadrado · Y/Triângulo | Acidente: pedir desculpas · culpar o outro · chamar a polícia |
| Analógico direito ↑/↓ | Reserva: acelera / freia |

**Controle genérico / pedal invertido?** No menu, **CALIBRAR CONTROLE (K)**: o jogo pede para segurar acelerar, frear/ré, confirmar, cancelar/descer e empurrar a direção p/ esquerda, detecta qual botão/eixo você usou, salva em PlayerPrefs e passa a usar esse mapeamento (com botão **Voltar ao padrão** na mesma tela). O nome do controle detectado aparece no menu e na tela de calibração. Padrão sem calibração: Xbox/genérico usa o 3º eixo combinado (RT positivo acelera, LT negativo freia); PlayStation usa 4º eixo = L2 e 5º eixo = R2. No puzzle de abastecimento, **A/X confirma** o marcador e **B/Círculo ou Esc cancela** sem travar.

## O circuito

Cidade em grade **10×10 cruzamentos** (ruas a cada 76 m, ~684 m de lado) dividida em **6 distritos** (nomes no minimapa e aviso no feed ao entrar). A largada é na avenida oeste e o circuito passeia pelos distritos (CP1 Universitário → CP2 Centro → CP3 Parque → CP4 Av. Comercial → CP5 Industrial → CP6 Comercial → CP7 Centro → CP8 Residencial → chegada no sudeste). O GPS usa **bônus de novidade**: rua já usada custa mais no cálculo, então a rota sugerida (e o recálculo quando você desvia) prefere ruas ainda não percorridas — repetição medida de ~3% da rota — e também prefere fugir do congestionamento. Os arcos de checkpoint são **pequenos, com postes finos nas calçadas e nenhum colisor** — atravessar nunca bate em nada; o feixe de luz fino indica verde = próximo, azul = futuro, cinza = já passou. A chegada só vale depois dos 8 checkpoints. O HUD mostra checkpoint atual, distância do GPS, ranking, o estado do **próximo semáforo da sua aproximação**, **bússola com o rumo** (N/NE/L/SE/S/SO/O/NO + graus) e **minimapa com a rota do GPS desenhada** (azul, ou laranja p/ posto), seta do jogador girando conforme o rumo, checkpoints numerados, postos, bots, chegada e **rosa dos ventos** (N sempre p/ cima, distritos NO/NE/SO/SE nos cantos).

**Obstáculos estratégicos:** cada trecho do circuito tem um evento posicionado **sobre a aresta central da rota** daquele trecho (com sorteio entre as arestas centrais a cada corrida): bloqueantes (rua interditada, manifestação, bueiro explodindo, acidente de NPCs) que forçam desvio — GPS e bots recalculam — e **chicanes de obra** (cones alternando o lado bloqueado, vão de ~6 m) que obrigam a reduzir e slalomar no meio da reta. Nenhum evento nasce sobre checkpoint/posto/largada nem fecha o único caminho (o desvio é conferido na geração). Em cada bloqueio há uma **multidão de ~11 pedestres** nas calçadas ao redor e nas esquinas do desvio (manifestação com cartazes): eles fogem de carro rápido, reclamam gesticulando se você passar colado e atropelar um deles chama a ambulância — somado à **multa por dirigir na calçada** acima de velocidade baixa, o atalho pela calçada deixou de ser grátis.

**Trânsito intenso:** o Centro e a Av. Comercial têm muito mais carros NPC, andando devagar e formando filas nos semáforos (com anti-travamento para nunca dar deadlock permanente). No minimapa essas zonas aparecem como **manchas laranja/vermelhas** cuja intensidade acompanha a densidade real dos NPCs, com legenda; o feed avisa ao entrar e o GPS prefere rotas fora do congestionamento.

## Regras e pontuação (começa com 1000 pontos) — V4: recompensa maior

| Ação | Pontos |
|---|---|
| Passar em checkpoint | +100 |
| Parar no sinal vermelho (antes da linha) | +30 |
| Dar passagem ao pedestre na faixa | +100 |
| Abastecer no posto | +50 |
| Direção exemplar (600 m sem infração) | +75 |
| Chegar ao fim | +250 + bônus de tempo (até +150) |
| Pedir desculpas no acidente | +75 |
| Excesso de velocidade (acima do limite + 20% por ~1s) | −35 |
| Furar o sinal vermelho **da sua aproximação** | −50 |
| Dirigir na calçada acima de velocidade baixa | −30 |
| Não dar passagem ao pedestre | −40 |
| Acidente com outro carro | −50 (+ quick event de discussão com balões) |
| Culpar o outro motorista | −40 |
| Chamar a polícia | −20 |
| Estacionar em lugar proibido (>3s) | −30 |
| Bater em pedestre a pé | −30 |
| Atropelar pedestre | −300 (+ ambulância, você espera o atendimento) |
| Queimar a largada | −50 |

Os bots pontuam pela **mesma tabela**. A tela final mostra o **extrato** de cada um (ganhos × multas) para entender o número.

- **Semáforos flutuantes:** um ícone gigante (~4 m, tamanho de um carro) flutuando sobre a faixa de cada aproximação, virado para quem se aproxima, **sem colisão**, balançando e pulsando de leve como ícone de mapa — dá para ver de longe. Só os próximos do jogador renderizam (culling). A multa só acontece ao **cruzar a linha de parada entrando** no cruzamento com o seu sinal vermelho — virar dentro do cruzamento, sair dele, dar ré ou o sinal fechar com você já dentro **não** multa.
- **Limites:** avenidas z=-190/-38/114 e x=-342/38 são 60 km/h, demais ruas 50 km/h. A multa só vem acima do limite + 20% sustentado.
- **Gasolina (todos os corredores):** jogador e bots consomem na mesma regra (tanque cheio ≈ 2.941 m, ~55% da rota com desvios). Há **7 postos** espalhados pelos distritos (laranja no minimapa). Você: estacione na vaga amarela, desça (F), vá até a bomba, aperte E e pare o marcador na zona verde. Os bots fazem o mesmo de verdade: desviam para o posto, estacionam, o motorista desce, anda até a bomba, abastece, volta ao carro e retoma o circuito (o feed avisa). Carros de tráfego NPC não são corredores e não abastecem.
- **Acidente:** os dois motoristas descem, ficam frente a frente gesticulando com **balões de discussão** sobre as cabeças enquanto você escolhe (1/2/3, cronometrado); o desfecho muda os balões e depois cada um volta para o seu carro.
- **Atropelamento/ambulância:** a ambulância nasce **numa rua de verdade**, vem **pela rota das ruas** com sirene e luzes piscando, para ao lado, o **socorrista desce, recolhe o pedestre** e ela vai embora pelas ruas. Watchdogs em todas as fases (teto total ~28 s): o jogador **nunca** fica travado esperando.
- **Eventos/obstáculos:** 9 por partida, um por trecho do circuito, sobre a rota ótima (ver "O circuito").
- **Bots:** seguem o mesmo circuito com rotas variadas entre checkpoints, param no vermelho da aproximação deles (às vezes furam e perdem pontos), abastecem de verdade e ganham/perdem pontos pelo comportamento.

## Testes automatizados

O build aceita `-corridaTest fuel|ambulance|racecareful|racecareful2|racecareless` (com `-corridaSeed N` p/ eventos reproduzíveis) (headless, grava `Builds/test-<modo>.log` com PASS/FAIL): regra do semáforo nas 4 aproximações, lógica de controle/calibração com valores simulados, checkpoints sem colisor, obstáculos na rota e postos alcançáveis, **distritos (6 ambientes), semáforos flutuantes (400 ícones, zero colisor), repetição de rota <10%, congestionamento (NPCs nas zonas), multidão nos bloqueios, regra da calçada, tabela/extrato de pontuação**, ciclo completo de abastecimento do jogador e dos 3 bots, atropelamento com ambulância e a corrida inteira em autodrive (tempo, checkpoints, abastecimentos e **placares finais positivos**).

## Estrutura do código

- `Assets/Scripts/CorridaBootstrap.cs` — ponto de entrada da cena
- `Assets/Scripts/City.cs` — cidade procedural 10×10 com 6 distritos, checkpoints, grafo de ruas (Dijkstra com novidade/congestionamento), semáforos flutuantes/linha de parada, postos, eventos, zonas de trânsito intenso
- `Assets/Scripts/Cars.cs` — carro do jogador, bots (com abastecimento completo), tráfego, ambulância
- `Assets/Scripts/Peds.cs` — personagens, balões de fala, pedestres da calçada/faixa e multidão dos bloqueios
- `Assets/Scripts/Pad.cs` — controle Xbox/PlayStation (detecção de layout, deadzone/curva, gatilhos, botões contextuais)
- `Assets/Scripts/Capture.cs` — prints automáticos/manuais + telemetria do playtest em `Pictures\CorridaTransito` (F9/F10/F11, FPS no HUD, limpeza ~200 prints)
- `Assets/Scripts/Game.cs` — regras, pontuação, HUD/minimapa/GPS, diálogo de acidente, testes, áudio procedural
- `Assets/Editor/CorridaEditor.cs` — screenshots e build em batchmode

Som 100% procedural (motor, buzina, multas, sirene) — nenhum arquivo de áudio.

## O que ainda não tem

- Multiplayer real (rede) — bots ocupam o lugar dos outros jogadores
- Empurrar o carro sem gasolina (planeje a parada no posto — tecla G!)
- Salvamento de recorde / campeonato entre corridas

## V10 — limpeza e reação (playtest 2026-12-30)

- **Atropelar guarda tem reação:** ele cai, apita, -150 (infração gravíssima) e o procurado sobe p/ 2 estrelas na hora com viatura a caminho. Camelô/malabarista atingidos também caem (-100) e levantam; quase-atropelamento assusta guarda/camelô com balão (reação estilo GTA). Ninguém morre graficamente.
- **Linha do trem livre:** a linha saiu de z=-100 (cortava paredes/cercas) p/ z=-104, na faixa entre a borda da calçada e a frente dos prédios, e um corredor de ±3,4 m é limpo na geração (teste garante 0 objetos no caminho; letreiros acima do trem ficam).
- **Minimapa novo (GTA/Forza):** gira com o jogador (heading-up), jogador no centro, zoom local de 270 m, rota grossa, só o próximo checkpoint numerado, polícia piscando vermelho/azul quando procurado, posto só com gasolina baixa ou GPS p/ posto, bots discretos, "N" na borda. Sem nomes de distrito/legenda/título.
- **Menos poluição visual:** diálogo/abastecimento sem caixa duplicada (opções no painel 3D + barra fina), feed máx. 4 itens, flash só em multa grave, banner de evento embaixo e menor, chip do semáforo só quando amarelo/vermelho ou perto, sem painel de bússola, adesivo de interação só 1 acionável por vez, ícones "!" só a <40 m. Semáforo flutuante grande mantido (pedido do Wagner).
- **Largada travada:** carro parado até o verde (antes dava p/ sair a 74 km/h no countdown); limite da cidade devolve quem sai do mapa.
- **Print sem corte:** captura na resolução real da tela e reduz depois (antes o JPG cortava pontos/ranking/velocímetro).
- Referências pesquisadas: GTA V (radar heading-up, polícia no minimapa, estrelas, reação de NPC), Forza Horizon (rota grossa no minimapa, HUD mínimo), NFS Heat (heat/polícia no minimapa). Adaptado sem copiar assets/marcas.
