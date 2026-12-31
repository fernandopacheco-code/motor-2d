#!/usr/bin/env python3
"""auditor-visual v5 — prepara pacote, valida saida e TRAVA a entrega por hash.

A leitura visual e do agente (visao sobre os quadros), seguindo
prompt-auditor.md, sempre em contexto limpo (isolamento anti-vies).
Este script monta o pacote (3 quadros limpos por corte), impoe o esquema
+ payoff narrativo + trava de cota na saida e fecha a entrega:

- selar: resultado aprovado + pacote -> auditoria-aprovada.json com
  sha256 de cada quadro amostrado e contexto_limpo declarado.
- verificar-entrega (alias entregar): recusa (exit != 0) sem
  auditoria-aprovada.json valido, com hash trocado, corte reprovado,
  payoff ausente ou contexto limpo nao declarado. Quadro re-renderizado
  depois da auditoria NAO entra: o hash nao bate e a entrega para.
- autoteste: prova selar/verificar/tamper em pasta temporaria.

Evidencia medida (ideias adaptadas de repos externos auditados em
pesquisa-repos-externos.md, codigo nosso, nada instalado): preparar
calcula luminancia media por quadro, diff perceptual entre os 3 quadros
(% mudado + maior cluster em grade 8x16) e still em largura de celular
(360px) com overlay de safe-area 9:16. Cascata: medida vermelha
(salto de luminancia, diff extremo, quadro quebrado) reprova antes do
juiz; selar recusa aprovar corte com medida vermelha sem
explicacao_medida. caixas_payoff obrigatorio no resultado.

Calibracao de severidade (Fernando, 2026-12-31): bloqueante = grave
(geometria quebrada, objeto flutuando, prop duplicado, salto lateral,
alvo do payoff na faixa de UI); aviso = media/cosmetico. So bloqueante
impede a aprovacao apos 1 passada de polimento; avisos media podem selar
com aprovado:true, declarados no selo (campo avisos). Grave nunca aprova.

Custo 0, stdlib + Pillow se disponivel (sem Pillow, evidencias vem
declaradas indisponiveis e o resto funciona igual).
"""
import argparse, hashlib, json, shutil, sys, tempfile
from datetime import datetime, timezone
from pathlib import Path

SEVERIDADES = {"grave", "media", "leve"}
PALAVRAS_GERACAO = ("gerar imagem", "geracao nova", "nova geracao",
                    "regenerar", "gerar folha", "gerar pose")
CAMPOS = ("aprovado", "corte", "severidade", "problema",
          "correcao_custo_zero", "payoff_narrativo", "caixas_payoff")
# Limiares da cascata (medida vermelha)
SALTO_LUMINANCIA_MAX = 40.0   # media 0-255 entre quadros vizinhos do corte
DIFF_EXTREMO_PCT = 65.0       # % de pixels mudados entre inicio/meio/fim
LUMINANCIA_MIN, LUMINANCIA_MAX = 5.0, 250.0  # fora disso: quadro quebrado

