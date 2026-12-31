# auditor-visual v4 — Agente Designer / QA Visual do Motor 2D

Ordenado por Fernando em 2026-12-30 23:47. Roda **fora** do render: o motor
continua 100% matemático e determinístico. O auditor usa a visão do agente
sobre quadros renderizados, custo 0 de geração de imagem. Existe porque o
`conferir --estrito` verde na matemática não enxerga erro visual óbvio.

## Os 2 portões obrigatórios

### Portão 1 — `auditar-folha` (pós-recorte, antes de montar)
Entrada: folha de contato magenta + pose base de referência do personagem
(`m01`, `f01`...). Inspeciona cada recorte:
- anatomia quebrada: membro desconectado, duas mangas no mesmo braço, mão
  flutuando sem pulso, dedos beliscando fogo/ar;
- regra fixa violada: boca aberta/dentes visíveis, `canFlip: false` espelhado
  (faixa de Jesus no ombro esquerdo anatômico; relógio só no pulso esquerdo
  do Fernando, tatuagem nos dois antebraços);
- cirurgia de piscada/sub-peça defeituosa: pálpebra não cobrindo o olho
  todo, estrabismo entre pupilas, pixel deslocado fora da região editada;
- sujeira de recorte: rebarba branca/cinza/rosa, ilha interna de fundo
  presa entre braço e roupa (caso `m07`).

### Portão 2 — `auditar-cenas` (pós-render de prévia, antes de Gate/MP4)
Entrada: quadros **limpos, sem debug** (linhas verdes/cruzes mascaram
defeito), **3 por corte** (início, meio/piscada/ação, fim) + resumo JSON da
cena + descrição narrativa esperada. Caça:
- props/escala: objeto duplicado sobre o já pintado na mão, objeto largado
  no canto longe das mãos, escala incoerente (candeia maior que banquinho,
  moeda gigante, personagem da frente menor que os de trás, salto ao agachar);
- contexto/camadas: intruso fora do ambiente (ramo de oliveira dentro de
  casa, cortina flutuando), dupla exposição fundo/palco;
- luz/cor/VFX: halo/brilho deslocado da fonte, brilho escurecido pelo tint
  em vez de aditivo, salto de cor de roupa ou luz entre cortes seguidos;
- movimento entre os 3 quadros: teletransporte em ciclo de 2 poses, fade
  fantasma no meio da sala, `f06` congelada, porta tombando em eixo Z.

## Postura e saída
Prompt cético (`prompt-auditor.md`): Diretor de Arte rigoroso que parte da
premissa de que **existem** defeitos. Saída JSON estruturada por corte/recorte:

```json
{"aprovado": false, "corte": "corte-1", "severidade": "grave",
 "problema": "...", "correcao_custo_zero": "..."}
```

Severidades calibradas (Fernando, 2026-12-31): `grave` = **bloqueante**
(geometria quebrada, flutuando, prop duplicado, salto lateral, alvo na
faixa de UI) => `bloqueante: true`, `aprovado: false`. `media` = **aviso**
cosmético => `bloqueante: false`, pode aprovar após 1 passada de
polimento, declarado no selo (`avisos`). `leve` = registro. Só
bloqueante impede a aprovação; `selar`/`verificar-entrega` cobram.

## Loop de autocorreção (máx. 3 rodadas)
Reprovou => o agente aplica a correção custo 0 (JSON de cena, blend,
alinhamento de pivô, match de cor RGB, máscara de pálpebra, limpeza de
alfa), re-renderiza **só os cortes afetados** e reaudita. Estourou 3
rodadas => para e reporta ao Fernando com o JSON.

## TRAVA ABSOLUTA DE COTA
0 gerações autônomas. PNG com defeito anatômico irrecuperável: descarta e
substitui por composição limpa de assets já aprovados. Geração nova
indispensável: para o loop e pede autorização informando o saldo do teto
(Dracma: 15 de 19 em 2026-12-30).

## Como entra no fluxo de produção
1. Gerou folha => ingestão/recorte => folha de contato magenta =>
   **Portão 1** => só monta com folha aprovada (ou defeito assumido por ele).
2. Montou => render de prévia => `auditor.py preparar` amostra 3 quadros
   limpos por corte e monta o pacote => **Portão 2** => loop custo 0 =>
   só então Prancha QA/Gate/MP4 pro Fernando.

## Ferramenta
`auditor.py` (stdlib, sem dependência):
- `preparar --quadros DIR --cortes cortes.json --saida DIR`: copia/amostra
  os 3 quadros por corte e emite `pacote-auditoria.json` + prompt pronto.
- `validar resultado.json`: valida o JSON do auditor contra o esquema e a
  trava (rejeita qualquer `correcao` que peça geração sem autorização).
A leitura visual em si é do agente (visão sobre os quadros do pacote),
seguindo `prompt-auditor.md` à risca, sem saber de antemão quais defeitos
existem.

## Prova de fogo
`prova-de-fogo/` guarda os 4 casos reais de regressão e o relatório.
O auditor só entra em produção reprovando os 4 apontando os defeitos certos
e aprovando a versão corrigida do piloto de 15s.

