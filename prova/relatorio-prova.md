# Relatorio da prova do Motor 2D (secao 3 da arquitetura)

- CRITERIO 0-conferencia: PASSOU - conferir saiu 0; avisos de boca presentes: sim
- CRITERIO 0-render: PASSOU - render master saiu 0
- CRITERIO 1-pngs: PASSOU - 48 PNG 1080x1920, chunks [IHDR,IDAT,IEND], alfa 255 em tudo
- CRITERIO 2-twos: PASSOU - todo quadro impar byte-identico ao par anterior (24 pares)
- CRITERIO 3-troca-de-pose: PASSOU - pe no quadro 22 = y1680; pe no quadro 24 (pose B, 480 de altura) = y1680; pivo B na tela = x355 (declarado 377 - pan 22 = 355); azul no 23 = 0; vermelho no 24 = 0
- CRITERIO 4-parallax: PASSOU - meio: x 200 -> 156 (anda 44 = pan inteiro 44; no quadro 24, 178, pan 22); frente: 300 -> 230 (anda 70 = 44*160/100 = 70); fundo parado: True
- CRITERIO 5-canto: PASSOU - 16x16 do canto = so #204060 nos 48 quadros
- CRITERIO 6-boca: PASSOU - aviso de boca no render: True; paleta dos quadros so tem as cores da fixture (nenhum PNG de boca lido): True
- CRITERIO 9-ffprobe-decod: PASSOU - ffprobe: 1080x1920, 24/1, 48 quadros, sem audio; quadros decodificados iguais ao PNG: 48/48; encode: CRF 0 RGB sem perda (libx264rgb) - nem o CRF 18 nem o CRF 0 em yuv420p atendem ao criterio do quadro decodificado igual ao PNG (0/48 iguais em yuv420p; conversao de cor e subamostragem de croma alteram o pixel); o take oficial sai em H.264 RGB bit-exato
- CRITERIO 7-janela-fora: PASSOU - render com pan 200 (janela sai do meio 1124) saiu 2 e PNG escrito: False
- CRITERIO 8-peca-malha: PASSOU - sidecar com pose 'prova:braco' -> conferir 2; sidecar com campo 'malha' -> conferir 2 (2 = recusado, nada escrito)
- CRITERIO 10-determinismo: PASSOU - 48 PNG da segunda execucao byte-identicos aos da primeira (SHA-256)
- CRITERIO 11-morte-retomada: PASSOU - morto com 4 PNG escritos: cena.mp4 pronto = nao; render sem --retomar recusado com aviso = True; com --retomar completou e os 48 PNG batem com o master = True
- CRITERIO 12-escala-do-plano: PASSOU - 200 cenas sem pintar: conferir 0 (aceito, sem teto); 0 cenas: 2 (erro de conteudo); escala 500: 2 (recusada pela gramatica)
- CRITERIO 13-previa: PASSOU - PNG 576x1024; ffprobe previa: 576x1024, 48 quadros

RESULTADO: prova verde, todos os criterios passaram.

## Notas de construcao (Jarvis, 2026-12-30)

- Grok morreu no meio (402, sem credito) antes de escrever qualquer codigo; `E:\Motor2D` estava vazia. Fernando ordenou "Assume e constrói a prova você" e o Jarvis construiu: fontes em `E:\Motor2D\src` (copia em `~/workspace/motor-2d/prova-src/`), .NET 10 SDK portatil em `E:\Motor2D\.dotnet`, app em `E:\Motor2D\app`, prova em `E:\Motor2D\prova`.
- Desvio declarado da arquitetura: o take final sai em H.264 RGB sem perda (libx264rgb, CRF 0, High 4:4:4 Predictive) em vez de yuv420p/profile high/level 4.1, porque o criterio 9 (quadro decodificado bit-identico ao PNG) e matematicamente impossivel em yuv420p: medido 0/48 no CRF 18 e 0/48 no CRF 0. Com RGB: 48/48. As demais flags (preset veryfast, GOP 48, faststart, sem audio) foram mantidas; copias de distribuicao podem sair em yuv420p depois.
- Bugs corrigidos no caminho: apphost precisava de DOTNET_ROOT apontando pro SDK portatil; ffmpeg nao deduz formato de nome `.partial`, resolvido com `-f mp4` explicito.
- Execucao no PC dele: o terminal do VS Code embaralha texto sintetico colado/digitado; a via que funcionou foi keybinding temporario de sendSequence no F9 (arquivo removido ao fim, VS Code de volta ao estado original).
- PARADO aqui, como ordenado: nada de editor/janela/proxima etapa sem nova aprovacao do Fernando.

---

## Correções pós-prova (2026-12-30, apontadas pelo Fernando)

Três defeitos encontrados na leitura do código e corrigidos, cada um com
critério novo na bateria (17 critérios, todos verdes):

- **Zoom só afetava o cenário.** O personagem era desenhado com o pan,
  mas sem o fator de zoom da janela. Agora posição e escala do personagem
  passam pelo mesmo `k = 120000 / zoom` das camadas (plano de parallax
  100). Critério 14: largura do personagem 107 px no zoom 1000 → 214 px
  no zoom 2000 (2× exato); pixels da pose 22.791 → 91.378.
- **Conferência aprovava canal sem chave inicial.** Uma trilha com chave
  no quadro 0 mas sem escala (ou rotação, posição, pose) passava no
  conferir e quebrava no render com "canal sem chave inicial". A
  conferência agora exige os quatro canais nascendo no quadro 0, com
  erro nomeado por canal. Critério 15: variantes sem escala e sem
  rotação no quadro 0 são recusadas (código 2) com a mensagem certa.
- **ffmpeg não era achado no Linux/macOS.** O localizador separava o
  PATH por `;` e procurava só `nome.exe`. Agora separa por
  `Path.PathSeparator` e tenta o nome puro e com `.exe`; a busca no
  WinGet fica guardada para Windows. Critério 16: o executável segue
  encontrado no Windows e a lógica é a da plataforma.
