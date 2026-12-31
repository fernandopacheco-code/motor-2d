using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

// Motor 2D - PROVA (secao 3 da arquitetura aprovada) + Fase 1 + Props (2026-12-30)
// + Etapa 2: macros caminhar/respirar, medidor de movimento e travas (2026-12-30).
// Um comando le um Markdown, escreve PNG e um MP4 mudo. Sem janela, sem editor.
// O filme e funcao pura do numero do quadro. Render em CPU, um quadro por vez
// na memoria, sequencia PNG antes do MP4.
// Fase 1: zoom com chaves de camera, camera em ones com poses em twos,
// amostragem suave (bilinear) opt-in por cena e objetos (props) com pivo
// livre e rotacao de -360..360. MD sem as sintaxes novas renderiza como antes
// (a unica mudanca intencional: em cena twos com pan, a camera agora se move
// tambem nos quadros impares; o desenho continua segurando 2 quadros).
// Etapa 2: macro expande pra marcos primitivos ANTES do conferir, compondo por
// cima dos keyframes da trilha (posicao/rotacao somam delta, escala-y multiplica
// fator); avisos de movimento no conferir (nunca erros); validador de recorte;
// limpeza de ilhas fechadas; recalculo de pivos; JA_PRONTO com versao do motor
// + hash de conteudo de roteiro, PNGs e sidecars.
// Etapa 4 Bloco 2 (Movimento, 2026-12-30): rotacao em centigraus (roteiro
// aceita decimal, ex. 1.5); escala interna em centipercent (100 = 10000,
// roteiro aceita 2 casas) pra respiracao nao andar em degraus; easing
// liberado em twos (twos e amostragem, nao curva) + "segura" (pausa real)
// e "mola" (spring deterministico com overshoot); macro "troca" com
// antecipacao/overshoot/assentamento em escala-x/y ancorada no pivo;
// respirar com fase por personagem+cena e entrada suave; caminhar recusa
// marco que puxa de volta, exige "de" igual a base e aceita "termina
// nome:parado"; fps configuravel (padrao 24) com tempos internos em
// segundos (ciclo de respirar, slideshow, janela da troca).
// Etapa 4 Bloco 3 (Chao e Direcao, 2026-12-30): sidecar de cenario
// (<camada>.cenario.json) com walkablePoly/horizonte/referencia de escala;
// poseBase no manifesto travando a razao do corpo entre poses (corpoPx);
// sombra procedural presa ao chao (canal altura separado do bob: o corpo
// sobe, a sombra fica) com groundShadow:false desligando; gaze/facing/
// canFlip/caixa da cabeca no sidecar com travas de borda, eyeline e oclusao
// de cabeca (canFlip:false espelhado e erro duro); ordem de desenho por pe
// opcional por cena; caminhada com peApoio no sidecar anda em velocidade
// constante e compensa a troca de pose pro pe de apoio nao saltar.
// Etapa 4 Bloco 4 (Assets e QA, 2026-12-30): extrator checa as 4 bordas da
// folha bruta antes do recorte (recusa figura cortada), ingestao completa
// com folha de contato magenta automatica e --sem-sombra na origem; limpeza
// procura ilha na figura toda (fundo entre braco e tronco), nao apaga cego
// fora da base (marca pra revisao), tira franja de 1px e restaura furo
// interno da folha; prancha de QA em 1080p amostrando marcos e cortes com
// pivo/chao desenhados e checagens automaticas (defeito = saida 3).
// Etapa 4 Bloco 5 (Acabamento/maquete, 2026-12-30): sombra de recorte
// papercraft (silhueta deslocada presa ao chao), tint multiply por cena +
// halo aditivo com tremor por seed + vinheta, prop preso a ancora do dono
// (preso: nome.mao, atraso = follow-through), macro rolar (moeda, giro sem
// teto), piscada +olhos-fechados por seed, multiplano com desfoque por
// camada/prop (box blur separavel 3 passadas cacheado), particulas de
// poeira deterministicas por seed e amostragem "area" (media da pegada).
// Tudo opt-in: roteiro e sidecar sem os campos novos renderizam como antes.
// Dracma (2026-12-30): sombra: ambas compoe procedural (ancora os pes) +
// recorte leve (relevo papercraft) no mesmo ator, cada uma a 70% pra nao
// dobrar o escuro na sobreposicao; modos antigos intactos bit a bit.
// Dracma Etapa A (2026-12-30, custo 0): noChao: false por trilha isenta do
// walkablePoly (conferir + prancha) e da sombra de chao do motor; sombra de
// recorte suave (alfa borrado, offset curto proporcional, alfa max 42) e sem
// fantasma descolado (fade pela altura; chao aereo/noChao sem sombra do
// motor); subPecas filhas herdando a transformacao do pai com marcos proprios
// e micro-oscilacao em centigraus por seed; macros efeito: puff/brilho
// (ciclo 8-14q, escala crescente, drift e fade por seed, expandem pra
// marcos primitivos). Quem nao declara o recurso renderiza como antes,
// exceto a sombra de recorte/ambas, corrigida de proposito (contorno duro).
// Luminoso (2026-12-30, pedido do Fernando no piloto Dracma): trilha com
// "luminoso: sim" e VFX de luz - fora das passadas normais e da sombra,
// desenhada DEPOIS do tint-cena (junto do halo, antes das camadas de
// frente) com blending aditivo (soma RGB*alfa, clamp 255), isenta do tint
// noturno e do corte de alfa baixo. Quem nao declara: bit a bit igual.
// Travas MOTOR/FABRICA/AUDITOR (2026-12-30 23:55, ordem do Fernando, custo
// 0): cena com "- travas: estritas" transforma as travas novas em ERRO no
// conferir; sem a declaracao elas sao so AVISO (projeto antigo nao quebra
// nem muda de render). Travas: locacao persistente (## Locacao + usa:),
// suporte/sangriaBorda/requerOperador, sockets nomeados com alvo: pro VFX
// (x,y chutado proibido), perfilSombra (rasteiro/apoiado/em_pe/sem_sombra),
// minMovimentoCorte (cena >1,2s com ator rigido reprova), janelaNoite
// (mascara de janela em cena com tint-cena), defringe na fabrica (erosao
// suave + descontaminacao de cor, padrao ligado no extrair-folha) e
// alinhar-ciclo (pivos pelo centro de apoio dos pes). O auditor-visual
// ganha selar/verificar-entrega com bloqueio por hash (tools/).
// Feedback externo 31/12 (opt-in, roteiro antigo nao muda): pose 100% opaca
// (sem nenhum pixel transparente: quadrado/magenta no render) vira AVISO no
// conferir - no --estrito barra sem justificativa em aceitos.txt, como todo
// aviso; pose opaca de proposito declara "opacaIntencional": true no sidecar.
// Audio/legenda no tempo do roteiro, so quando declarado (sem declarar, MP4
// mudo e sem legenda como antes; "ref:" da Fala segue so boca, nao mixa):
//   ## Audio                     (tempo absoluto do episodio)
//   - narracao: audio/narracao.wav em 0q volume 100
//   - sfx: audio/moeda.wav em 240q volume 80
//   - musica: audio/tema.wav em 0q volume 40
//   - legenda: 0q..72q Texto da legenda (\n vira quebra de linha)
//   ## Cena N                    (mesmas linhas, tempo local da cena)
// volume 0..200 (padrao 100); tempo em q ou s exato (2s, 0.5s). O render
// mixa com ffmpeg (adelay+volume+amix, AAC) e escreve legenda.ass ao lado do
// cena.mp4 + stream de legenda mov_text embutido (selecionavel, sem queimar
// pixel). Erros de parser/conferir levam "linha N:" onde a linha e rastreavel.

namespace Motor2D
{
    static class MotorInfo
    {
        // Entra na chave do JA_PRONTO: upgrade do motor invalida take velho.
        public const string Versao = "2.16.0"; // Sprint M1: composicao premultiplicada opt-in, sombra ancorada no contato, detector halo/sombra na prancha-qa
    }

    // ============================== BITMAP ==============================
    sealed class Bitmap
    {
        public readonly int W, H;
        public readonly byte[] Px; // RGBA, origem topo-esquerda, Y para baixo
        public Bitmap(int w, int h) { W = w; H = h; Px = new byte[w * h * 4]; }
        public int Idx(int x, int y) { return (y * W + x) * 4; }
        public void Set(int x, int y, byte r, byte g, byte b, byte a)
        {
            int i = Idx(x, y); Px[i] = r; Px[i + 1] = g; Px[i + 2] = b; Px[i + 3] = a;
        }
        public void Fill(byte r, byte g, byte b, byte a)
        {
            for (int i = 0; i < Px.Length; i += 4) { Px[i] = r; Px[i + 1] = g; Px[i + 2] = b; Px[i + 3] = a; }
        }
        // composicao "over" com aritmetica inteira
        public void Over(int dx, int dy, Bitmap src, int sx, int sy)
        {
            byte sa = src.Px[(sy * src.W + sx) * 4 + 3];
            if (sa == 0) return;
            int di = Idx(dx, dy);
            if (sa == 255)
            {
                int si = (sy * src.W + sx) * 4;
                Px[di] = src.Px[si]; Px[di + 1] = src.Px[si + 1]; Px[di + 2] = src.Px[si + 2]; Px[di + 3] = 255;
                return;
            }
            int inv = 255 - sa;
            Px[di]     = (byte)((src.Px[(sy * src.W + sx) * 4]     * sa + Px[di]     * inv) / 255);
            Px[di + 1] = (byte)((src.Px[(sy * src.W + sx) * 4 + 1] * sa + Px[di + 1] * inv) / 255);
            Px[di + 2] = (byte)((src.Px[(sy * src.W + sx) * 4 + 2] * sa + Px[di + 2] * inv) / 255);
            Px[di + 3] = (byte)(sa + (Px[di + 3] * inv) / 255);
        }
        // composicao "over" a partir de uma amostra ja calculada (amostragem suave)
        public void OverAmostra(int dx, int dy, byte sr, byte sg, byte sb, byte sa)
        {
            if (sa == 0) return;
            int di = Idx(dx, dy);
            if (sa == 255) { Px[di] = sr; Px[di + 1] = sg; Px[di + 2] = sb; Px[di + 3] = 255; return; }
            int inv = 255 - sa;
            Px[di]     = (byte)((sr * sa + Px[di]     * inv) / 255);
            Px[di + 1] = (byte)((sg * sa + Px[di + 1] * inv) / 255);
            Px[di + 2] = (byte)((sb * sa + Px[di + 2] * inv) / 255);
            Px[di + 3] = (byte)(sa + (Px[di + 3] * inv) / 255);
        }
        // composicao "over" premultiplicada (M1): sr/sg/sb ja vem como
        // cor*alfa/255; destino = fonte + destino*(255-alfa)/255, sem
        // des-premultiplicar no meio (franja de transparente nao vaza).
        public void OverPremultiplicado(int dx, int dy, int pr, int pg, int pb, int pa)
        {
            if (pa <= 0) return;
            int di = Idx(dx, dy);
            if (pa >= 255) { Px[di] = (byte)Math.Min(255, pr); Px[di + 1] = (byte)Math.Min(255, pg); Px[di + 2] = (byte)Math.Min(255, pb); Px[di + 3] = 255; return; }
            int inv = 255 - pa;
            Px[di]     = (byte)Math.Min(255, pr + Px[di]     * inv / 255);
            Px[di + 1] = (byte)Math.Min(255, pg + Px[di + 1] * inv / 255);
            Px[di + 2] = (byte)Math.Min(255, pb + Px[di + 2] * inv / 255);
            Px[di + 3] = (byte)Math.Min(255, pa + Px[di + 3] * inv / 255);
        }
        // composicao aditiva (luz): soma RGB*alfa com clamp 255, alfa do
        // destino intacto - mesma aritmetica do halo/particulas
        public void AditivaAmostra(int dx, int dy, byte sr, byte sg, byte sb, int sa)
        {
            if (sa <= 0) return;
            int di = Idx(dx, dy);
            Px[di]     = (byte)Math.Min(255, Px[di]     + sr * sa / 255);
            Px[di + 1] = (byte)Math.Min(255, Px[di + 1] + sg * sa / 255);
            Px[di + 2] = (byte)Math.Min(255, Px[di + 2] + sb * sa / 255);
        }
    }

    // ============================== PNG ==============================
    static class Png
    {
        static readonly uint[] CrcTable = BuildCrc();
        static uint[] BuildCrc()
        {
            var t = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[n] = c;
            }
            return t;
        }
        static uint Crc(byte[] data, int off, int len)
        {
            uint c = 0xFFFFFFFFu;
            for (int i = off; i < off + len; i++) c = CrcTable[(c ^ data[i]) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFFu;
        }
        static void WriteU32(Stream s, uint v)
        {
            s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v);
        }
        static void Chunk(Stream s, string type, byte[] data)
        {
            WriteU32(s, (uint)data.Length);
            byte[] tb = Encoding.ASCII.GetBytes(type);
            s.Write(tb, 0, 4);
            if (data.Length > 0) s.Write(data, 0, data.Length);
            byte[] both = new byte[4 + data.Length];
            Array.Copy(tb, both, 4); Array.Copy(data, 0, both, 4, data.Length);
            WriteU32(s, Crc(both, 0, both.Length));
        }
        // Encoder deterministico: filtro 0 em toda linha, zlib nivel fixo, so IHDR/IDAT/IEND (sem tIME).
        public static byte[] Encode(Bitmap b)
        {
            byte[] raw = new byte[(b.W * 4 + 1) * b.H];
            for (int y = 0; y < b.H; y++)
            {
                raw[y * (b.W * 4 + 1)] = 0;
                Array.Copy(b.Px, y * b.W * 4, raw, y * (b.W * 4 + 1) + 1, b.W * 4);
            }
            byte[] idat;
            using (var ms = new MemoryStream())
            {
                using (var z = new ZLibStream(ms, CompressionLevel.Fastest, true))
                    z.Write(raw, 0, raw.Length);
                idat = ms.ToArray();
            }
            using (var outMs = new MemoryStream())
            {
                outMs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
                byte[] ihdr = new byte[13];
                ihdr[0] = (byte)(b.W >> 24); ihdr[1] = (byte)(b.W >> 16); ihdr[2] = (byte)(b.W >> 8); ihdr[3] = (byte)b.W;
                ihdr[4] = (byte)(b.H >> 24); ihdr[5] = (byte)(b.H >> 16); ihdr[6] = (byte)(b.H >> 8); ihdr[7] = (byte)b.H;
                ihdr[8] = 8; ihdr[9] = 6; ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
                Chunk(outMs, "IHDR", ihdr);
                Chunk(outMs, "IDAT", idat);
                Chunk(outMs, "IEND", new byte[0]);
                return outMs.ToArray();
            }
        }
        public static List<string> ChunkTypes(byte[] f)
        {
            var list = new List<string>();
            int p = 8;
            while (p + 8 <= f.Length)
            {
                uint len = (uint)((f[p] << 24) | (f[p + 1] << 16) | (f[p + 2] << 8) | f[p + 3]);
                list.Add(Encoding.ASCII.GetString(f, p + 4, 4));
                p += 12 + (int)len;
                if (list[list.Count - 1] == "IEND") break;
            }
            return list;
        }
        // Decoder: PNG 8 bits, cor tipo 6 (RGBA) ou 2 (RGB), sem entrelace, filtros 0-4.
        public static Bitmap Decode(byte[] f)
        {
            if (f.Length < 8 || f[0] != 137 || f[1] != 80) throw new Exception("PNG invalido (assinatura)");
            int w = 0, h = 0, bitDepth = 0, colorType = -1, interlace = 0;
            var idat = new MemoryStream();
            int p = 8;
            while (p + 8 <= f.Length)
            {
                uint len = (uint)((f[p] << 24) | (f[p + 1] << 16) | (f[p + 2] << 8) | f[p + 3]);
                string type = Encoding.ASCII.GetString(f, p + 4, 4);
                if (type == "IHDR")
                {
                    w = (f[p + 8] << 24) | (f[p + 9] << 16) | (f[p + 10] << 8) | f[p + 11];
                    h = (f[p + 12] << 24) | (f[p + 13] << 16) | (f[p + 14] << 8) | f[p + 15];
                    bitDepth = f[p + 16]; colorType = f[p + 17]; interlace = f[p + 20];
                }
                else if (type == "IDAT") idat.Write(f, p + 8, (int)len);
                else if (type == "IEND") break;
                p += 12 + (int)len;
            }
            if (bitDepth != 8 || (colorType != 6 && colorType != 2) || interlace != 0)
                throw new Exception("PNG fora do subconjunto suportado (bitDepth=" + bitDepth + ", cor=" + colorType + ", entrelace=" + interlace + ")");
            int bpp = colorType == 6 ? 4 : 3;
            byte[] comp = idat.ToArray();
            byte[] raw;
            using (var ms = new MemoryStream(comp))
            using (var z = new ZLibStream(ms, CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                z.CopyTo(outMs);
                raw = outMs.ToArray();
            }
            var bmp = new Bitmap(w, h);
            int stride = w * bpp;
            byte[] prev = new byte[stride];
            int rp = 0;
            for (int y = 0; y < h; y++)
            {
                int filter = raw[rp++];
                byte[] line = new byte[stride];
                Array.Copy(raw, rp, line, 0, stride); rp += stride;
                for (int x = 0; x < stride; x++)
                {
                    int a = x >= bpp ? line[x - bpp] : 0;
                    int bb = prev[x];
                    int c = x >= bpp ? prev[x - bpp] : 0;
                    int v = line[x];
                    switch (filter)
                    {
                        case 0: break;
                        case 1: v = (v + a) & 0xFF; break;
                        case 2: v = (v + bb) & 0xFF; break;
                        case 3: v = (v + (a + bb) / 2) & 0xFF; break;
                        case 4:
                            int pp = a + bb - c;
                            int pa = Math.Abs(pp - a), pb = Math.Abs(pp - bb), pc = Math.Abs(pp - c);
                            int pr = pa <= pb && pa <= pc ? a : (pb <= pc ? bb : c);
                            v = (v + pr) & 0xFF; break;
                        default: throw new Exception("filtro PNG desconhecido: " + filter);
                    }
                    line[x] = (byte)v;
                }
                for (int x = 0; x < w; x++)
                {
                    int di = bmp.Idx(x, y), si = x * bpp;
                    bmp.Px[di] = line[si]; bmp.Px[di + 1] = line[si + 1]; bmp.Px[di + 2] = line[si + 2];
                    bmp.Px[di + 3] = bpp == 4 ? line[si + 3] : (byte)255;
                }
                prev = line;
            }
            return bmp;
        }
        public static Bitmap Load(string path) { return Decode(File.ReadAllBytes(path)); }
    }

    // ============================== MODELO DO EPISODIO ==============================
    sealed class ChaveTrilha
    {
        public int Linha; // linha do roteiro (0 = gerada por macro/locacao)
        public int Quadro;
        public string Pose;            // null = canal ausente
        public bool TemPos; public int X, Y;
        public bool TemEscalaX; public int EscalaX;   // "escala N" grava X e Y; "escala N M" separa
        public bool TemEscalaY; public int EscalaY;   // marcos depois podem mexer num canal so (escala-x/escala-y)
        public bool TemRotacao; public int Rotacao; // centigraus (150 = 1,5 grau)
        public bool TemEspelho; public bool Espelho;
        public bool TemOpacidade; public int Opacidade; // 0..100, ausente = 100 (fade do Vigia)
        public bool TemAltura; public int Altura; // px acima do chao (bob/salto): o corpo sobe, a sombra procedural fica no chao
        public string Easing;          // null = ausente
        public bool Rolando;           // giro gerado pela macro rolar: sem teto de +-360
    }
    // ChaveCamera extraida p/ Camera.cs (Etapa 0 v3)
    sealed class Camada
    {
        public int Linha;
        public string Nome; public string Caminho; public int Parallax; public bool Espelho;
        public int Desfoque; // raio px do desfoque de lente (0 = nitido)
        public string Plano; // "frente" desenha depois dos personagens; "fundo" antes; null = pelo nome (frente/primeiro_plano = frente)
        public bool EhFrente { get { return Plano == "frente" || (Plano == null && (Nome == "frente" || Nome == "primeiro_plano")); } }
        // janelaNoite x y w h forca (repetivel): vao de janela em px do
        // bitmap DESTA camada; em cena com tint-cena o motor escurece/azula
        // so o vao (a pintura diurna da janela nao vaza na cena noturna).
        public List<int[]> JanelasNoite = new List<int[]>();
    }
    // Macro de trilha (Etapa 2): nao sobrevive a expansao; conferir e render so
    // veem marcos primitivos. Compoe por cima dos keyframes base da trilha.
    sealed class MacroTrilha
    {
        public int Linha;
        public string Tipo; // "caminhar", "respirar" ou "troca"
        public int Inicio, Fim;
        // caminhar
        public int DeX, DeY, AteX, AteY, Passos;
        public List<string> Poses = new List<string>();
        public int BobPermil = 12;  // bob vertical: permil da altura renderizada (12 = 1,2%)
        public int Inclinacao = 1;  // inclinacao alternada do passo, em graus (vira centigraus na expansao)
        public string TerminaPose;  // "termina nome:parado": pose do ultimo quadro da caminhada
        public bool Plantado;       // todas as poses com peApoio: pendulo invertido sobre o pe de apoio
        public int[] Plantas;       // x do pe plantado em cada passo
        public int ThetaMaxCg;      // inclinacao maxima do pendulo, centigraus
        // troca
        public string PoseAlvo;     // pose nova no quadro da troca (Inicio == Fim)
        // rolar
        public int Raio;            // raio do prop em px do mestre (contato com o chao)
        // respirar
        public int Ciclo = 0;           // quadros por ciclo; 0 = padrao em segundos (8/3 s = 64q a 24fps)
        public int AmplitudePermil = 5; // 5 = 0,5% de escala-y
        // efeito puff/brilho: disparo em Inicio, ciclo curto em EfeitoDuracao
        public string EfeitoNome;       // "puff" ou "brilho"
        public int EfeitoDuracao = 12;  // quadros do ciclo (8..14)
        public int EfeitoSeed; public bool TemEfeitoSeed;
    }
    // Sub-peca filha de um ator (Etapa A): camada anexada a trilha pai,
    // herdando posicao/escala/rotacao/opacidade/espelho dele. Os marcos sao
    // os mesmos canais da trilha (pose/em/escala/rotacao/opacidade), mas o
    // "em" e deslocamento em px do mestre relativo ao pivo do pai, no espaco
    // do pai (gira e escala com ele); escala 100 = a escala do pai. Uso:
    // chama da candeia, ponta de tecido, olhar/sobrancelha em busto. Sem
    // sombra propria. Micro-oscilacao de rotacao por seed (centigraus).
    sealed class SubPeca
    {
        public int Linha;
        public string Nome;
        public List<ChaveTrilha> Chaves = new List<ChaveTrilha>();
        public int OscilaCentigraus;    // amplitude +- (35 = 0,35 grau); 0 = sem oscila
        public int OscilaSeed; public bool TemOscilaSeed;
        public int OscilaCiclo = 18;    // quadros por ciclo da oscilacao
    }
    sealed class Trilha
    {
        public int Linha;
        public string Personagem; public string Ancora;
        public string OlhaPara; // "olha: nome" - trava de eyeline contra o gaze da pose
        // acabamento (Bloco 5), tudo opt-in
        public string SombraModo;      // null = o da cena; assada|nao|procedural|recorte
        public int Desfoque;           // raio px (prop/personagem fora de foco)
        public string PresoNome, PresoAncora; public int PresoAtraso; // preso: nome.mao [atraso N]
        public bool Piscada; public int PiscadaSeed; // variante +olhos-fechados por seed
        public bool TemHalo; public int HaloR, HaloG, HaloB, HaloRaio, HaloAlfa, HaloSeed;
        public bool SemChao; public string SemChaoMotivo; // "noChao: false" - fora do chao: isento do walkablePoly e da sombra de chao do motor
        public bool Luminoso; // "luminoso: sim" - VFX de luz: aditivo depois do tint-cena (como o halo), sem sombra nem tint
        // --- travas 2.13.0 (tudo opt-in; erro so em cena travas: estritas)
        public string SuporteTipo;   // "chao" | "movel" | "ator" (suporte: ...)
        public string SuporteRef;    // movel: id do movel; ator: "nome.socket"
        public int SuporteTol = 40;  // tolerancia px mundo do suporte movel
        public bool SangriaBorda;    // sangriaBorda: true - objeto cortado pela borda de proposito
        public string AlvoDono, AlvoPose, AlvoSocket; // alvo: dono[.pose].socket - pivo do VFX no socket
        public string HaloAlvoDono, HaloAlvoPose, HaloAlvoSocket; // halo ... alvo dono.socket
        public int HaloDesdeQuadro = -1; // halo da chama da locacao: so a partir do acendimento
        public string PerfilSombra;  // rasteiro | em_pe | apoiado | sem_sombra (vence o do sidecar)
        public bool DaLocacao;       // trilha gerada pela locacao (escritor nao emite; regenera)
        public bool MinMovimentoLivre; // minMovimento: livre - figurante/estatua intencional
        public List<SubPeca> SubPecas = new List<SubPeca>();
        public List<ChaveTrilha> Chaves = new List<ChaveTrilha>();
        public List<MacroTrilha> Macros = new List<MacroTrilha>();
        // trechos de macro caminhar ja expandidos: o medidor nao chama de deslize
        // a caminhada intencional de pose unica (bob/inclinacao sao o movimento)
        public List<int[]> TrechosCaminhar = new List<int[]>();
        // tipos de macro ja expandidos (a expansao limpa Macros; as travas
        // de minMovimento/efeito-sem-alvo leem daqui depois do conferir)
        public List<string> MacrosExpandidos = new List<string>();
    }
    sealed class MarcaBoca { public int Linha; public int Quadro; public bool Aberta; }
    sealed class Fala { public int Linha; public string Personagem; public string Ref; public int Inicio; public int Quadros; public List<MarcaBoca> Marcas = new List<MarcaBoca>(); }
    // Audio/legenda opt-in (31/12): Cena null = tempo absoluto (## Audio);
    // Cena != null = tempo local da cena. Inicio/Fim em quadros.
    sealed class CueAudio { public int Linha; public string Tipo; public string Arquivo; public int Inicio; public int Volume = 100; public Cena Cena; }
    sealed class Legenda { public int Linha; public int Inicio; public int Fim; public string Texto; public Cena Cena; }
    sealed class Cena
    {
        public int Linha; public int LinhaDuracao; public int LinhaTransicao; public int LinhaZoom;
        public List<int> CamChavesLinhas = new List<int>(); // paralelo a CamChaves
        public int Numero;
        public string Exposicao = "twos";
        public string Amostragem = "vizinho"; // vizinho (padrao) | suave (bilinear) | area (media da pegada) | area-borda (area + repete o pixel da borda das camadas)
        public int TintR, TintG, TintB, TintForca; // tint multiply nos atores (forca %; 0 = sem tint)
        public int TintCenaR, TintCenaG, TintCenaB, TintCenaForca; // tint-cena: cenario (fundo/palco/frente) + atores juntos; halo e particulas entram depois (luz da candeia nao tingida)
        public int Vinheta; // % de escurecimento optico nas bordas (0 = sem)
        public int PartQtd, PartSeed, PartRaio = 3, PartAlfa = 60; // poeira deterministica
        public int PartX, PartY, PartW, PartH; // area das particulas (0 = quadro todo)
        public bool Sombra = true; // legado: false = sombra desligada
        public string SombraModo = "assada"; // assada (padrao) | nao (groundShadow:false) | procedural (elipse do motor presa ao chao)
        public bool OrdemPe; // "ordem: pe" desenha trilhas ordenadas pelo pe (footY), estavel
        public string ChaoTipo; public string ChaoMotivo; // "chao: terrestre|aereo" - aereo isenta do walkablePoly no --estrito
        public CenarioInfo Chao; // sidecar da camada base, se existir
        public int Duracao;
        public string TransicaoTipo = "corte"; public int TransicaoQuadros;
        public List<Camada> Camadas = new List<Camada>();
        public string CamModo = "travada"; public int CamZoom = 1000;
        public List<ChaveCamera> CamChaves = new List<ChaveCamera>();
        public List<Trilha> Trilhas = new List<Trilha>();
        public List<Fala> Falas = new List<Fala>();
        // travas 2.13.0: "- travas: estritas" = travas novas viram erro;
        // "- locacao: nome" + "- usa: a, b" (ou "usa: todos") instancia os
        // itens da locacao como trilhas na posicao de mundo declarada.
        public bool TravasEstritas;
        public bool ComposicaoPremult; // "- composicao: premultiplicada" (M1, opt-in v3/v4): bilinear/rotacao/area premultiplicados de ponta a ponta; sem declarar, legado bit a bit
        public bool ContinuidadeEstrita; public string Luz; public string Beat;
        public string TransicaoLuzMotivo; public string EixoMotivo; public string RepeticaoPoseMotivo; // excecoes declarativas S3, motivo obrigatorio
        public string LocacaoNome;
        public List<string> UsaLocacao; // null = todos os itens
        public Dictionary<string,int> AcendeCena = new Dictionary<string,int>(); // "- acende: candeia 18q" estado por cena (item nasce aceso; cena do acendimento declara o quadro)
    }
    // Locacao persistente: o cenario como mundo (1080x1920 do mestre).
    // Item declarado uma vez aparece na mesma posicao/escala em toda cena
    // que usar a locacao; a camera da cena muda a lente, nao o objeto.
    sealed class ItemLocacao
    {
        public int Linha;
        public string Nome;          // == dono da pose (identidade do acervo)
        public string Pose;          // ex. candeia:base
        public int X, Y;             // pivo no mundo da locacao
        public int EscalaCenti = 10000;
        public int RotacaoCg;
        public bool Espelho;
        public string SuporteTipo, SuporteRef; public int SuporteTol = 40;
        public bool SangriaBorda;
        public string PerfilSombra;
        public string ChamaPose;     // sub-peca chama (ex. candeia:chama)
        public int ChamaAcende = -1; // quadro em que acende (invisivel antes)
        public bool HaloDeclarado;   // halo R G B raio alfa | halo nao
        public bool HaloNao;
        public int HaloR = 255, HaloG = 190, HaloB = 90, HaloRaio = 260, HaloAlfa = 90, HaloSeed;
    }
    sealed class Locacao
    {
        public int Linha;
        public string Nome;
        public List<ItemLocacao> Itens = new List<ItemLocacao>();
        public Dictionary<string, int[]> Moveis = new Dictionary<string, int[]>(); // id -> {topoX, topoY} mundo
    }
    sealed class PoseInfo
    {
        public string Nome; public string Arquivo; public int PivoX, PivoY; public Bitmap Img;
        // metadados opcionais do sidecar (Etapa 2): olhar alimenta o detector de
        // moonwalk; postura agrupa irmaos no validador e na escala x profundidade.
        // Ausente = sem aviso daquela trava (nunca erro).
        public string Olhar;   // esquerda | direita | frente
        public string Postura; // em-pe | sentado | ajoelhado | busto | objeto | quadrupede | deitado
        public string Folha;   // caminho relativo ao projeto, pra cor de fundo e borda da folha
        public int RetX, RetY, RetW, RetH;
        // extrator versionado (Etapa 4/A2): pad declarado e hash do PNG.
        // Com pad, retangulo = caixa da figura na folha (sem padding),
        // PNG = retangulo + 2*pad e pivo em coordenadas do PNG.
        // Ausente = sidecar legado (retangulo ja inclui o padding).
        public int Pad = -1;
        public string HashPng;
        public bool PivoManual; // dobradica/pivo escolhido a mao: recalcular-pivos nao move
        // direcao (Bloco 3): gaze e o olhar da pintura (separado de facing, a
        // direcao do corpo); canFlip -1 nao declarado, 0 proibido, 1 permitido.
        public string Gaze;    // esquerda | direita | frente (ausente = usa Olhar)
        public string Facing;  // esquerda | direita | frente
        public int CanFlip = -1;
        public int CabecaX = -1, CabecaY, CabecaW, CabecaH; // caixa da cabeca em px do PNG
        public int CorpoPx;    // medida do corpo nesta pose (poseBase trava a razao)
        public int PeApoioX = -1, PeApoioY = -1; // pe de apoio em px do PNG
        public int FatorPoseBasePermil = 1000; // multiplicador de escala herdado da poseBase
        public int CaixaMinX, CaixaMinY, CaixaMaxX, CaixaMaxY; // caixa opaca, calculada na carga
        public int ApoioMinX, ApoioMaxX, ApoioMaxY; // caixa de apoio alfa>80 (M1: linha de contato real da sombra)
        public Dictionary<string, int[]> Ancoras = new Dictionary<string, int[]>(); // "mao" -> {x,y} px do PNG
        // travas 2.13.0: "sockets" no sidecar e sinonimo de "ancoras" (uniao;
        // mesmo nome com coordenada diferente = erro). "requerOperador": true
        // = objeto que so existe na mao de alguem (cabo, ferramenta): trilha
        // sem suporte ator:... nem sangriaBorda reprova em travas estritas.
        // "perfilSombra": rasteiro|em_pe|apoiado|sem_sombra (trilha vence).
        public bool RequerOperador;
        public bool OpacaIntencional; // "opacaIntencional": true - pose sem transparencia de proposito (insert/fundo), isenta do aviso de pose opaca
        public string PerfilSombra;
        public string GazeEfetivo { get { return Gaze ?? Olhar; } }
    }
    // Sidecar de cenario (<nome-da-camada>.cenario.json ao lado do PNG da
    // camada): o chao de verdade da cena, em coordenadas do mestre (o mesmo
    // espaco do "em X Y" das trilhas). Sem sidecar, nenhuma trava de chao.
    sealed class CenarioInfo
    {
        public List<int[]> WalkablePoly = new List<int[]>(); // poligono do chao caminhavel
        public int HorizonteY = -1;
        public int RefY = -1;            // y do pe na referencia de profundidade
        public int RefEscalaCenti = 10000; // escala esperada no pe de referencia
        public int RefAltura;            // altura renderizada de referencia (informativo)
        public string Tipo;              // "tipo": "aereo" no sidecar tambem isenta do walkablePoly
        // "janelas": [{x,y,w,h,forca}] no sidecar - vaos de janela em px do
        // MESTRE (plano parallax 100); cena com tint-cena escurece/azula so
        // o vao. forca ausente = 60.
        public List<int[]> Janelas = new List<int[]>();
    }
    sealed class Episodio
    {
        public string Diretorio;
        public int Fps = 24, QuadroW = 1080, QuadroH = 1920, QuadrosTotal;
        public List<string> Elenco = new List<string>();
        public List<string> Objetos = new List<string>(); // props: pivo livre, rotacao -360..360, sem fala
        public Dictionary<string, string> Acervo = new Dictionary<string, string>(); // nome -> caminho relativo
        public List<Cena> Cenas = new List<Cena>();
        public Dictionary<string, PoseInfo> Poses = new Dictionary<string, PoseInfo>();
        public Dictionary<string, string> PoseBase = new Dictionary<string, string>(); // personagem -> pose base do manifesto
        public Dictionary<string, Bitmap> Bitmaps = new Dictionary<string, Bitmap>(); // caminho absoluto -> bitmap
        public List<string> Erros = new List<string>();
        public List<string> Avisos = new List<string>();
        public List<string> ErrosEstritos = new List<string>(); // aviso fora do estrito, erro no --estrito (sem aceitos.txt)
        public List<string> BeatsObrigatorios = new List<string>(); public List<string> BeatsOpcionais = new List<string>();
        public Dictionary<string, Locacao> Locacoes = new Dictionary<string, Locacao>();
        public List<CueAudio> CuesAudio = new List<CueAudio>();
        public List<Legenda> Legendas = new List<Legenda>();
        // rastreio de linha do roteiro pros erros (parser/conferir)
        public int LinhaAtual;
        public Dictionary<string, int> LinhaAcervo = new Dictionary<string, int>();
        public Dictionary<string, int> LinhaCadastro = new Dictionary<string, int>(); // elenco/objetos
        public Dictionary<string, int> LinhaMotor = new Dictionary<string, int>(); // fps/quadro/quadros
    }

    static class Texto
    {
        // prefixo "linha N: " pros erros rastreaveis (0 = sem linha conhecida)
        public static string L(int linha) { return linha > 0 ? "linha " + linha + ": " : ""; }
        public static bool IdValido(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 64) return false;
            if (s[0] < 'a' || s[0] > 'z') return false;
            if (s[s.Length - 1] == '-' || s[s.Length - 1] == '_') return false;
            foreach (char c in s) if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-')) return false;
            return true;
        }
        public static bool CaminhoValido(string p)
        {
            if (string.IsNullOrEmpty(p) || p.StartsWith("/") || p.StartsWith("\\") || p.Contains("\\")) return false;
            if (p.Length > 1 && p[1] == ':') return false;
            foreach (string seg in p.Split('/')) if (seg == "..") return false;
            return true;
        }
        // "48q" -> 48 ; "2s"/"0.5s" -> segundos*fps exato, senao erro
        public static bool Duracao(string tok, int fps, out int quadros, out string erro)
        {
            quadros = 0; erro = null;
            if (tok.EndsWith("q"))
            {
                if (!int.TryParse(tok.Substring(0, tok.Length - 1), out quadros)) { erro = "duracao invalida: " + tok; return false; }
                return true;
            }
            if (tok.EndsWith("s"))
            {
                string num = tok.Substring(0, tok.Length - 1);
                // fracao exata: parte inteira e decimal
                long den = 1; long numer;
                int dot = num.IndexOf('.');
                if (dot < 0) { if (!long.TryParse(num, out numer)) { erro = "duracao invalida: " + tok; return false; } }
                else
                {
                    string ip = num.Substring(0, dot), fp = num.Substring(dot + 1);
                    for (int i = 0; i < fp.Length; i++) den *= 10;
                    long a, b;
                    if (!long.TryParse(ip.Length == 0 ? "0" : ip, out a) || !long.TryParse(fp, out b)) { erro = "duracao invalida: " + tok; return false; }
                    numer = a * den + b;
                }
                long total = numer * fps;
                if (total % den != 0) { erro = "duracao nao fecha quadro inteiro: " + tok; return false; }
                quadros = (int)(total / den);
                return true;
            }
            erro = "duracao sem unidade (use q ou s): " + tok;
            return false;
        }
        public static readonly HashSet<string> Easings = new HashSet<string> { "corte", "linear", "entrada", "saida", "entrada-saida", "segura", "mola" };
        public static readonly HashSet<string> Pecas = new HashSet<string> { "cabeca", "braco", "perna", "mao", "tronco", "olho", "pescoco" };
        // interpolacao inteira, divisao em direcao a zero, pontas exatas
        public static int Interp(int a, int b, int num, int den, string easing, bool fluida)
        {
            if (den <= 0) return b;
            if (num <= 0) return a;
            if (num >= den) return b;
            long dv = (long)b - a;
            long n = num, d = den;
            long v;
            switch (easing)
            {
                case "corte":
                    if (!fluida) v = dv * n / d; else return a; // em twos, corte = rampa degrau (amostrada no par); em fluida, segura
                    break;
                case "linear": v = dv * n / d; break;
                case "entrada": v = dv * n * n / (d * d); break;
                case "saida": v = dv * (2 * n * d - n * n) / (d * d); break;
                case "entrada-saida":
                    if (2 * n < d) v = dv * 2 * n * n / (d * d);
                    else v = dv - dv * 2 * (d - n) * (d - n) / (d * d);
                    break;
                case "segura": return a; // pausa real: segura o valor ate a chave seguinte
                case "mola":
                    // spring deterministico: avanca, passa do alvo (overshoot ~12%
                    // do deslocamento), volta e assenta. Tabela de ancoras do
                    // restante em permil, interpolada linearmente; pontas exatas.
                    v = dv * MolaProgressoPermil((int)(n * 1000 / d)) / 1000;
                    break;
                default: v = dv * n / d; break;
            }
            return a + (int)v;
        }
        // Progresso da mola em permil pra u = tempo normalizado 0..1000.
        // Ancoras (u, progresso): passa de 1000 no overshoot e assenta em 1000.
        static readonly int[][] MolaAncoras = {
            new[] { 0, 0 }, new[] { 350, 1120 }, new[] { 600, 950 },
            new[] { 800, 1020 }, new[] { 1000, 1000 } };
        public static int MolaProgressoPermil(int u)
        {
            if (u <= 0) return 0;
            if (u >= 1000) return 1000;
            for (int i = 1; i < MolaAncoras.Length; i++)
            {
                if (u > MolaAncoras[i][0]) continue;
                int u0 = MolaAncoras[i - 1][0], p0 = MolaAncoras[i - 1][1];
                int u1 = MolaAncoras[i][0], p1 = MolaAncoras[i][1];
                return p0 + (p1 - p0) * (u - u0) / (u1 - u0);
            }
            return 1000;
        }
        // Escala do roteiro em por cento ("100", "100.5", "100.55") -> centipercent
        // inteiro (10000, 10050, 10055). Duas casas no maximo: gramatica legivel,
        // conta inteira, respiracao sem degrau de 0,1%.
        public static bool EscalaCenti(string tok, out int centi)
        {
            centi = 0;
            int dot = tok.IndexOf('.');
            if (dot < 0)
            {
                int v;
                if (!int.TryParse(tok, out v)) return false;
                centi = v * 100;
                return true;
            }
            string ip = tok.Substring(0, dot), fp = tok.Substring(dot + 1);
            if (fp.Length < 1 || fp.Length > 2) return false;
            int a, b;
            if (!int.TryParse(ip.Length == 0 || ip == "-" ? "0" : ip, out a) || !int.TryParse(fp, out b)) return false;
            if (fp.Length == 1) b *= 10;
            centi = a * 100 + (ip.StartsWith("-") ? -b : b);
            return true;
        }
        public static string FormatarEscala(int centi)
        {
            int inteiro = centi / 100, resto = Math.Abs(centi % 100);
            if (resto == 0) return inteiro.ToString();
            if (resto % 10 == 0) return inteiro + "." + (resto / 10);
            return inteiro + "." + resto.ToString("D2");
        }
        // Rotacao do roteiro em graus ("2", "1.5", "-0.25") -> centigraus inteiro.
        public static bool RotacaoCentigraus(string tok, out int centigraus)
        {
            return EscalaCenti(tok, out centigraus); // mesma gramatica decimal de 2 casas
        }
        public static string FormatarRotacao(int centigraus)
        {
            return FormatarEscala(centigraus);
        }
        // Seno em permil, tabela fixa de grau em grau: macro deterministica em
        // qualquer plataforma, sem depender do libm.
        static readonly int[] SenoGrau = {
            0, 17, 35, 52, 70, 87, 105, 122, 139, 156, 174, 191, 208, 225, 242, 259,
            276, 292, 309, 326, 342, 358, 375, 391, 407, 423, 438, 454, 469, 485, 500,
            515, 530, 545, 559, 574, 588, 602, 616, 629, 643, 656, 669, 682, 695, 707,
            719, 731, 743, 755, 766, 777, 788, 799, 809, 819, 829, 839, 848, 857, 866,
            875, 883, 891, 899, 906, 914, 921, 927, 934, 940, 946, 951, 956, 961, 966,
            970, 974, 978, 982, 985, 988, 990, 993, 995, 996, 998, 999, 999, 1000, 1000 };
        // sin(2*pi*num/den) em permil, -1000..1000
        public static int SenoPermil(int num, int den)
        {
            if (den <= 0) return 0;
            int graus = (int)((long)(num % den) * 360 / den);
            if (graus < 0) graus += 360;
            if (graus <= 90) return SenoGrau[graus];
            if (graus <= 180) return SenoGrau[180 - graus];
            if (graus <= 270) return -SenoGrau[graus - 180];
            return -SenoGrau[360 - graus];
        }
        // sin(pi*num/den) em permil, 0..1000 (meia onda do passo/respiracao)
        public static int SenoMeiaOndaPermil(int num, int den)
        {
            if (den <= 0) return 0;
            int graus = (int)((long)Math.Max(0, Math.Min(num, den)) * 180 / den);
            return graus <= 90 ? SenoGrau[graus] : SenoGrau[180 - graus];
        }
    }

    // ============================== PARSER + CONFERENCIA ==============================
    static class Carregador
    {
        public static bool EhFolhaBruta(string caminho)
        {
            string c=(caminho??"").Replace('\\','/').ToLowerInvariant();
            string nome=c.Substring(c.LastIndexOf('/')+1);
            return c.Contains("/folhas/") || nome.StartsWith("folha-") || nome.StartsWith("folha_") || nome.Contains("folha-contato") || nome.Contains("sprite-sheet") || nome.Contains("spritesheet");
        }
        public static Episodio Carregar(string caminhoMd)
        {
            var ep = new Episodio();
            ep.Diretorio = Path.GetDirectoryName(Path.GetFullPath(caminhoMd));
            string[] linhas = File.ReadAllLines(caminhoMd);
            string secao = null, sub = null;
            Cena cena = null; Trilha trilha = null; Fala fala = null; Locacao locacao = null;
            int cenaEsperada = 1;
            for (int li = 0; li < linhas.Length; li++)
            {
                string raw = linhas[li];
                ep.LinhaAtual = li + 1;
                string t = raw.Trim();
                if (t.Length == 0 || t.StartsWith(">")) continue;
                if (t.StartsWith("### "))
                {
                    sub = t.Substring(4).Trim();
                    trilha = null; fala = null;
                    if (cena == null) { ep.Erros.Add(Texto.L(li + 1) + "subsecao fora de cena: " + t); continue; }
                    if (sub.StartsWith("Trilha ")) { trilha = new Trilha { Linha = li + 1, Personagem = sub.Substring(7).Trim() }; cena.Trilhas.Add(trilha); }
                    else if (sub.StartsWith("Fala ")) { fala = new Fala { Linha = li + 1, Personagem = sub.Substring(5).Trim() }; cena.Falas.Add(fala); }
                    else if (sub == "Camadas" || sub == "Camera") { }
                    else ep.Erros.Add(Texto.L(li + 1) + "subsecao desconhecida: " + t);
                    continue;
                }
                if (t.StartsWith("## "))
                {
                    string nome = t.Substring(3).Trim();
                    sub = null; trilha = null; fala = null; cena = null; locacao = null;
                    if (nome == "Motor" || nome == "Elenco" || nome == "Objetos" || nome == "Acervo" || nome == "Audio") secao = nome;
                    else if (nome.StartsWith("Locacao "))
                    {
                        secao = "Locacao";
                        string nomeLoc = nome.Substring(8).Trim();
                        if (!Texto.IdValido(nomeLoc)) ep.Erros.Add(Texto.L(li + 1) + "nome de locacao invalido: " + nomeLoc);
                        if (ep.Locacoes.ContainsKey(nomeLoc)) { ep.Erros.Add(Texto.L(li + 1) + "locacao repetida: " + nomeLoc); locacao = ep.Locacoes[nomeLoc]; }
                        else { locacao = new Locacao { Linha = li + 1, Nome = nomeLoc }; ep.Locacoes[nomeLoc] = locacao; }
                    }
                    else if (nome.StartsWith("Cena "))
                    {
                        secao = "Cena";
                        cena = new Cena { Linha = li + 1 };
                        int num;
                        if (int.TryParse(nome.Substring(5).Trim(), out num)) cena.Numero = num; else cena.Numero = cenaEsperada;
                        cenaEsperada++;
                        ep.Cenas.Add(cena);
                    }
                    else { secao = "?"; ep.Erros.Add(Texto.L(li + 1) + "secao desconhecida: " + t); }
                    continue;
                }
                if (t.StartsWith("# ")) continue; // titulo
                if (!t.StartsWith("- ")) { ep.Erros.Add(Texto.L(li + 1) + "linha fora da gramatica: " + t); continue; }
                string corpo = t.Substring(2).Trim();
                int errosAntes = ep.Erros.Count;
                try
                {
                    if (secao == "Motor") ParseMotor(ep, corpo);
                    else if (secao == "Elenco") { if (Texto.IdValido(corpo)) { ep.Elenco.Add(corpo); if (!ep.LinhaCadastro.ContainsKey(corpo)) ep.LinhaCadastro[corpo] = li + 1; } else ep.Erros.Add("id de elenco invalido: " + corpo); }
                    else if (secao == "Objetos") { if (Texto.IdValido(corpo)) { ep.Objetos.Add(corpo); if (!ep.LinhaCadastro.ContainsKey(corpo)) ep.LinhaCadastro[corpo] = li + 1; } else ep.Erros.Add("id de objeto invalido: " + corpo); }
                    else if (secao == "Acervo") ParseAcervo(ep, corpo);
                    else if (secao == "Audio") ParseAudioLegenda(ep, null, corpo);
                    else if (secao == "Locacao" && locacao != null) ParseLocacao(ep, locacao, corpo);
                    else if (secao == "Cena" && cena != null)
                    {
                        if (sub == null) ParseCenaProp(ep, cena, corpo);
                        else if (sub == "Camadas") ParseCamada(ep, cena, corpo);
                        else if (sub == "Camera") ParseCamera(ep, cena, corpo);
                        else if (sub.StartsWith("Trilha ") && trilha != null) ParseTrilha(ep, cena, trilha, corpo);
                        else if (sub.StartsWith("Fala ") && fala != null) ParseFala(ep, cena, fala, corpo);
                        else ep.Erros.Add("linha em subsecao inesperada: " + corpo);
                    }
                    else ep.Erros.Add("linha fora de secao: " + corpo);
                }
                catch (Exception ex) { ep.Erros.Add(Texto.L(li + 1) + "(" + corpo + "): " + ex.Message); }
                // erro que o parser anotou sem lancar (acervo repetido, id
                // invalido...) ganha a linha daqui: nenhum erro de parser
                // sai sem "linha N:".
                for (int ei = errosAntes; ei < ep.Erros.Count; ei++)
                {
                    string eAtual = ep.Erros[ei];
                    bool jaTemLinha = eAtual.StartsWith("linha ") && eAtual.Length > 6 && char.IsDigit(eAtual[6]);
                    if (!jaTemLinha) ep.Erros[ei] = Texto.L(li + 1) + eAtual;
                }
            }
            Conferencia(ep);
            return ep;
        }
        static void ParseMotor(Episodio ep, string c)
        {
            if (c.StartsWith("fps:")) { ep.Fps = int.Parse(c.Substring(4).Trim()); ep.LinhaMotor["fps"] = ep.LinhaAtual; }
            else if (c.StartsWith("quadro:")) { var p = c.Substring(7).Trim().Split(' '); ep.QuadroW = int.Parse(p[0]); ep.QuadroH = int.Parse(p[1]); ep.LinhaMotor["quadro"] = ep.LinhaAtual; }
            else if (c.StartsWith("quadros:")) { ep.QuadrosTotal = int.Parse(c.Substring(8).Trim()); ep.LinhaMotor["quadros"] = ep.LinhaAtual; }
            else if (c.StartsWith("origem:") || c.StartsWith("eixo-y:")) { }
            else throw new Exception("chave de Motor desconhecida");
        }
        static void ParseAcervo(Episodio ep, string c)
        {
            int eq = c.IndexOf('=');
            if (eq < 0) throw new Exception("acervo sem '='");
            string nome = c.Substring(0, eq).Trim(), caminho = c.Substring(eq + 1).Trim();
            if (!Texto.CaminhoValido(caminho)) throw new Exception("caminho invalido no acervo: " + caminho);
            if (ep.Acervo.ContainsKey(nome)) { ep.Erros.Add("chave repetida no acervo: " + nome + " (a segunda entrada nao sobrescreve a primeira)"); return; }
            if (EhFolhaBruta(caminho)) ep.Erros.Add(Texto.L(ep.LinhaAtual) + "FOLHA_COMO_SPRITE: acervo " + nome + " aponta pra folha bruta (" + caminho + "); extraia poses individuais");
            ep.Acervo[nome] = caminho;
            ep.LinhaAcervo[nome] = ep.LinhaAtual;
        }
        // Audio/legenda opt-in: "narracao|sfx|musica: <arquivo> em <tempo>
        // [volume N]" e "legenda: <inicio>..<fim> <texto>". cena null =
        // tempo absoluto (## Audio); senao tempo local da cena. Tempo em
        // q ou s exato, como duracao. Arquivo relativo ao projeto.
        static void ParseAudioLegenda(Episodio ep, Cena cena, string c)
        {
            if (c.StartsWith("legenda:"))
            {
                string resto = c.Substring(8).Trim();
                int esp = resto.IndexOf(' ');
                if (esp < 0) throw new Exception("legenda mal formada (legenda: 0q..72q texto)");
                string faixa = resto.Substring(0, esp), texto = resto.Substring(esp + 1).Trim();
                int pp = faixa.IndexOf("..");
                if (pp < 0 || texto.Length == 0) throw new Exception("legenda mal formada (legenda: 0q..72q texto)");
                int ini, fim; string err;
                if (!Texto.Duracao(faixa.Substring(0, pp), ep.Fps, out ini, out err)) throw new Exception("legenda: " + err);
                if (!Texto.Duracao(faixa.Substring(pp + 2), ep.Fps, out fim, out err)) throw new Exception("legenda: " + err);
                if (ini < 0 || fim <= ini) throw new Exception("legenda com faixa invalida (fim tem de ser depois do inicio): " + faixa);
                ep.Legendas.Add(new Legenda { Linha = ep.LinhaAtual, Inicio = ini, Fim = fim, Texto = texto, Cena = cena });
                return;
            }
            string tipo = null;
            foreach (string t in new[] { "narracao", "sfx", "musica" })
                if (c.StartsWith(t + ":")) tipo = t;
            if (tipo == null) throw new Exception("linha de audio desconhecida (narracao:, sfx:, musica: ou legenda:)");
            var p = c.Substring(tipo.Length + 1).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 3 || p[1] != "em") throw new Exception(tipo + " mal formado (" + tipo + ": audio/arquivo.wav em 0q [volume N])");
            if (!Texto.CaminhoValido(p[0])) throw new Exception("caminho invalido em " + tipo + ": " + p[0]);
            int inicio; string errA;
            if (!Texto.Duracao(p[2], ep.Fps, out inicio, out errA)) throw new Exception(tipo + ": " + errA);
            if (inicio < 0) throw new Exception(tipo + " com inicio negativo: " + p[2]);
            int volume = 100;
            for (int i = 3; i < p.Length; i += 2)
            {
                if (p[i] != "volume" || i + 1 >= p.Length) throw new Exception("token desconhecido em " + tipo + ": " + p[i] + " (use volume N)");
                volume = int.Parse(p[i + 1]);
                if (volume < 0 || volume > 200) throw new Exception("volume fora de 0..200 em " + tipo + ": " + volume);
            }
            ep.CuesAudio.Add(new CueAudio { Linha = ep.LinhaAtual, Tipo = tipo, Arquivo = p[0], Inicio = inicio, Volume = volume, Cena = cena });
        }
        // Suporte: "chao" | "movel:<id> [tol N]" | "ator:<nome>.<socket>".
        // Devolve quantos tokens consumiu. tol padrao 40px mundo.
        static int ParseSuporteTokens(string[] p, int i, out string tipo, out string referencia, out int tol)
        {
            tipo = null; referencia = null; tol = 40;
            if (i >= p.Length) throw new Exception("suporte sem valor (chao, movel:<id> ou ator:<nome>.<socket>)");
            string v = p[i];
            if (v == "chao") { tipo = "chao"; return 1; }
            if (v.StartsWith("movel:"))
            {
                tipo = "movel"; referencia = v.Substring(6);
                if (!Texto.IdValido(referencia)) throw new Exception("suporte movel com id invalido: " + v);
                if (i + 2 < p.Length && p[i + 1] == "tol") { tol = int.Parse(p[i + 2]); if (tol < 0 || tol > 400) throw new Exception("tol de suporte fora de 0..400"); return 3; }
                return 1;
            }
            if (v.StartsWith("ator:"))
            {
                tipo = "ator"; referencia = v.Substring(5);
                string dono, pose, socket;
                ParseAlvoRef(referencia, out dono, out pose, out socket);
                if (pose != null) throw new Exception("suporte ator nao aceita pose fixa (use ator:<nome>.<socket>): " + v);
                return 1;
            }
            throw new Exception("suporte invalido (chao, movel:<id> ou ator:<nome>.<socket>): " + v);
        }
        // Referencia de socket: "<dono>.<socket>" (pose atual do dono) ou
        // "<dono>:<pose>.<socket>" (pose fixa, ex. miriam:m07.moeda_dedos).
        static void ParseAlvoRef(string v, out string dono, out string pose, out string socket)
        {
            dono = null; pose = null; socket = null;
            int ponto = v.LastIndexOf('.');
            if (ponto <= 0 || ponto == v.Length - 1) throw new Exception("referencia de socket mal formada (nome.socket ou nome:pose.socket): " + v);
            string esquerda = v.Substring(0, ponto);
            socket = v.Substring(ponto + 1);
            int dois = esquerda.IndexOf(':');
            if (dois >= 0) { dono = esquerda.Substring(0, dois); pose = esquerda.Substring(dois + 1); }
            else dono = esquerda;
            if (!Texto.IdValido(dono) || !Texto.IdValido(socket)) throw new Exception("referencia de socket com nome invalido: " + v);
            if (pose != null && pose.Length == 0) throw new Exception("referencia de socket sem pose: " + v);
        }
        static string PerfilSombraValido(string v)
        {
            if (v == "rasteiro" || v == "em_pe" || v == "apoiado" || v == "sem_sombra") return v;
            throw new Exception("perfilSombra invalido (rasteiro, em_pe, apoiado ou sem_sombra): " + v);
        }
        // Secao ## Locacao <nome>:
        //   - movel banquinho: topo 540 1200
        //   - item candeia: pose candeia:base em 540 1200 escala 100 suporte movel:banquinho
        //   - item candeia: pose candeia:base em 540 1200 escala 100 suporte movel:banquinho chama candeia:chama acende 18q
        // Coordenadas = mundo da locacao (espaco do palco 1080x1920).
        // Item nome == dono da pose (identidade do acervo, como a trilha).
        static void ParseLocacao(Episodio ep, Locacao loc, string c)
        {
            if (c.StartsWith("movel "))
            {
                string resto = c.Substring(6).Trim();
                int dois = resto.IndexOf(':');
                if (dois <= 0) throw new Exception("movel mal formado (movel <id>: topo X Y): " + c);
                string id = resto.Substring(0, dois).Trim();
                if (!Texto.IdValido(id)) throw new Exception("movel com id invalido: " + id);
                var p = resto.Substring(dois + 1).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length != 3 || p[0] != "topo") throw new Exception("movel mal formado (movel <id>: topo X Y): " + c);
                if (loc.Moveis.ContainsKey(id)) throw new Exception("movel repetido na locacao " + loc.Nome + ": " + id);
                loc.Moveis[id] = new[] { int.Parse(p[1]), int.Parse(p[2]) };
                return;
            }
            if (c.StartsWith("item "))
            {
                string resto = c.Substring(5).Trim();
                int dois = resto.IndexOf(':');
                if (dois <= 0) throw new Exception("item mal formado (item <nome>: pose <dono:pose> em X Y escala N suporte ...): " + c);
                var item = new ItemLocacao { Linha = ep.LinhaAtual, Nome = resto.Substring(0, dois).Trim() };
                if (!Texto.IdValido(item.Nome)) throw new Exception("item com nome invalido: " + item.Nome);
                foreach (var outro in loc.Itens) if (outro.Nome == item.Nome) throw new Exception("item repetido na locacao " + loc.Nome + ": " + item.Nome);
                var p = resto.Substring(dois + 1).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                bool temPose = false, temPos = false;
                int i = 0;
                while (i < p.Length)
                {
                    if (p[i] == "pose") { item.Pose = p[i + 1]; temPose = true; i += 2; }
                    else if (p[i] == "em") { item.X = int.Parse(p[i + 1]); item.Y = int.Parse(p[i + 2]); temPos = true; i += 3; }
                    else if (p[i] == "escala")
                    {
                        int v; if (!Texto.EscalaCenti(p[i + 1], out v)) throw new Exception("escala de item invalida: " + p[i + 1]);
                        item.EscalaCenti = v; i += 2;
                    }
                    else if (p[i] == "rotacao")
                    {
                        int v; if (!Texto.RotacaoCentigraus(p[i + 1], out v)) throw new Exception("rotacao de item invalida: " + p[i + 1]);
                        item.RotacaoCg = v; i += 2;
                    }
                    else if (p[i] == "espelho") { item.Espelho = p[i + 1] == "sim"; i += 2; }
                    else if (p[i] == "suporte")
                    {
                        string tipo, referencia; int tol;
                        int usados = ParseSuporteTokens(p, i + 1, out tipo, out referencia, out tol);
                        item.SuporteTipo = tipo; item.SuporteRef = referencia; item.SuporteTol = tol;
                        i += 1 + usados;
                    }
                    else if (p[i] == "sangriaBorda") { item.SangriaBorda = p[i + 1] == "true"; i += 2; }
                    else if (p[i] == "perfilSombra") { item.PerfilSombra = PerfilSombraValido(p[i + 1]); i += 2; }
                    else if (p[i] == "chama")
                    {
                        item.ChamaPose = p[i + 1]; i += 2;
                        if (i + 1 < p.Length && p[i] == "acende")
                        {
                            int q; string err;
                            if (!Texto.Duracao(p[i + 1], ep.Fps, out q, out err)) throw new Exception(err);
                            item.ChamaAcende = q; i += 2;
                        }
                        else item.ChamaAcende = 0;
                    }
                    else if (p[i] == "halo")
                    {
                        item.HaloDeclarado = true;
                        if (p[i + 1] == "nao") { item.HaloNao = true; i += 2; }
                        else
                        {
                            item.HaloR = int.Parse(p[i + 1]); item.HaloG = int.Parse(p[i + 2]); item.HaloB = int.Parse(p[i + 3]);
                            item.HaloRaio = int.Parse(p[i + 4]); item.HaloAlfa = int.Parse(p[i + 5]);
                            i += 6;
                            if (i + 1 < p.Length && p[i] == "seed") { item.HaloSeed = int.Parse(p[i + 1]); i += 2; }
                        }
                    }
                    else throw new Exception("token desconhecido em item de locacao: " + p[i]);
                }
                if (!temPose || !temPos) throw new Exception("item de locacao sem pose/em: " + c);
                int doisPose = item.Pose.IndexOf(':');
                if (doisPose <= 0 || item.Pose.Substring(0, doisPose) != item.Nome)
                    throw new Exception("item " + item.Nome + " com pose de outro dono (" + item.Pose + "); item e dono da pose tem de ser o mesmo nome");
                if (item.ChamaPose != null && !item.ChamaPose.StartsWith(item.Nome + ":"))
                    throw new Exception("chama do item " + item.Nome + " com pose de outro dono: " + item.ChamaPose);
                if (item.EscalaCenti < 2500 || item.EscalaCenti > 40000) throw new Exception("escala de item fora de 25..400: " + c);
                loc.Itens.Add(item);
                return;
            }
            throw new Exception("linha de locacao desconhecida (movel ou item): " + c);
        }
        static void ParseCenaProp(Episodio ep, Cena cena, string c)
        {
            if (c.StartsWith("exposicao:")) { cena.Exposicao = c.Substring(10).Trim(); if (cena.Exposicao != "twos" && cena.Exposicao != "fluida") throw new Exception("exposicao invalida"); }
            else if (c.StartsWith("sombra:"))
            {
                string v = c.Substring(7).Trim();
                if (v == "sim" || v == "assada") cena.SombraModo = "assada";
                else if (v == "nao") cena.SombraModo = "nao";
                else if (v == "procedural") cena.SombraModo = "procedural";
                else if (v == "recorte") cena.SombraModo = "recorte";
                else if (v == "ambas") cena.SombraModo = "ambas";
                else throw new Exception("sombra invalida (sim, nao, procedural, recorte ou ambas)");
                cena.Sombra = cena.SombraModo != "nao";
            }
            else if (c.StartsWith("groundShadow:"))
            {
                string v = c.Substring(13).Trim();
                if (v == "false" || v == "nao") cena.SombraModo = "nao";
                else if (v == "true" || v == "sim") cena.SombraModo = "assada";
                else if (v == "procedural") cena.SombraModo = "procedural";
                else if (v == "recorte") cena.SombraModo = "recorte";
                else if (v == "ambas") cena.SombraModo = "ambas";
                else throw new Exception("groundShadow invalido (true, false, procedural, recorte ou ambas)");
                cena.Sombra = cena.SombraModo != "nao";
            }
            else if (c.StartsWith("ordem:"))
            {
                string v = c.Substring(6).Trim();
                if (v == "pe") cena.OrdemPe = true;
                else if (v == "roteiro") cena.OrdemPe = false;
                else throw new Exception("ordem invalida (roteiro ou pe)");
            }
            else if (c.StartsWith("chao:"))
            {
                string v = c.Substring(5).Trim();
                int mi = v.IndexOf(" motivo ");
                if (mi >= 0) { cena.ChaoMotivo = v.Substring(mi + 8).Trim(); v = v.Substring(0, mi).Trim(); }
                if (v == "terrestre" || v == "aereo") cena.ChaoTipo = v;
                else throw new Exception("chao invalido (terrestre ou aereo)");
            }
            else if (c.StartsWith("composicao:"))
            {
                string v = c.Substring(11).Trim();
                if (v == "premultiplicada") cena.ComposicaoPremult = true;
                else if (v == "legado") cena.ComposicaoPremult = false;
                else throw new Exception("composicao invalida (premultiplicada ou legado)");
            }
            else if (c.StartsWith("amostragem:")) { cena.Amostragem = c.Substring(11).Trim(); if (cena.Amostragem != "vizinho" && cena.Amostragem != "suave" && cena.Amostragem != "area" && cena.Amostragem != "area-borda") throw new Exception("amostragem invalida (vizinho, suave, area ou area-borda)"); }
            else if (c.StartsWith("tint-cena:"))
            {
                var p = c.Substring(10).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length != 4) throw new Exception("tint-cena mal formado (tint-cena: R G B forca%)");
                cena.TintCenaR = int.Parse(p[0]); cena.TintCenaG = int.Parse(p[1]); cena.TintCenaB = int.Parse(p[2]); cena.TintCenaForca = int.Parse(p[3]);
                if (cena.TintCenaR < 0 || cena.TintCenaR > 255 || cena.TintCenaG < 0 || cena.TintCenaG > 255 || cena.TintCenaB < 0 || cena.TintCenaB > 255 || cena.TintCenaForca < 0 || cena.TintCenaForca > 100)
                    throw new Exception("tint-cena fora da faixa (cor 0..255, forca 0..100; noite fria usa 50..70)");
            }
            else if (c.StartsWith("tint:"))
            {
                var p = c.Substring(5).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length != 4) throw new Exception("tint mal formado (tint: R G B forca%)");
                cena.TintR = int.Parse(p[0]); cena.TintG = int.Parse(p[1]); cena.TintB = int.Parse(p[2]); cena.TintForca = int.Parse(p[3]);
                if (cena.TintR < 0 || cena.TintR > 255 || cena.TintG < 0 || cena.TintG > 255 || cena.TintB < 0 || cena.TintB > 255 || cena.TintForca < 0 || cena.TintForca > 50)
                    throw new Exception("tint fora da faixa (cor 0..255, forca 0..50; o uso e 5..15)");
            }
            else if (c.StartsWith("vinheta:"))
            {
                cena.Vinheta = int.Parse(c.Substring(8).Trim());
                if (cena.Vinheta < 0 || cena.Vinheta > 60) throw new Exception("vinheta fora de 0..60 (%)");
            }
            else if (c.StartsWith("particulas:"))
            {
                // particulas: poeira N seed S [area x y w h] [raio R] [alfa A]
                var p = c.Substring(11).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 4 || p[0] != "poeira") throw new Exception("particulas mal formadas (particulas: poeira N seed S)");
                cena.PartQtd = int.Parse(p[1]);
                int i = 2;
                while (i < p.Length)
                {
                    if (p[i] == "seed") { cena.PartSeed = int.Parse(p[i + 1]); i += 2; }
                    else if (p[i] == "area") { cena.PartX = int.Parse(p[i + 1]); cena.PartY = int.Parse(p[i + 2]); cena.PartW = int.Parse(p[i + 3]); cena.PartH = int.Parse(p[i + 4]); i += 5; }
                    else if (p[i] == "raio") { cena.PartRaio = int.Parse(p[i + 1]); i += 2; }
                    else if (p[i] == "alfa") { cena.PartAlfa = int.Parse(p[i + 1]); i += 2; }
                    else throw new Exception("token desconhecido em particulas: " + p[i]);
                }
                if (cena.PartQtd < 0 || cena.PartQtd > 2000 || cena.PartRaio < 1 || cena.PartRaio > 12 || cena.PartAlfa < 0 || cena.PartAlfa > 255)
                    throw new Exception("particulas fora da faixa (qtd 0..2000, raio 1..12, alfa 0..255)");
            }
            else if (c.StartsWith("duracao:"))
            {
                int q; string err;
                if (!Texto.Duracao(c.Substring(8).Trim(), ep.Fps, out q, out err)) throw new Exception(err);
                cena.Duracao = q; cena.LinhaDuracao = ep.LinhaAtual;
            }
            else if (c.StartsWith("transicao:"))
            {
                var p = c.Substring(10).Trim().Split(' ');
                cena.TransicaoTipo = p[0]; cena.LinhaTransicao = ep.LinhaAtual;
                if (p[0] == "corte") cena.TransicaoQuadros = 0;
                else if ((p[0] == "fade" || p[0] == "crossfade") && p.Length > 1)
                {
                    int q; string err;
                    if (!Texto.Duracao(p[1], ep.Fps, out q, out err)) throw new Exception(err);
                    cena.TransicaoQuadros = q;
                }
                else throw new Exception("transicao invalida");
            }
            else if (c.StartsWith("travas:"))
            {
                string v = c.Substring(7).Trim();
                if (v == "estritas") cena.TravasEstritas = true;
                else if (v == "normais") cena.TravasEstritas = false;
                else throw new Exception("travas invalido (estritas ou normais)");
            }
            else if (c.StartsWith("continuidade:")) { if (c.Substring(13).Trim()=="estrita") cena.ContinuidadeEstrita=true; else throw new Exception("continuidade invalida (estrita)"); }
            else if (c.StartsWith("luz:")) { string v=c.Substring(4).Trim(); if(v=="dia"||v=="noite") cena.Luz=v; else throw new Exception("luz invalida (dia ou noite)"); }
            else if (c.StartsWith("beat:")) cena.Beat = c.Substring(5).Trim();
            else if (c.StartsWith("beats_obrigatorios:")) { foreach(string bt in c.Substring(19).Split(',')) ep.BeatsObrigatorios.Add(bt.Trim()); }
            else if (c.StartsWith("beats_opcionais:")) { foreach(string bt in c.Substring(16).Split(',')) ep.BeatsOpcionais.Add(bt.Trim()); }
            else if (c.StartsWith("transicaoLuz:")) { string v=c.Substring(13).Trim(); if(!v.StartsWith("intencional motivo ")||v.Length<20) throw new Exception("transicaoLuz exige: intencional motivo <texto>"); cena.TransicaoLuzMotivo=v.Substring(19); }
            else if (c.StartsWith("eixo:")) { string v=c.Substring(5).Trim(); if(!v.StartsWith("atravessado motivo ")||v.Length<20) throw new Exception("eixo exige: atravessado motivo <texto>"); cena.EixoMotivo=v.Substring(19); }
            else if (c.StartsWith("repeticaoPose:")) { string v=c.Substring(14).Trim(); if(!v.StartsWith("intencional motivo ")||v.Length<20) throw new Exception("repeticaoPose exige: intencional motivo <texto>"); cena.RepeticaoPoseMotivo=v.Substring(19); }
            else if (c.StartsWith("locacao:"))
            {
                cena.LocacaoNome = c.Substring(8).Trim();
                if (!Texto.IdValido(cena.LocacaoNome)) throw new Exception("locacao com nome invalido: " + cena.LocacaoNome);
            }
            else if (c.StartsWith("usa:"))
            {
                string v = c.Substring(4).Trim();
                if (v == "todos") cena.UsaLocacao = null;
                else
                {
                    cena.UsaLocacao = new List<string>();
                    foreach (string nomeItem in v.Split(','))
                    {
                        string n = nomeItem.Trim();
                        if (!Texto.IdValido(n)) throw new Exception("usa com item invalido: " + n);
                        cena.UsaLocacao.Add(n);
                    }
                    if (cena.UsaLocacao.Count == 0) throw new Exception("usa vazio (use usa: todos ou lista de itens)");
                }
            }
            else if (c.StartsWith("acende:"))
            {
                // estado por cena do item da locacao: "- acende: candeia 18q"
                // (sem declarar, a chama ja nasce acesa na cena)
                var pa = c.Substring(7).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (pa.Length != 2 || !Texto.IdValido(pa[0])) throw new Exception("acende mal formado (acende: item Nq)");
                if (!pa[1].EndsWith("q") || !int.TryParse(pa[1].Substring(0, pa[1].Length - 1), out int acq)) throw new Exception("acende mal formado (acende: item Nq)");
                cena.AcendeCena[pa[0]] = acq;
            }
            else if (c.StartsWith("narracao:") || c.StartsWith("sfx:") || c.StartsWith("musica:") || c.StartsWith("legenda:"))
                ParseAudioLegenda(ep, cena, c); // tempo local da cena
            else throw new Exception("propriedade de cena desconhecida");
        }
        static void ParseCamada(Episodio ep, Cena cena, string c)
        {
            // nome: caminho parallax P
            int dois = c.IndexOf(':');
            if (dois < 0) throw new Exception("camada sem ':'");
            string nome = c.Substring(0, dois).Trim();
            string resto = c.Substring(dois + 1).Trim();
            var p = resto.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            // nome: caminho parallax P [espelho sim|nao] [plano frente|fundo]
            if (p.Length < 3 || p[1] != "parallax") throw new Exception("camada mal formada: " + c);
            if (!Texto.CaminhoValido(p[0])) throw new Exception("caminho invalido na camada: " + p[0]);
            if (EhFolhaBruta(p[0])) ep.Erros.Add(Texto.L(ep.LinhaAtual) + "FOLHA_COMO_SPRITE: camada " + nome + " aponta pra folha bruta (" + p[0] + ")");
            int par = int.Parse(p[2]);
            if (par < 0 || par > 200) throw new Exception("parallax fora de 0..200");
            bool espelho = false; string plano = null; int desfoque = 0;
            var janelas = new List<int[]>();
            for (int i = 3; i < p.Length; )
            {
                if (i + 1 >= p.Length) throw new Exception("camada mal formada: " + c);
                if (p[i] == "espelho" && (p[i + 1] == "sim" || p[i + 1] == "nao")) { espelho = p[i + 1] == "sim"; i += 2; }
                else if (p[i] == "plano" && (p[i + 1] == "frente" || p[i + 1] == "fundo")) { plano = p[i + 1]; i += 2; }
                else if (p[i] == "desfoque") { desfoque = int.Parse(p[i + 1]); if (desfoque < 0 || desfoque > 40) throw new Exception("desfoque fora de 0..40 (raio px)"); i += 2; }
                else if (p[i] == "janelaNoite")
                {
                    // janelaNoite x y w h forca - vao em px do bitmap da camada
                    if (i + 5 >= p.Length) throw new Exception("janelaNoite mal formada (janelaNoite x y w h forca): " + c);
                    int jx = int.Parse(p[i + 1]), jy = int.Parse(p[i + 2]), jw = int.Parse(p[i + 3]), jh = int.Parse(p[i + 4]), jf = int.Parse(p[i + 5]);
                    if (jw <= 0 || jh <= 0 || jf < 0 || jf > 100) throw new Exception("janelaNoite fora da faixa (w/h > 0, forca 0..100): " + c);
                    janelas.Add(new[] { jx, jy, jw, jh, jf });
                    i += 6;
                }
                else throw new Exception("camada mal formada: " + c);
            }
            var camada = new Camada { Linha = ep.LinhaAtual, Nome = nome, Caminho = p[0], Parallax = par, Espelho = espelho, Plano = plano, Desfoque = desfoque };
            camada.JanelasNoite.AddRange(janelas);
            cena.Camadas.Add(camada);
        }
        static void ParseCamera(Episodio ep, Cena cena, string c)
        {
            if (c.StartsWith("modo:")) { cena.CamModo = c.Substring(5).Trim(); if (cena.CamModo != "travada" && cena.CamModo != "pan" && cena.CamModo != "zoom") throw new Exception("modo de camera invalido"); }
            else if (c.StartsWith("zoom:")) { cena.CamZoom = int.Parse(c.Substring(5).Trim()); cena.LinhaZoom = ep.LinhaAtual; }
            else
            {
                // chave de camera: "48q em 120 0 [zoom 1500] [easing]" - zoom e easing opcionais, em qualquer ordem.
                // Chave sem zoom herda o zoom fixo da cena (linha "- zoom: N").
                var p = c.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                int q; string err;
                if (p.Length < 4 || p[1] != "em" || !Texto.Duracao(p[0], ep.Fps, out q, out err)) throw new Exception("chave de camera mal formada: " + c);
                var ch = new ChaveCamera { Quadro = q, X = int.Parse(p[2]), Y = int.Parse(p[3]) };
                int i = 4;
                while (i < p.Length)
                {
                    if (p[i] == "zoom") { if (ch.TemZoom) throw new Exception("zoom repetido na chave de camera: " + c); ch.TemZoom = true; ch.Zoom = int.Parse(p[i + 1]); i += 2; }
                    else if (Texto.Easings.Contains(p[i])) { if (ch.Easing != null) throw new Exception("easing repetido na chave de camera: " + c); ch.Easing = p[i]; i += 1; }
                    else throw new Exception("token desconhecido na chave de camera: " + p[i]);
                }
                cena.CamChaves.Add(ch); cena.CamChavesLinhas.Add(ep.LinhaAtual);
            }
        }
        static void ParseTrilha(Episodio ep, Cena cena, Trilha trilha, string c)
        {
            if (c.StartsWith("ancora:")) { trilha.Ancora = c.Substring(7).Trim(); return; }
            if (c.StartsWith("olha:")) { trilha.OlhaPara = c.Substring(5).Trim(); if (!Texto.IdValido(trilha.OlhaPara)) throw new Exception("olha: nome invalido: " + trilha.OlhaPara); return; }
            if (c.StartsWith("sombra:"))
            {
                string v = c.Substring(7).Trim();
                if (v == "sim" || v == "assada") trilha.SombraModo = "assada";
                else if (v == "nao" || v == "procedural" || v == "recorte" || v == "ambas") trilha.SombraModo = v;
                else throw new Exception("sombra de trilha invalida (assada, nao, procedural, recorte ou ambas)");
                return;
            }
            if (c.StartsWith("desfoque:"))
            {
                trilha.Desfoque = int.Parse(c.Substring(9).Trim());
                if (trilha.Desfoque < 0 || trilha.Desfoque > 40) throw new Exception("desfoque fora de 0..40 (raio px)");
                return;
            }
            if (c.StartsWith("preso:"))
            {
                // preso: nome.ancora [atraso N] - posicao das chaves vira deslocamento da ancora
                var pp = c.Substring(6).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                int ponto = pp[0].IndexOf('.');
                if (ponto <= 0) throw new Exception("preso mal formado (preso: nome.ancora)");
                trilha.PresoNome = pp[0].Substring(0, ponto); trilha.PresoAncora = pp[0].Substring(ponto + 1);
                if (!Texto.IdValido(trilha.PresoNome) || !Texto.IdValido(trilha.PresoAncora)) throw new Exception("preso com nome invalido: " + pp[0]);
                for (int i2 = 1; i2 < pp.Length; i2 += 2)
                {
                    if (pp[i2] == "atraso") { trilha.PresoAtraso = int.Parse(pp[i2 + 1]); if (trilha.PresoAtraso < 0 || trilha.PresoAtraso > 24) throw new Exception("atraso fora de 0..24 quadros"); }
                    else throw new Exception("token desconhecido em preso: " + pp[i2]);
                }
                return;
            }
            if (c.StartsWith("piscada:"))
            {
                var pp = c.Substring(8).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (pp[0] != "sim" && pp[0] != "nao") throw new Exception("piscada invalida (sim ou nao)");
                trilha.Piscada = pp[0] == "sim";
                for (int i2 = 1; i2 < pp.Length; i2 += 2)
                {
                    if (pp[i2] == "seed") trilha.PiscadaSeed = int.Parse(pp[i2 + 1]);
                    else throw new Exception("token desconhecido em piscada: " + pp[i2]);
                }
                return;
            }
            if (c.StartsWith("halo:"))
            {
                // halo: R G B raio alfa [seed N] - luz aditiva no pivo da trilha (candeia)
                var pp = c.Substring(5).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (pp.Length < 5) throw new Exception("halo mal formado (halo: R G B raio alfa)");
                trilha.TemHalo = true;
                trilha.HaloR = int.Parse(pp[0]); trilha.HaloG = int.Parse(pp[1]); trilha.HaloB = int.Parse(pp[2]);
                trilha.HaloRaio = int.Parse(pp[3]); trilha.HaloAlfa = int.Parse(pp[4]);
                for (int i2 = 5; i2 < pp.Length; i2 += 2)
                {
                    if (pp[i2] == "seed") trilha.HaloSeed = int.Parse(pp[i2 + 1]);
                    else if (pp[i2] == "alvo")
                    {
                        string dono, pose, socket;
                        ParseAlvoRef(pp[i2 + 1], out dono, out pose, out socket);
                        trilha.HaloAlvoDono = dono; trilha.HaloAlvoPose = pose; trilha.HaloAlvoSocket = socket;
                    }
                    else throw new Exception("token desconhecido em halo: " + pp[i2]);
                }
                if (trilha.HaloR < 0 || trilha.HaloR > 255 || trilha.HaloG < 0 || trilha.HaloG > 255 || trilha.HaloB < 0 || trilha.HaloB > 255
                    || trilha.HaloRaio < 10 || trilha.HaloRaio > 1200 || trilha.HaloAlfa < 0 || trilha.HaloAlfa > 255)
                    throw new Exception("halo fora da faixa (cor 0..255, raio 10..1200, alfa 0..255)");
                return;
            }
            if (c.StartsWith("noChao:"))
            {
                // noChao: false = o ator/prop nao esta no chao (na mao, sobre
                // movel, close/insert, busto): isento do walkablePoly no
                // conferir e na prancha, e sem sombra de chao do motor
                // (procedural/recorte/ambas). A sombra assada do PNG continua
                // valendo; pra apagar o veu assado declare tambem sombra: nao.
                string v = c.Substring(7).Trim();
                int mi2 = v.IndexOf(" motivo ");
                if (mi2 >= 0) { trilha.SemChaoMotivo = v.Substring(mi2 + 8).Trim(); v = v.Substring(0, mi2).Trim(); }
                if (v == "false") trilha.SemChao = true;
                else if (v == "true") trilha.SemChao = false;
                else throw new Exception("noChao invalido (false = fora do chao, true = no chao, o padrao)");
                return;
            }
            if (c.StartsWith("luminoso:"))
            {
                // luminoso: sim = VFX de luz (brilho): fora das passadas
                // normais e da sombra, desenhado depois do tint-cena com
                // blending aditivo, como o halo - o tint noturno nao apaga
                // nem escurece o brilho. Pose/transform/opacidade/efeito
                // continuam os da trilha. Ausente ou "nao" = ator normal.
                string v = c.Substring(9).Trim();
                if (v == "sim") trilha.Luminoso = true;
                else if (v == "nao") trilha.Luminoso = false;
                else throw new Exception("luminoso invalido (sim ou nao)");
                return;
            }
            if (c.StartsWith("suporte:"))
            {
                // suporte: chao | movel:<id> [tol N] | ator:<nome>.<socket>
                // Quem sustenta o objeto. Sem suporte nem sangriaBorda, objeto
                // flutua: erro em travas estritas, aviso fora delas.
                var pp = c.Substring(8).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                string tipo, referencia; int tol;
                int usados = ParseSuporteTokens(pp, 0, out tipo, out referencia, out tol);
                if (usados != pp.Length) throw new Exception("suporte com token sobrando: " + c);
                trilha.SuporteTipo = tipo; trilha.SuporteRef = referencia; trilha.SuporteTol = tol;
                return;
            }
            if (c.StartsWith("sangriaBorda:"))
            {
                string v = c.Substring(13).Trim();
                if (v == "true") trilha.SangriaBorda = true;
                else if (v == "false") trilha.SangriaBorda = false;
                else throw new Exception("sangriaBorda invalido (true ou false)");
                return;
            }
            if (c.StartsWith("alvo:"))
            {
                // alvo: dono.socket | dono:pose.socket - o pivo desta trilha
                // (VFX) nasce no socket do dono, com escala/rotacao/camera
                // dele; os marcos "em" viram deslocamento (0 0 em estritas).
                string dono, pose, socket;
                ParseAlvoRef(c.Substring(5).Trim(), out dono, out pose, out socket);
                trilha.AlvoDono = dono; trilha.AlvoPose = pose; trilha.AlvoSocket = socket;
                return;
            }
            if (c.StartsWith("perfilSombra:"))
            {
                trilha.PerfilSombra = PerfilSombraValido(c.Substring(13).Trim());
                return;
            }
            if (c.StartsWith("minMovimento:"))
            {
                string v = c.Substring(13).Trim();
                if (v == "livre") trilha.MinMovimentoLivre = true;
                else if (v == "exigido") trilha.MinMovimentoLivre = false;
                else throw new Exception("minMovimento invalido (livre ou exigido)");
                return;
            }
            if (c.StartsWith("subPeca ") || c.StartsWith("subPecas "))
            {
                ParseSubPeca(ep, trilha, c);
                return;
            }
            var p = c.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            // macro efeito: "- 24q efeito: puff duracao 12q seed 7" (ou brilho)
            if (p.Length >= 3 && (p[1] == "efeito:" || p[1].StartsWith("efeito:")))
            {
                int qe; string erre;
                if (!Texto.Duracao(p[0], ep.Fps, out qe, out erre)) throw new Exception(erre);
                string nomeEfeito = p[1] == "efeito:" ? p[2] : p[1].Substring(7);
                int ie = p[1] == "efeito:" ? 3 : 2;
                if (nomeEfeito != "puff" && nomeEfeito != "brilho")
                    throw new Exception("efeito invalido (puff ou brilho): " + nomeEfeito);
                var me = new MacroTrilha { Linha = ep.LinhaAtual, Tipo = "efeito", EfeitoNome = nomeEfeito, Inicio = qe };
                while (ie < p.Length)
                {
                    if (p[ie] == "duracao")
                    {
                        int qd; string errd;
                        if (!Texto.Duracao(p[ie + 1], ep.Fps, out qd, out errd)) throw new Exception(errd);
                        me.EfeitoDuracao = qd; ie += 2;
                    }
                    else if (p[ie] == "seed") { me.EfeitoSeed = int.Parse(p[ie + 1]); me.TemEfeitoSeed = true; ie += 2; }
                    else throw new Exception("token desconhecido em efeito: " + p[ie]);
                }
                me.Fim = me.Inicio + me.EfeitoDuracao;
                trilha.Macros.Add(me);
                return;
            }
            // macro: "- 0q..48q caminhar de 120 1500 ate 540 1500 passos 4 poses jesus:a jesus:b"
            //        "- 0q..144q respirar [ciclo 64q] [amplitude 5]"
            //        "- 48q troca jesus:ensinando" (antecipacao/overshoot/assentamento)
            if (p.Length >= 2 && p[0].Contains("..") && (p[1] == "caminhar" || p[1] == "respirar" || p[1] == "rolar"))
            {
                trilha.Macros.Add(ParseMacro(ep, p, c));
                return;
            }
            if (p.Length == 3 && p[1] == "troca")
            {
                int qt; string errt;
                if (!Texto.Duracao(p[0], ep.Fps, out qt, out errt)) throw new Exception(errt);
                trilha.Macros.Add(new MacroTrilha { Linha = ep.LinhaAtual, Tipo = "troca", Inicio = qt, Fim = qt, PoseAlvo = p[2] });
                return;
            }
            trilha.Chaves.Add(ParseMarcoTokens(ep, p));
        }
        // Marco de trilha (e de sub-peca, mesma gramatica de canais):
        // "24q pose nome:pose em X Y escala N [M] rotacao G espelho sim|nao
        // opacidade N altura N easing" - todo canal opcional menos o quadro.
        static ChaveTrilha ParseMarcoTokens(Episodio ep, string[] p)
        {
            int q; string err;
            if (!Texto.Duracao(p[0], ep.Fps, out q, out err)) throw new Exception(err);
            var ch = new ChaveTrilha { Linha = ep.LinhaAtual, Quadro = q };
            int i = 1;
            while (i < p.Length)
            {
                if (p[i] == "pose") { ch.Pose = p[i + 1]; i += 2; }
                else if (p[i] == "em") { ch.TemPos = true; ch.X = int.Parse(p[i + 1]); ch.Y = int.Parse(p[i + 2]); i += 3; }
                else if (p[i] == "escala")
                {
                    // "escala N" uniforme; "escala N M" = X=N, Y=M (por cento, 1 casa decimal ok)
                    int v;
                    if (!Texto.EscalaCenti(p[i + 1], out v)) throw new Exception("escala invalida: " + p[i + 1]);
                    ch.TemEscalaX = true; ch.EscalaX = v;
                    if (i + 2 < p.Length && Texto.EscalaCenti(p[i + 2], out v)) { ch.TemEscalaY = true; ch.EscalaY = v; i += 3; }
                    else { ch.TemEscalaY = true; ch.EscalaY = ch.EscalaX; i += 2; }
                }
                else if (p[i] == "escala-x") { int v; if (!Texto.EscalaCenti(p[i + 1], out v)) throw new Exception("escala-x invalida: " + p[i + 1]); ch.TemEscalaX = true; ch.EscalaX = v; i += 2; }
                else if (p[i] == "escala-y") { int v; if (!Texto.EscalaCenti(p[i + 1], out v)) throw new Exception("escala-y invalida: " + p[i + 1]); ch.TemEscalaY = true; ch.EscalaY = v; i += 2; }
                else if (p[i] == "rotacao") { int v; if (!Texto.RotacaoCentigraus(p[i + 1], out v)) throw new Exception("rotacao invalida: " + p[i + 1]); ch.TemRotacao = true; ch.Rotacao = v; i += 2; }
                else if (p[i] == "espelho") { ch.TemEspelho = true; ch.Espelho = p[i + 1] == "sim"; i += 2; }
                else if (p[i] == "opacidade") { int v = int.Parse(p[i + 1]); if (v < 0 || v > 100) throw new Exception("opacidade fora de 0..100"); ch.TemOpacidade = true; ch.Opacidade = v; i += 2; }
                else if (p[i] == "altura") { ch.TemAltura = true; ch.Altura = int.Parse(p[i + 1]); i += 2; }
                else if (Texto.Easings.Contains(p[i])) { ch.Easing = p[i]; i += 1; }
                else throw new Exception("token desconhecido na trilha: " + p[i]);
            }
            return ch;
        }
        // "- subPeca chama: 0q pose candeia:chama em 12 -180 escala 100 rotacao 0"
        // "- subPeca chama: 24q em 16 -184 rotacao 1.5 opacidade 90"
        // "- subPeca chama: oscila 0.35 seed 7 ciclo 18q"
        // O "em" e deslocamento do pivo do pai (px do mestre, espaco do pai).
        static void ParseSubPeca(Episodio ep, Trilha trilha, string c)
        {
            int espaco = c.IndexOf(' ');
            string resto = c.Substring(espaco + 1).Trim();
            int dois = resto.IndexOf(':');
            if (dois <= 0) throw new Exception("subPeca mal formada (subPeca nome: marco): " + c);
            string nome = resto.Substring(0, dois).Trim();
            if (!Texto.IdValido(nome)) throw new Exception("subPeca com nome invalido: " + nome);
            SubPeca sub = null;
            foreach (var sp in trilha.SubPecas) if (sp.Nome == nome) sub = sp;
            if (sub == null) { sub = new SubPeca { Linha = ep.LinhaAtual, Nome = nome }; trilha.SubPecas.Add(sub); }
            var p = resto.Substring(dois + 1).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length >= 2 && p[0] == "oscila")
            {
                int amp;
                if (!Texto.RotacaoCentigraus(p[1], out amp)) throw new Exception("oscila invalida (graus, ex. 0.35): " + p[1]);
                sub.OscilaCentigraus = amp;
                int i = 2;
                while (i < p.Length)
                {
                    if (p[i] == "seed") { sub.OscilaSeed = int.Parse(p[i + 1]); sub.TemOscilaSeed = true; i += 2; }
                    else if (p[i] == "ciclo")
                    {
                        int qc; string errc;
                        if (!Texto.Duracao(p[i + 1], ep.Fps, out qc, out errc)) throw new Exception(errc);
                        sub.OscilaCiclo = qc; i += 2;
                    }
                    else throw new Exception("token desconhecido em oscila: " + p[i]);
                }
                return;
            }
            sub.Chaves.Add(ParseMarcoTokens(ep, p));
        }
        static MacroTrilha ParseMacro(Episodio ep, string[] p, string c)
        {
            string[] trecho = p[0].Split(new[] { ".." }, StringSplitOptions.None);
            int ini, fim; string err;
            if (trecho.Length != 2 || !Texto.Duracao(trecho[0], ep.Fps, out ini, out err) || !Texto.Duracao(trecho[1], ep.Fps, out fim, out err))
                throw new Exception("trecho de macro invalido: " + p[0]);
            var m = new MacroTrilha { Linha = ep.LinhaAtual, Tipo = p[1], Inicio = ini, Fim = fim };
            int i = 2;
            if (m.Tipo == "caminhar")
            {
                // de X Y ate X Y passos N poses P1 [P2...] [bob B] [inclinacao G]
                while (i < p.Length)
                {
                    if (p[i] == "de") { m.DeX = int.Parse(p[i + 1]); m.DeY = int.Parse(p[i + 2]); i += 3; }
                    else if (p[i] == "ate") { m.AteX = int.Parse(p[i + 1]); m.AteY = int.Parse(p[i + 2]); i += 3; }
                    else if (p[i] == "passos") { m.Passos = int.Parse(p[i + 1]); i += 2; }
                    else if (p[i] == "poses")
                    {
                        i++;
                        while (i < p.Length && p[i].Contains(":")) { m.Poses.Add(p[i]); i++; }
                    }
                    else if (p[i] == "termina") { m.TerminaPose = p[i + 1]; i += 2; }
                    else if (p[i] == "bob") { m.BobPermil = int.Parse(p[i + 1]); i += 2; }
                    else if (p[i] == "inclinacao") { m.Inclinacao = int.Parse(p[i + 1]); i += 2; }
                    else throw new Exception("token desconhecido na macro caminhar: " + p[i]);
                }
                if (m.Passos < 1) throw new Exception("macro caminhar sem passos: " + c);
                if (m.Poses.Count < 1 || m.Poses.Count > 4) throw new Exception("macro caminhar precisa de 1 a 4 poses: " + c);
                if (m.BobPermil < 0 || m.BobPermil > 40) throw new Exception("bob fora de 0..40 (permil da altura): " + c);
                if (m.Inclinacao < 0 || m.Inclinacao > 3) throw new Exception("inclinacao fora de 0..3 graus: " + c);
            }
            else if (m.Tipo == "rolar")
            {
                // de X Y ate X Y raio R [pose prop:a] - de/ate = ponto de contato com o chao
                while (i < p.Length)
                {
                    if (p[i] == "de") { m.DeX = int.Parse(p[i + 1]); m.DeY = int.Parse(p[i + 2]); i += 3; }
                    else if (p[i] == "ate") { m.AteX = int.Parse(p[i + 1]); m.AteY = int.Parse(p[i + 2]); i += 3; }
                    else if (p[i] == "raio") { m.Raio = int.Parse(p[i + 1]); i += 2; }
                    else if (p[i] == "pose") { m.PoseAlvo = p[i + 1]; i += 2; }
                    else throw new Exception("token desconhecido na macro rolar: " + p[i]);
                }
                if (m.Raio < 4 || m.Raio > 600) throw new Exception("rolar sem raio valido (4..600): " + c);
            }
            else
            {
                while (i < p.Length)
                {
                    if (p[i] == "ciclo")
                    {
                        int q;
                        if (!Texto.Duracao(p[i + 1], ep.Fps, out q, out err)) throw new Exception(err);
                        m.Ciclo = q; i += 2;
                    }
                    else if (p[i] == "amplitude") { m.AmplitudePermil = int.Parse(p[i + 1]); i += 2; }
                    else throw new Exception("token desconhecido na macro respirar: " + p[i]);
                }
                if (m.Ciclo == 0) m.Ciclo = Math.Max(8, ep.Fps * 8 / 3); // padrao 8/3 s: 64q a 24fps, 80q a 30fps
                if (m.Ciclo < 8) throw new Exception("ciclo de respirar curto demais (minimo 8q): " + c);
                if (m.AmplitudePermil < 1 || m.AmplitudePermil > 20) throw new Exception("amplitude fora de 1..20 (permil): " + c);
            }
            if (m.Fim <= m.Inicio) throw new Exception("macro com trecho vazio: " + c);
            return m;
        }
        static void ParseFala(Episodio ep, Cena cena, Fala fala, string c)
        {
            if (c.StartsWith("ref:")) fala.Ref = c.Substring(4).Trim();
            else if (c.StartsWith("inicio:")) { int q; string err; if (!Texto.Duracao(c.Substring(7).Trim(), ep.Fps, out q, out err)) throw new Exception(err); fala.Inicio = q; }
            else if (c.StartsWith("quadros:")) { int q; string err; if (!Texto.Duracao(c.Substring(8).Trim(), ep.Fps, out q, out err)) throw new Exception(err); fala.Quadros = q; }
            else if (c.StartsWith("boca:"))
            {
                var p = c.Substring(5).Trim().Split(' ');
                int q; string err;
                if (!Texto.Duracao(p[0], ep.Fps, out q, out err)) throw new Exception(err);
                if (p[1] != "aberta" && p[1] != "fechada") throw new Exception("marca de boca invalida");
                fala.Marcas.Add(new MarcaBoca { Linha = ep.LinhaAtual, Quadro = q, Aberta = p[1] == "aberta" });
            }
            else throw new Exception("linha de fala desconhecida");
        }

        static Bitmap BitmapDe(Episodio ep, string caminhoRel, int linha = 0)
        {
            string abs = Path.Combine(ep.Diretorio, caminhoRel.Replace('/', Path.DirectorySeparatorChar));
            Bitmap b;
            if (ep.Bitmaps.TryGetValue(abs, out b)) return b;
            if (!File.Exists(abs)) { ep.Erros.Add(Texto.L(linha) + "arquivo nao encontrado: " + caminhoRel); return null; }
            try { b = Png.Load(abs); }
            catch (Exception ex) { ep.Erros.Add(Texto.L(linha) + "PNG nao abre (" + caminhoRel + "): " + ex.Message); return null; }
            ep.Bitmaps[abs] = b;
            return b;
        }
        // deslocamento global da cena no filme (crossfade sobrepoe o inicio
        // da cena seguinte): tempo local de audio/legenda soma daqui.
        public static int DeslocCena(Episodio ep, Cena cena)
        {
            int desloc = 0;
            foreach (var c in ep.Cenas)
            {
                if (c == cena) return desloc;
                desloc += c.Duracao;
                if (c.TransicaoTipo == "crossfade") desloc -= c.TransicaoQuadros;
            }
            return desloc;
        }
        public static int InicioGlobal(Episodio ep, CueAudio cue) { return (cue.Cena != null ? DeslocCena(ep, cue.Cena) : 0) + cue.Inicio; }
        public static int InicioGlobal(Episodio ep, Legenda leg) { return (leg.Cena != null ? DeslocCena(ep, leg.Cena) : 0) + leg.Inicio; }
        public static int FimGlobal(Episodio ep, Legenda leg) { return (leg.Cena != null ? DeslocCena(ep, leg.Cena) : 0) + leg.Fim; }
        static int LinhaAcervoDe(Episodio ep, string nome) { int l; return ep.LinhaAcervo.TryGetValue(nome, out l) ? l : 0; }
        static int LinhaCadastroDe(Episodio ep, string nome) { int l; return ep.LinhaCadastro.TryGetValue(nome, out l) ? l : 0; }
        static int LinhaMotorDe(Episodio ep, string chave) { int l; return ep.LinhaMotor.TryGetValue(chave, out l) ? l : 0; }
        static void Conferencia(Episodio ep)
        {
            if (Array.IndexOf(new int[]{24,25,30,40,48,50,60,100,120}, ep.Fps) < 0) ep.Erros.Add(Texto.L(LinhaMotorDe(ep, "fps")) + "fps fora da lista fechada {24,25,30,40,48,50,60,100,120}: " + ep.Fps);
            if (ep.Cenas.Count == 0) { ep.Erros.Add("episodio sem cenas"); return; }
            // total de quadros
            int soma = 0;
            foreach (var c in ep.Cenas) soma += c.Duracao;
            for (int i = 0; i + 1 < ep.Cenas.Count; i++)
                if (ep.Cenas[i].TransicaoTipo == "crossfade") soma -= ep.Cenas[i].TransicaoQuadros;
            if (ep.QuadrosTotal > 0 && soma != ep.QuadrosTotal)
                ep.Erros.Add(Texto.L(LinhaMotorDe(ep, "quadros")) + "quadros do cabecalho (" + ep.QuadrosTotal + ") nao batem com a soma das cenas (" + soma + ")");
            // transicao declarada na cena vale pra passagem pra PROXIMA: crossfade tem de
            // caber nas duas cenas e transicao na ultima cena nao pode ser ignorada em silencio
            for (int i = 0; i < ep.Cenas.Count; i++)
            {
                var ci = ep.Cenas[i];
                if (ci.TransicaoTipo == "corte") continue;
                if (i + 1 >= ep.Cenas.Count)
                    ep.Erros.Add(Texto.L(ci.LinhaTransicao > 0 ? ci.LinhaTransicao : ci.Linha) + "cena " + ci.Numero + ": transicao " + ci.TransicaoTipo + " na ultima cena seria ignorada (sem cena seguinte); tire a transicao ou acrescente uma cena");
                else if (ci.TransicaoTipo == "crossfade" && ci.TransicaoQuadros >= ep.Cenas[i + 1].Duracao)
                    ep.Erros.Add(Texto.L(ci.LinhaTransicao > 0 ? ci.LinhaTransicao : ci.Linha) + "cena " + ci.Numero + ": crossfade de " + ci.TransicaoQuadros + "q nao cabe na cena seguinte (" + ep.Cenas[i + 1].Duracao + "q); a duracao tem de ser menor que as duas cenas");
            }
            // nome nao pode ser personagem e objeto ao mesmo tempo (a conferencia distingue pelo cadastro)
            foreach (string nome in ep.Objetos)
                if (ep.Elenco.Contains(nome)) ep.Erros.Add(Texto.L(LinhaCadastroDe(ep, nome)) + "nome no elenco e nos objetos ao mesmo tempo: " + nome);
            // sidecars por personagem (personagens/) e por objeto (objetos/): mesmo formato, pivo livre no objeto
            var sidecars = new Dictionary<string, Dictionary<string, PoseInfo>>();
            var cadastros = new List<Tuple<string, string>>();
            foreach (string person in ep.Elenco) cadastros.Add(Tuple.Create(person, "personagens"));
            foreach (string obj in ep.Objetos) cadastros.Add(Tuple.Create(obj, "objetos"));
            foreach (var cadastro in cadastros)
            {
                string person = cadastro.Item1;
                string rel = cadastro.Item2 + "/" + person + "/" + person + ".poses.json";
                string abs = Path.Combine(ep.Diretorio, rel.Replace('/', Path.DirectorySeparatorChar));
                var mapa = new Dictionary<string, PoseInfo>();
                sidecars[person] = mapa;
                bool temPose = false;
                foreach (var kv in ep.Acervo) if (kv.Key.StartsWith(person + ":")) temPose = true;
                if (!temPose) continue;
                if (!File.Exists(abs)) { ep.Erros.Add(Texto.L(LinhaCadastroDe(ep, person)) + "sidecar ausente: " + rel); continue; }
                try
                {
                    using (var doc = JsonDocument.Parse(File.ReadAllText(abs)))
                    {
                        var root = doc.RootElement;
                        if (root.GetProperty("schema").GetInt32() != 1) ep.Erros.Add(Texto.L(LinhaCadastroDe(ep, person)) + "sidecar schema != 1: " + rel);
                        JsonElement raizCampo;
                        int canFlipRaiz = -1;
                        if (root.TryGetProperty("poseBase", out raizCampo) && raizCampo.ValueKind == JsonValueKind.String)
                            ep.PoseBase[person] = raizCampo.GetString();
                        if (root.TryGetProperty("canFlip", out raizCampo) && (raizCampo.ValueKind == JsonValueKind.True || raizCampo.ValueKind == JsonValueKind.False))
                            canFlipRaiz = raizCampo.GetBoolean() ? 1 : 0;
                        foreach (var ent in root.GetProperty("poses").EnumerateArray())
                        {
                            if (TemPropriedade(ent, "malha")) { ep.Erros.Add(Texto.L(LinhaCadastroDe(ep, person)) + "sidecar com malha recusado: " + rel); continue; }
                            string nome = ent.GetProperty("nome").GetString();
                            foreach (string seg in nome.Replace(':', ' ').Replace('-', ' ').Split(' '))
                                if (Texto.Pecas.Contains(seg)) { ep.Erros.Add(Texto.L(LinhaCadastroDe(ep, person)) + "nome de peca recusado na importacao: " + nome); }
                            var ret = ent.GetProperty("retangulo");
                            var piv = ent.GetProperty("pivo");
                            var info = new PoseInfo
                            {
                                Nome = nome,
                                PivoX = piv.GetProperty("x").GetInt32(),
                                PivoY = piv.GetProperty("y").GetInt32(),
                                RetX = ret.GetProperty("x").GetInt32(),
                                RetY = ret.GetProperty("y").GetInt32(),
                                RetW = ret.GetProperty("w").GetInt32(),
                                RetH = ret.GetProperty("h").GetInt32()
                            };
                            JsonElement campo;
                            if (ent.TryGetProperty("folha", out campo) && campo.ValueKind == JsonValueKind.String)
                                info.Folha = cadastro.Item2 + "/" + person + "/" + campo.GetString();
                            if (ent.TryGetProperty("olhar", out campo) && campo.ValueKind == JsonValueKind.String)
                            {
                                info.Olhar = campo.GetString();
                                if (info.Olhar != "esquerda" && info.Olhar != "direita" && info.Olhar != "frente")
                                    ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "olhar invalido no sidecar (" + nome + "): " + info.Olhar + " (use esquerda, direita ou frente)");
                            }
                            if (ent.TryGetProperty("postura", out campo) && campo.ValueKind == JsonValueKind.String)
                            {
                                info.Postura = campo.GetString();
                                if (info.Postura != "em-pe" && info.Postura != "sentado" && info.Postura != "ajoelhado" && info.Postura != "busto" && info.Postura != "objeto" && info.Postura != "quadrupede" && info.Postura != "deitado")
                                    ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "postura invalida no sidecar (" + nome + "): " + info.Postura + " (use em-pe, sentado, ajoelhado, busto, objeto, quadrupede ou deitado)");
                            }
                            if (ent.TryGetProperty("pad", out campo) && campo.ValueKind == JsonValueKind.Number)
                                info.Pad = campo.GetInt32();
                            if (ent.TryGetProperty("hashPng", out campo) && campo.ValueKind == JsonValueKind.String)
                                info.HashPng = campo.GetString();
                            if (ent.TryGetProperty("pivoManual", out campo) && (campo.ValueKind == JsonValueKind.True || campo.ValueKind == JsonValueKind.False))
                                info.PivoManual = campo.GetBoolean();
                            info.CanFlip = canFlipRaiz;
                            if (ent.TryGetProperty("gaze", out campo) && campo.ValueKind == JsonValueKind.String)
                            {
                                info.Gaze = campo.GetString();
                                if (info.Gaze != "esquerda" && info.Gaze != "direita" && info.Gaze != "frente" && info.Gaze != "baixo")
                                    ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "gaze invalido no sidecar (" + nome + "): " + info.Gaze + " (use esquerda, direita, frente ou baixo)");
                            }
                            if (ent.TryGetProperty("facing", out campo) && campo.ValueKind == JsonValueKind.String)
                            {
                                info.Facing = campo.GetString();
                                if (info.Facing != "esquerda" && info.Facing != "direita" && info.Facing != "frente")
                                    ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "facing invalido no sidecar (" + nome + "): " + info.Facing + " (use esquerda, direita ou frente)");
                            }
                            if (ent.TryGetProperty("canFlip", out campo) && (campo.ValueKind == JsonValueKind.True || campo.ValueKind == JsonValueKind.False))
                                info.CanFlip = campo.GetBoolean() ? 1 : 0;
                            if (ent.TryGetProperty("cabeca", out campo) && campo.ValueKind == JsonValueKind.Object)
                            {
                                info.CabecaX = campo.GetProperty("x").GetInt32();
                                info.CabecaY = campo.GetProperty("y").GetInt32();
                                info.CabecaW = campo.GetProperty("w").GetInt32();
                                info.CabecaH = campo.GetProperty("h").GetInt32();
                                if (info.CabecaW <= 0 || info.CabecaH <= 0)
                                    ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "cabeca com tamanho invalido no sidecar (" + nome + ")");
                            }
                            if (ent.TryGetProperty("corpoPx", out campo) && campo.ValueKind == JsonValueKind.Number)
                                info.CorpoPx = campo.GetInt32();
                            if (ent.TryGetProperty("ancoras", out campo) && campo.ValueKind == JsonValueKind.Object)
                                foreach (var anc in campo.EnumerateObject())
                                    if (anc.Value.ValueKind == JsonValueKind.Object)
                                        info.Ancoras[anc.Name] = new[] { anc.Value.GetProperty("x").GetInt32(), anc.Value.GetProperty("y").GetInt32() };
                            // "sockets": sinonimo de "ancoras" (uniao). Mesmo nome
                            // com coordenada diferente nos dois = erro, nao chute.
                            if (ent.TryGetProperty("sockets", out campo) && campo.ValueKind == JsonValueKind.Object)
                                foreach (var anc in campo.EnumerateObject())
                                    if (anc.Value.ValueKind == JsonValueKind.Object)
                                    {
                                        int sx = anc.Value.GetProperty("x").GetInt32(), sy = anc.Value.GetProperty("y").GetInt32();
                                        int[] existente;
                                        if (info.Ancoras.TryGetValue(anc.Name, out existente) && (existente[0] != sx || existente[1] != sy))
                                            ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "socket " + anc.Name + " da pose " + nome + " declarado em ancoras (" + existente[0] + "," + existente[1] + ") e sockets (" + sx + "," + sy + ") com coordenadas diferentes");
                                        else info.Ancoras[anc.Name] = new[] { sx, sy };
                                    }
                            if (ent.TryGetProperty("requerOperador", out campo) && (campo.ValueKind == JsonValueKind.True || campo.ValueKind == JsonValueKind.False))
                                info.RequerOperador = campo.GetBoolean();
                            if (ent.TryGetProperty("opacaIntencional", out campo) && (campo.ValueKind == JsonValueKind.True || campo.ValueKind == JsonValueKind.False))
                                info.OpacaIntencional = campo.GetBoolean();
                            if (ent.TryGetProperty("perfilSombra", out campo) && campo.ValueKind == JsonValueKind.String)
                            {
                                info.PerfilSombra = campo.GetString();
                                if (info.PerfilSombra != "rasteiro" && info.PerfilSombra != "em_pe" && info.PerfilSombra != "apoiado" && info.PerfilSombra != "sem_sombra")
                                    ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "perfilSombra invalido no sidecar (" + nome + "): " + info.PerfilSombra + " (use rasteiro, em_pe, apoiado ou sem_sombra)");
                            }
                            if (ent.TryGetProperty("mao", out campo) && campo.ValueKind == JsonValueKind.Object)
                                info.Ancoras["mao"] = new[] { campo.GetProperty("x").GetInt32(), campo.GetProperty("y").GetInt32() };
                            if (ent.TryGetProperty("peApoio", out campo) && campo.ValueKind == JsonValueKind.Object)
                            {
                                info.PeApoioX = campo.GetProperty("x").GetInt32();
                                info.PeApoioY = campo.GetProperty("y").GetInt32();
                            }
                            int limPivoX = info.RetW + (info.Pad > 0 ? 2 * info.Pad : 0);
                            int limPivoY = info.RetH + (info.Pad > 0 ? 2 * info.Pad : 0);
                            if (info.PivoX < 0 || info.PivoX >= limPivoX || info.PivoY < 0 || info.PivoY >= limPivoY)
                                ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "pivo fora do retangulo: " + nome);
                            if (mapa.ContainsKey(nome)) ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "pose repetida no sidecar: " + nome + " (" + rel + ")");
                            else mapa[nome] = info;
                        }
                    }
                }
                catch (Exception ex) { ep.Erros.Add(Texto.L(LinhaCadastroDe(ep, person)) + "sidecar ilegivel (" + rel + "): " + ex.Message); }
            }
            // poses do acervo
            foreach (var kv in ep.Acervo)
            {
                string nome = kv.Key;
                int dois = nome.IndexOf(':');
                if (dois < 0) { ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "nome de acervo sem personagem: " + nome); continue; }
                string person = nome.Substring(0, dois);
                if (!ep.Elenco.Contains(person) && !ep.Objetos.Contains(person)) { ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "acervo de nome fora do elenco e dos objetos: " + nome); continue; }
                // identidade: o PNG de uma pose mora na pasta do proprio dono; apontar pra
                // pasta de outro personagem troca a identidade em silencio
                string pastaDono = (ep.Objetos.Contains(person) && !ep.Elenco.Contains(person) ? "objetos/" : "personagens/") + person + "/";
                if (!kv.Value.StartsWith(pastaDono))
                    ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "acervo " + nome + " aponta pra fora da pasta do dono (" + kv.Value + "; esperado " + pastaDono + "...): identidade trocada?");
                Bitmap img = BitmapDe(ep, kv.Value, LinhaAcervoDe(ep, nome));
                if (img == null) continue;
                Dictionary<string, PoseInfo> mapa;
                PoseInfo info;
                if (sidecars.TryGetValue(person, out mapa) && mapa.TryGetValue(nome, out info))
                {
                    info.Arquivo = kv.Value; info.Img = img;
                    if (info.Pad >= 0 && (img.W != info.RetW + 2 * info.Pad || img.H != info.RetH + 2 * info.Pad))
                        ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "pose " + nome + ": PNG " + img.W + "x" + img.H + " != retangulo " + info.RetW + "x" + info.RetH + " + 2*pad " + info.Pad);
                    if (info.HashPng != null)
                    {
                        string absPng = Path.Combine(ep.Diretorio, kv.Value.Replace('/', Path.DirectorySeparatorChar));
                        string hashAtual;
                        using (var sha = SHA256.Create())
                            hashAtual = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(absPng))).Replace("-", "").ToLowerInvariant();
                        if (hashAtual != info.HashPng.ToLowerInvariant())
                            ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "pose " + nome + ": hashPng do sidecar nao bate com o PNG (asset trocado sem reextrair?)");
                    }
                    ep.Poses[nome] = info;
                }
                else ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, nome)) + "pose sem entrada no sidecar (sem pivo): " + nome);
            }
            // caixa opaca em cache (sombra procedural e travas de direcao) e
            // fator da poseBase: a pose herda a razao px/tela da pose base pelo
            // tamanho do CORPO (corpoPx), nunca pela altura total do PNG - pose
            // agachada pintada em outro zoom nao encolhe nem estica o personagem.
            foreach (var kv in ep.Poses)
            {
                var info = kv.Value;
                if (info.Img != null)
                {
                    int mnx, mny, mxx, mxy, opq;
                    Recorte.CaixaOpaca(info.Img, out mnx, out mny, out mxx, out mxy, out opq);
                    info.CaixaMinX = mnx; info.CaixaMinY = mny; info.CaixaMaxX = mxx; info.CaixaMaxY = mxy;
                    int apMinX = info.Img.W, apMaxX = -1, apMaxY = -1;
                    for (int yy = 0; yy < info.Img.H; yy++)
                        for (int xx = 0; xx < info.Img.W; xx++)
                            if (info.Img.Px[info.Img.Idx(xx, yy) + 3] > 80)
                            { if (xx < apMinX) apMinX = xx; if (xx > apMaxX) apMaxX = xx; if (yy > apMaxY) apMaxY = yy; }
                    info.ApoioMinX = mnx; info.ApoioMaxX = mxx; info.ApoioMaxY = mxy;
                    if (apMaxX >= 0) { info.ApoioMinX = apMinX; info.ApoioMaxX = apMaxX; info.ApoioMaxY = apMaxY; }
                    // pose 100% opaca (nenhum pixel com alfa<250): sem recorte,
                    // entra como quadrado (fundo/magenta da folha junto). Aviso
                    // no conferir; no --estrito barra sem justificativa em
                    // aceitos.txt. Opaca de proposito: "opacaIntencional": true
                    // no sidecar. Camada de cenario nao entra (fundo e opaco).
                    if (!info.OpacaIntencional)
                    {
                        bool temTransparente = false;
                        for (int pi = 3; pi < info.Img.Px.Length; pi += 4)
                            if (info.Img.Px[pi] < 250) { temTransparente = true; break; }
                        if (!temTransparente)
                            ep.Avisos.Add("AVISO " + Texto.L(LinhaAcervoDe(ep, kv.Key)) + "pose " + kv.Key + " opaca total (" + info.Img.W + "x" + info.Img.H + ", nenhum pixel transparente): sem recorte, renderiza como quadrado com o fundo da folha; reextraia com transparencia ou declare \"opacaIntencional\": true no sidecar se for de proposito");
                    }
                }
            }
            foreach (var kv in ep.PoseBase)
            {
                PoseInfo baseInfo;
                if (!ep.Poses.TryGetValue(kv.Value, out baseInfo))
                { ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, kv.Value)) + "poseBase de " + kv.Key + " nao esta no acervo: " + kv.Value); continue; }
                if (baseInfo.CorpoPx <= 0)
                { ep.Erros.Add(Texto.L(LinhaAcervoDe(ep, kv.Value)) + "poseBase " + kv.Value + " sem corpoPx no sidecar (a razao do corpo nao tem referencia)"); continue; }
                foreach (var pk in ep.Poses)
                {
                    if (!pk.Key.StartsWith(kv.Key + ":")) continue;
                    if (pk.Value.CorpoPx > 0)
                        pk.Value.FatorPoseBasePermil = (int)Math.Round(baseInfo.CorpoPx * 1000.0 / pk.Value.CorpoPx);
                    else if (pk.Key != kv.Value)
                        ep.Avisos.Add("AVISO pose " + pk.Key + ": sem corpoPx no sidecar; nao herda a razao da poseBase " + kv.Value + " (escala declarada vale crua)");
                }
            }
            // pivo no meio do corpo: personagem com pivo bem acima da base do alfa flutua
            // (objeto e isento: dobradica de porta e pivo legitimo no meio; busto tambem)
            foreach (var kv in ep.Poses)
            {
                var info = kv.Value;
                string dono = kv.Key.Substring(0, kv.Key.IndexOf(':'));
                if (ep.Objetos.Contains(dono) && !ep.Elenco.Contains(dono)) continue;
                if (info.Postura == "busto" || info.Img == null) continue;
                int mnx, mny, mxx, mxy, opq;
                Recorte.CaixaOpaca(info.Img, out mnx, out mny, out mxx, out mxy, out opq);
                if (opq == 0) continue;
                int altura = mxy - mny + 1;
                int acima = mxy - info.PivoY;
                if (acima > Math.Max(30, altura / 10))
                    ep.Avisos.Add("AVISO pivo " + kv.Key + ": pivo y=" + info.PivoY + " esta " + acima + "px acima da base do alfa (y=" + mxy + ", altura da figura " + altura + "px); personagem flutua ou pivo no meio do corpo");
            }
            // locacao instancia os itens como trilhas de mundo antes de tudo;
            // travas que olham marco MANUAL (alvo sem x,y chutado) rodam antes
            // da expansao das macros, que gera marcos proprios (drift do efeito).
            Travas.ExpandirLocacoes(ep);
            Travas.PreMacros(ep);
            // macros expandem pra marcos primitivos antes do conferir: o conferir e o
            // render nunca veem macro, so marcos comuns (auditavel pelo comando expandir)
            Macros.Expandir(ep);
            // cenas
            int deslocGlobal = 0;
            foreach (var cena in ep.Cenas)
            {
                ConferenciaCena(ep, cena);
                AvisosMovimento.Conferir(ep, cena, deslocGlobal);
                Travas.ConferirCena(ep, cena);
                deslocGlobal += cena.Duracao;
                if (cena.TransicaoTipo == "crossfade") deslocGlobal -= cena.TransicaoQuadros;
            }
            // audio/legenda opt-in: arquivo tem de existir e o tempo tem de
            // caber (local na cena, absoluto no episodio). Legenda sobreposta
            // e aviso (duas linhas na tela), nao erro.
            foreach (var cue in ep.CuesAudio)
            {
                string absAudio = Path.Combine(ep.Diretorio, cue.Arquivo.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(absAudio))
                    ep.Erros.Add(Texto.L(cue.Linha) + cue.Tipo + ": arquivo de audio nao encontrado: " + cue.Arquivo);
                if (cue.Cena != null && cue.Cena.Duracao > 0 && cue.Inicio >= cue.Cena.Duracao)
                    ep.Erros.Add(Texto.L(cue.Linha) + "cena " + cue.Cena.Numero + ": " + cue.Tipo + " comeca em " + cue.Inicio + "q, fora da cena (" + cue.Cena.Duracao + "q)");
                if (cue.Cena == null && soma > 0 && cue.Inicio >= soma)
                    ep.Erros.Add(Texto.L(cue.Linha) + cue.Tipo + " comeca em " + cue.Inicio + "q, fora do episodio (" + soma + "q)");
            }
            foreach (var leg in ep.Legendas)
            {
                if (leg.Cena != null && leg.Cena.Duracao > 0 && leg.Fim > leg.Cena.Duracao)
                    ep.Erros.Add(Texto.L(leg.Linha) + "cena " + leg.Cena.Numero + ": legenda " + leg.Inicio + "q.." + leg.Fim + "q passa da cena (" + leg.Cena.Duracao + "q); encurte ou declare na secao ## Audio");
                if (leg.Cena == null && soma > 0 && leg.Fim > soma)
                    ep.Erros.Add(Texto.L(leg.Linha) + "legenda " + leg.Inicio + "q.." + leg.Fim + "q passa do episodio (" + soma + "q)");
            }
            var legsOrd = new List<Legenda>(ep.Legendas);
            legsOrd.Sort((a, b) => InicioGlobal(ep, a).CompareTo(InicioGlobal(ep, b)));
            for (int i = 1; i < legsOrd.Count; i++)
                if (InicioGlobal(ep, legsOrd[i]) < FimGlobal(ep, legsOrd[i - 1]))
                    ep.Avisos.Add("AVISO " + Texto.L(legsOrd[i].Linha) + "legenda sobrepoe a anterior (" + InicioGlobal(ep, legsOrd[i]) + "q < fim " + FimGlobal(ep, legsOrd[i - 1]) + "q): duas legendas na tela ao mesmo tempo");
            Continuidade.Verificar(ep);
        }
        static bool TemVarianteBoca(Episodio ep, string personagem, string sufixo)
        {
            foreach (string k in ep.Acervo.Keys) if (k.StartsWith(personagem + ":") && k.EndsWith(sufixo)) return true;
            return false;
        }
        static bool TemPropriedade(JsonElement el, string nome)
        {
            if (el.ValueKind != JsonValueKind.Object) return false;
            foreach (var p in el.EnumerateObject())
            {
                if (string.Equals(p.Name, nome, StringComparison.OrdinalIgnoreCase)) return true;
                if (TemPropriedade(p.Value, nome)) return true;
            }
            if (el.ValueKind == JsonValueKind.Array) foreach (var item in el.EnumerateArray()) if (TemPropriedade(item, nome)) return true;
            return false;
        }
        static void ConferenciaCena(Episodio ep, Cena cena)
        {
            bool twos = cena.Exposicao == "twos";
            if (cena.Duracao <= 0) ep.Erros.Add(Texto.L(cena.LinhaDuracao > 0 ? cena.LinhaDuracao : cena.Linha) + "cena " + cena.Numero + ": duracao invalida");
            if (twos && cena.Duracao % 2 != 0) ep.Erros.Add(Texto.L(cena.LinhaDuracao > 0 ? cena.LinhaDuracao : cena.Linha) + "cena " + cena.Numero + ": duracao impar em twos");
            if ((cena.TransicaoTipo == "fade" || cena.TransicaoTipo == "crossfade") && (cena.TransicaoQuadros <= 0 || cena.TransicaoQuadros >= cena.Duracao))
                ep.Erros.Add(Texto.L(cena.LinhaTransicao > 0 ? cena.LinhaTransicao : cena.Linha) + "cena " + cena.Numero + ": transicao invalida");
            if (cena.Camadas.Count == 0) ep.Erros.Add(Texto.L(cena.Linha) + "cena " + cena.Numero + ": sem camadas");
            foreach (var cam in cena.Camadas)
                if (cam.Plano == "fundo" && (cam.Nome == "frente" || cam.Nome == "primeiro_plano"))
                    ep.Erros.Add(Texto.L(cam.Linha) + "cena " + cena.Numero + ": camada " + cam.Nome + " com plano fundo (o nome promete frente); renomeie a camada ou use plano frente");
            {
                var nomesTrilha = new HashSet<string>();
                foreach (var tr in cena.Trilhas)
                    if (!nomesTrilha.Add(tr.Personagem))
                        ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": duas trilhas do mesmo nome (" + tr.Personagem + ") viram clone em cena; instancia explicita ainda nao existe, use um segundo cadastro (ex. " + tr.Personagem + "2)");
            }
            foreach (var cam in cena.Camadas) BitmapDe(ep, cam.Caminho, cam.Linha);
            // chao da cena: sidecar da primeira camada de fundo que tiver um
            // (<caminho sem .png>.cenario.json). Coordenadas do mestre.
            if (cena.Chao == null)
                foreach (var cam in cena.Camadas)
                {
                    if (cam.EhFrente) continue;
                    string relCen = (cam.Caminho.EndsWith(".png") ? cam.Caminho.Substring(0, cam.Caminho.Length - 4) : cam.Caminho) + ".cenario.json";
                    string absCen = Path.Combine(ep.Diretorio, relCen.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(absCen)) continue;
                    try
                    {
                        using (var doc = JsonDocument.Parse(File.ReadAllText(absCen)))
                        {
                            var root = doc.RootElement;
                            if (root.GetProperty("schema").GetInt32() != 1) ep.Erros.Add(Texto.L(cam.Linha) + "cenario schema != 1: " + relCen);
                            var chao = new CenarioInfo();
                            JsonElement campo;
                            if (root.TryGetProperty("walkablePoly", out campo) && campo.ValueKind == JsonValueKind.Array)
                                foreach (var pt in campo.EnumerateArray())
                                    chao.WalkablePoly.Add(new[] { pt[0].GetInt32(), pt[1].GetInt32() });
                            if (chao.WalkablePoly.Count > 0 && chao.WalkablePoly.Count < 3)
                                ep.Erros.Add(Texto.L(cam.Linha) + "walkablePoly com menos de 3 pontos: " + relCen);
                            if (root.TryGetProperty("horizonte", out campo) && campo.ValueKind == JsonValueKind.Number)
                                chao.HorizonteY = campo.GetInt32();
                            if (root.TryGetProperty("referencia", out campo) && campo.ValueKind == JsonValueKind.Object)
                            {
                                JsonElement sub2;
                                if (campo.TryGetProperty("y", out sub2)) chao.RefY = sub2.GetInt32();
                                if (campo.TryGetProperty("altura", out sub2)) chao.RefAltura = sub2.GetInt32();
                                if (campo.TryGetProperty("escala", out sub2))
                                {
                                    int esc;
                                    string tok = sub2.ValueKind == JsonValueKind.Number ? sub2.GetRawText() : sub2.GetString();
                                    if (Texto.EscalaCenti(tok, out esc)) chao.RefEscalaCenti = esc;
                                    else ep.Erros.Add(Texto.L(cam.Linha) + "referencia.escala invalida: " + relCen);
                                }
                            }
                            if (root.TryGetProperty("tipo", out campo) && campo.ValueKind == JsonValueKind.String)
                                chao.Tipo = campo.GetString();
                            if (root.TryGetProperty("janelas", out campo) && campo.ValueKind == JsonValueKind.Array)
                                foreach (var jan in campo.EnumerateArray())
                                {
                                    int jx = jan.GetProperty("x").GetInt32(), jy = jan.GetProperty("y").GetInt32();
                                    int jw = jan.GetProperty("w").GetInt32(), jh = jan.GetProperty("h").GetInt32();
                                    JsonElement jfEl; int jf = 60;
                                    if (jan.TryGetProperty("forca", out jfEl) && jfEl.ValueKind == JsonValueKind.Number) jf = jfEl.GetInt32();
                                    if (jw <= 0 || jh <= 0 || jf < 0 || jf > 100)
                                        ep.Erros.Add(Texto.L(cam.Linha) + "janela invalida no cenario " + relCen + " (w/h > 0, forca 0..100)");
                                    else chao.Janelas.Add(new[] { jx, jy, jw, jh, jf });
                                }
                            if (chao.HorizonteY >= 0 && chao.RefY >= 0 && chao.RefY <= chao.HorizonteY)
                                ep.Erros.Add(Texto.L(cam.Linha) + "referencia.y tem de ficar abaixo do horizonte: " + relCen);
                            cena.Chao = chao;
                        }
                    }
                    catch (Exception ex) { ep.Erros.Add(Texto.L(cam.Linha) + "cenario ilegivel (" + relCen + "): " + ex.Message); }
                    break;
                }
            {
                // emenda Bloco 4: cenario terrestre sem walkablePoly nao passa
                // batido por ausencia de poligono - aviso sempre, ERRO no
                // --estrito; aereo/ceu isento so com declaracao explicita
                // ("- chao: aereo" na cena ou "tipo": "aereo" no sidecar).
                bool temPoly = cena.Chao != null && cena.Chao.WalkablePoly.Count >= 3;
                bool aereo = cena.ChaoTipo == "aereo" || (cena.Chao != null && cena.Chao.Tipo == "aereo");
                if (!temPoly && !aereo)
                {
                    string msg = Texto.L(cena.Linha) + "cena " + cena.Numero + ": cenario terrestre sem walkablePoly declarado (declare o poligono no .cenario.json da camada base, ou chao: aereo na cena se for ceu/aereo)";
                    ep.Avisos.Add("AVISO " + msg);
                    ep.ErrosEstritos.Add(msg);
                }
            }
            if (cena.ChaoTipo == "aereo" && string.IsNullOrEmpty(cena.ChaoMotivo))
            { string m = Texto.L(cena.Linha) + "cena " + cena.Numero + ": chao aereo sem justificativa (declare chao: aereo motivo <texto>)"; ep.Avisos.Add("AVISO " + m); ep.ErrosEstritos.Add(m); }
            foreach (var tr in cena.Trilhas)
                if (tr.SemChao && string.IsNullOrEmpty(tr.SemChaoMotivo))
                { string m = Texto.L(tr.Linha) + "cena " + cena.Numero + ": trilha " + tr.Personagem + " noChao false sem motivo (declare noChao: false motivo <texto>)"; ep.Avisos.Add("AVISO " + m); ep.ErrosEstritos.Add(m); }
            foreach (var tr in cena.Trilhas)
                if (tr.OlhaPara != null)
                {
                    bool achou = false;
                    foreach (var outra in cena.Trilhas) if (outra.Personagem == tr.OlhaPara) achou = true;
                    if (!achou) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": " + tr.Personagem + " olha pra " + tr.OlhaPara + ", que nao tem trilha na cena");
                    if (tr.OlhaPara == tr.Personagem) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": " + tr.Personagem + " olha pra si mesmo");
                }
            // zoom: sem chave de zoom vale a regra legada (fixo, 120000 divisivel, caminho inteiro).
            // Com chave de zoom, o zoom anima e qualquer inteiro em 500..2000 vale (o da cena vira o
            // valor herdado pelas chaves sem zoom, tambem em 500..2000).
            bool temChaveZoom = false;
            foreach (var ch in cena.CamChaves) if (ch.TemZoom) temChaveZoom = true;
            if (cena.CamZoom < 500 || cena.CamZoom > 2000 || (!temChaveZoom && 120000 % cena.CamZoom != 0))
                ep.Erros.Add(Texto.L(cena.LinhaZoom > 0 ? cena.LinhaZoom : cena.Linha) + "cena " + cena.Numero + ": zoom invalido (500..2000" + (temChaveZoom ? "" : " e 120000 divisivel") + ")");
            int ant = -1;
            for (int ciCam = 0; ciCam < cena.CamChaves.Count; ciCam++)
            {
                var ch = cena.CamChaves[ciCam];
                int linhaCam = ciCam < cena.CamChavesLinhas.Count ? cena.CamChavesLinhas[ciCam] : cena.Linha;
                if (ch.Quadro <= ant) ep.Erros.Add(Texto.L(linhaCam) + "cena " + cena.Numero + ": chaves de camera fora de ordem");
                ant = ch.Quadro;
                if (ch.TemZoom && (ch.Zoom < 500 || ch.Zoom > 2000)) ep.Erros.Add(Texto.L(linhaCam) + "cena " + cena.Numero + ": zoom de chave fora de 500..2000");
                if (twos && ch.Quadro % 2 != 0) ep.Erros.Add(Texto.L(linhaCam) + "cena " + cena.Numero + ": chave de camera em quadro impar (twos)");
                // easing liberado em twos: twos e amostragem (o desenho segura 2
                // quadros), nao curva; a camera avalia em ones de qualquer jeito.
            }
            if (cena.CamModo != "travada" && (cena.CamChaves.Count == 0 || cena.CamChaves[0].Quadro != 0))
                ep.Erros.Add(Texto.L(cena.Linha) + "cena " + cena.Numero + ": camera sem chave no quadro 0");
            foreach (var tr in cena.Trilhas)
            {
                bool ehObjeto = ep.Objetos.Contains(tr.Personagem) && !ep.Elenco.Contains(tr.Personagem);
                if (!ep.Elenco.Contains(tr.Personagem) && !ep.Objetos.Contains(tr.Personagem)) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": trilha de nome fora do elenco e dos objetos: " + tr.Personagem);
                if (tr.Chaves.Count == 0 || tr.Chaves[0].Quadro != 0) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": trilha sem chave no quadro 0 (" + tr.Personagem + ")");
                else
                {
                    // todo canal precisa nascer no quadro 0, senao o avaliador quebra no render
                    bool tPose = false, tPos = false, tEscX = false, tEscY = false, tRot = false;
                    foreach (var ch in tr.Chaves)
                    {
                        if (ch.Quadro != 0) break;
                        if (ch.Pose != null) tPose = true;
                        if (ch.TemPos) tPos = true;
                        if (ch.TemEscalaX) tEscX = true;
                        if (ch.TemEscalaY) tEscY = true;
                        if (ch.TemRotacao) tRot = true;
                    }
                    if (!tPose) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": trilha sem pose no quadro 0 (" + tr.Personagem + ")");
                    if (!tPos) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": trilha sem posicao no quadro 0 (" + tr.Personagem + ")");
                    if (!tEscX && !tEscY) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": trilha sem escala no quadro 0 (" + tr.Personagem + ")");
                    else if (!tEscX) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": trilha sem escala-x no quadro 0 (" + tr.Personagem + ")");
                    else if (!tEscY) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": trilha sem escala-y no quadro 0 (" + tr.Personagem + ")");
                    if (!tRot) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": trilha sem rotacao no quadro 0 (" + tr.Personagem + ")");
                }
                int a2 = -1;
                foreach (var ch in tr.Chaves)
                {
                    if (ch.Quadro <= a2) ep.Erros.Add(Texto.L(ch.Linha > 0 ? ch.Linha : tr.Linha) + "cena " + cena.Numero + ": chaves da trilha fora de ordem");
                    a2 = ch.Quadro;
                    if (twos && ch.Quadro % 2 != 0) ep.Erros.Add(Texto.L(ch.Linha > 0 ? ch.Linha : tr.Linha) + "cena " + cena.Numero + ": chave em quadro impar (twos)");
                    // easing liberado em twos (amostragem no quadro par, curva livre)
                    if (ch.TemEscalaX && (ch.EscalaX < 2500 || ch.EscalaX > 40000)) ep.Erros.Add(Texto.L(ch.Linha > 0 ? ch.Linha : tr.Linha) + "cena " + cena.Numero + ": escala fora de 25..400");
                    if (ch.TemEscalaY && (ch.EscalaY < 2500 || ch.EscalaY > 40000)) ep.Erros.Add(Texto.L(ch.Linha > 0 ? ch.Linha : tr.Linha) + "cena " + cena.Numero + ": escala fora de 25..400");
                    // personagem: pintura inteira em volta do pivo do pe, -15..15 graus.
                    // Objeto: giro livre -360..360. Por dentro, centigraus.
                    if (ch.TemRotacao && ehObjeto && !ch.Rolando && (ch.Rotacao < -36000 || ch.Rotacao > 36000)) ep.Erros.Add(Texto.L(ch.Linha > 0 ? ch.Linha : tr.Linha) + "cena " + cena.Numero + ": rotacao de objeto fora de -360..360 (" + tr.Personagem + "; giro sem teto so na macro rolar)");
                    if (ch.TemRotacao && !ehObjeto && (ch.Rotacao < -1500 || ch.Rotacao > 1500)) ep.Erros.Add(Texto.L(ch.Linha > 0 ? ch.Linha : tr.Linha) + "cena " + cena.Numero + ": rotacao de personagem fora de -15..15 (" + tr.Personagem + ")");
                    if (ch.Pose != null && !ep.Acervo.ContainsKey(ch.Pose)) ep.Erros.Add(Texto.L(ch.Linha > 0 ? ch.Linha : tr.Linha) + "cena " + cena.Numero + ": pose ausente no acervo: " + ch.Pose);
                }
                // regra do Fernando: personagem nunca espelhado (faixa/relogio/tatuagem trocam de lado).
                // canFlip:false declarado no sidecar = ERRO DURO (identidade fixa, ex. Fernando).
                // Sem declaracao, aviso como antes. canFlip:true explicito libera. Prop pode espelhar.
                if (!ehObjeto)
                {
                    bool espelha = false;
                    string poseEspelhada = null;
                    foreach (var ch in tr.Chaves)
                    {
                        if (ch.TemEspelho && ch.Espelho) espelha = true;
                        if (espelha && poseEspelhada == null && ch.Pose != null) poseEspelhada = ch.Pose;
                    }
                    if (espelha)
                    {
                        // a pose vigente em algum quadro espelhado decide: varre as poses da trilha
                        int canFlip = -1; string poseCulpada = null;
                        foreach (var ch in tr.Chaves)
                        {
                            if (ch.Pose == null) continue;
                            PoseInfo pi;
                            if (ep.Poses.TryGetValue(ch.Pose, out pi) && pi.CanFlip == 0) { canFlip = 0; poseCulpada = ch.Pose; break; }
                            if (ep.Poses.TryGetValue(ch.Pose, out pi) && pi.CanFlip == 1 && canFlip < 0) canFlip = 1;
                        }
                        if (canFlip == 0)
                            ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": personagem " + tr.Personagem + " espelhado com canFlip:false no sidecar (" + poseCulpada + "); identidade fixa nao espelha - gere a pose olhando pro outro lado");
                        else if (canFlip < 0)
                            ep.Avisos.Add("AVISO cena " + cena.Numero + ": personagem " + tr.Personagem + " espelhado (regra: personagem nunca espelhado; prop pode)");
                    }
                }
            }
            foreach (var tr in cena.Trilhas)
            {
                if (tr.PresoNome != null)
                {
                    Trilha dono = null;
                    foreach (var outra in cena.Trilhas) if (outra.Personagem == tr.PresoNome) dono = outra;
                    if (dono == null) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": " + tr.Personagem + " preso a " + tr.PresoNome + "." + tr.PresoAncora + ", mas " + tr.PresoNome + " nao tem trilha na cena");
                    else if (dono == tr) ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": " + tr.Personagem + " preso a si mesmo");
                    else
                    {
                        var posesDono = new HashSet<string>();
                        foreach (var ch in dono.Chaves) if (ch.Pose != null) posesDono.Add(ch.Pose);
                        foreach (string poseDono in posesDono)
                        {
                            PoseInfo pi;
                            if (ep.Poses.TryGetValue(poseDono, out pi) && !pi.Ancoras.ContainsKey(tr.PresoAncora))
                                ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": ancora " + tr.PresoAncora + " ausente no sidecar da pose " + poseDono + " (declare \"ancoras\": {\"" + tr.PresoAncora + "\": {\"x\":.. ,\"y\":..}})");
                        }
                    }
                }
                if (tr.Piscada && !TemVarianteBoca(ep, tr.Personagem, "+olhos-fechados"))
                    ep.Avisos.Add("AVISO cena " + cena.Numero + ": piscada ligada em " + tr.Personagem + " sem variante +olhos-fechados no acervo; nao pisca");
                // sub-pecas: pose no quadro 0 obrigatoria; canais ausentes
                // nascem com o padrao declarado (em 0 0, escala 100, rotacao
                // 0, opacidade 100) pra o escritor canonico emitir tudo.
                foreach (var sub in tr.SubPecas)
                {
                    string ctxSub = Texto.L(sub.Linha > 0 ? sub.Linha : tr.Linha) + "cena " + cena.Numero + ": subPeca " + sub.Nome + " de " + tr.Personagem;
                    if (sub.OscilaCentigraus < 0 || sub.OscilaCentigraus > 300)
                        ep.Erros.Add(ctxSub + " com oscila fora de 0..3 graus (micro-oscilacao)");
                    if (sub.OscilaCiclo < 4)
                        ep.Erros.Add(ctxSub + " com ciclo de oscila curto demais (minimo 4q)");
                    if (sub.Chaves.Count == 0) { ep.Erros.Add(ctxSub + " sem marco (precisa do marco 0q com pose)"); continue; }
                    int antSub = -1;
                    foreach (var ch in sub.Chaves)
                    {
                        if (ch.Quadro <= antSub) ep.Erros.Add(ctxSub + " com marcos fora de ordem");
                        antSub = ch.Quadro;
                        if (twos && ch.Quadro % 2 != 0) ep.Erros.Add(ctxSub + " com marco em quadro impar (twos)");
                        if (ch.TemEscalaX && (ch.EscalaX < 1000 || ch.EscalaX > 40000)) ep.Erros.Add(ctxSub + " com escala fora de 10..400");
                        if (ch.TemEscalaY && (ch.EscalaY < 1000 || ch.EscalaY > 40000)) ep.Erros.Add(ctxSub + " com escala fora de 10..400");
                        if (ch.TemRotacao && (ch.Rotacao < -4500 || ch.Rotacao > 4500)) ep.Erros.Add(ctxSub + " com rotacao fora de -45..45");
                        if (ch.Pose != null && !ep.Acervo.ContainsKey(ch.Pose)) ep.Erros.Add(ctxSub + " usa pose ausente no acervo: " + ch.Pose);
                    }
                    ChaveTrilha chave0 = null;
                    foreach (var ch in sub.Chaves) if (ch.Quadro == 0) chave0 = ch;
                    if (chave0 == null || chave0.Pose == null)
                    { ep.Erros.Add(ctxSub + " sem pose no quadro 0"); continue; }
                    if (!chave0.TemPos) { chave0.TemPos = true; chave0.X = 0; chave0.Y = 0; }
                    if (!chave0.TemEscalaX) { chave0.TemEscalaX = true; chave0.EscalaX = 10000; }
                    if (!chave0.TemEscalaY) { chave0.TemEscalaY = true; chave0.EscalaY = 10000; }
                    if (!chave0.TemRotacao) { chave0.TemRotacao = true; chave0.Rotacao = 0; }
                    if (!chave0.TemOpacidade) { chave0.TemOpacidade = true; chave0.Opacidade = 100; }
                }
            }
            foreach (var fa in cena.Falas)
            {
                if (ep.Objetos.Contains(fa.Personagem) && !ep.Elenco.Contains(fa.Personagem)) ep.Erros.Add(Texto.L(fa.Linha) + "cena " + cena.Numero + ": fala de objeto (objeto nao fala): " + fa.Personagem);
                else if (!ep.Elenco.Contains(fa.Personagem)) ep.Erros.Add(Texto.L(fa.Linha) + "cena " + cena.Numero + ": fala de pessoa fora do elenco: " + fa.Personagem);
                if (fa.Marcas.Count == 0) ep.Erros.Add(Texto.L(fa.Linha) + "cena " + cena.Numero + ": fala sem marca de boca");
                int a3 = -1; bool temAberta = false, temFechada = false;
                foreach (var m in fa.Marcas)
                {
                    if (m.Quadro <= a3) ep.Erros.Add(Texto.L(m.Linha > 0 ? m.Linha : fa.Linha) + "cena " + cena.Numero + ": marcas de boca fora de ordem");
                    a3 = m.Quadro;
                    if (twos && m.Quadro % 2 != 0) ep.Erros.Add(Texto.L(m.Linha > 0 ? m.Linha : fa.Linha) + "cena " + cena.Numero + ": marca de boca em quadro impar (twos)");
                    if (m.Aberta) temAberta = true; else temFechada = true;
                }
                if (temAberta && !ep.Acervo.ContainsKey(fa.Personagem + ":boca-aberta") && !TemVarianteBoca(ep, fa.Personagem, "+boca-aberta"))
                    ep.Avisos.Add("AVISO cena " + cena.Numero + ": pose " + fa.Personagem + ":boca-aberta ausente no acervo; o corpo continua na pose da trilha");
                if (temFechada && !ep.Acervo.ContainsKey(fa.Personagem + ":boca-fechada") && !TemVarianteBoca(ep, fa.Personagem, "+boca-fechada"))
                    ep.Avisos.Add("AVISO cena " + cena.Numero + ": pose " + fa.Personagem + ":boca-fechada ausente no acervo; o corpo continua na pose da trilha");
            }
            // Cobertura da camera: a janela lida tem de caber no PNG de cada camada, em todo quadro.
            // Com zoom animado, confere quadro a quadro com o zoom daquele quadro (o zoom minimo do
            // trecho e a janela maior; posicoes extremas do pan tambem caem na varredura completa).
            // Vizinho: extensao inteira exata do render. Suave: pegada exata das colunas/linhas com
            // peso nao-zero no bilinear (pode pedir 1px de folga onde o zoom encosta na borda do prato).
            bool suave = cena.Amostragem != "vizinho"; // suave e area tem pegada maior que o vizinho
            // camada base (primeira que nao e frente) com transparente dentro da janela
            // vira preto no MP4: a conferencia checa o alfa amostrado, nao so o retangulo.
            // Imagem integral de alfa<255 pra consulta O(1) por quadro; confirmacao exata
            // nas colunas/linhas amostradas quando a integral acusa.
            Camada camadaBase = null;
            foreach (var cam in cena.Camadas) if (!cam.EhFrente) { camadaBase = cam; break; }
            Bitmap bmpBase = camadaBase != null ? BitmapDe(ep, camadaBase.Caminho) : null;
            int[] integralAlfa = null;
            if (bmpBase != null)
            {
                integralAlfa = new int[(bmpBase.W + 1) * (bmpBase.H + 1)];
                for (int y = 0; y < bmpBase.H; y++)
                {
                    int linha = 0;
                    for (int x = 0; x < bmpBase.W; x++)
                    {
                        if (bmpBase.Px[(y * bmpBase.W + x) * 4 + 3] < 255) linha++;
                        integralAlfa[(y + 1) * (bmpBase.W + 1) + x + 1] = integralAlfa[y * (bmpBase.W + 1) + x + 1] + linha;
                    }
                }
            }
            bool alfaAcusado = false;
            for (int f = 0; f < cena.Duracao; f++)
            {
                int cx = Avaliador.CamX(cena, f), cy = Avaliador.CamY(cena, f);
                int zoom = Avaliador.ZoomEm(cena, f);
                foreach (var cam in cena.Camadas)
                {
                    Bitmap b = BitmapDe(ep, cam.Caminho);
                    if (b == null) continue;
                    int qx0 = Compositor.OffsetCamada(cx, ep.QuadroW, zoom, cam.Parallax), qy0 = Compositor.OffsetCamada(cy, ep.QuadroH, zoom, cam.Parallax);
                    int minX, maxX, minY, maxY;
                    if (!suave)
                    {
                        minX = qx0; maxX = qx0 + (ep.QuadroW - 1) * 1000 / zoom;
                        minY = qy0; maxY = qy0 + (ep.QuadroH - 1) * 1000 / zoom;
                    }
                    else
                    {
                        int i0, fx;
                        Compositor.ColunaSuave(qx0, 0, zoom, out i0, out fx); minX = i0;
                        Compositor.ColunaSuave(qx0, ep.QuadroW - 1, zoom, out i0, out fx); maxX = i0 + (fx > 0 ? 1 : 0);
                        Compositor.ColunaSuave(qy0, 0, zoom, out i0, out fx); minY = i0;
                        Compositor.ColunaSuave(qy0, ep.QuadroH - 1, zoom, out i0, out fx); maxY = i0 + (fx > 0 ? 1 : 0);
                        if (cena.Amostragem == "area")
                        {
                            int meia = 500 / zoom + 1; // meia pegada da media de area
                            minX -= meia; maxX += meia; minY -= meia; maxY += meia;
                        }
                    }
                    // area-borda (opt-in): a pegada que passa da borda da camada
                    // repete o pixel da borda no render, entao fundo do tamanho
                    // exato do quadro passa; a JANELA (em coordenadas de borda
                    // de pixel) continua tendo de caber no bitmap - camera de
                    // verdade fora do cenario segue recusada. "area" puro nao
                    // muda: segue exigindo a margem da pegada.
                    bool foraJanela;
                    if (cena.Amostragem == "area-borda")
                    {
                        foraJanela = qx0 < 0 || qy0 < 0
                            || qx0 + ep.QuadroW * 1000.0 / zoom > b.W + 1e-9
                            || qy0 + ep.QuadroH * 1000.0 / zoom > b.H + 1e-9;
                        minX = Math.Max(0, minX); minY = Math.Max(0, minY);
                        maxX = Math.Min(b.W - 1, maxX); maxY = Math.Min(b.H - 1, maxY);
                    }
                    else foraJanela = minX < 0 || minY < 0 || maxX > b.W - 1 || maxY > b.H - 1;
                    if (foraJanela)
                    {
                        ep.Erros.Add(Texto.L(cam.Linha) + "cena " + cena.Numero + ": janela da camera sai do bitmap da camada " + cam.Nome + " no quadro " + f);
                        f = cena.Duracao; break;
                    }
                    if (!alfaAcusado && cam == camadaBase && integralAlfa != null)
                    {
                        int W1 = b.W + 1;
                        int naJanela = integralAlfa[(maxY + 1) * W1 + maxX + 1] - integralAlfa[minY * W1 + maxX + 1]
                                     - integralAlfa[(maxY + 1) * W1 + minX] + integralAlfa[minY * W1 + minX];
                        if (naJanela > 0)
                        {
                            // base nao cobre sozinha: confirma na COMPOSICAO das camadas
                            // de fundo (faixas complementares sao legitimas, ex. fixture).
                            // Amostragem de 4 em 4px da tela; ponto sem nenhuma camada
                            // opaca vira preto no MP4.
                            // offsets e bitmaps resolvidos uma vez por quadro (nao por ponto)
                            var comp = new List<Tuple<Bitmap, int, int, bool>>();
                            foreach (var camada in cena.Camadas)
                            {
                                // frente tambem cobre o pixel final (desenha por ultimo)
                                Bitmap bc = BitmapDe(ep, camada.Caminho);
                                if (bc == null) continue;
                                comp.Add(Tuple.Create(bc,
                                    Compositor.OffsetCamada(cx, ep.QuadroW, zoom, camada.Parallax),
                                    Compositor.OffsetCamada(cy, ep.QuadroH, zoom, camada.Parallax),
                                    camada.Espelho));
                            }
                            bool descoberto = false;
                            for (int my = 0; my < ep.QuadroH && !descoberto; my += 4)
                            {
                                for (int mx = 0; mx < ep.QuadroW && !descoberto; mx += 4)
                                {
                                    bool coberto = false;
                                    foreach (var camada in comp)
                                    {
                                        Bitmap bc = camada.Item1;
                                        int qx = suave ? Compositor.ColunaSuaveQ(camada.Item2, mx, zoom) : camada.Item2 + mx * 1000 / zoom;
                                        int qy = suave ? Compositor.ColunaSuaveQ(camada.Item3, my, zoom) : camada.Item3 + my * 1000 / zoom;
                                        if (camada.Item4) qx = bc.W - 1 - qx;
                                        if (cena.Amostragem == "area-borda") { qx = Math.Max(0, Math.Min(bc.W - 1, qx)); qy = Math.Max(0, Math.Min(bc.H - 1, qy)); }
                                        if (qx < 0 || qx >= bc.W || qy < 0 || qy >= bc.H) continue;
                                        if (bc.Px[(qy * bc.W + qx) * 4 + 3] >= 255) { coberto = true; break; }
                                    }
                                    if (!coberto) descoberto = true;
                                }
                            }
                            if (descoberto)
                            {
                                ep.Erros.Add(Texto.L(camadaBase != null ? camadaBase.Linha : cena.Linha) + "cena " + cena.Numero + ": fundo descoberto dentro da janela da camera no quadro " + f + " (camada base " + cam.Nome + " com " + naJanela + "px de alfa<255 no retangulo da janela e nenhuma camada de fundo cobre o ponto; vira preto no MP4)");
                                alfaAcusado = true;
                            }
                        }
                    }
                }
            }
        }
    }

    // ============================== AVALIADOR (compilador por quadro) ==============================
    static class Avaliador
    {
        // Camera em ones, poses em twos: a camera avalia no quadro real, mesmo em cena twos
        // (o desenho segura 2 quadros; o pan/zoom anda em todos). Em cena twos o easing da
        // camera continua sendo so "corte", que na camera significa rampa amostrada quadro
        // a quadro. Em cena fluida, "corte" na camera segura ate a chave seguinte (como antes).
        static int Segmento(Cena c, int f, Func<ChaveCamera, int> get)
        {
            var chaves = c.CamChaves;
            int idx = 0;
            for (int i = 0; i < chaves.Count; i++) if (chaves[i].Quadro <= f) idx = i;
            var a = chaves[idx];
            if (idx + 1 >= chaves.Count) return get(a);
            var b = chaves[idx + 1];
            string easing = a.Easing ?? "corte";
            bool fluida = c.Exposicao == "fluida";
            return Texto.Interp(get(a), get(b), f - a.Quadro, b.Quadro - a.Quadro, easing, fluida);
        }
        public static int CamX(Cena c, int f) { if (c.CamChaves.Count == 0) return 0; return Segmento(c, f, k => k.X); }
        public static int CamY(Cena c, int f) { if (c.CamChaves.Count == 0) return 0; return Segmento(c, f, k => k.Y); }
        // Zoom no quadro: interpola entre chaves como a posicao; chave sem zoom herda o zoom da cena.
        public static int ZoomEm(Cena c, int f)
        {
            if (c.CamChaves.Count == 0) return c.CamZoom;
            int inv = Segmento(c, f, k => (int)Math.Round(1000000000.0 / (k.TemZoom ? k.Zoom : c.CamZoom)));
            return (int)Math.Round(1000000000.0 / inv);
        }

        sealed class Canal
        {
            public Func<ChaveTrilha, bool> Tem;
            public Func<ChaveTrilha, int> Val;
            public bool ForcarLinear; // opacidade: fade suave sempre, sem easing no roteiro
        }
        static int EvalCanal(Trilha tr, int f, Canal canal, bool twos)
        {
            return EvalCanal(tr.Chaves, tr.Personagem, f, canal, twos);
        }
        static int EvalCanal(List<ChaveTrilha> chaves, string nome, int f, Canal canal, bool twos)
        {
            int idx = -1;
            for (int i = 0; i < chaves.Count; i++) if (chaves[i].Quadro <= f && canal.Tem(chaves[i])) idx = i;
            if (idx < 0) throw new Exception("canal sem chave inicial na trilha de " + nome);
            var a = chaves[idx];
            int prox = -1;
            for (int i = idx + 1; i < chaves.Count; i++) if (canal.Tem(chaves[i])) { prox = i; break; }
            if (prox < 0) return canal.Val(a);
            var b = chaves[prox];
            int fEff = twos ? f - (f % 2) : f;
            string easing = a.Easing;
            if (easing == null) { for (int i = idx; i >= 0; i--) if (chaves[i].Easing != null) { easing = chaves[i].Easing; break; } }
            if (easing == null) easing = "corte";
            if (canal.ForcarLinear) easing = "linear";
            return Texto.Interp(canal.Val(a), canal.Val(b), fEff - a.Quadro, b.Quadro - a.Quadro, easing, !twos);
        }
        static readonly Canal CanalX = new Canal { Tem = k => k.TemPos, Val = k => k.X };
        static readonly Canal CanalY = new Canal { Tem = k => k.TemPos, Val = k => k.Y };
        static readonly Canal CanalEscX = new Canal { Tem = k => k.TemEscalaX, Val = k => k.EscalaX };
        static readonly Canal CanalEscY = new Canal { Tem = k => k.TemEscalaY, Val = k => k.EscalaY };
        static readonly Canal CanalRot = new Canal { Tem = k => k.TemRotacao, Val = k => k.Rotacao };
        static readonly Canal CanalOp = new Canal { Tem = k => k.TemOpacidade, Val = k => k.Opacidade, ForcarLinear = true };
        static readonly Canal CanalAltura = new Canal { Tem = k => k.TemAltura, Val = k => k.Altura };
        public static string PoseEm(Trilha tr, int f) { return PoseEm(tr.Chaves, f); }
        public static string PoseEm(List<ChaveTrilha> chaves, int f)
        {
            string pose = null;
            foreach (var ch in chaves) if (ch.Quadro <= f && ch.Pose != null) pose = ch.Pose;
            return pose;
        }
        public static bool EspelhoEm(Trilha tr, int f) { return EspelhoEm(tr.Chaves, f); }
        public static bool EspelhoEm(List<ChaveTrilha> chaves, int f)
        {
            bool v = false;
            foreach (var ch in chaves) if (ch.Quadro <= f && ch.TemEspelho) v = ch.Espelho;
            return v;
        }
        // Sub-peca: canais proprios (deslocamento em px do pivo do pai,
        // escala relativa ao pai em centipercent, rotacao propria em
        // centigraus ja com a micro-oscilacao por seed somada).
        public static void SubTransformEm(SubPeca sub, int f, bool twos,
            out int dx, out int dy, out int escX, out int escY, out int rot, out bool esp, out int opacidade)
        {
            dx = EvalCanal(sub.Chaves, sub.Nome, f, CanalX, twos);
            dy = EvalCanal(sub.Chaves, sub.Nome, f, CanalY, twos);
            escX = EvalCanal(sub.Chaves, sub.Nome, f, CanalEscX, twos);
            escY = EvalCanal(sub.Chaves, sub.Nome, f, CanalEscY, twos);
            rot = EvalCanal(sub.Chaves, sub.Nome, f, CanalRot, twos) + OscilaEm(sub, f, twos);
            esp = EspelhoEm(sub.Chaves, f);
            opacidade = EvalCanal(sub.Chaves, sub.Nome, f, CanalOp, false);
            if (opacidade < 0) opacidade = 0; if (opacidade > 100) opacidade = 100;
        }
        // Micro-oscilacao deterministica: seno inteiro, fase pela seed,
        // segura o desenho em twos (avalia no quadro par). Funcao pura do
        // quadro: mesma seed, mesmo filme.
        public static int OscilaEm(SubPeca sub, int f, bool twos)
        {
            if (sub.OscilaCentigraus <= 0) return 0;
            int ciclo = Math.Max(4, sub.OscilaCiclo);
            uint h = sub.TemOscilaSeed ? (uint)sub.OscilaSeed : Macros.Fnv1a(sub.Nome + "|oscila");
            int fase = (int)(h % (uint)ciclo);
            int fEff = twos ? f - (f % 2) : f;
            return sub.OscilaCentigraus * Texto.SenoPermil(fEff + fase, ciclo) / 1000;
        }
        public static void TransformEm(Trilha tr, int f, bool twos, out int x, out int y, out int escX, out int escY, out int rot, out bool esp)
        {
            int op; TransformEm(tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out op);
        }
        public static void TransformEm(Trilha tr, int f, bool twos, out int x, out int y, out int escX, out int escY, out int rot, out bool esp, out int opacidade)
        {
            int altura;
            TransformEm(tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out opacidade, out altura);
        }
        // y = pe na tela (chao - altura); altura sai separada pra sombra
        // procedural ficar presa no chao enquanto o corpo sobe (bob/salto).
        public static void TransformEm(Trilha tr, int f, bool twos, out int x, out int y, out int escX, out int escY, out int rot, out bool esp, out int opacidade, out int altura)
        {
            x = EvalCanal(tr, f, CanalX, twos);
            altura = 0;
            foreach (var ch in tr.Chaves) if (ch.TemAltura && ch.Quadro <= f) { altura = EvalCanal(tr, f, CanalAltura, twos); break; }
            y = EvalCanal(tr, f, CanalY, twos) - altura;
            escX = EvalCanal(tr, f, CanalEscX, twos);
            escY = EvalCanal(tr, f, CanalEscY, twos);
            rot = EvalCanal(tr, f, CanalRot, twos);
            esp = EspelhoEm(tr, f);
            bool temOp = false; foreach (var ch in tr.Chaves) if (ch.TemOpacidade) { temOp = true; break; }
            bool nasceu = false; foreach (var ch in tr.Chaves) if (ch.TemOpacidade && ch.Quadro <= f) { nasceu = true; break; }
            opacidade = temOp && nasceu ? EvalCanal(tr, f, CanalOp, false) : 100; // fade em ones, poses em twos
            if (opacidade < 0) opacidade = 0; if (opacidade > 100) opacidade = 100;
        }
        // pose efetiva com a boca aplicada (pintura inteira troca; sem a pose, o corpo continua)
        public static string PoseEfetiva(Episodio ep, Cena cena, Trilha tr, int f)
        {
            string pose = PoseEm(tr, f);
            foreach (var fa in cena.Falas)
            {
                if (fa.Personagem != tr.Personagem) continue;
                if (f < fa.Inicio || f >= fa.Inicio + fa.Quadros) continue;
                bool? aberta = null;
                foreach (var m in fa.Marcas) if (m.Quadro <= f) aberta = m.Aberta;
                if (aberta == null) continue;
                string sufixo = aberta.Value ? "boca-aberta" : "boca-fechada";
                PoseInfo atual, gen;
                if (ep.Poses.ContainsKey(pose + "+" + sufixo)) pose = pose + "+" + sufixo;
                else if (ep.Poses.TryGetValue(pose, out atual) && ep.Poses.TryGetValue(tr.Personagem + ":" + sufixo, out gen)
                         && atual.Img.W == gen.Img.W && atual.Img.H == gen.Img.H && atual.PivoX == gen.PivoX && atual.PivoY == gen.PivoY)
                    pose = gen.Nome;
            }
            if (tr.Piscada && pose != null && Piscando(ep, cena, tr, f) && ep.Poses.ContainsKey(pose + "+olhos-fechados"))
                pose = pose + "+olhos-fechados";
            return pose;
        }
        // Piscada deterministica: intervalos de 2,5..5s sorteados por hash da
        // seed (personagem+cena quando seed nao declarada), duracao 3 quadros
        // (4 em twos, pra segurar um desenho inteiro). Funcao pura do quadro.
        public static bool Piscando(Episodio ep, Cena cena, Trilha tr, int f)
        {
            uint h = tr.PiscadaSeed != 0 ? (uint)tr.PiscadaSeed : Macros.Fnv1a(tr.Personagem + "|piscada|" + cena.Numero);
            int dur = cena.Exposicao == "twos" ? 4 : 3;
            int t = (int)(h % (uint)Math.Max(1, ep.Fps * 2));
            for (int k = 0; k < 10000; k++)
            {
                if (f >= t && f < t + dur) return true;
                if (t > f) return false;
                h = h * 1664525u + 1013904223u;
                int intervalo = ep.Fps * 5 / 2 + (int)((h >> 8) % (uint)Math.Max(1, ep.Fps * 5 / 2));
                t += dur + intervalo;
            }
            return false;
        }
        // Socket nomeado no mundo: posicao do socket da pose do dono com
        // escala/rotacao/espelho/poseBase e camera (o mundo ja e o plano da
        // camera; quem desenha aplica zoom/pan depois, igual a trilha).
        // poseFixa != null usa dono:poseFixa; senao a pose atual do dono
        // (variante boca/piscada sem o socket cai pra pose base da trilha).
        public static bool SocketMundo(Episodio ep, Cena cena, string donoNome, string poseFixa, string socket,
            int f, bool twos, out int sx, out int sy)
        {
            return SocketMundoProf(ep, cena, donoNome, poseFixa, socket, f, twos, 0, out sx, out sy);
        }
        static bool SocketMundoProf(Episodio ep, Cena cena, string donoNome, string poseFixa, string socket,
            int f, bool twos, int profundidade, out int sx, out int sy)
        {
            sx = 0; sy = 0;
            Trilha dono = null;
            foreach (var outra in cena.Trilhas) if (outra.Personagem == donoNome) dono = outra;
            if (dono == null) return false;
            string poseNome = poseFixa != null ? donoNome + ":" + poseFixa : PoseEfetiva(ep, cena, dono, f);
            PoseInfo info; int[] anc;
            if (poseNome == null || !ep.Poses.TryGetValue(poseNome, out info) || !info.Ancoras.TryGetValue(socket, out anc))
            {
                if (poseFixa != null) return false;
                poseNome = PoseEm(dono, f);
                if (poseNome == null || !ep.Poses.TryGetValue(poseNome, out info) || !info.Ancoras.TryGetValue(socket, out anc))
                    return false;
            }
            int dx0, dy0, descX, descY, drot, dop, dalt; bool desp;
            TransformEfetivoProf(ep, cena, dono, f, twos, profundidade + 1, out dx0, out dy0, out descX, out descY, out drot, out desp, out dop, out dalt);
            double ox = (anc[0] - info.PivoX) * descX / 10000.0 * info.FatorPoseBasePermil / 1000.0;
            double oy = (anc[1] - info.PivoY) * descY / 10000.0 * info.FatorPoseBasePermil / 1000.0;
            if (desp) ox = -ox;
            double th = drot * Math.PI / 18000.0;
            sx = dx0 + (int)Math.Round(ox * Math.Cos(th) - oy * Math.Sin(th));
            sy = dy0 + (int)Math.Round(ox * Math.Sin(th) + oy * Math.Cos(th));
            return true;
        }
        // Posicao efetiva: prop preso segue a ancora do dono (avaliada com o
        // atraso do follow-through) e VFX com alvo nasce no socket do dono;
        // as chaves da trilha viram deslocamento sobre esse ponto.
        public static void TransformEfetivo(Episodio ep, Cena cena, Trilha tr, int f, bool twos,
            out int x, out int y, out int escX, out int escY, out int rot, out bool esp, out int opacidade, out int altura)
        {
            TransformEfetivoProf(ep, cena, tr, f, twos, 0, out x, out y, out escX, out escY, out rot, out esp, out opacidade, out altura);
        }
        static void TransformEfetivoProf(Episodio ep, Cena cena, Trilha tr, int f, bool twos, int profundidade,
            out int x, out int y, out int escX, out int escY, out int rot, out bool esp, out int opacidade, out int altura)
        {
            TransformEm(tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out opacidade, out altura);
            if (profundidade > 4) return; // ciclo preso/alvo nao trava o render (conferencia acusa)
            if (tr.AlvoDono != null)
            {
                int sx, sy;
                if (SocketMundoProf(ep, cena, tr.AlvoDono, tr.AlvoPose, tr.AlvoSocket, f, twos, profundidade, out sx, out sy))
                { x += sx; y += sy; }
                return;
            }
            if (tr.PresoNome == null) return;
            int fd = Math.Max(0, f - tr.PresoAtraso);
            int ax, ay;
            if (!SocketMundoProf(ep, cena, tr.PresoNome, null, tr.PresoAncora, fd, twos, profundidade, out ax, out ay)) return;
            x += ax; y += ay;
        }
    }

    // ============================== PLANO DO EPISODIO ==============================
    sealed class EntradaPlano { public int Cena, Quadro, Peso; }
    sealed class ItemPlano { public List<EntradaPlano> Entradas = new List<EntradaPlano>(); public int FadePreto; }
    static class Plano
    {
        // Caminho completo usado pelo render: monta cena a cena aplicando fade e crossfade.
        public static List<ItemPlano> MontarComTransicoes(Episodio ep)
        {
            var itens = new List<ItemPlano>();
            for (int s = 0; s < ep.Cenas.Count; s++)
            {
                var cena = ep.Cenas[s];
                int inicioDesta = itens.Count;
                for (int f = 0; f < cena.Duracao; f++)
                    itens.Add(new ItemPlano { Entradas = { new EntradaPlano { Cena = s, Quadro = f, Peso = 1000 } } });
                if (s > 0)
                {
                    var ant = ep.Cenas[s - 1];
                    int n = ant.TransicaoQuadros;
                    if (ant.TransicaoTipo == "fade" && n > 0)
                    {
                        for (int i = 0; i < n; i++) itens[inicioDesta - n + i].FadePreto = (i + 1) * 1000 / n;
                        for (int i = 0; i < n; i++) itens[inicioDesta + i].FadePreto = 1000 - (i + 1) * 1000 / n;
                    }
                    else if (ant.TransicaoTipo == "crossfade" && n > 0)
                    {
                        // os N primeiros itens desta cena viram mistura com os N ultimos quadros da cena anterior
                        for (int i = 0; i < n; i++)
                        {
                            int w = (i + 1) * 1000 / (n + 1);
                            var item = itens[inicioDesta + i];
                            item.Entradas.Insert(0, new EntradaPlano { Cena = s - 1, Quadro = ant.Duracao - n + i, Peso = 1000 - w });
                            item.Entradas[1].Peso = w;
                        }
                        // o total encurta em N: os itens misturados substituem os N ultimos da cena anterior,
                        // que neste desenho ja foram emitidos; removemos os N itens puros anteriores ao inicio desta cena
                        itens.RemoveRange(inicioDesta - n, n);
                    }
                }
            }
            return itens;
        }
    }

    // ============================== COMPOSITOR ==============================
    static class Compositor
    {
        // Coordenada continua da amostragem suave: o centro do pixel mestre m mapeado para o
        // espaco de centros de pixel da fonte. i0 = coluna base; fx256 = fracao em 1/256
        // (arredondamento metade-para-cima, deterministico). A conferencia usa a mesma conta
        // para medir a pegada exata da janela.
        public static int ColunaSuaveQ(int off, int m, int zoom) { int i0, fx; ColunaSuave(off, m, zoom, out i0, out fx); return i0; }
        public static void ColunaSuave(int off, int m, int zoom, out int i0, out int fx256)
        {
            double s = off + (m + 0.5) * 1000.0 / zoom - 0.5;
            Frac256(s, out i0, out fx256);
        }
        static void Frac256(double s, out int i0, out int f256)
        {
            i0 = (int)Math.Floor(s);
            f256 = (int)Math.Floor((s - i0) * 256.0 + 0.5);
            if (f256 == 256) { i0++; f256 = 0; }
        }
        // Bilinear com alfa pre-multiplicado e pesos em ponto fixo (1/256 por eixo).
        // Vizinho fora do bitmap conta como transparente. Depois da fracao quantizada,
        // so aritmetica inteira: mesmo resultado em qualquer plataforma.
        // clampBorda (so area-borda, so camada): vizinho fora do bitmap
        // repete o pixel da borda em vez de contar transparente.
        static void AmostraSuave(Bitmap src, int i0, int j0, int fx, int fy, out byte r, out byte g, out byte b, out byte a, bool clampBorda = false)
        {
            int wx0 = 256 - fx, wy0 = 256 - fy;
            long pr = 0, pg = 0, pb = 0, pa = 0;
            for (int dj = 0; dj <= 1; dj++)
            {
                int sy = j0 + dj;
                if (clampBorda) sy = Math.Max(0, Math.Min(src.H - 1, sy));
                else if (sy < 0 || sy >= src.H) continue;
                int wy = dj == 0 ? wy0 : fy;
                if (wy == 0) continue;
                for (int di = 0; di <= 1; di++)
                {
                    int sx = i0 + di;
                    if (clampBorda) sx = Math.Max(0, Math.Min(src.W - 1, sx));
                    else if (sx < 0 || sx >= src.W) continue;
                    int w = (di == 0 ? wx0 : fx) * wy;
                    if (w == 0) continue;
                    int si = (sy * src.W + sx) * 4;
                    int sa = src.Px[si + 3];
                    if (sa == 0) continue;
                    pa += (long)w * sa;
                    pr += (long)w * src.Px[si] * sa;
                    pg += (long)w * src.Px[si + 1] * sa;
                    pb += (long)w * src.Px[si + 2] * sa;
                }
            }
            if (pa == 0) { r = 0; g = 0; b = 0; a = 0; return; }
            a = (byte)Math.Min(255, (pa + 32768) >> 16);
            r = (byte)Math.Min(255, (pr + pa / 2) / pa);
            g = (byte)Math.Min(255, (pg + pa / 2) / pa);
            b = (byte)Math.Min(255, (pb + pa / 2) / pa);
        }

        // Desfoque de lente (Bloco 5): box blur separavel, 3 passadas (H+V),
        // alfa pre-multiplicado (sem vazar cor do transparente), cacheado por
        // (imagem, raio) - camada estatica desfoca uma vez, nao por quadro,
        // entao o render paralelo mantem o ganho. Trava protege o cache.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Bitmap, Dictionary<int, Bitmap>> CacheDesfoque =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Bitmap, Dictionary<int, Bitmap>>();
        static readonly object TravaDesfoque = new object();
        public static Bitmap Desfocado(Bitmap src, int raio)
        {
            if (raio <= 0) return src;
            lock (TravaDesfoque)
            {
                Dictionary<int, Bitmap> porRaio;
                if (!CacheDesfoque.TryGetValue(src, out porRaio)) { porRaio = new Dictionary<int, Bitmap>(); CacheDesfoque.Add(src, porRaio); }
                Bitmap pronto;
                if (porRaio.TryGetValue(raio, out pronto)) return pronto;
                pronto = BoxBlur3(src, raio);
                porRaio[raio] = pronto;
                return pronto;
            }
        }
        static Bitmap BoxBlur3(Bitmap src, int raio)
        {
            int W = src.W, H = src.H;
            // pre-multiplica: canais viram cor*alfa (0..65025) e alfa*255
            long[] atual = new long[W * H * 4];
            for (int i = 0; i < W * H; i++)
            {
                int a = src.Px[i * 4 + 3];
                atual[i * 4] = src.Px[i * 4] * a;
                atual[i * 4 + 1] = src.Px[i * 4 + 1] * a;
                atual[i * 4 + 2] = src.Px[i * 4 + 2] * a;
                atual[i * 4 + 3] = a * 255;
            }
            for (int passada = 0; passada < 3; passada++)
            {
                atual = BlurEixo(atual, W, H, raio, true);
                atual = BlurEixo(atual, W, H, raio, false);
            }
            var dst = new Bitmap(W, H);
            for (int i = 0; i < W * H; i++)
            {
                long a255 = atual[i * 4 + 3];
                int a = (int)Math.Min(255, (a255 + 127) / 255);
                dst.Px[i * 4 + 3] = (byte)a;
                if (a255 > 0)
                    for (int c = 0; c < 3; c++)
                        dst.Px[i * 4 + c] = (byte)Math.Min(255, (atual[i * 4 + c] * 255 + a255 / 2) / a255);
            }
            return dst;
        }
        static long[] BlurEixo(long[] src, int W, int H, int raio, bool horizontal)
        {
            var dst = new long[src.Length];
            int n = horizontal ? W : H;
            int linhas = horizontal ? H : W;
            int janela = 2 * raio + 1;
            var prefixo = new long[(n + 1) * 4];
            for (int l = 0; l < linhas; l++)
            {
                for (int c = 0; c < 4; c++) prefixo[c] = 0;
                for (int i = 0; i < n; i++)
                {
                    int idx = horizontal ? (l * W + i) * 4 : (i * W + l) * 4;
                    for (int c = 0; c < 4; c++) prefixo[(i + 1) * 4 + c] = prefixo[i * 4 + c] + src[idx + c];
                }
                for (int i = 0; i < n; i++)
                {
                    int a = Math.Max(0, i - raio), b = Math.Min(n - 1, i + raio);
                    int idx = horizontal ? (l * W + i) * 4 : (i * W + l) * 4;
                    // borda com clamp: o que falta fora da imagem repete a ponta
                    int faltaA = raio - (i - a), faltaB = raio - (b - i);
                    int idxA = horizontal ? (l * W + a) * 4 : (a * W + l) * 4;
                    int idxB = horizontal ? (l * W + b) * 4 : (b * W + l) * 4;
                    for (int c = 0; c < 4; c++)
                    {
                        long soma = prefixo[(b + 1) * 4 + c] - prefixo[a * 4 + c]
                            + faltaA * src[idxA + c] + faltaB * src[idxB + c];
                        dst[idx + c] = (soma + janela / 2) / janela;
                    }
                }
            }
            return dst;
        }
        // Amostragem por area: media pre-multiplicada da pegada do pixel de
        // saida na fonte (reducao sem serrilhado nem fervilhar). Pegada <= 1
        // cai no bilinear suave, que ja e a media certa ali.
        static void AmostraArea(Bitmap src, double cx, double cy, double meiaX, double meiaY,
            out byte r, out byte g, out byte b, out byte a, bool clampBorda = false)
        {
            int x0 = (int)Math.Floor(cx - meiaX), x1 = (int)Math.Ceiling(cx + meiaX);
            int y0 = (int)Math.Floor(cy - meiaY), y1 = (int)Math.Ceiling(cy + meiaY);
            if (!clampBorda)
            {
                x0 = Math.Max(0, x0); x1 = Math.Min(src.W - 1, x1);
                y0 = Math.Max(0, y0); y1 = Math.Min(src.H - 1, y1);
            }
            if (x1 < x0 || y1 < y0) { r = 0; g = 0; b = 0; a = 0; return; }
            int passoX = Math.Max(1, (x1 - x0 + 1) / 32), passoY = Math.Max(1, (y1 - y0 + 1) / 32);
            long pr = 0, pg = 0, pb = 0, pa = 0, n = 0;
            for (int y = y0; y <= y1; y += passoY)
                for (int x = x0; x <= x1; x += passoX)
                {
                    // clampBorda: indice fora repete o pixel da borda (e conta
                    // na media); sem clamp, x/y ja vem truncados como antes
                    int sx = clampBorda ? Math.Max(0, Math.Min(src.W - 1, x)) : x;
                    int sy = clampBorda ? Math.Max(0, Math.Min(src.H - 1, y)) : y;
                    int si = (sy * src.W + sx) * 4;
                    int sa = src.Px[si + 3];
                    pa += sa; pr += (long)src.Px[si] * sa; pg += (long)src.Px[si + 1] * sa; pb += (long)src.Px[si + 2] * sa;
                    n++;
                }
            if (pa == 0) { r = 0; g = 0; b = 0; a = 0; return; }
            a = (byte)Math.Min(255, (pa + n / 2) / n);
            r = (byte)Math.Min(255, (pr + pa / 2) / pa);
            g = (byte)Math.Min(255, (pg + pa / 2) / pa);
            b = (byte)Math.Min(255, (pb + pa / 2) / pa);
        }

        // M1: variantes premultiplicadas das amostras - devolvem cor*alfa/255
        // e alfa, prontas pro OverPremultiplicado (sem ida e volta straight).
        static void AmostraSuavePremult(Bitmap src, int i0, int j0, int fx, int fy,
            out int pr, out int pg, out int pb, out int pa)
        {
            int wx0 = 256 - fx, wy0 = 256 - fy;
            long sr = 0, sg = 0, sb = 0, sa = 0;
            for (int dj = 0; dj <= 1; dj++)
            {
                int sy = j0 + dj;
                if (sy < 0 || sy >= src.H) continue;
                int wy = dj == 0 ? wy0 : fy;
                if (wy == 0) continue;
                for (int di = 0; di <= 1; di++)
                {
                    int sx = i0 + di;
                    if (sx < 0 || sx >= src.W) continue;
                    int w = (di == 0 ? wx0 : fx) * wy;
                    if (w == 0) continue;
                    int si = (sy * src.W + sx) * 4;
                    int a = src.Px[si + 3];
                    if (a == 0) continue;
                    sa += (long)w * a;
                    sr += (long)w * src.Px[si] * a;
                    sg += (long)w * src.Px[si + 1] * a;
                    sb += (long)w * src.Px[si + 2] * a;
                }
            }
            pa = (int)Math.Min(255, (sa + 32768) >> 16);
            // premult = media(cor*alfa)/255 ; media = soma/65536
            pr = (int)Math.Min(255, (sr + 32768 * 255L) / (65536L * 255));
            pg = (int)Math.Min(255, (sg + 32768 * 255L) / (65536L * 255));
            pb = (int)Math.Min(255, (sb + 32768 * 255L) / (65536L * 255));
        }
        static void AmostraAreaPremult(Bitmap src, double cx, double cy, double meiaX, double meiaY,
            out int pr, out int pg, out int pb, out int pa)
        {
            int x0 = Math.Max(0, (int)Math.Floor(cx - meiaX)), x1 = Math.Min(src.W - 1, (int)Math.Ceiling(cx + meiaX));
            int y0 = Math.Max(0, (int)Math.Floor(cy - meiaY)), y1 = Math.Min(src.H - 1, (int)Math.Ceiling(cy + meiaY));
            pr = pg = pb = pa = 0;
            if (x1 < x0 || y1 < y0) return;
            int passoX = Math.Max(1, (x1 - x0 + 1) / 32), passoY = Math.Max(1, (y1 - y0 + 1) / 32);
            long sr = 0, sg = 0, sb = 0, sa = 0, n = 0;
            for (int y = y0; y <= y1; y += passoY)
                for (int x = x0; x <= x1; x += passoX)
                {
                    int si = (y * src.W + x) * 4;
                    int a = src.Px[si + 3];
                    sa += a; sr += (long)src.Px[si] * a; sg += (long)src.Px[si + 1] * a; sb += (long)src.Px[si + 2] * a;
                    n++;
                }
            if (n == 0) return;
            pa = (int)Math.Min(255, (sa + n / 2) / n);
            pr = (int)Math.Min(255, (sr + n * 255 / 2) / (n * 255));
            pg = (int)Math.Min(255, (sg + n * 255 / 2) / (n * 255));
            pb = (int)Math.Min(255, (sb + n * 255 / 2) / (n * 255));
        }

        public static Bitmap RenderCena(Episodio ep, int cenaIdx, int f, int outW, int outH)
        {
            var cena = ep.Cenas[cenaIdx];
            var bmp = new Bitmap(outW, outH);
            int camX = Avaliador.CamX(cena, f), camY = Avaliador.CamY(cena, f);
            int zoom = Avaliador.ZoomEm(cena, f);
            int amostragem = cena.Amostragem == "suave" ? 1 : (cena.Amostragem == "area" || cena.Amostragem == "area-borda") ? 2 : 0;
            bool clampBorda = cena.Amostragem == "area-borda"; // so camadas; personagem segue area puro
            // Caminho inteiro legado: vizinho + zoom divisor de 120000 renderiza bit a bit como
            // antes da Fase 1 (k inteiro). Fora disso, formulas gerais pelo zoom.
            int kInteiro = (amostragem == 0 && 120000 % zoom == 0) ? 120000 / zoom : 0;
            foreach (var cam in cena.Camadas) if (!cam.EhFrente) DesenhaCamada(ep, bmp, cam, camX, camY, zoom, kInteiro, amostragem, outW, outH, 1000, 1000, 1000, clampBorda);
            // mascara de janela noturna: escurece/azula so o vao declarado,
            // antes dos atores (quem passa na frente da janela nao tinge)
            AplicaJanelasNoite(ep, cena, bmp, camX, camY, zoom, outW, outH, false);
            bool twos = cena.Exposicao == "twos";
            // ordem por pe (opt-in): quem tem o pe mais pra frente desenha depois;
            // estavel pra empates manterem a ordem do roteiro
            var trilhas = new List<Trilha>(cena.Trilhas);
            if (cena.OrdemPe)
            {
                var peDe = new Dictionary<Trilha, int>();
                foreach (var tr in trilhas)
                {
                    int px, py, peX, peY, prot, pop, palt; bool pesp;
                    try { Avaliador.TransformEfetivo(ep, cena, tr, f, twos, out px, out py, out peX, out peY, out prot, out pesp, out pop, out palt); peDe[tr] = py + palt; }
                    catch { peDe[tr] = 0; }
                }
                trilhas.Sort((a, b) =>
                {
                    int d = peDe[a].CompareTo(peDe[b]);
                    return d != 0 ? d : cena.Trilhas.IndexOf(a).CompareTo(cena.Trilhas.IndexOf(b));
                });
            }
            // duas passadas quando ha sombra do motor (procedural/recorte):
            // sombras primeiro (presas ao chao), corpos depois - sombra de um
            // nao cobre o pe do outro. Modo por trilha vence o da cena.
            bool temSombraMotor = false;
            foreach (var tr in trilhas)
            {
                if (tr.Luminoso) continue; // luz nao projeta sombra do motor
                PoseInfo infoTr = null;
                string poseTr = Avaliador.PoseEfetiva(ep, cena, tr, f);
                if (poseTr != null) ep.Poses.TryGetValue(poseTr, out infoTr);
                string modo = ModoSombraEfetivo(cena, tr, infoTr);
                if (modo == "procedural" || modo == "recorte" || modo == "ambas" || modo == "perfil") temSombraMotor = true;
            }
            for (int passada = 0; passada < 2; passada++)
            {
                bool soSombra = temSombraMotor && passada == 0;
                if (passada == 1 && !temSombraMotor) break;
                foreach (var tr in trilhas)
                    if (!tr.Luminoso) // luz entra depois do tint-cena, abaixo
                        DesenhaTrilha(ep, cena, bmp, tr, f, twos, camX, camY, zoom, kInteiro, amostragem, outW, outH, soSombra);
            }
            // tint-cena: multiplica o ja composto (cenario base + sombras +
            // atores) de uma vez; halo/luminoso/particulas (luz) e vinheta
            // vem depois. Camadas de frente recebem os mesmos fatores.
            if (cena.TintCenaForca > 0) AplicaTintCena(bmp, cena);
            // halo aditivo (candeia), trilha luminosa (brilho somado, isento
            // do tint) e poeira no feixe: luz sobre os atores, atras dos
            // elementos de frente (a lente ve o primeiro plano depois)
            foreach (var tr in trilhas) if (tr.TemHalo) DesenhaHalo(ep, cena, bmp, tr, f, twos, camX, camY, zoom, kInteiro, outW, outH);
            foreach (var tr in trilhas)
                if (tr.Luminoso)
                    DesenhaTrilha(ep, cena, bmp, tr, f, twos, camX, camY, zoom, kInteiro, amostragem, outW, outH, false);
            if (cena.PartQtd > 0) DesenhaParticulas(ep, cena, bmp, f, outW, outH);
            int tcR, tcG, tcB; FatoresTint(cena.TintCenaR, cena.TintCenaG, cena.TintCenaB, cena.TintCenaForca, out tcR, out tcG, out tcB);
            foreach (var cam in cena.Camadas) if (cam.EhFrente) DesenhaCamada(ep, bmp, cam, camX, camY, zoom, kInteiro, amostragem, outW, outH, tcR, tcG, tcB, clampBorda);
            AplicaJanelasNoite(ep, cena, bmp, camX, camY, zoom, outW, outH, true);
            if (cena.Vinheta > 0) AplicaVinheta(bmp, cena.Vinheta);
            return bmp;
        }
        // Uma trilha num quadro: sombra do motor (soSombra) ou corpo.
        // Trilha luminosa so e chamada depois do tint-cena e desenha
        // aditiva; as demais, nas passadas normais, como sempre.
        static void DesenhaTrilha(Episodio ep, Cena cena, Bitmap bmp, Trilha tr, int f, bool twos,
            int camX, int camY, int zoom, int kInteiro, int amostragem, int outW, int outH, bool soSombra)
        {
            string poseNome = Avaliador.PoseEfetiva(ep, cena, tr, f);
            if (poseNome == null) return;
            PoseInfo info;
            if (!ep.Poses.TryGetValue(poseNome, out info) || info.Img == null) return;
            int x, y, escX, escY, rot, opacidade, altura; bool esp;
            Avaliador.TransformEfetivo(ep, cena, tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out opacidade, out altura);
            if (opacidade <= 0) return;
            // a camera vale para o personagem/objeto como vale para as camadas (plano de
            // parallax 100): posicao e escala passam pelo mesmo zoom da janela lida
            int wx, wy; double escZX, escZY;
            if (kInteiro > 0)
            {
                wx = (int)Math.Round((x - camX) * 120.0 / kInteiro); wy = (int)Math.Round((y - camY) * 120.0 / kInteiro);
                escZX = escX * 12.0 / (kInteiro * 10); escZY = escY * 12.0 / (kInteiro * 10);
            }
            else
            {
                wx = (int)Math.Round((x - camX) * (double)zoom / 1000.0); wy = (int)Math.Round((y - camY) * (double)zoom / 1000.0);
                escZX = escX * (double)zoom / 100000.0; escZY = escY * (double)zoom / 100000.0;
            }
            // poseBase: a pose herda a razao do corpo da pose base
            if (info.FatorPoseBasePermil != 1000)
            {
                escZX = escZX * info.FatorPoseBasePermil / 1000.0;
                escZY = escZY * info.FatorPoseBasePermil / 1000.0;
            }
            string modoSombra = ModoSombraEfetivo(cena, tr, info);
            if (soSombra)
            {
                if (modoSombra != "procedural" && modoSombra != "recorte" && modoSombra != "ambas" && modoSombra != "perfil") return;
                int alturaTela = kInteiro > 0
                    ? (int)Math.Round(altura * 120.0 / kInteiro)
                    : (int)Math.Round(altura * (double)zoom / 1000.0);
                if (modoSombra == "ambas")
                {
                    // recorte primeiro (relevo), procedural depois (ancora
                    // os pes por cima); 70% cada = sutil, sem dobrar
                    DesenhaSombraRecorte(ep, bmp, info, wx, wy + alturaTela, escZX, escZY, esp, opacidade * 70 / 100, altura, outW, outH);
                    DesenhaSombraProcedural(ep, bmp, info, wx, wy + alturaTela, escZX, escZY, altura, opacidade * 70 / 100, outW, outH);
                }
                else if (modoSombra == "procedural")
                    DesenhaSombraProcedural(ep, bmp, info, wx, wy + alturaTela, escZX, escZY, altura, opacidade, outW, outH);
                else if (modoSombra == "perfil")
                    DesenhaSombraPerfil(ep, bmp, info, wx, wy + alturaTela, escZX, escZY, esp, opacidade, altura, outW, outH,
                        tr.PerfilSombra ?? info.PerfilSombra);
                else
                    DesenhaSombraRecorte(ep, bmp, info, wx, wy + alturaTela, escZX, escZY, esp, opacidade, altura, outW, outH);
            }
            else
            {
                // assada mantem a sombra do PNG; procedural/recorte/nao
                // apagam o alfa baixo assado (limite conhecido: veu
                // translucido com alfa <=80 tambem some). Luminoso: aditivo,
                // sem tint da cena e sem corte de alfa baixo (a borda suave
                // do brilho e a luz).
                int amostTrilha = (cena.ComposicaoPremult && amostragem == 0 && !tr.Luminoso) ? 1 : amostragem;
                DesenhaPersonagem(ep, bmp, info, wx, wy, escZX, escZY, rot, esp, amostTrilha, outW, outH, opacidade, modoSombra == "assada", tr.Luminoso ? null : cena, tr.Desfoque, tr.Luminoso);
                if (tr.SubPecas.Count > 0)
                    DesenhaSubPecas(ep, cena, bmp, tr, f, twos, wx, wy, escZX, escZY, rot, esp, opacidade, amostTrilha, outW, outH, tr.Luminoso);
            }
        }
        public static int OffsetCamada(int cam, int lado, int zoom, int parallax)
        {
            int janela = (int)Math.Round(lado * 1000.0 / zoom);
            return (cam * parallax + (lado - janela) / 2 * (100 - parallax)) / 100;
        }
        static void FatoresTint(int r, int g, int b, int forca, out int fr, out int fg, out int fb)
        {
            fr = 1000 - forca * 10 + forca * 10 * r / 255;
            fg = 1000 - forca * 10 + forca * 10 * g / 255;
            fb = 1000 - forca * 10 + forca * 10 * b / 255;
        }
        static void AplicaTintCena(Bitmap bmp, Cena cena)
        {
            int fr, fg, fb; FatoresTint(cena.TintCenaR, cena.TintCenaG, cena.TintCenaB, cena.TintCenaForca, out fr, out fg, out fb);
            for (int i = 0; i < bmp.Px.Length; i += 4)
            {
                if (bmp.Px[i + 3] == 0) continue;
                bmp.Px[i] = (byte)(bmp.Px[i] * fr / 1000);
                bmp.Px[i + 1] = (byte)(bmp.Px[i + 1] * fg / 1000);
                bmp.Px[i + 2] = (byte)(bmp.Px[i + 2] * fb / 1000);
            }
        }
        // Sombra de chao do motor so existe com chao: trilha noChao: false
        // (na mao, sobre movel, close/busto) e cena chao: aereo (anjos no
        // ceu, com groundShadow: false) nao projetam procedural nem recorte,
        // mesmo se a cena/trilha declarar ambas. O modo assada continua
        // valendo (veu do PNG; apaga com sombra: nao).
        public static string ModoSombraEfetivo(Cena cena, Trilha tr, PoseInfo info = null)
        {
            // perfilSombra (trilha vence sidecar): sem_sombra desliga tudo
            // (inclusive o veu assado); rasteiro/apoiado desenham a sombra de
            // contato do perfil mesmo sobre movel (noChao: false) - e opt-in
            // declarado, nao sombra de chao generica. em_pe = comportamento
            // de sempre (modo da cena/trilha).
            string perfil = tr.PerfilSombra ?? (info != null ? info.PerfilSombra : null);
            if (perfil == "sem_sombra") return "nao";
            if (perfil == "rasteiro" || perfil == "apoiado") return "perfil";
            string modo = tr.SombraModo ?? cena.SombraModo;
            if ((tr.SemChao || cena.ChaoTipo == "aereo") && modo != "assada") return "nao";
            return modo;
        }
        // Janela noturna: retangulos declarados (camada: px do bitmap dela,
        // com o parallax dela; sidecar de cenario: px do mestre, plano 100)
        // escurecem/azulam so o vao, e so em cena com tint-cena. Fatores por
        // forca F: R (1000-8F), G (1000-7F), B (1000-4F) permil - o azul cai
        // menos, o vao vira noite fria em vez de buraco cinza.
        static void AplicaJanelasNoite(Episodio ep, Cena cena, Bitmap bmp, int camX, int camY, int zoom, int outW, int outH, bool frente)
        {
            if (cena.TintCenaForca <= 0) return;
            var retangulos = new List<double[]>(); // x0,y0,x1,y1 em px do mestre-tela, forca
            foreach (var cam in cena.Camadas)
            {
                if (cam.EhFrente != frente) continue;
                int offX = OffsetCamada(camX, ep.QuadroW, zoom, cam.Parallax);
                int offY = OffsetCamada(camY, ep.QuadroH, zoom, cam.Parallax);
                foreach (var j in cam.JanelasNoite)
                    retangulos.Add(new double[] {
                        (j[0] - offX) * (double)zoom / 1000.0, (j[1] - offY) * (double)zoom / 1000.0,
                        (j[0] + j[2] - offX) * (double)zoom / 1000.0, (j[1] + j[3] - offY) * (double)zoom / 1000.0, j[4] });
            }
            if (!frente && cena.Chao != null)
                foreach (var j in cena.Chao.Janelas)
                    retangulos.Add(new double[] {
                        (j[0] - camX) * (double)zoom / 1000.0, (j[1] - camY) * (double)zoom / 1000.0,
                        (j[0] + j[2] - camX) * (double)zoom / 1000.0, (j[1] + j[3] - camY) * (double)zoom / 1000.0, j[4] });
            foreach (var r in retangulos)
            {
                int forca = (int)r[4];
                int fr = 1000 - 8 * forca, fg = 1000 - 7 * forca, fb = 1000 - 4 * forca;
                int u0 = Math.Max(0, (int)Math.Floor(r[0] * outW / ep.QuadroW));
                int u1 = Math.Min(outW - 1, (int)Math.Ceiling(r[2] * outW / ep.QuadroW) - 1);
                int v0 = Math.Max(0, (int)Math.Floor(r[1] * outH / ep.QuadroH));
                int v1 = Math.Min(outH - 1, (int)Math.Ceiling(r[3] * outH / ep.QuadroH) - 1);
                for (int v = v0; v <= v1; v++)
                    for (int u = u0; u <= u1; u++)
                    {
                        int di = bmp.Idx(u, v);
                        if (bmp.Px[di + 3] == 0) continue;
                        bmp.Px[di] = (byte)(bmp.Px[di] * fr / 1000);
                        bmp.Px[di + 1] = (byte)(bmp.Px[di + 1] * fg / 1000);
                        bmp.Px[di + 2] = (byte)(bmp.Px[di + 2] * fb / 1000);
                    }
            }
        }
        // Sombra de perfil: rasteiro = oclusao colada e achatada sob o corpo
        // inteiro (centro da caixa opaca, offsetY +2px, elipse larga e baixa);
        // apoiado = contato sob a base, centrada na caixa, sem o deslocamento
        // da silhueta de personagem em pe. Nenhuma das duas encolhe com o
        // canal altura: contato e contato (quem voa declara sem_sombra/em_pe).
        static void DesenhaSombraPerfil(Episodio ep, Bitmap dst, PoseInfo info, int wx, int wyChao,
            double escZX, double escZY, bool esp, int opacidade, int altura, int outW, int outH, string perfil)
        {
            int larguraFigura = Math.Max(1, info.CaixaMaxX - info.CaixaMinX + 1);
            int alturaFigura = Math.Max(1, info.CaixaMaxY - info.CaixaMinY + 1);
            // M1: centro na caixa opaca real, cy na linha de contato real;
            // deslocamento lateral e queda de densidade so com altura > 0.
            double cx = QualidadeM1.CentroContatoX(info, wx, escZX, esp) + QualidadeM1.DeslocamentoSombraX(altura);
            double contato = QualidadeM1.LinhaContato(info, wyChao, escZY);
            int densidade = QualidadeM1.DensidadeSombraPermil(altura, alturaFigura * escZY / 100.0);
            double raioX, raioY, cy = contato; int alfaCentro;
            if (perfil == "rasteiro")
            {
                raioX = larguraFigura * escZX / 100.0 * 0.50;
                raioY = Math.Max(2.0, raioX / 10.0);
                alfaCentro = 95 * opacidade / 100 * densidade / 1000;
            }
            else // apoiado
            {
                raioX = larguraFigura * escZX / 100.0 * 0.42;
                raioY = Math.Max(2.0, raioX / 5.0);
                alfaCentro = 80 * opacidade / 100 * densidade / 1000;
            }
            if (alfaCentro <= 0 || raioX < 2) return;
            int mX0 = (int)Math.Floor(cx - raioX), mX1 = (int)Math.Ceiling(cx + raioX);
            int mY0 = (int)Math.Floor(cy - raioY), mY1 = (int)Math.Ceiling(cy + raioY);
            int u0 = Math.Max(0, mX0 * outW / ep.QuadroW - 1), u1 = Math.Min(outW - 1, mX1 * outW / ep.QuadroW + 1);
            int v0 = Math.Max(0, mY0 * outH / ep.QuadroH - 1), v1 = Math.Min(outH - 1, mY1 * outH / ep.QuadroH + 1);
            for (int v = v0; v <= v1; v++)
            {
                int my = v * ep.QuadroH / outH;
                double dyN = (my - cy) / raioY;
                if (dyN < -1 || dyN > 1) continue;
                for (int u = u0; u <= u1; u++)
                {
                    int mx = u * ep.QuadroW / outW;
                    double dxN = (mx - cx) / raioX;
                    double d2 = dxN * dxN + dyN * dyN;
                    if (d2 >= 1) continue;
                    int a = (int)Math.Round(alfaCentro * (1 - d2));
                    if (a > 0) dst.OverAmostra(u, v, 0, 0, 0, (byte)a);
                }
            }
        }
        static void DesenhaCamada(Episodio ep, Bitmap dst, Camada cam, int camX, int camY, int zoom, int kInteiro, int amostragem, int outW, int outH, int tcR = 1000, int tcG = 1000, int tcB = 1000, bool clampBorda = false)
        {
            string abs = Path.Combine(ep.Diretorio, cam.Caminho.Replace('/', Path.DirectorySeparatorChar));
            Bitmap src;
            if (!ep.Bitmaps.TryGetValue(abs, out src) || src == null) return;
            if (cam.Desfoque > 0) src = Desfocado(src, cam.Desfoque);
            int offX = OffsetCamada(camX, ep.QuadroW, zoom, cam.Parallax), offY = OffsetCamada(camY, ep.QuadroH, zoom, cam.Parallax);
            if (amostragem == 0)
            {
                int[] colQx = new int[outW];
                for (int u = 0; u < outW; u++)
                {
                    int mx = u * ep.QuadroW / outW;
                    colQx[u] = kInteiro > 0 ? offX + mx * kInteiro / 120 : offX + mx * 1000 / zoom;
                    if (cam.Espelho) colQx[u] = src.W - 1 - colQx[u]; // leitura espelhada do bitmap
                }
                int[] rowQy = new int[outH];
                for (int v = 0; v < outH; v++)
                {
                    int my = v * ep.QuadroH / outH;
                    rowQy[v] = kInteiro > 0 ? offY + my * kInteiro / 120 : offY + my * 1000 / zoom;
                }
                for (int v = 0; v < outH; v++)
                {
                    int qy = rowQy[v];
                    if (qy < 0 || qy >= src.H) continue;
                    for (int u = 0; u < outW; u++)
                    {
                        int qx = colQx[u];
                        if (qx < 0 || qx >= src.W) continue;
                        if (tcR == 1000 && tcG == 1000 && tcB == 1000) dst.Over(u, v, src, qx, qy);
                        else
                        {
                            int si = src.Idx(qx, qy);
                            dst.OverAmostra(u, v, (byte)(src.Px[si] * tcR / 1000), (byte)(src.Px[si + 1] * tcG / 1000), (byte)(src.Px[si + 2] * tcB / 1000), src.Px[si + 3]);
                        }
                    }
                }
                return;
            }
            if (amostragem == 2)
            {
                double passoX = ep.QuadroW / (double)outW * 1000.0 / zoom;
                double passoY = ep.QuadroH / (double)outH * 1000.0 / zoom;
                for (int v = 0; v < outH; v++)
                {
                    double cy = offY + (v * ep.QuadroH / (double)outH + 0.5) * 1000.0 / zoom - 0.5;
                    for (int u = 0; u < outW; u++)
                    {
                        double cx = offX + (u * ep.QuadroW / (double)outW + 0.5) * 1000.0 / zoom - 0.5;
                        if (cam.Espelho) cx = src.W - 1 - cx;
                        byte r, g, b, a;
                        if (passoX <= 1.05 && passoY <= 1.05)
                        {
                            int i0, fx, j0, fy;
                            Frac256(cx, out i0, out fx); Frac256(cy, out j0, out fy);
                            AmostraSuave(src, i0, j0, fx, fy, out r, out g, out b, out a, clampBorda);
                        }
                        else AmostraArea(src, cx, cy, passoX / 2, passoY / 2, out r, out g, out b, out a, clampBorda);
                        dst.OverAmostra(u, v, (byte)(r * tcR / 1000), (byte)(g * tcG / 1000), (byte)(b * tcB / 1000), a);
                    }
                }
                return;
            }
            int[] colI0 = new int[outW]; int[] colFx = new int[outW];
            for (int u = 0; u < outW; u++)
            {
                ColunaSuave(offX, u * ep.QuadroW / outW, zoom, out colI0[u], out colFx[u]);
                if (cam.Espelho)
                {
                    // espelha o ponto de amostra: s' = (W-1) - s
                    if (colFx[u] == 0) colI0[u] = src.W - 1 - colI0[u];
                    else { colI0[u] = src.W - 2 - colI0[u]; colFx[u] = 256 - colFx[u]; }
                }
            }
            int[] rowI0 = new int[outH]; int[] rowFy = new int[outH];
            for (int v = 0; v < outH; v++) ColunaSuave(offY, v * ep.QuadroH / outH, zoom, out rowI0[v], out rowFy[v]);
            for (int v = 0; v < outH; v++)
                for (int u = 0; u < outW; u++)
                {
                    byte r, g, b, a;
                    AmostraSuave(src, colI0[u], rowI0[v], colFx[u], rowFy[v], out r, out g, out b, out a);
                    dst.OverAmostra(u, v, (byte)(r * tcR / 1000), (byte)(g * tcG / 1000), (byte)(b * tcB / 1000), a);
                }
        }
        // Sombra procedural: elipse suave desenhada pelo motor no pivo dos pes,
        // presa ao chao - nao gira com a inclinacao, nao sobe com o bob (canal
        // altura), nao respira com a escala-y. Com altura, encolhe e clareia.
        static void DesenhaSombraProcedural(Episodio ep, Bitmap dst, PoseInfo info, int wx, int wyChao,
            double escZX, double escZY, int altura, int opacidade, int outW, int outH)
        {
            int larguraFigura = Math.Max(1, info.CaixaMaxX - info.CaixaMinX + 1);
            int alturaFigura = Math.Max(1, info.CaixaMaxY - info.CaixaMinY + 1);
            double raioX = larguraFigura * escZX / 100.0 * 0.42;
            double alturaRender = alturaFigura * escZY / 100.0;
            int encolhePermil = alturaRender > 0 ? Math.Min(500, (int)(Math.Abs(altura) * 1000 / alturaRender)) : 0;
            raioX *= (1000 - encolhePermil / 2) / 1000.0;
            double raioY = Math.Max(2.0, raioX / 5.0);
            int alfaCentro = 70 * (1000 - encolhePermil) / 1000 * opacidade / 100;
            if (alfaCentro <= 0 || raioX < 2) return;
            // M1: elipse centrada no contato real (caixa opaca), nao no pivo;
            // altura 0 = colada; altura > 0 desloca lateral e clareia.
            double cxSombra = QualidadeM1.CentroContatoX(info, wx, escZX, false) + QualidadeM1.DeslocamentoSombraX(altura);
            double cySombra = QualidadeM1.LinhaContato(info, wyChao, escZY);
            int mX0 = (int)Math.Floor(cxSombra - raioX), mX1 = (int)Math.Ceiling(cxSombra + raioX);
            int mY0 = (int)Math.Floor(cySombra - raioY), mY1 = (int)Math.Ceiling(cySombra + raioY);
            int u0 = Math.Max(0, mX0 * outW / ep.QuadroW - 1), u1 = Math.Min(outW - 1, mX1 * outW / ep.QuadroW + 1);
            int v0 = Math.Max(0, mY0 * outH / ep.QuadroH - 1), v1 = Math.Min(outH - 1, mY1 * outH / ep.QuadroH + 1);
            for (int v = v0; v <= v1; v++)
            {
                int my = v * ep.QuadroH / outH;
                double dyN = (my - cySombra) / raioY;
                if (dyN < -1 || dyN > 1) continue;
                for (int u = u0; u <= u1; u++)
                {
                    int mx = u * ep.QuadroW / outW;
                    double dxN = (mx - cxSombra) / raioX;
                    double d2 = dxN * dxN + dyN * dyN;
                    if (d2 >= 1) continue;
                    int a = (int)Math.Round(alfaCentro * (1 - d2));
                    if (a > 0) dst.OverAmostra(u, v, 0, 0, 0, (byte)a);
                }
            }
        }
        // Sombra de recorte papercraft: a silhueta da pintura deslocada,
        // presa ao chao - nao gira com a inclinacao do corpo nem sobe com o
        // bob; e o que "vende" o papel sobre o cenario. Etapa A: sem o
        // contorno/halo cinza duro da versao anterior (+10,+4 px fixos,
        // alfa 70 com corte seco no limiar 80 = degrau de ~49/255 na borda
        // da silhueta). Agora: offset curto proporcional a largura da
        // figura (2..5 px), alfa maximo 42 e borda suavizada pelo alfa
        // borrado (raio 3, cacheado), com o veu assado (alfa <=80)
        // subtraido antes da rampa - relevo sutil, sem linha dura.
        // Fantasma descolado: a silhueta e do corpo inteiro; com o corpo
        // erguido (canal altura, ex. moeda a 130px do chao) ela virava uma
        // segunda moeda escura no piso. O alfa cai com a altura e some aos
        // 60% da altura renderizada da figura (bob de passo nao percebe).
        static void DesenhaSombraRecorte(Episodio ep, Bitmap dst, PoseInfo info, int wx, int wyChao,
            double escZX, double escZY, bool esp, int opacidade, int altura, int outW, int outH)
        {
            int larguraFigura = Math.Max(1, info.CaixaMaxX - info.CaixaMinX + 1);
            int alturaFigura = Math.Max(1, info.CaixaMaxY - info.CaixaMinY + 1);
            double larguraRender = larguraFigura * escZX / 100.0;
            double alturaRender = alturaFigura * escZY / 100.0;
            int fatorAltura = 1000;
            if (altura > 0 && alturaRender > 1)
                fatorAltura = Math.Max(0, Math.Min(1000, 1000 - (int)(altura * 1000.0 / (alturaRender * 0.6))));
            int alfaMax = 54 * opacidade / 100 * fatorAltura / 1000;
            if (alfaMax <= 0) return;
            // M1: altura 0 = base da silhueta na linha de contato (offsetY 0,
            // relevo lateral curto); deslocamento vertical so com altura > 0.
            int offsetX = Math.Max(3, Math.Min(6, (int)Math.Round(larguraRender * 27.0 / 1000.0)));
            int offsetY = altura <= 0 ? 0 : Math.Max(1, offsetX / 2);
            byte[] alfaSuave = AlfaSuave(info.Img); // borda suave, zero fora do bitmap
            int srcW = info.Img.W, srcH = info.Img.H;
            int cx = wx + offsetX, cy = wyChao + offsetY;
            double minX = (info.CaixaMinX - info.PivoX) * escZX / 100.0;
            double maxX = (info.CaixaMaxX - info.PivoX) * escZX / 100.0;
            if (esp) { double t = -minX; minX = -maxX; maxX = t; }
            double minY = (info.CaixaMinY - info.PivoY) * escZY / 100.0;
            double maxY = (info.CaixaMaxY - info.PivoY) * escZY / 100.0;
            int margem = 4 + (int)Math.Ceiling(Math.Max(escZX, escZY) / 100.0 * 4);
            int mX0 = (int)Math.Floor(cx + minX) - margem, mX1 = (int)Math.Ceiling(cx + maxX) + margem;
            int mY0 = (int)Math.Floor(cy + minY) - margem, mY1 = (int)Math.Ceiling(cy + maxY) + margem;
            int u0 = Math.Max(0, mX0 * outW / ep.QuadroW - 1), u1 = Math.Min(outW - 1, mX1 * outW / ep.QuadroW + 1);
            int v0 = Math.Max(0, mY0 * outH / ep.QuadroH - 1), v1 = Math.Min(outH - 1, mY1 * outH / ep.QuadroH + 1);
            for (int v = v0; v <= v1; v++)
            {
                int my = v * ep.QuadroH / outH;
                double sy = info.PivoY + (my - cy) * 100.0 / escZY;
                int iy = (int)Math.Floor(sy + 0.5);
                if (iy < 0 || iy >= srcH) continue;
                for (int u = u0; u <= u1; u++)
                {
                    int mx = u * ep.QuadroW / outW;
                    double ox = (mx - cx) * 100.0 / escZX;
                    if (esp) ox = -ox;
                    int ix = (int)Math.Floor(info.PivoX + ox + 0.5);
                    if (ix < 0 || ix >= srcW) continue;
                    int sa = alfaSuave[iy * srcW + ix];
                    if (sa <= 80) continue; // veu assado fora; a rampa comeca no limiar
                    int efetivo = (sa - 80) * 255 / 175;
                    int a = efetivo * alfaMax / 255;
                    if (a > 0) dst.OverAmostra(u, v, 0, 0, 0, (byte)a);
                }
            }
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Bitmap, byte[]> CacheAlfaSuave =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Bitmap, byte[]>();
        // Alfa borrado (box blur separavel, 3 passadas, raio 4) com ZERO fora
        // do bitmap: figura encostada na borda do PNG tambem ganha rampa.
        // Cacheado por imagem, como o desfoque de lente.
        static byte[] AlfaSuave(Bitmap src)
        {
            lock (TravaDesfoque)
            {
                byte[] pronto;
                if (CacheAlfaSuave.TryGetValue(src, out pronto)) return pronto;
                int W = src.W, H = src.H, raio = 4, janela = 2 * raio + 1;
                var atual = new int[W * H];
                for (int i = 0; i < W * H; i++) atual[i] = src.Px[i * 4 + 3];
                for (int passada = 0; passada < 3; passada++)
                {
                    var tmp = new int[W * H];
                    for (int y = 0; y < H; y++)
                    {
                        int soma = 0;
                        for (int x = -raio; x <= raio; x++) if (x >= 0 && x < W) soma += atual[y * W + x];
                        for (int x = 0; x < W; x++)
                        {
                            tmp[y * W + x] = (soma + janela / 2) / janela;
                            int sai = x - raio, entra = x + raio + 1;
                            if (sai >= 0) soma -= atual[y * W + sai];
                            if (entra < W) soma += atual[y * W + entra];
                        }
                    }
                    var tmp2 = new int[W * H];
                    for (int x = 0; x < W; x++)
                    {
                        int soma = 0;
                        for (int y = -raio; y <= raio; y++) if (y >= 0 && y < H) soma += tmp[y * W + x];
                        for (int y = 0; y < H; y++)
                        {
                            tmp2[y * W + x] = (soma + janela / 2) / janela;
                            int sai = y - raio, entra = y + raio + 1;
                            if (sai >= 0) soma -= tmp[sai * W + x];
                            if (entra < H) soma += tmp[entra * W + x];
                        }
                    }
                    atual = tmp2;
                }
                pronto = new byte[W * H];
                for (int i = 0; i < W * H; i++) pronto[i] = (byte)Math.Min(255, atual[i]);
                CacheAlfaSuave.Add(src, pronto);
                return pronto;
            }
        }
        // Sub-pecas do ator: herdam a transformacao do pai (posicao do pivo,
        // escala, rotacao, espelho, opacidade, desfoque, tint da cena) e
        // somam o deslocamento/marcos proprios. Desenham logo depois do pai,
        // na ordem declarada, sem sombra propria (veu assado apagado).
        static void DesenhaSubPecas(Episodio ep, Cena cena, Bitmap dst, Trilha tr, int f, bool twos,
            int wx, int wy, double escZX, double escZY, int rot, bool esp, int opacidade,
            int amostragem, int outW, int outH, bool aditivo = false)
        {
            double th = rot * Math.PI / 18000.0;
            double cos = Math.Cos(th), sin = Math.Sin(th);
            foreach (var sub in tr.SubPecas)
            {
                string poseNome = Avaliador.PoseEm(sub.Chaves, f);
                PoseInfo info;
                if (poseNome == null || !ep.Poses.TryGetValue(poseNome, out info) || info.Img == null) continue;
                int dx, dy, sescX, sescY, srot, sop; bool sesp;
                try { Avaliador.SubTransformEm(sub, f, twos, out dx, out dy, out sescX, out sescY, out srot, out sesp, out sop); }
                catch { continue; }
                int opFinal = opacidade * sop / 100;
                if (opFinal <= 0) continue;
                // deslocamento no espaco do pai: escala do pai, espelho do
                // pai e rotacao do pai, nessa ordem (como a pintura do pai)
                double ox = dx * escZX / 100.0, oy = dy * escZY / 100.0;
                if (esp) ox = -ox;
                int sx = wx + (int)Math.Round(ox * cos - oy * sin);
                int sy = wy + (int)Math.Round(ox * sin + oy * cos);
                double escSubX = escZX * sescX / 10000.0, escSubY = escZY * sescY / 10000.0;
                if (info.FatorPoseBasePermil != 1000)
                {
                    escSubX *= info.FatorPoseBasePermil / 1000.0;
                    escSubY *= info.FatorPoseBasePermil / 1000.0;
                }
                int rotFinal = rot + (esp ? -srot : srot);
                DesenhaPersonagem(ep, dst, info, sx, sy, escSubX, escSubY, rotFinal, esp ^ sesp,
                    amostragem, outW, outH, opFinal, false, aditivo ? null : cena, tr.Desfoque, aditivo);
            }
        }
        // Halo aditivo da candeia: luz radial somada a cena, tremor por seed
        // (seno lento + jitter deterministico de 2 em 2 quadros). Centro no
        // pivo da trilha (o prop da candeia), raio em px do mestre.
        static void DesenhaHalo(Episodio ep, Cena cena, Bitmap dst, Trilha tr, int f, bool twos,
            int camX, int camY, int zoom, int kInteiro, int outW, int outH)
        {
            int x, y, escX, escY, rot, opacidade, altura; bool esp;
            try { Avaliador.TransformEfetivo(ep, cena, tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out opacidade, out altura); }
            catch { return; }
            if (opacidade <= 0) return;
            if (tr.HaloDesdeQuadro > 0 && f < tr.HaloDesdeQuadro) return; // chama apagada nao tem halo
            if (tr.HaloAlvoDono != null)
            {
                int sx, sy;
                if (Avaliador.SocketMundo(ep, cena, tr.HaloAlvoDono, tr.HaloAlvoPose, tr.HaloAlvoSocket, f, twos, out sx, out sy))
                { x = sx; y = sy; }
            }
            int wx = kInteiro > 0 ? (int)Math.Round((x - camX) * 120.0 / kInteiro) : (int)Math.Round((x - camX) * (double)zoom / 1000.0);
            int wy = kInteiro > 0 ? (int)Math.Round((y - camY) * 120.0 / kInteiro) : (int)Math.Round((y - camY) * (double)zoom / 1000.0);
            double raioMestre = tr.HaloRaio * (kInteiro > 0 ? 120.0 / kInteiro : zoom / 1000.0);
            int tremor = 900 + Texto.SenoPermil(f, Math.Max(8, ep.Fps * 7 / 10)) * 60 / 1000
                + (int)(Macros.Fnv1a(tr.HaloSeed + "|halo|" + (f / 2)) % 41) - 20;
            int alfaPico = tr.HaloAlfa * tremor / 1000 * opacidade / 100;
            if (tr.HaloDesdeQuadro > 0) // acendimento: halo cresce em 4 quadros
                alfaPico = alfaPico * Math.Min(1000, (f - tr.HaloDesdeQuadro + 1) * 250) / 1000;
            if (alfaPico <= 0 || raioMestre < 4) return;
            int mX0 = (int)Math.Floor(wx - raioMestre), mX1 = (int)Math.Ceiling(wx + raioMestre);
            int mY0 = (int)Math.Floor(wy - raioMestre), mY1 = (int)Math.Ceiling(wy + raioMestre);
            int u0 = Math.Max(0, mX0 * outW / ep.QuadroW - 1), u1 = Math.Min(outW - 1, mX1 * outW / ep.QuadroW + 1);
            int v0 = Math.Max(0, mY0 * outH / ep.QuadroH - 1), v1 = Math.Min(outH - 1, mY1 * outH / ep.QuadroH + 1);
            for (int v = v0; v <= v1; v++)
            {
                int my = v * ep.QuadroH / outH;
                double dyN = (my - wy) / raioMestre;
                if (dyN < -1 || dyN > 1) continue;
                for (int u = u0; u <= u1; u++)
                {
                    int mx = u * ep.QuadroW / outW;
                    double dxN = (mx - wx) / raioMestre;
                    double d2 = dxN * dxN + dyN * dyN;
                    if (d2 >= 1) continue;
                    double queda = (1 - d2) * (1 - d2);
                    int di = dst.Idx(u, v);
                    dst.Px[di] = (byte)Math.Min(255, dst.Px[di] + tr.HaloR * alfaPico * queda / 255);
                    dst.Px[di + 1] = (byte)Math.Min(255, dst.Px[di + 1] + tr.HaloG * alfaPico * queda / 255);
                    dst.Px[di + 2] = (byte)Math.Min(255, dst.Px[di + 2] + tr.HaloB * alfaPico * queda / 255);
                }
            }
        }
        // Poeira no feixe de luz: particulas deterministicas por seed, drift
        // lento e continuo (sem tremor de stop-motion, sem boil), circulos
        // suaves aditivos. Funcao pura do quadro: mesma seed, mesmo filme.
        static void DesenhaParticulas(Episodio ep, Cena cena, Bitmap dst, int f, int outW, int outH)
        {
            int areaX = cena.PartW > 0 ? cena.PartX : 0, areaY = cena.PartH > 0 ? cena.PartY : 0;
            int areaW = cena.PartW > 0 ? cena.PartW : ep.QuadroW, areaH = cena.PartH > 0 ? cena.PartH : ep.QuadroH;
            for (int i = 0; i < cena.PartQtd; i++)
            {
                uint h = Macros.Fnv1a(cena.PartSeed + "|poeira|" + i);
                double x0 = areaX + h % (uint)areaW;
                double y0 = areaY + (h >> 8) % (uint)areaH;
                double vx = ((int)((h >> 16) % 21) - 10) / 50.0;      // -0,2..0,2 px/quadro
                double vy = -(((h >> 21) % 15) + 3) / 100.0;          // sobe devagar
                double balanco = 6.0 * Texto.SenoPermil(f + (int)(h % 97), 96) / 1000.0;
                double px = x0 + vx * f + balanco;
                double py = y0 + vy * f;
                px = areaX + ((px - areaX) % areaW + areaW) % areaW;
                py = areaY + ((py - areaY) % areaH + areaH) % areaH;
                double raio = 1.0 + (h >> 5) % (uint)cena.PartRaio;
                int brilho = 500 + (int)((h >> 12) % 500);
                int cintila = 750 + Texto.SenoPermil(f + (int)(h % 61), 72) * 250 / 1000;
                int alfaPico = cena.PartAlfa * brilho / 1000 * cintila / 1000;
                if (alfaPico <= 0) continue;
                int uC = (int)Math.Round(px * outW / ep.QuadroW), vC = (int)Math.Round(py * outH / ep.QuadroH);
                double raioSaida = Math.Max(1.0, raio * outW / ep.QuadroW);
                int r = (int)Math.Ceiling(raioSaida);
                for (int v = Math.Max(0, vC - r); v <= Math.Min(outH - 1, vC + r); v++)
                    for (int u = Math.Max(0, uC - r); u <= Math.Min(outW - 1, uC + r); u++)
                    {
                        double dxN = (u - uC) / raioSaida, dyN = (v - vC) / raioSaida;
                        double d2 = dxN * dxN + dyN * dyN;
                        if (d2 >= 1) continue;
                        double queda = 1 - d2;
                        int di = dst.Idx(u, v);
                        dst.Px[di] = (byte)Math.Min(255, dst.Px[di] + 255 * alfaPico * queda / 255);
                        dst.Px[di + 1] = (byte)Math.Min(255, dst.Px[di + 1] + 240 * alfaPico * queda / 255);
                        dst.Px[di + 2] = (byte)Math.Min(255, dst.Px[di + 2] + 210 * alfaPico * queda / 255);
                    }
            }
        }
        static void AplicaVinheta(Bitmap bmp, int forca)
        {
            double cx = bmp.W / 2.0, cy = bmp.H / 2.0;
            for (int v = 0; v < bmp.H; v++)
            {
                double dy = (v - cy) / cy;
                for (int u = 0; u < bmp.W; u++)
                {
                    double dx = (u - cx) / cx;
                    double d2 = (dx * dx + dy * dy) / 2.0; // canto = 1
                    if (d2 <= 0.35) continue;
                    double t = Math.Min(1.0, (d2 - 0.35) / 0.65);
                    double suaveT = t * t * (3 - 2 * t);
                    int fator = 1000 - (int)Math.Round(forca * 10 * suaveT);
                    int di = bmp.Idx(u, v);
                    bmp.Px[di] = (byte)(bmp.Px[di] * fator / 1000);
                    bmp.Px[di + 1] = (byte)(bmp.Px[di + 1] * fator / 1000);
                    bmp.Px[di + 2] = (byte)(bmp.Px[di + 2] * fator / 1000);
                }
            }
        }
        // Escala X/Y separadas: a pintura e escalada nos eixos dela e depois girada em volta
        // do pivo (respiracao/squash ancorados no pe). Com escX == escY vale a formula antiga,
        // bit a bit. Tint multiply da cena e desfoque de lente sao opt-in.
        // aditivo (trilha luminosa): soma RGB*alfa com clamp 255 em vez do
        // "over", sem tint e sem apagar alfa baixo - luz nao tem sombra
        // assada nem veu pra cortar, a borda suave e o brilho.
        static void DesenhaPersonagem(Episodio ep, Bitmap dst, PoseInfo info, int spx, int spy, double escX, double escY, int rot, bool esp, int amostragem, int outW, int outH, int opacidade = 100, bool sombra = true, Cena cena = null, int desfoque = 0, bool aditivo = false)
        {
            var src = desfoque > 0 ? Desfocado(info.Img, desfoque) : info.Img;
            int pvx = info.PivoX, pvy = info.PivoY;
            bool uniforme = escX == escY;
            int tintR = 1000, tintG = 1000, tintB = 1000;
            if (!aditivo && cena != null && cena.TintForca > 0)
            {
                tintR = 1000 - cena.TintForca * 10 + cena.TintForca * 10 * cena.TintR / 255;
                tintG = 1000 - cena.TintForca * 10 + cena.TintForca * 10 * cena.TintG / 255;
                tintB = 1000 - cena.TintForca * 10 + cena.TintForca * 10 * cena.TintB / 255;
            }
            // caixa da pintura no espaco mestre (1080x1920 do cabecalho)
            // rot em centigraus; grau inteiro usa a formula antiga bit a bit.
            double graus = rot % 100 == 0 ? rot / 100 : rot / 100.0;
            double cos = Math.Cos(graus * Math.PI / 180.0), sin = Math.Sin(graus * Math.PI / 180.0);
            int[] cx = { -pvx, src.W - 1 - pvx, -pvx, src.W - 1 - pvx };
            int[] cy = { -pvy, -pvy, src.H - 1 - pvy, src.H - 1 - pvy };
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            for (int i = 0; i < 4; i++)
            {
                double ox = cx[i], oy = cy[i];
                if (esp) ox = -ox;
                double rx, ry;
                if (uniforme)
                {
                    rx = (ox * cos - oy * sin) * escX / 100.0;
                    ry = (ox * sin + oy * cos) * escX / 100.0;
                }
                else
                {
                    double sxp = ox * escX / 100.0, syp = oy * escY / 100.0;
                    rx = sxp * cos - syp * sin;
                    ry = sxp * sin + syp * cos;
                }
                minX = Math.Min(minX, rx); maxX = Math.Max(maxX, rx);
                minY = Math.Min(minY, ry); maxY = Math.Max(maxY, ry);
            }
            // margem da caixa: no suave/area a pegada passa meio pixel da fonte alem da borda
            int margem = amostragem > 0 ? 2 + (int)Math.Ceiling(Math.Max(escX, escY) / 100.0) : 1;
            int mX0 = (int)Math.Floor(spx + minX) - margem, mX1 = (int)Math.Ceiling(spx + maxX) + margem;
            int mY0 = (int)Math.Floor(spy + minY) - margem, mY1 = (int)Math.Ceiling(spy + maxY) + margem;
            int u0 = Math.Max(0, mX0 * outW / ep.QuadroW - 1), u1 = Math.Min(outW - 1, mX1 * outW / ep.QuadroW + 1);
            int v0 = Math.Max(0, mY0 * outH / ep.QuadroH - 1), v1 = Math.Min(outH - 1, mY1 * outH / ep.QuadroH + 1);
            bool identidade = escX == 100.0 && escY == 100.0 && rot == 0 && !esp;
            double passoFonteX = 100.0 / escX * ep.QuadroW / outW;
            double passoFonteY = 100.0 / escY * ep.QuadroH / outH;
            for (int v = v0; v <= v1; v++)
            {
                int my = v * ep.QuadroH / outH;
                for (int u = u0; u <= u1; u++)
                {
                    int mx = u * ep.QuadroW / outW;
                    int dx = mx - spx, dy = my - spy;
                    double amx, amy; // ponto de amostra no espaco de centros de pixel da pintura
                    if (identidade) { amx = pvx + dx; amy = pvy + dy; }
                    else if (uniforme)
                    {
                        double ux = dx * 100.0 / escX, uy = dy * 100.0 / escX;
                        double ox = ux * cos + uy * sin;
                        double oy = -ux * sin + uy * cos;
                        if (esp) ox = -ox;
                        amx = pvx + ox; amy = pvy + oy;
                    }
                    else
                    {
                        // desfaz o giro e depois a escala de cada eixo da pintura
                        double rx = dx * cos + dy * sin;
                        double ry = -dx * sin + dy * cos;
                        double ox = rx * 100.0 / escX;
                        double oy = ry * 100.0 / escY;
                        if (esp) ox = -ox;
                        amx = pvx + ox; amy = pvy + oy;
                    }
                    if (amostragem == 0)
                    {
                        int sx = (int)Math.Floor(amx + 0.5), sy = (int)Math.Floor(amy + 0.5);
                        if (sx < 0 || sy < 0 || sx >= src.W || sy >= src.H) continue;
                        int sa0 = src.Px[(sy * src.W + sx) * 4 + 3];
                        if (!aditivo && !sombra && sa0 <= 80) continue; // sombra oval assada: alfa max ~70
                        int si = (sy * src.W + sx) * 4;
                        if (aditivo) dst.AditivaAmostra(u, v, src.Px[si], src.Px[si + 1], src.Px[si + 2], sa0 * opacidade / 100);
                        else if (opacidade >= 100 && tintR == 1000 && tintG == 1000 && tintB == 1000) dst.Over(u, v, src, sx, sy);
                        else dst.OverAmostra(u, v,
                            (byte)(src.Px[si] * tintR / 1000), (byte)(src.Px[si + 1] * tintG / 1000), (byte)(src.Px[si + 2] * tintB / 1000),
                            (byte)(sa0 * opacidade / 100));
                    }
                    else if (!aditivo && cena != null && cena.ComposicaoPremult)
                    {
                        // M1: premultiplicado de ponta a ponta (bilinear/area
                        // -> over premult, sem des-premultiplicar no meio)
                        int pr, pg, pb, pa;
                        if (amostragem == 2 && (passoFonteX > 1.05 || passoFonteY > 1.05))
                            AmostraAreaPremult(src, amx, amy, passoFonteX / 2, passoFonteY / 2, out pr, out pg, out pb, out pa);
                        else
                        {
                            int i0, fx, j0, fy;
                            Frac256(amx, out i0, out fx);
                            Frac256(amy, out j0, out fy);
                            AmostraSuavePremult(src, i0, j0, fx, fy, out pr, out pg, out pb, out pa);
                        }
                        if (!sombra && pa <= 80) continue;
                        if (opacidade < 100) { pa = pa * opacidade / 100; pr = pr * opacidade / 100; pg = pg * opacidade / 100; pb = pb * opacidade / 100; }
                        dst.OverPremultiplicado(u, v, pr * tintR / 1000, pg * tintG / 1000, pb * tintB / 1000, pa);
                    }
                    else
                    {
                        byte r, g, b, a;
                        if (amostragem == 2 && (passoFonteX > 1.05 || passoFonteY > 1.05))
                            AmostraArea(src, amx, amy, passoFonteX / 2, passoFonteY / 2, out r, out g, out b, out a);
                        else
                        {
                            int i0, fx, j0, fy;
                            Frac256(amx, out i0, out fx);
                            Frac256(amy, out j0, out fy);
                            AmostraSuave(src, i0, j0, fx, fy, out r, out g, out b, out a);
                        }
                        if (!aditivo && !sombra && a <= 80) continue;
                        if (opacidade < 100) a = (byte)(a * opacidade / 100);
                        if (aditivo) { dst.AditivaAmostra(u, v, r, g, b, a); continue; }
                        dst.OverAmostra(u, v,
                            (byte)(r * tintR / 1000), (byte)(g * tintG / 1000), (byte)(b * tintB / 1000), a);
                    }
                }
            }
        }
        public static Bitmap RenderItem(Episodio ep, ItemPlano item, int outW, int outH)
        {
            Bitmap bmp = null;
            foreach (var e in item.Entradas)
            {
                var camada = RenderCena(ep, e.Cena, e.Quadro, outW, outH);
                if (bmp == null) { bmp = camada; if (e.Peso != 1000) AplicaPeso(bmp, e.Peso); }
                else Mistura(bmp, camada, e.Peso);
            }
            if (bmp == null) bmp = new Bitmap(outW, outH);
            if (item.FadePreto > 0)
            {
                int f = item.FadePreto;
                for (int i = 0; i < bmp.Px.Length; i += 4)
                {
                    bmp.Px[i] = (byte)(bmp.Px[i] * (1000 - f) / 1000);
                    bmp.Px[i + 1] = (byte)(bmp.Px[i + 1] * (1000 - f) / 1000);
                    bmp.Px[i + 2] = (byte)(bmp.Px[i + 2] * (1000 - f) / 1000);
                }
            }
            return bmp;
        }
        static void AplicaPeso(Bitmap b, int peso)
        {
            for (int i = 0; i < b.Px.Length; i += 4) b.Px[i + 3] = (byte)(b.Px[i + 3] * peso / 1000);
        }
        static void Mistura(Bitmap dst, Bitmap src, int peso)
        {
            // src entra com peso (permil) sobre dst ja composto
            for (int y = 0; y < dst.H; y++)
                for (int x = 0; x < dst.W; x++)
                {
                    int si = src.Idx(x, y);
                    byte sa = (byte)(src.Px[si + 3] * peso / 1000);
                    if (sa == 0) continue;
                    int di = dst.Idx(x, y);
                    if (sa == 255) { dst.Px[di] = src.Px[si]; dst.Px[di + 1] = src.Px[si + 1]; dst.Px[di + 2] = src.Px[si + 2]; dst.Px[di + 3] = 255; continue; }
                    int inv = 255 - sa;
                    dst.Px[di] = (byte)((src.Px[si] * sa + dst.Px[di] * inv) / 255);
                    dst.Px[di + 1] = (byte)((src.Px[si + 1] * sa + dst.Px[di + 1] * inv) / 255);
                    dst.Px[di + 2] = (byte)((src.Px[si + 2] * sa + dst.Px[di + 2] * inv) / 255);
                    dst.Px[di + 3] = (byte)(sa + dst.Px[di + 3] * inv / 255);
                }
        }
    }

    // ============================== PROCESSO / LIMITES ==============================
    static class Limites
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr CreateJobObject(IntPtr a, string b);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetInformationJobObject(IntPtr job, int cls, IntPtr info, uint len);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool AssignProcessToJobObject(IntPtr job, IntPtr proc);
        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct IO_COUNTERS { public ulong a, b, c, d, e, f; }
        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION Basic;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_CPU_RATE_CONTROL_INFORMATION
        {
            public uint ControlFlags; public uint CpuRate;
        }
        public static string Aplicar(bool semLimiteCpu = false)
        {
            var notas = new List<string>();
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; notas.Add("prioridade=BelowNormal"); }
            catch (Exception ex) { notas.Add("prioridade FALHOU: " + ex.Message); }
            try
            {
                IntPtr job = CreateJobObject(IntPtr.Zero, null);
                if (job == IntPtr.Zero) throw new Exception("CreateJobObject falhou");
                var ext = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                ext.Basic.LimitFlags = 0x00000200 /*KILL_ON_JOB_CLOSE*/ | 0x00000800 /*JOB_MEMORY*/;
                ext.JobMemoryLimit = (UIntPtr)(2048UL * 1024 * 1024);
                int len = Marshal.SizeOf(ext);
                IntPtr p = Marshal.AllocHGlobal(len);
                Marshal.StructureToPtr(ext, p, false);
                bool okExt = SetInformationJobObject(job, 9 /*ExtendedLimitInformation*/, p, (uint)len);
                Marshal.FreeHGlobal(p);
                bool okCpu = true;
                if (!semLimiteCpu)
                {
                    var cpu = new JOBOBJECT_CPU_RATE_CONTROL_INFORMATION { ControlFlags = 0x00000001 | 0x00000004 /*ENABLE|HARD_CAP*/, CpuRate = 50 * 100 };
                    int len2 = Marshal.SizeOf(cpu);
                    IntPtr p2 = Marshal.AllocHGlobal(len2);
                    Marshal.StructureToPtr(cpu, p2, false);
                    okCpu = SetInformationJobObject(job, 15 /*CpuRateControlInformation*/, p2, (uint)len2);
                    Marshal.FreeHGlobal(p2);
                }
                bool okAssign = AssignProcessToJobObject(job, Process.GetCurrentProcess().Handle);
                notas.Add("jobObject(killOnClose+mem2048MB=" + okExt + ", cpu=" + (semLimiteCpu ? "sem-limite" : "50%=" + okCpu) + ", atribuido=" + okAssign + ")");
                // o handle do job fica aberto de proposito: fechar a janela/processo encerra o job
            }
            catch (Exception ex) { notas.Add("jobObject FALHOU: " + ex.Message); }
            return string.Join("; ", notas);
        }
    }

    static class Ferramentas
    {
        public static string Achar(string nome)
        {
            // PATH se separa pelo separador da plataforma (: no Linux/macOS, ; no Windows)
            // e o executavel pode ou nao ter extensao .exe
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in path.Split(Path.PathSeparator))
            {
                if (dir.Length == 0) continue;
                string d = dir.Trim().Trim('"');
                string cand = Path.Combine(d, nome);
                if (File.Exists(cand)) return cand;
                cand = Path.Combine(d, nome + ".exe");
                if (File.Exists(cand)) return cand;
            }
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string baseDir = Path.Combine(local, "Microsoft", "WinGet", "Packages");
                if (Directory.Exists(baseDir))
                    foreach (string d in Directory.GetDirectories(baseDir, "Gyan.FFmpeg_*"))
                        foreach (string sub in Directory.GetDirectories(d))
                        {
                            string cand = Path.Combine(sub, "bin", nome + ".exe");
                            if (File.Exists(cand)) return cand;
                        }
            }
            return null;
        }
        public static int Rodar(string exe, string args, out string saida)
        {
            var psi = new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd();
                string e = p.StandardError.ReadToEnd();
                p.WaitForExit();
                saida = o + e;
                return p.ExitCode;
            }
        }
    }

    // ============================== RENDER ==============================
    static class Render
    {
        public static string HashDoEpisodio(Episodio ep, string caminhoMd)
        {
            using (var sha = SHA256.Create())
            {
                void Add(byte[] b) { sha.TransformBlock(b, 0, b.Length, null, 0); }
                // chave do take: versao do motor + conteudo do roteiro + conteudo dos
                // PNGs referenciados + conteudo dos sidecars. Limpar um PNG no lugar
                // (mesmo nome) ou ajustar pivo/olhar no sidecar muda o hash e o
                // JA_PRONTO nao devolve take velho.
                Add(Encoding.UTF8.GetBytes("motor2d-" + MotorInfo.Versao + "\n"));
                // hash do build: mudou o compositor e esqueceu de subir a versao, o
                // ModuleVersionId muda mesmo assim e o JA_PRONTO nao entrega take velho
                Add(typeof(Compositor).Module.ModuleVersionId.ToByteArray());
                Add(File.ReadAllBytes(caminhoMd));
                var caminhos = new SortedSet<string>();
                foreach (var kv in ep.Acervo) caminhos.Add(kv.Value);
                foreach (var c in ep.Cenas) foreach (var cam in c.Camadas) caminhos.Add(cam.Caminho);
                foreach (string rel in caminhos)
                {
                    string abs = Path.Combine(ep.Diretorio, rel.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(abs)) Add(File.ReadAllBytes(abs));
                }
                foreach (var cue in ep.CuesAudio)
                {
                    string abs = Path.Combine(ep.Diretorio, cue.Arquivo.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(abs)) Add(File.ReadAllBytes(abs));
                }
                foreach (string person in ep.Elenco)
                {
                    string abs = Path.Combine(ep.Diretorio, "personagens", person, person + ".poses.json");
                    if (File.Exists(abs)) Add(File.ReadAllBytes(abs));
                }
                foreach (string obj in ep.Objetos)
                {
                    string abs = Path.Combine(ep.Diretorio, "objetos", obj, obj + ".poses.json");
                    if (File.Exists(abs)) Add(File.ReadAllBytes(abs));
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
        }
        sealed class Estado
        {
            public string estado { get; set; }
            public string versaoMotor { get; set; }
            public string hash { get; set; }
            public int quadrosTotal { get; set; }
            public int largura { get; set; }
            public int altura { get; set; }
            public int crf { get; set; }
        }
        static string EstadoPath(string saida) { return Path.Combine(saida, "estado.json"); }
        static void SalvarEstado(string saida, Estado e)
        {
            File.WriteAllText(EstadoPath(saida), JsonSerializer.Serialize(e));
        }
        static Estado LerEstado(string saida)
        {
            if (!File.Exists(EstadoPath(saida))) return null;
            try { return JsonSerializer.Deserialize<Estado>(File.ReadAllText(EstadoPath(saida))); } catch { return null; }
        }
        static int PrefixoValido(string dirQuadros, int total)
        {
            int n = 0;
            for (int i = 1; i <= total; i++)
            {
                string p = Path.Combine(dirQuadros, i.ToString("D6") + ".png");
                if (!File.Exists(p)) break;
                try { var b = Png.Load(p); if (b == null) break; }
                catch { break; }
                n = i;
            }
            return n;
        }
        // tempo ASS h:mm:ss.cc a partir de quadros (centissegundo arredondado)
        public static string TempoAss(int quadros, int fps)
        {
            long cs = (long)Math.Round(quadros * 100.0 / fps);
            long h = cs / 360000, m = cs % 360000 / 6000, seg = cs % 6000 / 100, c = cs % 100;
            return h + ":" + m.ToString("D2") + ":" + seg.ToString("D2") + "." + c.ToString("D2");
        }
        // legenda.ass do roteiro: estilo unico, texto escapado ({ } nao viram
        // override), \n do roteiro vira quebra \N. Ordem por inicio global.
        public static string GerarAss(Episodio ep, int largura, int altura)
        {
            var legs = new List<Legenda>(ep.Legendas);
            legs.Sort((a, b) => Carregador.InicioGlobal(ep, a).CompareTo(Carregador.InicioGlobal(ep, b)));
            var sb = new StringBuilder();
            sb.AppendLine("[Script Info]");
            sb.AppendLine("Title: Motor 2D");
            sb.AppendLine("ScriptType: v4.00+");
            sb.AppendLine("PlayResX: " + largura);
            sb.AppendLine("PlayResY: " + altura);
            sb.AppendLine("WrapStyle: 0");
            sb.AppendLine();
            sb.AppendLine("[V4+ Styles]");
            sb.AppendLine("Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding");
            int fonte = Math.Max(24, altura * 45 / 1000), margemV = Math.Max(30, altura * 6 / 100);
            sb.AppendLine("Style: Padrao,Arial," + fonte + ",&H00FFFFFF,&H000000FF,&H00000000,&H64000000,-1,0,0,0,100,100,0,0,1,3,1,2,60,60," + margemV + ",1");
            sb.AppendLine();
            sb.AppendLine("[Events]");
            sb.AppendLine("Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text");
            foreach (var leg in legs)
            {
                string texto = leg.Texto.Replace("\\n", "\u0001").Replace("{", "\\{").Replace("}", "\\}").Replace("\u0001", "\\N");
                sb.AppendLine("Dialogue: 0," + TempoAss(Carregador.InicioGlobal(ep, leg), ep.Fps) + "," + TempoAss(Carregador.FimGlobal(ep, leg), ep.Fps) + ",Padrao,,0,0,0,," + texto);
            }
            return sb.ToString();
        }
        // retorno: 0 ok, 2 conferencia, 3 interrompido sem --retomar, 4 encode
        public static int Executar(string caminhoMd, string saida, int largura, int altura, bool retomar, int atrasoMs, int crf, bool semLimiteCpu = false, int paralelismo = 0)
        {
            var ep = Carregador.Carregar(caminhoMd);
            foreach (string a in ep.Avisos) Console.WriteLine(a);
            if (ep.Erros.Count > 0)
            {
                foreach (string e in ep.Erros) Console.WriteLine("ERRO: " + e);
                return 2;
            }
            string limites = Limites.Aplicar(semLimiteCpu);
            Console.WriteLine("LIMITES: " + limites);
            var plano = Plano.MontarComTransicoes(ep);
            string hash = HashDoEpisodio(ep, caminhoMd);
            Directory.CreateDirectory(saida);
            string dirQuadros = Path.Combine(saida, "quadros");
            Directory.CreateDirectory(dirQuadros);
            var anterior = LerEstado(saida);
            int comecarDe = 0;
            if (anterior != null && anterior.estado == "aguardando_revisao" && anterior.versaoMotor == MotorInfo.Versao && anterior.hash == hash && anterior.largura == largura && anterior.altura == altura && anterior.crf == crf && File.Exists(Path.Combine(saida, "cena.mp4"))
                && (ep.Legendas.Count == 0 || File.Exists(Path.Combine(saida, "legenda.ass"))))
            {
                Console.WriteLine("JA_PRONTO: take completo com o mesmo hash (motor " + MotorInfo.Versao + ")");
                return 0;
            }
            if (anterior != null && anterior.estado == "renderizando")
            {
                int validos = PrefixoValido(dirQuadros, plano.Count);
                if (!retomar)
                {
                    Console.WriteLine("RECUSADO: render anterior interrompido. PNG integros contiguos: " + validos + " de " + plano.Count + ". O MP4 parcial nao e take. Rode com --retomar para continuar do ultimo PNG valido.");
                    return 3;
                }
                Console.WriteLine("RETOMANDO: " + validos + " PNG validos aproveitados" + (anterior.hash != hash ? " (hash mudou: recomecando do zero)" : ""));
                if (anterior.hash == hash && anterior.largura == largura && anterior.altura == altura) comecarDe = validos;
                foreach (string parcial in Directory.GetFiles(dirQuadros, "*.partial")) File.Delete(parcial);
                string mp4p = Path.Combine(saida, "cena.mp4.partial");
                if (File.Exists(mp4p)) File.Delete(mp4p);
            }
            var estado = new Estado { estado = "renderizando", versaoMotor = MotorInfo.Versao, hash = hash, quadrosTotal = plano.Count, largura = largura, altura = altura, crf = crf };
            SalvarEstado(saida, estado);
            // Render paralelo (A10): cada quadro e funcao pura do numero, entao
            // computa em paralelo em lotes e GRAVA em ordem. O lote preserva a
            // semantica de retomada (prefixo contiguo de PNG validos) e limita
            // a memoria; a saida e bit a bit a do render serial.
            int grau = paralelismo > 0 ? paralelismo : Math.Max(1, Environment.ProcessorCount - 2);
            Console.WriteLine("RENDER_MODO: " + (grau <= 1 ? "serial" : "paralelo grau=" + grau) + (semLimiteCpu ? " sem-limite-cpu" : ""));
            int lote = Math.Max(1, grau * 2);
            for (int inicio = comecarDe; inicio < plano.Count; inicio += lote)
            {
                int fim = Math.Min(plano.Count, inicio + lote);
                var bytesLote = new byte[fim - inicio][];
                if (grau <= 1)
                {
                    for (int i = inicio; i < fim; i++)
                    {
                        bytesLote[i - inicio] = Png.Encode(Compositor.RenderItem(ep, plano[i], largura, altura));
                        if (atrasoMs > 0) Thread.Sleep(atrasoMs);
                    }
                }
                else
                {
                    Parallel.For(inicio, fim, new ParallelOptions { MaxDegreeOfParallelism = grau }, i =>
                    {
                        bytesLote[i - inicio] = Png.Encode(Compositor.RenderItem(ep, plano[i], largura, altura));
                        if (atrasoMs > 0) Thread.Sleep(atrasoMs);
                    });
                }
                for (int i = inicio; i < fim; i++)
                {
                    byte[] bytes = bytesLote[i - inicio];
                    string parcial = Path.Combine(dirQuadros, (i + 1).ToString("D6") + ".png.partial");
                    string final = Path.Combine(dirQuadros, (i + 1).ToString("D6") + ".png");
                    File.WriteAllBytes(parcial, bytes);
                    // confere IHDR e IEND antes de renomear
                    var tipos = Png.ChunkTypes(bytes);
                    if (tipos.Count < 2 || tipos[0] != "IHDR" || tipos[tipos.Count - 1] != "IEND") throw new Exception("PNG gerado sem IHDR/IEND no quadro " + (i + 1));
                    if (File.Exists(final)) File.Delete(final);
                    File.Move(parcial, final);
                }
            }
            string ffmpeg = Ferramentas.Achar("ffmpeg");
            string ffprobe = Ferramentas.Achar("ffprobe");
            if (ffmpeg == null || ffprobe == null) { Console.WriteLine("ERRO: ffmpeg/ffprobe nao encontrados"); return 4; }
            string mp4Parcial = Path.Combine(saida, "cena.mp4.partial");
            if (File.Exists(mp4Parcial)) File.Delete(mp4Parcial);
            // CRF 0 = take sem perda de verdade: H.264 RGB (libx264rgb), sem conversao pra YUV e sem
            // subamostragem de croma. Em yuv420p nem o CRF 0 devolve o pixel original (medido: 0/48),
            // e o criterio 9 da prova exige o quadro decodificado igual ao PNG.
            // Audio/legenda opt-in: sem declarar nada, o comando e o de sempre
            // (MP4 mudo, sem legenda). Declarado: mix ffmpeg no tempo do
            // roteiro (adelay+volume+amix, AAC) e legenda.ass ao lado do MP4
            // + stream mov_text embutido (selecionavel; nao queima pixel).
            bool temAudio = ep.CuesAudio.Count > 0, temLegenda = ep.Legendas.Count > 0;
            string assPath = Path.Combine(saida, "legenda.ass");
            if (temLegenda) File.WriteAllText(assPath, GerarAss(ep, largura, altura), new UTF8Encoding(false));
            string entradas = "-framerate " + ep.Fps + " -start_number 1 -i \"" + Path.Combine(dirQuadros, "%06d.png") + "\"";
            foreach (var cue in ep.CuesAudio)
                entradas += " -i \"" + Path.Combine(ep.Diretorio, cue.Arquivo.Replace('/', Path.DirectorySeparatorChar)) + "\"";
            if (temLegenda) entradas += " -i \"" + assPath + "\"";
            string filtro = "", mapas = "";
            if (temAudio)
            {
                var fb = new StringBuilder();
                if (crf != 0) fb.Append("[0:v]scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=yuv420p[vout];");
                for (int i = 0; i < ep.CuesAudio.Count; i++)
                {
                    var cue = ep.CuesAudio[i];
                    int atrasoCueMs = (int)Math.Round(Carregador.InicioGlobal(ep, cue) * 1000.0 / ep.Fps);
                    fb.Append("[").Append(i + 1).Append(":a]adelay=").Append(atrasoCueMs).Append("|").Append(atrasoCueMs)
                      .Append(",volume=").Append(cue.Volume / 100).Append(".").Append((cue.Volume % 100).ToString("D2"))
                      .Append("[a").Append(i).Append("];");
                }
                for (int i = 0; i < ep.CuesAudio.Count; i++) fb.Append("[a").Append(i).Append("]");
                long durMs = (long)Math.Round(plano.Count * 1000.0 / ep.Fps);
                fb.Append("amix=inputs=").Append(ep.CuesAudio.Count).Append(":duration=longest:normalize=0,apad,atrim=0:")
                  .Append(durMs / 1000).Append(".").Append((durMs % 1000).ToString("D3")).Append(",asetpts=PTS-STARTPTS[aout]");
                filtro = " -filter_complex \"" + fb + "\"";
                mapas = (crf != 0 ? " -map \"[vout]\"" : " -map 0:v") + " -map \"[aout]\" -c:a aac -b:a 192k";
            }
            if (temLegenda)
            {
                if (!temAudio) mapas = " -map 0:v -an";
                mapas += " -map " + (1 + ep.CuesAudio.Count) + ":s -c:s mov_text -metadata:s:s:0 language=por";
            }
            string args;
            if (crf == 0)
                args = "-hide_banner -loglevel error " + entradas + " -frames:v " + plano.Count + filtro + mapas +
                    " -c:v libx264rgb -preset veryfast -crf 0" + (temAudio || temLegenda ? "" : " -an") + " -threads 4 -g 48 -movflags +faststart -f mp4 \"" + mp4Parcial + "\"";
            else
                args = "-hide_banner -loglevel error " + entradas + " -frames:v " + plano.Count + filtro + mapas +
                    (temAudio ? "" : " -vf scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=yuv420p") +
                    " -c:v libx264 -preset veryfast -crf " + crf + " -pix_fmt yuv420p -profile:v high -level 4.1" + (temAudio || temLegenda ? "" : " -an") + " -threads 4 -g 48 -movflags +faststart" +
                    " -color_primaries bt709 -color_trc bt709 -colorspace bt709 -color_range tv -f mp4 \"" + mp4Parcial + "\"";
            string saidaFf;
            int cod = Ferramentas.Rodar(ffmpeg, args, out saidaFf);
            if (cod != 0) { Console.WriteLine("ERRO ffmpeg: " + saidaFf); return 4; }
            // ffprobe: dimensoes, fps, quadros e streams declarados (sem
            // declarar: 0 audio, 0 legenda, como sempre)
            string argsP = "-v error -count_frames -show_entries stream=codec_type,width,height,r_frame_rate,nb_read_frames -of json \"" + mp4Parcial + "\"";
            string saidaP;
            cod = Ferramentas.Rodar(ffprobe, argsP, out saidaP);
            if (cod != 0) { Console.WriteLine("ERRO ffprobe: " + saidaP); return 4; }
            try
            {
                using (var doc = JsonDocument.Parse(saidaP))
                {
                    int videos = 0, audios = 0, legendas = 0;
                    foreach (var st in doc.RootElement.GetProperty("streams").EnumerateArray())
                    {
                        string tipo = st.GetProperty("codec_type").GetString();
                        if (tipo == "audio") audios++;
                        if (tipo == "subtitle") legendas++;
                        if (tipo == "video")
                        {
                            videos++;
                            int w = st.GetProperty("width").GetInt32(), h = st.GetProperty("height").GetInt32();
                            string fps = st.GetProperty("r_frame_rate").GetString();
                            int nq = int.Parse(st.GetProperty("nb_read_frames").GetString());
                            if (w != largura || h != altura) { Console.WriteLine("ERRO ffprobe: dimensoes " + w + "x" + h); return 4; }
                            if (fps != ep.Fps + "/1") { Console.WriteLine("ERRO ffprobe: fps " + fps); return 4; }
                            if (nq != plano.Count) { Console.WriteLine("ERRO ffprobe: quadros " + nq + " != " + plano.Count); return 4; }
                        }
                    }
                    int audiosEsp = ep.CuesAudio.Count > 0 ? 1 : 0, legendasEsp = ep.Legendas.Count > 0 ? 1 : 0;
                    if (videos != 1 || audios != audiosEsp || legendas != legendasEsp) { Console.WriteLine("ERRO ffprobe: videos=" + videos + " audios=" + audios + "/" + audiosEsp + " legendas=" + legendas + "/" + legendasEsp); return 4; }
                }
            }
            catch (Exception ex) { Console.WriteLine("ERRO ffprobe (leitura): " + ex.Message + " | " + saidaP); return 4; }
            string mp4Final = Path.Combine(saida, "cena.mp4");
            if (File.Exists(mp4Final)) File.Delete(mp4Final);
            File.Move(mp4Parcial, mp4Final);
            estado.estado = "aguardando_revisao";
            SalvarEstado(saida, estado);
            Console.WriteLine("RENDER_OK quadros=" + plano.Count + " mp4=" + mp4Final
                + (ep.CuesAudio.Count > 0 ? " audio=" + ep.CuesAudio.Count + "cue(s)" : "")
                + (ep.Legendas.Count > 0 ? " legenda=" + Path.Combine(saida, "legenda.ass") : ""));
            return 0;
        }
    }

    // ============================== MACROS (Etapa 2) ==============================
    // caminhar/respirar expandem pra marcos primitivos antes do conferir.
    // Composicao: a macro e delta sobre os keyframes base da trilha, nunca
    // sobrescreve. Posicao e rotacao somam o delta da macro ao valor base do
    // quadro; escala-y multiplica pelo fator da respiracao. Assim Jesus pode
    // caminhar em perspectiva (escala encolhendo por keyframes) enquanto anda,
    // e respirar sobre uma inclinacao de reacao somando os dois.
    // A expansao le a trilha base quadro a quadro e gera marcos compostos;
    // o comando expandir imprime o resultado final pra auditoria.
    static class Macros
    {
        public static void Expandir(Episodio ep)
        {
            foreach (var cena in ep.Cenas)
                foreach (var tr in cena.Trilhas)
                    if (tr.Macros.Count > 0) ExpandirTrilha(ep, cena, tr);
        }
        static bool CanalNascido(Trilha tr, int ateQuadro, Func<ChaveTrilha, bool> tem)
        {
            foreach (var ch in tr.Chaves) if (ch.Quadro <= ateQuadro && tem(ch)) return true;
            return false;
        }
        static void ExpandirTrilha(Episodio ep, Cena cena, Trilha tr)
        {
            bool twos = cena.Exposicao == "twos";
            int cadencia = twos ? 2 : 1;
            var macros = new List<MacroTrilha>(tr.Macros);
            macros.Sort((a, b) => a.Inicio.CompareTo(b.Inicio));
            for (int i = 0; i + 1 < macros.Count; i++)
                if (macros[i + 1].Inicio < macros[i].Fim)
                    ep.Erros.Add(Texto.L(macros[i + 1].Linha > 0 ? macros[i + 1].Linha : tr.Linha) + "cena " + cena.Numero + ": macros sobrepostas na trilha de " + tr.Personagem);
            // trocas coladas brigam pelo assentamento (janela de 0,5s): erro claro
            int janelaTroca = Math.Max(2, ep.Fps / 2);
            var trocas = macros.FindAll(m => m.Tipo == "troca");
            for (int i = 1; i < trocas.Count; i++)
                if (trocas[i].Inicio - trocas[i - 1].Inicio < janelaTroca)
                    ep.Erros.Add(Texto.L(trocas[i].Linha > 0 ? trocas[i].Linha : tr.Linha) + "cena " + cena.Numero + ": trocas de pose coladas na trilha de " + tr.Personagem + " (" + trocas[i - 1].Inicio + "q e " + trocas[i].Inicio + "q; minimo " + janelaTroca + "q entre elas)");
            foreach (var m in macros)
            {
                string ctx = Texto.L(m.Linha > 0 ? m.Linha : tr.Linha) + "cena " + cena.Numero + ": macro " + m.Tipo + " de " + tr.Personagem + " (" + m.Inicio + "q.." + m.Fim + "q)";
                if (m.Tipo == "troca") { ExpandirTroca(ep, cena, tr, m, ctx); continue; }
                if (m.Tipo == "rolar") { ExpandirRolar(ep, cena, tr, m, ctx); continue; }
                if (m.Tipo == "efeito") { ExpandirEfeito(ep, cena, tr, m, ctx); continue; }
                if (m.Fim > cena.Duracao) { ep.Erros.Add(ctx + " passa da duracao da cena"); continue; }
                if (twos && (m.Inicio % 2 != 0 || m.Fim % 2 != 0)) { ep.Erros.Add(ctx + " com trecho em quadro impar (twos)"); continue; }
                // troca de pose manual dentro do trecho briga com a macro: erro claro.
                // Nas fronteiras nao: pose no inicio igual a primeira da macro e pose
                // no fim (pra segurar/sair da caminhada) sao o uso natural.
                bool brigaPose = false;
                if (m.Tipo == "caminhar")
                    foreach (var ch in tr.Chaves)
                    {
                        if (ch.Pose == null) continue;
                        if (ch.Quadro > m.Inicio && ch.Quadro < m.Fim) brigaPose = true;
                        if (ch.Quadro == m.Inicio && m.Poses.Count > 0 && ch.Pose != m.Poses[0])
                        {
                            // pose "termina" da perna anterior terminando aqui nao e briga:
                            // e o personagem parado entre uma caminhada e outra.
                            bool terminaAnterior = false;
                            foreach (var outra in macros)
                                if (outra != m && outra.Tipo == "caminhar" && outra.Fim == m.Inicio && outra.TerminaPose == ch.Pose) terminaAnterior = true;
                            if (!terminaAnterior) brigaPose = true;
                        }
                    }
                if (brigaPose) { ep.Erros.Add(ctx + " sobrepoe troca de pose manual no trecho; tire a troca manual ou encurte a macro"); continue; }
                foreach (string pose in m.Poses)
                    if (!ep.Acervo.ContainsKey(pose)) ep.Erros.Add(ctx + " usa pose ausente no acervo: " + pose);
                if (m.TerminaPose != null && !ep.Acervo.ContainsKey(m.TerminaPose))
                    ep.Erros.Add(ctx + " termina em pose ausente no acervo: " + m.TerminaPose);
                // canais base: respirar nao inventa personagem (pose/posicao vem da trilha);
                // caminhar traz pose e posicao. Escala/rotacao/espelho ausentes no quadro 0
                // ganham semente declarada (100/0/nao) so quando a macro comeca no quadro 0.
                bool temPose = CanalNascido(tr, m.Inicio, k => k.Pose != null);
                bool temPos = CanalNascido(tr, m.Inicio, k => k.TemPos);
                bool temEscX = CanalNascido(tr, m.Inicio, k => k.TemEscalaX);
                bool temEscY = CanalNascido(tr, m.Inicio, k => k.TemEscalaY);
                bool temRot = CanalNascido(tr, m.Inicio, k => k.TemRotacao);
                if (m.Tipo == "respirar" && (!temPose || !temPos))
                { ep.Erros.Add(ctx + " precisa de pose e posicao da trilha base (respirar nao inventa personagem)"); continue; }
                if (m.Inicio > 0 && (!temEscX || !temEscY || !temRot))
                { ep.Erros.Add(ctx + " sem canal base nascido (escala/rotacao precisam existir antes do trecho)"); continue; }
                if (m.Tipo == "caminhar")
                {
                    bool todasComPe = m.Poses.Count > 0;
                    foreach (string pose in m.Poses)
                    {
                        PoseInfo pi;
                        if (!ep.Poses.TryGetValue(pose, out pi) || pi.PeApoioX < 0) todasComPe = false;
                    }
                    bool algumaComPe = false;
                    foreach (string pose in m.Poses) { PoseInfo pi2; if (ep.Poses.TryGetValue(pose, out pi2) && pi2.PeApoioX >= 0) algumaComPe = true; }
                    if (algumaComPe && !todasComPe) ep.Erros.Add(ctx + " peApoio parcial na macro caminhar (todas as poses ou nenhuma)");
                    m.Plantado = todasComPe;
                }
                // trilha base pra avaliacao: marcos manuais + sementes de avaliacao
                var baseTr = new Trilha { Personagem = tr.Personagem, Ancora = tr.Ancora };
                var semente = new ChaveTrilha { Quadro = 0 };
                bool precisaSemente = false;
                if (!temPose && m.Tipo == "caminhar") { semente.Pose = m.Poses[0]; precisaSemente = true; }
                if (!temPos && m.Tipo == "caminhar") { semente.TemPos = true; semente.X = m.DeX; semente.Y = m.DeY; precisaSemente = true; }
                if (!temEscX) { semente.TemEscalaX = true; semente.EscalaX = 10000; precisaSemente = true; }
                if (!temEscY) { semente.TemEscalaY = true; semente.EscalaY = 10000; precisaSemente = true; }
                if (!temRot) { semente.TemRotacao = true; semente.Rotacao = 0; precisaSemente = true; }
                if (precisaSemente) baseTr.Chaves.Add(semente);
                if (m.Tipo == "caminhar" && m.Plantado)
                {
                    // so no modo plantado (novo, opt-in): posicao dentro do
                    // trecho e da macro (de/ate absolutos). No modo legado a
                    // composicao delta sobre a base fica como sempre foi, pra
                    // roteiro existente renderizar bit a bit igual.
                    // marco manual de posicao no meio e erro como troca de pose
                    // manual; nas fronteiras e o uso natural (abrir/segurar o
                    // destino) e nao entra na base, senao o delta contaria duas
                    // vezes (base interpolando ate o destino + delta da macro).
                    foreach (var ch in tr.Chaves)
                    {
                        if (ch.TemPos && ch.Quadro > m.Inicio && ch.Quadro < m.Fim)
                            ep.Erros.Add(ctx + " sobrepoe marco manual de posicao no trecho (" + ch.Quadro + "q); a posicao da caminhada e de/ate");
                        var copia = new ChaveTrilha
                        {
                            Quadro = ch.Quadro, Pose = ch.Pose, TemPos = ch.TemPos, X = ch.X, Y = ch.Y,
                            TemEscalaX = ch.TemEscalaX, EscalaX = ch.EscalaX, TemEscalaY = ch.TemEscalaY, EscalaY = ch.EscalaY,
                            TemRotacao = ch.TemRotacao, Rotacao = ch.Rotacao, TemEspelho = ch.TemEspelho, Espelho = ch.Espelho,
                            TemOpacidade = ch.TemOpacidade, Opacidade = ch.Opacidade, TemAltura = ch.TemAltura, Altura = ch.Altura,
                            Easing = ch.Easing
                        };
                        if (copia.Quadro >= m.Inicio && copia.Quadro <= m.Fim) copia.TemPos = false;
                        baseTr.Chaves.Add(copia);
                    }
                }
                else baseTr.Chaves.AddRange(tr.Chaves);
                baseTr.Chaves.Sort((a, b) => a.Quadro.CompareTo(b.Quadro));
                if (m.Tipo == "caminhar")
                {
                    // "de" tem de bater com a posicao base no inicio: a macro e delta
                    // sobre a base, entao de != base desloca o personagem sem avisar.
                    if (temPos)
                    {
                        int bx0, by0, bex, bey, brot0, bop0, balt0; bool besp0;
                        try
                        {
                            Avaliador.TransformEm(baseTr, m.Inicio, twos, out bx0, out by0, out bex, out bey, out brot0, out besp0, out bop0, out balt0);
                            by0 += balt0; // de e o chao, nao o corpo suspenso pelo bob
                            if (bx0 != m.DeX || by0 != m.DeY)
                                ep.Erros.Add(ctx + " comeca em " + m.DeX + " " + m.DeY + " mas a trilha base esta em " + bx0 + " " + by0 + " no quadro " + m.Inicio + "q; ajuste o de ou a base");
                        }
                        catch (Exception ex) { ep.Erros.Add(ctx + ": " + ex.Message); }
                    }
                    // marco manual depois do fim puxando de volta pro inicio = volta
                    // de re silenciosa (o personagem anda 420px e retorna deslizando).
                    // Marco dentro de outra caminhada e a proxima perna, nao re.
                    foreach (var ch in tr.Chaves)
                    {
                        if (!ch.TemPos || ch.Quadro <= m.Fim) continue;
                        bool outraPerna = false;
                        foreach (var outra in macros)
                            if (outra != m && outra.Tipo == "caminhar" && ch.Quadro >= outra.Inicio && ch.Quadro <= outra.Fim) outraPerna = true;
                        if (outraPerna) continue;
                        long dDe = Math.Abs((long)ch.X - m.DeX) + Math.Abs((long)ch.Y - m.DeY);
                        long dAte = Math.Abs((long)ch.X - m.AteX) + Math.Abs((long)ch.Y - m.AteY);
                        if (dDe < dAte)
                            ep.Erros.Add(ctx + ": marco " + ch.Quadro + "q em " + ch.X + " " + ch.Y + " puxa o personagem de volta pro inicio da caminhada (volta de re); se e retorno intencional, use outra macro caminhar");
                    }
                }
                // quadros gerados: cadencia da exposicao + fronteiras de passo
                var quadros = new SortedSet<int>();
                for (int f = m.Inicio; f <= m.Fim; f += cadencia) quadros.Add(f);
                quadros.Add(m.Fim);
                int[] fronteiras = null;
                if (m.Tipo == "caminhar")
                {
                    fronteiras = Fronteiras(m, twos);
                    if (fronteiras == null) { ep.Erros.Add(ctx + " com passos demais pro trecho (passo menor que a exposicao)"); continue; }
                    foreach (int f in fronteiras) quadros.Add(f);
                }
                // pe plantado (opt-in pelo peApoio no sidecar de TODAS as poses):
                // pendulo invertido - durante o passo o corpo gira sobre o pe de
                // apoio plantado (o pe nao desliza; a cabeca avanca pelo arco) e
                // na troca de pose o pe novo planta um passo a frente. Pintura
                // rigida com pivo nos pes nao avanca com o pe parado sem girar:
                // e o giro que faz o avanco, como no andar de verdade.
                if (m.Tipo == "caminhar" && fronteiras != null)
                {
                    if (m.Plantado)
                    {
                        int bxI, byI, bescXI, bescYI, brotI; bool bespI;
                        Avaliador.TransformEm(baseTr, m.Inicio, twos, out bxI, out byI, out bescXI, out bescYI, out brotI, out bespI);
                        PoseInfo primeira = ep.Poses[m.Poses[0]];
                        int alturaRender = Math.Max(1, (int)((long)primeira.Img.H * bescYI / 10000));
                        int viagemPasso = Math.Abs(m.AteX - m.DeX) / Math.Max(1, m.Passos);
                        double senTheta = Math.Min(0.13, viagemPasso / (2.0 * alturaRender));
                        m.ThetaMaxCg = (int)Math.Round(Math.Asin(senTheta) * 18000.0 / Math.PI);
                        int sinalDir = m.AteX >= m.DeX ? 1 : -1;
                        m.Plantas = new int[m.Passos];
                        int off0 = (int)((long)(primeira.PeApoioX - primeira.PivoX) * bescXI / 10000);
                        for (int passo = 0; passo < m.Passos; passo++)
                            m.Plantas[passo] = m.DeX + off0 + sinalDir * viagemPasso * passo
                                + (int)((long)(m.AteX - m.DeX) * passo / m.Passos) - sinalDir * viagemPasso * passo;
                        // normaliza pra o pivo terminar exatamente no ate: calcula o
                        // pivo no fim do ultimo passo e desloca todas as plantas
                        PoseInfo ultima = ep.Poses[m.Poses[(m.Passos - 1) % m.Poses.Count]];
                        double thFim = sinalDir * m.ThetaMaxCg * Math.PI / 18000.0;
                        double dxU = (ultima.PeApoioX - ultima.PivoX) * bescXI / 10000.0;
                        double dyU = (ultima.PeApoioY - ultima.PivoY) * bescYI / 10000.0;
                        int qFim = m.Plantas[m.Passos - 1] - (int)Math.Round(dxU * Math.Cos(thFim) - dyU * Math.Sin(thFim));
                        int ajuste = m.AteX - qFim;
                        for (int passo = 0; passo < m.Passos; passo++) m.Plantas[passo] += ajuste;
                    }
                }
                var geradas = new List<ChaveTrilha>();
                foreach (int f in quadros)
                {
                    int bx, by, bescX, bescY, brot, bop, balt; bool besp;
                    try { Avaliador.TransformEm(baseTr, f, twos, out bx, out by, out bescX, out bescY, out brot, out besp, out bop, out balt); }
                    catch (Exception ex) { ep.Erros.Add(ctx + ": " + ex.Message); geradas = null; break; }
                    var g = new ChaveTrilha { Quadro = f, Easing = "corte" };
                    if (f == m.Inicio && m.Inicio == 0)
                    {
                        // sementes declaradas: canal que nao existia nasce aqui, visivel no expandir
                        if (!temEscX) { g.TemEscalaX = true; g.EscalaX = 10000; }
                        if (!temEscY && m.Tipo == "caminhar") { g.TemEscalaY = true; g.EscalaY = 10000; }
                        if (!temRot && m.Tipo == "respirar") { g.TemRotacao = true; g.Rotacao = 0; }
                    }
                    if (m.Tipo == "caminhar")
                    {
                        int passo = PassoEm(m, fronteiras, f);
                        if (f == fronteiras[passo]) g.Pose = m.Poses[passo % m.Poses.Count];
                        if (f == m.Fim && m.TerminaPose != null) g.Pose = m.TerminaPose; // nao congela no meio da passada
                        int caminhoX, caminhoY, bob, inclinacao;
                        CaminhoEm(ep, m, fronteiras, f, bescY, out caminhoX, out caminhoY, out bob, out inclinacao);
                        // composicao aditiva: base do quadro + delta da macro desde o inicio.
                        // by ja vem com a altura da base subtraida; o chao da base e by+balt.
                        // O bob vira canal altura (positivo pra cima): o corpo sobe,
                        // o pe de referencia e a sombra procedural ficam no chao.
                        g.TemPos = true;
                        g.X = bx + (caminhoX - m.DeX);
                        g.Y = (by + balt) + (caminhoY - m.DeY);
                        g.TemAltura = true;
                        g.Altura = balt - bob; // bob legado e negativo (sobe)
                        g.TemRotacao = true;
                        g.Rotacao = brot + inclinacao;
                    }
                    else
                    {
                        // respiracao: escala-y final = escala-y do keyframe x fator.
                        // forma 0..1000: 0 no inicio do ciclo, 1000 no meio (peito cheio),
                        // ancorado no pivo porque a escala gira em volta dele.
                        // Fase por hash de personagem+cena: ninguem respira em coro.
                        // Entrada suave: amplitude rampa no primeiro ciclo (smoothstep).
                        int fase = (int)(Fnv1a(tr.Personagem + "|" + cena.Numero) % (uint)m.Ciclo);
                        int forma = (1000 - CosenoPermil(f - m.Inicio + fase, m.Ciclo)) / 2;
                        int entrada = Math.Min(1000, (f - m.Inicio) * 1000 / m.Ciclo);
                        int envelope = (int)((long)entrada * entrada * (3000 - 2 * entrada) / 1000000);
                        g.TemEscalaY = true;
                        g.EscalaY = bescY + (int)((long)bescY * m.AmplitudePermil * forma * envelope / 1000000000L);
                    }
                    geradas.Add(g);
                }
                if (geradas == null) continue;
                // funde geradas nos marcos manuais: canal gerado vence no mesmo quadro
                // (ele ja e base+delta); canal manual nao tocado pela macro fica.
                foreach (var g in geradas)
                {
                    ChaveTrilha alvo = null;
                    foreach (var ch in tr.Chaves) if (ch.Quadro == g.Quadro) { alvo = ch; break; }
                    if (alvo == null) { tr.Chaves.Add(g); continue; }
                    // pose ja presente na fronteira inicial (termina da perna anterior
                    // ou abertura manual) fica: a caminhada nao atropela o quadro 0 dela
                    if (g.Pose != null && !(g.Quadro == m.Inicio && alvo.Pose != null)) alvo.Pose = g.Pose;
                    if (g.TemPos) { alvo.TemPos = true; alvo.X = g.X; alvo.Y = g.Y; }
                    if (g.TemEscalaX) { alvo.TemEscalaX = true; alvo.EscalaX = g.EscalaX; }
                    if (g.TemEscalaY) { alvo.TemEscalaY = true; alvo.EscalaY = g.EscalaY; }
                    if (g.TemRotacao) { alvo.TemRotacao = true; alvo.Rotacao = g.Rotacao; }
                    if (g.TemAltura) { alvo.TemAltura = true; alvo.Altura = g.Altura; }
                }
                tr.Chaves.Sort((a, b) => a.Quadro.CompareTo(b.Quadro));
            }
            foreach (var m in macros) if (m.Tipo == "caminhar" || m.Tipo == "rolar") tr.TrechosCaminhar.Add(new[] { m.Inicio, m.Fim });
            foreach (var m in macros) tr.MacrosExpandidos.Add(m.Tipo);
            tr.Macros.Clear();
        }
        public static uint Fnv1a(string s)
        {
            uint h = 2166136261u;
            foreach (char c in s) { h ^= (byte)c; h *= 16777619u; }
            return h;
        }
        // Macro troca: antecipacao (achata), corte seco da pintura no quadro da
        // troca com overshoot (estica), assentamento em 3 passos ate o fator
        // 1000 exato. So escala-x/y ancorada no pivo: nenhuma malha deforma, a
        // pintura continua inteira. Janela definida a 24fps e escalada por fps
        // (tempos em segundos); chaves fora da cena sao descartadas.
        static readonly int[][] TrocaTabela = {
            // { deslocamento a 24fps, fator escala-y permil, fator escala-x permil }
            new[] { -4, 965, 1020 }, new[] { -2, 940, 1035 }, new[] { 0, 1060, 970 },
            new[] { 2, 985, 1008 }, new[] { 4, 1008, 996 }, new[] { 6, 1000, 1000 } };
        static void ExpandirTroca(Episodio ep, Cena cena, Trilha tr, MacroTrilha m, string ctx)
        {
            bool twos = cena.Exposicao == "twos";
            if (m.Inicio < 0 || m.Inicio >= cena.Duracao) { ep.Erros.Add(ctx + " fora da duracao da cena"); return; }
            if (twos && m.Inicio % 2 != 0) { ep.Erros.Add(ctx + " em quadro impar (twos)"); return; }
            if (!ep.Acervo.ContainsKey(m.PoseAlvo)) { ep.Erros.Add(ctx + " usa pose ausente no acervo: " + m.PoseAlvo); return; }
            if (!CanalNascido(tr, m.Inicio, k => k.TemEscalaX) || !CanalNascido(tr, m.Inicio, k => k.TemEscalaY))
            { ep.Erros.Add(ctx + " precisa de escala base nascida antes da troca"); return; }
            var baseTr = new Trilha { Personagem = tr.Personagem, Ancora = tr.Ancora };
            baseTr.Chaves.AddRange(tr.Chaves);
            baseTr.Chaves.Sort((a, b) => a.Quadro.CompareTo(b.Quadro));
            foreach (var linha in TrocaTabela)
            {
                int off = linha[0] * ep.Fps / 24;
                if (twos && off % 2 != 0) off += off < 0 ? 1 : -1;
                int f = m.Inicio + off;
                if (f < 0 || f >= cena.Duracao) continue;
                int bx, by, bescX, bescY, brot; bool besp;
                try { Avaliador.TransformEm(baseTr, f, twos, out bx, out by, out bescX, out bescY, out brot, out besp); }
                catch (Exception ex) { ep.Erros.Add(ctx + ": " + ex.Message); return; }
                var g = new ChaveTrilha { Quadro = f, Easing = "corte" };
                g.TemEscalaX = true; g.EscalaX = (int)((long)bescX * linha[2] / 1000);
                g.TemEscalaY = true; g.EscalaY = (int)((long)bescY * linha[1] / 1000);
                if (off == 0) g.Pose = m.PoseAlvo;
                ChaveTrilha alvo = null;
                foreach (var ch in tr.Chaves) if (ch.Quadro == f) { alvo = ch; break; }
                if (alvo == null) { tr.Chaves.Add(g); continue; }
                if (g.Pose != null) alvo.Pose = g.Pose;
                alvo.TemEscalaX = true; alvo.EscalaX = g.EscalaX;
                alvo.TemEscalaY = true; alvo.EscalaY = g.EscalaY;
            }
            tr.Chaves.Sort((a, b) => a.Quadro.CompareTo(b.Quadro));
        }
        // Macro rolar: prop redondo (moeda) rola pelo chao sem deslizar - a
        // rotacao acumulada e distancia/raio, sem teto de +-360 (chaves com
        // Rolando=true). de/ate = ponto de contato; o pivo (centro) anda a
        // um raio acima do contato. Avanco com entrada-saida (arranca e para).
        static void ExpandirRolar(Episodio ep, Cena cena, Trilha tr, MacroTrilha m, string ctx)
        {
            bool twos = cena.Exposicao == "twos";
            int cadencia = twos ? 2 : 1;
            if (ep.Elenco.Contains(tr.Personagem) && !ep.Objetos.Contains(tr.Personagem))
            { ep.Erros.Add(ctx + ": rolar e de objeto (prop), nao de personagem"); return; }
            if (m.Fim > cena.Duracao) { ep.Erros.Add(ctx + " passa da duracao da cena"); return; }
            if (twos && (m.Inicio % 2 != 0 || m.Fim % 2 != 0)) { ep.Erros.Add(ctx + " com trecho em quadro impar (twos)"); return; }
            if (m.PoseAlvo != null && !ep.Acervo.ContainsKey(m.PoseAlvo))
            { ep.Erros.Add(ctx + " usa pose ausente no acervo: " + m.PoseAlvo); return; }
            bool temEsc = CanalNascido(tr, m.Inicio, k => k.TemEscalaX) && CanalNascido(tr, m.Inicio, k => k.TemEscalaY);
            if (m.Inicio > 0 && !temEsc) { ep.Erros.Add(ctx + " sem escala base nascida"); return; }
            for (int f = m.Inicio; f <= m.Fim; f += cadencia)
            {
                int u = (f - m.Inicio) * 1000 / Math.Max(1, m.Fim - m.Inicio);
                long suaveU = (long)u * u * (3000 - 2 * u) / 1000000; // smoothstep permil
                int x = m.DeX + (int)((long)(m.AteX - m.DeX) * suaveU / 1000);
                int yContato = m.DeY + (int)((long)(m.AteY - m.DeY) * suaveU / 1000);
                // giro sem deslize: arco = distancia; sinal pelo sentido do avanco
                int rot = (int)Math.Round((x - m.DeX) * 18000.0 / (Math.PI * m.Raio));
                var g = new ChaveTrilha { Quadro = f, Easing = "corte", Rolando = true };
                if (f == m.Inicio && m.PoseAlvo != null) g.Pose = m.PoseAlvo;
                if (f == m.Inicio && m.Inicio == 0 && !temEsc) { g.TemEscalaX = true; g.EscalaX = 10000; g.TemEscalaY = true; g.EscalaY = 10000; }
                g.TemPos = true; g.X = x; g.Y = yContato - m.Raio;
                g.TemRotacao = true; g.Rotacao = rot;
                ChaveTrilha alvo = null;
                foreach (var ch in tr.Chaves) if (ch.Quadro == f) { alvo = ch; break; }
                if (alvo == null) { tr.Chaves.Add(g); continue; }
                if (g.Pose != null && alvo.Pose == null) alvo.Pose = g.Pose;
                alvo.TemPos = true; alvo.X = g.X; alvo.Y = g.Y;
                alvo.TemRotacao = true; alvo.Rotacao = g.Rotacao; alvo.Rolando = true;
                if (g.TemEscalaX) { alvo.TemEscalaX = true; alvo.EscalaX = g.EscalaX; alvo.TemEscalaY = true; alvo.EscalaY = g.EscalaY; }
            }
            tr.Chaves.Sort((a, b) => a.Quadro.CompareTo(b.Quadro));
        }
        // Macro efeito puff/brilho: ciclo curto (8-14 quadros) sobre um
        // sprite (trilha propria do puff/brilho de papel), disparado num
        // marco: "- 24q efeito: puff duracao 12q seed 7". Expande pra
        // marcos primitivos compondo sobre a base da trilha: escala
        // crescente, drift leve sorteado pela seed (puff sobe e espalha,
        // brilho sobe pouco) e fade de opacidade (sobe rapido, desce
        // devagar). No fim do ciclo restaura posicao/escala/opacidade da
        // base, entao o sprite some de volta (base com opacidade 0) e o
        // proximo disparo repete identico com a mesma seed.
        static void ExpandirEfeito(Episodio ep, Cena cena, Trilha tr, MacroTrilha m, string ctx)
        {
            bool twos = cena.Exposicao == "twos";
            int cadencia = twos ? 2 : 1;
            int dur = m.EfeitoDuracao;
            if (dur < 8 || dur > 14) { ep.Erros.Add(ctx + " efeito " + m.EfeitoNome + " com duracao " + dur + "q fora de 8..14 quadros"); return; }
            if (twos && (m.Inicio % 2 != 0 || dur % 2 != 0)) { ep.Erros.Add(ctx + " efeito em quadro/duracao impar (twos)"); return; }
            if (m.Inicio < 0 || m.Inicio + dur > cena.Duracao) { ep.Erros.Add(ctx + " efeito nao cabe na cena (disparo " + m.Inicio + "q + " + dur + "q > duracao " + cena.Duracao + "q)"); return; }
            bool temBase = CanalNascido(tr, m.Inicio, k => k.Pose != null)
                && CanalNascido(tr, m.Inicio, k => k.TemPos)
                && CanalNascido(tr, m.Inicio, k => k.TemEscalaX)
                && CanalNascido(tr, m.Inicio, k => k.TemEscalaY)
                && CanalNascido(tr, m.Inicio, k => k.TemRotacao);
            if (!temBase) { ep.Erros.Add(ctx + " efeito precisa de pose/posicao/escala/rotacao base nascidos antes do disparo"); return; }
            bool temOpBase = CanalNascido(tr, m.Inicio, k => k.TemOpacidade);
            if (!temOpBase)
                ep.Avisos.Add("AVISO cena " + cena.Numero + ": efeito " + m.EfeitoNome + " de " + tr.Personagem + " sem opacidade base; o sprite fica visivel antes do disparo (declare opacidade 0 no marco 0q pra ele nascer invisivel)");
            var baseTr = new Trilha { Personagem = tr.Personagem, Ancora = tr.Ancora };
            baseTr.Chaves.AddRange(tr.Chaves);
            baseTr.Chaves.Sort((a, b) => a.Quadro.CompareTo(b.Quadro));
            int seed = m.TemEfeitoSeed ? m.EfeitoSeed
                : (int)(Fnv1a(tr.Personagem + "|efeito|" + cena.Numero + "|" + m.Inicio) % 100000u);
            uint h = Fnv1a(seed + "|" + m.EfeitoNome);
            bool puff = m.EfeitoNome == "puff";
            int driftX = puff ? (int)(h % 29u) - 14 : (int)(h % 17u) - 8;
            int driftY = puff ? -(18 + (int)((h >> 8) % 19u)) : -(6 + (int)((h >> 8) % 9u));
            for (int f = m.Inicio; f <= m.Inicio + dur; f += cadencia)
            {
                int bx, by, bescX, bescY, brot, bop, balt; bool besp;
                try { Avaliador.TransformEm(baseTr, f, twos, out bx, out by, out bescX, out bescY, out brot, out besp, out bop, out balt); }
                catch (Exception ex) { ep.Erros.Add(ctx + ": " + ex.Message); return; }
                var g = new ChaveTrilha { Quadro = f, Easing = "corte" };
                g.TemPos = true; g.TemEscalaX = true; g.TemEscalaY = true; g.TemOpacidade = true;
                if (f == m.Inicio + dur)
                {
                    // restaura a base exata: o ciclo nao deixa rastro
                    g.X = bx; g.Y = by + balt; g.EscalaX = bescX; g.EscalaY = bescY; g.Opacidade = bop;
                }
                else
                {
                    int u = (f - m.Inicio) * 1000 / dur; // permil do ciclo
                    long suave = (long)u * u * (3000 - 2 * u) / 1000000; // smoothstep permil
                    int fatorEsc, op;
                    if (puff)
                    {
                        fatorEsc = 700 + (int)(900 * suave / 1000);       // 70% -> 160% da base
                        op = u < 250 ? 85 * u / 250 : 85 * (1000 - u) / 750;
                    }
                    else
                    {
                        fatorEsc = u < 400 ? 600 + 800 * u / 400          // 60% -> 140% rapido
                                           : 1400 - 250 * (u - 400) / 600; // assenta em 115%
                        op = u < 200 ? 100 * u / 200 : 100 * (1000 - u) / 800;
                    }
                    g.X = bx + (int)((long)driftX * suave / 1000);
                    g.Y = by + balt + (int)((long)driftY * suave / 1000);
                    g.EscalaX = (int)((long)bescX * fatorEsc / 1000);
                    g.EscalaY = (int)((long)bescY * fatorEsc / 1000);
                    g.Opacidade = op;
                }
                ChaveTrilha alvo = null;
                foreach (var ch in tr.Chaves) if (ch.Quadro == f) { alvo = ch; break; }
                if (alvo == null) { tr.Chaves.Add(g); continue; }
                alvo.TemPos = true; alvo.X = g.X; alvo.Y = g.Y;
                alvo.TemEscalaX = true; alvo.EscalaX = g.EscalaX;
                alvo.TemEscalaY = true; alvo.EscalaY = g.EscalaY;
                alvo.TemOpacidade = true; alvo.Opacidade = g.Opacidade;
            }
            tr.Chaves.Sort((a, b) => a.Quadro.CompareTo(b.Quadro));
        }
        static int CosenoPermil(int num, int den)
        {
            // cos(2*pi*num/den) = sin(2*pi*(num/den + 1/4))
            return Texto.SenoPermil(4 * num + den, 4 * den);
        }
        static int[] Fronteiras(MacroTrilha m, bool twos)
        {
            int dur = m.Fim - m.Inicio;
            var fr = new int[m.Passos + 1];
            for (int i = 0; i <= m.Passos; i++)
            {
                int f = m.Inicio + (int)((long)i * dur / m.Passos);
                if (twos) f -= f % 2;
                fr[i] = f;
            }
            fr[m.Passos] = m.Fim;
            for (int i = 1; i <= m.Passos; i++) if (fr[i] <= fr[i - 1]) return null;
            return fr;
        }
        static int PassoEm(MacroTrilha m, int[] fronteiras, int f)
        {
            int passo = 0;
            for (int i = 0; i < m.Passos; i++) if (f >= fronteiras[i]) passo = i;
            return passo;
        }
        // Pesos dos passos (permil): primeiro passo mais curto ao arrancar, ultimos
        // mais curtos ao parar, como pede o guia de atuacao.
        static int PesoPasso(MacroTrilha m, int passo)
        {
            if (m.Passos == 1) return 1000;
            if (passo == 0) return 700;
            if (passo == m.Passos - 1) return 600;
            if (passo == m.Passos - 2) return 800;
            return 1000;
        }
        static void CaminhoEm(Episodio ep, MacroTrilha m, int[] fronteiras, int f, int baseEscY,
            out int caminhoX, out int caminhoY, out int bob, out int inclinacao)
        {
            int passo = PassoEm(m, fronteiras, f);
            if (m.Plantado)
            {
                int f0p = fronteiras[passo], f1p = fronteiras[passo + 1];
                int sinalDir = m.AteX >= m.DeX ? 1 : -1;
                // theta varre -max..+max linear no passo (ones do desenho)
                int thetaCg = sinalDir * (int)Math.Round(m.ThetaMaxCg * (2.0 * (f - f0p) / Math.Max(1, f1p - f0p) - 1.0));
                PoseInfo infoP = ep.Poses[m.Poses[passo % m.Poses.Count]];
                // escala x da base nao vem aqui; usa a y como aproximacao da x
                // (caminhada com escala-x muito diferente da y e caso raro)
                double dxP = (infoP.PeApoioX - infoP.PivoX) * baseEscY / 10000.0;
                double dyP = (infoP.PeApoioY - infoP.PivoY) * baseEscY / 10000.0;
                double th = thetaCg * Math.PI / 18000.0;
                int planta = m.Plantas != null && passo < m.Plantas.Length ? m.Plantas[passo] : m.DeX;
                caminhoX = planta - (int)Math.Round(dxP * Math.Cos(th) - dyP * Math.Sin(th));
                caminhoY = m.DeY + (int)((long)(m.AteY - m.DeY) * (f - m.Inicio) / Math.Max(1, m.Fim - m.Inicio))
                    - (int)Math.Round(dxP * Math.Sin(th) + dyP * Math.Cos(th)) + (int)Math.Round(dyP);
                bob = 0; // o arco do pendulo ja levanta a cabeca no meio do passo
                inclinacao = thetaCg;
                return;
            }
            int f0 = fronteiras[passo], f1 = fronteiras[passo + 1];
            long pesoTotal = 0, pesoAte = 0;
            for (int i = 0; i < m.Passos; i++) { pesoTotal += PesoPasso(m, i); if (i < passo) pesoAte += PesoPasso(m, i); }
            long dxTotal = (long)m.AteX - m.DeX;
            int xInicioPasso = m.DeX + (int)(dxTotal * pesoAte / pesoTotal);
            int xFimPasso = m.DeX + (int)(dxTotal * (pesoAte + PesoPasso(m, passo)) / pesoTotal);
            // dentro do passo, o avanco acompanha o ritmo do passo (entrada-saida):
            // pe plantado nas fronteiras, corpo passa por cima no meio. Sem deslize solto.
            int fase = f1 > f0 ? (f - f0) * 1000 / (f1 - f0) : 1000; // permil
            long suave = (long)fase * fase * (3000 - 2 * fase) / 1000000; // smoothstep em permil
            caminhoX = xInicioPasso + (int)((long)(xFimPasso - xInicioPasso) * suave / 1000);
            caminhoY = m.DeY + (int)((long)(m.AteY - m.DeY) * (f - m.Inicio) / Math.Max(1, m.Fim - m.Inicio));
            // bob vertical: sobe no meio do passo, volta ao chao na troca de pose
            int alturaRenderizada = 0;
            PoseInfo info;
            if (ep.Poses.TryGetValue(m.Poses[passo % m.Poses.Count], out info) && info.Img != null)
                alturaRenderizada = (int)((long)info.Img.H * baseEscY / 10000);
            int amp = (int)((long)alturaRenderizada * m.BobPermil / 1000);
            bob = -amp * Texto.SenoMeiaOndaPermil(f - f0, Math.Max(1, f1 - f0)) / 1000;
            // inclinacao alternada no pivo, maxima no meio do passo, em centigraus
            // (em graus inteiros ela so ligava e desligava: tique a cada passo)
            int sinal = passo % 2 == 0 ? 1 : -1;
            inclinacao = sinal * (int)Math.Round(m.Inclinacao * 100.0 * Texto.SenoMeiaOndaPermil(f - f0, Math.Max(1, f1 - f0)) / 1000.0);
        }
    }

    // ============================== TRAVAS 2.13.0 ==============================
    // Regra de compatibilidade (ordem do Fernando): cena com
    // "- travas: estritas" => trava nova violada e ERRO no conferir.
    // Sem a declaracao => AVISO, e o render nao muda. Declaracao quebrada
    // (locacao/usa/alvo/suporte apontando pra nada) e erro sempre: recurso
    // opt-in mal declarado nao pode falhar em silencio.
    static class Travas
    {
        static void Acusa(Episodio ep, Cena cena, int linha, string msg)
        {
            string pre = Texto.L(linha > 0 ? linha : cena.Linha);
            if (cena.TravasEstritas) ep.Erros.Add(pre + "cena " + cena.Numero + " [travas estritas]: " + msg);
            else ep.Avisos.Add("AVISO " + pre + "cena " + cena.Numero + " [trava]: " + msg);
        }
        // Instancia os itens da locacao como trilhas de mundo, ANTES das
        // trilhas manuais (cenario atras, ator na frente; ordem: pe reordena).
        public static void ExpandirLocacoes(Episodio ep)
        {
            foreach (var cena in ep.Cenas)
            {
                if (cena.LocacaoNome == null)
                {
                    if (cena.UsaLocacao != null)
                        ep.Erros.Add(Texto.L(cena.Linha) + "cena " + cena.Numero + ": usa: sem locacao: declarada na cena");
                    continue;
                }
                Locacao loc;
                if (!ep.Locacoes.TryGetValue(cena.LocacaoNome, out loc))
                { ep.Erros.Add(Texto.L(cena.Linha) + "cena " + cena.Numero + ": locacao nao declarada: " + cena.LocacaoNome); continue; }
                var pedidos = new List<ItemLocacao>();
                if (cena.UsaLocacao == null) pedidos.AddRange(loc.Itens);
                else foreach (string nomeItem in cena.UsaLocacao)
                {
                    ItemLocacao achado = null;
                    foreach (var item in loc.Itens) if (item.Nome == nomeItem) achado = item;
                    if (achado == null) ep.Erros.Add(Texto.L(cena.Linha) + "cena " + cena.Numero + ": usa: " + nomeItem + " nao existe na locacao " + loc.Nome);
                    else pedidos.Add(achado);
                }
                var geradas = new List<Trilha>();
                foreach (var item in pedidos)
                {
                    Trilha manual = null;
                    foreach (var trManual in cena.Trilhas) if (trManual.Personagem == item.Nome) manual = trManual;
                    if (manual != null)
                    {
                        if (cena.TravasEstritas)
                            ep.Erros.Add(Texto.L(manual.Linha) + "cena " + cena.Numero + " [travas estritas]: trilha manual " + item.Nome +
                                " redeclarada sobre item da locacao " + loc.Nome + " (o item ja nasce na posicao de mundo; tire a trilha manual ou o usa:)");
                        else
                            ep.Avisos.Add("AVISO cena " + cena.Numero + ": trilha manual " + item.Nome +
                                " sobrepoe item da locacao " + loc.Nome + " (manual vence fora de travas estritas)");
                        continue;
                    }
                    var tr = new Trilha
                    {
                        Personagem = item.Nome,
                        Ancora = "pes",
                        DaLocacao = true,
                        SuporteTipo = item.SuporteTipo,
                        SuporteRef = item.SuporteRef,
                        SuporteTol = item.SuporteTol,
                        SangriaBorda = item.SangriaBorda,
                        PerfilSombra = item.PerfilSombra
                    };
                    tr.Chaves.Add(new ChaveTrilha
                    {
                        Quadro = 0, Pose = item.Pose, TemPos = true, X = item.X, Y = item.Y,
                        TemEscalaX = true, EscalaX = item.EscalaCenti, TemEscalaY = true, EscalaY = item.EscalaCenti,
                        TemRotacao = true, Rotacao = item.RotacaoCg,
                        TemEspelho = true, Espelho = item.Espelho, Easing = "corte"
                    });
                    if (item.ChamaPose != null)
                    {
                        // chama = sub-peca no socket pavio da pose base,
                        // invisivel antes do acendimento, visivel a partir
                        // dele; halo centrado no mesmo socket, so depois.
                        PoseInfo baseInfo;
                        int dx = 0, dy = 0; int[] pavio;
                        if (ep.Poses.TryGetValue(item.Pose, out baseInfo) && baseInfo.Ancoras.TryGetValue("pavio", out pavio))
                        { dx = pavio[0] - baseInfo.PivoX; dy = pavio[1] - baseInfo.PivoY; }
                        else
                            ep.Erros.Add(Texto.L(item.Linha) + "cena " + cena.Numero + ": item " + item.Nome + " com chama mas pose " + item.Pose +
                                " sem socket pavio no sidecar (declare \"sockets\": {\"pavio\": {\"x\":.. ,\"y\":..}})");
                        var sub = new SubPeca { Nome = "chama", OscilaCentigraus = 35, OscilaCiclo = 18 };
                        int acende = cena.AcendeCena.TryGetValue(item.Nome, out int acCena) ? Math.Max(0, acCena) : Math.Max(0, item.ChamaAcende);
                        sub.Chaves.Add(new ChaveTrilha
                        {
                            Quadro = 0, Pose = item.ChamaPose, TemPos = true, X = dx, Y = dy,
                            TemEscalaX = true, EscalaX = 10000, TemEscalaY = true, EscalaY = 10000,
                            TemRotacao = true, Rotacao = 0, TemOpacidade = true,
                            Opacidade = acende == 0 ? 100 : 0, Easing = "corte"
                        });
                        if (acende > 0)
                        {
                            int segura = Math.Max(0, acende - 2);
                            if (segura > 0)
                                sub.Chaves.Add(new ChaveTrilha { Quadro = segura, TemOpacidade = true, Opacidade = 0, Easing = "corte" });
                            sub.Chaves.Add(new ChaveTrilha { Quadro = acende, TemOpacidade = true, Opacidade = 100, Easing = "corte" });
                        }
                        tr.SubPecas.Add(sub);
                        if (!item.HaloNao)
                        {
                            tr.TemHalo = true;
                            tr.HaloR = item.HaloR; tr.HaloG = item.HaloG; tr.HaloB = item.HaloB;
                            tr.HaloRaio = item.HaloRaio; tr.HaloAlfa = item.HaloAlfa; tr.HaloSeed = item.HaloSeed;
                            tr.HaloAlvoDono = item.Nome; tr.HaloAlvoSocket = "pavio";
                            tr.HaloDesdeQuadro = acende;
                        }
                    }
                    geradas.Add(tr);
                }
                cena.Trilhas.InsertRange(0, geradas);
            }
        }
        // Antes da expansao das macros: marco manual de trilha com alvo tem
        // de ser deslocamento 0 0 (posicao vem do socket, nao de x,y chutado).
        // O drift gerado pela macro efeito depois disso e movimento, nao chute.
        public static void PreMacros(Episodio ep)
        {
            foreach (var cena in ep.Cenas)
                foreach (var tr in cena.Trilhas)
                {
                    if (tr.AlvoDono == null) continue;
                    if (tr.AlvoDono == tr.Personagem)
                    { ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": " + tr.Personagem + " com alvo em si mesmo (circular); alvo e socket de OUTRA trilha"); continue; }
                    foreach (var ch in tr.Chaves)
                        if (ch.TemPos && (ch.X != 0 || ch.Y != 0))
                            Acusa(ep, cena, tr.Linha, tr.Personagem + " com alvo " + RefTexto(tr.AlvoDono, tr.AlvoPose, tr.AlvoSocket) +
                                " mas marco " + ch.Quadro + "q em " + ch.X + " " + ch.Y + " (x,y chutado; com alvo o em e 0 0, a posicao e o socket)");
                }
        }
        static string RefTexto(string dono, string pose, string socket)
        {
            return pose != null ? dono + ":" + pose + "." + socket : dono + "." + socket;
        }
        static Trilha TrilhaDe(Cena cena, string nome)
        {
            foreach (var tr in cena.Trilhas) if (tr.Personagem == nome) return tr;
            return null;
        }
        // Referencia de socket valida: dono tem trilha na cena e toda pose
        // que ele usa (ou a pose fixa) declara o socket no sidecar.
        static void ValidaRefSocket(Episodio ep, Cena cena, string quem, string donoNome, string poseFixa, string socket, int linha = 0)
        {
            Trilha dono = TrilhaDe(cena, donoNome);
            if (dono == null)
            { ep.Erros.Add(Texto.L(linha > 0 ? linha : cena.Linha) + "cena " + cena.Numero + ": " + quem + " aponta pra " + RefTexto(donoNome, poseFixa, socket) + ", mas " + donoNome + " nao tem trilha na cena"); return; }
            var poses = new HashSet<string>();
            if (poseFixa != null) poses.Add(donoNome + ":" + poseFixa);
            else foreach (var ch in dono.Chaves) if (ch.Pose != null) poses.Add(ch.Pose);
            foreach (string poseNome in poses)
            {
                PoseInfo pi;
                if (!ep.Poses.TryGetValue(poseNome, out pi))
                { ep.Erros.Add(Texto.L(linha > 0 ? linha : cena.Linha) + "cena " + cena.Numero + ": " + quem + " aponta pra pose fora do acervo: " + poseNome); continue; }
                if (!pi.Ancoras.ContainsKey(socket))
                    ep.Erros.Add(Texto.L(linha > 0 ? linha : cena.Linha) + "cena " + cena.Numero + ": socket " + socket + " ausente no sidecar da pose " + poseNome +
                        " (declare \"sockets\": {\"" + socket + "\": {\"x\":.. ,\"y\":..}})");
            }
        }
        public static void ConferirCena(Episodio ep, Cena cena)
        {
            bool twos = cena.Exposicao == "twos";
            Locacao loc = null;
            if (cena.LocacaoNome != null) ep.Locacoes.TryGetValue(cena.LocacaoNome, out loc);
            // janelaNoite sem tint-cena nao aplica (nao e cena noturna)
            bool temJanela = (cena.Chao != null && cena.Chao.Janelas.Count > 0);
            foreach (var cam in cena.Camadas) if (cam.JanelasNoite.Count > 0) temJanela = true;
            if (temJanela && cena.TintCenaForca <= 0)
                ep.Avisos.Add("AVISO cena " + cena.Numero + ": janelaNoite declarada sem tint-cena; a mascara de janela so aplica em cena noturna (tint-cena) e ficou desligada");
            foreach (var tr in cena.Trilhas)
            {
                bool ehObjeto = ep.Objetos.Contains(tr.Personagem) && !ep.Elenco.Contains(tr.Personagem);
                // referencias declaradas tem de existir (erro sempre)
                if (tr.AlvoDono != null) ValidaRefSocket(ep, cena, tr.Personagem + " alvo", tr.AlvoDono, tr.AlvoPose, tr.AlvoSocket, tr.Linha);
                if (tr.TemHalo && tr.HaloAlvoDono != null) ValidaRefSocket(ep, cena, tr.Personagem + " halo", tr.HaloAlvoDono, tr.HaloAlvoPose, tr.HaloAlvoSocket, tr.Linha);
                if (tr.SuporteTipo == "ator")
                {
                    string dono, pose, socket;
                    try { CarregadorParseAlvo(tr.SuporteRef, out dono, out pose, out socket); ValidaRefSocket(ep, cena, tr.Personagem + " suporte", dono, null, socket, tr.Linha); }
                    catch (Exception ex) { ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": suporte de " + tr.Personagem + " invalido: " + ex.Message); }
                }
                if (tr.SuporteTipo == "movel")
                {
                    if (loc == null)
                        ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": " + tr.Personagem + " com suporte movel:" + tr.SuporteRef + " mas a cena nao declara locacao (o movel mora na locacao)");
                    else if (!loc.Moveis.ContainsKey(tr.SuporteRef))
                        ep.Erros.Add(Texto.L(tr.Linha) + "cena " + cena.Numero + ": " + tr.Personagem + " com suporte movel:" + tr.SuporteRef + " que nao existe na locacao " + loc.Nome);
                }
                // luminoso/efeito sem alvo: VFX solto no quadro
                bool temEfeito = tr.MacrosExpandidos.Contains("efeito");
                foreach (var m in tr.Macros) if (m.Tipo == "efeito") temEfeito = true;
                if ((tr.Luminoso || temEfeito) && tr.AlvoDono == null)
                    Acusa(ep, cena, tr.Linha, tr.Personagem + (tr.Luminoso ? " luminoso" : " com efeito") +
                        " sem alvo: declare alvo: dono.socket (brilho/puff nasce no socket, nao em x,y chutado)");
                // suporte/sangria: so objeto (ator se sustenta; luminoso e
                // luz, o alvo e o suporte dela; preso/alvo tambem sustentam)
                bool sustentado = tr.SuporteTipo != null || tr.SangriaBorda || tr.PresoNome != null || tr.AlvoDono != null;
                if (ehObjeto && !tr.Luminoso && !sustentado)
                    Acusa(ep, cena, tr.Linha, "objeto " + tr.Personagem + " sem suporte nem sangriaBorda (flutuando): declare suporte: chao|movel:<id>|ator:<nome>.<socket> ou sangriaBorda: true");
                // requerOperador: cabo/ferramenta fora da mao = cabo decepado
                bool requer = false; string poseRequer = null;
                foreach (var ch in tr.Chaves)
                {
                    PoseInfo pi;
                    if (ch.Pose != null && ep.Poses.TryGetValue(ch.Pose, out pi) && pi.RequerOperador) { requer = true; poseRequer = ch.Pose; }
                }
                if (requer && tr.SuporteTipo != "ator" && !tr.SangriaBorda && tr.PresoNome == null)
                    Acusa(ep, cena, tr.Linha, tr.Personagem + " (" + poseRequer + ") tem requerOperador no sidecar mas a trilha nao declara suporte: ator:<nome>.<socket> nem sangriaBorda: true (cabo decepado flutuando)");
                // geometria: sangria atravessa borda em todo quadro amostrado;
                // suporte movel mantem o pivo sobre o topo dentro da tolerancia
                if (tr.SangriaBorda) ConfereSangria(ep, cena, tr, twos);
                if (tr.SuporteTipo == "movel" && loc != null && loc.Moveis.ContainsKey(tr.SuporteRef))
                    ConfereSuporteMovel(ep, cena, tr, loc.Moveis[tr.SuporteRef], twos);
            }
            ConfereMinMovimento(ep, cena, twos);
        }
        // ParseAlvoRef e privado do Carregador; esta e a mesma gramatica.
        static void CarregadorParseAlvo(string v, out string dono, out string pose, out string socket)
        {
            dono = null; pose = null; socket = null;
            int ponto = v.LastIndexOf('.');
            if (ponto <= 0 || ponto == v.Length - 1) throw new Exception("referencia mal formada: " + v);
            string esquerda = v.Substring(0, ponto);
            socket = v.Substring(ponto + 1);
            int dois = esquerda.IndexOf(':');
            if (dois >= 0) { dono = esquerda.Substring(0, dois); pose = esquerda.Substring(dois + 1); }
            else dono = esquerda;
        }
        static IEnumerable<int> QuadrosAmostrados(Cena cena, bool twos)
        {
            int passo = twos ? 2 : 1;
            for (int f = 0; f < cena.Duracao; f += passo) yield return f;
            if (cena.Duracao > 0 && (cena.Duracao - 1) % passo != 0) yield return cena.Duracao - 1;
        }
        static void ConfereSangria(Episodio ep, Cena cena, Trilha tr, bool twos)
        {
            foreach (int f in QuadrosAmostrados(cena, twos))
            {
                int x, y, escX, escY, rot, op, alt; bool esp;
                try { Avaliador.TransformEfetivo(ep, cena, tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out op, out alt); }
                catch { return; }
                if (op <= 0) continue;
                string poseNome = Avaliador.PoseEm(tr, f);
                PoseInfo info;
                if (poseNome == null || !ep.Poses.TryGetValue(poseNome, out info) || info.Img == null) continue;
                // cantos da caixa opaca, com escala/espelho/rotacao, no mundo
                double th = rot * Math.PI / 18000.0, cos = Math.Cos(th), sin = Math.Sin(th);
                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                int[] cxs = { info.CaixaMinX, info.CaixaMaxX + 1 };
                int[] cys = { info.CaixaMinY, info.CaixaMaxY + 1 };
                foreach (int cx in cxs) foreach (int cy in cys)
                {
                    double ox = (cx - info.PivoX) * escX / 10000.0 * info.FatorPoseBasePermil / 1000.0;
                    double oy = (cy - info.PivoY) * escY / 10000.0 * info.FatorPoseBasePermil / 1000.0;
                    if (esp) ox = -ox;
                    double wx = x + ox * cos - oy * sin, wy = y + ox * sin + oy * cos;
                    if (wx < minX) minX = wx; if (wx > maxX) maxX = wx;
                    if (wy < minY) minY = wy; if (wy > maxY) maxY = wy;
                }
                int zoom = Avaliador.ZoomEm(cena, f);
                int camX = Avaliador.CamX(cena, f), camY = Avaliador.CamY(cena, f);
                double tx0 = (minX - camX) * zoom / 1000.0, tx1 = (maxX - camX) * zoom / 1000.0;
                double ty0 = (minY - camY) * zoom / 1000.0, ty1 = (maxY - camY) * zoom / 1000.0;
                bool atravessa = tx0 < 0 || tx1 > ep.QuadroW || ty0 < 0 || ty1 > ep.QuadroH;
                if (!atravessa)
                {
                    Acusa(ep, cena, tr.Linha, tr.Personagem + " declara sangriaBorda: true mas no quadro " + f +
                        "q a caixa esta inteira dentro do quadro (" + (int)tx0 + "," + (int)ty0 + ")-(" + (int)tx1 + "," + (int)ty1 +
                        "); sangria tem de atravessar alguma borda em todo quadro");
                    return;
                }
            }
        }
        static void ConfereSuporteMovel(Episodio ep, Cena cena, Trilha tr, int[] topo, bool twos)
        {
            int pior = 0, quadroPior = -1, piorX = 0, piorY = 0;
            foreach (int f in QuadrosAmostrados(cena, twos))
            {
                int x, y, escX, escY, rot, op, alt; bool esp;
                try { Avaliador.TransformEfetivo(ep, cena, tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out op, out alt); }
                catch { return; }
                if (op <= 0) continue;
                int d = Math.Max(Math.Abs(x - topo[0]), Math.Abs(y + alt - topo[1]));
                if (d > pior) { pior = d; quadroPior = f; piorX = x; piorY = y + alt; }
            }
            if (quadroPior >= 0 && pior > tr.SuporteTol)
                Acusa(ep, cena, tr.Linha, tr.Personagem + " com suporte movel:" + tr.SuporteRef + " mas o pivo esta em " + piorX + " " + piorY +
                    " no quadro " + quadroPior + "q, a " + pior + "px do topo declarado " + topo[0] + " " + topo[1] +
                    " (tolerancia " + tr.SuporteTol + "px mundo; objeto fora do movel)");
        }
        // minMovimentoCorte: cena > 1,2s (29q a 24fps) nao aceita ator
        // 100% rigido. Conta como atuacao: troca de pose (incl. boca/piscada),
        // sub-peca ativa, macro respirar/caminhar/efeito/troca/rolar,
        // deslocamento >= 10px, rotacao total >= 3 graus ou escala >= 5%.
        // Inclinar o bloco 1 grau sem troca NAO conta. Objeto e isento
        // (candeia parada e o certo); figurante declara minMovimento: livre.
        static void ConfereMinMovimento(Episodio ep, Cena cena, bool twos)
        {
            if (cena.Duracao * 10 <= 12 * ep.Fps) return; // <= 1,2s
            foreach (var tr in cena.Trilhas)
            {
                if (!ep.Elenco.Contains(tr.Personagem)) continue;
                if (tr.MinMovimentoLivre) continue;
                bool atua = false;
                foreach (string tipoMacro in tr.MacrosExpandidos)
                    if (tipoMacro == "respirar" || tipoMacro == "caminhar" || tipoMacro == "efeito" || tipoMacro == "troca" || tipoMacro == "rolar") atua = true;
                foreach (var m in tr.Macros)
                    if (m.Tipo == "respirar" || m.Tipo == "caminhar" || m.Tipo == "efeito" || m.Tipo == "troca" || m.Tipo == "rolar") atua = true;
                if (tr.Piscada) atua = true;
                foreach (var fa in cena.Falas) if (fa.Personagem == tr.Personagem) atua = true;
                foreach (var sub in tr.SubPecas)
                {
                    if (sub.OscilaCentigraus > 0) atua = true;
                    string poseSub = null; int chavesSub = 0;
                    foreach (var ch in sub.Chaves)
                    {
                        chavesSub++;
                        if (ch.Pose != null && poseSub != null && ch.Pose != poseSub) atua = true;
                        if (ch.Pose != null) poseSub = ch.Pose;
                        if (ch.Quadro > 0 && (ch.TemPos || ch.TemRotacao)) atua = true;
                    }
                    if (chavesSub > 1) atua = true;
                }
                int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
                int minRot = int.MaxValue, maxRot = int.MinValue, minEsc = int.MaxValue, maxEsc = int.MinValue;
                var poses = new HashSet<string>();
                bool visivel = false, espelhoMudou = false; bool? esp0 = null;
                foreach (int f in QuadrosAmostrados(cena, twos))
                {
                    int x, y, escX, escY, rot, op, alt; bool esp;
                    try { Avaliador.TransformEfetivo(ep, cena, tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out op, out alt); }
                    catch { visivel = false; break; }
                    if (op <= 0) continue;
                    visivel = true;
                    string pose = Avaliador.PoseEfetiva(ep, cena, tr, f);
                    if (pose != null) poses.Add(pose);
                    if (esp0 == null) esp0 = esp; else if (esp != esp0.Value) espelhoMudou = true;
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                    minRot = Math.Min(minRot, rot); maxRot = Math.Max(maxRot, rot);
                    minEsc = Math.Min(minEsc, escY); maxEsc = Math.Max(maxEsc, escY);
                }
                if (!visivel) continue;
                int desloc = Math.Max(maxX - minX, maxY - minY);
                int giro = maxRot - minRot;
                int escala = minEsc > 0 ? (maxEsc - minEsc) * 100 / minEsc : 0;
                if (poses.Count > 1 || espelhoMudou) atua = true;
                if (desloc >= 10 || giro >= 300 || escala >= 5) atua = true;
                if (!atua)
                    Acusa(ep, cena, tr.Linha, "minMovimento: " + tr.Personagem + " rigido por " + cena.Duracao + "q (>1,2s) - sem troca de pose, sub-peca ativa nem macro, deslocamento " +
                        desloc + "px e rotacao total " + Texto.FormatarRotacao(giro) + " graus (limiares 10px/3 graus; inclinar bloco nao e atuacao). " +
                        "De atuacao (troca/respirar/piscada/sub-peca) ou declare minMovimento: livre se e figurante");
            }
        }
    }

    // ============================== MEDIDOR DE MOVIMENTO (Etapa 2) ==============================
    // Avisos, nunca erros: CONFERENCIA_OK continua saindo e a ordem do roteiro e
    // soberana (nada de z-sort automatico). Limiares calibrados no guia de atuacao
    // e na revisao densa do episodio da Ovelha:
    // - slideshow: elenco sem troca de pose e sem movimento relevante por >3s
    // - salto/teleporte: pivo desloca >60px num passo de exposicao, ou escala
    //   muda >10% de uma vez
    // - moonwalk: deslocamento contra o olhar da pose, com zona morta de 20px
    // - escala x profundidade: mesma postura, pes em plano proximo, alturas
    //   renderizadas com razao <0,72 (o "Fernando boneco")
    // - z-index x pe: quem esta no plano da frente desenhado atras de quem esta
    //   atras, com caixas sobrepostas (a festa da cena 17)
    // - corte pelo quadro: caixa fora do quadro no inicio e no fim da cena
    //   (so com camera travada zoom 1000; entrada deslizando nao dispara)
    static class AvisosMovimento
    {
        sealed class Amostra
        {
            public int Quadro, X, Y, EscX, EscY, Rot, Opacidade, Altura; // Y = pe no chao (altura separada)
            public bool Esp;
            public string Pose;
        }
        static string Tempo(Episodio ep, int quadroGlobal)
        {
            int seg = ep.Fps > 0 ? quadroGlobal / ep.Fps : 0;
            return (seg / 60).ToString("D2") + ":" + (seg % 60).ToString("D2");
        }
        static List<Amostra> Amostrar(Episodio ep, Cena cena, Trilha tr)
        {
            bool twos = cena.Exposicao == "twos";
            int passo = twos ? 2 : 1;
            var lista = new List<Amostra>();
            try
            {
                for (int f = 0; f < cena.Duracao; f += passo)
                {
                    int x, y, escX, escY, rot, op, alt; bool esp;
                    Avaliador.TransformEfetivo(ep, cena, tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out op, out alt);
                    lista.Add(new Amostra { Quadro = f, X = x, Y = y + alt, EscX = escX, EscY = escY, Rot = rot, Esp = esp, Opacidade = op, Altura = alt, Pose = Avaliador.PoseEm(tr, f) });
                }
            }
            catch { return null; } // canal sem nascimento ja virou erro na conferencia
            return lista;
        }
        static void Caixa(Episodio ep, Amostra a, out int minX, out int minY, out int maxX, out int maxY)
        {
            minX = minY = maxX = maxY = 0;
            PoseInfo info;
            if (a.Pose == null || !ep.Poses.TryGetValue(a.Pose, out info) || info.Img == null) return;
            int esq = (int)((long)info.PivoX * a.EscX / 10000);
            int dir = (int)((long)(info.Img.W - info.PivoX) * a.EscX / 10000);
            if (a.Esp) { int t = esq; esq = dir; dir = t; }
            minX = a.X - esq; maxX = a.X + dir;
            int yCorpo = a.Y - a.Altura;
            minY = yCorpo - (int)((long)info.PivoY * a.EscY / 10000);
            maxY = yCorpo + (int)((long)(info.Img.H - info.PivoY) * a.EscY / 10000);
        }
        public static bool DentroDoPoligono(List<int[]> poli, int x, int y)
        {
            bool dentro = false;
            for (int i = 0, j = poli.Count - 1; i < poli.Count; j = i++)
            {
                int xi = poli[i][0], yi = poli[i][1], xj = poli[j][0], yj = poli[j][1];
                if ((yi > y) != (yj > y) && x < (double)(xj - xi) * (y - yi) / (yj - yi) + xi)
                    dentro = !dentro;
            }
            return dentro;
        }
        static void CaixaCabeca(PoseInfo info, Amostra a, out int minX, out int minY, out int maxX, out int maxY)
        {
            int cx0, cy0, cx1, cy1;
            if (info.CabecaX >= 0)
            { cx0 = info.CabecaX; cy0 = info.CabecaY; cx1 = info.CabecaX + info.CabecaW; cy1 = info.CabecaY + info.CabecaH; }
            else
            {
                // sem caixa declarada: topo da caixa opaca (25% da altura)
                cx0 = info.CaixaMinX; cx1 = info.CaixaMaxX + 1; cy0 = info.CaixaMinY;
                cy1 = info.CaixaMinY + Math.Max(1, (info.CaixaMaxY - info.CaixaMinY + 1) / 4);
            }
            int esq = (int)((long)(info.PivoX - cx0) * a.EscX / 10000);
            int dir = (int)((long)(cx1 - info.PivoX) * a.EscX / 10000);
            if (a.Esp) { int t = esq; esq = dir; dir = t; }
            int yCorpo = a.Y - a.Altura;
            minX = a.X - esq; maxX = a.X + dir;
            minY = yCorpo - (int)((long)(info.PivoY - cy0) * a.EscY / 10000);
            maxY = yCorpo - (int)((long)(info.PivoY - cy1) * a.EscY / 10000);
        }
        public static void Conferir(Episodio ep, Cena cena, int deslocGlobal)
        {
            if (cena.Duracao <= 0) return;
            var series = new List<Tuple<Trilha, List<Amostra>>>();
            foreach (var tr in cena.Trilhas)
            {
                var s = Amostrar(ep, cena, tr);
                if (s != null && s.Count > 0) series.Add(Tuple.Create(tr, s));
            }
            var parados = new List<string>();
            foreach (var par in series)
            {
                var tr = par.Item1; var s = par.Item2;
                bool ehObjeto = ep.Objetos.Contains(tr.Personagem) && !ep.Elenco.Contains(tr.Personagem);
                // --- salto/teleporte
                int piorSalto = 0, quadroSalto = -1, piorEscala = 0, quadroEscala = -1;
                for (int i = 1; i < s.Count; i++)
                {
                    int dx = s[i].X - s[i - 1].X, dy = s[i].Y - s[i - 1].Y;
                    int dist = (int)Math.Round(Math.Sqrt((double)dx * dx + (double)dy * dy));
                    if (dist > piorSalto) { piorSalto = dist; quadroSalto = s[i].Quadro; }
                    if (s[i - 1].EscY > 0)
                    {
                        int mud = Math.Abs(s[i].EscY - s[i - 1].EscY) * 100 / s[i - 1].EscY;
                        if (mud > piorEscala) { piorEscala = mud; quadroEscala = s[i].Quadro; }
                    }
                }
                bool saltoEmCaminhada = false;
                foreach (var tc in tr.TrechosCaminhar)
                    if (quadroSalto > tc[0] && quadroSalto <= tc[1]) saltoEmCaminhada = true;
                if (piorSalto > 60 && !saltoEmCaminhada)
                    ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + quadroSalto) + "): salto/teleporte de " + tr.Personagem + " no quadro " + quadroSalto + "q (pivo deslocou " + piorSalto + "px num passo de exposicao)");
                if (piorEscala > 10)
                    ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + quadroEscala) + "): escala de " + tr.Personagem + " muda " + piorEscala + "% de uma vez no quadro " + quadroEscala + "q");
                // --- moonwalk (zona morta de 20px: ajuste fino nao dispara) e deslize
                // (pose parada deslizando pelo quadro, sem troca de pose nem bob)
                int i0 = 0;
                while (i0 < s.Count)
                {
                    int i1 = i0;
                    while (i1 + 1 < s.Count && s[i1 + 1].Pose == s[i0].Pose) i1++;
                    PoseInfo info;
                    int dx = s[i1].X - s[i0].X, dy = s[i1].Y - s[i0].Y;
                    int durTrecho = s[i1].Quadro - s[i0].Quadro;
                    if (s[i0].Pose != null && ep.Poses.TryGetValue(s[i0].Pose, out info) && info.Olhar != null && info.Olhar != "frente")
                    {
                        if ((info.Olhar == "direita" && dx < -20) || (info.Olhar == "esquerda" && dx > 20))
                            ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + s[i0].Quadro) + "): moonwalk de " + tr.Personagem + " na pose " + s[i0].Pose + " (olhar pra " + info.Olhar + ", deslocamento de " + dx + "px entre " + s[i0].Quadro + "q e " + s[i1].Quadro + "q)");
                    }
                    int deslize = Math.Abs(dx) + Math.Abs(dy);
                    bool trechoDeMacro = false;
                    foreach (var tc in tr.TrechosCaminhar)
                        if (s[i0].Quadro < tc[1] && s[i1].Quadro > tc[0]) trechoDeMacro = true;
                    if (!trechoDeMacro && durTrecho >= 48 && deslize > 40) // sem teto: deslize de 600px tambem avisa (C9)
                        ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + s[i0].Quadro) + "): deslize de " + tr.Personagem + " na pose " + s[i0].Pose + " (" + deslize + "px em " + durTrecho + "q sem troca de pose; caminhada pede macro caminhar ou troca de pose)");
                    i0 = i1 + 1;
                }
                // --- slideshow (so elenco com postura anotada: porta/objeto parado e
                // o esperado; agregado por cena pra nao inundar o relatorio)
                bool temPostura = false;
                foreach (var a in s)
                {
                    PoseInfo pi;
                    if (a.Pose != null && ep.Poses.TryGetValue(a.Pose, out pi) && pi.Postura != null) { temPostura = true; break; }
                }
                if (!ehObjeto && temPostura)
                {
                    int inicioTrecho = 0, piorTrecho = 0;
                    for (int i = 1; i <= s.Count; i++)
                    {
                        bool mexeu = i == s.Count
                            || s[i].Pose != s[inicioTrecho].Pose
                            || Math.Abs(s[i].X - s[inicioTrecho].X) > 6
                            || Math.Abs(s[i].Y - s[inicioTrecho].Y) > 6
                            || Math.Abs(s[i].Rot - s[inicioTrecho].Rot) >= 200
                            || Math.Abs(s[i].EscY - s[inicioTrecho].EscY) > 300;
                        if (mexeu)
                        {
                            int fimTrecho = i == s.Count ? cena.Duracao : s[i].Quadro;
                            piorTrecho = Math.Max(piorTrecho, fimTrecho - s[inicioTrecho].Quadro);
                            inicioTrecho = Math.Min(i, s.Count - 1);
                        }
                    }
                    if (piorTrecho > 3 * ep.Fps) parados.Add(tr.Personagem + " (" + piorTrecho + "q)");
                }
                // --- corte pelo quadro em TODO quadro, com a camera daquele quadro
                // (pan/zoom animados incluidos): so avisa se ficar fora do mesmo lado a
                // cena inteira visivel; entrada deslizando nao dispara
                {
                    bool sempreTopo = true, sempreEsq = true, sempreDir = true, sempreBase = true;
                    int piorTopo = 0, piorEsq = 0, piorDir = 0, piorBase = 0, visiveis = 0;
                    foreach (var a in s)
                    {
                        if (a.Opacidade <= 0) continue;
                        visiveis++;
                        int zoom = Avaliador.ZoomEm(cena, a.Quadro);
                        int camX = Avaliador.CamX(cena, a.Quadro), camY = Avaliador.CamY(cena, a.Quadro);
                        int bx0, by0, bx1, by1;
                        Caixa(ep, a, out bx0, out by0, out bx1, out by1);
                        // caixa do mundo -> tela pela janela da camera (parallax 100)
                        int tx0 = (int)Math.Round((bx0 - camX) * (double)zoom / 1000.0);
                        int tx1 = (int)Math.Round((bx1 - camX) * (double)zoom / 1000.0);
                        int ty0 = (int)Math.Round((by0 - camY) * (double)zoom / 1000.0);
                        int ty1 = (int)Math.Round((by1 - camY) * (double)zoom / 1000.0);
                        if (ty0 >= -40) sempreTopo = false; else piorTopo = Math.Max(piorTopo, -ty0);
                        if (tx0 >= -60) sempreEsq = false; else piorEsq = Math.Max(piorEsq, -tx0);
                        if (tx1 <= ep.QuadroW + 60) sempreDir = false; else piorDir = Math.Max(piorDir, tx1 - ep.QuadroW);
                        if (ty1 <= ep.QuadroH + 60) sempreBase = false; else piorBase = Math.Max(piorBase, ty1 - ep.QuadroH);
                    }
                    if (visiveis > 0)
                    {
                        var lados = new List<string>();
                        if (sempreTopo) lados.Add("topo (" + piorTopo + "px fora)");
                        if (sempreEsq) lados.Add("esquerda (" + piorEsq + "px fora)");
                        if (sempreDir) lados.Add("direita (" + piorDir + "px fora)");
                        if (sempreBase) lados.Add("base (" + piorBase + "px fora)");
                        if (lados.Count > 0)
                            ep.Avisos.Add("AVISO cena " + cena.Numero + ": " + tr.Personagem + " cortado pelo quadro a cena inteira: " + string.Join(", ", lados));
                    }
                }
            }
            if (parados.Count > 0)
                ep.Avisos.Add("AVISO cena " + cena.Numero + ": slideshow (sem troca de pose nem movimento relevante por mais de 3s): " + string.Join(", ", parados));
            // --- chao e direcao (Bloco 3): walkablePoly, escala por
            // profundidade, gaze na borda, eyeline e oclusao de cabeca.
            // Avisos, nao erros: a direcao pode justificar em aceitos.txt
            // (Vigia fora do chao caminhavel e o caso classico).
            {
                var porNome = new Dictionary<string, Tuple<Trilha, List<Amostra>>>();
                foreach (var par in series) porNome[par.Item1.Personagem] = par;
                foreach (var par in series)
                {
                    var tr = par.Item1; var s = par.Item2;
                    bool ehObjeto = ep.Objetos.Contains(tr.Personagem) && !ep.Elenco.Contains(tr.Personagem);
                    if (ehObjeto) continue;
                    // noChao: false = fora do chao (mao, movel, close, busto):
                    // sem trava de walkablePoly nem de escala x profundidade.
                    // Gaze/eyeline continuam valendo.
                    if (tr.SemChao) { /* pula so o bloco do chao abaixo */ }
                    // walkablePoly + profundidade
                    if (cena.Chao != null && !tr.SemChao)
                    {
                        int foraQuadro = -1, foraX = 0, foraY = 0, foraContagem = 0;
                        int profQuadro = -1, profY = 0, profEsc = 0, profEsperada = 0;
                        foreach (var a in s)
                        {
                            if (a.Opacidade <= 0) continue;
                            PoseInfo pi;
                            if (a.Pose != null && ep.Poses.TryGetValue(a.Pose, out pi) && pi.Postura == "busto") continue;
                            if (cena.Chao.WalkablePoly.Count >= 3 && !DentroDoPoligono(cena.Chao.WalkablePoly, a.X, a.Y))
                            {
                                if (foraQuadro < 0) { foraQuadro = a.Quadro; foraX = a.X; foraY = a.Y; }
                                foraContagem++;
                            }
                            if (profQuadro < 0 && cena.Chao.HorizonteY >= 0 && cena.Chao.RefY > cena.Chao.HorizonteY)
                            {
                                if (a.Y <= cena.Chao.HorizonteY)
                                { profQuadro = a.Quadro; profY = a.Y; profEsc = a.EscY; profEsperada = 0; }
                                else
                                {
                                    int esperada = (int)((long)cena.Chao.RefEscalaCenti * (a.Y - cena.Chao.HorizonteY) / (cena.Chao.RefY - cena.Chao.HorizonteY));
                                    // tolerancia de 35%: personagem alto/baixo e direcao
                                    // intencional cabem; boneco/esmagado nao
                                    if (esperada > 0 && (a.EscY * 100 > esperada * 135 || a.EscY * 100 < esperada * 65))
                                    { profQuadro = a.Quadro; profY = a.Y; profEsc = a.EscY; profEsperada = esperada; }
                                }
                            }
                        }
                        if (foraQuadro >= 0)
                            ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + foraQuadro) + "): pe fora do chao caminhavel - " + tr.Personagem + " com o pe em " + foraX + " " + foraY + " no quadro " + foraQuadro + "q, fora do walkablePoly do cenario (" + foraContagem + " amostras fora; parede, vaso ou mesa?)");
                        if (profQuadro >= 0)
                            ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + profQuadro) + "): escala x profundidade do cenario - " + tr.Personagem + " com pe em y=" + profY + " e escala " + Texto.FormatarEscala(profEsc) + ", esperada ~" + Texto.FormatarEscala(profEsperada) + " pela referencia do cenario (horizonte " + cena.Chao.HorizonteY + ", referencia y=" + cena.Chao.RefY + " escala " + Texto.FormatarEscala(cena.Chao.RefEscalaCenti) + ")");
                    }
                    // gaze na borda: ultimos 25% olhando pra fora (short-sighting)
                    {
                        int bordaQuadro = -1; string bordaLado = null; int bordaX = 0;
                        foreach (var a in s)
                        {
                            if (a.Opacidade <= 0 || a.Pose == null) continue;
                            PoseInfo pi;
                            if (!ep.Poses.TryGetValue(a.Pose, out pi) || pi.GazeEfetivo == null || pi.GazeEfetivo == "frente") continue;
                            string gaze = pi.GazeEfetivo;
                            if (a.Esp) gaze = gaze == "esquerda" ? "direita" : "esquerda";
                            int zoom = Avaliador.ZoomEm(cena, a.Quadro);
                            int camX = Avaliador.CamX(cena, a.Quadro);
                            int tx = (int)Math.Round((a.X - camX) * (double)zoom / 1000.0);
                            if (tx < ep.QuadroW / 4 && gaze == "esquerda") { bordaQuadro = a.Quadro; bordaLado = "esquerda"; bordaX = tx; break; }
                            if (tx > ep.QuadroW * 3 / 4 && gaze == "direita") { bordaQuadro = a.Quadro; bordaLado = "direita"; bordaX = tx; break; }
                        }
                        if (bordaQuadro >= 0)
                            ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + bordaQuadro) + "): gaze pra fora na borda - " + tr.Personagem + " em x=" + bordaX + " da tela (ultimos 25% da " + bordaLado + ") olhando pra " + bordaLado + " no quadro " + bordaQuadro + "q; olhar pra dentro da cena ou mover pra margem oposta");
                    }
                    // eyeline: olha: nome contra o gaze da pose
                    if (tr.OlhaPara != null && porNome.ContainsKey(tr.OlhaPara))
                    {
                        var alvoSerie = porNome[tr.OlhaPara].Item2;
                        int eyeQuadro = -1; string eyeGaze = null; int eyeDx = 0;
                        foreach (var a in s)
                        {
                            if (a.Opacidade <= 0 || a.Pose == null) continue;
                            PoseInfo pi;
                            if (!ep.Poses.TryGetValue(a.Pose, out pi) || pi.GazeEfetivo == null || pi.GazeEfetivo == "frente") continue;
                            Amostra alvo = alvoSerie[0];
                            foreach (var aa in alvoSerie) if (aa.Quadro <= a.Quadro) alvo = aa;
                            int dx = alvo.X - a.X;
                            if (Math.Abs(dx) <= 80) continue; // zona morta: alvo colado nao define lado
                            string gaze = pi.GazeEfetivo;
                            if (a.Esp) gaze = gaze == "esquerda" ? "direita" : "esquerda";
                            if ((dx > 0 && gaze == "esquerda") || (dx < 0 && gaze == "direita"))
                            { eyeQuadro = a.Quadro; eyeGaze = gaze; eyeDx = dx; break; }
                        }
                        if (eyeQuadro >= 0)
                            ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + eyeQuadro) + "): eyeline errada - " + tr.Personagem + " declara olha: " + tr.OlhaPara + " mas o gaze da pose aponta pra " + eyeGaze + " com o alvo a " + eyeDx + "px no quadro " + eyeQuadro + "q");
                    }
                }
                // oclusao de cabeca: quem desenha depois cobre a cabeca de quem
                // esta atras (caixa da cabeca do sidecar, ou topo da caixa opaca)
                var cabecaAvisada = new HashSet<string>();
                for (int f = 0; f < cena.Duracao; f += 12)
                {
                    var agora = new List<Tuple<Trilha, Amostra>>();
                    foreach (var par in series)
                    {
                        Amostra melhor = par.Item2[0];
                        foreach (var a in par.Item2) if (a.Quadro <= f) melhor = a;
                        agora.Add(Tuple.Create(par.Item1, melhor));
                    }
                    // ordem de desenho real (ordem por pe muda quem esta na frente)
                    var ordemDesenho = new List<int>();
                    for (int i = 0; i < agora.Count; i++) ordemDesenho.Add(i);
                    if (cena.OrdemPe)
                        ordemDesenho.Sort((a, b) => agora[a].Item2.Y != agora[b].Item2.Y
                            ? agora[a].Item2.Y.CompareTo(agora[b].Item2.Y) : a.CompareTo(b));
                    for (int oi = 0; oi < ordemDesenho.Count; oi++)
                        for (int oj = oi + 1; oj < ordemDesenho.Count; oj++)
                        {
                            var tras = agora[ordemDesenho[oi]]; var frente = agora[ordemDesenho[oj]];
                            if (tras.Item2.Opacidade <= 0 || frente.Item2.Opacidade <= 0) continue;
                            if (tras.Item2.Pose == null || frente.Item2.Pose == null) continue;
                            PoseInfo pTras, pFrente;
                            if (!ep.Poses.TryGetValue(tras.Item2.Pose, out pTras) || !ep.Poses.TryGetValue(frente.Item2.Pose, out pFrente)) continue;
                            if (pTras.Img == null || pFrente.Img == null) continue;
                            int hx0, hy0, hx1, hy1;
                            CaixaCabeca(pTras, tras.Item2, out hx0, out hy0, out hx1, out hy1);
                            int fx0, fy0, fx1, fy1;
                            Caixa(ep, frente.Item2, out fx0, out fy0, out fx1, out fy1);
                            int ox = Math.Min(hx1, fx1) - Math.Max(hx0, fx0);
                            int oy = Math.Min(hy1, fy1) - Math.Max(hy0, fy0);
                            long areaCabeca = (long)Math.Max(1, hx1 - hx0) * Math.Max(1, hy1 - hy0);
                            if (ox > 0 && oy > 0 && (long)ox * oy * 100 >= areaCabeca * 30)
                            {
                                string chave = frente.Item1.Personagem + "|" + tras.Item1.Personagem;
                                if (cabecaAvisada.Add(chave))
                                    ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + f) + "): cabeca coberta - " + frente.Item1.Personagem + " (na frente) cobre " + (ox * oy * 100 / areaCabeca) + "% da cabeca de " + tras.Item1.Personagem + " no quadro " + f + "q; separar as cabecas na horizontal");
                            }
                        }
                }
            }
            // --- escala x profundidade e z-index x pe (pares, amostragem a cada 12q)
            var escalaAvisada = new HashSet<string>();
            var zAvisado = new HashSet<string>();
            for (int f = 0; f < cena.Duracao; f += 12)
            {
                var agora = new List<Tuple<Trilha, Amostra>>();
                foreach (var par in series)
                {
                    Amostra melhor = par.Item2[0];
                    foreach (var a in par.Item2) if (a.Quadro <= f) melhor = a;
                    agora.Add(Tuple.Create(par.Item1, melhor));
                }
                for (int i = 0; i < agora.Count; i++)
                    for (int j = 0; j < agora.Count; j++)
                    {
                        if (i == j) continue;
                        var ti = agora[i].Item1; var ai = agora[i].Item2;
                        var tj = agora[j].Item1; var aj = agora[j].Item2;
                        PoseInfo pi, pj;
                        if (ai.Pose == null || aj.Pose == null) continue;
                        if (!ep.Poses.TryGetValue(ai.Pose, out pi) || !ep.Poses.TryGetValue(aj.Pose, out pj)) continue;
                        if (pi.Img == null || pj.Img == null) continue;
                        // escala: mesma postura anotada, tamanho natural parecido, pes em plano proximo
                        bool iObjeto = ep.Objetos.Contains(ti.Personagem) && !ep.Elenco.Contains(ti.Personagem);
                        bool jObjeto = ep.Objetos.Contains(tj.Personagem) && !ep.Elenco.Contains(tj.Personagem);
                        if (!iObjeto && !jObjeto && pi.Postura != null && pi.Postura == pj.Postura
                            && Math.Abs(ai.Y - aj.Y) <= 160
                            && Math.Min(pi.Img.H, pj.Img.H) * 100 >= 85 * Math.Max(pi.Img.H, pj.Img.H))
                        {
                            int altI = (int)((long)pi.Img.H * ai.EscY / 10000);
                            int altJ = (int)((long)pj.Img.H * aj.EscY / 10000);
                            if (altJ > 0 && altI * 100 < 72 * altJ)
                            {
                                string chave = ti.Personagem + "|" + tj.Personagem;
                                if (escalaAvisada.Add(chave))
                                    ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + f) + "): escala x profundidade - " + ti.Personagem + " com " + altI + "px de altura renderizada contra " + tj.Personagem + " com " + altJ + "px, mesma postura (" + pi.Postura + ") e pes em plano proximo (pe " + ai.Y + " contra " + aj.Y + ")");
                            }
                        }
                        // z-index: i desenhado antes de j, mas pe de i bem mais pra frente
                        if (i < j && ai.Y > aj.Y + 150)
                        {
                            int ix0, iy0, ix1, iy1, jx0, jy0, jx1, jy1;
                            Caixa(ep, ai, out ix0, out iy0, out ix1, out iy1);
                            Caixa(ep, aj, out jx0, out jy0, out jx1, out jy1);
                            int ox = Math.Min(ix1, jx1) - Math.Max(ix0, jx0);
                            int oy = Math.Min(iy1, jy1) - Math.Max(iy0, jy0);
                            long areaMenor = Math.Min((long)(ix1 - ix0) * (iy1 - iy0), (long)(jx1 - jx0) * (jy1 - jy0));
                            if (ox > 0 && oy > 0 && areaMenor > 0 && (long)ox * oy * 50 >= areaMenor)
                            {
                                string chave = ti.Personagem + "|" + tj.Personagem;
                                if (zAvisado.Add(chave))
                                    ep.Avisos.Add("AVISO cena " + cena.Numero + " (" + Tempo(ep, deslocGlobal + f) + "): z-index x profundidade - " + ti.Personagem + " (pe em " + ai.Y + ", plano da frente) e desenhado atras de " + tj.Personagem + " (pe em " + aj.Y + ") com caixas sobrepostas; a ordem do roteiro manda, confira se e intencional");
                            }
                        }
                    }
            }
        }
    }

    // ============================== RECORTE: ANALISE COMUM (Etapa 2) ==============================
    static class Recorte
    {
        public static bool Opaco(Bitmap b, int x, int y) { return b.Px[(y * b.W + x) * 4 + 3] >= 128; }
        public static void CaixaOpaca(Bitmap b, out int minX, out int minY, out int maxX, out int maxY, out int opacos)
        {
            minX = b.W; minY = b.H; maxX = -1; maxY = -1; opacos = 0;
            for (int y = 0; y < b.H; y++)
                for (int x = 0; x < b.W; x++)
                    if (Opaco(b, x, y))
                    {
                        opacos++;
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
        }
        // transparente cercado: nao alcanca a borda do PNG (recorte comeu pedaco da figura)
        public static int Buracos(Bitmap b)
        {
            int W = b.W, H = b.H;
            var visto = new bool[W * H];
            var pilha = new Stack<int>();
            for (int x = 0; x < W; x++)
            {
                if (!Opaco(b, x, 0) && !visto[x]) { visto[x] = true; pilha.Push(x); }
                int baixo = (H - 1) * W + x;
                if (!Opaco(b, x, H - 1) && !visto[baixo]) { visto[baixo] = true; pilha.Push(baixo); }
            }
            for (int y = 0; y < H; y++)
            {
                if (!Opaco(b, 0, y) && !visto[y * W]) { visto[y * W] = true; pilha.Push(y * W); }
                int dir = y * W + W - 1;
                if (!Opaco(b, W - 1, y) && !visto[dir]) { visto[dir] = true; pilha.Push(dir); }
            }
            while (pilha.Count > 0)
            {
                int p = pilha.Pop(), x = p % W, y = p / W;
                if (x > 0 && !visto[p - 1] && !Opaco(b, x - 1, y)) { visto[p - 1] = true; pilha.Push(p - 1); }
                if (x + 1 < W && !visto[p + 1] && !Opaco(b, x + 1, y)) { visto[p + 1] = true; pilha.Push(p + 1); }
                if (y > 0 && !visto[p - W] && !Opaco(b, x, y - 1)) { visto[p - W] = true; pilha.Push(p - W); }
                if (y + 1 < H && !visto[p + W] && !Opaco(b, x, y + 1)) { visto[p + W] = true; pilha.Push(p + W); }
            }
            int buracos = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (!Opaco(b, x, y) && !visto[y * W + x]) buracos++;
            return buracos;
        }
        // maior linha reta de transicao de alfa alinhada (corte de folha): devolve
        // fracao da largura (horizontal) e da altura (vertical), em permil
        public static void LinhasRetas(Bitmap b, out int horizPermil, out int vertPermil)
        {
            int W = b.W, H = b.H;
            int melhorH = 0, melhorV = 0;
            for (int y = 0; y < H; y++)
            {
                int baixo = 0, cima = 0;
                for (int x = 0; x < W; x++)
                {
                    if (!Opaco(b, x, y)) continue;
                    if (y + 1 >= H || !Opaco(b, x, y + 1)) baixo++;
                    if (y == 0 || !Opaco(b, x, y - 1)) cima++;
                }
                melhorH = Math.Max(melhorH, Math.Max(baixo, cima));
            }
            for (int x = 0; x < W; x++)
            {
                int dir = 0, esq = 0;
                for (int y = 0; y < H; y++)
                {
                    if (!Opaco(b, x, y)) continue;
                    if (x + 1 >= W || !Opaco(b, x + 1, y)) dir++;
                    if (x == 0 || !Opaco(b, x - 1, y)) esq++;
                }
                melhorV = Math.Max(melhorV, Math.Max(dir, esq));
            }
            horizPermil = W > 0 ? melhorH * 1000 / W : 0;
            vertPermil = H > 0 ? melhorV * 1000 / H : 0;
        }
        // cor de fundo da folha: mediana dos cantos; sem folha, bege padrao das folhas
        public static void CorFundo(Episodio ep, PoseInfo info, out int r, out int g, out int b)
        {
            r = 239; g = 219; b = 181;
            if (info.Folha == null) return;
            string abs = Path.Combine(ep.Diretorio, info.Folha.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(abs)) return;
            Bitmap folha;
            if (!ep.Bitmaps.TryGetValue(abs, out folha))
            {
                try { folha = Png.Load(abs); } catch { return; }
                ep.Bitmaps[abs] = folha;
            }
            var amostras = new List<int[]>();
            int[] cantosX = { 4, folha.W - 5 };
            int[] cantosY = { 4, folha.H - 5 };
            foreach (int cy in cantosY)
                foreach (int cx in cantosX)
                {
                    if (cx < 0 || cy < 0 || cx >= folha.W || cy >= folha.H) continue;
                    int i = folha.Idx(cx, cy);
                    amostras.Add(new[] { (int)folha.Px[i], (int)folha.Px[i + 1], (int)folha.Px[i + 2] });
                }
            if (amostras.Count == 0) return;
            amostras.Sort((a1, a2) => (a1[0] + a1[1] + a1[2]).CompareTo(a2[0] + a2[1] + a2[2]));
            var meio = amostras[amostras.Count / 2];
            r = meio[0]; g = meio[1]; b = meio[2];
        }
        public static int DistCor(Bitmap bmp, int x, int y, int r, int g, int b)
        {
            int i = bmp.Idx(x, y);
            int dr = bmp.Px[i] - r, dg = bmp.Px[i + 1] - g, db = bmp.Px[i + 2] - b;
            return (int)Math.Round(Math.Sqrt(dr * dr + dg * dg + db * db));
        }
        // componentes conexos (4-vizinhos) de uma mascara
        public static List<List<int>> Componentes(bool[] mascara, int W, int H)
        {
            var visto = new bool[W * H];
            var comps = new List<List<int>>();
            var pilha = new Stack<int>();
            for (int p = 0; p < W * H; p++)
            {
                if (!mascara[p] || visto[p]) continue;
                var pts = new List<int>();
                visto[p] = true; pilha.Push(p);
                while (pilha.Count > 0)
                {
                    int q = pilha.Pop();
                    pts.Add(q);
                    int x = q % W, y = q / W;
                    if (x > 0 && mascara[q - 1] && !visto[q - 1]) { visto[q - 1] = true; pilha.Push(q - 1); }
                    if (x + 1 < W && mascara[q + 1] && !visto[q + 1]) { visto[q + 1] = true; pilha.Push(q + 1); }
                    if (y > 0 && mascara[q - W] && !visto[q - W]) { visto[q - W] = true; pilha.Push(q - W); }
                    if (y + 1 < H && mascara[q + W] && !visto[q + W]) { visto[q + W] = true; pilha.Push(q + W); }
                }
                comps.Add(pts);
            }
            return comps;
        }
    }

    // ============================== VALIDADOR DE RECORTE (Etapa 2) ==============================
    // Avisos por pose do acervo. Calibracao medida no episodio da Ovelha:
    // - opaco a <=2px da borda do PNG ou figura encostada na borda da folha
    // - altura/area fora da faixa das irmas (mesmo personagem E mesma postura;
    //   Jesus ajoelhado nao compara com Jesus em pe e nao e barrado)
    // - linha reta de alfa >35% da largura/altura (serrado na cintura, parede de
    //   fragmento); so em pose com postura anotada, pra porta/objeto retangular
    //   nao virar falso positivo. Veu reto natural tambem dispara: e aviso de
    //   conferencia, um olhar resolve.
    // - buracos de alfa cercados >1500px (anjos mutilados: 2457..9125 medidos;
    //   a pose boa mais furada tinha 1132)
    // aceitos.txt na raiz do projeto: excecoes justificadas de aviso, uma por linha,
    // formato OBRIGATORIO "A-xxxxxxxx | escopo | motivo" (ID estavel do aviso,
    // escopo = * ou trecho do alvo: cena/trilha/pose, opcionalmente prefixado
    // pelo comando "conferir:"/"validar:"; motivo livre). Formato antigo por
    // substring ("trecho do aviso | motivo") e ERRO DE FORMATO no --estrito
    // (criterio 41b): substring curta silenciava avisos diferentes em silencio.
    // ID sem aviso correspondente no comando = orfao e barra no --estrito.
    static class Aceitos
    {
        public static string IdDe(string aviso)
        {
            string norm = System.Text.RegularExpressions.Regex.Replace(aviso.ToLowerInvariant(), "[0-9]+", "#");
            long h = 1469598103934665603L;
            foreach (char ch in norm) h = (h ^ ch) * 1099511628211L;
            return "A-" + (h & 0xffffffffL).ToString("x8");
        }
        // devolve entradas validas (id, escopo, motivo) e linhas em formato invalido
        public static List<Tuple<string, string, string>> Carregar(string diretorioProjeto, List<string> invalidas)
        {
            var lista = new List<Tuple<string, string, string>>();
            string path = Path.Combine(diretorioProjeto, "aceitos.txt");
            if (!File.Exists(path)) return lista;
            foreach (string linha in File.ReadAllLines(path))
            {
                string t = linha.Trim();
                if (t.Length == 0 || t.StartsWith("#")) continue;
                string[] partes = t.Split('|');
                string id = partes.Length == 3 ? partes[0].Trim() : "";
                string escopo = partes.Length == 3 ? partes[1].Trim() : "";
                string motivo = partes.Length == 3 ? partes[2].Trim() : "";
                bool idOk = System.Text.RegularExpressions.Regex.IsMatch(id, "^A-[0-9a-f]{8}$");
                if (partes.Length != 3 || !idOk || escopo.Length == 0 || motivo.Length == 0)
                { invalidas.Add(t); continue; }
                lista.Add(Tuple.Create(id, escopo, motivo));
            }
            return lista;
        }
        // imprime os avisos (anotados no modo estrito) e devolve quantos ficaram
        // sem justificativa (inclui formato invalido e ID orfao do comando)
        public static int Imprimir(string diretorioProjeto, List<string> avisos, bool estrito, string comando = "conferir")
        {
            if (!estrito) { foreach (string a in avisos) Console.WriteLine(a); return avisos.Count; }
            var invalidas = new List<string>();
            var aceitos = Carregar(diretorioProjeto, invalidas);
            int sem = 0; var usados = new HashSet<int>();
            foreach (string inv in invalidas)
            {
                Console.WriteLine("ACEITOS_FORMATO_INVALIDO: \"" + inv + "\" (esperado: A-xxxxxxxx | escopo | motivo; formato antigo por substring nao vale)");
                sem++;
            }
            foreach (string a in avisos)
            {
                string motivo = null; string id = IdDe(a);
                for (int i = 0; i < aceitos.Count; i++)
                {
                    var ac = aceitos[i];
                    string escopo = ac.Item2;
                    int dois = escopo.IndexOf(':');
                    if (dois > 0 && (escopo.StartsWith("conferir:") || escopo.StartsWith("validar:")))
                    {
                        if (!escopo.StartsWith(comando + ":")) continue; // entrada do outro comando
                        escopo = escopo.Substring(dois + 1);
                    }
                    bool casa = ac.Item1 == id && (escopo == "*" || a.IndexOf(escopo, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (casa) { motivo = ac.Item3; usados.Add(i); break; }
                }
                if (motivo != null) Console.WriteLine(a + " [" + id + " ACEITO: " + motivo + "]");
                else { Console.WriteLine(a + " [" + id + " SEM JUSTIFICATIVA]"); sem++; }
            }
            for (int i = 0; i < aceitos.Count; i++)
            {
                var ac = aceitos[i];
                if (ac.Item2.StartsWith("conferir:") || ac.Item2.StartsWith("validar:"))
                    if (!ac.Item2.StartsWith(comando + ":")) continue; // orfao so dentro do proprio comando
                if (!usados.Contains(i))
                { Console.WriteLine("ACEITO ORFAO: " + ac.Item1 + " | " + ac.Item2 + " | " + ac.Item3); sem++; }
            }
            return sem;
        }
    }

    static class Validador
    {
        public static List<string> Analisar(Episodio ep)
        {
            var avisos = new List<string>();
            foreach (var kv in ep.Poses)
                if (kv.Value.Postura != null && kv.Value.Postura != "objeto" && kv.Value.CabecaX < 0)
                    avisos.Add("AVISO recorte " + kv.Key + ": sem cabeca no sidecar (obrigatoria no --estrito; heuristica topo da caixa nao vale)");
            // dedupe: poses-irmas com PNG identico (anjo/anjo2...) avisam uma vez
            var porHash = new Dictionary<string, List<string>>();
            var infos = new Dictionary<string, PoseInfo>();
            foreach (var kv in ep.Poses)
            {
                string abs = Path.Combine(ep.Diretorio, kv.Value.Arquivo.Replace('/', Path.DirectorySeparatorChar));
                string hash;
                using (var sha = SHA256.Create())
                    hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(abs))).Replace("-", "");
                List<string> nomes;
                if (!porHash.TryGetValue(hash, out nomes)) { nomes = new List<string>(); porHash[hash] = nomes; infos[hash] = kv.Value; }
                nomes.Add(kv.Key);
            }
            // grupos de irmas: personagem-base + postura. Personagem duplicado pra
            // multiplicidade em cena (vizinho/vizinho2, anjo/anjo2...) e o mesmo
            // personagem: as poses sao irmas. Dedupe por conteudo do PNG.
            var grupos = new Dictionary<string, List<PoseInfo>>();
            var hashDaPose = new Dictionary<string, string>();
            foreach (var kv in porHash)
                foreach (string nome in kv.Value) hashDaPose[nome] = kv.Key;
            var hashesNoGrupo = new Dictionary<string, HashSet<string>>();
            foreach (var kv in ep.Poses)
            {
                string person = kv.Key.Substring(0, kv.Key.IndexOf(':'));
                string basePerson = person.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
                if (basePerson.Length == 0) basePerson = person;
                string chave = basePerson + "|" + (kv.Value.Postura ?? "");
                List<PoseInfo> g;
                HashSet<string> hs;
                if (!grupos.TryGetValue(chave, out g)) { g = new List<PoseInfo>(); grupos[chave] = g; hs = new HashSet<string>(); hashesNoGrupo[chave] = hs; }
                else hs = hashesNoGrupo[chave];
                if (hs.Add(hashDaPose[kv.Key])) g.Add(kv.Value);
            }
            foreach (var kv in porHash)
            {
                var info = infos[kv.Key];
                string nomes = string.Join(", ", kv.Value);
                var img = info.Img;
                int minX, minY, maxX, maxY, opacos;
                Recorte.CaixaOpaca(img, out minX, out minY, out maxX, out maxY, out opacos);
                if (opacos == 0) { avisos.Add("AVISO recorte " + nomes + ": pose vazia (sem pixel opaco)"); continue; }
                if (minX <= 2 || minY <= 2 || maxX >= img.W - 3 || maxY >= img.H - 3)
                    avisos.Add("AVISO recorte " + nomes + ": pixel opaco a <=2px da borda do PNG (recorte encostado; conferir se cortou a figura)");
                // figura encostada em qualquer borda da folha de origem (laterais,
                // topo e base): o padding de 6px do extrator esconde o corte da
                // trava da borda do PNG, entao a folha e a referencia decisiva
                if (info.Folha != null)
                {
                    int fr, fg, fb;
                    Recorte.CorFundo(ep, info, out fr, out fg, out fb); // garante folha carregada no cache
                    string absFolha = Path.Combine(ep.Diretorio, info.Folha.Replace('/', Path.DirectorySeparatorChar));
                    Bitmap folha;
                    if (ep.Bitmaps.TryGetValue(absFolha, out folha))
                    {
                        int pad = info.Pad > 0 ? info.Pad : 0;
                        if (info.RetX + minX - pad <= 2 || info.RetX + maxX - pad >= folha.W - 3 ||
                            info.RetY + minY - pad <= 2 || info.RetY + maxY - pad >= folha.H - 3)
                            avisos.Add("AVISO recorte " + nomes + ": figura encostada na borda da folha " + info.Folha + " (conferir se a geracao cortou a figura)");
                    }
                }
                int buracos = Recorte.Buracos(img);
                // limite proporcional a area opaca (0,6%, piso 600px): pose pequena nao
                // ganha folga de 1500px e pose grande nao e barrada por vao legitimo
                int limiteBuracos = Math.Max(600, opacos * 6 / 1000);
                if (buracos > limiteBuracos)
                    avisos.Add("AVISO recorte " + nomes + ": " + buracos + "px de buracos de alfa dentro da figura (limite proporcional " + limiteBuracos + "px = 0,6% da area opaca " + opacos + "px; recorte comeu pedacos da pintura)");
                if (info.Postura != null)
                {
                    int horiz, vert;
                    Recorte.LinhasRetas(img, out horiz, out vert);
                    if (horiz > 350)
                        avisos.Add("AVISO recorte " + nomes + ": linha horizontal reta de alfa com " + (horiz / 10) + "% da largura (assinatura de corte de folha, ex. serrado na cintura; conferir se e silhueta natural)");
                    if (vert > 350)
                        avisos.Add("AVISO recorte " + nomes + ": linha vertical reta de alfa com " + (vert / 10) + "% da altura (assinatura de parede de fragmento vizinho; conferir se e silhueta natural)");
                }
            }
            // irmas: altura/area fora da faixa
            foreach (var kv in grupos)
            {
                var g = kv.Value;
                if (g.Count < 3) continue;
                var alturas = new List<int>();
                var areas = new List<int>();
                foreach (var info in g)
                {
                    int minX, minY, maxX, maxY, opacos;
                    Recorte.CaixaOpaca(info.Img, out minX, out minY, out maxX, out maxY, out opacos);
                    alturas.Add(info.Img.H);
                    areas.Add(opacos);
                }
                int medH = Mediana(alturas), medA = Mediana(areas);
                for (int i = 0; i < g.Count; i++)
                {
                    var info = g[i];
                    bool alturaFora = alturas[i] * 100 < 68 * medH || alturas[i] * 100 > 145 * medH;
                    bool areaFora = areas[i] * 100 < 55 * medA || areas[i] * 100 > 180 * medA;
                    if (alturaFora || areaFora)
                        avisos.Add("AVISO recorte " + info.Nome + ": fora da faixa das poses irmas (" + kv.Key.Replace("|", ", postura ") + "): altura " + alturas[i] + "px contra mediana " + medH + "px, area opaca " + areas[i] + "px contra mediana " + medA + "px (fragmento ou meio corpo?)");
                }
            }
            return avisos;
        }
        static int Mediana(List<int> valores)
        {
            var v = new List<int>(valores);
            v.Sort();
            return v[v.Count / 2];
        }
        public static int Executar(string caminhoMd, bool estrito = false)
        {
            var ep = Carregador.Carregar(caminhoMd);
            foreach (string e in ep.Erros) Console.WriteLine("ERRO: " + e);
            if (ep.Erros.Count > 0) { Console.WriteLine("VALIDACAO_FALHOU (projeto nao carrega)"); return 2; }
            var avisos = Analisar(ep);
            int semJustificativa = Aceitos.Imprimir(ep.Diretorio, avisos, estrito, "validar");
            int semPostura = 0;
            foreach (var kv in ep.Poses) if (kv.Value.Postura == null) semPostura++;
            if (estrito && semJustificativa > 0)
            {
                Console.WriteLine("VALIDACAO_ESTRITA_FALHOU poses=" + ep.Poses.Count + " avisos=" + avisos.Count + " semJustificativa=" + semJustificativa + " (registre em aceitos.txt: A-xxxxxxxx | escopo | motivo)");
                return 3;
            }
            Console.WriteLine("VALIDACAO_OK poses=" + ep.Poses.Count + " avisos=" + avisos.Count + " semPostura=" + semPostura + " (pose sem postura nao entra na linha reta nem no grupo de irmas por postura)");
            return 0;
        }
    }

    // ============================== LIMPEZA DE ILHAS (Etapa 2 + Bloco 4) ==============================
    // Remove fundo preso sem comer tunica/la/tenis/manga. Sinais combinados,
    // calibrados medindo as poses reais (cor sozinha nao separa: tunica creme
    // tem a cor do fundo da folha):
    // - candidato: opaco com cor a menos de 26 da cor de fundo da folha
    // - ilha fechada em QUALQUER altura (Bloco 4/A3: fundo entre braco e
    //   tronco nao fica mais): componente cercado por opaco (fronteira
    //   transparente <20%) e contornado por aresta escura (>=3% da fronteira)
    // - placa da base (regra original): centroide abaixo de 80% da altura,
    //   curto (<22% da altura), estreito (<45% da largura), fronteira com
    //   aresta escura >=3% OU transparente >=40% (asa da placa)
    // - fora da base e sem contorno decisivo: NAO apaga cego, marca pra
    //   revisao (mancha creme cercada por tecido claro cai aqui e fica)
    // - franja/halo de 1px: alfa <128 encostando em transparente vira 0
    // - furo interno novo (transparente cercado pequeno): restaura da folha
    //   de origem quando o sidecar aponta pra ela; sem fonte, conta e reporta
    // - trava de seguranca: pose com remocao >8% do opaco e recusada inteira
    // Escreve copias na pasta de saida (nunca sobrescreve o projeto) +
    // relatorio + folha de contato de TODA pose alterada sobre magenta.
    static class Limpeza
    {
        public sealed class Resultado
        {
            public string Pose;
            public int Removidos, Componentes, Opacos;
            public int FranjaRemovidos;   // px de halo alfa<128 na borda
            public int FurosRestaurados;  // px de furo interno restaurados da folha
            public int FurosSemFonte;     // px de furo interno sem folha pra restaurar
            public int RevisaoComponentes, RevisaoPx; // candidatos nao apagados: olhar humano
            public bool Recusada;
            public Bitmap Limpa, MascaraRemovidos;
            public bool Alterada { get { return Removidos > 0 || FranjaRemovidos > 0 || FurosRestaurados > 0 || RevisaoComponentes > 0; } }
        }
        public static Resultado LimparPose(Episodio ep, PoseInfo info)
        {
            var img = info.Img;
            int W = img.W, H = img.H;
            int fr, fg, fb;
            Recorte.CorFundo(ep, info, out fr, out fg, out fb);
            var cand = new bool[W * H];
            int opacos = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (!Recorte.Opaco(img, x, y)) continue;
                    opacos++;
                    if (Recorte.DistCor(img, x, y, fr, fg, fb) < 26) cand[y * W + x] = true;
                }
            var removidos = new bool[W * H];
            int total = 0, ncomp = 0, revisaoComp = 0, revisaoPx = 0;
            foreach (var pts in Recorte.Componentes(cand, W, H))
            {
                if (pts.Count < 200) continue;
                long somaY = 0;
                int minX = W, maxX = -1, minY = H, maxY = -1;
                foreach (int p in pts)
                {
                    int x = p % W, y = p / W;
                    somaY += y;
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
                double cy = (double)somaY / pts.Count;
                bool zonaBase = cy > 0.80 * H && (maxY - minY) < 0.22 * H && (maxX - minX) < 0.45 * W;
                var dentro = new HashSet<int>(pts);
                int bordaEscura = 0, bordaTransp = 0, bordaTotal = 0;
                foreach (int p in pts)
                {
                    int x = p % W, y = p / W;
                    int[] viz = { p - 1, p + 1, p - W, p + W };
                    int[] vx = { x - 1, x + 1, x, x };
                    int[] vy = { y, y, y - 1, y + 1 };
                    for (int k = 0; k < 4; k++)
                    {
                        if (vx[k] < 0 || vx[k] >= W || vy[k] < 0 || vy[k] >= H) { bordaTransp++; bordaTotal++; continue; }
                        if (dentro.Contains(viz[k])) continue;
                        bordaTotal++;
                        if (!Recorte.Opaco(img, vx[k], vy[k])) bordaTransp++;
                        else
                        {
                            int i = img.Idx(vx[k], vy[k]);
                            int lum = (img.Px[i] + img.Px[i + 1] + img.Px[i + 2]) / 3;
                            if (lum < 110) bordaEscura++;
                        }
                    }
                }
                if (bordaTotal == 0) continue;
                bool contornoEscuro = bordaEscura * 100 >= 3 * bordaTotal;
                bool cercado = bordaTransp * 100 < 20 * bordaTotal;
                bool ilhaFechada = cercado && contornoEscuro && pts.Count * 100 <= 15 * Math.Max(1, opacos);
                bool placaBase = zonaBase && (contornoEscuro || bordaTransp * 100 >= 40 * bordaTotal);
                if (ilhaFechada || placaBase)
                {
                    foreach (int p in pts) removidos[p] = true;
                    total += pts.Count;
                    ncomp++;
                }
                else if (cercado || zonaBase)
                {
                    // candidato plausivel sem sinal decisivo: nao apaga cego
                    revisaoComp++;
                    revisaoPx += pts.Count;
                }
            }
            var res = new Resultado { Pose = info.Nome, Opacos = opacos, Componentes = ncomp, RevisaoComponentes = revisaoComp, RevisaoPx = revisaoPx };
            if (opacos > 0 && total * 100 > 8 * opacos)
            {
                res.Recusada = true;
                res.Removidos = 0;
                res.Limpa = img;
                return res;
            }
            res.Removidos = total;
            var limpa = new Bitmap(W, H);
            Array.Copy(img.Px, limpa.Px, img.Px.Length);
            var mascara = new Bitmap(W, H);
            for (int p = 0; p < W * H; p++)
                if (removidos[p])
                {
                    limpa.Px[p * 4 + 3] = 0;
                    mascara.Px[p * 4] = 255; mascara.Px[p * 4 + 3] = 255;
                }
            // franja/halo de 1px: semitransparente encostando em transparente
            int franja = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int p = y * W + x;
                    int a = limpa.Px[p * 4 + 3];
                    if (a == 0 || a >= 128) continue;
                    bool encostaTransp =
                        (x == 0 || limpa.Px[(p - 1) * 4 + 3] == 0) ||
                        (x == W - 1 || limpa.Px[(p + 1) * 4 + 3] == 0) ||
                        (y == 0 || limpa.Px[(p - W) * 4 + 3] == 0) ||
                        (y == H - 1 || limpa.Px[(p + W) * 4 + 3] == 0);
                    if (encostaTransp) { limpa.Px[p * 4 + 3] = 0; franja++; }
                }
            res.FranjaRemovidos = franja;
            RestaurarFuros(ep, info, limpa, fr, fg, fb, res);
            res.Limpa = limpa;
            res.MascaraRemovidos = mascara;
            return res;
        }
        // Furo interno novo (transparente cercado, pequeno em relacao a
        // figura): restaura RGB da folha de origem via retangulo+pad do
        // sidecar. Sem folha ou com cor de fundo na folha, nao inventa:
        // conta em FurosSemFonte pra revisao. Vao grande nao e furo.
        static void RestaurarFuros(Episodio ep, PoseInfo info, Bitmap limpa, int fr, int fg, int fb, Resultado res)
        {
            int W = limpa.W, H = limpa.H;
            var fora = new bool[W * H];
            var pilha = new Stack<int>();
            for (int x = 0; x < W; x++)
            {
                if (!Recorte.Opaco(limpa, x, 0) && !fora[x]) { fora[x] = true; pilha.Push(x); }
                int baixo = (H - 1) * W + x;
                if (!Recorte.Opaco(limpa, x, H - 1) && !fora[baixo]) { fora[baixo] = true; pilha.Push(baixo); }
            }
            for (int y = 0; y < H; y++)
            {
                if (!Recorte.Opaco(limpa, 0, y) && !fora[y * W]) { fora[y * W] = true; pilha.Push(y * W); }
                int dir = y * W + W - 1;
                if (!Recorte.Opaco(limpa, W - 1, y) && !fora[dir]) { fora[dir] = true; pilha.Push(dir); }
            }
            while (pilha.Count > 0)
            {
                int p = pilha.Pop(), x = p % W, y = p / W;
                if (x > 0 && !fora[p - 1] && !Recorte.Opaco(limpa, x - 1, y)) { fora[p - 1] = true; pilha.Push(p - 1); }
                if (x + 1 < W && !fora[p + 1] && !Recorte.Opaco(limpa, x + 1, y)) { fora[p + 1] = true; pilha.Push(p + 1); }
                if (y > 0 && !fora[p - W] && !Recorte.Opaco(limpa, x, y - 1)) { fora[p - W] = true; pilha.Push(p - W); }
                if (y + 1 < H && !fora[p + W] && !Recorte.Opaco(limpa, x, y + 1)) { fora[p + W] = true; pilha.Push(p + W); }
            }
            int limite = Math.Max(600, res.Opacos * 6 / 1000);
            var visto = new bool[W * H];
            Bitmap folha = null;
            if (info.Folha != null)
            {
                string abs = Path.Combine(ep.Diretorio, info.Folha.Replace('/', Path.DirectorySeparatorChar));
                if (!ep.Bitmaps.TryGetValue(abs, out folha) && File.Exists(abs))
                {
                    try { folha = Png.Load(abs); ep.Bitmaps[abs] = folha; } catch { folha = null; }
                }
            }
            int pad = info.Pad > 0 ? info.Pad : 0;
            for (int inicio = 0; inicio < W * H; inicio++)
            {
                if (fora[inicio] || visto[inicio] || Recorte.Opaco(limpa, inicio % W, inicio / W)) continue;
                var comp = new List<int>();
                visto[inicio] = true; pilha.Push(inicio);
                while (pilha.Count > 0)
                {
                    int p = pilha.Pop(); comp.Add(p);
                    int x = p % W, y = p / W;
                    int[] viz = { p - 1, p + 1, p - W, p + W };
                    int[] vx = { x - 1, x + 1, x, x };
                    int[] vy = { y, y, y - 1, y + 1 };
                    for (int k = 0; k < 4; k++)
                    {
                        if (vx[k] < 0 || vx[k] >= W || vy[k] < 0 || vy[k] >= H) continue;
                        if (!fora[viz[k]] && !visto[viz[k]] && !Recorte.Opaco(limpa, vx[k], vy[k]))
                        { visto[viz[k]] = true; pilha.Push(viz[k]); }
                    }
                }
                if (comp.Count > limite) continue; // vao legitimo ou dano grande
                foreach (int p in comp)
                {
                    int x = p % W, y = p / W;
                    bool restaurado = false;
                    if (folha != null)
                    {
                        int fx = info.RetX + x - pad, fy = info.RetY + y - pad;
                        if (fx >= 0 && fy >= 0 && fx < folha.W && fy < folha.H &&
                            Recorte.DistCor(folha, fx, fy, fr, fg, fb) >= 26)
                        {
                            int si = folha.Idx(fx, fy), di = limpa.Idx(x, y);
                            limpa.Px[di] = folha.Px[si]; limpa.Px[di + 1] = folha.Px[si + 1];
                            limpa.Px[di + 2] = folha.Px[si + 2]; limpa.Px[di + 3] = 255;
                            restaurado = true;
                        }
                    }
                    if (restaurado) res.FurosRestaurados++; else res.FurosSemFonte++;
                }
            }
        }
        static Bitmap TileMagenta(Bitmap src, Bitmap mascaraVermelha, int larguraAlvo)
        {
            int tw = larguraAlvo, th = Math.Max(1, src.H * tw / Math.Max(1, src.W));
            var dst = new Bitmap(tw, th);
            for (int v = 0; v < th; v++)
                for (int u = 0; u < tw; u++)
                {
                    int sx = u * src.W / tw, sy = v * src.H / th;
                    int si = src.Idx(sx, sy);
                    if (mascaraVermelha != null && mascaraVermelha.Px[si + 3] >= 128)
                    { dst.Set(u, v, 255, 0, 0, 255); continue; }
                    byte a = src.Px[si + 3];
                    int inv = 255 - a;
                    dst.Set(u, v,
                        (byte)((src.Px[si] * a + 255 * inv) / 255),
                        (byte)(src.Px[si + 1] * a / 255),
                        (byte)((src.Px[si + 2] * a + 255 * inv) / 255), 255);
                }
            return dst;
        }
        public static int Executar(string caminhoMd, string saida)
        {
            var ep = Carregador.Carregar(caminhoMd);
            foreach (string e in ep.Erros) Console.WriteLine("ERRO: " + e);
            if (ep.Erros.Count > 0) { Console.WriteLine("LIMPEZA_FALHOU (projeto nao carrega)"); return 2; }
            Directory.CreateDirectory(saida);
            var relatorio = new StringBuilder();
            relatorio.AppendLine("# Limpeza de ilhas - relatorio");
            relatorio.AppendLine();
            relatorio.AppendLine("Regra: candidato opaco com cor a menos de 26 do fundo da folha. Ilha fechada em qualquer altura (cercada por opaco, contorno escuro >=3%) e placa da base (centroide >80% da altura, curta, estreita, contorno escuro >=3% ou transparente >=40%) sao removidas. Candidato sem sinal decisivo NAO e apagado: vai pra revisao. Franja de 1px (alfa<128 encostando em transparente) zerada. Furo interno pequeno restaurado da folha de origem quando houver. Pose com remocao >8% do opaco e recusada. Originais nao sao tocados; copias limpas nesta pasta, mesmos caminhos relativos do acervo.");
            relatorio.AppendLine();
            relatorio.AppendLine("| pose | removidos | % do opaco | componentes | franja | furos restaurados | furos sem fonte | revisao (comp/px) |");
            relatorio.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
            var resultados = new Dictionary<string, Resultado>();
            var nomes = new List<string>(ep.Poses.Keys);
            nomes.Sort();
            int totalRemovidos = 0, recusadas = 0, alteradas = 0;
            foreach (string nome in nomes)
            {
                var info = ep.Poses[nome];
                var res = LimparPose(ep, info);
                resultados[nome] = res;
                string destino = Path.Combine(saida, info.Arquivo.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(destino));
                File.WriteAllBytes(destino, Png.Encode(res.Limpa));
                double pct = res.Opacos > 0 ? 100.0 * res.Removidos / res.Opacos : 0;
                relatorio.AppendLine("| " + nome + " | " + res.Removidos + (res.Recusada ? " (RECUSADA pela trava de 8%)" : "") + " | " + pct.ToString("0.0") + "% | " + res.Componentes + " | " + res.FranjaRemovidos + " | " + res.FurosRestaurados + " | " + res.FurosSemFonte + " | " + res.RevisaoComponentes + "/" + res.RevisaoPx + " |");
                Console.WriteLine(nome + ": removidos=" + res.Removidos + " (" + pct.ToString("0.0") + "% do opaco, " + res.Componentes + " componentes) franja=" + res.FranjaRemovidos + " furosRestaurados=" + res.FurosRestaurados + " furosSemFonte=" + res.FurosSemFonte + " revisao=" + res.RevisaoComponentes + "comp/" + res.RevisaoPx + "px" + (res.Recusada ? " RECUSADA" : ""));
                totalRemovidos += res.Removidos;
                if (res.Recusada) recusadas++;
                if (res.Alterada) alteradas++;
            }
            // folha de contato de TODA pose alterada (antes | depois |
            // removidos em vermelho, sobre magenta, pose inteira)
            var linhasFolha = new List<string>();
            foreach (string nome in nomes) if (resultados[nome].Alterada) linhasFolha.Add(nome);
            if (linhasFolha.Count > 0)
            {
                int tw = 280;
                var tiles = new List<Bitmap[]>();
                int rh = 0;
                foreach (string nome in linhasFolha)
                {
                    var info = ep.Poses[nome];
                    var res = resultados[nome];
                    var antes = TileMagenta(info.Img, null, tw);
                    var depois = TileMagenta(res.Limpa, null, tw);
                    var removidosTile = TileMagenta(info.Img, res.MascaraRemovidos, tw);
                    tiles.Add(new[] { antes, depois, removidosTile });
                    rh = Math.Max(rh, antes.H);
                }
                var folha = new Bitmap(tw * 3, rh * tiles.Count);
                folha.Fill(255, 255, 255, 255);
                for (int i = 0; i < tiles.Count; i++)
                    for (int j = 0; j < 3; j++)
                    {
                        var t = tiles[i][j];
                        for (int v = 0; v < t.H; v++)
                            Array.Copy(t.Px, v * t.W * 4, folha.Px, ((i * rh + v) * folha.W + j * tw) * 4, t.W * 4);
                    }
                File.WriteAllBytes(Path.Combine(saida, "folha-contato-limpeza.png"), Png.Encode(folha));
                relatorio.AppendLine();
                relatorio.AppendLine("Folha de contato: `folha-contato-limpeza.png` (antes | depois | removidos em vermelho, sobre magenta, pose inteira; " + linhasFolha.Count + " poses alteradas). Linhas, de cima pra baixo: " + string.Join(", ", linhasFolha) + ".");
            }
            File.WriteAllText(Path.Combine(saida, "relatorio-limpeza.md"), relatorio.ToString());
            Console.WriteLine("LIMPEZA_OK poses=" + nomes.Count + " removidosTotal=" + totalRemovidos + " alteradas=" + alteradas + " recusadas=" + recusadas + " saida=" + saida);
            return 0;
        }
    }
    // ============================== PIVOS ANATOMICOS (Etapa 2) ==============================
    // Estima o ponto medio entre os pes pelas linhas inferiores do alfa e escreve
    // sidecars novos na pasta de saida, com relatorio de quanto cada pivo moveu.
    // Nao aplica no projeto: aplicar e decisao da etapa seguinte.
    static class Pivos
    {
        public static int EstimarPivoX(Bitmap img)
        {
            int minX, minY, maxX, maxY, opacos;
            Recorte.CaixaOpaca(img, out minX, out minY, out maxX, out maxY, out opacos);
            if (opacos == 0) return img.W / 2;
            int banda = Math.Max(8, img.H / 50);
            int y0 = Math.Max(minY, maxY - banda + 1);
            var contagem = new int[img.W];
            for (int y = y0; y <= maxY; y++)
                for (int x = 0; x < img.W; x++)
                    if (Recorte.Opaco(img, x, y)) contagem[x]++;
            int limiar = Math.Max(1, (maxY - y0 + 1) / 2);
            // aglomerados de colunas de pe (sola presente na banda inferior)
            var aglomerados = new List<int[]>();
            int inicio = -1;
            for (int x = 0; x <= img.W; x++)
            {
                bool pe = x < img.W && contagem[x] >= limiar;
                if (pe && inicio < 0) inicio = x;
                if (!pe && inicio >= 0) { aglomerados.Add(new[] { inicio, x - 1 }); inicio = -1; }
            }
            // junta aglomerados separados por vao pequeno (solado partido)
            var juntos = new List<int[]>();
            foreach (var ag in aglomerados)
            {
                if (juntos.Count > 0 && ag[0] - juntos[juntos.Count - 1][1] <= 10)
                    juntos[juntos.Count - 1][1] = ag[1];
                else juntos.Add(new[] { ag[0], ag[1] });
            }
            if (juntos.Count == 0) return (minX + maxX) / 2;
            int centroPrimeiro = (juntos[0][0] + juntos[0][1]) / 2;
            int centroUltimo = (juntos[juntos.Count - 1][0] + juntos[juntos.Count - 1][1]) / 2;
            return (centroPrimeiro + centroUltimo) / 2;
        }
        // Y estimado nas poses em pe: sola = linha mais baixa do alfa opaco.
        // Sentado/ajoelhado/busto mantem o Y (a base nao e o pe).
        public static int EstimarPivoY(Bitmap img, string postura, int yAtual)
        {
            if (postura == "busto" || postura == null) return yAtual; // quadrupede/deitado/sentado/ajoelhado: base do alfa
            int minX, minY, maxX, maxY, opacos;
            Recorte.CaixaOpaca(img, out minX, out minY, out maxX, out maxY, out opacos);
            return opacos == 0 ? yAtual : maxY;
        }
        // Centro de apoio dos pes: centroide x dos px opacos (alfa>=128) da
        // faixa inferior opaca (10% da altura da figura, minimo 8px) e a
        // base y (linha opaca mais baixa). E o ponto que tem de ficar parado
        // quando o ciclo troca de pose ancorado no mesmo lugar.
        public static void CentroApoioPes(Bitmap img, out double centroX, out int baseY)
        {
            int minX, minY, maxX, maxY, opacos;
            Recorte.CaixaOpaca(img, out minX, out minY, out maxX, out maxY, out opacos);
            centroX = img.W / 2.0; baseY = img.H - 1;
            if (opacos == 0) return;
            baseY = maxY;
            int alturaFigura = maxY - minY + 1;
            int banda = Math.Max(8, alturaFigura / 10);
            int y0 = Math.Max(minY, maxY - banda + 1);
            long somaX = 0; long n = 0;
            for (int y = y0; y <= maxY; y++)
                for (int x = 0; x < img.W; x++)
                    if (Recorte.Opaco(img, x, y)) { somaX += x; n++; }
            if (n > 0) centroX = (double)somaX / n;
        }
        // alinhar-ciclo <sidecar> <poseA> <poseB> [--saida arquivo]:
        // normaliza o pivo das duas poses pelo centro de apoio dos pes.
        // Ancoradas no mesmo ponto, o apoio nao salta lateralmente na troca
        // (centroApoio - pivo = 0 nas duas, a menos do arredondamento).
        // PNG da pose: poses/<codigo>.png ao lado do sidecar (layout do
        // extrator). Grava no proprio sidecar (ou --saida) e marca
        // pivoManual + pivoAlinhado pra recalculo nao desfazer o alinhamento.
        public static int AlinharCiclo(string sidecarPath, string poseA, string poseB, string saidaPath)
        {
            if (!File.Exists(sidecarPath)) { Console.WriteLine("ERRO: sidecar nao encontrado: " + sidecarPath); return 1; }
            string dir = Path.GetDirectoryName(Path.GetFullPath(sidecarPath));
            var raiz = JsonNode.Parse(File.ReadAllText(sidecarPath)) as JsonObject;
            var poses = raiz != null ? raiz["poses"] as JsonArray : null;
            if (poses == null) { Console.WriteLine("ERRO: sidecar sem poses: " + sidecarPath); return 1; }
            string[] pedidos = { poseA, poseB };
            var centros = new double[2];
            foreach (string pedido in pedidos)
            {
                JsonObject entrada = null;
                foreach (var item in poses)
                {
                    var obj = item as JsonObject;
                    if (obj == null || obj["nome"] == null) continue;
                    string nome = (string)obj["nome"];
                    if (nome == pedido || nome.EndsWith(":" + pedido)) { entrada = obj; break; }
                }
                if (entrada == null) { Console.WriteLine("ERRO: pose nao esta no sidecar: " + pedido); return 1; }
                string nomePose = (string)entrada["nome"];
                string codigo = nomePose.Substring(nomePose.IndexOf(':') + 1);
                string pngPath = Path.Combine(dir, "poses", codigo + ".png");
                if (!File.Exists(pngPath)) { Console.WriteLine("ERRO: PNG da pose nao encontrado (esperado poses/" + codigo + ".png ao lado do sidecar): " + pngPath); return 1; }
                var img = Png.Load(pngPath);
                double centroX; int baseY;
                CentroApoioPes(img, out centroX, out baseY);
                int novoX = (int)Math.Round(centroX), novoY = baseY;
                var piv = entrada["pivo"] as JsonObject;
                int velhoX = piv != null && piv["x"] != null ? (int)piv["x"] : -1;
                int velhoY = piv != null && piv["y"] != null ? (int)piv["y"] : -1;
                if (piv == null) { piv = new JsonObject(); entrada["pivo"] = piv; }
                piv["x"] = novoX; piv["y"] = novoY;
                entrada["pivoManual"] = true;
                entrada["pivoAlinhado"] = true;
                centros[pedido == poseA ? 0 : 1] = centroX - novoX;
                Console.WriteLine(nomePose + ": pivo " + velhoX + "," + velhoY + " -> " + novoX + "," + novoY +
                    " (centro de apoio x=" + centroX.ToString("0.0") + ", base y=" + baseY + ")");
            }
            string destino = saidaPath ?? sidecarPath;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destino)));
            File.WriteAllText(destino, raiz.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("ALINHAR_CICLO_OK saltoLateral=" + Math.Abs(centros[0] - centros[1]).ToString("0.00") +
                "px sidecar=" + destino);
            return 0;
        }
        public static int Executar(string caminhoMd, string saida)
        {
            var ep = Carregador.Carregar(caminhoMd);
            foreach (string e in ep.Erros) Console.WriteLine("ERRO: " + e);
            if (ep.Erros.Count > 0) { Console.WriteLine("PIVOS_FALHOU (projeto nao carrega)"); return 2; }
            var relatorio = new StringBuilder();
            relatorio.AppendLine("# Recalculo de pivos anatomicos - relatorio");
            relatorio.AppendLine();
            relatorio.AppendLine("Pivo x estimado como ponto medio entre os pes (aglomerados de sola nas linhas inferiores do alfa); pivo y estimado na sola nas poses em-pe. Objetos (dobradicas) e pivoManual: true nao sao movidos. Sidecars novos nesta pasta; projeto nao foi tocado.");
            relatorio.AppendLine();
            relatorio.AppendLine("| pose | pivo antigo | pivo novo | delta x | delta y |");
            relatorio.AppendLine("|---|---|---|---:|---:|");
            // objetos fora: pivo de prop e dobradica escolhida (porta gira pelo x=0),
            // nao ponto medio entre pes. So elenco entra no recalculo.
            var cadastros = new List<Tuple<string, string>>();
            foreach (string person in ep.Elenco) cadastros.Add(Tuple.Create(person, "personagens"));
            int movidos = 0, maiorDelta = 0, puladosManual = 0;
            foreach (var cadastro in cadastros)
            {
                string rel = cadastro.Item2 + "/" + cadastro.Item1 + "/" + cadastro.Item1 + ".poses.json";
                string abs = Path.Combine(ep.Diretorio, rel.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(abs)) continue;
                var raiz = JsonNode.Parse(File.ReadAllText(abs)) as JsonObject;
                var poses = raiz != null ? raiz["poses"] as JsonArray : null;
                if (poses == null) continue;
                foreach (var item in poses)
                {
                    var obj = item as JsonObject;
                    if (obj == null) continue;
                    string nome = (string)obj["nome"];
                    PoseInfo info;
                    if (nome == null || !ep.Poses.TryGetValue(nome, out info)) continue;
                    if (info.PivoManual)
                    {
                        puladosManual++;
                        relatorio.AppendLine("| " + nome + " | " + info.PivoX + "," + info.PivoY + " | (pivoManual, nao move) | 0 | 0 |");
                        Console.WriteLine(nome + ": pivoManual, nao move (" + info.PivoX + "," + info.PivoY + ")");
                        continue;
                    }
                    int novo = EstimarPivoX(info.Img);
                    int novoY = EstimarPivoY(info.Img, info.Postura, info.PivoY);
                    int delta = novo - info.PivoX;
                    int deltaY = novoY - info.PivoY;
                    if (delta != 0 || deltaY != 0) movidos++;
                    maiorDelta = Math.Max(maiorDelta, Math.Max(Math.Abs(delta), Math.Abs(deltaY)));
                    relatorio.AppendLine("| " + nome + " | " + info.PivoX + "," + info.PivoY + " | " + novo + "," + novoY + " | " + (delta >= 0 ? "+" : "") + delta + " | " + (deltaY >= 0 ? "+" : "") + deltaY + " |");
                    Console.WriteLine(nome + ": pivo " + info.PivoX + "," + info.PivoY + " -> " + novo + "," + novoY);
                    var piv = obj["pivo"] as JsonObject;
                    if (piv == null) { piv = new JsonObject(); obj["pivo"] = piv; }
                    piv["x"] = novo; piv["y"] = novoY;
                }
                string destino = Path.Combine(saida, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(destino));
                File.WriteAllText(destino, raiz.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }
            Directory.CreateDirectory(saida);
            File.WriteAllText(Path.Combine(saida, "relatorio-pivos.md"), relatorio.ToString());
            Console.WriteLine("PIVOS_OK movidos=" + movidos + " maiorDelta=" + maiorDelta + "px puladosManual=" + puladosManual + " objetosPulados=" + ep.Objetos.Count + " saida=" + saida);
            return 0;
        }
    }

    // ============================== PRANCHA DE QA (Bloco 4 / A11) ==============================
    // A prancha antiga amostava 1/4 e 3/4 em 576x1024 e nao via o que quebra.
    // Agora: 1080x1920, amostra cada marco (trilhas e camera), antes/depois de
    // cada corte (ultimo quadro da cena e primeiro da seguinte), primeiro e
    // ultimo quadro; desenha pivo (cruz magenta) e walkablePoly (verde) sobre
    // o quadro; e roda checagens automaticas por amostra:
    // - pivo fora do piso: pe fora do walkablePoly do cenario (defeito)
    // - caixa fora do quadro: caixa opaca da pose inteira fora (defeito) ou
    //   cortada pela borda (aviso; entrada/saida legitima existe)
    // - area preta: >50% do quadro quase preto (defeito), >2% (aviso)
    // - pico de diferenca: diferenca media entre o quadro anterior e a
    //   amostra >30 (defeito; teleporte/troca de fundo dentro da cena)
    // Defeito presente = saida 3 (trava de entrega). Relatorio em
    // relatorio-prancha.md na pasta de saida.
    static class PranchaQa
    {
        public sealed class Resultado
        {
            public int Quadros, Defeitos, Avisos, AmostrasCortadas;
            public List<string> Linhas = new List<string>();
        }
        const int MaxAmostrasPorCena = 32;

        public static Resultado Gerar(Episodio ep, string saida, int outW, int outH, bool debug = false)
        {
            Directory.CreateDirectory(saida);
            var res = new Resultado();
            var cache = new Dictionary<string, Bitmap>();
            Func<int, int, Bitmap> render = (cenaIdx, f) =>
            {
                string chave = cenaIdx + ":" + f;
                Bitmap b;
                if (!cache.TryGetValue(chave, out b))
                {
                    b = Compositor.RenderCena(ep, cenaIdx, f, outW, outH);
                    cache[chave] = b;
                }
                return b;
            };
            for (int i = 0; i < ep.Cenas.Count; i++)
            {
                var cena = ep.Cenas[i];
                var amostras = new SortedSet<int>();
                if (cena.Duracao > 0)
                {
                    amostras.Add(0);
                    amostras.Add(cena.Duracao - 1);
                    amostras.Add(cena.Duracao / 4);
                    amostras.Add(cena.Duracao * 3 / 4);
                    foreach (var ch in cena.CamChaves) amostras.Add(Math.Max(0, Math.Min(cena.Duracao - 1, ch.Quadro)));
                    foreach (var tr in cena.Trilhas)
                        foreach (var ch in tr.Chaves) amostras.Add(Math.Max(0, Math.Min(cena.Duracao - 1, ch.Quadro)));
                }
                var lista = new List<int>(amostras);
                if (lista.Count > MaxAmostrasPorCena)
                {
                    // macro expandida gera marco demais: afina uniforme,
                    // preservando primeiro/ultimo (cortes) e declara o corte
                    var afinada = new List<int>();
                    for (int k = 0; k < MaxAmostrasPorCena; k++)
                    {
                        int q = lista[k * (lista.Count - 1) / (MaxAmostrasPorCena - 1)];
                        if (afinada.Count == 0 || afinada[afinada.Count - 1] != q) afinada.Add(q);
                    }
                    res.AmostrasCortadas += lista.Count - afinada.Count;
                    lista = afinada;
                }
                foreach (int f in lista)
                {
                    var bmp = render(i, f);
                    ChecarQuadro(ep, cena, f, bmp, outW, outH, res);
                    if (f > 0)
                    {
                        double dif = DiferencaMedia(render(i, f - 1), bmp);
                        if (dif > 30)
                            Defeito(res, "cena " + cena.Numero + " quadro " + f + "q: pico de diferenca entre quadros (media " + dif.ToString("0.0") + " > 30; teleporte ou troca de fundo dentro da cena?)");
                    }
                    var copia = new Bitmap(outW, outH);
                    Array.Copy(bmp.Px, copia.Px, bmp.Px.Length);
                    if (debug) DesenharOverlay(ep, cena, f, copia, outW, outH);
                    string arq = Path.Combine(saida, "c" + cena.Numero.ToString("D2") + "-q" + f.ToString("D4") + ".png");
                    File.WriteAllBytes(arq, Png.Encode(copia));
                    res.Quadros++;
                }
            }
            var rel = new StringBuilder();
            rel.AppendLine("# Prancha de QA - relatorio");
            rel.AppendLine();
            rel.AppendLine("Amostras: marcos de trilha/camera, antes/depois de cada corte, primeiro/ultimo quadro, 1/4 e 3/4 de cada cena, em " + outW + "x" + outH + (debug ? " com debug: linha do walkablePoly (verde) e cruz dos pivos (magenta) desenhadas sobre os quadros." : " (sem --debug: quadros limpos; rode com --debug pra ver walkablePoly e pivos desenhados)."));
            rel.AppendLine();
            rel.AppendLine("- quadros amostrados: " + res.Quadros);
            rel.AppendLine("- defeitos: " + res.Defeitos + " (pivo fora do piso, caixa inteira fora do quadro, area preta >50%, pico de diferenca >30)");
            rel.AppendLine("- avisos: " + res.Avisos + " (caixa cortada pela borda, area preta >2%)");
            if (res.AmostrasCortadas > 0)
                rel.AppendLine("- amostras afinadas pelo teto de " + MaxAmostrasPorCena + "/cena: " + res.AmostrasCortadas + " marcos nao amostrados");
            rel.AppendLine();
            foreach (string l in res.Linhas) rel.AppendLine("- " + l);
            if (res.Linhas.Count == 0) rel.AppendLine("- nenhum defeito nem aviso nas amostras");
            File.WriteAllText(Path.Combine(saida, "relatorio-prancha.md"), rel.ToString());
            return res;
        }
        static void Defeito(Resultado res, string texto) { res.Defeitos++; res.Linhas.Add("DEFEITO " + texto); Console.WriteLine("DEFEITO " + texto); }
        static void Aviso(Resultado res, string texto) { res.Avisos++; res.Linhas.Add("AVISO " + texto); Console.WriteLine("AVISO " + texto); }

        static void ChecarQuadro(Episodio ep, Cena cena, int f, Bitmap bmp, int outW, int outH, Resultado res)
        {
            long pretos = 0;
            for (int i = 0; i < bmp.Px.Length; i += 4)
                if (bmp.Px[i] < 16 && bmp.Px[i + 1] < 16 && bmp.Px[i + 2] < 16) pretos++;
            double pctPreto = 100.0 * pretos / (bmp.W * (long)bmp.H);
            if (pctPreto > 50)
                Defeito(res, "cena " + cena.Numero + " quadro " + f + "q: area preta " + pctPreto.ToString("0.0") + "% do quadro (>50%; tela preta?)");
            else if (pctPreto > 2)
                Aviso(res, "cena " + cena.Numero + " quadro " + f + "q: area preta " + pctPreto.ToString("0.0") + "% do quadro (>2%)");
            bool twos = cena.Exposicao == "twos";
            int camX = Avaliador.CamX(cena, f), camY = Avaliador.CamY(cena, f);
            int zoom = Avaliador.ZoomEm(cena, f);
            foreach (var tr in cena.Trilhas)
            {
                string poseNome = Avaliador.PoseEfetiva(ep, cena, tr, f);
                PoseInfo info;
                if (poseNome == null || !ep.Poses.TryGetValue(poseNome, out info) || info.Img == null) continue;
                int x, y, escX, escY, rot, opacidade, altura; bool esp;
                try { Avaliador.TransformEm(tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out opacidade, out altura); }
                catch { continue; }
                if (opacidade <= 0) continue;
                int peX = x, peY = y + altura;
                // noChao: false (prop na mao/sobre movel, close/insert,
                // busto) nao e defeito de pivo fora do piso
                if (!tr.SemChao && cena.Chao != null && cena.Chao.WalkablePoly.Count >= 3 &&
                    !AvisosMovimento.DentroDoPoligono(cena.Chao.WalkablePoly, peX, peY))
                    Defeito(res, "cena " + cena.Numero + " quadro " + f + "q: pivo fora do piso - " + tr.Personagem + " com o pe em " + peX + " " + peY + ", fora do walkablePoly");
                // caixa opaca na tela (rotacao ignorada: aproximacao declarada)
                double escZX = escX * (double)zoom / 100000.0, escZY = escY * (double)zoom / 100000.0;
                if (info.FatorPoseBasePermil != 1000) { escZX *= info.FatorPoseBasePermil / 1000.0; escZY *= info.FatorPoseBasePermil / 1000.0; }
                double wx = (x - camX) * (double)zoom / 1000.0 * outW / ep.QuadroW;
                double wy = (y - camY) * (double)zoom / 1000.0 * outH / ep.QuadroH;
                double esq = (info.PivoX - info.CaixaMinX) * escZX / 100.0 * outW / ep.QuadroW;
                double dir = (info.CaixaMaxX + 1 - info.PivoX) * escZX / 100.0 * outW / ep.QuadroW;
                if (esp) { double t = esq; esq = dir; dir = t; }
                double cima = (info.PivoY - info.CaixaMinY) * escZY / 100.0 * outH / ep.QuadroH;
                double baixo = (info.CaixaMaxY + 1 - info.PivoY) * escZY / 100.0 * outH / ep.QuadroH;
                double bx0 = wx - esq, bx1 = wx + dir, by0 = wy - cima, by1 = wy + baixo;
                if (bx1 <= 0 || bx0 >= outW || by1 <= 0 || by0 >= outH)
                    Defeito(res, "cena " + cena.Numero + " quadro " + f + "q: caixa fora do quadro - " + tr.Personagem + " (" + poseNome + ") inteira fora da tela");
                else if (bx0 < 0 || bx1 > outW || by0 < 0 || by1 > outH)
                    Aviso(res, "cena " + cena.Numero + " quadro " + f + "q: caixa cortada pela borda - " + tr.Personagem + " (" + poseNome + ")");
                // M1 detector: halo/franja clara na borda alfa do sprite
                // (sobre fundo escuro vira contorno de adesivo) = defeito.
                {
                    int opacos; double razao;
                    int halo = QualidadeM1.MedirHaloClaro(info.Img, out opacos, out razao);
                    if (QualidadeM1.HaloReprova(halo, razao))
                        Defeito(res, "cena " + cena.Numero + " quadro " + f + "q: HALO_CLARO - " + tr.Personagem + " (" + poseNome + ") com " + halo + "px de franja clara semi-transparente encostada em opaco escuro (" + (razao * 100).ToString("0.00") + "% dos opacos; limiar 24px e 0,40%)");
                }
                // M1 detector: sombra do motor desconectada do contato com
                // altura == 0. Mede no quadro renderizado: faixa escura sob
                // a caixa opaca (media da linha < base do piso - 8) tem de
                // comecar colada na linha de contato (by1), nao flutuando
                // abaixo dela. Sem faixa mensuravel (piso escuro), nao acusa.
                {
                    string modoS = Compositor.ModoSombraEfetivo(cena, tr, info);
                    if ((modoS == "procedural" || modoS == "perfil" || modoS == "ambas") && altura == 0)
                    {
                        int x0 = Math.Max(0, (int)bx0), x1 = Math.Min(outW - 1, (int)bx1);
                        int yContato = (int)Math.Round(by1);
                        Func<int, double> mediaLinha = yy =>
                        {
                            if (yy < 0 || yy >= outH || x1 <= x0) return -1;
                            long soma = 0;
                            for (int xx = x0; xx <= x1; xx++) { int ii = bmp.Idx(xx, yy); soma += (bmp.Px[ii] * 299 + bmp.Px[ii + 1] * 587 + bmp.Px[ii + 2] * 114) / 1000; }
                            return (double)soma / (x1 - x0 + 1);
                        };
                        double basePiso = mediaLinha(Math.Min(outH - 1, yContato + 48));
                        int primeiraFaixa = -1;
                        if (basePiso > 40)
                            for (int yy = Math.Max(0, yContato - 2); yy <= Math.Min(outH - 1, yContato + 40); yy++)
                                if (mediaLinha(yy) < basePiso - 8) { primeiraFaixa = yy; break; }
                        if (primeiraFaixa > yContato + 4 && QualidadeM1.SombraDesconectada(primeiraFaixa, by1, altura))
                            Defeito(res, "cena " + cena.Numero + " quadro " + f + "q: SOMBRA_DESCONECTADA - " + tr.Personagem + " altura 0, faixa de sombra comeca em y=" + primeiraFaixa + ", " + (primeiraFaixa - yContato) + "px abaixo da linha de contato y=" + yContato);
                    }
                }
            }
        }
        static double DiferencaMedia(Bitmap a, Bitmap b)
        {
            if (a.W != b.W || a.H != b.H) return 255;
            long soma = 0;
            for (int i = 0; i < a.Px.Length; i += 4)
                soma += Math.Abs(a.Px[i] - b.Px[i]) + Math.Abs(a.Px[i + 1] - b.Px[i + 1]) + Math.Abs(a.Px[i + 2] - b.Px[i + 2]);
            return (double)soma / (a.W * (long)a.H * 3);
        }
        static void DesenharOverlay(Episodio ep, Cena cena, int f, Bitmap bmp, int outW, int outH)
        {
            int camX = Avaliador.CamX(cena, f), camY = Avaliador.CamY(cena, f);
            int zoom = Avaliador.ZoomEm(cena, f);
            Func<int, int, int[]> projeta = (mx, my) => new[]
            {
                (int)Math.Round((mx - camX) * (double)zoom / 1000.0 * outW / ep.QuadroW),
                (int)Math.Round((my - camY) * (double)zoom / 1000.0 * outH / ep.QuadroH)
            };
            if (cena.Chao != null && cena.Chao.WalkablePoly.Count >= 3)
            {
                var poli = cena.Chao.WalkablePoly;
                for (int i = 0; i < poli.Count; i++)
                {
                    int[] a = projeta(poli[i][0], poli[i][1]);
                    int[] b = projeta(poli[(i + 1) % poli.Count][0], poli[(i + 1) % poli.Count][1]);
                    Linha(bmp, a[0], a[1], b[0], b[1], 0, 255, 0, 3);
                }
            }
            bool twos = cena.Exposicao == "twos";
            foreach (var tr in cena.Trilhas)
            {
                int x, y, escX, escY, rot, opacidade, altura; bool esp;
                try { Avaliador.TransformEm(tr, f, twos, out x, out y, out escX, out escY, out rot, out esp, out opacidade, out altura); }
                catch { continue; }
                if (opacidade <= 0) continue;
                int[] p = projeta(x, y + altura);
                Linha(bmp, p[0] - 24, p[1], p[0] + 24, p[1], 255, 0, 255, 3);
                Linha(bmp, p[0], p[1] - 24, p[0], p[1] + 24, 255, 0, 255, 3);
            }
        }
        static void Linha(Bitmap bmp, int x0, int y0, int x1, int y1, byte r, byte g, byte b, int espessura)
        {
            int passos = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
            if (passos == 0) passos = 1;
            int raio = espessura / 2;
            for (int i = 0; i <= passos; i++)
            {
                int cx = x0 + (x1 - x0) * i / passos;
                int cy = y0 + (y1 - y0) * i / passos;
                for (int dy = -raio; dy <= raio; dy++)
                    for (int dx = -raio; dx <= raio; dx++)
                    {
                        int x = cx + dx, y = cy + dy;
                        if (x >= 0 && x < bmp.W && y >= 0 && y < bmp.H) bmp.Set(x, y, r, g, b, 255);
                    }
            }
        }
        public static int Executar(string caminhoMd, string saida, int outW, int outH, bool debug = false)
        {
            var ep = Carregador.Carregar(caminhoMd);
            foreach (string e in ep.Erros) Console.WriteLine("ERRO: " + e);
            if (ep.Erros.Count > 0) { Console.WriteLine("PRANCHA_FALHOU (projeto nao carrega)"); return 2; }
            var res = Gerar(ep, saida, outW, outH, debug);
            Console.WriteLine("PRANCHA_OK quadros=" + res.Quadros + " defeitos=" + res.Defeitos + " avisos=" + res.Avisos +
                (res.AmostrasCortadas > 0 ? " amostrasCortadas=" + res.AmostrasCortadas : "") + " pasta=" + saida);
            return res.Defeitos > 0 ? 3 : 0;
        }
    }

    // ============================== ESCRITOR CANONICO ==============================
    // Escreve o episodio.md no formato que o parser le. Usado pelo comando
    // expandir (macros ja viraram marcos primitivos) e pelo editor ao salvar
    // (o editor expande macros ao salvar; comentarios livres nao sobrevivem,
    // alem da linha de titulo).
    static class EscritorCanonico
    {
        static string LinhaCue(CueAudio cue)
        {
            return "- " + cue.Tipo + ": " + cue.Arquivo + " em " + cue.Inicio + "q" + (cue.Volume != 100 ? " volume " + cue.Volume : "");
        }
        static string LinhaLegenda(Legenda leg)
        {
            return "- legenda: " + leg.Inicio + "q.." + leg.Fim + "q " + leg.Texto;
        }
        public static string Escrever(Episodio ep, string titulo)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.IsNullOrWhiteSpace(titulo) ? "# Episodio Motor 2D" : titulo);
            sb.AppendLine();
            sb.AppendLine("## Motor");
            sb.AppendLine();
            sb.AppendLine("- fps: " + ep.Fps);
            sb.AppendLine("- quadro: " + ep.QuadroW + " " + ep.QuadroH);
            sb.AppendLine("- origem: topo-esquerda");
            sb.AppendLine("- eixo-y: baixo");
            int total = 0; foreach (var c in ep.Cenas) total += c.Duracao;
            for (int i = 0; i + 1 < ep.Cenas.Count; i++)
                if (ep.Cenas[i].TransicaoTipo == "crossfade") total -= ep.Cenas[i].TransicaoQuadros;
            sb.AppendLine("- quadros: " + total);
            sb.AppendLine();
            sb.AppendLine("## Elenco");
            sb.AppendLine();
            foreach (string p in ep.Elenco) sb.AppendLine("- " + p);
            if (ep.Objetos.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("## Objetos");
                sb.AppendLine();
                foreach (string o in ep.Objetos) sb.AppendLine("- " + o);
            }
            sb.AppendLine();
            sb.AppendLine("## Acervo");
            sb.AppendLine();
            foreach (var kv in ep.Acervo) sb.AppendLine("- " + kv.Key + " = " + kv.Value);
            // audio/legenda globais (tempo absoluto); os de cena saem na cena
            var cuesGlobais = ep.CuesAudio.FindAll(cu => cu.Cena == null);
            var legsGlobais = ep.Legendas.FindAll(le => le.Cena == null);
            if (cuesGlobais.Count > 0 || legsGlobais.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("## Audio");
                sb.AppendLine();
                foreach (var cue in cuesGlobais) sb.AppendLine(LinhaCue(cue));
                foreach (var leg in legsGlobais) sb.AppendLine(LinhaLegenda(leg));
            }
            foreach (var kvLoc in ep.Locacoes)
            {
                var loc = kvLoc.Value;
                sb.AppendLine();
                sb.AppendLine("## Locacao " + loc.Nome);
                sb.AppendLine();
                foreach (var kvMovel in loc.Moveis)
                    sb.AppendLine("- movel " + kvMovel.Key + ": topo " + kvMovel.Value[0] + " " + kvMovel.Value[1]);
                foreach (var item in loc.Itens)
                {
                    var li = new StringBuilder();
                    li.Append("- item ").Append(item.Nome).Append(": pose ").Append(item.Pose)
                      .Append(" em ").Append(item.X).Append(' ').Append(item.Y)
                      .Append(" escala ").Append(Texto.FormatarEscala(item.EscalaCenti));
                    if (item.RotacaoCg != 0) li.Append(" rotacao ").Append(Texto.FormatarRotacao(item.RotacaoCg));
                    if (item.Espelho) li.Append(" espelho sim");
                    if (item.SuporteTipo != null) li.Append(" suporte ").Append(SuporteTexto(item.SuporteTipo, item.SuporteRef, item.SuporteTol));
                    if (item.SangriaBorda) li.Append(" sangriaBorda true");
                    if (item.PerfilSombra != null) li.Append(" perfilSombra ").Append(item.PerfilSombra);
                    if (item.ChamaPose != null) li.Append(" chama ").Append(item.ChamaPose).Append(" acende ").Append(Math.Max(0, item.ChamaAcende)).Append('q');
                    if (item.HaloDeclarado)
                    {
                        if (item.HaloNao) li.Append(" halo nao");
                        else li.Append(" halo ").Append(item.HaloR).Append(' ').Append(item.HaloG).Append(' ').Append(item.HaloB)
                               .Append(' ').Append(item.HaloRaio).Append(' ').Append(item.HaloAlfa)
                               .Append(item.HaloSeed != 0 ? " seed " + item.HaloSeed : "");
                    }
                    sb.AppendLine(li.ToString());
                }
            }
            foreach (var cena in ep.Cenas)
            {
                sb.AppendLine();
                sb.AppendLine("## Cena " + cena.Numero);
                sb.AppendLine();
                sb.AppendLine("- exposicao: " + cena.Exposicao);
                if (cena.Amostragem != "vizinho") sb.AppendLine("- amostragem: " + cena.Amostragem);
                if (cena.ComposicaoPremult) sb.AppendLine("- composicao: premultiplicada");
                if (cena.TintForca > 0) sb.AppendLine("- tint: " + cena.TintR + " " + cena.TintG + " " + cena.TintB + " " + cena.TintForca);
                if (cena.TintCenaForca > 0) sb.AppendLine("- tint-cena: " + cena.TintCenaR + " " + cena.TintCenaG + " " + cena.TintCenaB + " " + cena.TintCenaForca);
                if (cena.Vinheta > 0) sb.AppendLine("- vinheta: " + cena.Vinheta);
                if (cena.PartQtd > 0) sb.AppendLine("- particulas: poeira " + cena.PartQtd + " seed " + cena.PartSeed
                    + (cena.PartW > 0 ? " area " + cena.PartX + " " + cena.PartY + " " + cena.PartW + " " + cena.PartH : "")
                    + " raio " + cena.PartRaio + " alfa " + cena.PartAlfa);
                if (cena.SombraModo == "nao") sb.AppendLine("- sombra: nao");
                else if (cena.SombraModo == "procedural") sb.AppendLine("- sombra: procedural");
                else if (cena.SombraModo == "recorte") sb.AppendLine("- sombra: recorte");
                else if (cena.SombraModo == "ambas") sb.AppendLine("- sombra: ambas");
                if (cena.OrdemPe) sb.AppendLine("- ordem: pe");
                if (cena.ChaoTipo != null) sb.AppendLine("- chao: " + cena.ChaoTipo);
                if (cena.TravasEstritas) sb.AppendLine("- travas: estritas");
                if (cena.LocacaoNome != null)
                {
                    sb.AppendLine("- locacao: " + cena.LocacaoNome);
                    sb.AppendLine(cena.UsaLocacao == null ? "- usa: todos" : "- usa: " + string.Join(", ", cena.UsaLocacao));
                }
                sb.AppendLine("- duracao: " + cena.Duracao + "q");
                if (cena.TransicaoTipo == "corte") sb.AppendLine("- transicao: corte");
                else sb.AppendLine("- transicao: " + cena.TransicaoTipo + " " + cena.TransicaoQuadros + "q");
                foreach (var cue in ep.CuesAudio) if (cue.Cena == cena) sb.AppendLine(LinhaCue(cue));
                foreach (var leg in ep.Legendas) if (leg.Cena == cena) sb.AppendLine(LinhaLegenda(leg));
                sb.AppendLine();
                sb.AppendLine("### Camadas");
                sb.AppendLine();
                foreach (var cam in cena.Camadas)
                {
                    var lc = new StringBuilder();
                    lc.Append("- ").Append(cam.Nome).Append(": ").Append(cam.Caminho).Append(" parallax ").Append(cam.Parallax);
                    if (cam.Espelho) lc.Append(" espelho sim");
                    if (cam.Plano != null) lc.Append(" plano ").Append(cam.Plano);
                    if (cam.Desfoque > 0) lc.Append(" desfoque ").Append(cam.Desfoque);
                    foreach (var j in cam.JanelasNoite)
                        lc.Append(" janelaNoite ").Append(j[0]).Append(' ').Append(j[1]).Append(' ').Append(j[2]).Append(' ').Append(j[3]).Append(' ').Append(j[4]);
                    sb.AppendLine(lc.ToString());
                }
                sb.AppendLine();
                sb.AppendLine("### Camera");
                sb.AppendLine();
                sb.AppendLine("- modo: " + cena.CamModo);
                sb.AppendLine("- zoom: " + cena.CamZoom);
                foreach (var ch in cena.CamChaves)
                    sb.AppendLine("- " + ch.Quadro + "q em " + ch.X + " " + ch.Y + (ch.TemZoom ? " zoom " + ch.Zoom : "") + (ch.Easing != null ? " " + ch.Easing : ""));
                foreach (var tr in cena.Trilhas)
                {
                    if (tr.DaLocacao) continue; // regenera da locacao + usa ao reler
                    sb.AppendLine();
                    sb.AppendLine("### Trilha " + tr.Personagem);
                    sb.AppendLine();
                    if (tr.Ancora != null) sb.AppendLine("- ancora: " + tr.Ancora);
                    if (tr.OlhaPara != null) sb.AppendLine("- olha: " + tr.OlhaPara);
                    if (tr.SombraModo != null) sb.AppendLine("- sombra: " + tr.SombraModo);
                    if (tr.Desfoque > 0) sb.AppendLine("- desfoque: " + tr.Desfoque);
                    if (tr.PresoNome != null) sb.AppendLine("- preso: " + tr.PresoNome + "." + tr.PresoAncora + (tr.PresoAtraso > 0 ? " atraso " + tr.PresoAtraso : ""));
                    if (tr.Piscada) sb.AppendLine("- piscada: sim" + (tr.PiscadaSeed != 0 ? " seed " + tr.PiscadaSeed : ""));
                    if (tr.TemHalo) sb.AppendLine("- halo: " + tr.HaloR + " " + tr.HaloG + " " + tr.HaloB + " " + tr.HaloRaio + " " + tr.HaloAlfa + (tr.HaloSeed != 0 ? " seed " + tr.HaloSeed : "")
                        + (tr.HaloAlvoDono != null ? " alvo " + AlvoTexto(tr.HaloAlvoDono, tr.HaloAlvoPose, tr.HaloAlvoSocket) : ""));
                    if (tr.SemChao) sb.AppendLine("- noChao: false");
                    if (tr.Luminoso) sb.AppendLine("- luminoso: sim");
                    if (tr.SuporteTipo != null) sb.AppendLine("- suporte: " + SuporteTexto(tr.SuporteTipo, tr.SuporteRef, tr.SuporteTol));
                    if (tr.SangriaBorda) sb.AppendLine("- sangriaBorda: true");
                    if (tr.AlvoDono != null) sb.AppendLine("- alvo: " + AlvoTexto(tr.AlvoDono, tr.AlvoPose, tr.AlvoSocket));
                    if (tr.PerfilSombra != null) sb.AppendLine("- perfilSombra: " + tr.PerfilSombra);
                    if (tr.MinMovimentoLivre) sb.AppendLine("- minMovimento: livre");
                    foreach (var sub in tr.SubPecas)
                    {
                        if (sub.OscilaCentigraus > 0)
                            sb.AppendLine("- subPeca " + sub.Nome + ": oscila " + Texto.FormatarRotacao(sub.OscilaCentigraus)
                                + (sub.TemOscilaSeed ? " seed " + sub.OscilaSeed : "") + " ciclo " + sub.OscilaCiclo + "q");
                        foreach (var ch in sub.Chaves) sb.AppendLine("- subPeca " + sub.Nome + ": " + ChaveTexto(ch));
                    }
                    foreach (var ch in tr.Chaves) sb.AppendLine("- " + ChaveTexto(ch));
                }
                foreach (var fa in cena.Falas)
                {
                    sb.AppendLine();
                    sb.AppendLine("### Fala " + fa.Personagem);
                    sb.AppendLine();
                    if (fa.Ref != null) sb.AppendLine("- ref: " + fa.Ref);
                    sb.AppendLine("- inicio: " + fa.Inicio + "q");
                    sb.AppendLine("- quadros: " + fa.Quadros + "q");
                    foreach (var m in fa.Marcas)
                        sb.AppendLine("- boca: " + m.Quadro + "q " + (m.Aberta ? "aberta" : "fechada"));
                }
            }
            return sb.ToString();
        }
        static string SuporteTexto(string tipo, string referencia, int tol)
        {
            if (tipo == "chao") return "chao";
            if (tipo == "movel") return "movel:" + referencia + (tol != 40 ? " tol " + tol : "");
            return "ator:" + referencia;
        }
        static string AlvoTexto(string dono, string pose, string socket)
        {
            return pose != null ? dono + ":" + pose + "." + socket : dono + "." + socket;
        }
        public static string ChaveTexto(ChaveTrilha ch)
        {
            var sb = new StringBuilder();
            sb.Append(ch.Quadro).Append('q');
            if (ch.Pose != null) sb.Append(" pose ").Append(ch.Pose);
            if (ch.TemPos) sb.Append(" em ").Append(ch.X).Append(' ').Append(ch.Y);
            if (ch.TemEscalaX && ch.TemEscalaY)
            {
                sb.Append(" escala ").Append(Texto.FormatarEscala(ch.EscalaX));
                if (ch.EscalaY != ch.EscalaX) sb.Append(' ').Append(Texto.FormatarEscala(ch.EscalaY));
            }
            else if (ch.TemEscalaX) sb.Append(" escala-x ").Append(Texto.FormatarEscala(ch.EscalaX));
            else if (ch.TemEscalaY) sb.Append(" escala-y ").Append(Texto.FormatarEscala(ch.EscalaY));
            if (ch.TemRotacao)
            {
                // giro de rolamento sai equivalente em -360..360: o texto
                // expandido volta a conferir sem a marca interna Rolando
                int rotTexto = ch.Rolando ? ((ch.Rotacao + 18000) % 36000 + 36000) % 36000 - 18000 : ch.Rotacao;
                sb.Append(" rotacao ").Append(Texto.FormatarRotacao(rotTexto));
            }
            if (ch.TemEspelho) sb.Append(ch.Espelho ? " espelho sim" : " espelho nao");
            if (ch.TemOpacidade) sb.Append(" opacidade ").Append(ch.Opacidade);
            if (ch.TemAltura) sb.Append(" altura ").Append(ch.Altura);
            if (ch.Easing != null) sb.Append(' ').Append(ch.Easing);
            return sb.ToString();
        }
    }
}