## Isolamento anti-viés de autor (regra do Fernando, 2026-12-30)
Portão 1 e Portão 2 rodam sempre em chamada/sub-agente de contexto limpo: entram apenas os quadros PNG limpos, este prompt e uma descrição curta do que deve acontecer no corte. Nada do histórico de quem escreveu o roteiro ou montou a cena. As regras visuais são gerais, os exemplos antigos são ilustração, não lista fechada.

## Payoff narrativo obrigatório por corte (2026-12-30)
Todo item do resultado declara `payoff_narrativo`: o que o espectador
entende/sente naquele corte e a prova visível disso nos 3 quadros
(ex.: "a moeda aparece na mão e o brilho marca a descoberta; visível no
quadro do meio"). Payoff que não está visível nos quadros é defeito
`grave`/bloqueante (reprova), não observação: corte tecnicamente limpo
que não entrega a história não passa. `validar`/`selar` recusam item
sem payoff.

## Bloqueio hard de entrega por hash (2026-12-30)
Auditoria aprovada não é opinião solta: ela sela os quadros exatos que
foram olhados.

1. `auditor.py preparar --quadros DIR --cortes cortes.json --saida PACOTE`
   amostra 3 quadros limpos por corte e grava o sha256 de cada um no
   `pacote-auditoria.json`.
2. Auditor em **contexto limpo** (isolamento abaixo) devolve o JSON com
   payoff por corte.
3. `auditor.py selar --resultado resultado.json --pacote PACOTE/pacote-auditoria.json --quadros PACOTE --saida auditoria-aprovada.json --contexto-limpo`
   recusa selar reprovado, sem payoff, sem a declaração de contexto
   limpo ou com quadro trocado desde o `preparar`. O selo guarda
   `aprovado: true` por corte, payoff e sha256 dos quadros amostrados.
4. Antes de entregar (Gate/MP4/Fernando):
   `auditor.py verificar-entrega --auditoria auditoria-aprovada.json --quadros PACOTE --cortes cortes.json`
   (alias `entregar`). Sem selo, selo reprovado, payoff ausente,
   contexto limpo não declarado, corte fora do selo ou **hash que não
   bate com o arquivo atual** => `ENTREGAR_RECUSADO`, exit != 0.
   Re-renderizou depois de auditar? O hash troca e a entrega para até
   reauditar os quadros novos. Não existe "aprovado de cabeça".

`auditor.py autoteste` prova a trava (selo válido aceita, hash trocado
recusa, sem payoff/contexto recusa) em pasta temporária, custo 0.

## Evidência medida, caixas do payoff e cascata (2026-12-31, v3)
Ideias adaptadas de repositórios externos auditados em
`pesquisa-repos-externos.md` (nada instalado, código nosso, custo 0):
1. Rubrica por defeito no prompt: anatomia, apoio/contato, escala,
   recorte, luz/cor, movimento, payoff e legibilidade de celular, cada
   um com "passa quando / reprova quando".
2. Portão 1 em 4 dimensões nomeadas contra a pose base: identidade,
   anatomia, recorte, regra fixa.
3. `caixas_payoff` obrigatório: caixa aproximada (0–1000) de cada prop
   central do payoff; aprovado sem caixa só declarando "sem prop de
   payoff". Validador e selo cobram.
4. Portão 2 caça também flicker, ghosting, salto de 1 quadro,
   legibilidade em largura de celular e safe-area 9:16.
5. `preparar` anexa evidência medida por corte: luminância média por
   quadro, diff perceptual entre os 3 quadros (% mudado + maior cluster
   em grade 8×16) e still de celular 360px com overlay de safe-area
   (topo 12%, inferior 22%, direita 12%). Sem Pillow, declara
   indisponível e o resto funciona igual.
6. Cascata: medida vermelha (salto de luminância > 40, diff > 65% dos
   pixels, luminância < 5 ou > 250) reprova antes do juiz; `selar`
   recusa aprovar corte com medida vermelha sem `explicacao_medida`, e
   `verificar-entrega` cobra caixas e explicação no selo.

Esquema antigo (prova de fogo v1, sem payoff/caixas) não valida mais, como
já não validava desde o payoff obrigatório; os achados históricos ficam
no relatório. `auditor.py autoteste` cobre selo/hash/payoff/caixas/
medidas/cascata. Commit no GitHub segue aguardando ok final do Fernando.

## Calibração bloqueante vs aviso (2026-12-31)
`auditor.py` v4 + prompt v3: grave bloqueia, media é aviso declarado que
sela com `aprovado: true` (campo `avisos` no selo, `bloqueantes: 0`).
Autoteste cobre aviso selando e grave recusando.

## Portão 1 medido (2026-12-31, v5)
`auditor.py auditar-folha sprite.png [...]` barra antes do olho humano,
custo 0: (1) **sombra de chão residual presa nos pés** — placa
bege/branca dessaturada na faixa inferior tocando borda lateral ou
larga demais (caso anjos G17); (2) **fragmento vazado de slot vizinho**
— componente alfa separado do corpo principal no corte da grade (caso
triângulo de camiseta no insert G16). Achado grave => exit 2,
`PORTAO1_RECUSADO`. Autoteste cobre limpo/placa/fragmento.
