# Relatorio da prova do Motor 2D (secao 3 da arquitetura)

- CRITERIO 0-conferencia: PASSOU - conferir saiu 0; avisos de boca presentes: sim
- CRITERIO 0-render: PASSOU - render master saiu 0
- CRITERIO 1-pngs: PASSOU - 48 PNG 1080x1920, chunks [IHDR,IDAT,IEND], alfa 255 em tudo
- CRITERIO 2-twos: PASSOU - camera travada: todo quadro impar byte-identico ao par anterior (24 pares, o desenho segura em twos)
- CRITERIO 3-troca-de-pose: PASSOU - pe no quadro 22 = y1680; pe no quadro 24 (pose B, 480 de altura) = y1680; pivo B na tela = x355 (declarado 377 - pan 22 = 355); azul no 23 = 0; vermelho no 24 = 0
- CRITERIO 4-parallax: PASSOU - meio: x 200 -> 156 (anda 44 = pan inteiro 44; no quadro 24, 178, pan 22); frente: 300 -> 230 (anda 70 = 44*160/100 = 70); fundo parado: True
- CRITERIO 5-canto: PASSOU - 16x16 do canto = so #204060 nos 48 quadros
- CRITERIO 6-boca: PASSOU - aviso de boca no render: True; paleta dos quadros so tem as cores da fixture (nenhum PNG de boca lido): True
- CRITERIO 9-ffprobe-decod: PASSOU - ffprobe: 1080x1920, 24/1, 48 quadros, sem audio; quadros decodificados iguais ao PNG: 48/48; encode: CRF 0 RGB sem perda (libx264rgb) - nem o CRF 18 nem o CRF 0 em yuv420p atendem ao criterio do quadro decodificado igual ao PNG (0/48 iguais em yuv420p; conversao de cor e subamostragem de croma alteram o pixel); o take oficial sai em H.264 RGB bit-exato
- CRITERIO 7-janela-fora: PASSOU - render com pan 200 (janela sai do meio 1124) saiu 2 e PNG escrito: False
- CRITERIO 8-peca-malha: PASSOU - sidecar com pose 'prova:braco' -> conferir 2; sidecar com campo 'malha' -> conferir 2 (2 = recusado, nada escrito)
- CRITERIO 10-determinismo: PASSOU - 48 PNG da segunda execucao byte-identicos aos da primeira (SHA-256)
- CRITERIO 11-morte-retomada: PASSOU - morto com 4 PNG escritos: cena.mp4 pronto = nao; render sem --retomar recusado com aviso = True; com --retomar completou e os 48 PNG batem com o master = True
- CRITERIO 12-escala-do-plano: PASSOU - 200 cenas sem pintar: conferir 0 (aceito, sem teto); 0 cenas: 2 (erro de conteudo); escala 500: 2 (recusada pela gramatica)
- CRITERIO 13-previa: PASSOU - PNG 576x1024; ffprobe previa: 576x1024, 48 quadros
- CRITERIO 14-zoom-personagem: PASSOU - largura do personagem: zoom 1000 = 107px, zoom 2000 = 214px (esperado ~2x); pixels vermelhos 22791 -> 91378
- CRITERIO 15-conferencia-canal: PASSOU - sem escala no quadro 0 -> conferir 2 ("sem escala no quadro 0": True); sem rotacao no quadro 0 -> conferir 2 ("sem rotacao no quadro 0": True)
- CRITERIO 16-ffmpeg: PASSOU - Achar("ffmpeg") = C:\Users\nando\AppData\Local\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\ffmpeg-9.1-full_build\bin\ffmpeg.exe; PATH separado por Path.PathSeparator e nomes com e sem .exe (Linux/macOS/Windows)
- CRITERIO 17-zoom-animado: PASSOU - chaves zoom 1000->2000 em 48q: largura do personagem 107px -> 214px (esperado ~2x); pixels vermelhos 22791 -> 91378; ZoomEm no quadro 24 = 1500 (meio do caminho)
- CRITERIO 18-camera-ones: PASSOU - pan 0->46 em 46q (cena twos): CamX quadros 0/1/2 = 0/1/2 (anda no impar); personagem x = 200/200/202 (segura no impar, anda no par); quadros 0 e 1 diferem na tela: True
- CRITERIO 19-amostragem-suave: PASSOU - borda preto/branco com zoom 1400: pixel (741,960) vizinho = 0, suave = 37 (intermediario, bilinear); interior suave (100,960) = 0 e (900,960) = 255 (sem borrar o miolo)
- CRITERIO 20-prop-rotacao: PASSOU - porta (vermelho em cima, azul embaixo, pivo central 100,200) rotacao 180: acima do pivo azul = True, abaixo vermelho = True (de cabeca pra baixo em volta do pivo); rotacao 0: acima vermelho = True, abaixo azul = True
- CRITERIO 21-conferencia-rotacao: PASSOU - personagem rotacao 90 -> conferir 2 (recusado, -15..15); prop rotacao 90 -> conferir 0 (aceito, -360..360)
- CRITERIO 22-escala-xy: PASSOU - escala-y 100->50 no quadro 24: largura 200px -> 200px (igual); altura 400px -> 200px (metade); pe no pivo y=1500 -> y=1500 (ancorado)
- CRITERIO 23-camada-espelho: PASSOU - bloco branco em x100..109: camada espelhada pixel (105,960)=0 e (975,960)=255 (invertido); sem espelho (105,960)=255 e (975,960)=0
- CRITERIO 24-corte-pes-cravados: PASSOU - corte seco pose A->B no quadro 24 (pivos 70 e 130, centro da caixa 100): corpo x 490..589 -> 490..589; base dos pes y=1500 -> y=1500; pixel dos pes (539,1500) -> (539,1500); cajado verde x 590..659 -> 420..489 (trocou de lado, pes nao)

RESULTADO: prova verde, todos os criterios passaram.
