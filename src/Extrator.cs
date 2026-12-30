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

        public static List<ResultadoExtracao> Extrair(Bitmap folha, string personagem, IList<string> codigos, int pad, Bitmap mascaraExterna = null)
        {
            if (folha == null) throw new ArgumentException("folha nula");
            if (codigos == null || codigos.Count == 0) throw new ArgumentException("nenhuma pose pedida");
            if (pad < 0 || pad > 64) throw new ArgumentException("pad fora de 0..64: " + pad);
            bool[] mascara = mascaraExterna != null ? MascaraExterna(folha, mascaraExterna) : MascaraBase(folha);
            var sementes = ComponentesFaixa(mascara, folha.W, folha.H, codigos.Count);
            if (sementes.Count == 0) throw new Exception("nenhuma figura encontrada na folha");
            var regioes = Atribuir(mascara, folha.W, folha.H, sementes);
            if (regioes.Count < codigos.Count) regioes = DividirSeFaltar(regioes, folha.W, folha.H, codigos.Count);
            if (regioes.Count != codigos.Count)
                throw new Exception("esperadas " + codigos.Count + " figuras, encontradas " + regioes.Count);
            regioes.Sort((a, b) => CentroX(a, folha.W).CompareTo(CentroX(b, folha.W)));
            var saida = new List<ResultadoExtracao>();
            for (int i = 0; i < codigos.Count; i++)
                saida.Add(Recortar(folha, regioes[i], personagem + ":" + codigos[i], pad));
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

        static bool[] MascaraBase(Bitmap folha)
        {
            int w = folha.W, h = folha.H;
            bool alfaUtil = false;
            for (int i = 3; i < folha.Px.Length; i += 4) if (folha.Px[i] < 250) { alfaUtil = true; break; }
            var m = new bool[w * h];
            if (alfaUtil)
            {
                for (int i = 0; i < m.Length; i++) m[i] = folha.Px[i * 4 + 3] >= 128;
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
        static ResultadoExtracao Recortar(Bitmap folha, bool[] regiao, string nome, int pad)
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
            alfa = PreencherEntalhes(alfa, retW, retH);
            var img = new Bitmap(retW + 2 * pad, retH + 2 * pad);
            for (int y = 0; y < retH; y++)
                for (int x = 0; x < retW; x++)
                {
                    int si = folha.Idx(minX + x, minY + y);
                    int di = img.Idx(x + pad, y + pad);
                    img.Px[di] = folha.Px[si]; img.Px[di + 1] = folha.Px[si + 1]; img.Px[di + 2] = folha.Px[si + 2];
                    img.Px[di + 3] = alfa[y * retW + x];
                }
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
                HashPng = hash
            };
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
        //   [--mascara mascara.png]
        // Escreve <saida>/folhas/<folha>, <saida>/poses/<pose>.png e funde as
        // entradas em <saida>/<personagem>.poses.json (schema 1).
        public static int Executar(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("uso: Motor2D extrair-folha <folha.png> --personagem nome --poses a,b --saida pasta [--pad 6] [--olhar X] [--postura Y] [--mascara arq.png]"); return 1; }
            string folhaPath = args[1], personagem = null, saida = null, olhar = null, postura = null, mascaraPath = null;
            var codigos = new List<string>();
            int pad = PadPadrao;
            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--personagem") personagem = args[++i];
                else if (args[i] == "--poses") codigos.AddRange(args[++i].Split(','));
                else if (args[i] == "--saida") saida = args[++i];
                else if (args[i] == "--pad") pad = int.Parse(args[++i]);
                else if (args[i] == "--olhar") olhar = args[++i];
                else if (args[i] == "--postura") postura = args[++i];
                else if (args[i] == "--mascara") mascaraPath = args[++i];
                else { Console.WriteLine("ERRO: opcao desconhecida " + args[i]); return 1; }
            }
            if (personagem == null || saida == null || codigos.Count == 0)
            { Console.WriteLine("ERRO: --personagem, --poses e --saida sao obrigatorios"); return 1; }
            if (olhar != null && olhar != "esquerda" && olhar != "direita" && olhar != "frente")
            { Console.WriteLine("ERRO: --olhar invalido"); return 1; }
            if (postura != null && postura != "em-pe" && postura != "sentado" && postura != "ajoelhado" && postura != "busto")
            { Console.WriteLine("ERRO: --postura invalida"); return 1; }
            var folha = Png.Load(folhaPath);
            Bitmap mascara = mascaraPath != null ? Png.Load(mascaraPath) : null;
            var resultados = Extrair(folha, personagem, codigos, pad, mascara);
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
                    " pad=" + r.Pad + " pivo=" + r.PivoX + "," + r.PivoY + " hash=" + r.HashPng.Substring(0, 12));
            }
            File.WriteAllText(sidecarPath, raiz.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("EXTRACAO_OK poses=" + resultados.Count + " pad=" + pad + " sidecar=" + sidecarPath);
            return 0;
        }
    }
}
