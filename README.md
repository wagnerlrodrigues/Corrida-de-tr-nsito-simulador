# Corrida de Trânsito Simulador

Jogo de corrida em que **não vence quem chega primeiro — vence quem chega com mais pontos respeitando as leis de trânsito**. Você corre contra 3 bots (Marina, Carlos e Beatriz) num circuito pela cidade 3D cartoon gerada 100% por código (sem assets externos), do sinal de largada, passando por **8 checkpoints**, até o arco de chegada. Você pode escolher qualquer caminho entre os checkpoints — o GPS recalcula a rota.

> **V3:** cidade maior (**8×8 cruzamentos**, ruas a cada 84 m), circuito desencontrado de **8 checkpoints pequenos e atravessáveis** (postes finos nas calçadas, **zero colisor**), **obstáculos estratégicos sobre a rota ótima de cada trecho** — rua interditada, manifestação, bueiro explodindo, acidente de NPCs e **obra com chicane de cones** que obriga a reduzir e slalomar no meio das retas —, **ambulância que vem pelas ruas** (spawn na rua, rota pelo grafo, socorrista desce e recolhe o pedestre, watchdogs em todas as fases: nunca trava o jogador) e **suporte completo a controle Xbox/PlayStation/genérico com tela de calibração**, minimapa com rota do GPS desenhada + bússola geográfica. Rota com desvios de ~4,8–5,3 km (mínimo teórico flat-out ~4 min). **Multiplayer real ainda não existe** — é o próximo passo planejado.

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
| F | Descer / subir do carro |
| E | Interagir (bomba de gasolina) |
| G | Alternar GPS: rota da corrida ⇄ posto mais próximo |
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

Cidade em grade **8×8 cruzamentos** (ruas a cada 84 m, ~588 m de lado). A largada é na avenida oeste e o circuito é **desencontrado** (CP1 noroeste → CP2 leste-norte → CP3 volta p/ oeste → CP4 → CP5 → CP6 → CP7 → CP8 sul → chegada no sudeste), forçando curvas o tempo todo em vez de retas longas. Os arcos de checkpoint são **pequenos, com postes finos nas calçadas e nenhum colisor** — atravessar nunca bate em nada; o feixe de luz fino indica verde = próximo, azul = futuro, cinza = já passou. A chegada só vale depois dos 8 checkpoints. O HUD mostra checkpoint atual, distância do GPS, ranking, o estado do **próximo semáforo da sua aproximação**, **bússola com o rumo** (N/NE/L/SE/S/SO/O/NO + graus) e **minimapa com a rota do GPS desenhada** (azul, ou laranja p/ posto), seta do jogador girando conforme o rumo, checkpoints numerados, postos, bots, chegada e **rosa dos ventos** (N sempre p/ cima, distritos NO/NE/SO/SE nos cantos).

**Obstáculos estratégicos:** cada trecho do circuito tem um evento posicionado **sobre a aresta central da rota ótima** daquele trecho (com sorteio entre as arestas centrais a cada corrida): 5 bloqueantes (rua interditada, manifestação, bueiro explodindo, acidente de NPCs) que forçam desvio — GPS e bots recalculam — e 4 **chicanes de obra** (cones alternando o lado bloqueado, vão de ~6 m) que obrigam a reduzir e slalomar no meio da reta. Nenhum evento nasce sobre checkpoint/posto/largada nem fecha o único caminho (o desvio é conferido na geração). Nos testes, os bloqueios somaram **+420 a +924 m** de desvio sobre a rota sem eventos (4.410 m).

## Regras e pontuação (começa com 1000 pontos)

| Ação | Pontos |
|---|---|
| Passar em checkpoint | +25 |
| Parar no sinal vermelho (antes da linha) | +30 |
| Dar passagem ao pedestre na faixa | +50 |
| Chegar ao fim | +200 + bônus de tempo (até +180) |
| Pedir desculpas no acidente | +25 |
| Excesso de velocidade (acima do limite + 20% por ~1s) | −60 |
| Furar o sinal vermelho **da sua aproximação** | −80 |
| Não dar passagem ao pedestre | −60 |
| Acidente com outro carro | −70 (+ quick event de discussão com balões) |
| Culpar o outro motorista | −60 |
| Chamar a polícia | −30 |
| Estacionar em lugar proibido (>3s) | −50 |
| Bater em pedestre a pé | −40 |
| Atropelar pedestre | −200 (+ ambulância, você espera o atendimento) |
| Queimar a largada | −100 |

