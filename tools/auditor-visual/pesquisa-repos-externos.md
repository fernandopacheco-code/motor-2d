# Pesquisa de repositórios externos pro auditor-visual — 2026-12-31

## O que NÃO foi feito (abertura obrigatória)
Nada foi instalado. Nenhuma conta foi criada. Nenhum código externo foi
executado, clonado pra dentro do motor ou copiado. Nenhuma geração foi
gasta. Esta é uma auditoria de leitura: promessa do README separada do que
o material mostra, licença, acesso (credenciais/cookies/domínios) e custo
de operar. Qualquer adoção exige ok do Fernando, um item por vez, com hash
fixado e teste em sandbox antes (regra AGENTS.md).

## Resumo executivo
O auditor atual (prompt cético + contexto limpo + JSON + hash) já cobre o
núcleo que os repos externos vendem como "VLM-as-judge". O ganho real não
é trocar o juiz, é dar a ele **evidência medida** antes do olho: diff
perceptual entre quadros, detecção de objetos por texto (payoff: a moeda
está no quadro?), landmarks de boca/pose como pré-filtro, e checklist de
entrega em tamanho de celular. Tudo isso entra como ideia adaptada em
código nosso, custo 0 de token extra, sem dependência pesada.

## Candidatos auditados

### 1. Prometheus-Vision (kaistAI/prometheus-vision)
- Promessa: VLM avaliador open-source com rubricas finas definidas pelo
  usuário, correlação alta com humano/GPT-4V.
- Material: modelo 13B fine-tunado de LLaVA-1.5, dataset Perception
  Collection (15K rubricas). É pesquisa, não ferramenta de QA de animação.
- Acesso/custo: pesos grandes pra baixar, GPU pra rodar, licença do modelo
  base limita uso; rodar local competiria com a GPU do Fernando.
- Duplicação: alta. Nosso juiz já é um VLM com rubrica (prompt-auditor).
- **Veredito: ADAPTAR A IDEIA, rejeitar o modelo.** O que vale é o formato
  de rubrica: critério + descrição do que é nota máxima/mínima por item.
  Entra no prompt como rubrica por defeito (anatomia, apoio, escala,
  payoff), sem trocar o juiz.

### 2. PaperBanana (llmsresearch/paperbanana)
- Promessa: pipeline multi-agente com Critic que avalia a imagem contra o
  contexto e itera (default 3) até o crítico aprovar; comando `evaluate`
  VLM-as-judge em 4 dimensões.
- Material: MIT, mas depende de APIs pagas (OpenAI/Gemini) com chave do
  usuário. Domínio de diagramas acadêmicos, não animação.
- Acesso/custo: credencial de API externa, custo por chamada, imagens
  saem da máquina.
- Duplicação: o loop crítico já existe no nosso Portão 2 (máx. 3 rodadas).
- **Veredito: ADAPTAR A IDEIA.** Vale a avaliação comparativa contra
  referência (gerado × referência lado a lado com dimensões nomeadas).
  No Portão 1, folha magenta já vai com pose base; formalizar dimensões:
  identidade, anatomia, recorte, regra fixa. Nada de API nova.

### 3. animation-frame-qa (paldom/storytelling-animation)
- Promessa: revisar o vídeo renderizado no tamanho de entrega antes do
  sign-off: contact sheet limitada, stills em largura de celular, overlay
  de safe-area, tira de emenda de loop, relatório de saltos de luminância,
  checklist pass/fail/manual.
- Material: skill com script local `qa_frames.py`, artefatos em pasta
  própria, report.json. Sem modelo, sem API. Limites declarados com
  honestidade (contact sheet ≤60 quadros mostra ritmo, não tudo;
  luminância é média, não segurança de flash).
- Acesso/custo: local, custo 0. Coleção de skills: avaliar um item por
  vez, nunca em bloco.
- Duplicação: parcial (prancha QA e folha densa já existem), mas faltam
  safe-area vertical, still em largura de celular e salto de luminância
  por quadro como número.
