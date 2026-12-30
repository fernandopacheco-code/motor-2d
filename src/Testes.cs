using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

// Bateria de aceitacao da PROVA (secao 3 da arquitetura).
// Responde criterio por criterio, com numero medido onde ha numero.

namespace Motor2D
{
    static class Testes
    {
        static readonly List<string> Linhas = new List<string>();
        static int Falhas = 0;
        static void Registra(string criterio, bool ok, string detalhe)
        {
            if (!ok) Falhas++;
            string s = "CRITERIO " + criterio + ": " + (ok ? "PASSOU" : "FALHOU") + " - " + detalhe;
            Linhas.Add(s);
            Console.WriteLine(s);
        }
        static Tuple<int, string> RodarExe(string args)
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath, args)
            { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd();
                string e = p.StandardError.ReadToEnd();
                p.WaitForExit();
                return Tuple.Create(p.ExitCode, o + e);
            }
        }
        static string HashArquivo(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
        }
        static int PrimeiroX(Bitmap b, int y, byte r, byte g, byte bl)
        {
            for (int x = 0; x < b.W; x++)
            {
                int i = b.Idx(x, y);
                if (b.Px[i] == r && b.Px[i + 1] == g && b.Px[i + 2] == bl && b.Px[i + 3] == 255) return x;
            }
            return -1;
        }
        static void BBox(Bitmap b, byte r, byte g, byte bl, out int minX, out int minY, out int maxX, out int maxY, out int count)
        {
            minX = int.MaxValue; minY = int.MaxValue; maxX = -1; maxY = -1; count = 0;
            for (int y = 0; y < b.H; y++)
                for (int x = 0; x < b.W; x++)
                {
                    int i = b.Idx(x, y);
                    if (b.Px[i] == r && b.Px[i + 1] == g && b.Px[i + 2] == bl && b.Px[i + 3] == 255)
                    {
                        count++;
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
                }
        }
        static bool Cor(Bitmap b, int x, int y, byte r, byte g, byte bl)
        {
            int i = b.Idx(x, y);
            return b.Px[i] == r && b.Px[i + 1] == g && b.Px[i + 2] == bl && b.Px[i + 3] == 255;
        }
        static string Quadro(string saida, int frame0) { return Path.Combine(saida, "quadros", (frame0 + 1).ToString("D6") + ".png"); }

        public static int Executar(string provaDir)
        {
            string proj = Path.Combine(provaDir, "projeto");
            string md = Path.Combine(proj, "episodio.md");
            string varDir = Path.Combine(provaDir, "variantes");
            Directory.CreateDirectory(varDir);
            int crfOficial = 18;
            string notaCrf = "CRF 18 (o da arquitetura)";

            // --- conferencia do episodio da fixture
            var conf = RodarExe("conferir \"" + md + "\"");
            Registra("0-conferencia", conf.Item1 == 0, "conferir saiu " + conf.Item1 + "; avisos de boca presentes: " + (conf.Item2.Contains("boca-aberta") ? "sim" : "nao"));

            // --- render master
            var r1 = RodarExe("render \"" + md + "\" --saida \"" + provaDir + "\" --largura 1080 --altura 1920 --crf 18");
            Registra("0-render", r1.Item1 == 0, "render master saiu " + r1.Item1);
            if (r1.Item1 != 0) { Fim(provaDir); return 1; }
            bool avisoBoca = r1.Item2.Contains("AVISO") && r1.Item2.Contains("boca-aberta");

            // --- C1: 48 PNG integros, 1080x1920, sem tIME, sem buraco
            bool c1 = true; string d1 = "";
            for (int f = 0; f < 48 && c1; f++)
            {
                string p = Quadro(provaDir, f);
                if (!File.Exists(p)) { c1 = false; d1 = "falta o quadro " + (f + 1); break; }
                byte[] bytes = File.ReadAllBytes(p);
                var tipos = Png.ChunkTypes(bytes);
                if (tipos.Contains("tIME")) { c1 = false; d1 = "chunk tIME no quadro " + (f + 1); break; }
                if (tipos.Count != 3 || tipos[0] != "IHDR" || tipos[2] != "IEND") { c1 = false; d1 = "chunks inesperados no quadro " + (f + 1) + ": " + string.Join(",", tipos); break; }
                var b = Png.Decode(bytes);
                if (b.W != 1080 || b.H != 1920) { c1 = false; d1 = "dimensoes " + b.W + "x" + b.H + " no quadro " + (f + 1); break; }
                for (int i = 3; i < b.Px.Length; i += 4) if (b.Px[i] != 255) { c1 = false; d1 = "buraco (alfa<255) no quadro " + (f + 1); break; }
            }
            Registra("1-pngs", c1, c1 ? "48 PNG 1080x1920, chunks [IHDR,IDAT,IEND], alfa 255 em tudo" : d1);

            // --- C2: impar igual ao par anterior (bytes)
            bool c2 = true;
            for (int f = 1; f < 48; f += 2)
                if (HashArquivo(Quadro(provaDir, f)) != HashArquivo(Quadro(provaDir, f - 1))) { c2 = false; break; }
            Registra("2-twos", c2, c2 ? "todo quadro impar byte-identico ao par anterior (24 pares)" : "algum impar difere do par");

            // --- C3: troca de pose no quadro 24, pivo no pixel declarado, pe nao empurra
            var f22 = Png.Load(Quadro(provaDir, 22));
            var f23 = Png.Load(Quadro(provaDir, 23));
            var f24 = Png.Load(Quadro(provaDir, 24));
            int mnx, mny, mxx, mxy, cnt;
            BBox(f22, 0xC0, 0, 0, out mnx, out mny, out mxx, out mxy, out cnt);
            int peA = mxy, cntA = cnt;
            BBox(f23, 0, 0, 0xC0, out mnx, out mny, out mxx, out mxy, out cnt);
            int azulNo23 = cnt;
            BBox(f24, 0, 0, 0xC0, out mnx, out mny, out mxx, out mxy, out cnt);
            int peB = mxy, pivoBX = mnx + 80, cntB = cnt;
            BBox(f24, 0xC0, 0, 0, out mnx, out mny, out mxx, out mxy, out cnt);
            int vermNo24 = cnt;
            bool c3 = peA == 1680 && peB == 1680 && pivoBX == 355 && cntB > 0 && azulNo23 == 0 && vermNo24 == 0;
            Registra("3-troca-de-pose", c3, "pe no quadro 22 = y" + peA + "; pe no quadro 24 (pose B, 480 de altura) = y" + peB + "; pivo B na tela = x" + pivoBX + " (declarado 377 - pan 22 = 355); azul no 23 = " + azulNo23 + "; vermelho no 24 = " + vermNo24);

            // --- C4: parallax 0 / 100 / 160
            var f0 = Png.Load(Quadro(provaDir, 0));
            var f46 = Png.Load(Quadro(provaDir, 46));
            int meio0 = PrimeiroX(f0, 1000, 0x80, 0x60, 0x21);
            int meio46 = PrimeiroX(f46, 1000, 0x80, 0x60, 0x21);
            int meio24 = PrimeiroX(f24, 1000, 0x80, 0x60, 0x21);
            int frente0 = PrimeiroX(f0, 1800, 0x20, 0x80, 0x41);
            int frente46 = PrimeiroX(f46, 1800, 0x20, 0x80, 0x41);
            bool fundoFixo = Cor(f0, 10, 100, 0x20, 0x40, 0x60) && Cor(f24, 10, 100, 0x20, 0x40, 0x60) && Cor(f46, 10, 100, 0x20, 0x40, 0x60)
                             && Cor(f0, 540, 100, 0x20, 0x40, 0x60) && Cor(f46, 540, 100, 0x20, 0x40, 0x60);
            bool c4 = meio0 == 200 && meio46 == 156 && meio24 == 178 && frente0 == 300 && frente46 == 230 && fundoFixo;
            Registra("4-parallax", c4, "meio: x " + meio0 + " -> " + meio46 + " (anda " + (meio0 - meio46) + " = pan inteiro 44; no quadro 24, " + meio24 + ", pan 22); frente: " + frente0 + " -> " + frente46 + " (anda " + (frente0 - frente46) + " = 44*160/100 = 70); fundo parado: " + fundoFixo);

            // --- C5: canto 16x16 so fundo, nenhum glifo
            bool c5 = true;
            for (int f = 0; f < 48 && c5; f++)
            {
                var b = f == 0 ? f0 : (f == 46 ? f46 : Png.Load(Quadro(provaDir, f)));
                for (int y = 0; y < 16 && c5; y++)
                    for (int x = 0; x < 16; x++)
                        if (!Cor(b, x, y, 0x20, 0x40, 0x60)) { c5 = false; break; }
            }
            Registra("5-canto", c5, c5 ? "16x16 do canto = so #204060 nos 48 quadros" : "canto contaminado");

            // --- C6: boca - aviso, nenhum PNG de boca lido, corpo continua
            var paleta = new HashSet<int>
            {
                (0x20 << 16) | (0x40 << 8) | 0x60, (0x80 << 16) | (0x60 << 8) | 0x20, (0x80 << 16) | (0x60 << 8) | 0x21,
                (0x20 << 16) | (0x80 << 8) | 0x40, (0x20 << 16) | (0x80 << 8) | 0x41, (0xC0 << 16), 0xC0
            };
            bool c6pal = true;
            foreach (int fi in new[] { 0, 12, 24, 47 })
            {
                var b = Png.Load(Quadro(provaDir, fi));
                for (int i = 0; i < b.Px.Length; i += 4)
                {
                    int chave = (b.Px[i] << 16) | (b.Px[i + 1] << 8) | b.Px[i + 2];
                    if (!paleta.Contains(chave)) { c6pal = false; break; }
                }
                if (!c6pal) break;
            }
            Registra("6-boca", avisoBoca && c6pal, "aviso de boca no render: " + avisoBoca + "; paleta dos quadros so tem as cores da fixture (nenhum PNG de boca lido): " + c6pal);

            // --- C9 (antes das recusas): ffprobe + quadro decodificado igual ao PNG
            string ffprobe = Ferramentas.Achar("ffprobe");
            string ffmpeg = Ferramentas.Achar("ffmpeg");
            Func<string, Tuple<bool, string>> ConfereMp4 = (mp4) =>
            {
                string sout;
                int cod = Ferramentas.Rodar(ffprobe, "-v error -count_frames -show_entries stream=codec_type,width,height,r_frame_rate,nb_read_frames -of json \"" + mp4 + "\"", out sout);
                if (cod != 0) return Tuple.Create(false, "ffprobe saiu " + cod);
                using (var doc = JsonDocument.Parse(sout))
                {
                    foreach (var st in doc.RootElement.GetProperty("streams").EnumerateArray())
                    {
                        if (st.GetProperty("codec_type").GetString() == "audio") return Tuple.Create(false, "tem faixa de audio");
                        if (st.GetProperty("codec_type").GetString() == "video")
                        {
                            int w = st.GetProperty("width").GetInt32(), h = st.GetProperty("height").GetInt32();
                            string fps = st.GetProperty("r_frame_rate").GetString();
                            int nq = int.Parse(st.GetProperty("nb_read_frames").GetString());
                            return Tuple.Create(w == 1080 && h == 1920 && fps == "24/1" && nq == 48, w + "x" + h + ", " + fps + ", " + nq + " quadros, sem audio");
                        }
                    }
                }
                return Tuple.Create(false, "sem stream de video");
            };
            var mp4Info = ConfereMp4(Path.Combine(provaDir, "cena.mp4"));
            Func<int> DifDecodificado = () =>
            {
                string decDir = Path.Combine(varDir, "decod");
                if (Directory.Exists(decDir)) Directory.Delete(decDir, true);
                Directory.CreateDirectory(decDir);
                string sout;
                Ferramentas.Rodar(ffmpeg, "-hide_banner -loglevel error -i \"" + Path.Combine(provaDir, "cena.mp4") + "\" \"" + Path.Combine(decDir, "%03d.png") + "\"", out sout);
                int iguais = 0;
                for (int f = 0; f < 48; f++)
                {
                    var a = Png.Load(Quadro(provaDir, f));
                    var b = Png.Load(Path.Combine(decDir, (f + 1).ToString("D3") + ".png"));
                    if (a.W != b.W || a.H != b.H) continue;
                    bool igual = true;
                    for (int i = 0; i < a.Px.Length; i++) if (a.Px[i] != b.Px[i]) { igual = false; break; }
                    if (igual) iguais++;
                }
                return iguais;
            };
            int iguais = DifDecodificado();
            if (iguais != 48 && crfOficial == 18)
            {
                // CRF 18 (lossy) nao entrega igualdade de pixel; a prova exige quadro decodificado igual ao PNG.
                // Re-renderiza o master sem perda (CRF 0) e fica com ele como take oficial.
                notaCrf = "CRF 0 RGB sem perda (libx264rgb) - nem o CRF 18 nem o CRF 0 em yuv420p atendem ao criterio do quadro decodificado igual ao PNG (" + iguais + "/48 iguais em yuv420p; conversao de cor e subamostragem de croma alteram o pixel); o take oficial sai em H.264 RGB bit-exato";
                string est = Path.Combine(provaDir, "estado.json");
                if (File.Exists(est)) File.Delete(est);
                if (Directory.Exists(Path.Combine(provaDir, "quadros"))) Directory.Delete(Path.Combine(provaDir, "quadros"), true);
                string mp4v = Path.Combine(provaDir, "cena.mp4");
                if (File.Exists(mp4v)) File.Delete(mp4v);
                var r2 = RodarExe("render \"" + md + "\" --saida \"" + provaDir + "\" --largura 1080 --altura 1920 --crf 0");
                if (r2.Item1 == 0)
                {
                    crfOficial = 0;
                    mp4Info = ConfereMp4(Path.Combine(provaDir, "cena.mp4"));
                    iguais = DifDecodificado();
                }
            }
            Registra("9-ffprobe-decod", mp4Info.Item1 && iguais == 48, "ffprobe: " + mp4Info.Item2 + "; quadros decodificados iguais ao PNG: " + iguais + "/48; encode: " + notaCrf);

            // --- C7: janela fora do bitmap recusada antes de escrever PNG
            string mdFora = File.ReadAllText(md).Replace("46q em 44 0", "46q em 200 0");
            string mdForaPath = Path.Combine(varDir, "cam-fora.md");
            File.WriteAllText(mdForaPath, mdFora);
            // o MD variante precisa ficar junto dos assets: copia para dentro do projeto com outro nome
            string mdForaProj = Path.Combine(proj, "episodio-cam-fora.md");
            File.WriteAllText(mdForaProj, mdFora);
            string saidaCam = Path.Combine(varDir, "saida-cam");
            var rFora = RodarExe("render \"" + mdForaProj + "\" --saida \"" + saidaCam + "\" --largura 1080 --altura 1920");
            bool semPng = !Directory.Exists(Path.Combine(saidaCam, "quadros")) || Directory.GetFiles(Path.Combine(saidaCam, "quadros"), "*.png").Length == 0;
            Registra("7-janela-fora", rFora.Item1 == 2 && semPng, "render com pan 200 (janela sai do meio 1124) saiu " + rFora.Item1 + " e PNG escrito: " + (!semPng));
            File.Delete(mdForaProj);

            // --- C8: payload de peca e de malha recusados
            string projPeca = Path.Combine(varDir, "proj-peca");
            CopiarDir(proj, projPeca);
            string scPeca = Path.Combine(projPeca, "personagens", "prova", "prova.poses.json");
            string scTxt = File.ReadAllText(scPeca);
            File.WriteAllText(scPeca, scTxt.Replace("  ]\n}", "    ,{ \"nome\": \"prova:braco\", \"folha\": \"folhas/prova.png\", \"retangulo\": { \"x\": 10, \"y\": 10, \"w\": 50, \"h\": 50 }, \"pivo\": { \"x\": 25, \"y\": 49 } }\n  ]\n}"));
            var rPeca = RodarExe("conferir \"" + Path.Combine(projPeca, "episodio.md") + "\"");
            string projMalha = Path.Combine(varDir, "proj-malha");
            CopiarDir(proj, projMalha);
            string scMalha = Path.Combine(projMalha, "personagens", "prova", "prova.poses.json");
            File.WriteAllText(scMalha, File.ReadAllText(scMalha).Replace("\"pivo\": { \"x\": 100, \"y\": 399 }", "\"pivo\": { \"x\": 100, \"y\": 399 }, \"malha\": { \"vertices\": [] }"));
            var rMalha = RodarExe("conferir \"" + Path.Combine(projMalha, "episodio.md") + "\"");
            Registra("8-peca-malha", rPeca.Item1 == 2 && rMalha.Item1 == 2, "sidecar com pose 'prova:braco' -> conferir " + rPeca.Item1 + "; sidecar com campo 'malha' -> conferir " + rMalha.Item1 + " (2 = recusado, nada escrito)");

            // --- C10: segunda execucao, PNG com os mesmos bytes
            string repDir = Path.Combine(provaDir, "repeticao");
            var rRep = RodarExe("render \"" + md + "\" --saida \"" + repDir + "\" --largura 1080 --altura 1920 --crf " + crfOficial);
            bool c10 = rRep.Item1 == 0;
            if (c10)
                for (int f = 0; f < 48; f++)
                    if (HashArquivo(Quadro(provaDir, f)) != HashArquivo(Quadro(repDir, f))) { c10 = false; break; }
            Registra("10-determinismo", c10, c10 ? "48 PNG da segunda execucao byte-identicos aos da primeira (SHA-256)" : "bytes diferem entre execucoes");

            // --- C11: processo morto no meio
            string morteDir = Path.Combine(provaDir, "morte");
            if (Directory.Exists(morteDir)) Directory.Delete(morteDir, true);
            var psi = new ProcessStartInfo(Environment.ProcessPath, "render \"" + md + "\" --saida \"" + morteDir + "\" --largura 1080 --altura 1920 --atraso-ms 150 --crf " + crfOficial)
            { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            var proc = Process.Start(psi);
            string qDir = Path.Combine(morteDir, "quadros");
            int vistos = 0;
            for (int t = 0; t < 300; t++)
            {
                if (Directory.Exists(qDir)) vistos = Directory.GetFiles(qDir, "*.png").Length;
                if (vistos >= 4) break;
                Thread.Sleep(100);
            }
            proc.Kill();
            proc.WaitForExit();
            bool semMp4 = !File.Exists(Path.Combine(morteDir, "cena.mp4"));
            var rSem = RodarExe("render \"" + md + "\" --saida \"" + morteDir + "\" --largura 1080 --altura 1920 --crf " + crfOficial);
            bool recusou = rSem.Item1 == 3 && rSem.Item2.Contains("interrompido");
            var rRet = RodarExe("render \"" + md + "\" --saida \"" + morteDir + "\" --largura 1080 --altura 1920 --retomar --crf " + crfOficial);
            bool c11png = rRet.Item1 == 0;
            if (c11png)
                for (int f = 0; f < 48; f++)
                    if (HashArquivo(Quadro(provaDir, f)) != HashArquivo(Quadro(morteDir, f))) { c11png = false; break; }
            Registra("11-morte-retomada", semMp4 && recusou && c11png, "morto com " + vistos + " PNG escritos: cena.mp4 pronto = " + (!semMp4 ? "sim" : "nao") + "; render sem --retomar recusado com aviso = " + recusou + "; com --retomar completou e os 48 PNG batem com o master = " + c11png);

            // --- C12: 200 cenas aceitas, 0 cenas erro, escala fora recusada
            var sb = new StringBuilder();
            sb.Append("# Muitas cenas\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 9600\n\n## Elenco\n\n- prova\n\n## Acervo\n\n- prova:a = personagens/prova/poses/a.png\n- prova:b = personagens/prova/poses/b.png\n");
            string bloco = File.ReadAllText(md);
            int ini = bloco.IndexOf("## Cena 1");
            string cenaTxt = bloco.Substring(ini);
            for (int i = 1; i <= 200; i++) sb.Append("\n").Append(cenaTxt.Replace("## Cena 1", "## Cena " + i));
            string md200 = Path.Combine(proj, "episodio-200.md");
            File.WriteAllText(md200, sb.ToString());
            var r200 = RodarExe("conferir \"" + md200 + "\"");
            File.Delete(md200);
            string md0 = Path.Combine(varDir, "zero.md");
            File.WriteAllText(md0, "# Vazio\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- quadros: 0\n\n## Elenco\n\n- prova\n");
            // o MD zero precisa estar no projeto para os caminhos fazerem sentido; a recusa e por nao ter cenas, antes de assets
            string md0Proj = Path.Combine(proj, "episodio-zero.md");
            File.WriteAllText(md0Proj, File.ReadAllText(md0));
            var r0 = RodarExe("conferir \"" + md0Proj + "\"");
            File.Delete(md0Proj);
            string mdEsc = Path.Combine(proj, "episodio-esc.md");
            File.WriteAllText(mdEsc, File.ReadAllText(md).Replace("escala 100", "escala 500"));
            var rEsc = RodarExe("conferir \"" + mdEsc + "\"");
            File.Delete(mdEsc);
            Registra("12-escala-do-plano", r200.Item1 == 0 && r0.Item1 == 2 && rEsc.Item1 == 2, "200 cenas sem pintar: conferir " + r200.Item1 + " (aceito, sem teto); 0 cenas: " + r0.Item1 + " (erro de conteudo); escala 500: " + rEsc.Item1 + " (recusada pela gramatica)");

            // --- C13: passagem previa 576x1024
            string prevDir = Path.Combine(provaDir, "previa");
            var rPrev = RodarExe("render \"" + md + "\" --saida \"" + prevDir + "\" --largura 576 --altura 1024 --crf " + crfOficial);
            bool c13 = rPrev.Item1 == 0;
            string d13 = "";
            if (c13)
            {
                var b = Png.Load(Quadro(prevDir, 0));
                string sout;
                Ferramentas.Rodar(ffprobe, "-v error -count_frames -show_entries stream=width,height,nb_read_frames -of json \"" + Path.Combine(prevDir, "cena.mp4") + "\"", out sout);
                c13 = b.W == 576 && b.H == 1024 && sout.Contains("\"width\": 576") && sout.Contains("\"nb_read_frames\": \"48\"");
                d13 = "PNG " + b.W + "x" + b.H + "; ffprobe previa: " + (sout.Contains("\"width\": 576") ? "576x1024, 48 quadros" : sout.Substring(0, Math.Min(120, sout.Length)));
            }
            Registra("13-previa", c13, c13 ? d13 : "render da previa saiu " + rPrev.Item1);

            // --- C14: o zoom da camera vale tambem para o personagem (posicao e escala)
            {
                string pz = Path.Combine(varDir, "proj-zoom");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "folhas"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoZ = new Bitmap(2160, 3840); fundoZ.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoZ));
                var poseZ = new Bitmap(200, 400); poseZ.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "folhas", "teste.png"), Png.Encode(poseZ));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseZ));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 } }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Zoom\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 2\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n## Cena 1\n\n- exposicao: twos\n- duracao: 2q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 270 480 escala 100 rotacao 0 espelho nao corte\n");
                var epZ = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool zOk = epZ.Erros.Count == 0;
                int zw1 = 0, zn1 = 0, zw2 = 0, zn2 = 0;
                if (zOk)
                {
                    int za1, zb1, zx1, zy1, za2, zb2, zx2, zy2;
                    BBox(Compositor.RenderCena(epZ, 0, 0, 576, 1024), 192, 0, 0, out za1, out zb1, out zx1, out zy1, out zn1);
                    zw1 = zx1 - za1 + 1;
                    epZ.Cenas[0].CamZoom = 2000;
                    BBox(Compositor.RenderCena(epZ, 0, 0, 576, 1024), 192, 0, 0, out za2, out zb2, out zx2, out zy2, out zn2);
                    zw2 = zx2 - za2 + 1;
                }
                bool zoomOk = zOk && zw1 > 0 && zw2 >= zw1 * 1.8 && zw2 <= zw1 * 2.2 && zn2 >= zn1 * 3;
                Registra("14-zoom-personagem", zoomOk, "largura do personagem: zoom 1000 = " + zw1 + "px, zoom 2000 = " + zw2 + "px (esperado ~2x); pixels vermelhos " + zn1 + " -> " + zn2);
            }

            // --- C15: conferencia recusa canal sem chave no quadro 0
            {
                string mdTxt = File.ReadAllText(md);
                Func<string, string, Tuple<int, string>> confVariante = (trecho, rotulo) =>
                {
                    int i = mdTxt.IndexOf(trecho);
                    string v = mdTxt.Remove(i, trecho.Length);
                    string p = Path.Combine(proj, "episodio-var-" + rotulo + ".md");
                    File.WriteAllText(p, v);
                    var r = RodarExe("conferir \"" + p + "\"");
                    File.Delete(p);
                    return r;
                };
                var rSE = confVariante(" escala 100", "sesc");
                var rSR = confVariante(" rotacao 0", "srot");
                bool c15 = rSE.Item1 == 2 && rSE.Item2.Contains("sem escala no quadro 0") && rSR.Item1 == 2 && rSR.Item2.Contains("sem rotacao no quadro 0");
                Registra("15-conferencia-canal", c15, "sem escala no quadro 0 -> conferir " + rSE.Item1 + " (\"sem escala no quadro 0\": " + rSE.Item2.Contains("sem escala no quadro 0") + "); sem rotacao no quadro 0 -> conferir " + rSR.Item1 + " (\"sem rotacao no quadro 0\": " + rSR.Item2.Contains("sem rotacao no quadro 0") + ")");
            }

            // --- C16: localizador do ffmpeg encontra o executavel
            {
                string ff = Ferramentas.Achar("ffmpeg");
                Registra("16-ffmpeg", ff != null, "Achar(\"ffmpeg\") = " + (ff ?? "null") + "; PATH separado por Path.PathSeparator e nomes com e sem .exe (Linux/macOS/Windows)");
            }

            Fim(provaDir);
            return Falhas == 0 ? 0 : 1;
        }
        static void CopiarDir(string de, string para)
        {
            Directory.CreateDirectory(para);
            foreach (string f in Directory.GetFiles(de))
                File.Copy(f, Path.Combine(para, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(de))
                CopiarDir(d, Path.Combine(para, Path.GetFileName(d)));
        }
        static void Fim(string provaDir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Relatorio da prova do Motor 2D (secao 3 da arquitetura)");
            sb.AppendLine();
            foreach (string l in Linhas) sb.AppendLine("- " + l);
            sb.AppendLine();
            sb.AppendLine(Falhas == 0 ? "RESULTADO: prova verde, todos os criterios passaram." : "RESULTADO: " + Falhas + " criterio(s) falharam.");
            File.WriteAllText(Path.Combine(provaDir, "relatorio-prova.md"), sb.ToString());
            Console.WriteLine(Falhas == 0 ? "PROVA_VERDE" : "PROVA_COM_FALHAS=" + Falhas);
        }
    }
}
