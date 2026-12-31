#!/usr/bin/env python3
"""Gera os assets sinteticos dos exemplos do Motor 2D (custo 0, sem IA).

As pinturas reais nao ficam no repositorio; estes PNGs sao placeholders
desenhados por codigo (formas chapadas estilo papercraft) so para os
roteiros de exemplos/ rodarem de um clone limpo: conferir, quadro e
render funcionam sem nenhum arquivo externo.

Deterministico: mesma entrada -> mesmos pixels e mesmos bytes (PNG com
filtro 0 por linha, zlib nivel 9, sem timestamp). So biblioteca padrao.

Uso:  python3 exemplos/gerar-assets.py
Regenera PNGs, sidecars .poses.json (com hashPng) e .cenario.json de
cena-real-1, cena-real-2 e ovelha-episodio, sobrescrevendo os atuais.
"""
import hashlib
import json
import struct
import zlib
from pathlib import Path

RAIZ = Path(__file__).resolve().parent


# ---------------------------------------------------------------- PNG
def png_bytes(w, h, px):
    """px: bytearray RGBA w*h*4. PNG deterministico (sem tIME)."""
    linhas = bytearray()
    passo = w * 4
    for y in range(h):
        linhas.append(0)  # filtro None
        linhas += px[y * passo:(y + 1) * passo]

    def chunk(tipo, dados):
        c = struct.pack(">I", len(dados)) + tipo + dados
        return c + struct.pack(">I", zlib.crc32(tipo + dados) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)  # RGBA 8 bits
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr)
            + chunk(b"IDAT", zlib.compress(bytes(linhas), 9))
            + chunk(b"IEND", b""))


# ---------------------------------------------------------------- desenho
class Tela:
    def __init__(self, w, h):
        self.w, self.h = w, h
        self.px = bytearray(w * h * 4)

    def set(self, x, y, cor):
        if 0 <= x < self.w and 0 <= y < self.h:
            i = (y * self.w + x) * 4
            self.px[i:i + 4] = bytes(cor)

    def rect(self, x0, y0, x1, y1, cor):
        if len(cor) == 3:
            cor = tuple(cor) + (255,)
        x0, x1 = max(0, x0), min(self.w - 1, x1)
        if x1 < x0:
            return
        linha = bytes(cor) * (x1 - x0 + 1)
        for y in range(max(0, y0), min(self.h, y1 + 1)):
            i = (y * self.w + x0) * 4
            self.px[i:i + len(linha)] = linha

    def elipse(self, cx, cy, rx, ry, cor):
        import math
        for y in range(max(0, cy - ry), min(self.h - 1, cy + ry) + 1):
            dx = int(rx * math.sqrt(max(0.0, 1.0 - ((y - cy) / ry) ** 2)))
            self.rect(cx - dx, y, cx + dx, y, cor)

    def poligono(self, pontos, cor):
        ys = [p[1] for p in pontos]
        for y in range(max(0, min(ys)), min(self.h - 1, max(ys)) + 1):
            cruz = []
            for (x0, y0), (x1, y1) in zip(pontos, pontos[1:] + pontos[:1]):
                if y0 == y1:
                    continue
                if min(y0, y1) <= y < max(y0, y1):
                    cruz.append(x0 + (y - y0) * (x1 - x0) / (y1 - y0))
            cruz.sort()
            for a, b in zip(cruz[::2], cruz[1::2]):
                self.rect(int(a), y, int(b), y, cor)

    def traco(self, x0, y0, x1, y1, raio, cor):
        passos = max(abs(x1 - x0), abs(y1 - y0), 1)
        for i in range(passos + 1):
            self.elipse(round(x0 + (x1 - x0) * i / passos),
                        round(y0 + (y1 - y0) * i / passos), raio, raio, cor)

    def salpicos(self, seed, n, x0, y0, x1, y1, cor, tam=3):
        # pseudo-aleatorio por formula fixa: mesmo seed, mesmo desenho
        for i in range(n):
            v = (seed * 2654435761 + i * 40503) & 0xFFFFFFFF
            v ^= v >> 16
            v = (v * 2246822519) & 0xFFFFFFFF
            v ^= v >> 13
            x = x0 + v % max(1, x1 - x0)
            y = y0 + (v >> 11) % max(1, y1 - y0)
            self.rect(x, y, x + tam, y + tam, cor)