- **Veredito: ADOTAR A IDEIA (melhor encaixe da lista).** Adaptar em código
  nosso: no Portão 2, além dos 3 quadros/corte, gerar still em largura de
  celular + overlay de safe-area 9:16 (UI do Reels/TikTok) e relatório de
  luminância média por quadro pra pegar flash/quadro quebrado fora dos
  cortes amostrados. Não instalar a skill sem auditoria própria dela.

### 4. Emaki Motion Video (bypshkn/emaki-motion-video)
- Promessa: QA com 40+ checks (safe zones, tempo de leitura, slideshow,
  quadros congelados, flicker, ghosting, saltos de 1 quadro) + um passe
  de crítico independente e reparo.
- Material: MIT, skill de Claude que gera vídeo em código. O QA é parte
  de um pipeline de geração que não é o nosso.
- Acesso/custo: local, mas acoplado ao fluxo deles.
- Duplicação: média. Slideshow/frozen já temos via medidor de movimento e
  minMovimentoCorte.
- **Veredito: ADAPTAR A IDEIA.** Vale a lista como checklist de regressão:
  flicker, ghosting e salto de 1 quadro viram itens explícitos do
  Portão 2 e, onde der, medida determinística (diff entre quadros
  vizinhos) em vez de só olho.

### 5. pixelmatch (mapbox/pixelmatch) e família de diff (odiff, honeydiff)
- Promessa: diff pixel a pixel com métrica perceptual (OKLab/HyAB),
  detecção de anti-aliasing, contagem em janela pra filtrar ruído.
- Material: pixelmatch ISC, ~7k stars, ativo (v8 em 2026-10), zero
  dependências, CLI PNG com exit codes. odiff MIT ~3,2k stars, mais
  rápido. honeydiff MIT, Rust/Node, SSIM/MS-SSIM/GMSD e clusters espaciais,
  mas novo (2026) e exige Node 22+ (Node do PC não se toca).
- Acesso/custo: local, custo 0, sem rede.
- Duplicação: o motor já mede movimento, mas não tem diff perceptual
  nomeado entre quadros do mesmo corte.
