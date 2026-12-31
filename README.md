# Motor 2D

> **Checkpoint 31/12/2026 — motor 2.14.0, bateria 85 critérios PROVA_VERDE.** Piloto de 15s aprovado no olho e no Portão 2 em contexto limpo (0 bloqueantes, selo SHA-256). Fábrica: 8 travas sistêmicas, defringe com despill de magenta e ilhas internas, locação persistente, sockets, suporte/sangria, perfil de sombra, alinhamento de ciclo, janela noturna e auditor-visual com bloqueante (grave) separado de aviso (média).

Renderizador de filme 2D determinístico, feito para animar histórias em
**papercraft**: cada personagem é uma pintura inteira, já na pose final,
e o motor move a pintura inteira. Ninguém é recortado, dobrado ou
repintado por IA na hora de animar.

O filme é uma **função pura do número do quadro**: o mesmo roteiro gera
sempre os mesmos quadros, byte a byte. O render roda em CPU, sem modelo
de vídeo e sem IA generativa, com vizinho mais próximo (o pixel da
pintura é copiado, nunca filtrado).

## Como funciona

Um episódio é um arquivo Markdown:

- `## Motor` — fps, tamanho do quadro, total de quadros
- `## Elenco` — quem aparece
- `## Objetos` — props (porta, lamparina…), com a mesma trilha dos
  personagens, mas pivô livre (centro, dobradiça…) e rotação de
  −360° a +360°
- `## Acervo` — as poses (uma pintura por pose, com o pivô gravado num
  arquivo `.poses.json` ao lado de cada personagem ou objeto). A
  ancoragem é sempre pelo pivô do sidecar — o ponto anatômico entre os
  pés —, nunca pelo centro da caixa do PNG: num corte seco entre poses
  assimétricas, os pés ficam cravados no mesmo pixel (critério 24 da
  prova)
- `## Cena N` — camadas (cenário com parallax), câmera (travada, pan ou
  zoom), trilhas com marcos
  (`0q pose jesus:ensinando em 540 1500 escala 90 rotacao 0`) e falas
  com marcas de boca

Recursos de câmera e movimento:

- **zoom com chaves**: `- 0q em 0 0 zoom 1000 corte`,
  `- 48q em 270 480 zoom 2000` — quem interpola linear é a janela
  (1/zoom), não o zoom: o enquadramento anda em velocidade constante,
  sem "nadar" no começo e correr no fim. Chave sem `zoom` herda o zoom
  da cena. Com chave de zoom, qualquer valor entre 500 e 2000 vale.
  O parallax é ancorado no centro da janela, então zoom não faz o
  chão escorregar
- **câmera em ones, poses em twos**: pan e zoom andam todo quadro; o
  desenho segura 2 quadros (o segredo clássico da animação limitada)
- **escala X e Y separadas**: `escala 100 99` ou, num marco depois,
  `escala-x 101` / `escala-y 99` — respiração e squash ancorados no
  pivô dos pés. `escala N` continua uniforme
- **amostragem suave opt-in por cena**: `- amostragem: suave` troca o
  vizinho mais próximo por bilinear com alfa pré-multiplicado (ponto
  fixo, determinístico). O padrão continua vizinho, bit a bit. No
  suave, a conferência pode pedir 1 px de folga onde a janela encosta
  na borda do cenário
- **amostragem por área**: `- amostragem: area` tira a média da pegada
  do pixel de saída na fonte (redução sem serrilhado nem fervilhar em
  micro-movimento de centigraus). No A/B da prova (critério 65, listras
  de 4px em escala 40 girando 0,4° por desenho, 9 desenhos 540×960):
  fervilhar vizinho 6,1 × suave 6,1 × área 1,0; serrilhado 29,4 ×
  25,6 × 5,1; tempo 35 ms × 98 ms × 401 ms. O padrão continua vizinho
  pela compatibilidade bit a bit; cena de maquete com micro-movimento
  declara `area` e paga o custo só nela