def sha256_arquivo(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for bloco in iter(lambda: f.read(65536), b""):
            h.update(bloco)
    return h.hexdigest()

def _carregar_rgb(path, largura_max=540):
    """RGB reduzido pra medida rapida; None se Pillow/arquivo nao der."""
    try:
        from PIL import Image
    except ImportError:
        return None
    try:
        im = Image.open(path).convert("RGB")
    except Exception:
        return None
    if im.width > largura_max:
        im = im.resize((largura_max, max(1, round(im.height * largura_max / im.width))))
    return im

def _luminancia_media(im):
    px = list(im.getdata())
    return round(sum(0.2126*r + 0.7152*g + 0.0722*b for r, g, b in px) / len(px), 2)

def _diff_perceptual(a, b):
    """% de pixels com delta perceptual (ponderado) > limiar + maior
    cluster numa grade 8x16 (celula com mais mudanca, posicao 0-1000)."""
    if a.size != b.size:
        b = b.resize(a.size)
    w, h = a.size
    pa, pb = list(a.getdata()), list(b.getdata())
    cols, rows = 8, 16
    grade = [0] * (cols * rows); tam = [0] * (cols * rows)
    mudados = 0
    for i, ((r1, g1, b1), (r2, g2, b2)) in enumerate(zip(pa, pb)):
        delta = 0.2126*abs(r1-r2) + 0.7152*abs(g1-g2) + 0.0722*abs(b1-b2)
        cel = min(rows-1, (i // w) * rows // h) * cols + min(cols-1, (i % w) * cols // w)
        tam[cel] += 1
        if delta > 24:
            mudados += 1; grade[cel] += 1
    maior = max(range(len(grade)), key=lambda c: grade[c] / max(1, tam[c]))
    return {"pct_mudado": round(100.0 * mudados / len(pa), 2),
            "maior_cluster": {"x": round(1000 * (maior % cols) / cols),
                              "y": round(1000 * (maior // cols) / rows),
                              "pct_da_celula": round(100.0 * grade[maior] / max(1, tam[maior]), 2)}}

def _still_celular(origem, destino):
    """Still em largura de celular (360px) com overlay de safe-area 9:16:
    topo 12%, faixa inferior 22% e coluna direita 12% (UI Reels/TikTok)."""
    try:
        from PIL import Image, ImageDraw
    except ImportError:
        return False
    try:
        im = Image.open(origem).convert("RGB")
    except Exception:
        return False
    im = im.resize((360, max(1, round(im.height * 360 / im.width))))
    w, h = im.size
    overlay = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(overlay)
    vermelho = (255, 40, 40, 90)
    d.rectangle([0, 0, w, round(h * 0.12)], fill=vermelho)
    d.rectangle([0, round(h * 0.78), w, h], fill=vermelho)
    d.rectangle([round(w * 0.88), 0, w, h], fill=vermelho)
    Image.alpha_composite(im.convert("RGBA"), overlay).convert("RGB").save(destino)
    return True

def evidencias_corte(amostra, saida, corte):
    """Medidas deterministas do corte + cascata (medida vermelha)."""
    imagens = [_carregar_rgb(q) for q in amostra]
    if any(im is None for im in imagens):
        return {"disponivel": False,
                "motivo": "Pillow ausente ou quadro nao e imagem legivel",
                "medida_vermelha": False, "motivos_vermelha": []}
    rotulos = ["inicio", "meio", "fim"]
    luminancias = {r: _luminancia_media(im) for r, im in zip(rotulos, imagens)}
    diffs = {"inicio_meio": _diff_perceptual(imagens[0], imagens[1]),
             "meio_fim": _diff_perceptual(imagens[1], imagens[2])}
    motivos = []
    for r, lum in luminancias.items():
        if lum < LUMINANCIA_MIN or lum > LUMINANCIA_MAX:
            motivos.append(f"quadro {r} com luminancia {lum} (quebrado/flash)")
    for par in ("inicio_meio", "meio_fim"):
        a, b = par.split("_")
        salto = abs(luminancias[b] - luminancias[a])
        if salto > SALTO_LUMINANCIA_MAX:
            motivos.append(f"salto de luminancia {a}->{b}: {round(salto,1)}")
        if diffs[par]["pct_mudado"] > DIFF_EXTREMO_PCT:
            motivos.append(f"diff extremo {a}->{b}: {diffs[par]['pct_mudado']}% dos pixels")
    still = f"{corte}-celular.png"
    tem_still = _still_celular(amostra[1], saida / still)
    return {"disponivel": True, "luminancia_media": luminancias,
            "diff_perceptual": diffs,
            "still_celular": still if tem_still else None,
            "safe_area": "topo 12%, inferior 22%, direita 12% (overlay vermelho)",
            "medida_vermelha": bool(motivos), "motivos_vermelha": motivos}


def preparar(args):
    cortes = json.loads(Path(args.cortes).read_text(encoding="utf-8"))
    quadros = Path(args.quadros); saida = Path(args.saida)
    saida.mkdir(parents=True, exist_ok=True)
    pacote = {"portao": args.portao, "cortes": []}
    for c in cortes:
        arquivos = sorted(quadros.glob(c["padrao"]))
        if len(arquivos) < 3:
            sys.exit(f"corte {c['corte']}: so {len(arquivos)} quadros, preciso de 3")
        amostra = [arquivos[0], arquivos[len(arquivos)//2], arquivos[-1]]
        nomes = []
        hashes = {}
        for i, q in enumerate(amostra):
            destino = saida / f"{c['corte']}-{['inicio','meio','fim'][i]}{q.suffix}"
            shutil.copy(q, destino); nomes.append(destino.name)
            hashes[destino.name] = sha256_arquivo(destino)
        pacote["cortes"].append({"corte": c["corte"],
            "descricao_narrativa": c.get("descricao_narrativa", ""),
            "resumo_cena": c.get("resumo_cena", {}), "quadros": nomes,
            "hashes": hashes,
            "medidas": evidencias_corte(amostra, saida, c["corte"])})
    (saida / "pacote-auditoria.json").write_text(
        json.dumps(pacote, ensure_ascii=False, indent=2), encoding="utf-8")
    prompt = Path(__file__).with_name("prompt-auditor.md").read_text(encoding="utf-8")
    (saida / "prompt.md").write_text(prompt, encoding="utf-8")
    print(f"pacote pronto: {len(pacote['cortes'])} cortes x 3 quadros em {saida}")

def erros_resultado(dados):
    """Esquema + severidade + payoff obrigatorio + trava de cota."""
    if isinstance(dados, dict): dados = [dados]
    erros = []
    for i, d in enumerate(dados):
        for campo in CAMPOS:
            if campo not in d: erros.append(f"item {i}: falta '{campo}'")
        if d.get("severidade") not in SEVERIDADES:
            erros.append(f"item {i}: severidade invalida {d.get('severidade')!r}")
        sev = d.get("severidade")
        bloq = d.get("bloqueante")
        if bloq is not None and not isinstance(bloq, bool):
            erros.append(f"item {i}: bloqueante deve ser true/false")
        if sev == "grave":
            if d.get("aprovado"):
                erros.append(f"item {i}: grave (bloqueante) nao pode aprovar")
            if bloq is False:
                erros.append(f"item {i}: grave e sempre bloqueante=true")
        if sev in ("media", "leve") and bloq is True:
            erros.append(f"item {i}: {sev} e aviso (bloqueante=false); "
                         "se impede a entrega, classifique grave")
        if not str(d.get("payoff_narrativo", "")).strip():
            erros.append(f"item {i} ({d.get('corte', '?')}): payoff_narrativo vazio - "
                         "todo corte declara o que o espectador entende/sente e se isso esta visivel nos quadros")
        caixas = d.get("caixas_payoff")
        if caixas is not None:
            if not isinstance(caixas, list):
                erros.append(f"item {i}: caixas_payoff deve ser lista")
            else:
                for j, cx in enumerate(caixas):
                    if not isinstance(cx, dict) or not str(cx.get("prop", "")).strip() \
                            or cx.get("quadro") not in ("inicio", "meio", "fim"):
                        erros.append(f"item {i} caixa {j}: precisa prop e quadro inicio/meio/fim")
                        continue
                    for campo in ("x", "y", "largura", "altura"):
                        v = cx.get(campo)
                        if not isinstance(v, (int, float)) or not (0 <= v <= 1000):
                            erros.append(f"item {i} caixa {j}: {campo} fora de 0-1000 ({v!r})")
                if d.get("aprovado") and not caixas and \
                        "sem prop de payoff" not in str(d.get("payoff_narrativo", "")).lower():
                    erros.append(f"item {i} ({d.get('corte', '?')}): aprovado sem caixas_payoff "
                                 "e sem declarar 'sem prop de payoff' no payoff_narrativo")
        corr = str(d.get("correcao_custo_zero", "")).lower()
        for neg in ("sem gerar imagem nova", "sem gerar", "nao gerar",
                    "não gerar", "sem geracao nova", "sem geração nova"):
            corr = corr.replace(neg, "")
        if any(p in corr for p in PALAVRAS_GERACAO) and "parar" not in corr:
            erros.append(f"item {i}: TRAVA DE COTA - correcao pede geracao sem parar/pedir autorizacao")
    return dados, erros

def validar(args):
    dados = json.loads(Path(args.resultado).read_text(encoding="utf-8"))
    dados, erros = erros_resultado(dados)
    if erros:
        print("JSON INVALIDO:"); [print(" -", e) for e in erros]; sys.exit(1)
    reprovados = [d for d in dados if not d["aprovado"]]
    bloqueantes = [d for d in dados if d.get("severidade") == "grave"]
    avisos = [d for d in dados if d.get("severidade") == "media"]
    print(f"JSON valido: {len(dados)} itens, {len(bloqueantes)} bloqueantes, "
          f"{len(avisos)} avisos media, {len(reprovados)} reprovados, "
          f"portao {'APROVADO' if not bloqueantes and not reprovados else 'REPROVADO'}")

def selar(args):
    """Fecha a auditoria aprovada num selo com hashes. Recusa selar
    reprovado, sem payoff, sem contexto limpo declarado ou com quadro
    trocado desde o preparar."""
    if not args.contexto_limpo:
        sys.exit("SELAR RECUSADO: declare --contexto-limpo (auditoria em chamada/"
                 "sub-agente isolado, so quadros + prompt + descricao do corte). "
                 "Sem isolamento nao ha selo.")
    dados = json.loads(Path(args.resultado).read_text(encoding="utf-8"))
    dados, erros = erros_resultado(dados)
    if erros:
        print("SELAR RECUSADO: resultado invalido:")
        [print(" -", e) for e in erros]; sys.exit(1)
    reprovados = [d["corte"] for d in dados if not d["aprovado"]]
    if reprovados:
        sys.exit(f"SELAR RECUSADO: cortes reprovados nao selam: {', '.join(reprovados)}")
    pacote = json.loads(Path(args.pacote).read_text(encoding="utf-8"))
    quadros_dir = Path(args.quadros)
    por_corte = {d["corte"]: d for d in dados}
    cortes_selo = []
    for c in pacote.get("cortes", []):
        nome = c["corte"]
        if nome not in por_corte:
            sys.exit(f"SELAR RECUSADO: corte {nome} do pacote sem resultado do auditor")
        itens = []
        for nome_arq in c.get("quadros", []):
            arq = quadros_dir / nome_arq
            if not arq.is_file():
                sys.exit(f"SELAR RECUSADO: quadro amostrado sumiu: {arq}")
            atual = sha256_arquivo(arq)
            esperado = (c.get("hashes") or {}).get(nome_arq)
            if esperado and esperado != atual:
                sys.exit(f"SELAR RECUSADO: quadro {nome_arq} mudou desde o preparar "
                         "(hash nao bate); reaudite os quadros atuais")
            itens.append({"arquivo": nome_arq, "sha256": atual})
        if not itens:
            sys.exit(f"SELAR RECUSADO: corte {nome} sem quadros amostrados no pacote")
        d = por_corte[nome]
        medidas = c.get("medidas") or {}
        if medidas.get("medida_vermelha") and \
                not str(d.get("explicacao_medida", "")).strip():
            sys.exit(f"SELAR RECUSADO: corte {nome} com medida vermelha "
                     f"({'; '.join(medidas.get('motivos_vermelha', []))}) aprovado sem "
                     "explicacao_medida - cascata: medida reprova antes do juiz")
        cortes_selo.append({"corte": nome, "aprovado": True,
                            "severidade": d["severidade"],
                            "bloqueante": False,
                            "aviso": d["severidade"] == "media",
                            "problema": d.get("problema", ""),
                            "payoff_narrativo": d["payoff_narrativo"],
                            "caixas_payoff": d.get("caixas_payoff", []),
                            "explicacao_medida": d.get("explicacao_medida", ""),
                            "medida_vermelha": bool(medidas.get("medida_vermelha")),
                            "quadros": itens})
    if not cortes_selo:
        sys.exit("SELAR RECUSADO: pacote sem cortes")
    avisos_selo = [{"corte": c["corte"], "severidade": c["severidade"],
                    "problema": c["problema"]}
                   for c in cortes_selo if c["aviso"]]
    selo = {"versao": 2, "aprovado": True, "contexto_limpo": True,
            "bloqueantes": 0, "avisos": avisos_selo,
            "portao": pacote.get("portao", "auditar-cenas"),
            "gerado_em": datetime.now(timezone.utc).isoformat(),
            "cortes": cortes_selo}
    Path(args.saida).write_text(json.dumps(selo, ensure_ascii=False, indent=2),
                                 encoding="utf-8")
    total = sum(len(c["quadros"]) for c in cortes_selo)
    print(f"SELO_OK {args.saida}: {len(cortes_selo)} cortes aprovados, "
          f"0 bloqueantes, {len(avisos_selo)} avisos media declarados, "
          f"{total} quadros com sha256, contexto limpo declarado")

def verificar_entrega(args):
    """Bloqueio hard de entrega: sem selo valido com hashes batendo nos
    arquivos atuais, nao entrega (exit != 0)."""
    motivos = []
    caminho = Path(args.auditoria)
    if not caminho.is_file():
        print(f"ENTREGAR_RECUSADO: sem {args.auditoria} (rode a auditoria em "
              "contexto limpo e sele com auditor.py selar)")
        sys.exit(2)
    try:
        selo = json.loads(caminho.read_text(encoding="utf-8"))
    except Exception as e:
        print(f"ENTREGAR_RECUSADO: auditoria ilegivel: {e}"); sys.exit(2)
    if selo.get("aprovado") is not True:
        motivos.append("selo sem aprovado:true")
    if selo.get("contexto_limpo") is not True:
        motivos.append("contexto limpo nao declarado (isolamento obrigatorio)")
    cortes = selo.get("cortes") or []
    if not cortes:
        motivos.append("selo sem cortes")
    quadros_dir = Path(args.quadros)
    for c in cortes:
        nome = c.get("corte", "?")
        if c.get("aprovado") is not True:
            motivos.append(f"corte {nome} nao aprovado no selo")
        if c.get("bloqueante") is True or c.get("severidade") == "grave":
            motivos.append(f"corte {nome} bloqueante/grave no selo nao entrega")
        if not str(c.get("payoff_narrativo", "")).strip():
            motivos.append(f"corte {nome} sem payoff_narrativo")
        if "caixas_payoff" not in c:
            motivos.append(f"corte {nome} sem caixas_payoff no selo (esquema v3)")
        if c.get("medida_vermelha") and not str(c.get("explicacao_medida", "")).strip():
            motivos.append(f"corte {nome} com medida vermelha sem explicacao_medida")
        if not c.get("quadros"):
            motivos.append(f"corte {nome} sem quadros amostrados no selo")
        for q in c.get("quadros", []):
            arq = quadros_dir / q.get("arquivo", "")
            if not arq.is_file():
                motivos.append(f"quadro {q.get('arquivo')} do corte {nome} nao existe mais")
            elif sha256_arquivo(arq) != q.get("sha256"):
                motivos.append(f"hash trocado: {q.get('arquivo')} (corte {nome}) mudou "
                               "depois da auditoria; reaudite antes de entregar")
    if args.cortes:
        esperados = [c["corte"] for c in
                     json.loads(Path(args.cortes).read_text(encoding="utf-8"))]
        selados = {c.get("corte") for c in cortes}
        for nome in esperados:
            if nome not in selados:
                motivos.append(f"corte {nome} fora do selo (nao auditado)")
    if motivos:
        print("ENTREGAR_RECUSADO:")
        [print(" -", m) for m in motivos]
        sys.exit(2)
    total = sum(len(c["quadros"]) for c in cortes)
    n_avisos = len(selo.get("avisos") or [])
    print(f"ENTREGAR_OK: {len(cortes)} cortes aprovados, 0 bloqueantes, "
          f"{n_avisos} avisos media declarados, {total} hashes batendo, "
          "payoff e contexto limpo declarados")

def auditar_folha_arquivo(path):
    """Portao 1 medido (Fernando, 2026-12-31): barra antes do olho humano
    (1) sombra de chao residual presa nos pes: placa bege/branca de baixa
    saturacao na faixa inferior tocando borda lateral ou larga demais;
    (2) fragmento vazado de slot vizinho: componente alfa separado do
    corpo principal (triangulo de camiseta do vizinho no corte da grade).
    Retorna lista de achados {tipo, severidade, detalhe}; vazio = limpo."""
    try:
        import numpy as np
        from PIL import Image
    except ImportError:
        return [{"tipo": "indisponivel", "severidade": "leve",
                 "detalhe": "numpy/Pillow ausente; checagem medida nao rodou"}]
    a = np.array(Image.open(path).convert("RGBA"))
    h, w = a.shape[:2]; alpha = a[:, :, 3] > 20
    achados = []
    if alpha.sum() == 0:
        return [{"tipo": "vazio", "severidade": "grave", "detalhe": "sprite sem alfa"}]
    # componentes alfa (BFS vetorizado por rotulacao iterativa simples)
    rot = np.zeros((h, w), dtype=np.int32); atual = 0
    ys, xs = np.where(alpha)
    # usa scipy se houver; senao flood fill com pilha
    try:
        from scipy import ndimage
        rot, atual = ndimage.label(alpha)
    except ImportError:
        for y0, x0 in zip(ys.tolist(), xs.tolist()):
            if rot[y0, x0]: continue
            atual += 1; pilha = [(y0, x0)]; rot[y0, x0] = atual
            while pilha:
                y, x = pilha.pop()
                for dy, dx in ((1,0),(-1,0),(0,1),(0,-1)):
                    ny, nx = y+dy, x+dx
                    if 0 <= ny < h and 0 <= nx < w and alpha[ny, nx] and not rot[ny, nx]:
                        rot[ny, nx] = atual; pilha.append((ny, nx))
    tamanhos = [(rot == i).sum() for i in range(1, atual + 1)]
    principal = int(np.argmax(tamanhos)) + 1
    for i, tam in enumerate(tamanhos, 1):
        if i == principal or tam < max(150, 0.001 * alpha.sum()):
            continue
        yy, xx = np.where(rot == i)
        # pe desconectado pela limpeza fica dentro da caixa do corpo;
        # vazamento de slot vizinho encosta na borda lateral do corte
        lateral = xx.min() <= 2 or xx.max() >= w - 3
        achados.append({"tipo": "fragmento_vazado_slot_vizinho",
                        "severidade": "grave" if lateral else "leve",
                        "detalhe": f"componente separado {tam}px em "
                                   f"x{xx.min()}-{xx.max()} y{yy.min()}-{yy.max()}"})
    # sombra de chao residual: faixa inferior 10%, bege/branco dessaturado
    rgb = a[:, :, :3].astype(int)
    placa = alpha & ((rgb.max(2) - rgb.min(2)) < 85) & (rgb.min(2) > 110)
    placa[:int(h * 0.90), :] = False
    # placa e UM componente largo; bracos tatuados/pe sao componentes
    # separados e estreitos na mesma faixa (falso positivo do busto G16)
    try:
        from scipy import ndimage as _ndi
        rot_p, n_p = _ndi.label(placa)
    except ImportError:
        rot_p, n_p = (placa.astype(int), 1)
    for i in range(1, n_p + 1):
        yy, xx = np.where(rot_p == i)
        if len(xx) < max(300, 0.004 * alpha.sum()):
            continue
        larga = (xx.max() - xx.min()) > 0.45 * w
        borda = xx.min() <= 2 or xx.max() >= w - 3
        if larga or (borda and (xx.max() - xx.min()) > 0.25 * w):
            achados.append({"tipo": "sombra_chao_residual_pes",
                            "severidade": "grave",
                            "detalhe": f"placa bege {len(xx)}px em "
                                       f"x{xx.min()}-{xx.max()} y{yy.min()}-{yy.max()}"})
    return achados

def auditar_folha(args):
    """CLI Portao 1: auditar-folha arquivo.png [...] -> JSON + exit."""
    saida = {}; bloqueantes = 0
    for f in args.arquivos:
        achados = auditar_folha_arquivo(f)
        saida[f] = achados
        bloqueantes += sum(1 for x in achados if x["severidade"] == "grave")
    print(json.dumps(saida, ensure_ascii=False, indent=2))
    if bloqueantes:
        print(f"PORTAO1_RECUSADO: {bloqueantes} achado(s) grave(s)")
        sys.exit(2)
    print("PORTAO1_OK: sem sombra de chao residual nem fragmento vazado")


def autoteste(args):
    """Prova da trava: selo valido aceita; hash trocado, sem payoff e sem
    contexto limpo recusam. Roda em pasta temporaria, custo 0."""
    falhas = []
    def espera(nome, cond):
        print(("PASSOU " if cond else "FALHOU ") + nome)
        if not cond: falhas.append(nome)
    with tempfile.TemporaryDirectory() as td:
        base = Path(td)
        quadros = base / "quadros"; quadros.mkdir()
        for i in range(3):
            (quadros / f"cena1-{i:03d}.png").write_bytes(b"PNG-SINTETICO-" + bytes([i]) * 64)
        (base / "cortes.json").write_text(json.dumps(
            [{"corte": "corte-1", "padrao": "cena1-*.png",
              "descricao_narrativa": "candeia acende"}]), encoding="utf-8")
        pacote_dir = base / "pacote"
        preparar(argparse.Namespace(cortes=str(base / "cortes.json"),
                                    quadros=str(quadros), saida=str(pacote_dir),
                                    portao="auditar-cenas"))
        resultado = [{"aprovado": True, "corte": "corte-1", "severidade": "leve",
                      "problema": "nenhum defeito visivel",
                      "correcao_custo_zero": "nenhuma",
                      "payoff_narrativo": "a luz acende e a busca comeca; visivel nos 3 quadros",
                      "caixas_payoff": [{"prop": "candeia", "quadro": "meio",
                                         "x": 400, "y": 500, "largura": 200, "altura": 120}]}]
        (base / "resultado.json").write_text(json.dumps(resultado), encoding="utf-8")
        selo = base / "auditoria-aprovada.json"
        selar(argparse.Namespace(resultado=str(base / "resultado.json"),
                                 pacote=str(pacote_dir / "pacote-auditoria.json"),
                                 quadros=str(pacote_dir), saida=str(selo),
                                 contexto_limpo=True))
        espera("selo gerado", selo.is_file())
        def verifica(quadros_dir):
            try:
                verificar_entrega(argparse.Namespace(
                    auditoria=str(selo), quadros=str(quadros_dir),
                    cortes=str(base / "cortes.json")))
                return 0
            except SystemExit as e:
                return e.code
        espera("entrega valida aceita", verifica(pacote_dir) == 0)
        alvo = pacote_dir / "corte-1-meio.png"
        original = alvo.read_bytes()
        alvo.write_bytes(original + b"TROCADO")
        espera("hash trocado recusa", verifica(pacote_dir) != 0)
        alvo.write_bytes(original)
        espera("restaurado aceita de novo", verifica(pacote_dir) == 0)
        # sem payoff nao sela
        sem_payoff = [dict(resultado[0], payoff_narrativo="")]
        (base / "sem-payoff.json").write_text(json.dumps(sem_payoff), encoding="utf-8")
        try:
            selar(argparse.Namespace(resultado=str(base / "sem-payoff.json"),
                                     pacote=str(pacote_dir / "pacote-auditoria.json"),
                                     quadros=str(pacote_dir), saida=str(base / "x.json"),
                                     contexto_limpo=True))
            espera("sem payoff recusa selar", False)
        except SystemExit:
            espera("sem payoff recusa selar", True)
        # sem contexto limpo nao sela
        try:
            selar(argparse.Namespace(resultado=str(base / "resultado.json"),
                                     pacote=str(pacote_dir / "pacote-auditoria.json"),
                                     quadros=str(pacote_dir), saida=str(base / "x.json"),
                                     contexto_limpo=False))
            espera("sem contexto limpo recusa selar", False)
        except SystemExit:
            espera("sem contexto limpo recusa selar", True)
        # sem selo nao entrega
        try:
            verificar_entrega(argparse.Namespace(
                auditoria=str(base / "nao-existe.json"), quadros=str(pacote_dir),
                cortes=None))
            espera("sem selo recusa entregar", False)
        except SystemExit:
            espera("sem selo recusa entregar", True)
        # evidencia medida + cascata com PNG real (se Pillow presente)
        try:
            from PIL import Image
            tem_pillow = True
        except ImportError:
            tem_pillow = False
        if tem_pillow:
            q2 = base / "quadros2"; q2.mkdir()
            for i, cor in enumerate([(30, 25, 20), (35, 28, 22), (255, 255, 255)]):
                Image.new("RGB", (360, 640), cor).save(q2 / f"cena2-{i:03d}.png")
            (base / "cortes2.json").write_text(json.dumps(
                [{"corte": "corte-flash", "padrao": "cena2-*.png",
                  "descricao_narrativa": "busca no escuro"}]), encoding="utf-8")
            pacote2 = base / "pacote2"
            preparar(argparse.Namespace(cortes=str(base / "cortes2.json"),
                                        quadros=str(q2), saida=str(pacote2),
                                        portao="auditar-cenas"))
            pac2 = json.loads((pacote2 / "pacote-auditoria.json").read_text(encoding="utf-8"))
            med = pac2["cortes"][0]["medidas"]
            espera("evidencia medida no pacote", med.get("disponivel") is True
                   and "luminancia_media" in med and "diff_perceptual" in med)
            espera("still celular com safe-area", (pacote2 / "corte-flash-celular.png").is_file())
            espera("flash vira medida vermelha", med.get("medida_vermelha") is True)
            res2 = [dict(resultado[0], corte="corte-flash")]
            (base / "resultado2.json").write_text(json.dumps(res2), encoding="utf-8")
            try:
                selar(argparse.Namespace(resultado=str(base / "resultado2.json"),
                                         pacote=str(pacote2 / "pacote-auditoria.json"),
                                         quadros=str(pacote2), saida=str(base / "y.json"),
                                         contexto_limpo=True))
                espera("medida vermelha sem explicacao recusa selar", False)
            except SystemExit:
                espera("medida vermelha sem explicacao recusa selar", True)
            res2[0]["explicacao_medida"] = "flash e o acendimento narrado; visivel no quadro fim"
            (base / "resultado2.json").write_text(json.dumps(res2), encoding="utf-8")
            selar(argparse.Namespace(resultado=str(base / "resultado2.json"),
                                     pacote=str(pacote2 / "pacote-auditoria.json"),
                                     quadros=str(pacote2), saida=str(base / "y.json"),
                                     contexto_limpo=True))
            espera("medida vermelha explicada sela", (base / "y.json").is_file())
            # aprovado sem caixa e sem declarar sem-prop recusa
            sem_caixa = [dict(resultado[0], caixas_payoff=[])]
            _, erros_sc = erros_resultado(sem_caixa)
            espera("aprovado sem caixa recusa", bool(erros_sc))
        # calibracao: media = aviso (sela aprovado), grave = bloqueante
        aviso = [dict(resultado[0], severidade="media", bloqueante=False,
                      problema="cosmetico declarado")]
        _, erros_aviso = erros_resultado(aviso)
        espera("media aviso aprovado valida", not erros_aviso)
        (base / "aviso.json").write_text(json.dumps(aviso), encoding="utf-8")
        selar(argparse.Namespace(resultado=str(base / "aviso.json"),
                                 pacote=str(pacote_dir / "pacote-auditoria.json"),
                                 quadros=str(pacote_dir),
                                 saida=str(base / "selo-aviso.json"),
                                 contexto_limpo=True))
        selo_aviso = json.loads((base / "selo-aviso.json").read_text(encoding="utf-8"))
        espera("aviso media sela declarado", selo_aviso.get("bloqueantes") == 0
               and len(selo_aviso.get("avisos") or []) == 1)
        grave = [dict(resultado[0], severidade="grave", bloqueante=True)]
        _, erros_grave = erros_resultado(grave)
        espera("grave aprovado invalida", bool(erros_grave))
        grave[0]["aprovado"] = False
        (base / "grave.json").write_text(json.dumps(grave), encoding="utf-8")
        try:
            selar(argparse.Namespace(resultado=str(base / "grave.json"),
                                     pacote=str(pacote_dir / "pacote-auditoria.json"),
                                     quadros=str(pacote_dir), saida=str(base / "z.json"),
                                     contexto_limpo=True))
            espera("grave bloqueante recusa selar", False)
        except SystemExit:
            espera("grave bloqueante recusa selar", True)
        # Portao 1 medido: placa nos pes + fragmento vazado x sprite limpo
        if tem_pillow:
            from PIL import ImageDraw
            limpo = Image.new("RGBA", (200, 400), (0, 0, 0, 0))
            ImageDraw.Draw(limpo).rectangle([70, 40, 130, 380], fill=(200, 120, 60, 255))
            limpo.save(base / "limpo.png")
            espera("portao1 sprite limpo passa",
                   not auditar_folha_arquivo(str(base / "limpo.png")))
            sujo = limpo.copy(); d = ImageDraw.Draw(sujo)
            d.rectangle([0, 372, 199, 399], fill=(225, 195, 160, 255))  # placa
            d.polygon([(0, 300), (28, 340), (0, 380)], fill=(30, 30, 30, 255))  # fragmento
            # fragmento separado da placa/corpo: desloca pra zona livre
            sujo2 = limpo.copy(); d2 = ImageDraw.Draw(sujo2)
            d2.rectangle([0, 372, 199, 399], fill=(225, 195, 160, 255))
            d2.polygon([(0, 120), (30, 160), (0, 200)], fill=(30, 30, 30, 255))
            sujo2.save(base / "sujo.png")
            tipos = {x["tipo"] for x in auditar_folha_arquivo(str(base / "sujo.png"))}
            espera("portao1 placa nos pes barra",
                   "sombra_chao_residual_pes" in tipos)
            espera("portao1 fragmento vazado barra",
                   "fragmento_vazado_slot_vizinho" in tipos)
    if falhas:
        print(f"AUTOTESTE_FALHOU: {falhas}"); sys.exit(1)
    print("AUTOTESTE_OK auditor-visual: selo/hash/payoff/caixas/medidas/cascata/portao1 travando")

if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    sub = ap.add_subparsers(dest="cmd", required=True)
    p = sub.add_parser("preparar"); p.add_argument("--quadros", required=True)
    p.add_argument("--cortes", required=True); p.add_argument("--saida", required=True)
    p.add_argument("--portao", default="auditar-cenas",
                   choices=["auditar-folha", "auditar-cenas"]); p.set_defaults(fn=preparar)
    v = sub.add_parser("validar"); v.add_argument("resultado"); v.set_defaults(fn=validar)
    se = sub.add_parser("selar")
    se.add_argument("--resultado", required=True)
    se.add_argument("--pacote", required=True)
    se.add_argument("--quadros", required=True)
    se.add_argument("--saida", default="auditoria-aprovada.json")
    se.add_argument("--contexto-limpo", action="store_true",
                    help="declara auditoria em contexto limpo/isolado")
    se.set_defaults(fn=selar)
    for nome_cmd in ("verificar-entrega", "entregar"):
        ve = sub.add_parser(nome_cmd)
        ve.add_argument("--auditoria", default="auditoria-aprovada.json")
        ve.add_argument("--quadros", required=True)
        ve.add_argument("--cortes", default=None)
        ve.set_defaults(fn=verificar_entrega)
    af = sub.add_parser("auditar-folha"); af.add_argument("arquivos", nargs="+")
    af.set_defaults(fn=auditar_folha)
    at = sub.add_parser("autoteste"); at.set_defaults(fn=autoteste)
    a = ap.parse_args(); a.fn(a)
