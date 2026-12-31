using System;
using System.Collections.Generic;
namespace Motor2D
{
    // Sprint 3: compilador de continuidade entre cortes (opt-in por cena
    // "- continuidade: estrita"). Erro nomeado, nunca aviso silencioso.
    static class Continuidade
    {
        static Trilha Acha(Cena c, string nome) { foreach (var t in c.Trilhas) if (t.Personagem == nome) return t; return null; }
        static string Pose0(Trilha t) { foreach (var k in t.Chaves) if (k.Pose != null) return k.Pose; return null; }
        static int[] Pos0(Trilha t) { foreach (var k in t.Chaves) if (k.TemPos) return new[]{k.X,k.Y}; return null; }
        static int Esc0(Trilha t) { foreach (var k in t.Chaves) if (k.TemEscalaY) return k.EscalaY; return 100; }
        public static void Verificar(Episodio ep)
        {
            bool alguma = false; foreach (var c in ep.Cenas) if (c.ContinuidadeEstrita) alguma = true;
            if (!alguma) return;
            for (int i = 0; i + 1 < ep.Cenas.Count; i++)
            {
                var a = ep.Cenas[i]; var b = ep.Cenas[i+1];
                if (!a.ContinuidadeEstrita && !b.ContinuidadeEstrita) continue;
                // 2 salto de luz noite->dia sem transicao
                if (a.Luz == "noite" && b.Luz == "dia" && b.TransicaoTipo != "crossfade" && b.TransicaoTipo != "fade" && b.TransicaoLuzMotivo == null)
                    ep.Erros.Add("CONTINUIDADE_SALTO_LUZ cena " + a.Numero + "->" + b.Numero + ": noite->dia sem transicao");
                foreach (var ta in a.Trilhas)
                {
                    var tb = Acha(b, ta.Personagem); if (tb == null) continue;
                    string pa = Pose0(ta), pb = Pose0(tb); int[] xa = Pos0(ta), xb = Pos0(tb);
                    // 1 jump-cut axial: mesma pose, mesma posicao, escala muda pouco
                    if (pa != null && pa == pb && xa != null && xb != null && Math.Abs(xa[0]-xb[0]) < 40 && Math.Abs(xa[1]-xb[1]) < 40)
                    {
                        double r = (double)Esc0(tb) / Math.Max(1, Esc0(ta));
                        if (r > 1.05 && r < 1.6 || r < 0.95 && r > 0.62)
                            ep.Erros.Add("CONTINUIDADE_JUMP_CUT_AXIAL cena " + a.Numero + "->" + b.Numero + ": " + ta.Personagem + " mesma pose/eixo, escala x" + r.ToString("0.00"));
                    }
                }
                // 3 eixo 180: ordem horizontal de dois atores inverte
                for (int x = 0; x < a.Trilhas.Count; x++) for (int y = x+1; y < a.Trilhas.Count; y++)
                {
                    var a1=a.Trilhas[x]; var a2=a.Trilhas[y]; var b1=Acha(b,a1.Personagem); var b2=Acha(b,a2.Personagem);
                    if (b1==null||b2==null) continue; int[] pa1=Pos0(a1),pa2=Pos0(a2),pb1=Pos0(b1),pb2=Pos0(b2);
                    if (pa1==null||pa2==null||pb1==null||pb2==null) continue;
                    if (b.EixoMotivo == null && Math.Sign(pa1[0]-pa2[0]) != 0 && Math.Sign(pa1[0]-pa2[0]) == -Math.Sign(pb1[0]-pb2[0]))
                        ep.Erros.Add("CONTINUIDADE_EIXO_180 cena " + a.Numero + "->" + b.Numero + ": " + a1.Personagem + "/" + a2.Personagem + " trocaram de lado");
                }
            }
            // 4 repeticao de pose >2 cortes ou >6s; 5 borda sem sangria
            var contagem = new Dictionary<string,int>(); var duracao = new Dictionary<string,int>();
            foreach (var c in ep.Cenas)
            {
                var vistos = new HashSet<string>();
                foreach (var t in c.Trilhas)
                {
                    string p = Pose0(t); if (p == null) continue; string chave = t.Personagem + "|" + p; vistos.Add(chave);
                    contagem[chave] = (contagem.ContainsKey(chave) ? contagem[chave] : 0) + 1;
                    duracao[chave] = (duracao.ContainsKey(chave) ? duracao[chave] : 0) + c.Duracao;
                    int[] x = Pos0(t);
                    if (c.ContinuidadeEstrita && x != null && !t.SangriaBorda && (x[0] < 60 || x[0] > ep.QuadroW - 60))
                        ep.Erros.Add("CONTINUIDADE_BORDA cena " + c.Numero + ": " + t.Personagem + " pivo x=" + x[0] + " bissecta borda sem sangriaBorda");
                }
                var zerar = new List<string>(); foreach (var k in contagem.Keys) if (!vistos.Contains(k)) zerar.Add(k);
                foreach (var k in zerar) { contagem[k]=0; duracao[k]=0; }
                foreach (var k in vistos)
                    if (c.RepeticaoPoseMotivo == null && (contagem[k] > 2 || duracao[k] > 6 * ep.Fps))
                        ep.Erros.Add("CONTINUIDADE_REPETICAO_POSE cena " + c.Numero + ": " + k + " em " + contagem[k] + " cortes/" + duracao[k] + "q");
            }
            // 6 beats obrigatorios em ordem, nenhum apagado
            var obrigatorios = ep.BeatsObrigatorios.FindAll(bt => !ep.BeatsOpcionais.Contains(bt));
            int idx = 0;
            foreach (var c in ep.Cenas) if (c.Beat != null && idx < obrigatorios.Count && c.Beat == obrigatorios[idx]) idx++;
            if (idx < obrigatorios.Count)
                ep.Erros.Add("CONTINUIDADE_BEAT_OBRIGATORIO: beat '" + obrigatorios[idx] + "' ausente ou fora de ordem (fallback nao apaga beat; excecao so via beats_opcionais)");
        }
    }
}
