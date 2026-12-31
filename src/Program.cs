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

// Motor 2D - PROVA (secao 3 da arquitetura aprovada).
// Um comando le um Markdown, escreve PNG e um MP4. Sem janela, sem editor.
// MP4 mudo e sem legenda por padrao; narracao/sfx/musica/legenda declarados
// no roteiro (secao ## Audio = tempo absoluto, ou linhas na cena = tempo
// local; sintaxe no cabecalho do Motor.cs) entram no mesmo render: mix
// ffmpeg no tempo declarado + legenda.ass ao lado do cena.mp4 e stream
// mov_text embutido. Conferir avisa pose 100% opaca (quadrado sem recorte);
// no --estrito ela barra sem justificativa em aceitos.txt.
// O filme e funcao pura do numero do quadro. Render em CPU, vizinho mais proximo,
// um quadro por vez na memoria, sequencia PNG antes do MP4.

namespace Motor2D
{
    // ============================== FIXTURE ==============================
    static class Fixture
    {
        static Bitmap Retangulo(int w, int h, byte r, byte g, byte b)
        {
            var bmp = new Bitmap(w, h);
            bmp.Fill(r, g, b, 255);
            return bmp;
        }
        static void Salvar(Bitmap b, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Png.Encode(b));
        }
        static Bitmap Faixa(int w, int h, int y0, int y1, byte r, byte g, byte b, int faixaX, int faixaW, byte fr, byte fg, byte fb)
        {
            var bmp = new Bitmap(w, h);
            for (int y = y0; y <= y1; y++)
                for (int x = 0; x < w; x++)
                    if (x >= faixaX && x < faixaX + faixaW) bmp.Set(x, y, fr, fg, fb, 255);
                    else bmp.Set(x, y, r, g, b, 255);
            return bmp;
        }
        public static int Gerar(string projDir)
        {
            string cen = Path.Combine(projDir, "cenarios", "prova");
            string pers = Path.Combine(projDir, "personagens", "prova");
            // camadas: faixas chapadas com uma faixa-marca de 4 px para medir o parallax
            Salvar(Faixa(1080, 1920, 0, 1099, 0x20, 0x40, 0x60, -10, 0, 0, 0, 0), Path.Combine(cen, "fundo.png"));
            Salvar(Faixa(1124, 1920, 700, 1749, 0x80, 0x60, 0x20, 200, 4, 0x80, 0x60, 0x21), Path.Combine(cen, "meio.png"));
            Salvar(Faixa(1168, 1920, 1700, 1919, 0x20, 0x80, 0x40, 300, 4, 0x20, 0x80, 0x41), Path.Combine(cen, "frente.png"));
            // folha com as duas poses
            var folha = new Bitmap(400, 520);
            var A = Retangulo(200, 400, 0xC0, 0x00, 0x00);
            var B = Retangulo(160, 480, 0x00, 0x00, 0xC0);
            for (int y = 0; y < 400; y++) for (int x = 0; x < 200; x++) { int si = A.Idx(x, y); int di = folha.Idx(10 + x, 10 + y); folha.Px[di] = A.Px[si]; folha.Px[di + 1] = A.Px[si + 1]; folha.Px[di + 2] = A.Px[si + 2]; folha.Px[di + 3] = 255; }
            for (int y = 0; y < 480; y++) for (int x = 0; x < 160; x++) { int si = B.Idx(x, y); int di = folha.Idx(220 + x, 10 + y); folha.Px[di] = B.Px[si]; folha.Px[di + 1] = B.Px[si + 1]; folha.Px[di + 2] = B.Px[si + 2]; folha.Px[di + 3] = 255; }
            Salvar(folha, Path.Combine(pers, "folhas", "prova.png"));
            // fatias (o mesmo corte que a importacao faria pelo retangulo do sidecar)
            Salvar(A, Path.Combine(pers, "poses", "a.png"));
            Salvar(B, Path.Combine(pers, "poses", "b.png"));
            string sidecar = "{\n  \"schema\": 1,\n  \"personagem\": \"prova\",\n  \"poses\": [\n" +
                "    { \"nome\": \"prova:a\", \"folha\": \"folhas/prova.png\", \"retangulo\": { \"x\": 10, \"y\": 10, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 } },\n" +
                "    { \"nome\": \"prova:b\", \"folha\": \"folhas/prova.png\", \"retangulo\": { \"x\": 220, \"y\": 10, \"w\": 160, \"h\": 480 }, \"pivo\": { \"x\": 80, \"y\": 479 } }\n  ]\n}\n";
            string scPath = Path.Combine(pers, "prova.poses.json");
            Directory.CreateDirectory(Path.GetDirectoryName(scPath));
            File.WriteAllText(scPath, sidecar);
            string md = @"# Episodio de prova do Motor 2D (fixture sintetica, faixas chapadas)

## Motor

- fps: 24
- quadro: 1080 1920
- origem: topo-esquerda
- eixo-y: baixo
- quadros: 48

## Elenco

- prova

## Acervo

- prova:a = personagens/prova/poses/a.png
- prova:b = personagens/prova/poses/b.png

## Cena 1

- exposicao: twos
- duracao: 48q
- transicao: corte

### Camadas

- fundo: cenarios/prova/fundo.png parallax 0
- meio: cenarios/prova/meio.png parallax 100
- frente: cenarios/prova/frente.png parallax 160

### Camera

- modo: pan
- zoom: 1000
- 0q em 0 0 corte
- 46q em 44 0

### Trilha prova

- ancora: pes
- 0q pose prova:a em 200 1680 escala 100 rotacao 0 espelho nao corte
- 24q pose prova:b em 377 1680
- 46q em 540 1680

### Fala prova

- ref: audio/cena-01.wav
- inicio: 0q
- quadros: 24q
- boca: 0q fechada
- boca: 8q aberta
- boca: 16q fechada
";
            string mdPath = Path.Combine(projDir, "episodio.md");
            Directory.CreateDirectory(projDir);
            File.WriteAllText(mdPath, md);
            Console.WriteLine("FIXTURE_OK " + mdPath);
            return 0;
        }
    }

    // ============================== PROGRAMA ==============================
    static class Program
    {
        // aceita a pasta do projeto ou o caminho do episodio.md
        static string ResolverMd(string arg)
        {
            if (Directory.Exists(arg)) return Path.Combine(arg, "episodio.md");
            return arg;
        }
        static string OpcaoSaida(string[] args)
        {
            for (int i = 2; i + 1 < args.Length; i++)
                if (args[i] == "--saida") return args[i + 1];
            return null;
        }
        static int Main(string[] args)
        {
            if (args.Length == 0) { Console.WriteLine("uso: Motor2D gerar-fixture|conferir|expandir|validar-poses|limpar-recortes|recalcular-pivos|extrair-folha|defringe|alinhar-ciclo|render|quadro|prancha|testar ..."); return 1; }
            try
            {
                switch (args[0])
                {
                    case "gerar-fixture": return Fixture.Gerar(args[1]);
                    case "conferir":
                        {
                            bool estrito = false;
                            for (int i = 2; i < args.Length; i++) if (args[i] == "--estrito") estrito = true;
                            var ep = Carregador.Carregar(ResolverMd(args[1]));
                            int semJustificativa = Aceitos.Imprimir(ep.Diretorio, ep.Avisos, estrito, "conferir");
                            foreach (string e in ep.Erros) Console.WriteLine("ERRO: " + e);
                            if (ep.Erros.Count > 0) { Console.WriteLine("CONFERENCIA_FALHOU"); return 2; }
                            if (estrito && ep.ErrosEstritos.Count > 0)
                            {
                                foreach (string e in ep.ErrosEstritos) Console.WriteLine("ERRO (--estrito): " + e);
                                Console.WriteLine("CONFERENCIA_ESTRITA_FALHOU errosEstritos=" + ep.ErrosEstritos.Count);
                                return 3;
                            }
                            if (estrito && semJustificativa > 0)
                            {
                                Console.WriteLine("CONFERENCIA_ESTRITA_FALHOU avisosSemJustificativa=" + semJustificativa + " (registre em aceitos.txt: A-xxxxxxxx | escopo | motivo)");
                                return 3;
                            }
                            Console.WriteLine("CONFERENCIA_OK");
                            return 0;
                        }
                    case "expandir":
                        {
                            // imprime o roteiro com macros expandidas em marcos primitivos
                            string md = ResolverMd(args[1]);
                            var ep = Carregador.Carregar(md);
                            foreach (string e in ep.Erros) Console.WriteLine("ERRO: " + e);
                            if (ep.Erros.Count > 0) return 2;
                            string titulo = null;
                            foreach (string linha in File.ReadAllLines(md))
                                if (linha.TrimStart().StartsWith("# ")) { titulo = linha.Trim(); break; }
                            Console.Write(EscritorCanonico.Escrever(ep, titulo));
                            return 0;
                        }
                    case "validar-poses":
                        {
                            bool estrito = false;
                            for (int i = 2; i < args.Length; i++) if (args[i] == "--estrito") estrito = true;
                            return Validador.Executar(ResolverMd(args[1]), estrito);
                        }
                    case "limpar-recortes":
                        {
                            string saida = OpcaoSaida(args);
                            if (saida == null) { Console.WriteLine("ERRO: --saida obrigatorio (pasta paralela; o projeto nao e sobrescrito)"); return 1; }
                            return Limpeza.Executar(ResolverMd(args[1]), saida);
                        }
                    case "recalcular-pivos":
                        {
                            string saida = OpcaoSaida(args);
                            if (saida == null) { Console.WriteLine("ERRO: --saida obrigatorio (sidecars novos vao pra pasta paralela)"); return 1; }
                            return Pivos.Executar(ResolverMd(args[1]), saida);
                        }
                    case "extrair-folha": return Extrator.Executar(args);
                    case "defringe": return Defringe.Executar(args);
                    case "alinhar-ciclo":
                        {
                            // alinhar-ciclo <sidecar> <poseA> <poseB> [--saida arquivo]
                            if (args.Length < 4) { Console.WriteLine("uso: Motor2D alinhar-ciclo <sidecar> <poseA> <poseB> [--saida arquivo]"); return 1; }
                            string saidaCiclo = null;
                            for (int i = 4; i < args.Length; i++)
                                if (args[i] == "--saida") saidaCiclo = args[++i];
                            return Pivos.AlinharCiclo(args[1], args[2], args[3], saidaCiclo);
                        }
                    case "render":
                        {
                            // audio/legenda vem do roteiro (opt-in); sem declarar,
                            // MP4 mudo como sempre. Ver sintaxe no Motor.cs.
                            string md = ResolverMd(args[1]), saida = null;
                            int largura = 1080, altura = 1920, atraso = 0, crf = 18, paralelismo = 0;
                            bool retomar = false, semLimite = false;
                            for (int i = 2; i < args.Length; i++)
                            {
                                if (args[i] == "--saida") saida = args[++i];
                                else if (args[i] == "--largura") largura = int.Parse(args[++i]);
                                else if (args[i] == "--altura") altura = int.Parse(args[++i]);
                                else if (args[i] == "--atraso-ms") atraso = int.Parse(args[++i]);
                                else if (args[i] == "--crf") crf = int.Parse(args[++i]);
                                else if (args[i] == "--retomar") retomar = true;
                                else if (args[i] == "--sem-limite") semLimite = true;
                                else if (args[i] == "--serial") paralelismo = 1;
                                else if (args[i] == "--paralelo") paralelismo = int.Parse(args[++i]);
                            }
                            if (saida == null) { Console.WriteLine("ERRO: --saida obrigatorio"); return 1; }
                            return Render.Executar(md, saida, largura, altura, retomar, atraso, crf, semLimite, paralelismo);
                        }
                    case "quadro":
                        {
                            // quadro <projeto> <cena> <quadro> --saida arquivo.png [--largura N --altura N]
                            // 1 quadro renderizado pra prancha visual de verificacao (Etapa 3.1).
                            string md = ResolverMd(args[1]);
                            int cenaN = int.Parse(args[2]), quadroN = int.Parse(args[3]);
                            string saida = null; int largura = 576, altura = 1024;
                            for (int i = 4; i < args.Length; i++)
                            {
                                if (args[i] == "--saida") saida = args[++i];
                                else if (args[i] == "--largura") largura = int.Parse(args[++i]);
                                else if (args[i] == "--altura") altura = int.Parse(args[++i]);
                            }
                            if (saida == null) { Console.WriteLine("ERRO: --saida obrigatorio"); return 1; }
                            var ep = Carregador.Carregar(md);
                            foreach (string e in ep.Erros) Console.WriteLine("ERRO: " + e);
                            if (ep.Erros.Count > 0) return 2;
                            int idx = -1;
                            for (int i = 0; i < ep.Cenas.Count; i++) if (ep.Cenas[i].Numero == cenaN) idx = i;
                            if (idx < 0) { Console.WriteLine("ERRO: cena " + cenaN + " nao existe"); return 1; }
                            if (quadroN < 0 || quadroN >= ep.Cenas[idx].Duracao) { Console.WriteLine("ERRO: quadro fora da cena"); return 1; }
                            var bmp = Compositor.RenderCena(ep, idx, quadroN, largura, altura);
                            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(saida)));
                            File.WriteAllBytes(saida, Png.Encode(bmp));
                            Console.WriteLine("QUADRO_OK cena=" + cenaN + " quadro=" + quadroN + " arquivo=" + saida);
                            return 0;
                        }
                    case "prancha":
                        {
                            // prancha <projeto> --saida pasta [--largura N --altura N]
                            // QA 1080p (Bloco 4/A11): marcos, antes/depois de cada
                            // corte, primeiro/ultimo quadro, overlay pivo+chao e
                            // checagens automaticas; defeito = saida 3.
                            string md = ResolverMd(args[1]);
                            string saida = null; int largura = 1080, altura = 1920; bool debug = false;
                            for (int i = 2; i < args.Length; i++)
                            {
                                if (args[i] == "--saida") saida = args[++i];
                                else if (args[i] == "--largura") largura = int.Parse(args[++i]);
                                else if (args[i] == "--altura") altura = int.Parse(args[++i]);
                                else if (args[i] == "--debug") debug = true;
                            }
                            if (saida == null) { Console.WriteLine("ERRO: --saida obrigatorio"); return 1; }
                            return PranchaQa.Executar(md, saida, largura, altura, debug);
                        }
                    case "testar": return Testes.Executar(args[1]);
                    case "fixture-s1": return FixtureS1.Executar(args[1], args[2]);
                    default: Console.WriteLine("modo desconhecido: " + args[0]); return 1;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("EXCECAO: " + ex.GetType().Name + ": " + ex.Message);
                return 1;
            }
        }
    }
}
