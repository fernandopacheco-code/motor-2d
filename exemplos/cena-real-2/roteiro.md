# Cena real 02 - Fernando e a ovelha no campo (prova de cena real do Motor 2D)

## Motor

- fps: 24
- quadro: 1080 1920
- origem: topo-esquerda
- eixo-y: baixo
- quadros: 120

## Elenco

- fernando
- ovelha

## Acervo

- fernando:acenando = personagens/fernando/poses/acenando.png
- ovelha:parada = personagens/ovelha/poses/parada.png

## Cena 1

- exposicao: twos
- duracao: 120q
- transicao: corte

### Camadas

- fundo: cenarios/campo/fundo.png parallax 100

### Camera

- modo: pan
- zoom: 1000
- 0q em 0 0 corte
- 118q em 0 0

### Trilha fernando

- ancora: pes
- 0q pose fernando:acenando em 680 1500 escala 80 rotacao -2 espelho nao corte
- 20q rotacao 2
- 40q rotacao -2
- 60q rotacao 2
- 80q rotacao -2
- 100q rotacao 1
- 112q rotacao -4

### Trilha ovelha

- ancora: pes
- 0q pose ovelha:parada em -150 1740 escala 92 rotacao 0 espelho nao corte
- 64q em 320 1740
- 80q rotacao -3
- 100q rotacao 0
