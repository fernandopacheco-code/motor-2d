#!/usr/bin/env python3
"""Extracao de folha de poses com mascara BiRefNet (local, sem nuvem).

Consolidacao do pipeline usado nas Etapas 2-3 da Ovelha (antes espalhado em
scripts soltos fora do repositorio). O BiRefNet so produz a mascara da folha;
a divisao em poses, o recorte com padding, o pivo entre os pes e o sidecar
com pad/hashPng sao do comando `extrair-folha` do proprio Motor2D, para a
convencao de assets ter uma fonte so.

Uso:
  python extrair_birefnet.py folha.png --personagem miriam --poses m01,m02 \
      --saida projeto/personagens/miriam --modelo BiRefNet_lite-ONNX-dynamic-model.onnx

O modelo nao vai no repositorio (pesos grandes). Aponte --modelo ou a
variavel MOTOR2D_BIREFNET_MODEL para o .onnx local. BiRefNet e MIT; os pesos
vem do projeto oficial. Nas Etapas 2-3 foi usado
BiRefNet_lite-ONNX-dynamic-model.onnx (~180 MB).

Requisitos: numpy, Pillow, scipy, onnxruntime (ver requirements.txt).
"""
import argparse
import os
import subprocess
import sys
import tempfile

import numpy as np
from PIL import Image
from scipy import ndimage


def inferir(session, rgb, lado_maior=1536):
    """rgb HxWx3 uint8 -> probabilidade de figura HxW float 0..1."""
    h, w = rgb.shape[:2]
    escala = lado_maior / max(w, h)
    # o grafo exige lados multiplos de 64 (concat dos downsamples quebra fora disso)
    size = (max(64, round(w * escala / 64) * 64), max(64, round(h * escala / 64) * 64))
    im = Image.fromarray(rgb).resize(size, Image.BILINEAR)
    x = np.asarray(im).astype(np.float32) / 255.0
    mean = np.array([0.485, 0.456, 0.406], np.float32)
    std = np.array([0.229, 0.224, 0.225], np.float32)
    x = ((x - mean) / std).transpose(2, 0, 1)[None]
    nome_entrada = session.get_inputs()[0].name
    y = np.squeeze(session.run(None, {nome_entrada: x})[0]).astype(np.float32)
    p = 1 / (1 + np.exp(-y))
    p = np.asarray(
        Image.fromarray((p * 255).astype(np.uint8)).resize((w, h), Image.BILINEAR)
    ).astype(np.float32) / 255
    return p


def cor_fundo(rgb):
    """Cor de fundo = mediana dos cantos da folha."""
    h, w = rgb.shape[:2]
    s = max(8, min(24, h // 8, w // 8))
    cantos = np.concatenate([
        rgb[:s, :s].reshape(-1, 3), rgb[:s, -s:].reshape(-1, 3),
        rgb[-s:, :s].reshape(-1, 3), rgb[-s:, -s:].reshape(-1, 3),
    ])
    return np.median(cantos, axis=0)


def mascara_guiada(rgb, p, limiar=0.5):
    """Binariza + dilatacao de 1px guiada: pixel novo so entra se a cor dele
    nao for a cor do fundo (bloqueia o halo bege da folha, regra da Etapa 3).
    Sem sombra assada: sombra e do motor (groundShadow), nao do asset."""
    m = p >= limiar
    fundo = cor_fundo(rgb)
    dist = np.sqrt(((rgb.astype(np.float32) - fundo) ** 2).sum(axis=2))
    nao_fundo = dist > 42
    dil = ndimage.binary_dilation(m, structure=np.ones((3, 3), bool))
    return m | (dil & nao_fundo)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("folha")
    ap.add_argument("--personagem", required=True)
    ap.add_argument("--poses", required=True, help="codigos separados por virgula, na ordem esquerda->direita")
    ap.add_argument("--saida", required=True, help="pasta do personagem (recebe folhas/, poses/ e o sidecar)")
    ap.add_argument("--modelo", default=os.environ.get("MOTOR2D_BIREFNET_MODEL"))
    ap.add_argument("--motor", default=os.environ.get("MOTOR2D_EXE", "Motor2D"),
                    help="executavel do Motor2D (padrao: MOTOR2D_EXE ou Motor2D no PATH)")
    ap.add_argument("--pad", type=int, default=6)
    ap.add_argument("--olhar", default=None)
    ap.add_argument("--postura", default=None)
    ap.add_argument("--sem-sombra", action="store_true",
                    help="zera o veu de alfa<=80 (sombra assada) na ingestao")
    ap.add_argument("--permitir-borda", action="store_true",
                    help="assume figura encostando na borda da folha (padrao: recusa)")
    args = ap.parse_args()

    if not args.modelo or not os.path.isfile(args.modelo):
        sys.exit("ERRO: modelo BiRefNet nao encontrado; use --modelo ou MOTOR2D_BIREFNET_MODEL")
    if not os.path.isfile(args.folha):
        sys.exit("ERRO: folha nao encontrada: " + args.folha)

    import onnxruntime as ort

    rgb = np.asarray(Image.open(args.folha).convert("RGB"))
    so = ort.SessionOptions()
    so.intra_op_num_threads = 2
    so.inter_op_num_threads = 1
    so.enable_cpu_mem_arena = False
    so.enable_mem_pattern = False
    session = ort.InferenceSession(args.modelo, so, providers=["CPUExecutionProvider"])
    p = inferir(session, rgb)
    mascara = mascara_guiada(rgb, p)

    with tempfile.TemporaryDirectory() as tmp:
        mascara_path = os.path.join(tmp, "mascara.png")
        # RGB: o decodificador PNG do motor nao le grayscale (color type 0)
        Image.fromarray((mascara * 255).astype(np.uint8)).convert("RGB").save(mascara_path)
        cmd = [args.motor, "extrair-folha", args.folha,
               "--personagem", args.personagem,
               "--poses", args.poses,
               "--saida", args.saida,
               "--pad", str(args.pad),
               "--mascara", mascara_path]
        if args.olhar:
            cmd += ["--olhar", args.olhar]
        if args.postura:
            cmd += ["--postura", args.postura]
        if args.sem_sombra:
            cmd += ["--sem-sombra"]
        if args.permitir_borda:
            cmd += ["--permitir-borda"]
        print("+", " ".join(cmd))
        return subprocess.call(cmd)


if __name__ == "__main__":
    sys.exit(main())
