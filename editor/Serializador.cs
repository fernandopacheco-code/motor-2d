using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using Motor2D;

namespace Motor2DEditor
{
    // Escreve o episodio.md de volta no formato canonico que o parser do motor le.
    // So o conteudo do modelo e escrito; comentarios livres do arquivo original
    // (alem da linha de titulo) nao sao preservados.
    static class Serializador
    {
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
            foreach (var cena in ep.Cenas)
            {
                sb.AppendLine();
                sb.AppendLine("## Cena " + cena.Numero);
                sb.AppendLine();
                sb.AppendLine("- exposicao: " + cena.Exposicao);
                if (cena.Amostragem == "suave") sb.AppendLine("- amostragem: suave");
                sb.AppendLine("- duracao: " + cena.Duracao + "q");
                if (cena.TransicaoTipo == "corte") sb.AppendLine("- transicao: corte");
                else sb.AppendLine("- transicao: " + cena.TransicaoTipo + " " + cena.TransicaoQuadros + "q");
                sb.AppendLine();
                sb.AppendLine("### Camadas");
                sb.AppendLine();
                foreach (var cam in cena.Camadas)
                    sb.AppendLine("- " + cam.Nome + ": " + cam.Caminho + " parallax " + cam.Parallax + (cam.Espelho ? " espelho sim" : ""));
                sb.AppendLine();
                sb.AppendLine("### Camera");
                sb.AppendLine();
                sb.AppendLine("- modo: " + cena.CamModo);
                sb.AppendLine("- zoom: " + cena.CamZoom);
                foreach (var ch in cena.CamChaves)
                    sb.AppendLine("- " + ch.Quadro + "q em " + ch.X + " " + ch.Y + (ch.TemZoom ? " zoom " + ch.Zoom : "") + (ch.Easing != null ? " " + ch.Easing : ""));
                foreach (var tr in cena.Trilhas)
                {
                    sb.AppendLine();
                    sb.AppendLine("### Trilha " + tr.Personagem);
                    sb.AppendLine();
                    if (tr.Ancora != null) sb.AppendLine("- ancora: " + tr.Ancora);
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

        static string ChaveTexto(ChaveTrilha ch)
        {
            var sb = new StringBuilder();
            sb.Append(ch.Quadro).Append('q');
            if (ch.Pose != null) sb.Append(" pose ").Append(ch.Pose);
            if (ch.TemPos) sb.Append(" em ").Append(ch.X).Append(' ').Append(ch.Y);
            if (ch.TemEscalaX && ch.TemEscalaY)
            {
                sb.Append(" escala ").Append(ch.EscalaX);
                if (ch.EscalaY != ch.EscalaX) sb.Append(' ').Append(ch.EscalaY);
            }
            else if (ch.TemEscalaX) sb.Append(" escala-x ").Append(ch.EscalaX);
            else if (ch.TemEscalaY) sb.Append(" escala-y ").Append(ch.EscalaY);
            if (ch.TemRotacao) sb.Append(" rotacao ").Append(ch.Rotacao);
            if (ch.TemEspelho) sb.Append(ch.Espelho ? " espelho sim" : " espelho nao");
            if (ch.Easing != null) sb.Append(' ').Append(ch.Easing);
            return sb.ToString();
        }

        // Corrige so o pivo da pose dentro do sidecar JSON, preservando o resto do arquivo.
        // Personagem mora em personagens/<nome>/; objeto (prop) em objetos/<nome>/.
        public static void AplicarPivo(string diretorioProjeto, string personagem, string poseNome, int x, int y, bool ehObjeto)
        {
            string rel = Path.Combine(ehObjeto ? "objetos" : "personagens", personagem, personagem + ".poses.json");
            string abs = Path.Combine(diretorioProjeto, rel);
            var raiz = JsonNode.Parse(File.ReadAllText(abs)) as JsonObject;
            if (raiz == null) throw new Exception("sidecar ilegivel: " + rel);
            var poses = raiz["poses"] as JsonArray;
            if (poses == null) throw new Exception("sidecar sem lista de poses: " + rel);
            bool achou = false;
            foreach (var item in poses)
            {
                var obj = item as JsonObject;
                if (obj == null) continue;
                if ((string)obj["nome"] == poseNome)
                {
                    var piv = obj["pivo"] as JsonObject;
                    if (piv == null) { piv = new JsonObject(); obj["pivo"] = piv; }
                    piv["x"] = x; piv["y"] = y;
                    achou = true;
                }
            }
            if (!achou) throw new Exception("pose nao encontrada no sidecar: " + poseNome);
            File.WriteAllText(abs, raiz.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