- **composição premultiplicada (Sprint M1, opt-in v3/v4)**:
  `- composicao: premultiplicada` na cena faz bilinear/rotação/área
  consumirem cor×alfa de ponta a ponta (sem des-premultiplicar no
  meio), forçando amostragem suave nas trilhas mesmo com vizinho
  declarado; o bokeh da câmera 2.5D também é premultiplicado nas duas
  passadas. Sem declarar, o legado renderiza bit a bit. A sombra de
  contato (procedural/perfil/recorte) ancora na linha inferior real
  dos pixels opacos de apoio; deslocamento lateral e queda de
  densidade só acontecem com `altura > 0`. A `prancha` reprova com
  saída 3 sprite com halo/franja clara na borda alfa (`HALO_CLARO`,
  ≥24px e >0,40% dos opacos) e sombra desconectada da linha de
  contato com `altura == 0` (`SOMBRA_DESCONECTADA`). Critérios
  129–131. Regra de arquitetura: o motor transforma, mascara, ilumina
  e interpola camadas de arte real; não desenha anatomia nem pedaço
  de objeto com primitiva geométrica
- **multiplano com desfoque de lente**: camadas `plano frente` com
  parallax acima de 100 passam na frente dos atores (batente, pote,
  ramo na borda), o palco fica em 100 e o fundo abaixo; qualquer
  camada ou trilha aceita `desfoque N` (raio em px) — box blur
  separável de 3 passadas com alfa pré-multiplicado, cacheado por
  imagem+raio, então camada estática desfoca uma vez e o render
  paralelo mantém o ganho
- **sombra de recorte papercraft**: `- sombra: recorte` na cena (ou na
  trilha, vencendo a cena) desenha a silhueta da pintura deslocada,
  presa ao chão — não gira com a inclinação nem sobe com o bob.
  Offset curto proporcional à largura da figura (3–6 px), alfa máximo
  54 e borda suavizada pelo alfa borrado (sem o contorno/halo cinza
  duro da primeira versão: degrau de borda medido ≤12/255 por px,
  critério 69). Com o corpo erguido pelo canal `altura`, o alfa cai e
  some aos 60% da altura da figura — prop pequeno levantado (a moeda)
  não projeta silhueta fantasma descolada no piso. Convive com a
  elipse `procedural` e com a assada no PNG; é a sombra que vende o
  papel sobre o cenário. `- sombra: ambas` compõe as duas no mesmo
  ator, cada uma a 70%: a elipse procedural ancora os pés no chão e o
  recorte leve dá o relevo do papel atrás da silhueta, sem dobrar o
  escuro. Cena `chao: aereo` (anjos no céu, com `groundShadow: false`)
  e trilha `noChao: false` não projetam nenhuma das duas sombras do
  motor, mesmo declarando `ambas`
- **luz da cena**: `- tint: 255 180 90 12` aplica multiply da cor
  ambiente nos atores (força em %, uso típico 5–15), `- vinheta: 18`
  escurece as bordas como lente, e a trilha de um prop pode declarar
  `- halo: 255 200 100 300 120 seed 7`: luz radial aditiva no pivô
  (a candeia), com tremor determinístico por seed
- **poeira no feixe**: `- particulas: poeira 120 seed 9 area 200 400
  680 900 raio 3 alfa 90` — partículas determinísticas por seed com
  drift lento e contínuo (sem tremor de stop-motion, sem boil),
  círculos suaves aditivos; mesma seed, mesmo filme
- **prop preso à mão**: `- preso: miriam.mao atraso 2` na trilha do
  prop; a âncora mora no sidecar da pose do dono
  (`"ancoras": {"mao": {"x": 180, "y": 150}}`) e as chaves do prop
  viram deslocamento dela. O atraso é o follow-through: a âncora é
  avaliada N quadros atrás
- **macro rolar**: `- 0q..48q rolar de 200 1600 ate 820 1600 raio 40
  pose moeda:a` — prop redondo rola pelo chão sem deslizar: o giro
  acumulado é distância/raio, sem teto de ±360° (só nessa macro);
  `de`/`ate` são o ponto de contato com o chão
- **piscada**: `- piscada: sim seed 42` na trilha troca pra variante
  `pose+olhos-fechados` por um desenho, em intervalos de 2,5–5 s
  sorteados pela seed do personagem; sem a variante, não pisca e a
  conferência avisa