def fundo(seed, ceu_topo, ceu_base, colina, chao, caminho=True, arvore=False):
    """Cenario 1080x1920 (tamanho exato do quadro), opaco."""
    t = Tela(1080, 1920)
    # ceu em faixas chapadas (papercraft), horizonte em y=1180
    for y in range(1180):
        f = y // 118  # 10 faixas
        cor = tuple(round(ceu_topo[c] + (ceu_base[c] - ceu_topo[c]) * f / 9)
                    for c in range(3)) + (255,)
        t.rect(0, y, 1079, y, cor)
    t.elipse(850, 300, 110, 110, (246, 205, 110, 255))       # sol
    t.elipse(850, 300, 86, 86, (250, 222, 145, 255))
    for cx, cy, rx in [(220, 260, 150), (330, 230, 110), (620, 420, 130)]:
        t.elipse(cx, cy, rx, 46, (252, 248, 238, 255))        # nuvens
        t.elipse(cx + 60, cy - 34, rx * 2 // 3, 40, (252, 248, 238, 255))
    t.elipse(120, 1230, 620, 190, colina)                     # colinas
    t.elipse(980, 1250, 560, 210, colina)
    t.rect(0, 1180, 1079, 1919, chao)                         # chao
    t.elipse(540, 1960, 900, 260, tuple(min(255, c + 14) for c in chao[:3]) + (255,))
    if caminho:
        t.poligono([(430, 1180), (640, 1180), (900, 1920), (120, 1920)],
                   (214, 186, 140, 255))
        t.salpicos(seed, 260, 180, 1250, 880, 1900, (196, 166, 116, 255), 4)
    if arvore:
        t.rect(128, 760, 168, 1230, (110, 78, 52, 255))
        for cx, cy, r in [(148, 640, 190), (60, 740, 120), (240, 740, 125), (148, 520, 130)]:
            t.elipse(cx, cy, r, r * 3 // 4, (84, 138, 76, 255))
        t.salpicos(seed + 7, 90, 10, 430, 330, 820, (66, 116, 60, 255), 5)
    t.salpicos(seed + 1, 700, 0, 1220, 1075, 1915, (74, 128, 66, 255), 3)
    t.salpicos(seed + 2, 120, 0, 1300, 1075, 1915, (240, 228, 170, 255), 3)
    return t


def ovelha(la, sombra_la, mancha=None):
    """Ovelha inteira olhando pra direita, 560x440, pes em y=419."""
    t = Tela(560, 440)
    perna = (74, 62, 58, 255)
    for x in (150, 196, 348, 394):                            # pernas
        t.rect(x, 300, x + 26, 408, perna)
        t.rect(x - 3, 404, x + 32, 419, (48, 40, 38, 255))    # cascos
    for cx, cy, r in [(150, 210, 105), (260, 165, 125), (375, 195, 115),
                      (215, 265, 110), (330, 270, 105), (440, 250, 80)]:
        t.elipse(cx, cy, r, r * 4 // 5, la)                   # la (nuvem de circulos)
    for cx, cy, r in [(205, 150, 42), (320, 130, 46), (425, 180, 38), (150, 255, 40)]:
        t.elipse(cx, cy, r, r * 4 // 5, sombra_la)
    if mancha:
        t.elipse(285, 225, 52, 40, mancha)
    t.elipse(478, 168, 56, 66, (84, 70, 64, 255))             # cabeca
    t.elipse(438, 118, 34, 18, (84, 70, 64, 255))             # orelha
    t.elipse(495, 150, 13, 15, (255, 255, 255, 255))          # olho
    t.elipse(499, 152, 7, 8, (30, 26, 24, 255))
    t.elipse(522, 196, 10, 7, (52, 42, 40, 255))              # focinho
    t.elipse(66, 190, 34, 44, la)                             # rabo
    return t


def fernando():
    """Fernando acenando (braco direito levantado), 480x980, pes em y=959."""
    t = Tela(480, 980)
    pele = (196, 138, 102, 255)
    camisa = (38, 36, 40, 255)
    calca = (52, 66, 92, 255)
    t.rect(168, 600, 228, 920, calca)                         # pernas
    t.rect(252, 600, 312, 920, calca)
    t.rect(150, 916, 238, 959, (240, 238, 232, 255))          # tenis
    t.rect(242, 916, 330, 959, (240, 238, 232, 255))
    t.rect(150, 946, 238, 959, (200, 70, 50, 255))
    t.rect(242, 946, 330, 959, (200, 70, 50, 255))
    t.poligono([(150, 300), (330, 300), (322, 618), (158, 618)], camisa)  # torso
    t.elipse(240, 618, 82, 26, camisa)                        # barra curva
    t.rect(228, 380, 252, 560, (232, 164, 62, 255))           # faixa ambar da porta
    t.traco(160, 330, 104, 560, 30, camisa)                   # braco esquerdo
    t.elipse(100, 592, 26, 32, pele)                          # mao esquerda
    t.traco(322, 330, 398, 170, 30, camisa)                   # braco levantado
    t.elipse(406, 138, 28, 36, pele)                          # mao acenando
    for dx in (-18, 0, 18):
        t.traco(406 + dx, 118, 406 + dx * 2, 72, 9, pele)     # dedos
    t.rect(216, 252, 264, 312, pele)                          # pescoco
    t.elipse(240, 178, 78, 92, pele)                          # cabeca
    t.elipse(240, 104, 82, 52, (36, 30, 28, 255))             # cabelo
    t.rect(158, 96, 322, 128, (36, 30, 28, 255))
    for cx in (210, 270):
        t.elipse(cx, 182, 9, 11, (30, 26, 24, 255))           # olhos
    t.traco(218, 224, 262, 224, 6, (140, 84, 66, 255))        # sorriso
    return t


# ---------------------------------------------------------------- escrita
def grava(tela, caminho):
    caminho.parent.mkdir(parents=True, exist_ok=True)
    dados = png_bytes(tela.w, tela.h, tela.px)
    caminho.write_bytes(dados)
    return hashlib.sha256(dados).hexdigest()


def grava_json(obj, caminho):
    caminho.parent.mkdir(parents=True, exist_ok=True)
    caminho.write_text(json.dumps(obj, indent=2, ensure_ascii=False) + "\n",
                       encoding="utf-8")


def cenario(caminho_png):
    grava_json({"schema": 1, "horizonte": 1180,
                "walkablePoly": [[-400, 1180], [1480, 1180],
                                 [1480, 1920], [-400, 1920]]},
               caminho_png.with_suffix("").with_suffix(".cenario.json"))


def personagem(base, nome, pose, tela, pivo, postura, cabeca):
    png = base / "personagens" / nome / "poses" / (pose + ".png")
    hash_png = grava(tela, png)
    grava_json({"schema": 1, "personagem": nome, "poses": [{
        "nome": nome + ":" + pose,
        "retangulo": {"x": 0, "y": 0, "w": tela.w, "h": tela.h},
        "pad": 0, "pivo": {"x": pivo[0], "y": pivo[1]},
        "postura": postura, "gaze": "direita" if postura == "quadrupede" else "frente",
        "facing": "direita" if postura == "quadrupede" else "frente",
        "canFlip": False, "cabeca": cabeca, "hashPng": hash_png}]},
        base / "personagens" / nome / (nome + ".poses.json"))


def main():
    creme, creme_s = (244, 238, 226, 255), (226, 216, 198, 255)
    ovelhas = {
        "ovelha": ovelha(creme, creme_s),
        "ovelha2": ovelha((236, 228, 214, 255), (214, 202, 182, 255),
                          mancha=(198, 182, 158, 255)),
        "ovelha3": ovelha((250, 244, 232, 255), (232, 222, 204, 255),
                          mancha=(220, 206, 182, 255)),
    }
    cab_ovelha = {"x": 420, "y": 96, "w": 116, "h": 140}
    cab_fernando = {"x": 158, "y": 52, "w": 164, "h": 220}

    # cena-real-1: a ovelha cruza o caminho
    base = RAIZ / "cena-real-1"
    fundo_png = base / "cenarios" / "cena01" / "fundo.png"
    grava(fundo(11, (126, 178, 220), (214, 232, 240), (112, 162, 96),
                (96, 150, 82), caminho=True), fundo_png)
    cenario(fundo_png)
    personagem(base, "ovelha", "parada", ovelhas["ovelha"], (280, 419),
               "quadrupede", cab_ovelha)

    # cena-real-2 e ovelha-episodio: campo com arvore
    for nome_base, elenco in [("cena-real-2", ["fernando", "ovelha"]),
                              ("ovelha-episodio",
                               ["fernando", "ovelha", "ovelha2", "ovelha3"])]:
        base = RAIZ / nome_base
        fundo_png = base / "cenarios" / "campo" / "fundo.png"
        grava(fundo(23, (116, 170, 216), (206, 228, 238), (104, 156, 90),
                    (88, 144, 78), caminho=False, arvore=True), fundo_png)
        cenario(fundo_png)
        for quem in elenco:
            if quem == "fernando":
                personagem(base, quem, "acenando", fernando(), (240, 959),
                           "em-pe", cab_fernando)
            else:
                personagem(base, quem, "parada", ovelhas[quem], (280, 419),
                           "quadrupede", cab_ovelha)
    print("assets dos exemplos gerados em", RAIZ)


if __name__ == "__main__":
    main()