- **Semáforos:** 4 postes por cruzamento, um para cada aproximação, do lado direito de quem chega e antes da faixa. A multa só acontece ao **cruzar a linha de parada entrando** no cruzamento com o seu sinal vermelho — virar dentro do cruzamento, sair dele, dar ré ou o sinal fechar com você já dentro **não** multa.
- **Limites:** avenidas z=-210/-42/126 e x=-294/42 são 60 km/h, demais ruas 40 km/h. A multa só vem acima do limite + 20% sustentado.
- **Gasolina (todos os corredores):** jogador e bots consomem na mesma regra (tanque cheio ≈ 2.941 m, ~55% da rota com desvios). Há **6 postos** ao longo do circuito (laranja no minimapa). Você: estacione na vaga amarela, desça (F), vá até a bomba, aperte E e pare o marcador na zona verde. Os bots fazem o mesmo de verdade: desviam para o posto, estacionam, o motorista desce, anda até a bomba, abastece, volta ao carro e retoma o circuito (o feed avisa). Carros de tráfego NPC não são corredores e não abastecem.
- **Acidente:** os dois motoristas descem, ficam frente a frente gesticulando com **balões de discussão** sobre as cabeças enquanto você escolhe (1/2/3, cronometrado); o desfecho muda os balões e depois cada um volta para o seu carro.
- **Atropelamento/ambulância:** a ambulância nasce **numa rua de verdade**, vem **pela rota das ruas** com sirene e luzes piscando, para ao lado, o **socorrista desce, recolhe o pedestre** e ela vai embora pelas ruas. Watchdogs em todas as fases (teto total ~28 s): o jogador **nunca** fica travado esperando.
- **Eventos/obstáculos:** 9 por partida, um por trecho do circuito, sobre a rota ótima (ver "O circuito").
- **Bots:** seguem o mesmo circuito com rotas variadas entre checkpoints, param no vermelho da aproximação deles (às vezes furam e perdem pontos), abastecem de verdade e ganham/perdem pontos pelo comportamento.

## Testes automatizados

O build aceita `-corridaTest fuel|race|ambulance` (headless, grava `Builds/test-<modo>.log` com PASS/FAIL): regra do semáforo nas 4 aproximações, lógica de controle com valores simulados (deadzone, curva, gatilhos Xbox/PS, mapas de botão), checkpoints sem colisor, obstáculos na rota e postos alcançáveis, ciclo completo de abastecimento do jogador e dos 3 bots, atropelamento com ambulância (spawn na rua, chegada, recolhimento, jogador liberado dentro do teto) e a corrida inteira em autodrive (tempo, checkpoints, abastecimentos).

## Estrutura do código

- `Assets/Scripts/CorridaBootstrap.cs` — ponto de entrada da cena
- `Assets/Scripts/City.cs` — cidade procedural 8×8, checkpoints, grafo de ruas (Dijkstra p/ GPS e bots), semáforos/linha de parada, postos, eventos
- `Assets/Scripts/Cars.cs` — carro do jogador, bots (com abastecimento completo), tráfego, ambulância
- `Assets/Scripts/Peds.cs` — personagens, balões de fala, pedestres da calçada e da faixa
- `Assets/Scripts/Pad.cs` — controle Xbox/PlayStation (detecção de layout, deadzone/curva, gatilhos, botões contextuais)
- `Assets/Scripts/Game.cs` — regras, pontuação, HUD/minimapa/GPS, diálogo de acidente, testes, áudio procedural
- `Assets/Editor/CorridaEditor.cs` — screenshots e build em batchmode

Som 100% procedural (motor, buzina, multas, sirene) — nenhum arquivo de áudio.

## O que ainda não tem

- Multiplayer real (rede) — bots ocupam o lugar dos outros jogadores
- Empurrar o carro sem gasolina (planeje a parada no posto — tecla G!)
- Salvamento de recorde / campeonato entre corridas