- **sub-peças filhas do ator**: camadas anexadas a uma trilha, herdando
  posição, escala, rotação, espelho, opacidade e desfoque do pai, com
  marcos próprios nos mesmos canais da trilha. O `em` é deslocamento
  em px do mestre relativo ao pivô do pai, no espaço do pai (gira e
  escala com ele); `escala 100` é a escala do pai. Uso: chama da
  candeia, ponta de tecido, olhar/sobrancelha em busto. Sem sombra
  própria. Micro-oscilação determinística de rotação por seed, em
  graus decimais (centigraus por dentro), segurando o desenho em twos:

  ```
  ### Trilha miriam
  - subPeca olhar: 0q pose miriam:olhar em 0 -620 escala 100 rotacao 0
  - subPeca olhar: 24q em 6 -618 rotacao 0.5
  - subPeca chama: oscila 0.35 seed 7 ciclo 18q
  - subPeca chama: 0q pose candeia:chama em 180 -430 escala 100 rotacao 0
  ```

  Pose no quadro 0 é obrigatória; canal ausente nasce com o padrão
  (`em 0 0`, `escala 100`, `rotacao 0`, `opacidade 100`) e o escritor
  canônico emite tudo — o editor preserva as sub-peças ao salvar.
  `oscila` aceita 0–3 graus (micro-movimento, não atuação); mesma
  seed, mesmo filme
- **efeito puff/brilho**: macro de ciclo curto sobre o sprite de um
  prop (puff de poeira de papel, brilho dourado), disparável num marco
  da trilha do sprite: `- 24q efeito: puff duracao 12q seed 7` (ou
  `efeito: brilho`). Duração de 8 a 14 quadros (par em twos); expande
  pra marcos primitivos compondo sobre a base: escala crescente
  (puff 70%→160% da base; brilho 60%→140% e assenta em 115%), drift
  leve sorteado pela seed (puff sobe 18–36 px e espalha ±14; brilho
  sobe 6–14 px) e fade de opacidade (sobe rápido, desce devagar). No
  fim do ciclo restaura posição/escala/opacidade da base exatas — o
  sprite nasce com `opacidade 0` no marco 0q, aparece só no disparo e
  some de volta; mesma seed repete idêntico
- **camada espelhada**: `- fundo: cenarios/encosta.png parallax 100 espelho sim`
  lê o bitmap invertido, sem gerar PNG novo
- **aviso de espelho em personagem**: personagem espelhado não é erro,
  mas a conferência avisa (faixa, relógio e tatuagem trocam de lado);
  prop pode espelhar

Macros de atuação (expandem para marcos primitivos antes da
conferência; o conferir e o render só veem marcos comuns):

- **caminhar**: `- 0q..48q caminhar de 120 1500 ate 540 1500 passos 4 poses jesus:passo-a jesus:passo-b`
  — troca de pose nas fronteiras do passo, bob vertical de 1,2% da
  altura renderizada, inclinação alternada de ±1° no pivô (em
  centigraus, sem tique), avanço com pé plantado nas fronteiras e
  últimos passos mais curtos ao parar. Opções: `bob N` (permil da
  altura, 0–40), `inclinacao N` (0–3°) e `termina nome:parado` (pose
  do último quadro, pra não congelar no meio da passada). O `de` tem
  de bater com a posição base da trilha no início, e marco manual
  depois do fim puxando o personagem de volta pro início é recusado
  (volta de ré silenciosa; retorno intencional usa outra macro)
- **respirar**: `- 0q..144q respirar` — escala-y oscilando 0,5%
  ancorada no pivô, com fase própria por personagem+cena (ninguém
  respira em coro) e entrada suave no primeiro ciclo. O ciclo padrão
  é em segundos (8/3 s = 64 quadros a 24 fps, 80 a 30 fps). Opções:
  `ciclo Nq`/`ciclo Ns` e `amplitude N` (permil, 1–20)
- **troca**: `- 48q troca jesus:ensinando` — antecipação (achata
  escala-y pra 94%), corte seco da pintura no quadro da troca com
  overshoot (estica pra 106%) e assentamento em três passos até o
  fator exato, tudo em escala-x/y ancorada no pivô: nenhuma malha
  deforma, a pintura continua inteira. A janela é definida em
  segundos (escala com o fps); trocas a menos de 0,5 s uma da outra
  na mesma trilha são recusadas
- **macros compõem por cima dos keyframes, nunca sobrescrevem**:
  posição e rotação somam, escala multiplica. Caminhar em perspectiva
  com keyframes de escala encolhendo compõe; respirar sobre uma
  inclinação de reação soma os dois
