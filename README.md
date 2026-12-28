# Corrida de Trânsito Simulador

Jogo de corrida em que **não vence quem chega primeiro — vence quem chega com mais pontos respeitando as leis de trânsito**. Você corre contra 3 bots (Marina, Carlos e Beatriz) numa cidade 3D cartoon gerada 100% por código (sem assets externos), do sinal de largada até o arco de chegada, podendo escolher qualquer caminho — o GPS recalcula a rota.

> **V1 (vertical slice jogável):** single-player contra bots com todas as mecânicas do documento de design. **Multiplayer real ainda não existe** — é o próximo passo planejado, não finja que já tem.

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
| WASD (a pé) | Andar (Shift corre) |
| J / clique (a pé) | Soco |
| 1 / 2 / 3 | Escolhas no evento de acidente |
| Esc / P | Pausa |
| Gamepad | Analógico esquerdo vira; gatilhos/eixo vertical acelera/freia (básico) |

## Regras e pontuação (começa com 1000 pontos)

| Ação | Pontos |
|---|---|
| Parar no sinal vermelho | +30 |
| Dar passagem ao pedestre na faixa | +50 |
| Chegar ao fim | +200 + bônus de tempo (até +120) |
| Pedir desculpas no acidente | +25 |
| Excesso de velocidade (acima do limite + 20% por ~1s) | −60 |
| Furar o sinal vermelho | −80 |
| Não dar passagem ao pedestre | −60 |
| Acidente com outro carro | −70 (+ quick event de discussão) |
| Culpar o outro motorista | −60 |
| Chamar a polícia | −30 |
| Estacionar em lugar proibido (>3s) | −50 |
| Bater em pedestre a pé | −40 |
| Atropelar pedestre | −200 (+ ambulância, você espera o atendimento) |
| Queimar a largada | −100 |

- **Limites:** avenidas centrais 60 km/h, demais ruas 40 km/h (placa no HUD e nas ruas). A multa só vem acima do limite + 20% sustentado.
- **Gasolina:** o tanque dura ~55% da rota sugerida pelo GPS. Há 3 postos (laranja no minimapa): estacione na vaga amarela, desça (F), vá até a bomba, aperte E e pare o marcador na zona verde para encher o tanque.
- **Eventos aleatórios:** 2 por partida entre rua interditada, manifestação, bueiro explodindo e acidente de NPCs — bloqueiam uma rua e o GPS recalcula o desvio.
- **Bots:** seguem rotas próprias (às vezes diferentes da sua), param para abastecer uma vez e ganham/perdem pontos pelo comportamento — o ranking ao vivo mostra tudo.
- **Cidade:** grade 5×5 de cruzamentos com semáforos funcionais, faixas de pedestre, calçadas com pedestres, tráfego NPC, parque elevado com rampa dirigível e vários caminhos até a chegada.

## Estrutura do código

- `Assets/Scripts/CorridaBootstrap.cs` — ponto de entrada da cena
- `Assets/Scripts/City.cs` — cidade procedural, grafo de ruas (Dijkstra p/ GPS e bots), semáforos, postos, eventos
- `Assets/Scripts/Cars.cs` — carro do jogador, bots, tráfego, ambulância
- `Assets/Scripts/Peds.cs` — personagens, pedestres da calçada e da faixa
- `Assets/Scripts/Game.cs` — regras, pontuação, HUD/minimapa/GPS, diálogos, áudio procedural
- `Assets/Editor/CorridaEditor.cs` — screenshot e build em batchmode

Som 100% procedural (motor, buzina, multas, sirene) — nenhum arquivo de áudio.

## O que a V1 não tem

- Multiplayer real (rede) — bots ocupam o lugar dos outros jogadores
- Empurrar o carro sem gasolina (planeje a parada no posto!)
- Salvamento de recorde / campeonato entre corridas
