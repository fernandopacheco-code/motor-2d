using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

// Motor 2D - PROVA (secao 3 da arquitetura aprovada) + Fase 1 + Props (2026-12-30).
// Um comando le um Markdown, escreve PNG e um MP4 mudo. Sem janela, sem editor.
// O filme e funcao pura do numero do quadro. Render em CPU, um quadro por vez
// na memoria, sequencia PNG antes do MP4.
// Fase 1: zoom com chaves de camera, camera em ones com poses em twos,
// amostragem suave (bilinear) opt-in por cena e objetos (props) com pivo
// livre e rotacao de -360..360. MD sem as sintaxes novas renderiza como antes
// (a unica mudanca intencional: em cena twos com pan, a camera agora se move
// tambem nos quadros impares; o desenho continua segurando 2 quadros).

namespace Motor2D
{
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
        public int Quadro;
        public string Pose;            // null = canal ausente
        public bool TemPos; public int X, Y;
        public bool TemEscalaX; public int EscalaX;   // "escala N" grava X e Y; "escala N M" separa
        public bool TemEscalaY; public int EscalaY;   // marcos depois podem mexer num canal so (escala-x/escala-y)
        public bool TemRotacao; public int Rotacao;
        public bool TemEspelho; public bool Espelho;
        public string Easing;          // null = ausente
    }
    sealed class ChaveCamera { public int Quadro; public int X, Y; public bool TemZoom; public int Zoom; public string Easing; }
    sealed class Camada { public string Nome; public string Caminho; public int Parallax; public bool Espelho; }
    sealed class Trilha { public string Personagem; public string Ancora; public List<ChaveTrilha> Chaves = new List<ChaveTrilha>(); }
    sealed class MarcaBoca { public int Quadro; public bool Aberta; }
    sealed class Fala { public string Personagem; public string Ref; public int Inicio; public int Quadros; public List<MarcaBoca> Marcas = new List<MarcaBoca>(); }
    sealed class Cena
    {
        public int Numero;
        public string Exposicao = "twos";
        public string Amostragem = "vizinho"; // "vizinho" (padrao, bit a bit) ou "suave" (bilinear)
        public int Duracao;
        public string TransicaoTipo = "corte"; public int TransicaoQuadros;
        public List<Camada> Camadas = new List<Camada>();
        public string CamModo = "travada"; public int CamZoom = 1000;
        public List<ChaveCamera> CamChaves = new List<ChaveCamera>();
        public List<Trilha> Trilhas = new List<Trilha>();
        public List<Fala> Falas = new List<Fala>();
    }
    sealed class PoseInfo { public string Nome; public string Arquivo; public int PivoX, PivoY; public Bitmap Img; }
    sealed class Episodio
    {
        public string Diretorio;
        public int Fps = 24, QuadroW = 1080, QuadroH = 1920, QuadrosTotal;
        public List<string> Elenco = new List<string>();
        public List<string> Objetos = new List<string>(); // props: pivo livre, rotacao -360..360, sem fala
        public Dictionary<string, string> Acervo = new Dictionary<string, string>(); // nome -> caminho relativo
        public List<Cena> Cenas = new List<Cena>();
        public Dictionary<string, PoseInfo> Poses = new Dictionary<string, PoseInfo>();
        public Dictionary<string, Bitmap> Bitmaps = new Dictionary<string, Bitmap>(); // caminho absoluto -> bitmap
        public List<string> Erros = new List<string>();
        public List<string> Avisos = new List<string>();
    }

    static class Texto
    {
        public static bool IdValido(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 64) return false;
            if (s[0] < 'a' || s[0] > 'z') return false;
            foreach (char c in s) if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')) return false;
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
        public static readonly HashSet<string> Easings = new HashSet<string> { "corte", "linear", "entrada", "saida", "entrada-saida" };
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
                default: v = dv * n / d; break;
            }
            return a + (int)v;
        }
    }

    // ============================== PARSER + CONFERENCIA ==============================
    static class Carregador
    {
        public static Episodio Carregar(string caminhoMd)
        {
            var ep = new Episodio();
            ep.Diretorio = Path.GetDirectoryName(Path.GetFullPath(caminhoMd));
            string[] linhas = File.ReadAllLines(caminhoMd);
            string secao = null, sub = null;
            Cena cena = null; Trilha trilha = null; Fala fala = null;
            int cenaEsperada = 1;
            for (int li = 0; li < linhas.Length; li++)
            {
                string raw = linhas[li];
                string t = raw.Trim();
                if (t.Length == 0 || t.StartsWith(">")) continue;
                if (t.StartsWith("### "))
                {
                    sub = t.Substring(4).Trim();
                    trilha = null; fala = null;
                    if (cena == null) { ep.Erros.Add("subsecao fora de cena: " + t); continue; }
                    if (sub.StartsWith("Trilha ")) { trilha = new Trilha { Personagem = sub.Substring(7).Trim() }; cena.Trilhas.Add(trilha); }
                    else if (sub.StartsWith("Fala ")) { fala = new Fala { Personagem = sub.Substring(5).Trim() }; cena.Falas.Add(fala); }
                    else if (sub == "Camadas" || sub == "Camera") { }
                    else ep.Erros.Add("subsecao desconhecida: " + t);
                    continue;
                }
                if (t.StartsWith("## "))
                {
                    string nome = t.Substring(3).Trim();
                    sub = null; trilha = null; fala = null; cena = null;
                    if (nome == "Motor" || nome == "Elenco" || nome == "Objetos" || nome == "Acervo") secao = nome;
                    else if (nome.StartsWith("Cena "))
                    {
                        secao = "Cena";
                        cena = new Cena();
                        int num;
                        if (int.TryParse(nome.Substring(5).Trim(), out num)) cena.Numero = num; else cena.Numero = cenaEsperada;
                        cenaEsperada++;
                        ep.Cenas.Add(cena);
                    }
                    else { secao = "?"; ep.Erros.Add("secao desconhecida: " + t); }
                    continue;
                }
                if (t.StartsWith("# ")) continue; // titulo
                if (!t.StartsWith("- ")) { ep.Erros.Add("linha fora da gramatica (linha " + (li + 1) + "): " + t); continue; }
                string corpo = t.Substring(2).Trim();
                try
                {
                    if (secao == "Motor") ParseMotor(ep, corpo);
                    else if (secao == "Elenco") { if (Texto.IdValido(corpo)) ep.Elenco.Add(corpo); else ep.Erros.Add("id de elenco invalido: " + corpo); }
                    else if (secao == "Objetos") { if (Texto.IdValido(corpo)) ep.Objetos.Add(corpo); else ep.Erros.Add("id de objeto invalido: " + corpo); }
                    else if (secao == "Acervo") ParseAcervo(ep, corpo);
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
                catch (Exception ex) { ep.Erros.Add("linha " + (li + 1) + " (" + corpo + "): " + ex.Message); }
            }
            Conferencia(ep);
            return ep;
        }
        static void ParseMotor(Episodio ep, string c)
        {
            if (c.StartsWith("fps:")) ep.Fps = int.Parse(c.Substring(4).Trim());
            else if (c.StartsWith("quadro:")) { var p = c.Substring(7).Trim().Split(' '); ep.QuadroW = int.Parse(p[0]); ep.QuadroH = int.Parse(p[1]); }
            else if (c.StartsWith("quadros:")) ep.QuadrosTotal = int.Parse(c.Substring(8).Trim());
            else if (c.StartsWith("origem:") || c.StartsWith("eixo-y:")) { }
            else throw new Exception("chave de Motor desconhecida");
        }
        static void ParseAcervo(Episodio ep, string c)
        {
            int eq = c.IndexOf('=');
            if (eq < 0) throw new Exception("acervo sem '='");
            string nome = c.Substring(0, eq).Trim(), caminho = c.Substring(eq + 1).Trim();
            if (!Texto.CaminhoValido(caminho)) throw new Exception("caminho invalido no acervo: " + caminho);
            ep.Acervo[nome] = caminho;
        }
        static void ParseCenaProp(Episodio ep, Cena cena, string c)
        {
            if (c.StartsWith("exposicao:")) { cena.Exposicao = c.Substring(10).Trim(); if (cena.Exposicao != "twos" && cena.Exposicao != "fluida") throw new Exception("exposicao invalida"); }
            else if (c.StartsWith("amostragem:")) { cena.Amostragem = c.Substring(11).Trim(); if (cena.Amostragem != "vizinho" && cena.Amostragem != "suave") throw new Exception("amostragem invalida (vizinho ou suave)"); }
            else if (c.StartsWith("duracao:"))
            {
                int q; string err;
                if (!Texto.Duracao(c.Substring(8).Trim(), ep.Fps, out q, out err)) throw new Exception(err);
                cena.Duracao = q;
            }
            else if (c.StartsWith("transicao:"))
            {
                var p = c.Substring(10).Trim().Split(' ');
                cena.TransicaoTipo = p[0];
                if (p[0] == "corte") cena.TransicaoQuadros = 0;
                else if ((p[0] == "fade" || p[0] == "crossfade") && p.Length > 1)
                {
                    int q; string err;
                    if (!Texto.Duracao(p[1], ep.Fps, out q, out err)) throw new Exception(err);
                    cena.TransicaoQuadros = q;
                }
                else throw new Exception("transicao invalida");
            }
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
            // nome: caminho parallax P [espelho sim|nao]
            if (p.Length != 3 && p.Length != 5) throw new Exception("camada mal formada: " + c);
            if (p[1] != "parallax") throw new Exception("camada mal formada: " + c);
            if (!Texto.CaminhoValido(p[0])) throw new Exception("caminho invalido na camada: " + p[0]);
            int par = int.Parse(p[2]);
            if (par < 0 || par > 200) throw new Exception("parallax fora de 0..200");
            bool espelho = false;
            if (p.Length == 5)
            {
                if (p[3] != "espelho" || (p[4] != "sim" && p[4] != "nao")) throw new Exception("camada mal formada: " + c);
                espelho = p[4] == "sim";
            }
            cena.Camadas.Add(new Camada { Nome = nome, Caminho = p[0], Parallax = par, Espelho = espelho });
        }
        static void ParseCamera(Episodio ep, Cena cena, string c)
        {
            if (c.StartsWith("modo:")) { cena.CamModo = c.Substring(5).Trim(); if (cena.CamModo != "travada" && cena.CamModo != "pan" && cena.CamModo != "zoom") throw new Exception("modo de camera invalido"); }
            else if (c.StartsWith("zoom:")) cena.CamZoom = int.Parse(c.Substring(5).Trim());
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
                cena.CamChaves.Add(ch);
            }
        }
        static void ParseTrilha(Episodio ep, Cena cena, Trilha trilha, string c)
        {
            if (c.StartsWith("ancora:")) { trilha.Ancora = c.Substring(7).Trim(); return; }
            var p = c.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int q; string err;
            if (!Texto.Duracao(p[0], ep.Fps, out q, out err)) throw new Exception(err);
            var ch = new ChaveTrilha { Quadro = q };
            int i = 1;
            while (i < p.Length)
            {
                if (p[i] == "pose") { ch.Pose = p[i + 1]; i += 2; }
                else if (p[i] == "em") { ch.TemPos = true; ch.X = int.Parse(p[i + 1]); ch.Y = int.Parse(p[i + 2]); i += 3; }
                else if (p[i] == "escala")
                {
                    // "escala N" uniforme; "escala N M" = X=N, Y=M
                    ch.TemEscalaX = true; ch.EscalaX = int.Parse(p[i + 1]);
                    int v;
                    if (i + 2 < p.Length && int.TryParse(p[i + 2], out v)) { ch.TemEscalaY = true; ch.EscalaY = v; i += 3; }
                    else { ch.TemEscalaY = true; ch.EscalaY = ch.EscalaX; i += 2; }
                }
                else if (p[i] == "escala-x") { ch.TemEscalaX = true; ch.EscalaX = int.Parse(p[i + 1]); i += 2; }
                else if (p[i] == "escala-y") { ch.TemEscalaY = true; ch.EscalaY = int.Parse(p[i + 1]); i += 2; }
                else if (p[i] == "rotacao") { ch.TemRotacao = true; ch.Rotacao = int.Parse(p[i + 1]); i += 2; }
                else if (p[i] == "espelho") { ch.TemEspelho = true; ch.Espelho = p[i + 1] == "sim"; i += 2; }
                else if (Texto.Easings.Contains(p[i])) { ch.Easing = p[i]; i += 1; }
                else throw new Exception("token desconhecido na trilha: " + p[i]);
            }
            trilha.Chaves.Add(ch);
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
                fala.Marcas.Add(new MarcaBoca { Quadro = q, Aberta = p[1] == "aberta" });
            }
            else throw new Exception("linha de fala desconhecida");
        }

        static Bitmap BitmapDe(Episodio ep, string caminhoRel)
        {
            string abs = Path.Combine(ep.Diretorio, caminhoRel.Replace('/', Path.DirectorySeparatorChar));
            Bitmap b;
            if (ep.Bitmaps.TryGetValue(abs, out b)) return b;
            if (!File.Exists(abs)) { ep.Erros.Add("arquivo nao encontrado: " + caminhoRel); return null; }
            try { b = Png.Load(abs); }
            catch (Exception ex) { ep.Erros.Add("PNG nao abre (" + caminhoRel + "): " + ex.Message); return null; }
            ep.Bitmaps[abs] = b;
            return b;
        }
        static void Conferencia(Episodio ep)
        {
            if (ep.Fps <= 0) ep.Erros.Add("fps invalido");
            if (ep.Cenas.Count == 0) { ep.Erros.Add("episodio sem cenas"); return; }
            // total de quadros
            int soma = 0;
            foreach (var c in ep.Cenas) soma += c.Duracao;
            for (int i = 0; i + 1 < ep.Cenas.Count; i++)
                if (ep.Cenas[i].TransicaoTipo == "crossfade") soma -= ep.Cenas[i].TransicaoQuadros;
            if (ep.QuadrosTotal > 0 && soma != ep.QuadrosTotal)
                ep.Erros.Add("quadros do cabecalho (" + ep.QuadrosTotal + ") nao batem com a soma das cenas (" + soma + ")");
            // nome nao pode ser personagem e objeto ao mesmo tempo (a conferencia distingue pelo cadastro)
            foreach (string nome in ep.Objetos)
                if (ep.Elenco.Contains(nome)) ep.Erros.Add("nome no elenco e nos objetos ao mesmo tempo: " + nome);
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
                if (!File.Exists(abs)) { ep.Erros.Add("sidecar ausente: " + rel); continue; }
                try
                {
                    using (var doc = JsonDocument.Parse(File.ReadAllText(abs)))
                    {
                        var root = doc.RootElement;
                        if (root.GetProperty("schema").GetInt32() != 1) ep.Erros.Add("sidecar schema != 1: " + rel);
                        foreach (var ent in root.GetProperty("poses").EnumerateArray())
                        {
                            if (TemPropriedade(ent, "malha")) { ep.Erros.Add("sidecar com malha recusado: " + rel); continue; }
                            string nome = ent.GetProperty("nome").GetString();
                            foreach (string seg in nome.Replace(':', ' ').Replace('-', ' ').Split(' '))
                                if (Texto.Pecas.Contains(seg)) { ep.Erros.Add("nome de peca recusado na importacao: " + nome); }
                            var ret = ent.GetProperty("retangulo");
                            var piv = ent.GetProperty("pivo");
                            var info = new PoseInfo
                            {
                                Nome = nome,
                                PivoX = piv.GetProperty("x").GetInt32(),
                                PivoY = piv.GetProperty("y").GetInt32()
                            };
                            int rw = ret.GetProperty("w").GetInt32(), rh = ret.GetProperty("h").GetInt32();
                            if (info.PivoX < 0 || info.PivoX >= rw || info.PivoY < 0 || info.PivoY >= rh)
                                ep.Erros.Add("pivo fora do retangulo: " + nome);
                            mapa[nome] = info;
                        }
                    }
                }
                catch (Exception ex) { ep.Erros.Add("sidecar ilegivel (" + rel + "): " + ex.Message); }
            }
            // poses do acervo
            foreach (var kv in ep.Acervo)
            {
                string nome = kv.Key;
                int dois = nome.IndexOf(':');
                if (dois < 0) { ep.Erros.Add("nome de acervo sem personagem: " + nome); continue; }
                string person = nome.Substring(0, dois);
                if (!ep.Elenco.Contains(person) && !ep.Objetos.Contains(person)) { ep.Erros.Add("acervo de nome fora do elenco e dos objetos: " + nome); continue; }
                Bitmap img = BitmapDe(ep, kv.Value);
                if (img == null) continue;
                Dictionary<string, PoseInfo> mapa;
                PoseInfo info;
                if (sidecars.TryGetValue(person, out mapa) && mapa.TryGetValue(nome, out info))
                {
                    info.Arquivo = kv.Value; info.Img = img;
                    ep.Poses[nome] = info;
                }
                else ep.Erros.Add("pose sem entrada no sidecar (sem pivo): " + nome);
            }
            // cenas
            foreach (var cena in ep.Cenas) ConferenciaCena(ep, cena);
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
            if (cena.Duracao <= 0) ep.Erros.Add("cena " + cena.Numero + ": duracao invalida");
            if (twos && cena.Duracao % 2 != 0) ep.Erros.Add("cena " + cena.Numero + ": duracao impar em twos");
            if ((cena.TransicaoTipo == "fade" || cena.TransicaoTipo == "crossfade") && (cena.TransicaoQuadros <= 0 || cena.TransicaoQuadros >= cena.Duracao))
                ep.Erros.Add("cena " + cena.Numero + ": transicao invalida");
            if (cena.Camadas.Count == 0) ep.Erros.Add("cena " + cena.Numero + ": sem camadas");
            foreach (var cam in cena.Camadas) BitmapDe(ep, cam.Caminho);
            // zoom: sem chave de zoom vale a regra legada (fixo, 120000 divisivel, caminho inteiro).
            // Com chave de zoom, o zoom anima e qualquer inteiro em 500..2000 vale (o da cena vira o
            // valor herdado pelas chaves sem zoom, tambem em 500..2000).
            bool temChaveZoom = false;
            foreach (var ch in cena.CamChaves) if (ch.TemZoom) temChaveZoom = true;
            if (cena.CamZoom < 500 || cena.CamZoom > 2000 || (!temChaveZoom && 120000 % cena.CamZoom != 0))
                ep.Erros.Add("cena " + cena.Numero + ": zoom invalido (500..2000" + (temChaveZoom ? "" : " e 120000 divisivel") + ")");
            int ant = -1;
            foreach (var ch in cena.CamChaves)
            {
                if (ch.Quadro <= ant) ep.Erros.Add("cena " + cena.Numero + ": chaves de camera fora de ordem");
                ant = ch.Quadro;
                if (ch.TemZoom && (ch.Zoom < 500 || ch.Zoom > 2000)) ep.Erros.Add("cena " + cena.Numero + ": zoom de chave fora de 500..2000");
                if (twos && ch.Quadro % 2 != 0) ep.Erros.Add("cena " + cena.Numero + ": chave de camera em quadro impar (twos)");
                if (twos && ch.Easing != null && ch.Easing != "corte") ep.Erros.Add("cena " + cena.Numero + ": em twos o unico easing de camera e corte");
            }
            if (cena.CamModo != "travada" && (cena.CamChaves.Count == 0 || cena.CamChaves[0].Quadro != 0))
                ep.Erros.Add("cena " + cena.Numero + ": camera sem chave no quadro 0");
            foreach (var tr in cena.Trilhas)
            {
                bool ehObjeto = ep.Objetos.Contains(tr.Personagem) && !ep.Elenco.Contains(tr.Personagem);
                if (!ep.Elenco.Contains(tr.Personagem) && !ep.Objetos.Contains(tr.Personagem)) ep.Erros.Add("cena " + cena.Numero + ": trilha de nome fora do elenco e dos objetos: " + tr.Personagem);
                if (tr.Chaves.Count == 0 || tr.Chaves[0].Quadro != 0) ep.Erros.Add("cena " + cena.Numero + ": trilha sem chave no quadro 0 (" + tr.Personagem + ")");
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
                    if (!tPose) ep.Erros.Add("cena " + cena.Numero + ": trilha sem pose no quadro 0 (" + tr.Personagem + ")");
                    if (!tPos) ep.Erros.Add("cena " + cena.Numero + ": trilha sem posicao no quadro 0 (" + tr.Personagem + ")");
                    if (!tEscX && !tEscY) ep.Erros.Add("cena " + cena.Numero + ": trilha sem escala no quadro 0 (" + tr.Personagem + ")");
                    else if (!tEscX) ep.Erros.Add("cena " + cena.Numero + ": trilha sem escala-x no quadro 0 (" + tr.Personagem + ")");
                    else if (!tEscY) ep.Erros.Add("cena " + cena.Numero + ": trilha sem escala-y no quadro 0 (" + tr.Personagem + ")");
                    if (!tRot) ep.Erros.Add("cena " + cena.Numero + ": trilha sem rotacao no quadro 0 (" + tr.Personagem + ")");
                }
                int a2 = -1;
                foreach (var ch in tr.Chaves)
                {
                    if (ch.Quadro <= a2) ep.Erros.Add("cena " + cena.Numero + ": chaves da trilha fora de ordem");
                    a2 = ch.Quadro;
                    if (twos && ch.Quadro % 2 != 0) ep.Erros.Add("cena " + cena.Numero + ": chave em quadro impar (twos)");
                    if (twos && ch.Easing != null && ch.Easing != "corte") ep.Erros.Add("cena " + cena.Numero + ": em twos o unico easing de transform e corte");
                    if (ch.TemEscalaX && (ch.EscalaX < 25 || ch.EscalaX > 400)) ep.Erros.Add("cena " + cena.Numero + ": escala fora de 25..400");
                    if (ch.TemEscalaY && (ch.EscalaY < 25 || ch.EscalaY > 400)) ep.Erros.Add("cena " + cena.Numero + ": escala fora de 25..400");
                    // personagem: pintura inteira em volta do pivo do pe, -15..15. Objeto: giro livre -360..360.
                    if (ch.TemRotacao && ehObjeto && (ch.Rotacao < -360 || ch.Rotacao > 360)) ep.Erros.Add("cena " + cena.Numero + ": rotacao de objeto fora de -360..360 (" + tr.Personagem + ")");
                    if (ch.TemRotacao && !ehObjeto && (ch.Rotacao < -15 || ch.Rotacao > 15)) ep.Erros.Add("cena " + cena.Numero + ": rotacao de personagem fora de -15..15 (" + tr.Personagem + ")");
                    if (ch.Pose != null && !ep.Acervo.ContainsKey(ch.Pose)) ep.Erros.Add("cena " + cena.Numero + ": pose ausente no acervo: " + ch.Pose);
                }
                // regra do Fernando: personagem nunca espelhado (faixa/relogio/tatuagem trocam de lado).
                // Aviso, nao erro: o roteiro renderiza, mas a conferencia aponta. Prop pode espelhar.
                if (!ehObjeto)
                {
                    bool espelha = false;
                    foreach (var ch in tr.Chaves) if (ch.TemEspelho && ch.Espelho) espelha = true;
                    if (espelha) ep.Avisos.Add("AVISO cena " + cena.Numero + ": personagem " + tr.Personagem + " espelhado (regra: personagem nunca espelhado; prop pode)");
                }
            }
            foreach (var fa in cena.Falas)
            {
                if (ep.Objetos.Contains(fa.Personagem) && !ep.Elenco.Contains(fa.Personagem)) ep.Erros.Add("cena " + cena.Numero + ": fala de objeto (objeto nao fala): " + fa.Personagem);
                else if (!ep.Elenco.Contains(fa.Personagem)) ep.Erros.Add("cena " + cena.Numero + ": fala de pessoa fora do elenco: " + fa.Personagem);
                if (fa.Marcas.Count == 0) ep.Erros.Add("cena " + cena.Numero + ": fala sem marca de boca");
                int a3 = -1; bool temAberta = false, temFechada = false;
                foreach (var m in fa.Marcas)
                {
                    if (m.Quadro <= a3) ep.Erros.Add("cena " + cena.Numero + ": marcas de boca fora de ordem");
                    a3 = m.Quadro;
                    if (twos && m.Quadro % 2 != 0) ep.Erros.Add("cena " + cena.Numero + ": marca de boca em quadro impar (twos)");
                    if (m.Aberta) temAberta = true; else temFechada = true;
                }
                if (temAberta && !ep.Acervo.ContainsKey(fa.Personagem + ":boca-aberta"))
                    ep.Avisos.Add("AVISO cena " + cena.Numero + ": pose " + fa.Personagem + ":boca-aberta ausente no acervo; o corpo continua na pose da trilha");
                if (temFechada && !ep.Acervo.ContainsKey(fa.Personagem + ":boca-fechada"))
                    ep.Avisos.Add("AVISO cena " + cena.Numero + ": pose " + fa.Personagem + ":boca-fechada ausente no acervo; o corpo continua na pose da trilha");
            }
            // Cobertura da camera: a janela lida tem de caber no PNG de cada camada, em todo quadro.
            // Com zoom animado, confere quadro a quadro com o zoom daquele quadro (o zoom minimo do
            // trecho e a janela maior; posicoes extremas do pan tambem caem na varredura completa).
            // Vizinho: extensao inteira exata do render. Suave: pegada exata das colunas/linhas com
            // peso nao-zero no bilinear (pode pedir 1px de folga onde o zoom encosta na borda do prato).
            bool suave = cena.Amostragem == "suave";
            for (int f = 0; f < cena.Duracao; f++)
            {
                int cx = Avaliador.CamX(cena, f), cy = Avaliador.CamY(cena, f);
                int zoom = Avaliador.ZoomEm(cena, f);
                foreach (var cam in cena.Camadas)
                {
                    Bitmap b = BitmapDe(ep, cam.Caminho);
                    if (b == null) continue;
                    int qx0 = cx * cam.Parallax / 100, qy0 = cy * cam.Parallax / 100;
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
                    }
                    if (minX < 0 || minY < 0 || maxX > b.W - 1 || maxY > b.H - 1)
                    {
                        ep.Erros.Add("cena " + cena.Numero + ": janela da camera sai do bitmap da camada " + cam.Nome + " no quadro " + f);
                        f = cena.Duracao; break;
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
            return Segmento(c, f, k => k.TemZoom ? k.Zoom : c.CamZoom);
        }

        sealed class Canal
        {
            public Func<ChaveTrilha, bool> Tem;
            public Func<ChaveTrilha, int> Val;
        }
        static int EvalCanal(Trilha tr, int f, Canal canal, bool twos)
        {
            int idx = -1;
            for (int i = 0; i < tr.Chaves.Count; i++) if (tr.Chaves[i].Quadro <= f && canal.Tem(tr.Chaves[i])) idx = i;
            if (idx < 0) throw new Exception("canal sem chave inicial na trilha de " + tr.Personagem);
            var a = tr.Chaves[idx];
            int prox = -1;
            for (int i = idx + 1; i < tr.Chaves.Count; i++) if (canal.Tem(tr.Chaves[i])) { prox = i; break; }
            if (prox < 0) return canal.Val(a);
            var b = tr.Chaves[prox];
            int fEff = twos ? f - (f % 2) : f;
            string easing = a.Easing;
            if (easing == null) { for (int i = idx; i >= 0; i--) if (tr.Chaves[i].Easing != null) { easing = tr.Chaves[i].Easing; break; } }
            if (easing == null) easing = "corte";
            return Texto.Interp(canal.Val(a), canal.Val(b), fEff - a.Quadro, b.Quadro - a.Quadro, easing, !twos);
        }
        static readonly Canal CanalX = new Canal { Tem = k => k.TemPos, Val = k => k.X };
        static readonly Canal CanalY = new Canal { Tem = k => k.TemPos, Val = k => k.Y };
        static readonly Canal CanalEscX = new Canal { Tem = k => k.TemEscalaX, Val = k => k.EscalaX };
        static readonly Canal CanalEscY = new Canal { Tem = k => k.TemEscalaY, Val = k => k.EscalaY };
        static readonly Canal CanalRot = new Canal { Tem = k => k.TemRotacao, Val = k => k.Rotacao };
        public static string PoseEm(Trilha tr, int f)
        {
            string pose = null;
            foreach (var ch in tr.Chaves) if (ch.Quadro <= f && ch.Pose != null) pose = ch.Pose;
            return pose;
        }
        public static bool EspelhoEm(Trilha tr, int f)
        {
            bool v = false;
            foreach (var ch in tr.Chaves) if (ch.Quadro <= f && ch.TemEspelho) v = ch.Espelho;
            return v;
        }
        public static void TransformEm(Trilha tr, int f, bool twos, out int x, out int y, out int escX, out int escY, out int rot, out bool esp)
        {
            x = EvalCanal(tr, f, CanalX, twos);
            y = EvalCanal(tr, f, CanalY, twos);
            escX = EvalCanal(tr, f, CanalEscX, twos);
            escY = EvalCanal(tr, f, CanalEscY, twos);
            rot = EvalCanal(tr, f, CanalRot, twos);
            esp = EspelhoEm(tr, f);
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
                string quer = tr.Personagem + (aberta.Value ? ":boca-aberta" : ":boca-fechada");
                if (ep.Poses.ContainsKey(quer)) pose = quer;
            }
            return pose;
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
        static void AmostraSuave(Bitmap src, int i0, int j0, int fx, int fy, out byte r, out byte g, out byte b, out byte a)
        {
            int wx0 = 256 - fx, wy0 = 256 - fy;
            long pr = 0, pg = 0, pb = 0, pa = 0;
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

        public static Bitmap RenderCena(Episodio ep, int cenaIdx, int f, int outW, int outH)
        {
            var cena = ep.Cenas[cenaIdx];
            var bmp = new Bitmap(outW, outH);
            int camX = Avaliador.CamX(cena, f), camY = Avaliador.CamY(cena, f);
            int zoom = Avaliador.ZoomEm(cena, f);
            bool suave = cena.Amostragem == "suave";
            // Caminho inteiro legado: vizinho + zoom divisor de 120000 renderiza bit a bit como
            // antes da Fase 1 (k inteiro). Fora disso, formulas gerais pelo zoom.
            int kInteiro = (!suave && 120000 % zoom == 0) ? 120000 / zoom : 0;
            foreach (var cam in cena.Camadas) if (cam.Nome != "frente") DesenhaCamada(ep, bmp, cam, camX, camY, zoom, kInteiro, suave, outW, outH);
            bool twos = cena.Exposicao == "twos";
            foreach (var tr in cena.Trilhas)
            {
                string poseNome = Avaliador.PoseEfetiva(ep, cena, tr, f);
                if (poseNome == null) continue;
                PoseInfo info;
                if (!ep.Poses.TryGetValue(poseNome, out info) || info.Img == null) continue;
                int x, y, escX, escY, rot; bool esp;
                Avaliador.TransformEm(tr, f, twos, out x, out y, out escX, out escY, out rot, out esp);
                // a camera vale para o personagem/objeto como vale para as camadas (plano de
                // parallax 100): posicao e escala passam pelo mesmo zoom da janela lida
                int wx, wy; double escZX, escZY;
                if (kInteiro > 0)
                {
                    wx = (int)Math.Round((x - camX) * 120.0 / kInteiro); wy = (int)Math.Round((y - camY) * 120.0 / kInteiro);
                    escZX = escX * 120.0 / kInteiro; escZY = escY * 120.0 / kInteiro;
                }
                else
                {
                    wx = (int)Math.Round((x - camX) * (double)zoom / 1000.0); wy = (int)Math.Round((y - camY) * (double)zoom / 1000.0);
                    escZX = escX * (double)zoom / 1000.0; escZY = escY * (double)zoom / 1000.0;
                }
                DesenhaPersonagem(ep, bmp, info, wx, wy, escZX, escZY, rot, esp, suave, outW, outH);
            }
            foreach (var cam in cena.Camadas) if (cam.Nome == "frente") DesenhaCamada(ep, bmp, cam, camX, camY, zoom, kInteiro, suave, outW, outH);
            return bmp;
        }
        static void DesenhaCamada(Episodio ep, Bitmap dst, Camada cam, int camX, int camY, int zoom, int kInteiro, bool suave, int outW, int outH)
        {
            string abs = Path.Combine(ep.Diretorio, cam.Caminho.Replace('/', Path.DirectorySeparatorChar));
            Bitmap src;
            if (!ep.Bitmaps.TryGetValue(abs, out src) || src == null) return;
            int offX = camX * cam.Parallax / 100, offY = camY * cam.Parallax / 100;
            if (!suave)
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
                        dst.Over(u, v, src, qx, qy);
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
                    dst.OverAmostra(u, v, r, g, b, a);
                }
        }
        // Escala X/Y separadas: a pintura e escalada nos eixos dela e depois girada em volta
        // do pivo (respiracao/squash ancorados no pe). Com escX == escY vale a formula antiga,
        // bit a bit.
        static void DesenhaPersonagem(Episodio ep, Bitmap dst, PoseInfo info, int spx, int spy, double escX, double escY, int rot, bool esp, bool suave, int outW, int outH)
        {
            var src = info.Img;
            int pvx = info.PivoX, pvy = info.PivoY;
            bool uniforme = escX == escY;
            // caixa da pintura no espaco mestre (1080x1920 do cabecalho)
            double cos = Math.Cos(rot * Math.PI / 180.0), sin = Math.Sin(rot * Math.PI / 180.0);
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
            // margem da caixa: no suave a pegada bilinear passa meio pixel da fonte alem da borda
            int margem = suave ? 2 + (int)Math.Ceiling(Math.Max(escX, escY) / 100.0) : 1;
            int mX0 = (int)Math.Floor(spx + minX) - margem, mX1 = (int)Math.Ceiling(spx + maxX) + margem;
            int mY0 = (int)Math.Floor(spy + minY) - margem, mY1 = (int)Math.Ceiling(spy + maxY) + margem;
            int u0 = Math.Max(0, mX0 * outW / ep.QuadroW - 1), u1 = Math.Min(outW - 1, mX1 * outW / ep.QuadroW + 1);
            int v0 = Math.Max(0, mY0 * outH / ep.QuadroH - 1), v1 = Math.Min(outH - 1, mY1 * outH / ep.QuadroH + 1);
            bool identidade = escX == 100.0 && escY == 100.0 && rot == 0 && !esp;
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
                    if (!suave)
                    {
                        int sx = (int)Math.Floor(amx + 0.5), sy = (int)Math.Floor(amy + 0.5);
                        if (sx < 0 || sy < 0 || sx >= src.W || sy >= src.H) continue;
                        dst.Over(u, v, src, sx, sy);
                    }
                    else
                    {
                        int i0, fx, j0, fy;
                        Frac256(amx, out i0, out fx);
                        Frac256(amy, out j0, out fy);
                        byte r, g, b, a;
                        AmostraSuave(src, i0, j0, fx, fy, out r, out g, out b, out a);
                        dst.OverAmostra(u, v, r, g, b, a);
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
        public static string Aplicar()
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
                var cpu = new JOBOBJECT_CPU_RATE_CONTROL_INFORMATION { ControlFlags = 0x00000001 | 0x00000004 /*ENABLE|HARD_CAP*/, CpuRate = 50 * 100 };
                int len2 = Marshal.SizeOf(cpu);
                IntPtr p2 = Marshal.AllocHGlobal(len2);
                Marshal.StructureToPtr(cpu, p2, false);
                bool okCpu = SetInformationJobObject(job, 15 /*CpuRateControlInformation*/, p2, (uint)len2);
                Marshal.FreeHGlobal(p2);
                bool okAssign = AssignProcessToJobObject(job, Process.GetCurrentProcess().Handle);
                notas.Add("jobObject(killOnClose+mem2048MB=" + okExt + ", cpu50%=" + okCpu + ", atribuido=" + okAssign + ")");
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
                Add(File.ReadAllBytes(caminhoMd));
                var caminhos = new SortedSet<string>();
                foreach (var kv in ep.Acervo) caminhos.Add(kv.Value);
                foreach (var c in ep.Cenas) foreach (var cam in c.Camadas) caminhos.Add(cam.Caminho);
                foreach (string rel in caminhos)
                {
                    string abs = Path.Combine(ep.Diretorio, rel.Replace('/', Path.DirectorySeparatorChar));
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
        // retorno: 0 ok, 2 conferencia, 3 interrompido sem --retomar, 4 encode
        public static int Executar(string caminhoMd, string saida, int largura, int altura, bool retomar, int atrasoMs, int crf)
        {
            var ep = Carregador.Carregar(caminhoMd);
            foreach (string a in ep.Avisos) Console.WriteLine(a);
            if (ep.Erros.Count > 0)
            {
                foreach (string e in ep.Erros) Console.WriteLine("ERRO: " + e);
                return 2;
            }
            string limites = Limites.Aplicar();
            Console.WriteLine("LIMITES: " + limites);
            var plano = Plano.MontarComTransicoes(ep);
            string hash = HashDoEpisodio(ep, caminhoMd);
            Directory.CreateDirectory(saida);
            string dirQuadros = Path.Combine(saida, "quadros");
            Directory.CreateDirectory(dirQuadros);
            var anterior = LerEstado(saida);
            int comecarDe = 0;
            if (anterior != null && anterior.estado == "aguardando_revisao" && anterior.hash == hash && anterior.largura == largura && anterior.altura == altura && anterior.crf == crf && File.Exists(Path.Combine(saida, "cena.mp4")))
            {
                Console.WriteLine("JA_PRONTO: take completo com o mesmo hash");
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
            var estado = new Estado { estado = "renderizando", hash = hash, quadrosTotal = plano.Count, largura = largura, altura = altura, crf = crf };
            SalvarEstado(saida, estado);
            for (int i = comecarDe; i < plano.Count; i++)
            {
                var bmp = Compositor.RenderItem(ep, plano[i], largura, altura);
                byte[] bytes = Png.Encode(bmp);
                string parcial = Path.Combine(dirQuadros, (i + 1).ToString("D6") + ".png.partial");
                string final = Path.Combine(dirQuadros, (i + 1).ToString("D6") + ".png");
                File.WriteAllBytes(parcial, bytes);
                // confere IHDR e IEND antes de renomear
                var tipos = Png.ChunkTypes(bytes);
                if (tipos.Count < 2 || tipos[0] != "IHDR" || tipos[tipos.Count - 1] != "IEND") throw new Exception("PNG gerado sem IHDR/IEND no quadro " + (i + 1));
                if (File.Exists(final)) File.Delete(final);
                File.Move(parcial, final);
                if (atrasoMs > 0) Thread.Sleep(atrasoMs);
            }
            string ffmpeg = Ferramentas.Achar("ffmpeg");
            string ffprobe = Ferramentas.Achar("ffprobe");
            if (ffmpeg == null || ffprobe == null) { Console.WriteLine("ERRO: ffmpeg/ffprobe nao encontrados"); return 4; }
            string mp4Parcial = Path.Combine(saida, "cena.mp4.partial");
            if (File.Exists(mp4Parcial)) File.Delete(mp4Parcial);
            // CRF 0 = take sem perda de verdade: H.264 RGB (libx264rgb), sem conversao pra YUV e sem
            // subamostragem de croma. Em yuv420p nem o CRF 0 devolve o pixel original (medido: 0/48),
            // e o criterio 9 da prova exige o quadro decodificado igual ao PNG.
            string args;
            if (crf == 0)
                args = "-hide_banner -loglevel error -framerate " + ep.Fps + " -start_number 1 -i \"" + Path.Combine(dirQuadros, "%06d.png") + "\" -frames:v " + plano.Count +
                    " -c:v libx264rgb -preset veryfast -crf 0 -an -threads 4 -g 48 -movflags +faststart -f mp4 \"" + mp4Parcial + "\"";
            else
                args = "-hide_banner -loglevel error -framerate " + ep.Fps + " -start_number 1 -i \"" + Path.Combine(dirQuadros, "%06d.png") + "\" -frames:v " + plano.Count +
                    " -c:v libx264 -preset veryfast -crf " + crf + " -pix_fmt yuv420p -profile:v high -level 4.1 -an -threads 4 -g 48 -movflags +faststart" +
                    " -color_primaries bt709 -color_trc bt709 -colorspace bt709 -f mp4 \"" + mp4Parcial + "\"";
            string saidaFf;
            int cod = Ferramentas.Rodar(ffmpeg, args, out saidaFf);
            if (cod != 0) { Console.WriteLine("ERRO ffmpeg: " + saidaFf); return 4; }
            // ffprobe: confere dimensoes, fps, quadros e ausencia de audio
            string argsP = "-v error -count_frames -show_entries stream=codec_type,width,height,r_frame_rate,nb_read_frames -of json \"" + mp4Parcial + "\"";
            string saidaP;
            cod = Ferramentas.Rodar(ffprobe, argsP, out saidaP);
            if (cod != 0) { Console.WriteLine("ERRO ffprobe: " + saidaP); return 4; }
            try
            {
                using (var doc = JsonDocument.Parse(saidaP))
                {
                    int videos = 0, audios = 0;
                    foreach (var st in doc.RootElement.GetProperty("streams").EnumerateArray())
                    {
                        string tipo = st.GetProperty("codec_type").GetString();
                        if (tipo == "audio") audios++;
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
                    if (videos != 1 || audios != 0) { Console.WriteLine("ERRO ffprobe: videos=" + videos + " audios=" + audios); return 4; }
                }
            }
            catch (Exception ex) { Console.WriteLine("ERRO ffprobe (leitura): " + ex.Message + " | " + saidaP); return 4; }
            string mp4Final = Path.Combine(saida, "cena.mp4");
            if (File.Exists(mp4Final)) File.Delete(mp4Final);
            File.Move(mp4Parcial, mp4Final);
            estado.estado = "aguardando_revisao";
            SalvarEstado(saida, estado);
            Console.WriteLine("RENDER_OK quadros=" + plano.Count + " mp4=" + mp4Final);
            return 0;
        }
    }
}