- `Motor2D expandir episodio.md` imprime o roteiro com as macros já
  expandidas, para auditar o que a macro gerou. O editor expande as
  macros ao salvar (ele trabalha sobre marcos primitivos)

- **opacidade por trilha**: `opacidade N` (0–100) num marco; o fade
  interpola em ones mesmo em cena twos (poses seguram, o fade não).
  Nasce opcional: sem o canal, a trilha é sempre 100. Uso: personagem
  observador que surge e some sem interagir com o elenco
- **`sombra: nao` por cena** (ou `groundShadow: false`): desliga a
  sombra oval assada nos PNGs (pixels de alfa baixo) em cena
  aérea/sem chão, ex. céu. **`sombra: procedural`**: o motor desenha
  uma elipse suave no pivô dos pés, presa ao chão — não gira com a
  inclinação, não sobe com o bob, não respira com a escala-y; com o
  canal `altura N` (px acima do chão, o bob da macro caminhar já usa)
  o corpo sobe e a sombra fica, encolhendo e clareando. No modo
  procedural a sombra assada de alfa baixo é apagada na composição
  (limite conhecido: véu translúcido de alfa ≤80 também some; a
  extração/BiRefNet limpa o resto na origem)
- **chão do cenário** (`<camada>.cenario.json` ao lado do PNG da
  camada base, coordenadas do mestre): `walkablePoly` (polígono do
  chão caminhável), `horizonte` e `referencia {y, altura, escala}`.
  O conferir avisa pé fora do polígono (parede, vaso, mesa) e escala
  incoerente com a profundidade (esperada pela referência, tolerância
  de 35%). Sem sidecar, nenhuma trava de chão. Avisos, não erros:
  exceção intencional (Vigia fora do chão) vai pro `aceitos.txt`
- **`noChao: false` por trilha**: prop/ator fora do chão (na mão, sobre
  móvel, close/insert, busto) fica isento da trava do `walkablePoly`
  no `conferir` (sem aviso de pé fora nem de escala × profundidade) e
  na prancha de QA (sem defeito de pivô fora do piso), e não projeta
  sombra de chão do motor (`procedural`/`recorte`/`ambas` suprimidas).
  A sombra assada do PNG continua valendo — pra apagar o véu assado,
  declare também `- sombra: nao`. `noChao: true` é o padrão (no chão).
  Exemplo: `- noChao: false` na trilha da candeia presa à mão ou do
  busto em close. Quem não declara renderiza e confere como antes
- **`ordem: pe` por cena**: desenha as trilhas ordenadas pelo pé
  (footY) em vez da ordem do roteiro, estável nos empates
- **poseBase no manifesto**: sidecar ganha `"poseBase": "miriam:m01"`
  e cada pose declara `corpoPx` (medida do corpo naquela pintura). A
  pose herda a razão px/tela da pose base pelo tamanho do corpo —
  pose agachada pintada em outro zoom não encolhe nem estica o
  personagem, e nunca normaliza pela altura total do PNG. Pose sem
  `corpoPx` avisa e vale a escala declarada crua
- **direção no sidecar**: `gaze` (olhar da pintura, separado de
  `facing`, a direção do corpo), `canFlip` (raiz ou por pose) e
  `cabeca {x,y,w,h}`. Travas no conferir: gaze pra fora nos últimos
  25% da borda, eyeline errada quando a trilha declara `olha: nome`,
  e cabeça coberta por quem desenha na frente (≥30% da caixa da
  cabeça; sem caixa declarada usa o topo da caixa opaca).
  `canFlip: false` espelhado é **erro duro** (identidade fixa não
  espelha; gere a pose olhando pro outro lado); sem declaração segue
  o aviso de sempre; `canFlip: true` libera
- **pé plantado na caminhada**: com `peApoio {x,y}` no sidecar de
  todas as poses da macro, o caminhar vira pêndulo invertido — o
  corpo gira sobre o pé de apoio plantado (deslize medido <1px por
  desenho) e o pé novo planta um passo à frente na troca de pose,
  sem o freio smoothstep a cada passo. Sem `peApoio`, a caminhada
  legada fica bit a bit igual
