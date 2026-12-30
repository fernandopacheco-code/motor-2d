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
        // Escreve pelo escritor canonico do motor: o mesmo texto do comando
        // expandir. Macros caminhar/respirar sao expandidas ao salvar (o editor
        // trabalha sobre os marcos primitivos); comentarios livres do arquivo
        // original nao sobrevivem, alem da linha de titulo.
        public static string Escrever(Episodio ep, string titulo)
        {
            return EscritorCanonico.Escrever(ep, titulo);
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
                    obj["pivoManual"] = true; // clicado a mao: recalcular-pivos nao move
                    achou = true;
                }
            }
            if (!achou) throw new Exception("pose nao encontrada no sidecar: " + poseNome);
            File.WriteAllText(abs, raiz.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
