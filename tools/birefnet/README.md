# Extração de folha com BiRefNet

Ferramenta versionada do pipeline de assets (Etapa 4, achado A2 da auditoria:
a etapa mais frágil da produção não estava no repositório).

O BiRefNet roda local (CPU, sem nuvem) e produz só a **máscara** da folha.
Quem divide em poses, recorta com padding, calcula o pivô entre os pés e
grava o sidecar é o comando `extrair-folha` do Motor2D — a convenção de
assets tem uma fonte só:

- `retangulo` no sidecar = caixa da figura na folha, **sem** padding;
- PNG da pose = `retangulo + 2*pad` (pad padrão 6px, declarado no sidecar);
- `pivo` em coordenadas do PNG (com padding), entre os pés, na sola;
- `hashPng` = SHA-256 do PNG gravado no sidecar;
- o `conferir` do motor exige `img.W == ret.w + 2*pad` (e o mesmo em H) e
  confere o hash — asset trocado sem reextrair vira erro, não surpresa.

Sem máscara externa, `extrair-folha` usa alfa/cor do fundo da própria folha
(bom para folha com fundo chapado e figura bem separada do fundo). Com
BiRefNet, a máscara vem do modelo e a dilatação de 1px é guiada bloqueando a
cor do fundo, para não puxar o halo bege da folha. Nenhuma sombra é assada
no asset: sombra é do motor.

## Uso

```sh
pip install -r requirements.txt
python extrair_birefnet.py folha.png \
  --personagem miriam --poses m01,m02,m03 \
  --saida projeto/personagens/miriam \
  --modelo /caminho/BiRefNet_lite-ONNX-dynamic-model.onnx \
  --motor /caminho/Motor2D
```

- `--modelo` ou variável `MOTOR2D_BIREFNET_MODEL`: caminho do `.onnx`.
  Os pesos não vão no repositório; BiRefNet é MIT e os pesos vêm do projeto
  oficial. Nas Etapas 2–3 foi usado `BiRefNet_lite-ONNX-dynamic-model.onnx`.
- `--motor` ou variável `MOTOR2D_EXE`: executável do Motor2D.
- `--pad`, `--olhar`, `--postura`: repassados ao `extrair-folha`.

Saída em `--saida`: `folhas/<folha>.png` (cópia da folha bruta),
`poses/<codigo>.png` e `<personagem>.poses.json` (merge: poses existentes
que não estão no lote são preservadas).

Depois de extrair, rode `Motor2D conferir <projeto>` e
`Motor2D validar-poses <projeto>` — a folha bruta continua sendo conferida
nas 4 bordas (figura encostando na borda é acusada mesmo com padding).