- **`Motor2D quadro <projeto> <cena> <quadro> --saida arq.png`** e
  **`Motor2D prancha <projeto> --saida pasta [--debug]`**: prancha de
  QA em 1080×1920 amostrando cada marco de trilha/câmera, antes/depois
  de cada corte e primeiro/último quadro de cada cena, com checagens
  automáticas por amostra (pivô fora do `walkablePoly`, caixa inteira
  fora do quadro, área preta >50% e pico de diferença entre quadros
  são defeito e a prancha sai com código 3; caixa cortada e preto
  >2% são aviso) e relatório em `relatorio-prancha.md`. Com
  `--debug`, desenha a linha do `walkablePoly` (verde) e a cruz dos
  pivôs (magenta) sobre os quadros — o conferir não enxerga o chão
  do cenário; a prancha sim

Travas de pipeline (avisos, nunca erros; a ordem do roteiro é soberana,
sem z-sort automático):

- **medidor de movimento no `conferir`**: slideshow (elenco parado
  mais de 3 s), salto/teleporte, deslize sem troca de pose,
  moonwalk (sidecar ganha `olhar: esquerda|direita|frente`, com zona
  morta de 20 px), escala × profundidade (mesma `postura` no sidecar:
  `em-pe|sentado|ajoelhado|busto`, pés em plano próximo, alturas
  renderizadas fora da faixa sã), z-index × profundidade dos pés e
  corte pelo quadro
- **`validar-poses`**: recorte encostado na folha, buracos de alfa
  dentro da figura, linha reta artificial de alfa (serrado na
  cintura, parede de fragmento vizinho) e altura/área fora da faixa
  das poses irmãs da mesma postura — pose ajoelhada não é comparada
  com pose em pé
- **`limpar-recortes --saida <pasta>`**: remove fundo preso em ilhas
  fechadas em qualquer altura da figura (triângulo entre as pernas,
  fundo entre braço e tronco) e placa da base, numa cópia, sem furar
  manga/túnica: candidato sem contorno decisivo fora da base não é
  apagado cego, vai pra revisão no relatório. Tira franja/halo de
  1px (alfa <128 encostando em transparente) e restaura furo interno
  pequeno da folha de origem quando o sidecar aponta pra ela.
  Relatório com pixels removidos/franja/furos/revisão e folha de
  contato de toda pose alterada (antes × depois × removidos sobre
  magenta). Nunca sobrescreve o projeto
- **`recalcular-pivos --saida <pasta>`**: estima o ponto médio entre
  os pés pelas linhas inferiores do alfa e escreve sidecars novos
  numa cópia, com relatório de quanto cada pivô moveu
- **extrator de folha versionado**: `Motor2D extrair-folha folha.png
  --personagem miriam --poses m01,m02 --saida projeto/personagens/miriam`
  divide a folha em poses, recorta com padding declarado (padrão 6px),
  grava o pivô entre os pés e o `hashPng` (SHA-256) no sidecar.
  Antes do recorte, checa as 4 bordas da folha bruta e recusa
  ingestão de figura encostando em qualquer borda (geração cortou a
  figura; `--permitir-borda` assume o corte com aviso). Alfa <10 é
  zerado, furo interno novo da máscara é restaurado por difusão dos
  vizinhos, `--sem-sombra` zera o véu de alfa ≤80 (sombra assada) na
  origem com contagem reportada, e toda ingestão gera a folha de
  contato magenta dos assets novos. A
  convenção: `retangulo` é a caixa da figura na folha sem padding,
  PNG = `retangulo + 2*pad`, pivô em coordenadas do PNG — e o
  `conferir` exige essa conta e o hash, então asset trocado sem
  reextrair vira erro. Com `--mascara` aceita máscara externa; a
  ferramenta `tools/birefnet/` gera essa máscara com BiRefNet local
  (CPU, sem nuvem) e chama o extrator
- **render paralelo**: os quadros são computados em paralelo
  (grau padrão = núcleos − 2; `--serial` e `--paralelo N` ajustam) e
  gravados em ordem, preservando a retomada por prefixo contíguo. A
  saída é bit a bit a do render serial (provado por hash, critério
  36). `--sem-limite` remove o teto de CPU de 50% do job object
  (memória e kill-on-close continuam)