- **Veredito: ADAPTAR A IDEIA, rejeitar a dependência.** Implementar em
  código nosso (C#/Python do auditor) um diff perceptual simples entre os
  3 quadros de cada corte: % de pixels mudados fora da região esperada,
  maior cluster de mudança e onde. Isso dá número pro teletransporte e
  pro objeto que some, antes do juiz olhar. Se um dia for biblioteca,
  pixelmatch é o candidato maduro, com hash fixado e sandbox.

### 6. Grounding DINO (IDEA-Research/GroundingDINO)
- Promessa: detectar qualquer objeto por texto ("moeda", "candeia",
  "vassoura") com caixas e score, zero-shot.
- Material: Apache-2.0, ~10,8k stars, ECCV 2024, PyTorch + pesos. A versão
  1.5 Pro é API hospedada (imagem sai da máquina, custo por chamada).
- Acesso/custo: local exige baixar pesos e rodar modelo; API exige conta.
- Duplicação: baixa. Hoje payoff é só olho do juiz; detecção daria prova
  de presença/ausência e caixa do prop.
- **Veredito: ADAPTAR A IDEIA, rejeitar por ora a instalação.** O conceito
  entra no prompt: o juiz deve declarar a caixa aproximada (x,y,largura)
  de cada prop do payoff, não só dizer "está visível". Se o payoff seguir
  falhando, reavaliar detector local com ok do Fernando e custo medido.

### 7. MediaPipe Pose/Face Landmarker (google-ai-edge/mediapipe)
- Promessa: 33 landmarks de corpo e 478 de rosto, incluindo lábios
  (13/14) pra boca aberta e íris pra olhar, Apache-2.0, roda local/CPU.
- Material: maduro, ativo, código e model card Apache-2.0. Treinado em
  gente real, não em papercraft: em personagem de papel pode falhar ou
  alucinar landmark.
- Acesso/custo: local, custo 0, pesos pequenos.
- Duplicação: baixa como pré-filtro; alta se virar juiz (não deve).
- **Veredito: ADAPTAR COMO PRÉ-FILTRO OPCIONAL, com ressalva.** Boca
  aberta e pupila desalinhada poderiam ganhar medida geométrica no
  Portão 1, mas só depois de teste em sandbox com as folhas reais da
  Dracma provando que lê papercraft. Sem esse teste, não entra. O olho
  do juiz continua soberano.

### 8. Q-Align / Q-ReAlign (Q-Future)
- Promessa: VLM que pontua qualidade/estética em níveis discretos
  (excellent..bad) com score ponderado.
- Material: código S-Lab não-comercial, pesos derivados de LLaMA-2 com
  licença própria, tag MIT no HF não vale sobre a base. Q-ReAlign sem
  arquivo de licença claro no repo.
- Acesso/custo: modelo grande, GPU, risco de licença.
- Duplicação: score genérico de qualidade não pega apoio/escala/payoff.
- **Veredito: REJEITAR.** Licença confusa e métrica errada pro nosso
  defeito. Só fica a lição de níveis discretos nomeados, que nossa
  severidade grave/media/leve já faz.

### 9. VisionTest.ai OSS (jstuart0/visiontest-ai-oss)
- Promessa: regressão visual com cascata SSIM → LPIPS → DINOv2 → VLM e
  fluxo de aprovação.
- Material: MIT, repo novo (2026), plataforma web de screenshot de UI.
- Acesso/custo: stack inteira pra rodar, modelos pra baixar.
- Duplicação: a cascata é a ideia; a plataforma duplica prancha/aprovação.
- **Veredito: ADAPTAR A IDEIA DA CASCATA.** Ordem barata→cara: primeiro
  medidas determinísticas (diff, luminância, suporte), só depois o juiz
  VLM nos quadros que passaram ou nos clusters apontados. Economiza token
  e foca o olho onde o número gritou.

### 10. AnimaWatch / motioneyes
- Promessa: medir jank/flicker e revisar gravação com visão (Gemini com
  chave própria ou Ollama local); motioneyes gera folhas e métricas
  offline com OpenCV.
- Material: MIT, foco web/gameplay, não cut-out.
- Acesso/custo: chave de API no caminho Gemini; local no resto.
- **Veredito: REJEITAR a ferramenta, adaptar 1 ideia.** Relatório de
  flicker/flash por região (não só quadro inteiro) entra na lista do
  item 3. Nada de chave nova nem MCP novo.

## O que entraria no prompt-auditor.md (proposta, sem aplicar)
1. Rubrica por defeito com "passa quando / reprova quando" (Prometheus).
2. Dimensões nomeadas no Portão 1: identidade, anatomia, recorte, regra
   fixa, comparando com a pose base (PaperBanana).
3. Caixa aproximada obrigatória de cada prop do payoff (Grounding DINO).
4. Itens novos no Portão 2: flicker, ghosting, salto de 1 quadro,
   legibilidade em largura de celular e safe-area 9:16 (Emaki +
   animation-frame-qa).
5. Evidência medida anexada ao pacote do juiz: diff perceptual entre os
   3 quadros, luminância média por quadro e clusters de mudança, com a
   instrução de conferir o olho contra o número (pixelmatch + cascata).
6. Cascata explícita: medida determinística reprova antes do juiz;
   juiz não aprova corte com medida vermelha sem explicar o número.

## Custo e risco
- Token: as ideias 1–4 são texto no prompt, custo marginal pequeno por
  auditoria. A cascata (9) tende a reduzir token ao focar o juiz.
- Geração: 0. Nenhuma ideia pede imagem nova.
- Segurança: nenhuma ferramenta externa entra sem ok, hash fixado,
  sandbox e teste com instrução maliciosa em pt-BR (regra AGENTS.md).
- Próximo passo sugerido: aplicar os itens 1–4 no prompt (custo 0) e
  prototipar o diff/luminância no auditor.py, um item por vez.
