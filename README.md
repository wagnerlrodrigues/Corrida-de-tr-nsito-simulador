# Corrida de Trânsito Simulador

Jogo de corrida em que **não vence quem chega primeiro — vence quem chega com mais pontos respeitando as leis de trânsito**. Você corre contra 3 bots (Marina, Carlos e Beatriz) num circuito pela cidade 3D cartoon gerada 100% por código (sem assets externos), do sinal de largada, passando por **7 checkpoints**, até o arco de chegada. Você pode escolher qualquer caminho entre os checkpoints — o GPS recalcula a rota.

> **V2:** circuito longo (rota sugerida de **~4.072 m** — mesmo flat-out, a 74 km/h, leva **mais de 3 minutos**; obedecendo às leis, ~5–6 minutos), abastecimento de verdade para **todos** os corredores, discussão de acidente com **balões de fala** e semáforos corrigidos (4 postes por cruzamento; multa só ao cruzar a linha de parada da **sua** aproximação no vermelho). **Multiplayer real ainda não existe** — é o próximo passo planejado.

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
| Gamepad | Analógico esquerdo vira; eixo vertical acelera/freia (básico) |

## O circuito

Cidade em grade **7×7 cruzamentos** (ruas a cada 76 m, ~456 m de lado). A largada é na avenida oeste; o circuito sobe até o noroeste (**CP1**), serpenteia pelas ruas horizontais (**CP2–CP7**, arcos com feixe de luz: verde = próximo, azul = futuro, cinza = já passou) e termina no sudeste. A chegada só vale depois dos 7 checkpoints. O HUD mostra checkpoint atual, distância total restante do GPS, ranking com o CP de cada um e o estado do **próximo semáforo da sua aproximação**.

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
- **Limites:** ruas horizontais do circuito e avenida central 60 km/h, demais ruas 40 km/h. A multa só vem acima do limite + 20% sustentado.
- **Gasolina (todos os corredores):** jogador e bots consomem na mesma regra (tanque cheio ≈ 2.273 m, ~56% da rota). Há **5 postos** ao longo do circuito (laranja no minimapa). Você: estacione na vaga amarela, desça (F), vá até a bomba, aperte E e pare o marcador na zona verde. Os bots fazem o mesmo de verdade: desviam para o posto, estacionam, o motorista desce, anda até a bomba, abastece, volta ao carro e retoma o circuito (o feed avisa). Carros de tráfego NPC não são corredores e não abastecem.
- **Acidente:** os dois motoristas descem, ficam frente a frente gesticulando com **balões de discussão** sobre as cabeças enquanto você escolhe (1/2/3, cronometrado); o desfecho muda os balões e depois cada um volta para o seu carro.
- **Eventos aleatórios:** 3 por partida entre rua interditada, manifestação, bueiro explodindo e acidente de NPCs — bloqueiam uma rua e o GPS recalcula o desvio.
- **Bots:** seguem o mesmo circuito com rotas variadas entre checkpoints, param no vermelho da aproximação deles (às vezes furam e perdem pontos), abastecem de verdade e ganham/perdem pontos pelo comportamento.

## Testes automatizados

O build aceita `-corridaTest fuel` e `-corridaTest race` (headless, grava `Builds/test-<modo>.log` com PASS/FAIL): regra do semáforo nas 4 aproximações (verde sem multa, vermelho com multa, virar à esquerda com transversal vermelha sem multa, entrar no verde e sair no vermelho sem multa), ciclo completo de abastecimento do jogador e dos 3 bots, e a corrida inteira em autodrive (tempo, checkpoints, abastecimentos).

## Estrutura do código

- `Assets/Scripts/CorridaBootstrap.cs` — ponto de entrada da cena
- `Assets/Scripts/City.cs` — cidade procedural 7×7, checkpoints, grafo de ruas (Dijkstra p/ GPS e bots), semáforos/linha de parada, postos, eventos
- `Assets/Scripts/Cars.cs` — carro do jogador, bots (com abastecimento completo), tráfego, ambulância
- `Assets/Scripts/Peds.cs` — personagens, balões de fala, pedestres da calçada e da faixa
- `Assets/Scripts/Game.cs` — regras, pontuação, HUD/minimapa/GPS, diálogo de acidente, testes, áudio procedural
- `Assets/Editor/CorridaEditor.cs` — screenshots e build em batchmode

Som 100% procedural (motor, buzina, multas, sirene) — nenhum arquivo de áudio.

## O que ainda não tem

- Multiplayer real (rede) — bots ocupam o lugar dos outros jogadores
- Empurrar o carro sem gasolina (planeje a parada no posto — tecla G!)
- Salvamento de recorde / campeonato entre corridas