- **cor BT.709 no MP4**: a conversão PNG→yuv420p declara matriz e
  faixa (`scale=out_color_matrix=bt709:out_range=tv` + tags), então a
  cor decodificada bate com a do PNG a ±2 por canal em vez de sair
  lavada pela conversão BT.601 padrão do FFmpeg
- **trava defensiva de boca**: fala aberta usa a variante
  `pose+boca-aberta` quando existe; a pose genérica de boca só entra
  se tiver o mesmo tamanho e pivô da pose atual — nunca troca o corpo
  inteiro por uma pintura de outro tamanho
- **cache do take (JA_PRONTO) versionado**: a chave inclui a versão
  do motor, o roteiro e o conteúdo dos PNGs e sidecars referenciados;
  alterar 1 pixel ou um campo do sidecar força re-render. A chave
  também inclui o `ModuleVersionId` do build: recompilar com código
  novo invalida o take mesmo sem subir o número da versão
- **falsos verdes fechados (Bloco 1 da Etapa 4)**: a conferência
  recusa crossfade maior que a cena seguinte, transição na última
  cena, duas trilhas do mesmo nome (clone), chave repetida no
  acervo, pose apontando para a pasta de outro personagem
  (identidade trocada) e fundo descoberto dentro da janela da
  câmera (área transparente que viraria preto no MP4, checada na
  composição das camadas). Camada ganha `plano frente|fundo`
  (`primeiro_plano`/`frente` desenham depois dos personagens por
  padrão). O medidor avisa deslize sem teto de distância (600px
  também avisa; trecho de macro `caminhar` é isento), personagem
  cortado pelo quadro a cena inteira com câmera animada e pivô no
  meio do corpo (objeto/dobradiça isento)
- **`--estrito` + `aceitos.txt`**: `conferir --estrito` e
  `validar-poses --estrito` saem com código 3 quando há aviso sem
  justificativa registrada no `aceitos.txt` do projeto
  (`trecho do aviso | motivo`, uma exceção por linha). Sem a flag,
  nada muda. O limite de buracos de alfa do validador é
  proporcional à área opaca (0,6%, piso de 600px). No `--estrito`,
  cenário terrestre sem `walkablePoly` declarado é **erro** (não
  passa batido por ausência de polígono, e `aceitos.txt` não
  justifica): declare o polígono no `.cenario.json` da camada base
  ou, sendo céu/aéreo, declare `- chao: aereo` na cena (ou
  `"tipo": "aereo"` no sidecar). Fora do estrito é aviso
- **pivô respeita dobradiça**: `recalcular-pivos` pula objetos e
  poses com `"pivoManual": true` no sidecar (o editor grava esse
  campo ao marcar o pivô clicando) e estima o Y na sola nas poses
  em pé
- **editor não apaga trabalho**: salvar é recusado com roteiro em
  erro de conferência, a cópia anterior ganha timestamp
  (`episodio.md.20261230-203000.bak`, nunca sobrescrita),
  Conferir/Renderizar perguntam antes de salvar alterações, arrastar
  durante a fala não grava a pose de boca no marco e marco em
  quadro ímpar em *twos* arredonda para o par

Regras duras do motor:

- exposição em *twos* por padrão (cada desenho dura 2 quadros);
  *twos* é amostragem, não curva: easing (`corte`, `linear`,
  `entrada`, `saida`, `entrada-saida`, `segura` pra pausa real e
  `mola`, spring determinístico com overshoot de ~12% e assentamento)
  vale em cena *twos*, amostrado no quadro par
- rotação de personagem só da pintura inteira, em volta do pivô, entre
  −15° e +15° (a conferência barra fora disso); objeto gira livre.
  O roteiro aceita decimal (`rotacao 1.5`); por dentro são centigraus
  inteiros, então girar 0→2° em 24 quadros anda suave em vez de dar
  tiques de 1°. Escala aceita 2 casas (`escala 90.55`); por dentro é
  centipercent inteiro, pra respiração não andar em degraus de 0,1%
- **fps configurável** (`- fps: 30` no `## Motor`, padrão 24) e
  tempos em segundos em qualquer duração (`duracao: 2s`,
  `- 0s..2s caminhar ...`, `ciclo 2.5s`): o mesmo roteiro em
  segundos tem a mesma duração em qualquer fps, e os tempos internos
  (ciclo de respirar, slideshow, janela da troca) são definidos em
  segundos
