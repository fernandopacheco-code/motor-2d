# Exemplos

Roteiros de cenas reais do Motor 2D, rodáveis de um clone limpo: os
PNGs e sidecars que cada roteiro referencia estão nesta pasta.

As imagens são **placeholders sintéticos** (formas chapadas estilo
papercraft desenhadas por código), não as pinturas de produção — essas
não ficam no repositório. Servem para conferir, renderizar e estudar o
formato sem nenhum arquivo externo.

| Exemplo | O que é |
| --- | --- |
| `cena-real-1/` | a ovelha cruza o caminho (96 quadros) |
| `cena-real-2/` | Fernando e a ovelha no campo (120 quadros) |
| `ovelha-episodio/` | Fernando acenando com três ovelhas (144 quadros) |

## Rodar

Da raiz do repositório (requer .NET 10; o render completo pede ffmpeg):

```
dotnet run --project src -- conferir exemplos/cena-real-1/roteiro.md
dotnet run --project src -- quadro exemplos/cena-real-1/roteiro.md 1 48 --saida quadro.png --largura 1080 --altura 1920
dotnet run --project src -- render exemplos/cena-real-1/roteiro.md --saida saida-cena-real-1
```

Troque `cena-real-1` pelo exemplo desejado. O `conferir` sai 0 nos três
(os avisos de deslize/gaze são do roteiro original, não erro).

## Regenerar os assets

```
python3 exemplos/gerar-assets.py
```

Gerador determinístico, custo 0, só biblioteca padrão do Python:
mesma entrada, mesmos pixels e mesmos bytes. Ele sobrescreve os PNGs,
os `.poses.json` (com `hashPng`) e os `.cenario.json` dos três
exemplos. Os fundos têm o tamanho exato do quadro (1080×1920); numa
cena com `- amostragem: area-borda` eles passam no conferir repetindo
o pixel da borda, enquanto `- amostragem: area` continua exigindo a
margem da pegada ao redor da janela.
