using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Motor2D
{
    // Rig2D opt-in v4: pecas articuladas declaradas em rig.json (DAG).
    // Fora de cena v4 o caminho legado nao muda (bit-identico).
    // FK em centigraus inteiros, z-sort estavel, sockets nomeados,
    // limites articulares, overlap minimo de junta e swap de desenho.
    sealed class PecaRig
    {
        public string Id, Pai, Sprite, SwapPara;
        public int PivoX, PivoY;          // pivo na peca (px da peca)
        public int AncoraX, AncoraY;      // ancora no pai (px do pai); raiz: mundo
        public int RotCg;                 // rotacao local centigraus
        public int LimMinCg = -18000, LimMaxCg = 18000;
        public int Z;                     // z-sort (maior desenha depois)
        public int SobreposicaoPx;        // overlap da junta com o pai
        public Dictionary<string,int[]> Sockets = new Dictionary<string,int[]>();
    }
    sealed class Rig
    {
        public List<PecaRig> Pecas = new List<PecaRig>();
        public List<string> Erros = new List<string>();
        public Dictionary<string,PecaRig> PorId = new Dictionary<string,PecaRig>();

        public static Rig Carregar(string json)
        {
            var rig = new Rig();
            try {
                using (var doc = JsonDocument.Parse(json)) {
                    foreach (var el in doc.RootElement.GetProperty("pecas").EnumerateArray()) {
                        var p = new PecaRig();
                        p.Id = el.GetProperty("id").GetString();
                        p.Pai = el.TryGetProperty("pai", out var pai) && pai.ValueKind != JsonValueKind.Null ? pai.GetString() : null;
                        p.Sprite = el.TryGetProperty("sprite", out var sp) ? sp.GetString() : null;
                        p.SwapPara = el.TryGetProperty("swapPara", out var sw) && sw.ValueKind != JsonValueKind.Null ? sw.GetString() : null;
                        if (el.TryGetProperty("pivo", out var pv)) { p.PivoX = pv[0].GetInt32(); p.PivoY = pv[1].GetInt32(); }
                        if (el.TryGetProperty("ancora", out var an)) { p.AncoraX = an[0].GetInt32(); p.AncoraY = an[1].GetInt32(); }
                        if (el.TryGetProperty("rotCg", out var rc)) p.RotCg = rc.GetInt32();
                        if (el.TryGetProperty("limitesCg", out var lm)) { p.LimMinCg = lm[0].GetInt32(); p.LimMaxCg = lm[1].GetInt32(); }
                        if (el.TryGetProperty("z", out var z)) p.Z = z.GetInt32();
                        if (el.TryGetProperty("sobreposicaoPx", out var so)) p.SobreposicaoPx = so.GetInt32();
                        if (el.TryGetProperty("sockets", out var sk))
                            foreach (var s in sk.EnumerateObject())
                                p.Sockets[s.Name] = new[]{ s.Value[0].GetInt32(), s.Value[1].GetInt32() };
                        if (rig.PorId.ContainsKey(p.Id)) rig.Erros.Add("RIG_ID_DUPLICADO: " + p.Id);
                        else { rig.PorId[p.Id] = p; rig.Pecas.Add(p); }
                    }
                }
            } catch (Exception e) { rig.Erros.Add("RIG_JSON_INVALIDO: " + e.Message); return rig; }
            rig.Validar();
            return rig;
        }

        public void Validar()
        {
            foreach (var p in Pecas) {
                if (p.Pai != null && !PorId.ContainsKey(p.Pai))
                    Erros.Add("RIG_PAI_INEXISTENTE: " + p.Id + " -> " + p.Pai);
                if (p.RotCg < p.LimMinCg || p.RotCg > p.LimMaxCg)
                    Erros.Add("RIG_LIMITE_ARTICULAR: " + p.Id + " rotCg " + p.RotCg +
                              " fora de [" + p.LimMinCg + "," + p.LimMaxCg + "]");
                if (p.Pai != null && p.SobreposicaoPx < 12)
                    Erros.Add("RIG_SOBREPOSICAO_INSUFICIENTE: " + p.Id + " " +
                              p.SobreposicaoPx + "px < 12px na junta com " + p.Pai);
                if (p.SwapPara != null && !PorId.ContainsKey(p.SwapPara) && p.SwapPara.Length == 0)
                    Erros.Add("RIG_SWAP_INVALIDO: " + p.Id);
            }
            // DAG: ciclo pai->...->pai e erro nomeado
            foreach (var p in Pecas) {
                var vistos = new HashSet<string>(); var atual = p;
                while (atual != null && atual.Pai != null) {
                    if (!vistos.Add(atual.Id)) { Erros.Add("RIG_CICLO: " + p.Id + " volta em " + atual.Id); break; }
                    if (!PorId.TryGetValue(atual.Pai, out atual)) break;
                }
            }
        }

        // FK: posicao mundial do pivo + rotacao mundial (centigraus).
        // Funcao pura do rig + rotacoes locais do quadro.
        public void Mundo(string id, Dictionary<string,int> rotLocalCg,
                          out double x, out double y, out int rotMundoCg)
        {
            var cadeia = new List<PecaRig>();
            var atual = PorId[id];
            while (atual != null) { cadeia.Add(atual); atual = atual.Pai != null && PorId.TryGetValue(atual.Pai, out var pp) ? pp : null; }
            cadeia.Reverse();
            x = 0; y = 0; rotMundoCg = 0;
            foreach (var p in cadeia) {
                int rot = rotLocalCg != null && rotLocalCg.TryGetValue(p.Id, out var r) ? r : p.RotCg;
                rot = Math.Max(p.LimMinCg, Math.Min(p.LimMaxCg, rot));
                if (p.Pai == null) { x = p.AncoraX; y = p.AncoraY; }
                else {
                    double rad = rotMundoCg * Math.PI / 18000.0;
                    double dx = p.AncoraX, dy = p.AncoraY;
                    x += dx * Math.Cos(rad) - dy * Math.Sin(rad);
                    y += dx * Math.Sin(rad) + dy * Math.Cos(rad);
                }
                rotMundoCg += rot;
            }
        }

        // Socket mundial (ex.: mao segurando vassoura)
        public void SocketMundo(string id, string socket, Dictionary<string,int> rotLocalCg,
                                out double x, out double y)
        {
            Mundo(id, rotLocalCg, out x, out y, out int rotCg);
            var s = PorId[id].Sockets[socket];
            double rad = rotCg * Math.PI / 18000.0;
            double dx = s[0] - PorId[id].PivoX, dy = s[1] - PorId[id].PivoY;
            x += dx * Math.Cos(rad) - dy * Math.Sin(rad);
            y += dx * Math.Sin(rad) + dy * Math.Cos(rad);
        }

        // Ordem de desenho: z crescente, estavel na ordem declarada
        public List<PecaRig> OrdemDesenho()
        {
            var lista = new List<PecaRig>(Pecas);
            lista.Sort((a,b) => a.Z != b.Z ? a.Z.CompareTo(b.Z) : Pecas.IndexOf(a).CompareTo(Pecas.IndexOf(b)));
            return lista;
        }

        // Follow-through: funcao pura (quadro, atraso, amplitude) -> centigraus.
        // Sem estado: mesmo quadro sempre devolve o mesmo valor, qualquer fps
        // amostrado pelo tempo em segundos.
        public static int FollowThroughCg(int quadro, int fps, int atrasoQuadros, int amplitudeCg, double periodoSeg)
        {
            double t = Math.Max(0, quadro - atrasoQuadros) / (double)fps;
            double v = amplitudeCg * Math.Sin(2 * Math.PI * t / periodoSeg) * Math.Exp(-t * 0.35);
            return (int)Math.Round(v, MidpointRounding.AwayFromZero);
        }
    }
}