- nada de nomes de peças do corpo (cabeça, braço…) nem malhas: pose é
  sempre a pintura inteira
- todo canal (pose, posição, escala-x, escala-y, rotação) nasce no
  quadro 0 da trilha
- a conferência recusa roteiro com pose faltando, câmera fora do
  cenário, fala sem marca de boca ou total de quadros errado — nada
  renderiza com erro
- o render escreve a sequência de PNG primeiro e só fecha o MP4 no fim;
  se morrer no meio, retoma do último quadro válido
- roteiro sem as sintaxes novas renderiza exatamente como antes
  (compatibilidade bit a bit, provada por hash)

## Estrutura

- `src/` — o motor e a ferramenta de linha de comando
  (`conferir`, `expandir`, `validar-poses`, `limpar-recortes`,
  `recalcular-pivos`, `extrair-folha`, `render`, `quadro`, `prancha`,
  `gerar-fixture`, `testar`)
- `tools/birefnet/` — extração de folha com máscara BiRefNet local
  (pesos fora do repositório; veja o README da pasta)
- `editor/` — o editor visual (WPF): prévia quadro a quadro, arrastar o
  personagem para criar marcos, marcar o pivô clicando na pintura,
  conferir e renderizar
- `prova/` — o relatório da prova de aceitação: 85 critérios na 2.14.0 (snapshot 73 em 30/12; relatório em prova/relatorio-prova.md, checkpoint 1d7d1f5),
  todos verdes, incluindo o quadro decodificado do MP4 bit a bit igual
  ao PNG (por isso o take de prova sai em H.264 RGB sem perda), o zoom
  animado dobrando o personagem, a câmera andando no quadro ímpar com
  a pose segurando, o prop de cabeça pra baixo em volta do pivô, a
  escala-y sozinha com o pé ancorado, o corte seco com os pés
  cravados no mesmo pixel, a macro caminhar andando com bob medido, a
  composição macro × keyframes, cada aviso disparando no fixture ruim
  e calando no limpo, o validador pegando fragmento sintético e
  poupando o ajoelhado, a limpeza removendo ilha sintética sem comer
  borda creme e o cache invalidando com 1 pixel alterado
- `exemplos/` — roteiros de cenas reais produzidas com o motor

As pinturas (poses e cenários) não ficam neste repositório; só o código
e os roteiros.

## Uso

```
Motor2D conferir episodio.md [--estrito]
Motor2D expandir episodio.md
Motor2D validar-poses projeto [--estrito]
Motor2D limpar-recortes projeto --saida limpeza-prova
Motor2D recalcular-pivos projeto --saida pivos-prova
Motor2D extrair-folha folha.png --personagem miriam --poses m01,m02 --saida projeto/personagens/miriam [--sem-sombra]
Motor2D prancha projeto --saida prancha-qa --debug
Motor2D render episodio.md --saida saida --largura 1080 --altura 1920 --crf 18
```

Requer o .NET 10. O editor é `Motor2DEditor.exe` (Windows, WPF).

## Regras da Fábrica de Assets
- Proibido recorte Frankenstein de cenário: nunca recortar um móvel
  pintado no fundo para colar por cima de si mesmo. Cenário pronto
  restaura o palco íntegro; produção nova gera palco limpo sem móveis
  interativos pintados e o móvel entra isolado na `locacao`.
- Defringe de ingestão: erosão suave, descontaminação de fibras,
  despill de magenta perto do transparente, ilhas internas fechadas
  removidas, contato sobre `#1a1410` e magenta.

## Licença

MIT — veja `LICENSE`.


