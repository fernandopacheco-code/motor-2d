using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Motor2D
{
    // Extrator de folha de poses (Etapa 4, passo 1 / A2 da auditoria).
    //
    // Consolida o essencial do pipeline que vivia em scripts Python soltos:
    // mascara por distancia de cor do fundo (ou mascara externa, ex. BiRefNet),
    // sementes por componentes da faixa superior, atribuicao por watershed
    // sobre a distancia ao fundo, alfa suave pela distancia interna, padding
    // declarado e sidecar com retangulo da figura, pivo, pad e hash do PNG.
    //
    // Convencao do sidecar gerado aqui:
    // - retangulo = caixa da FIGURA na folha, sem padding;
    // - PNG da pose = retangulo + 2*pad em cada dimensao;
    // - pivo = coordenadas dentro do PNG da pose (padding incluido);
    // - hashPng = SHA-256 dos bytes do PNG gravado.
    sealed class ResultadoExtracao
    {
        public string Nome;
        public Bitmap Img;
        public int RetX, RetY, RetW, RetH;
        public int PivoX, PivoY;
        public int Pad;
        public string HashPng;
        public int VeuRemovido;      // --sem-sombra: px de alfa <=80 zerados na origem
        public int FurosRestaurados; // buraco interno novo tapado por difusao dos vizinhos
    }

    static class Extrator
    {
        public const int PadPadrao = 6;

        sealed class Componente
        {
            public bool[] Mascara;
            public double CentroX;
            public int Area;
            public int Largura;
        }

        // Checagem das 4 bordas direto na folha bruta (Bloco 4 / A2-A3): figura
        // encostando em qualquer borda provavelmente nasceu cortada na geracao;
        // o padding do recorte esconderia o corte das travas posteriores.
        // Devolve contagem de px de figura por borda [topo, base, esquerda, direita].
        public static int[] BordasTocadas(Bitmap folha, Bitmap mascaraExterna = null, bool recorteCor = false)
        {
            bool[] m = mascaraExterna != null ? MascaraExterna(folha, mascaraExterna) : MascaraBase(folha, recorteCor);
            if (recorteCor && mascaraExterna != null) AplicarRecorteCor(m, folha);
            int w = folha.W, h = folha.H;
            var contagem = new int[4];
            for (int x = 0; x < w; x++)
            {
                if (m[x]) contagem[0]++;
                if (m[(h - 1) * w + x]) contagem[1]++;
            }
            for (int y = 0; y < h; y++)
            {
                if (m[y * w]) contagem[2]++;
                if (m[y * w + w - 1]) contagem[3]++;
            }
            return contagem;
        }
        public static readonly string[] NomesBorda = { "topo", "base", "esquerda", "direita" };

        public static List<ResultadoExtracao> Extrair(Bitmap folha, string personagem, IList<string> codigos, int pad, Bitmap mascaraExterna = null, bool permitirBorda = false, bool semSombra = false, bool recorteCor = false)
        {
            if (folha == null) throw new ArgumentException("folha nula");
            if (codigos == null || codigos.Count == 0) throw new ArgumentException("nenhuma pose pedida");
            if (pad < 0 || pad > 64) throw new ArgumentException("pad fora de 0..64: " + pad);
            bool[] mascara = mascaraExterna != null ? MascaraExterna(folha, mascaraExterna) : MascaraBase(folha, recorteCor);
            if (recorteCor && mascaraExterna != null) AplicarRecorteCor(mascara, folha);
            if (!permitirBorda)
            {
                int[] bordas = BordasTocadas(folha, mascaraExterna, recorteCor);
                var tocadas = new List<string>();
                for (int i = 0; i < 4; i++) if (bordas[i] > 0) tocadas.Add(NomesBorda[i] + " (" + bordas[i] + "px)");
                if (tocadas.Count > 0)
                    throw new Exception("figura encostando na borda da folha bruta: " + string.Join(", ", tocadas) +
                        " - ingestao recusada (geracao provavelmente cortou a figura; regenere com margem ou use --permitir-borda assumindo o corte)");
            }
            var sementes = ComponentesFaixa(mascara, folha.W, folha.H, codigos.Count);
            if (sementes.Count == 0) throw new Exception("nenhuma figura encontrada na folha");
            var regioes = Atribuir(mascara, folha.W, folha.H, sementes);
            if (regioes.Count < codigos.Count) regioes = DividirSeFaltar(regioes, folha.W, folha.H, codigos.Count);
            if (regioes.Count != codigos.Count)
                throw new Exception("esperadas " + codigos.Count + " figuras, encontradas " + regioes.Count);
            regioes.Sort((a, b) => CentroX(a, folha.W).CompareTo(CentroX(b, folha.W)));
            var saida = new List<ResultadoExtracao>();
            for (int i = 0; i < codigos.Count; i++)
                saida.Add(Recortar(folha, regioes[i], personagem + ":" + codigos[i], pad, semSombra, recorteCor));
            return saida;
        }

        // ---------- mascara ----------
        static bool[] MascaraExterna(Bitmap folha, Bitmap mascara)
        {
            if (mascara.W != folha.W || mascara.H != folha.H)
                throw new ArgumentException("mascara externa com dimensoes diferentes da folha");
            bool alfaUtil = false;
            for (int i = 3; i < mascara.Px.Length; i += 4) if (mascara.Px[i] < 250) { alfaUtil = true; break; }
            var m = new bool[folha.W * folha.H];
            for (int i = 0; i < m.Length; i++)
            {
                int p = i * 4;
                int v = alfaUtil ? mascara.Px[p + 3] : (mascara.Px[p] + mascara.Px[p + 1] + mascara.Px[p + 2]) / 3;
                m[i] = v >= 128;
            }
            return m;
        }

        // --recorte-cor (opt-in, folha magenta): pixel com excesso de magenta
        // min(R,B)-G acima do limiar e fundo, mesmo cercado pela figura.
        // Sem a flag o caminho padrao nao muda: PreencherBuracos tapa o vao
        // fechado (braco/tronco, entre pernas) e o magenta entra opaco na
        // pose. Nao usar se a pintura tem roxo/rosa saturado legitimo: a cor
        // sozinha nao distingue roupa roxa de franja de fundo magenta.
        const int LimiarMagenta = 60;
        static bool EhMagentaDeFundo(int r, int g, int b) { return Math.Min(r, b) - g > LimiarMagenta; }
        static void AplicarRecorteCor(bool[] m, Bitmap folha)
        {
            for (int i = 0; i < m.Length; i++)
                if (m[i] && EhMagentaDeFundo(folha.Px[i * 4], folha.Px[i * 4 + 1], folha.Px[i * 4 + 2])) m[i] = false;
        }

        static bool[] MascaraBase(Bitmap folha, bool recorteCor = false)
        {
            int w = folha.W, h = folha.H;
            bool alfaUtil = false;
            for (int i = 3; i < folha.Px.Length; i += 4) if (folha.Px[i] < 250) { alfaUtil = true; break; }
            var m = new bool[w * h];
            if (alfaUtil)
            {
                for (int i = 0; i < m.Length; i++) m[i] = folha.Px[i * 4 + 3] >= 128;
                if (recorteCor)
                {
                    // vao magenta assado opaco dentro da silhueta sai por cor;
                    // sem PreencherBuracos, que o taparia de novo
                    AplicarRecorteCor(m, folha);
                    return m;
                }
                return PreencherBuracos(m, w, h);
            }
            int s = Math.Max(4, Math.Min(40, Math.Min(w, h) / 4));
            var amostras = new List<int[]>();
            foreach (var canto in new[] { Tuple.Create(0, 0), Tuple.Create(w - s, 0), Tuple.Create(0, h - s), Tuple.Create(w - s, h - s) })
                for (int y = canto.Item2; y < canto.Item2 + s; y++)
                    for (int x = canto.Item1; x < canto.Item1 + s; x++)
                    {
                        int p = folha.Idx(x, y);
                        amostras.Add(new[] { (int)folha.Px[p], (int)folha.Px[p + 1], (int)folha.Px[p + 2] });
                    }
            double br = Mediana(amostras, 0), bg = Mediana(amostras, 1), bb = Mediana(amostras, 2);
            double lumFundo = (br + bg + bb) / 3.0;
            for (int i = 0; i < m.Length; i++)
            {
                int p = i * 4;
                double dr = folha.Px[p] - br, dg = folha.Px[p + 1] - bg, db = folha.Px[p + 2] - bb;
                double dist = Math.Sqrt(dr * dr + dg * dg + db * db);
                double lum = (folha.Px[p] + folha.Px[p + 1] + folha.Px[p + 2]) / 3.0;
                // tunica/la claras quase igualam o fundo bege na cor, mas sao
                // mais brancas: a luminancia tambem separa (licao do recorte v3)
                m[i] = dist > 20 || Math.Abs(lum - lumFundo) > 14;
            }
            if (recorteCor && EhMagentaDeFundo((int)br, (int)bg, (int)bb))
            {
                // fundo magenta confirmado nos cantos: corta por cor e NAO
                // preenche buracos nem fecha 9x9 - os dois tapariam o vao
                // magenta cercado (e o fechamento, vao estreito <9px)
                AplicarRecorteCor(m, folha);
                return m;
            }
            m = PreencherBuracos(m, w, h);
            // fechamento 9x9: tampa mordidas onde a pintura clara encosta no fundo
            m = Erosao(Dilatacao(m, w, h, 4), w, h, 4);
            return m;
        }

        static double Mediana(List<int[]> amostras, int canal)
        {
            var v = new List<int>();
            foreach (var a in amostras) v.Add(a[canal]);
            v.Sort();
            return v[v.Count / 2];
        }

        static bool[] PreencherBuracos(bool[] m, int w, int h)
        {
            var fora = new bool[m.Length];
            var fila = new Queue<int>();
            for (int x = 0; x < w; x++) { TentaFora(m, fora, fila, x); TentaFora(m, fora, fila, (h - 1) * w + x); }
            for (int y = 0; y < h; y++) { TentaFora(m, fora, fila, y * w); TentaFora(m, fora, fila, y * w + w - 1); }
            while (fila.Count > 0)
            {
                int i = fila.Dequeue(); int x = i % w, y = i / w;
                if (x > 0) TentaFora(m, fora, fila, i - 1);
                if (x + 1 < w) TentaFora(m, fora, fila, i + 1);
                if (y > 0) TentaFora(m, fora, fila, i - w);
                if (y + 1 < h) TentaFora(m, fora, fila, i + w);
            }
            var saida = new bool[m.Length];
            for (int i = 0; i < m.Length; i++) saida[i] = m[i] || !fora[i];
            return saida;
        }
        static void TentaFora(bool[] m, bool[] fora, Queue<int> fila, int i)
        {
            if (!m[i] && !fora[i]) { fora[i] = true; fila.Enqueue(i); }
        }

        // morfologia quadrada separavel (linhas depois colunas), raio r
        static bool[] Dilatacao(bool[] m, int w, int h, int r) { return Morfologia(m, w, h, r, true); }
        static bool[] Erosao(bool[] m, int w, int h, int r) { return Morfologia(m, w, h, r, false); }
        static bool[] Morfologia(bool[] m, int w, int h, int r, bool dilatar)
        {
            if (r <= 0) return (bool[])m.Clone();
            var tmp = new bool[m.Length];
            for (int y = 0; y < h; y++)
            {
                int soma = 0;
                for (int x = 0; x < w + r; x++)
                {
                    if (x < w && m[y * w + x]) soma++;
                    if (x - 2 * r - 1 >= 0 && m[y * w + x - 2 * r - 1]) soma--;
                    int cx = x - r;
                    if (cx >= 0 && cx < w) tmp[y * w + cx] = dilatar ? soma > 0 : soma == Math.Min(w, cx + r + 1) - Math.Max(0, cx - r);
                }
            }
            var saida = new bool[m.Length];
            for (int x = 0; x < w; x++)
            {
                int soma = 0;
                for (int y = 0; y < h + r; y++)
                {
                    if (y < h && tmp[y * w + x]) soma++;
                    if (y - 2 * r - 1 >= 0 && tmp[(y - 2 * r - 1) * w + x]) soma--;
                    int cy = y - r;
                    if (cy >= 0 && cy < h) saida[cy * w + x] = dilatar ? soma > 0 : soma == Math.Min(h, cy + r + 1) - Math.Max(0, cy - r);
                }
            }
            return saida;
        }

        // ---------- sementes e atribuicao ----------
        static List<Componente> ComponentesFaixa(bool[] m, int w, int h, int esperado)
        {
            var comps = Componentes(m, w, h, 2, 600);
            if (comps.Count == 0) comps = Componentes(m, w, h, 0, 50);
            double larguraRef = (double)w / Math.Max(esperado, 1);
            int guarda = 0;
            while (guarda++ < 6)
            {
                Componente largo = null;
                foreach (var c in comps) if (c.Largura > 1.45 * larguraRef && (largo == null || c.Largura > largo.Largura)) largo = c;
                if (largo == null || comps.Count > esperado + 1) break;
                int corte = ValeVertical(largo.Mascara, w, h);
                var esq = new bool[m.Length]; var dir = new bool[m.Length];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (largo.Mascara[y * w + x]) { if (x < corte) esq[y * w + x] = true; else dir[y * w + x] = true; }
                comps.Remove(largo);
                foreach (var parte in new[] { esq, dir })
                {
                    var c = NovoComponente(parte, w, h);
                    if (c.Area >= 300) comps.Add(c);
                }
                comps.Sort((a, b) => a.CentroX.CompareTo(b.CentroX));
            }
            while (comps.Count > esperado)
            {
                int iMin = 0;
                for (int i = 1; i < comps.Count; i++) if (comps[i].Area < comps[iMin].Area) iMin = i;
                var alvo = comps[iMin]; comps.RemoveAt(iMin);
                int jMin = 0; double dMin = double.MaxValue;
                for (int j = 0; j < comps.Count; j++)
                {
                    double d = Math.Abs(comps[j].CentroX - alvo.CentroX);
                    if (d < dMin) { dMin = d; jMin = j; }
                }
                for (int i = 0; i < m.Length; i++) comps[jMin].Mascara[i] |= alvo.Mascara[i];
                comps[jMin] = NovoComponente(comps[jMin].Mascara, w, h);
                comps.Sort((a, b) => a.CentroX.CompareTo(b.CentroX));
            }
            return comps;
        }

        static List<Componente> Componentes(bool[] m, int w, int h, int erosao, int areaMin)
        {
            var faixa = new bool[m.Length];
            int limite = (int)(h * 0.58);
            for (int y = 0; y < limite; y++) Array.Copy(m, y * w, faixa, y * w, w);
            if (erosao > 0) faixa = Erosao(faixa, w, h, erosao);
            var rotulo = new int[m.Length];
            var comps = new List<Componente>();
            var fila = new Queue<int>();
            for (int inicio = 0; inicio < faixa.Length; inicio++)
            {
                if (!faixa[inicio] || rotulo[inicio] != 0) continue;
                int id = comps.Count + 1;
                var mascara = new bool[m.Length];
                rotulo[inicio] = id; fila.Enqueue(inicio);
                while (fila.Count > 0)
                {
                    int i = fila.Dequeue(); mascara[i] = true;
                    int x = i % w, y = i / w;
                    if (x > 0 && faixa[i - 1] && rotulo[i - 1] == 0) { rotulo[i - 1] = id; fila.Enqueue(i - 1); }
                    if (x + 1 < w && faixa[i + 1] && rotulo[i + 1] == 0) { rotulo[i + 1] = id; fila.Enqueue(i + 1); }
                    if (y > 0 && faixa[i - w] && rotulo[i - w] == 0) { rotulo[i - w] = id; fila.Enqueue(i - w); }
                    if (y + 1 < h && faixa[i + w] && rotulo[i + w] == 0) { rotulo[i + w] = id; fila.Enqueue(i + w); }
                }
                var c = NovoComponente(mascara, w, h);
                if (c.Area >= areaMin) comps.Add(c);
            }
            comps.Sort((a, b) => a.CentroX.CompareTo(b.CentroX));
            return comps;
        }

        static Componente NovoComponente(bool[] mascara, int w, int h)
        {
            long somaX = 0; int area = 0, minX = w, maxX = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (mascara[y * w + x]) { area++; somaX += x; if (x < minX) minX = x; if (x > maxX) maxX = x; }
            return new Componente
            {
                Mascara = mascara,
                Area = area,
                CentroX = area > 0 ? (double)somaX / area : 0,
                Largura = maxX >= minX ? maxX - minX + 1 : 0
            };
        }

        static int ValeVertical(bool[] m, int w, int h)
        {
            var proj = new int[w];
            int minX = w, maxX = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (m[y * w + x]) { proj[x]++; if (x < minX) minX = x; if (x > maxX) maxX = x; }
            int a = minX + (int)(0.3 * (maxX - minX)), b = minX + (int)(0.7 * (maxX - minX));
            int corte = a;
            for (int x = a; x < b; x++) if (proj[x] < proj[corte]) corte = x;
            return corte;
        }

        static List<bool[]> Atribuir(bool[] m, int w, int h, List<Componente> sementes)
        {
            // watershed por prioridade: interior da figura (distancia alta ao
            // fundo) expande primeiro; pontes estreitas entre figuras decidem
            // por ultimo, como no watershed sobre -EDT do script original
            double[] edt = DistanciaAoFundo(m, w, h);
            var rotulo = new int[m.Length];
            var fila = new PriorityQueue<int, double>();
            for (int s = 0; s < sementes.Count; s++)
                for (int i = 0; i < m.Length; i++)
                    if (sementes[s].Mascara[i] && rotulo[i] == 0)
                    {
                        rotulo[i] = s + 1;
                        fila.Enqueue(i, -edt[i]);
                    }
            while (fila.Count > 0)
            {
                int i = fila.Dequeue();
                int x = i % w, y = i / w;
                foreach (int j in Vizinhos(i, x, y, w, h))
                    if (m[j] && rotulo[j] == 0)
                    {
                        rotulo[j] = rotulo[i];
                        fila.Enqueue(j, -edt[j]);
                    }
            }
            var regioes = new List<bool[]>();
            for (int s = 0; s < sementes.Count; s++)
            {
                var r = new bool[m.Length];
                for (int i = 0; i < m.Length; i++) r[i] = rotulo[i] == s + 1;
                regioes.Add(r);
            }
            return regioes;
        }

        static IEnumerable<int> Vizinhos(int i, int x, int y, int w, int h)
        {
            if (x > 0) yield return i - 1;
            if (x + 1 < w) yield return i + 1;
            if (y > 0) yield return i - w;
            if (y + 1 < h) yield return i + w;
        }

        static List<bool[]> DividirSeFaltar(List<bool[]> regioes, int w, int h, int esperado)
        {
            while (regioes.Count < esperado)
            {
                int alvo = 0, maior = -1;
                for (int i = 0; i < regioes.Count; i++)
                {
                    int larg = NovoComponente(regioes[i], w, h).Largura;
                    if (larg > maior) { maior = larg; alvo = i; }
                }
                int corte = ValeVertical(regioes[alvo], w, h);
                var esq = new bool[w * h]; var dir = new bool[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (regioes[alvo][y * w + x]) { if (x < corte) esq[y * w + x] = true; else dir[y * w + x] = true; }
                regioes[alvo] = esq;
                regioes.Add(dir);
            }
            return regioes;
        }

        static double CentroX(bool[] m, int w)
        {
            long soma = 0; int area = 0;
            for (int i = 0; i < m.Length; i++) if (m[i]) { soma += i % w; area++; }
            return area > 0 ? (double)soma / area : 0;
        }

        // EDT exata (Felzenszwalb) da distancia ao pixel falso mais proximo
        static double[] DistanciaAoFundo(bool[] m, int w, int h)
        {
            const double INF = 1e12;
            var d = new double[m.Length];
            for (int i = 0; i < m.Length; i++) d[i] = m[i] ? INF : 0;
            var f = new double[Math.Max(w, h)];
            var tmp = new double[Math.Max(w, h)];
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++) f[y] = d[y * w + x];
                Edt1D(f, tmp, h);
                for (int y = 0; y < h; y++) d[y * w + x] = tmp[y];
            }
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++) f[x] = d[y * w + x];
                Edt1D(f, tmp, w);
                for (int x = 0; x < w; x++) d[y * w + x] = Math.Sqrt(tmp[x]);
            }
            return d;
        }
        static void Edt1D(double[] f, double[] d, int n)
        {
            var v = new int[n];
            var z = new double[n + 1];
            int k = 0;
            v[0] = 0; z[0] = double.NegativeInfinity; z[1] = double.PositiveInfinity;
            for (int q = 1; q < n; q++)
            {
                double s = ((f[q] + (double)q * q) - (f[v[k]] + (double)v[k] * v[k])) / (2.0 * q - 2.0 * v[k]);
                while (s <= z[k])
                {
                    k--;
                    s = ((f[q] + (double)q * q) - (f[v[k]] + (double)v[k] * v[k])) / (2.0 * q - 2.0 * v[k]);
                }
                k++; v[k] = q; z[k] = s; z[k + 1] = double.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[k + 1] < q) k++;
                double dx = q - v[k];
                d[q] = dx * dx + f[v[k]];
            }
        }

        // ---------- recorte ----------
        static ResultadoExtracao Recortar(Bitmap folha, bool[] regiao, string nome, int pad, bool semSombra = false, bool recorteCor = false)
        {
            int w = folha.W, h = folha.H;
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (regiao[y * w + x])
                    {
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
            if (maxX < 0) throw new Exception("regiao vazia para " + nome);
            int retW = maxX - minX + 1, retH = maxY - minY + 1;
            // alfa pela distancia interna (nunca pela distancia de cor: o
            // claro da la/tunica ficaria translucido)
            var sub = new bool[(retW + 2) * (retH + 2)];
            for (int y = 0; y < retH; y++)
                for (int x = 0; x < retW; x++)
                    sub[(y + 1) * (retW + 2) + x + 1] = regiao[(minY + y) * w + minX + x];
            double[] edt = DistanciaAoFundo(sub, retW + 2, retH + 2);
            var alfa = new byte[retW * retH];
            for (int y = 0; y < retH; y++)
                for (int x = 0; x < retW; x++)
                {
                    double a = Math.Min(1.0, edt[(y + 1) * (retW + 2) + x + 1] / 2.0) * 255.0;
                    alfa[y * retW + x] = a < 10 ? (byte)0 : (byte)Math.Round(a);
                }
            alfa = ManterComponentesRelevantes(alfa, retW, retH);
            // --recorte-cor: sem PreencherEntalhes, que taparia vao magenta
            // estreito cercado de opaco devolvendo alfa 255 com RGB magenta
            if (!recorteCor) alfa = PreencherEntalhes(alfa, retW, retH);
            // --sem-sombra: remove a sombra assada na origem (veu de alfa <=80,
            // o mesmo que o modo procedural apaga em cena - mas aqui nao some
            // veu legitimo da pintura em silencio: a contagem e reportada).
            int veuRemovido = 0;
            if (semSombra)
                for (int i = 0; i < alfa.Length; i++)
                    if (alfa[i] > 0 && alfa[i] <= 80) { alfa[i] = 0; veuRemovido++; }
            var img = new Bitmap(retW + 2 * pad, retH + 2 * pad);
            for (int y = 0; y < retH; y++)
                for (int x = 0; x < retW; x++)
                {
                    int si = folha.Idx(minX + x, minY + y);
                    int di = img.Idx(x + pad, y + pad);
                    img.Px[di] = folha.Px[si]; img.Px[di + 1] = folha.Px[si + 1]; img.Px[di + 2] = folha.Px[si + 2];
                    img.Px[di + 3] = alfa[y * retW + x];
                }
            // furo interno novo (pos-mascara/BiRefNet) nao entra no asset:
            // transparente cercado de opaco e restaurado por difusao dos
            // vizinhos (cor e alfa), como na correcao da manga da Etapa 3.1.
            int furosRestaurados = RestaurarFurosInternos(img, recorteCor);
            int pivoX, pivoY;
            PivoPes(alfa, retW, retH, out pivoX, out pivoY);
            byte[] png = Png.Encode(img);
            string hash;
            using (var sha = SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(png)).Replace("-", "").ToLowerInvariant();
            return new ResultadoExtracao
            {
                Nome = nome,
                Img = img,
                RetX = minX, RetY = minY, RetW = retW, RetH = retH,
                PivoX = pivoX + pad, PivoY = pivoY + pad,
                Pad = pad,
                HashPng = hash,
                VeuRemovido = veuRemovido,
                FurosRestaurados = furosRestaurados
            };
        }

        // Transparente cercado (nao alcanca a borda) pequeno em relacao a
        // figura = furo novo da mascara, nao vao legitimo (braco/tronco,
        // entre pernas): restaura por difusao iterativa dos vizinhos.
        // Vao grande fica e o validar-poses acusa pelo limite proporcional.
        // preservarMagenta (--recorte-cor): componente transparente cercado
        // cuja cor original e magenta de fundo e vao legitimo, nao furo de
        // mascara - nao restaura, mesmo pequeno.
        public static int RestaurarFurosInternos(Bitmap img, bool preservarMagenta = false)
        {
            int w = img.W, h = img.H;
            var fora = new bool[w * h];
            var fila = new Queue<int>();
            for (int x = 0; x < w; x++) { TentaForaAlfa(img, fora, fila, x); TentaForaAlfa(img, fora, fila, (h - 1) * w + x); }
            for (int y = 0; y < h; y++) { TentaForaAlfa(img, fora, fila, y * w); TentaForaAlfa(img, fora, fila, y * w + w - 1); }
            while (fila.Count > 0)
            {
                int i = fila.Dequeue(); int x = i % w, y = i / w;
                foreach (int j in Vizinhos(i, x, y, w, h)) TentaForaAlfa(img, fora, fila, j);
            }
            int opacos = 0;
            for (int i = 0; i < w * h; i++) if (img.Px[i * 4 + 3] >= 128) opacos++;
            int limite = Math.Max(600, opacos * 6 / 1000);
            var visto = new bool[w * h];
            int restaurados = 0;
            for (int inicio = 0; inicio < w * h; inicio++)
            {
                if (fora[inicio] || visto[inicio] || img.Px[inicio * 4 + 3] >= 128) continue;
                var comp = new List<int>();
                visto[inicio] = true; fila.Enqueue(inicio);
                while (fila.Count > 0)
                {
                    int i = fila.Dequeue(); comp.Add(i);
                    int x = i % w, y = i / w;
                    foreach (int j in Vizinhos(i, x, y, w, h))
                        if (!fora[j] && !visto[j] && img.Px[j * 4 + 3] < 128) { visto[j] = true; fila.Enqueue(j); }
                }
                if (comp.Count > limite) continue; // vao legitimo ou dano grande: nao inventa pintura
                if (preservarMagenta)
                {
                    int pxMagenta = 0;
                    foreach (int idx in comp)
                        if (EhMagentaDeFundo(img.Px[idx * 4], img.Px[idx * 4 + 1], img.Px[idx * 4 + 2])) pxMagenta++;
                    if (pxMagenta * 2 > comp.Count) continue; // vao magenta: fica transparente
                }
                var dentro = new HashSet<int>(comp);
                var pendentes = new List<int>(comp);
                while (pendentes.Count > 0)
                {
                    var proximos = new List<int>();
                    bool progrediu = false;
                    foreach (int i in pendentes)
                    {
                        int x = i % w, y = i / w;
                        long sr = 0, sg = 0, sb = 0, sa = 0; int n = 0;
                        foreach (int j in Vizinhos(i, x, y, w, h))
                            if (!dentro.Contains(j) && img.Px[j * 4 + 3] >= 128)
                            {
                                sr += img.Px[j * 4]; sg += img.Px[j * 4 + 1]; sb += img.Px[j * 4 + 2]; sa += img.Px[j * 4 + 3]; n++;
                            }
                        if (n == 0) { proximos.Add(i); continue; }
                        img.Px[i * 4] = (byte)(sr / n); img.Px[i * 4 + 1] = (byte)(sg / n);
                        img.Px[i * 4 + 2] = (byte)(sb / n); img.Px[i * 4 + 3] = (byte)Math.Max(128, sa / n);
                        dentro.Remove(i); restaurados++; progrediu = true;
                    }
                    if (!progrediu) break;
                    pendentes = proximos;
                }
            }
            return restaurados;
        }
        static void TentaForaAlfa(Bitmap img, bool[] fora, Queue<int> fila, int i)
        {
            if (!fora[i] && img.Px[i * 4 + 3] < 128) { fora[i] = true; fila.Enqueue(i); }
        }

        static byte[] ManterComponentesRelevantes(byte[] alfa, int w, int h)
        {
            var rotulo = new int[alfa.Length];
            var areas = new List<int>();
            var fila = new Queue<int>();
            for (int inicio = 0; inicio < alfa.Length; inicio++)
            {
                if (alfa[inicio] <= 40 || rotulo[inicio] != 0) continue;
                int id = areas.Count + 1, area = 0;
                rotulo[inicio] = id; fila.Enqueue(inicio);
                while (fila.Count > 0)
                {
                    int i = fila.Dequeue(); area++;
                    int x = i % w, y = i / w;
                    foreach (int j in Vizinhos(i, x, y, w, h))
                        if (alfa[j] > 40 && rotulo[j] == 0) { rotulo[j] = id; fila.Enqueue(j); }
                }
                areas.Add(area);
            }
            if (areas.Count <= 1) return alfa;
            int maior = 0;
            foreach (int a in areas) maior = Math.Max(maior, a);
            int minimo = Math.Max(20, maior / 100);
            var saida = (byte[])alfa.Clone();
            for (int i = 0; i < alfa.Length; i++)
                if (rotulo[i] > 0 && areas[rotulo[i] - 1] < minimo) saida[i] = 0;
            return saida;
        }

        static byte[] PreencherEntalhes(byte[] alfa, int w, int h)
        {
            // pixel transparente cercado de opaco (densidade >50% em 15x15)
            // vira opaco: tapa entalhe onde a cor clara se confunde com o fundo
            var integral = new int[(w + 1) * (h + 1)];
            for (int y = 0; y < h; y++)
            {
                int somaLinha = 0;
                for (int x = 0; x < w; x++)
                {
                    if (alfa[y * w + x] > 40) somaLinha++;
                    integral[(y + 1) * (w + 1) + x + 1] = integral[y * (w + 1) + x + 1] + somaLinha;
                }
            }
            var saida = (byte[])alfa.Clone();
            int r = 7;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (alfa[y * w + x] > 40) continue;
                    int x0 = Math.Max(0, x - r), x1 = Math.Min(w, x + r + 1);
                    int y0 = Math.Max(0, y - r), y1 = Math.Min(h, y + r + 1);
                    int soma = integral[y1 * (w + 1) + x1] - integral[y0 * (w + 1) + x1]
                             - integral[y1 * (w + 1) + x0] + integral[y0 * (w + 1) + x0];
                    if (soma * 2 > (x1 - x0) * (y1 - y0)) saida[y * w + x] = 255;
                }
            return saida;
        }

        static void PivoPes(byte[] alfa, int w, int h, out int pivoX, out int pivoY)
        {
            int baseY = 0;
            for (int y = h - 1; y >= 0; y--)
            {
                bool tem = false;
                for (int x = 0; x < w; x++) if (alfa[y * w + x] >= 128) { tem = true; break; }
                if (tem) { baseY = y; break; }
            }
            var banda = new bool[w];
            for (int y = Math.Max(0, baseY - 29); y <= baseY; y++)
                for (int x = 0; x < w; x++)
                    if (alfa[y * w + x] >= 128) banda[x] = true;
            var largos = new List<Tuple<int, int>>();
            Tuple<int, int> maiorRun = null;
            int ini = -1;
            for (int x = 0; x <= w; x++)
            {
                bool ligado = x < w && banda[x];
                if (ligado && ini < 0) ini = x;
                else if (!ligado && ini >= 0)
                {
                    var run = Tuple.Create(ini, x - 1);
                    if (run.Item2 - run.Item1 + 1 >= 18) largos.Add(run);
                    if (maiorRun == null || run.Item2 - run.Item1 > maiorRun.Item2 - maiorRun.Item1) maiorRun = run;
                    ini = -1;
                }
            }
            if (largos.Count > 0)
                pivoX = (int)Math.Round(((largos[0].Item1 + largos[0].Item2) / 2.0 + (largos[largos.Count - 1].Item1 + largos[largos.Count - 1].Item2) / 2.0) / 2.0);
            else if (maiorRun != null) pivoX = (maiorRun.Item1 + maiorRun.Item2) / 2;
            else pivoX = w / 2;
            pivoY = baseY;
        }

        // ---------- CLI ----------
        // extrair-folha <folha.png> --personagem nome --poses a,b,c --saida <pasta>
        //   [--pad 6] [--olhar esquerda|direita|frente] [--postura em-pe|...]
        //   [--mascara mascara.png] [--permitir-borda] [--sem-sombra]
        //   [--defringe 1|2 | --sem-defringe] [--sem-ilhas] [--recorte-cor]
        // Defringe e passo obrigatorio da ingestao (travas 2.13.0): ligado
        // por padrao com erosao 1 em toda pose extraida, antes do hash.
        // --sem-defringe so pra asset cuja borda suave e pintura (glow).
        // --sem-ilhas (opt-in): defringe sem a etapa de ilhas internas, que
        // repinta claro legitimo cercado (tunica, olho, brilho); erosao,
        // descontaminacao e despill de magenta continuam.
        // --recorte-cor (opt-in, folha magenta): corta por cor o vao magenta
        // cercado (sem PreencherBuracos/fechamento/entalhes retapando) e
        // descontamina a borda rosa mesmo com --sem-defringe.
        // Ingestao completa (Bloco 4): checa as 4 bordas da folha bruta antes
        // do recorte (recusa figura cortada; --permitir-borda assume o corte),
        // alfa<10 zerado, padding declarado, hash no sidecar e folha de
        // contato magenta automatica de todo asset novo. Mascara externa e o
        // caminho BiRefNet (tools/birefnet). --sem-sombra zera o veu de alfa
        // <=80 (sombra assada) na origem, com contagem reportada.
        // Escreve <saida>/folhas/<folha>, <saida>/poses/<pose>.png e funde as
        // entradas em <saida>/<personagem>.poses.json (schema 1).
        public static int Executar(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("uso: Motor2D extrair-folha <folha.png> --personagem nome --poses a,b --saida pasta [--pad 6] [--olhar X] [--postura Y] [--mascara arq.png] [--permitir-borda] [--sem-sombra] [--defringe 1|2|--sem-defringe] [--sem-ilhas] [--recorte-cor]"); return 1; }
            string folhaPath = args[1], personagem = null, saida = null, olhar = null, postura = null, mascaraPath = null;
            var codigos = new List<string>();
            int pad = PadPadrao;
            bool permitirBorda = false, semSombra = false, semIlhas = false, recorteCor = false;
            int defringeErosao = 1; // padrao ligado; 0 = --sem-defringe
            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--personagem") personagem = args[++i];
                else if (args[i] == "--poses") codigos.AddRange(args[++i].Split(','));
                else if (args[i] == "--saida") saida = args[++i];
                else if (args[i] == "--pad") pad = int.Parse(args[++i]);
                else if (args[i] == "--olhar") olhar = args[++i];
                else if (args[i] == "--postura") postura = args[++i];
                else if (args[i] == "--mascara") mascaraPath = args[++i];
                else if (args[i] == "--permitir-borda") permitirBorda = true;
                else if (args[i] == "--sem-sombra") semSombra = true;
                else if (args[i] == "--defringe") defringeErosao = int.Parse(args[++i]);
                else if (args[i] == "--sem-defringe") defringeErosao = 0;
                else if (args[i] == "--sem-ilhas") semIlhas = true;
                else if (args[i] == "--recorte-cor") recorteCor = true;
                else { Console.WriteLine("ERRO: opcao desconhecida " + args[i]); return 1; }
            }
            if (personagem == null || saida == null || codigos.Count == 0)
            { Console.WriteLine("ERRO: --personagem, --poses e --saida sao obrigatorios"); return 1; }
            if (olhar != null && olhar != "esquerda" && olhar != "direita" && olhar != "frente")
            { Console.WriteLine("ERRO: --olhar invalido"); return 1; }
            if (postura != null && postura != "em-pe" && postura != "sentado" && postura != "ajoelhado" && postura != "busto")
            { Console.WriteLine("ERRO: --postura invalida"); return 1; }
            if (semIlhas && defringeErosao == 0)
                Console.WriteLine("AVISO: --sem-ilhas sem efeito com --sem-defringe (ilhas e etapa do defringe)");
            var folha = Png.Load(folhaPath);
            Bitmap mascara = mascaraPath != null ? Png.Load(mascaraPath) : null;
            int[] bordas = BordasTocadas(folha, mascara, recorteCor);
            var tocadas = new List<string>();
            for (int i = 0; i < 4; i++) if (bordas[i] > 0) tocadas.Add(NomesBorda[i] + " (" + bordas[i] + "px)");
            if (tocadas.Count > 0 && permitirBorda)
                Console.WriteLine("AVISO borda da folha: figura encostando em " + string.Join(", ", tocadas) + " - seguindo por --permitir-borda (corte assumido)");
            if (defringeErosao < 0 || defringeErosao > 2) { Console.WriteLine("ERRO: --defringe fora de 1..2 (ou --sem-defringe)"); return 1; }
            var resultados = Extrair(folha, personagem, codigos, pad, mascara, permitirBorda, semSombra, recorteCor);
            foreach (var r in resultados)
            {
                bool mexeu = false;
                if (defringeErosao > 0)
                {
                    int erodidos, descontaminados, ilhas, pxIlhas, despill;
                    r.Img = Defringe.Aplicar(r.Img, defringeErosao, out erodidos, out descontaminados, out ilhas, out pxIlhas, out despill, semIlhas);
                    if (semSombra) // --sem-sombra nao deixa veu: a erosao nao recria alfa<=80
                        for (int i = 3; i < r.Img.Px.Length; i += 4)
                            if (r.Img.Px[i] > 0 && r.Img.Px[i] <= 80) r.Img.Px[i] = 0;
                    Console.WriteLine(r.Nome + ": defringe erosao " + defringeErosao + " pxErodidos=" + erodidos + " pxDescontaminados=" + descontaminados + " ilhasInternas=" + ilhas + " pxIlhas=" + pxIlhas + " pxDespill=" + despill + (semIlhas ? " semIlhas=sim" : ""));
                    mexeu = true;
                }
                if (recorteCor)
                {
                    // descontaminacao de borda do recorte por cor: roda mesmo
                    // com --sem-defringe, senao o contorno rosa fica na pose
                    int pxBorda = Defringe.DescontaminarBordaMagenta(r.Img);
                    Console.WriteLine(r.Nome + ": recorte-cor pxBordaDescontaminados=" + pxBorda);
                    mexeu = true;
                }
                if (mexeu)
                    using (var sha = SHA256.Create())
                        r.HashPng = BitConverter.ToString(sha.ComputeHash(Png.Encode(r.Img))).Replace("-", "").ToLowerInvariant();
            }
            string dirFolhas = Path.Combine(saida, "folhas");
            string dirPoses = Path.Combine(saida, "poses");
            Directory.CreateDirectory(dirFolhas);
            Directory.CreateDirectory(dirPoses);
            string nomeFolha = Path.GetFileName(folhaPath);
            File.Copy(folhaPath, Path.Combine(dirFolhas, nomeFolha), true);
            string sidecarPath = Path.Combine(saida, personagem + ".poses.json");
            JsonObject raiz;
            if (File.Exists(sidecarPath)) raiz = JsonNode.Parse(File.ReadAllText(sidecarPath)).AsObject();
            else raiz = new JsonObject { ["schema"] = 1, ["personagem"] = personagem, ["poses"] = new JsonArray() };
            var poses = raiz["poses"].AsArray();
            foreach (var r in resultados)
            {
                string codigo = r.Nome.Substring(personagem.Length + 1);
                File.WriteAllBytes(Path.Combine(dirPoses, codigo + ".png"), Png.Encode(r.Img));
                var entrada = new JsonObject
                {
                    ["nome"] = r.Nome,
                    ["folha"] = "folhas/" + nomeFolha,
                    ["retangulo"] = new JsonObject { ["x"] = r.RetX, ["y"] = r.RetY, ["w"] = r.RetW, ["h"] = r.RetH },
                    ["pivo"] = new JsonObject { ["x"] = r.PivoX, ["y"] = r.PivoY },
                    ["pad"] = r.Pad,
                    ["hashPng"] = r.HashPng
                };
                if (olhar != null) entrada["olhar"] = olhar;
                if (postura != null) entrada["postura"] = postura;
                bool trocou = false;
                for (int i = 0; i < poses.Count; i++)
                    if (poses[i]["nome"] != null && poses[i]["nome"].GetValue<string>() == r.Nome) { poses[i] = entrada; trocou = true; break; }
                if (!trocou) poses.Add(entrada);
                Console.WriteLine(r.Nome + ": " + r.Img.W + "x" + r.Img.H + " ret=" + r.RetW + "x" + r.RetH +
                    " pad=" + r.Pad + " pivo=" + r.PivoX + "," + r.PivoY + " hash=" + r.HashPng.Substring(0, 12) +
                    (semSombra ? " veuRemovido=" + r.VeuRemovido : "") +
                    (r.FurosRestaurados > 0 ? " furosRestaurados=" + r.FurosRestaurados : ""));
            }
            File.WriteAllText(sidecarPath, raiz.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            string contatoPath = Path.Combine(saida, "folha-contato-" + personagem + ".png");
            File.WriteAllBytes(contatoPath, Png.Encode(FolhaContatoMagenta(resultados)));
            Console.WriteLine("EXTRACAO_OK poses=" + resultados.Count + " pad=" + pad + " sidecar=" + sidecarPath + " contato=" + contatoPath);
            return 0;
        }

        // Folha de contato magenta automatica da ingestao: cada pose nova
        // composta sobre magenta (halo, placa e furo aparecem na hora).
        public static Bitmap FolhaContatoMagenta(List<ResultadoExtracao> resultados)
        {
            int tileW = 320, tileH = 0;
            var tiles = new List<Bitmap>();
            foreach (var r in resultados)
            {
                int th = Math.Max(1, r.Img.H * tileW / Math.Max(1, r.Img.W));
                var t = new Bitmap(tileW, th);
                for (int v = 0; v < th; v++)
                    for (int u = 0; u < tileW; u++)
                    {
                        int sx = u * r.Img.W / tileW, sy = v * r.Img.H / th;
                        int si = r.Img.Idx(sx, sy);
                        byte a = r.Img.Px[si + 3];
                        int inv = 255 - a;
                        t.Set(u, v,
                            (byte)((r.Img.Px[si] * a + 255 * inv) / 255),
                            (byte)(r.Img.Px[si + 1] * a / 255),
                            (byte)((r.Img.Px[si + 2] * a + 255 * inv) / 255), 255);
                    }
                tiles.Add(t);
                tileH = Math.Max(tileH, th);
            }
            int cols = Math.Min(4, Math.Max(1, tiles.Count));
            int linhas = (tiles.Count + cols - 1) / cols;
            var folha = new Bitmap(cols * tileW, Math.Max(1, linhas) * Math.Max(1, tileH));
            folha.Fill(255, 0, 255, 255);
            for (int i = 0; i < tiles.Count; i++)
            {
                int ox = (i % cols) * tileW, oy = (i / cols) * tileH;
                var t = tiles[i];
                for (int v = 0; v < t.H; v++)
                    Array.Copy(t.Px, v * t.W * 4, folha.Px, ((oy + v) * folha.W + ox) * 4, t.W * 4);
            }
            return folha;
        }
    }

    // Defringe da fabrica (travas 2.13.0): tira a rebarba de recorte
    // (halo branco/cinza/rosa da folha) sem comer a figura.
    // 1) Erosao suave de alfa: alfa' = min(alfa, minAlfaDaJanela + 64),
    //    janela (2r+1)x(2r+1), r = erosao (1 ou 2). Pixel de borda encosta
    //    no transparente e perde alfa; interior opaco nao muda. Rodar de
    //    novo nao destroi: o piso +64 estabiliza a borda (idempotente
    //    razoavel; gradiente longo continua afinando devagar, nao some).
    // 2) Descontaminacao de cor: pixel semitransparente a ate 8px do
    //    opaco puxa o RGB do opaco mais proximo (BFS multi-fonte,
    //    deterministico). Halo rosa/branco vira cor da figura.
    // 3) Transparente total zera o RGB (bilinear nao sangra cor fantasma).
    // 4) Ilhas internas fechadas de cor de fundo removidas (31/12).
    //    --sem-ilhas desliga so esta etapa (claro legitimo cercado nao e
    //    repintado); erosao, descontaminacao e despill continuam.
    // Portao 1 obrigatorio: folha de contato sobre #1a1410 E magenta.
    // Nao usar em sprite de luz/glow: a borda suave dele E a pintura.
    static class Defringe
    {
        public static Bitmap Aplicar(Bitmap src, int erosao, out int pxErodidos, out int pxDescontaminados, out int ilhasRemovidas, out int pxIlhas, out int pxDespill, bool semIlhas = false)
        {
            if (erosao < 1 || erosao > 2) throw new ArgumentException("erosao fora de 1..2: " + erosao);
            int w = src.W, h = src.H;
            var dst = new Bitmap(w, h);
            Array.Copy(src.Px, dst.Px, src.Px.Length);
            pxErodidos = 0; pxDescontaminados = 0; ilhasRemovidas = 0; pxIlhas = 0; pxDespill = 0;
            // 1) erosao suave
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = src.Idx(x, y);
                    int alfa = src.Px[i + 3];
                    if (alfa == 0) continue;
                    int minViz = 255;
                    for (int dy = -erosao; dy <= erosao; dy++)
                        for (int dx = -erosao; dx <= erosao; dx++)
                        {
                            int vx = x + dx, vy = y + dy;
                            int va = (vx < 0 || vy < 0 || vx >= w || vy >= h) ? 0 : src.Px[src.Idx(vx, vy) + 3];
                            if (va < minViz) minViz = va;
                        }
                    int novo = Math.Min(alfa, minViz + 64);
                    if (novo < alfa) { dst.Px[i + 3] = (byte)novo; pxErodidos++; }
                }
            // 2) descontaminacao: BFS a partir dos opacos (alfa>=250 no
            // original) sobre os semitransparentes, ate 8px de distancia.
            var dist = new int[w * h];
            var fonte = new int[w * h];
            for (int i = 0; i < dist.Length; i++) { dist[i] = -1; fonte[i] = -1; }
            var fila = new Queue<int>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (src.Px[src.Idx(x, y) + 3] >= 250)
                    { int idx = y * w + x; dist[idx] = 0; fonte[idx] = idx; fila.Enqueue(idx); }
            int[] dxs = { 1, -1, 0, 0 }, dys = { 0, 0, 1, -1 };
            while (fila.Count > 0)
            {
                int idx = fila.Dequeue();
                if (dist[idx] >= 12) continue;
                int x = idx % w, y = idx / w;
                for (int k = 0; k < 4; k++)
                {
                    int vx = x + dxs[k], vy = y + dys[k];
                    if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                    int v = vy * w + vx;
                    if (dist[v] >= 0) continue;
                    dist[v] = dist[idx] + 1; fonte[v] = fonte[idx];
                    fila.Enqueue(v);
                }
            }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    int i = dst.Idx(x, y);
                    if (dst.Px[i + 3] == 0)
                    {
                        if (dst.Px[i] != 0 || dst.Px[i + 1] != 0 || dst.Px[i + 2] != 0)
                        { dst.Px[i] = 0; dst.Px[i + 1] = 0; dst.Px[i + 2] = 0; }
                        continue;
                    }
                    if (dst.Px[i + 3] >= 250) continue; // interior intacto
                    int f = fonte[idx];
                    if (f < 0 || dist[idx] > 12) continue;
                    int fi = (f / w * w + f % w) * 4;
                    if (dst.Px[i] != src.Px[fi] || dst.Px[i + 1] != src.Px[fi + 1] || dst.Px[i + 2] != src.Px[fi + 2])
                    {
                        dst.Px[i] = src.Px[fi]; dst.Px[i + 1] = src.Px[fi + 1]; dst.Px[i + 2] = src.Px[fi + 2];
                        pxDescontaminados++;
                    }
                }

            // 3b) Despill de magenta (regra Fernando 31/12): franja roxa de
            // folha magenta em cabelo/dedos. So perto do transparente
            // (<=8px) ou semitransparente: roxo legitimo de interior
            // (roupa) fica intacto. Corta o excesso min(R,B)-G ate sobrar 8.
            {
                var distT = new int[w * h];
                for (int i = 0; i < distT.Length; i++) distT[i] = -1;
                var filaT = new Queue<int>();
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    if (dst.Px[dst.Idx(x, y) + 3] == 0) { distT[y * w + x] = 0; filaT.Enqueue(y * w + x); }
                while (filaT.Count > 0)
                {
                    int idx = filaT.Dequeue();
                    if (distT[idx] >= 8) continue;
                    int x = idx % w, y = idx / w;
                    for (int k = 0; k < 4; k++)
                    {
                        int vx = x + dxs[k], vy = y + dys[k];
                        if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                        int v = vy * w + vx;
                        if (distT[v] >= 0) continue;
                        distT[v] = distT[idx] + 1; filaT.Enqueue(v);
                    }
                }
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    int i = dst.Idx(x, y);
                    if (dst.Px[i + 3] == 0) continue;
                    if (dst.Px[i + 3] >= 250 && (distT[y * w + x] < 0 || distT[y * w + x] > 8)) continue;
                    int excesso = Math.Min(dst.Px[i], dst.Px[i + 2]) - dst.Px[i + 1];
                    if (excesso <= 14) continue;
                    int corte = excesso - 8;
                    dst.Px[i] = (byte)Math.Max(0, dst.Px[i] - corte);
                    dst.Px[i + 2] = (byte)Math.Max(0, dst.Px[i + 2] - corte);
                    pxDespill++;
                }
            }

            // 4) Ilhas internas fechadas (regra Fernando 31/12): componente
            // de cor de fundo (claro, baixa saturacao) preso dentro da
            // silhueta, sem tocar a borda da imagem (cabelo, vegetacao,
            // cerdas). Se encosta em transparente, vira transparente
            // (fundo entre fibras); se esta cercado de opaco, repinta com
            // a cor opaca nao-clara mais proxima. Componente grande
            // (>2% da imagem) e pintura legitima, nao mexe. Claro legitimo
            // pequeno cercado (tunica, olho) cai na mesma regra: e o caso
            // do --sem-ilhas, que pula a etapa inteira.
            if (!semIlhas)
            {
                var claro = new bool[w * h];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    int i = dst.Idx(x, y);
                    if (dst.Px[i + 3] < 200) continue;
                    int r = dst.Px[i], g = dst.Px[i + 1], b = dst.Px[i + 2];
                    int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
                    if (mn > 165 && mx - mn < 55) claro[y * w + x] = true;
                }
                var visto = new bool[w * h];
                int teto = Math.Min(600, Math.Max(200, w * h / 50));
                for (int y0 = 0; y0 < h; y0++) for (int x0 = 0; x0 < w; x0++)
                {
                    int ini = y0 * w + x0;
                    if (!claro[ini] || visto[ini]) continue;
                    var comp = new List<int>(); var fila2 = new Queue<int>();
                    fila2.Enqueue(ini); visto[ini] = true;
                    bool tocaBorda = false; int vizTransp = 0, vizTotal = 0;
                    while (fila2.Count > 0)
                    {
                        int idx = fila2.Dequeue(); comp.Add(idx);
                        int x = idx % w, y = idx / w;
                        if (x == 0 || y == 0 || x == w - 1 || y == h - 1) tocaBorda = true;
                        for (int k = 0; k < 4; k++)
                        {
                            int vx = x + dxs[k], vy = y + dys[k];
                            if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                            int v = vy * w + vx;
                            if (claro[v]) { if (!visto[v]) { visto[v] = true; fila2.Enqueue(v); } }
                            else { vizTotal++; if (dst.Px[dst.Idx(vx, vy) + 3] < 60) vizTransp++; }
                        }
                    }
                    if (tocaBorda || comp.Count > teto || comp.Count < 6) continue;
                    ilhasRemovidas++; pxIlhas += comp.Count;
                    if (vizTotal > 0 && vizTransp * 2 >= vizTotal)
                    {
                        foreach (int idx in comp) { int i = dst.Idx(idx % w, idx / w); dst.Px[i]=0; dst.Px[i+1]=0; dst.Px[i+2]=0; dst.Px[i+3]=0; }
                    }
                    else
                    {
                        // repinta por difusao da borda opaca nao-clara
                        var dentro = new HashSet<int>(comp);
                        var fila3 = new Queue<int>();
                        foreach (int idx in comp)
                        {
                            int x = idx % w, y = idx / w;
                            for (int k = 0; k < 4; k++)
                            {
                                int vx = x + dxs[k], vy = y + dys[k];
                                if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                                int v = vy * w + vx;
                                if (!dentro.Contains(v) && dst.Px[dst.Idx(vx, vy) + 3] >= 200 && !claro[v]) { fila3.Enqueue(idx); break; }
                            }
                        }
                        var feito = new HashSet<int>();
                        while (fila3.Count > 0)
                        {
                            int idx = fila3.Dequeue();
                            if (feito.Contains(idx)) continue;
                            int x = idx % w, y = idx / w; bool pintou = false;
                            for (int k = 0; k < 4 && !pintou; k++)
                            {
                                int vx = x + dxs[k], vy = y + dys[k];
                                if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                                int v = vy * w + vx;
                                if ((feito.Contains(v) || (!dentro.Contains(v) && !claro[v])) && dst.Px[dst.Idx(vx, vy) + 3] >= 200)
                                {
                                    int i = dst.Idx(x, y), j = dst.Idx(vx, vy);
                                    dst.Px[i] = dst.Px[j]; dst.Px[i+1] = dst.Px[j+1]; dst.Px[i+2] = dst.Px[j+2];
                                    pintou = true;
                                }
                            }
                            if (!pintou) continue;
                            feito.Add(idx);
                            for (int k = 0; k < 4; k++)
                            {
                                int vx = x + dxs[k], vy = y + dys[k];
                                if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                                int v = vy * w + vx;
                                if (dentro.Contains(v) && !feito.Contains(v)) fila3.Enqueue(v);
                            }
                        }
                    }
                }
            }
            return dst;
        }

        // Descontaminacao de borda do --recorte-cor: tira o contorno rosa
        // que sobra na pose de folha magenta, inclusive com --sem-defringe
        // (sem ela, a franja rosa da borda e do vao entra intacta).
        // Semitransparente a <=4px do transparente puxa o RGB do opaco mais
        // proximo; opaco a <=3px do transparente sofre despill (excesso
        // min(R,B)-G cortado ate 8). Interior longe da borda nao muda, e
        // alfa nao e tocado. Devolve px alterados.
        public static int DescontaminarBordaMagenta(Bitmap img)
        {
            int w = img.W, h = img.H;
            int[] dxs = { 1, -1, 0, 0 }, dys = { 0, 0, 1, -1 };
            var distT = new int[w * h];
            var distO = new int[w * h];
            var fonte = new int[w * h];
            for (int i = 0; i < w * h; i++) { distT[i] = -1; distO[i] = -1; fonte[i] = -1; }
            var fila = new Queue<int>();
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                if (img.Px[img.Idx(x, y) + 3] == 0) { distT[y * w + x] = 0; fila.Enqueue(y * w + x); }
            while (fila.Count > 0)
            {
                int idx = fila.Dequeue();
                if (distT[idx] >= 4) continue;
                int x = idx % w, y = idx / w;
                for (int k = 0; k < 4; k++)
                {
                    int vx = x + dxs[k], vy = y + dys[k];
                    if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                    int v = vy * w + vx;
                    if (distT[v] >= 0) continue;
                    distT[v] = distT[idx] + 1; fila.Enqueue(v);
                }
            }
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                if (img.Px[img.Idx(x, y) + 3] >= 250) { int idx = y * w + x; distO[idx] = 0; fonte[idx] = idx; fila.Enqueue(idx); }
            while (fila.Count > 0)
            {
                int idx = fila.Dequeue();
                if (distO[idx] >= 8) continue;
                int x = idx % w, y = idx / w;
                for (int k = 0; k < 4; k++)
                {
                    int vx = x + dxs[k], vy = y + dys[k];
                    if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                    int v = vy * w + vx;
                    if (distO[v] >= 0) continue;
                    distO[v] = distO[idx] + 1; fonte[v] = fonte[idx]; fila.Enqueue(v);
                }
            }
            // RGB original congelado: fonte lida da copia, nao do que ja mudou
            var orig = (byte[])img.Px.Clone();
            int alterados = 0;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                int i = img.Idx(x, y);
                int alfa = img.Px[i + 3];
                if (alfa == 0)
                {
                    // transparente encostado na figura com RGB magenta sangra
                    // rosa no bilinear da escala: zera o RGB (alfa ja e 0)
                    if (Math.Min(orig[i], orig[i + 2]) - orig[i + 1] > 60)
                    {
                        bool encosta = false;
                        for (int k = 0; k < 4 && !encosta; k++)
                        {
                            int vx = x + dxs[k], vy = y + dys[k];
                            if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                            if (orig[(vy * w + vx) * 4 + 3] > 0) encosta = true;
                        }
                        if (encosta) { img.Px[i] = 0; img.Px[i + 1] = 0; img.Px[i + 2] = 0; alterados++; }
                    }
                    continue;
                }
                if (distT[idx] < 1 || distT[idx] > 4) continue;
                int r = orig[i], g = orig[i + 1], b = orig[i + 2];
                if (alfa < 250)
                {
                    int f = fonte[idx];
                    if (f < 0 || distO[idx] > 8) continue;
                    r = orig[f * 4]; g = orig[f * 4 + 1]; b = orig[f * 4 + 2];
                }
                else if (distT[idx] > 3) continue;
                int excesso = Math.Min(r, b) - g;
                if (excesso > 14) { int corte = excesso - 8; r = Math.Max(0, r - corte); b = Math.Max(0, b - corte); }
                if (r != orig[i] || g != orig[i + 1] || b != orig[i + 2])
                {
                    img.Px[i] = (byte)r; img.Px[i + 1] = (byte)g; img.Px[i + 2] = (byte)b;
                    alterados++;
                }
            }
            return alterados;
        }

        // Folha de contato do defringe: cada imagem sobre fundo escuro
        // #1a1410 (onde halo branco/rosa aparece) E sobre magenta (onde
        // buraco e placa aparecem), lado a lado.
        public static Bitmap FolhaContato(List<Bitmap> imagens)
        {
            int tileW = 320, tileH = 0;
            var tiles = new List<Bitmap>();
            foreach (var img in imagens)
            {
                int th = Math.Max(1, img.H * tileW / Math.Max(1, img.W));
                foreach (var fundo in new[] { new byte[] { 0x1a, 0x14, 0x10 }, new byte[] { 255, 0, 255 } })
                {
                    var t = new Bitmap(tileW, th);
                    for (int v = 0; v < th; v++)
                        for (int u = 0; u < tileW; u++)
                        {
                            int sx = u * img.W / tileW, sy = v * img.H / th;
                            int si = img.Idx(sx, sy);
                            byte a = img.Px[si + 3];
                            int inv = 255 - a;
                            t.Set(u, v,
                                (byte)((img.Px[si] * a + fundo[0] * inv) / 255),
                                (byte)((img.Px[si + 1] * a + fundo[1] * inv) / 255),
                                (byte)((img.Px[si + 2] * a + fundo[2] * inv) / 255), 255);
                        }
                    tiles.Add(t);
                    tileH = Math.Max(tileH, th);
                }
            }
            int cols = Math.Min(4, Math.Max(2, tiles.Count));
            if (cols % 2 == 1) cols--;
            int linhas = (tiles.Count + cols - 1) / cols;
            var folha = new Bitmap(cols * tileW, Math.Max(1, linhas) * Math.Max(1, tileH));
            folha.Fill(0x1a, 0x14, 0x10, 255);
            for (int i = 0; i < tiles.Count; i++)
            {
                int ox = (i % cols) * tileW, oy = (i / cols) * tileH;
                var t = tiles[i];
                for (int v = 0; v < t.H; v++)
                    Array.Copy(t.Px, v * t.W * 4, folha.Px, ((oy + v) * folha.W + ox) * 4, t.W * 4);
            }
            return folha;
        }
        // CLI: defringe <png|pasta> [--erosao 1|2] [--sem-ilhas] [--contato pasta] [--saida pasta]
        // Sem --saida sobrescreve o PNG (passo de fabrica). Pasta = *.png do
        // primeiro nivel, sem as folhas de contato. Contato padrao: pasta do
        // arquivo (ou a propria pasta) em folha-contato-defringe.png.
        public static int Executar(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("uso: Motor2D defringe <png|pasta> [--erosao 1|2] [--sem-ilhas] [--contato pasta] [--saida pasta]"); return 1; }
            string alvo = args[1], contatoDir = null, saidaDir = null;
            int erosao = 1;
            bool semIlhas = false;
            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--erosao") erosao = int.Parse(args[++i]);
                else if (args[i] == "--sem-ilhas") semIlhas = true;
                else if (args[i] == "--contato") contatoDir = args[++i];
                else if (args[i] == "--saida") saidaDir = args[++i];
                else { Console.WriteLine("ERRO: opcao desconhecida " + args[i]); return 1; }
            }
            if (erosao < 1 || erosao > 2) { Console.WriteLine("ERRO: --erosao fora de 1..2"); return 1; }
            var arquivos = new List<string>();
            if (Directory.Exists(alvo))
            {
                foreach (string f in Directory.GetFiles(alvo, "*.png"))
                    if (!Path.GetFileName(f).StartsWith("folha-contato")) arquivos.Add(f);
                arquivos.Sort();
            }
            else if (File.Exists(alvo)) arquivos.Add(alvo);
            else { Console.WriteLine("ERRO: nao existe: " + alvo); return 1; }
            if (arquivos.Count == 0) { Console.WriteLine("ERRO: nenhum PNG em " + alvo); return 1; }
            var prontas = new List<Bitmap>();
            foreach (string arq in arquivos)
            {
                var img = Png.Load(arq);
                int erodidos, descontaminados, ilhas, pxIlhas, despill;
                var limpa = Aplicar(img, erosao, out erodidos, out descontaminados, out ilhas, out pxIlhas, out despill, semIlhas);
                string destino = saidaDir != null ? Path.Combine(saidaDir, Path.GetFileName(arq)) : arq;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destino)));
                File.WriteAllBytes(destino, Png.Encode(limpa));
                prontas.Add(limpa);
                Console.WriteLine(Path.GetFileName(arq) + ": defringe erosao " + erosao +
                    " pxErodidos=" + erodidos + " pxDescontaminados=" + descontaminados + " ilhasInternas=" + ilhas + " pxIlhas=" + pxIlhas + " pxDespill=" + despill + (semIlhas ? " semIlhas=sim" : "") + " -> " + destino);
            }
            string pastaContato = contatoDir ?? (Directory.Exists(alvo) ? alvo : Path.GetDirectoryName(Path.GetFullPath(alvo)));
            Directory.CreateDirectory(pastaContato);
            string contatoPath = Path.Combine(pastaContato, "folha-contato-defringe.png");
            File.WriteAllBytes(contatoPath, Png.Encode(FolhaContato(prontas)));
            Console.WriteLine("DEFRINGE_OK arquivos=" + arquivos.Count + " erosao=" + erosao + " contato=" + contatoPath);
            return 0;
        }
    }
}
