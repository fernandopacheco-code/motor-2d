# Motor 2D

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
- `## Acervo` — as poses (uma pintura por pose, com o pivô do pé gravado
  num arquivo `.poses.json` ao lado de cada personagem)
- `## Cena N` — camadas (cenário com parallax), câmera (travada, pan ou
  zoom em passos inteiros), trilhas de personagem com marcos
  (`0q pose jesus:ensinando em 540 1500 escala 90 rotacao 0`) e falas
  com marcas de boca

Regras duras do motor:

- exposição em *twos* por padrão (cada desenho dura 2 quadros)
- rotação só da pintura inteira, em volta do pivô do pé, entre −15° e +15°
- nada de nomes de peças do corpo (cabeça, braço…) nem malhas: pose é
  sempre a pintura inteira
- a conferência recusa roteiro com pose faltando, câmera fora do cenário,
  fala sem marca de boca ou total de quadros errado — nada renderiza com erro
- o render escreve a sequência de PNG primeiro e só fecha o MP4 no fim;
  se morrer no meio, retoma do último quadro válido

## Estrutura

- `src/` — o motor e a ferramenta de linha de comando
  (`conferir`, `render`, `gerar-fixture`, `testar`)
- `editor/` — o editor visual (WPF): prévia quadro a quadro, arrastar o
  personagem para criar marcos, marcar o pivô clicando na pintura,
  conferir e renderizar
- `prova/` — o relatório da prova de aceitação: 14 critérios medidos,
  todos verdes, incluindo o quadro decodificado do MP4 bit a bit igual
  ao PNG (por isso o take de prova sai em H.264 RGB sem perda)
- `exemplos/` — roteiros de cenas reais produzidas com o motor

As pinturas (poses e cenários) não ficam neste repositório; só o código
e os roteiros.

## Uso

```
Motor2D conferir episodio.md
Motor2D render episodio.md --saida saida --largura 1080 --altura 1920 --crf 18
```

Requer o .NET 10. O editor é `Motor2DEditor.exe` (Windows, WPF).

## Licença

MIT — veja `LICENSE`.