## Notas v3 (31/12/2026)
- `gaze` é o olhar da pintura no sidecar; `olhar` é alias legado da mesma direção (precedência: trilha `olha:` > sidecar). Nome canônico: `gaze`.
- Determinismo bit-a-bit vale no take lossless (H.264 RGB CRF 0); entrega CRF 18 é lossy, tolerância de cor ±2/canal vs PNG.
- Escapes exigem justificativa: `noChao: false motivo <texto>`, `chao: aereo motivo <texto>`; aceitos.txt por ID estável `A-xxxxxxxx | escopo | motivo` obrigatório; formato antigo por substring é erro de formato no --estrito (critério 41b), ID órfão barra no --estrito.
- Etapa 0 v3 = extração mecânica (ChaveCamera→Camera.cs), hash canônico bit-idêntico ao 2.14.0; Perspectiva/Fisica/CameraV3 = feature opt-in nova, caminho legado intacto.
- Física PropFisico: sub-passo fixo 1200 Hz, loop inteiro/ponto fixo (posição em milésimos de px escalada x1200 em int64, velocidade em milésimos de px/s, tempo em ticks); critério 102 prova mesmo pixel em t=2s a 24/25/30/50/120 fps. Fora da física, trechos em double (câmera/perspectiva) são determinísticos na mesma arquitetura IEEE 754; cross-platform float NÃO é garantido.
- Porta fixture S1: interior clipado estrito na caixa do vão/batente, sem vazar pra fora.

## Sprint 1 v3 — contrato fechado (31/12/2026)
- Bateria: log único `prova/bateria-fechamento-s1.log`, 104 executados / 104 passaram / 0 falharam na VM (85 legados 0–84 + 41b + 86–102, 99 dividido 99a/99b). Bateria no PC pendente (Sprint 2); determinismo float verificado só na VM, mesma arquitetura IEEE 754.
- Changelog critérios: 73 nunca foi usado (numeração pulou 72→74); 85 nunca foi usado (legado termina em 84, novos começam em 86).
- fps lista fechada: conferir recusa fps fora de {24, 25, 30, 40, 48, 50, 60, 100, 120} (todos dividem o sub-passo físico de 1200 Hz); critério 49 prova fps 26 recusado.
- aceitos.txt: formato obrigatório `A-xxxxxxxx | escopo | motivo`; substring legada sob --estrito = ACEITOS_FORMATO_INVALIDO (41b), ID órfão barra.
- Pilha de composição: fundo/parallax → sombra assada/procedural/recorte → atores/props (ordem do roteiro ou ordem: pe) → tint de cena → sub-peças → halo/partículas/luminoso aditivos → vinheta → desfoque de camada.
- Parallax legado × Z: parallax NÃO é convertido automaticamente; caminho legado intacto (offset = parallax/100 do pan). Equivalência de leitura/migração: parallax 0 = fundo distante (Z grande), 50 = fundo (Z>0), 100 = plano do ator (Z=0), 160–200 = frente (Z<0). Cena v3 declara Z/DistanciaCamera explicitamente; sem declaração, vale parallax legado.
- Câmera 2.5D/Y-Scale/porta/física: critérios 86–95 e 102; double fora da física determinístico só na mesma arquitetura IEEE 754, cross-platform float não garantido.

## Sprint 3 + Sprint 2 v3 (31/12/2026)
- Continuidade estrita (`- continuidade: estrita`): jump-cut axial, salto noite→dia, eixo 180°, repetição de pose, borda sem sangria e beats obrigatórios viram erro nomeado (103–108).
- Exceções declarativas com motivo obrigatório (109): `- transicaoLuz: intencional motivo <texto>`, `- eixo: atravessado motivo <texto>`, `- repeticaoPose: intencional motivo <texto>`, `- beats_opcionais: a, b`.
- CRF 18 produção: erro médio de cor ≤2/canal vs PNG (110); igualdade bit-a-bit só no take CRF 0 RGB. Sem promessa de quadro decodificado igual ao PNG no modo produção.
- Vida idle: respiração scale-Y 0,4–0,6%, período 3,5–4,5s, micro-rotação ±0,3°, desync por hash do ID (111); idle não mascara ação, que exige ≥2 poses ou prop acima do afim (112).
- Olhos: lookAt desloca só íris/pupila na caixa, preservando pintura/highlight, `mascaraOclusaoFrente` (aros) vence, diff 0 fora da caixa (113); piscada 5 frames ease com textura de pele amostrada, sombra orbital e cílios na cor real, sem traço #000, desync (114).
- Luz: normal Sobel + point light falloff 1/(1+d²) somada em RGB linear (115); noite por camada com `mascaraJanela` e day-for-night azul-ardósia sem clamp global (116).
- Critérios 73 e 85 nunca existiram: 104 do S1 = 85 registros legados (IDs 0–84 sem 73, com 0 duplicado em 0-conferencia/0-render) + 19 novos.
