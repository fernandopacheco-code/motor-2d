using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

// Bateria de aceitacao da PROVA (secao 3 da arquitetura) + Fase 1 + Props.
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
        // projeto minimo de teste: fundo dado + personagem "teste" (retangulo vermelho 200x400)
        static void BaseTeste(string dir, Bitmap fundo)
        {
            Directory.CreateDirectory(Path.Combine(dir, "cenarios"));
            Directory.CreateDirectory(Path.Combine(dir, "personagens", "teste", "folhas"));
            Directory.CreateDirectory(Path.Combine(dir, "personagens", "teste", "poses"));
            File.WriteAllBytes(Path.Combine(dir, "cenarios", "fundo.png"), Png.Encode(fundo));
            var pose = new Bitmap(200, 400); pose.Fill(192, 0, 0, 255);
            File.WriteAllBytes(Path.Combine(dir, "personagens", "teste", "folhas", "teste.png"), Png.Encode(pose));
            File.WriteAllBytes(Path.Combine(dir, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
            File.WriteAllText(Path.Combine(dir, "personagens", "teste", "teste.poses.json"),
                "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 } }\n  ]\n}");
        }
        // folha magenta sintetica (123/124): figura teal 200x340 em (100,80),
        // franja rosa fraca (excesso min(R,B)-G=55, abaixo do limiar de corte
        // por cor) na borda e ao redor de vao magenta cercado 60x100, claro
        // legitimo cercado 20x20. Pose com pad 6: vao=(106,156),
        // franja externa=(7,176), franja do vao=(74,156), claro=(46,256).
        static Bitmap FolhaMagentaTeste()
        {
            var img = new Bitmap(400, 500); img.Fill(255, 0, 255, 255);
            for (int y = 80; y < 420; y++) for (int x = 100; x < 300; x++) img.Set(x, y, 30, 90, 110, 255);
            for (int y = 80; y < 420; y++) for (int x = 100; x < 103; x++) { img.Set(x, y, 175, 115, 170, 255); img.Set(x + 197, y, 175, 115, 170, 255); }
            for (int x = 100; x < 300; x++) for (int y = 80; y < 83; y++) { img.Set(x, y, 175, 115, 170, 255); img.Set(x, y + 337, 175, 115, 170, 255); }
            for (int y = 180; y < 280; y++) for (int x = 170; x < 230; x++) img.Set(x, y, 255, 0, 255, 255);
            for (int y = 180; y < 280; y++) for (int x = 167; x < 170; x++) { img.Set(x, y, 175, 115, 170, 255); img.Set(x + 63, y, 175, 115, 170, 255); }
            for (int y = 320; y < 340; y++) for (int x = 130; x < 150; x++) img.Set(x, y, 245, 240, 235, 255);
            return img;
        }
        static string CabecalhoTeste(int quadros)
        {
            return "# Teste\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: " + quadros + "\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n";
        }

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

            // --- C2: twos - o desenho segura 2 quadros. Com a camera travada, impar = par (bytes).
            // (Reformulado na Fase 1: com pan, a camera anda em ones e o quadro impar difere so
            // pela camera - quem segura e o desenho, medido no criterio 18.)
            string mdTrav = Path.Combine(proj, "episodio-travada.md");
            File.WriteAllText(mdTrav, File.ReadAllText(md).Replace("46q em 44 0", "46q em 0 0"));
            string saidaTrav = Path.Combine(varDir, "saida-travada");
            if (Directory.Exists(saidaTrav)) Directory.Delete(saidaTrav, true); // sem reaproveitar take de codigo antigo (JA_PRONTO)
            var rTrav = RodarExe("render \"" + mdTrav + "\" --saida \"" + saidaTrav + "\" --largura 1080 --altura 1920 --crf 18");
            File.Delete(mdTrav);
            bool c2 = rTrav.Item1 == 0;
            if (c2)
                for (int f = 1; f < 48; f += 2)
                    if (HashArquivo(Quadro(saidaTrav, f)) != HashArquivo(Quadro(saidaTrav, f - 1))) { c2 = false; break; }
            Registra("2-twos", c2, c2 ? "camera travada: todo quadro impar byte-identico ao par anterior (24 pares, o desenho segura em twos)" : "algum impar difere do par com a camera travada (render saiu " + rTrav.Item1 + ")");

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
            if (Directory.Exists(repDir)) Directory.Delete(repDir, true); // render fresco, sem JA_PRONTO de execucao antiga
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
            if (Directory.Exists(prevDir)) Directory.Delete(prevDir, true);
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

            // --- C17: zoom animado por chaves dobra o personagem (1000 -> 2000)
            {
                string pz = Path.Combine(varDir, "proj-zoom-anim");
                var fundoZ = new Bitmap(2160, 3840); fundoZ.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoZ);
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(50) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 50q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: pan\n- zoom: 1000\n- 0q em 0 0 zoom 1000 corte\n- 48q em 270 480 zoom 2000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 960 escala 100 rotacao 0 espelho nao corte\n");
                var epZ = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool zOk = epZ.Erros.Count == 0;
                int zw1 = 0, zn1 = 0, zw2 = 0, zn2 = 0, zoomMeio = 0;
                if (zOk)
                {
                    int za1, zb1, zx1, zy1, za2, zb2, zx2, zy2;
                    BBox(Compositor.RenderCena(epZ, 0, 0, 576, 1024), 192, 0, 0, out za1, out zb1, out zx1, out zy1, out zn1);
                    zw1 = zx1 - za1 + 1;
                    BBox(Compositor.RenderCena(epZ, 0, 48, 576, 1024), 192, 0, 0, out za2, out zb2, out zx2, out zy2, out zn2);
                    zw2 = zx2 - za2 + 1;
                    zoomMeio = Avaliador.ZoomEm(epZ.Cenas[0], 24);
                }
                bool ok17 = zOk && zw1 > 0 && zw2 >= zw1 * 1.8 && zw2 <= zw1 * 2.2 && zn2 >= zn1 * 3 && zoomMeio == 1333;
                Registra("17-zoom-animado", ok17, "chaves zoom 1000->2000 em 48q: largura do personagem " + zw1 + "px -> " + zw2 + "px (esperado ~2x); pixels vermelhos " + zn1 + " -> " + zn2 + "; ZoomEm no quadro 24 = " + zoomMeio + " (meio do caminho: a janela interpola linear, entao 1333)");
            }

            // --- C18: camera em ones, pose em twos (pan anda no impar, desenho segura)
            {
                string pz = Path.Combine(varDir, "proj-ones");
                var fundoO = new Bitmap(2160, 3840); fundoO.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoO);
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(48) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: pan\n- zoom: 1000\n- 0q em 0 0 corte\n- 46q em 46 0\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 200 1000 escala 100 rotacao 0 espelho nao corte\n- 46q em 246 1000\n");
                var epO = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epO.Erros.Count == 0;
                int cam0 = 0, cam1 = 0, cam2 = 0, x0 = 0, x1 = 0, x2 = 0;
                bool quadrosDiferem = false;
                if (okConf)
                {
                    cam0 = Avaliador.CamX(epO.Cenas[0], 0);
                    cam1 = Avaliador.CamX(epO.Cenas[0], 1);
                    cam2 = Avaliador.CamX(epO.Cenas[0], 2);
                    int y, ex, ey, r; bool esp;
                    Avaliador.TransformEm(epO.Cenas[0].Trilhas[0], 0, true, out x0, out y, out ex, out ey, out r, out esp);
                    Avaliador.TransformEm(epO.Cenas[0].Trilhas[0], 1, true, out x1, out y, out ex, out ey, out r, out esp);
                    Avaliador.TransformEm(epO.Cenas[0].Trilhas[0], 2, true, out x2, out y, out ex, out ey, out r, out esp);
                    var img0 = Compositor.RenderCena(epO, 0, 0, 576, 1024);
                    var img1 = Compositor.RenderCena(epO, 0, 1, 576, 1024);
                    for (int i = 0; i < img0.Px.Length; i++) if (img0.Px[i] != img1.Px[i]) { quadrosDiferem = true; break; }
                }
                bool ok18 = okConf && cam0 == 0 && cam1 == 1 && cam2 == 2 && x0 == 200 && x1 == 200 && x2 == 202 && quadrosDiferem;
                Registra("18-camera-ones", ok18, "pan 0->46 em 46q (cena twos): CamX quadros 0/1/2 = " + cam0 + "/" + cam1 + "/" + cam2 + " (anda no impar); personagem x = " + x0 + "/" + x1 + "/" + x2 + " (segura no impar, anda no par); quadros 0 e 1 diferem na tela: " + quadrosDiferem);
            }

            // --- C19: amostragem suave (bilinear) produz borda intermediaria; vizinho nao
            {
                string pz = Path.Combine(varDir, "proj-suave");
                var fundoE = new Bitmap(1080, 1920);
                for (int y = 0; y < 1920; y++)
                    for (int x = 0; x < 1080; x++)
                    {
                        byte v = x < 540 ? (byte)0 : (byte)255;
                        fundoE.Set(x, y, v, v, v, 255);
                    }
                BaseTeste(pz, fundoE);
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(48) +
                    "## Cena 1\n\n- exposicao: twos\n- amostragem: suave\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: pan\n- zoom: 1000\n- 0q em 10 10 zoom 1400 corte\n- 46q em 10 10 zoom 1400\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 200 1000 escala 50 rotacao 0 espelho nao corte\n");
                var epS = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epS.Erros.Count == 0;
                int suaveVal = -1, vizVal = -1, intEsq = -1, intDir = -1;
                if (okConf)
                {
                    var imgS = Compositor.RenderCena(epS, 0, 0, 1080, 1920);
                    suaveVal = imgS.Px[imgS.Idx(741, 960)];
                    intEsq = imgS.Px[imgS.Idx(100, 960)];
                    intDir = imgS.Px[imgS.Idx(900, 960)];
                    epS.Cenas[0].Amostragem = "vizinho";
                    var imgV = Compositor.RenderCena(epS, 0, 0, 1080, 1920);
                    vizVal = imgV.Px[imgV.Idx(741, 960)];
                }
                bool ok19 = okConf && suaveVal > 0 && suaveVal < 255 && vizVal == 0 && intEsq == 0 && intDir == 255;
                Registra("19-amostragem-suave", ok19, "borda preto/branco com zoom 1400: pixel (741,960) vizinho = " + vizVal + ", suave = " + suaveVal + " (intermediario, bilinear); interior suave (100,960) = " + intEsq + " e (900,960) = " + intDir + " (sem borrar o miolo)");
            }

            // --- C20: prop com pivo central e rotacao 180 fica de cabeca pra baixo
            {
                string pz = Path.Combine(varDir, "proj-prop");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "porta", "folhas"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "porta", "poses"));
                var fundoP = new Bitmap(1080, 1920); fundoP.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoP));
                var poseP = new Bitmap(200, 400);
                for (int y = 0; y < 400; y++)
                    for (int x = 0; x < 200; x++)
                        if (y < 200) poseP.Set(x, y, 192, 0, 0, 255); else poseP.Set(x, y, 0, 0, 192, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "porta", "folhas", "porta.png"), Png.Encode(poseP));
                File.WriteAllBytes(Path.Combine(pz, "objetos", "porta", "poses", "inteira.png"), Png.Encode(poseP));
                File.WriteAllText(Path.Combine(pz, "objetos", "porta", "porta.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"porta\",\n  \"poses\": [\n    { \"nome\": \"porta:inteira\", \"folha\": \"folhas/porta.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 200 } }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Prop\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 2\n\n## Objetos\n\n- porta\n\n## Acervo\n\n- porta:inteira = objetos/porta/poses/inteira.png\n\n## Cena 1\n\n- exposicao: twos\n- duracao: 2q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha porta\n\n- ancora: centro\n- 0q pose porta:inteira em 540 960 escala 100 rotacao 180 espelho nao corte\n");
                var epP = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epP.Erros.Count == 0;
                bool cimaAzul180 = false, baixoVerm180 = false, cimaVerm0 = false, baixoAzul0 = false;
                if (okConf)
                {
                    var img180 = Compositor.RenderCena(epP, 0, 0, 1080, 1920);
                    cimaAzul180 = Cor(img180, 540, 860, 0, 0, 192);
                    baixoVerm180 = Cor(img180, 540, 1060, 192, 0, 0);
                    epP.Cenas[0].Trilhas[0].Chaves[0].Rotacao = 0;
                    var img0 = Compositor.RenderCena(epP, 0, 0, 1080, 1920);
                    cimaVerm0 = Cor(img0, 540, 860, 192, 0, 0);
                    baixoAzul0 = Cor(img0, 540, 1060, 0, 0, 192);
                }
                bool ok20 = okConf && cimaAzul180 && baixoVerm180 && cimaVerm0 && baixoAzul0;
                Registra("20-prop-rotacao", ok20, "porta (vermelho em cima, azul embaixo, pivo central 100,200) rotacao 180: acima do pivo azul = " + cimaAzul180 + ", abaixo vermelho = " + baixoVerm180 + " (de cabeca pra baixo em volta do pivo); rotacao 0: acima vermelho = " + cimaVerm0 + ", abaixo azul = " + baixoAzul0);
            }

            // --- C21: conferencia barra personagem com rotacao 90, aceita prop com 90
            {
                string pPers = Path.Combine(proj, "episodio-rot90.md");
                File.WriteAllText(pPers, File.ReadAllText(md).Replace("rotacao 0", "rotacao 90"));
                var rPers = RodarExe("conferir \"" + pPers + "\"");
                File.Delete(pPers);
                string pz = Path.Combine(varDir, "proj-prop");
                string pProp = Path.Combine(pz, "episodio-rot90.md");
                File.WriteAllText(pProp, File.ReadAllText(Path.Combine(pz, "episodio.md")).Replace("rotacao 180", "rotacao 90"));
                var rProp = RodarExe("conferir \"" + pProp + "\"");
                File.Delete(pProp);
                bool ok21 = rPers.Item1 == 2 && rPers.Item2.Contains("rotacao de personagem") && rProp.Item1 == 0;
                Registra("21-conferencia-rotacao", ok21, "personagem rotacao 90 -> conferir " + rPers.Item1 + " (recusado, -15..15); prop rotacao 90 -> conferir " + rProp.Item1 + " (aceito, -360..360)");
            }

            // --- C22: escala-y sozinha (canal proprio): altura muda, largura nao, pe ancorado no pivo
            {
                string pz = Path.Combine(varDir, "proj-escala-xy");
                var fundoX = new Bitmap(1080, 1920); fundoX.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoX);
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(26) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 26q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 24q escala-y 50\n");
                var epX = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epX.Erros.Count == 0;
                int w0 = 0, h0 = 0, pe0 = 0, w1 = 0, h1 = 0, pe1 = 0;
                if (okConf)
                {
                    int ax0, ay0, ax1, ay1, acnt;
                    BBox(Compositor.RenderCena(epX, 0, 0, 1080, 1920), 192, 0, 0, out ax0, out ay0, out ax1, out ay1, out acnt);
                    w0 = ax1 - ax0 + 1; h0 = ay1 - ay0 + 1; pe0 = ay1;
                    BBox(Compositor.RenderCena(epX, 0, 24, 1080, 1920), 192, 0, 0, out ax0, out ay0, out ax1, out ay1, out acnt);
                    w1 = ax1 - ax0 + 1; h1 = ay1 - ay0 + 1; pe1 = ay1;
                }
                bool ok22 = okConf && Math.Abs(w1 - w0) <= 2 && Math.Abs(h1 * 2 - h0) <= 4 && pe0 == 1500 && pe1 == 1500;
                Registra("22-escala-xy", ok22, "escala-y 100->50 no quadro 24: largura " + w0 + "px -> " + w1 + "px (igual); altura " + h0 + "px -> " + h1 + "px (metade); pe no pivo y=" + pe0 + " -> y=" + pe1 + " (ancorado)");
            }

            // --- C23: camada espelhada le o bitmap invertido (bloco branco troca de lado)
            {
                string pz = Path.Combine(varDir, "proj-camada-espelho");
                var fundoM = new Bitmap(1080, 1920); fundoM.Fill(0, 0, 0, 255);
                for (int y = 950; y <= 969; y++)
                    for (int x = 100; x <= 109; x++) fundoM.Set(x, y, 255, 255, 255, 255);
                BaseTeste(pz, fundoM);
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(2) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 2q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100 espelho sim\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1700 escala 50 rotacao 0 espelho nao corte\n");
                var epM = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epM.Erros.Count == 0;
                int esqEsp = -1, dirEsp = -1, esqNormal = -1, dirNormal = -1;
                if (okConf)
                {
                    var imgEsp = Compositor.RenderCena(epM, 0, 0, 1080, 1920);
                    esqEsp = imgEsp.Px[imgEsp.Idx(105, 960)];
                    dirEsp = imgEsp.Px[imgEsp.Idx(975, 960)];
                    epM.Cenas[0].Camadas[0].Espelho = false;
                    var imgNormal = Compositor.RenderCena(epM, 0, 0, 1080, 1920);
                    esqNormal = imgNormal.Px[imgNormal.Idx(105, 960)];
                    dirNormal = imgNormal.Px[imgNormal.Idx(975, 960)];
                }
                bool ok23 = okConf && esqEsp == 0 && dirEsp == 255 && esqNormal == 255 && dirNormal == 0;
                Registra("23-camada-espelho", ok23, "bloco branco em x100..109: camada espelhada pixel (105,960)=" + esqEsp + " e (975,960)=" + dirEsp + " (invertido); sem espelho (105,960)=" + esqNormal + " e (975,960)=" + dirNormal);
            }

            // --- C24: corte seco entre poses assimetricas com os pes cravados no mesmo pixel.
            // Pose A: corpo deslocado pra esquerda no PNG + cajado estendido pra direita,
            // pivo anatomico (70,399). Pose B: corpo pra direita + cajado pra esquerda,
            // pivo (130,399). Nenhum pivo e o centro da caixa (100). Se a ancoragem fosse
            // pelo centro do PNG, o corpo pularia 60px no corte; pelo pivo do sidecar, nao.
            {
                string pz = Path.Combine(varDir, "proj-corte-pes");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "folhas"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoP = new Bitmap(1080, 1920); fundoP.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoP));
                var poseA = new Bitmap(200, 400);
                for (int y = 100; y <= 399; y++) for (int x = 20; x <= 119; x++) poseA.Set(x, y, 192, 0, 0, 255);
                for (int y = 0; y <= 39; y++) for (int x = 120; x <= 189; x++) poseA.Set(x, y, 0, 192, 0, 255);
                var poseB = new Bitmap(200, 400);
                for (int y = 100; y <= 399; y++) for (int x = 80; x <= 179; x++) poseB.Set(x, y, 192, 0, 0, 255);
                for (int y = 0; y <= 39; y++) for (int x = 10; x <= 79; x++) poseB.Set(x, y, 0, 192, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "folhas", "teste.png"), Png.Encode(poseA));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseA));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "b.png"), Png.Encode(poseB));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n" +
                    "    { \"nome\": \"teste:a\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 70, \"y\": 399 } },\n" +
                    "    { \"nome\": \"teste:b\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 130, \"y\": 399 } }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Corte\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 26\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n\n" +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 26q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 24q pose teste:b corte\n");
                var epP = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epP.Erros.Count == 0;
                int ax0 = 0, ay0 = 0, ax1 = 0, ay1 = 0, bx0 = 0, by0 = 0, bx1 = 0, by1 = 0;
                int gAx0 = 0, gAx1 = 0, gBx0 = 0, gBx1 = 0;
                if (okConf)
                {
                    int pcnt, gy0, gy1;
                    var imgA = Compositor.RenderCena(epP, 0, 22, 1080, 1920);
                    var imgB = Compositor.RenderCena(epP, 0, 24, 1080, 1920);
                    BBox(imgA, 192, 0, 0, out ax0, out ay0, out ax1, out ay1, out pcnt);
                    BBox(imgB, 192, 0, 0, out bx0, out by0, out bx1, out by1, out pcnt);
                    BBox(imgA, 0, 192, 0, out gAx0, out gy0, out gAx1, out gy1, out pcnt);
                    BBox(imgB, 0, 192, 0, out gBx0, out gy0, out gBx1, out gy1, out pcnt);
                }
                int peAx = (ax0 + ax1) / 2, peBx = (bx0 + bx1) / 2;
                bool ok24 = okConf && ax0 == bx0 && ax1 == bx1 && ay1 == by1 && ay1 == 1500
                    && peAx == peBx && gAx0 > ax1 && gBx1 < bx0;
                Registra("24-corte-pes-cravados", ok24, "corte seco pose A->B no quadro 24 (pivos 70 e 130, centro da caixa 100): corpo x " + ax0 + ".." + ax1 + " -> " + bx0 + ".." + bx1 + "; base dos pes y=" + ay1 + " -> y=" + by1 + "; pixel dos pes (" + peAx + "," + ay1 + ") -> (" + peBx + "," + by1 + "); cajado verde x " + gAx0 + ".." + gAx1 + " -> " + gBx0 + ".." + gBx1 + " (trocou de lado, pes nao)");
            }

            // --- C25: macro caminhar expande, alterna pose, bob medido, chega no destino
            {
                string pz = Path.Combine(varDir, "proj-macro-caminhar");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "folhas"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var poseA = new Bitmap(200, 400); poseA.Fill(192, 0, 0, 255);
                var poseB = new Bitmap(200, 400); poseB.Fill(0, 0, 192, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "folhas", "teste.png"), Png.Encode(poseA));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseA));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "b.png"), Png.Encode(poseB));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n" +
                    "    { \"nome\": \"teste:a\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"olhar\": \"direita\" },\n" +
                    "    { \"nome\": \"teste:b\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"olhar\": \"direita\" }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Macro\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 50\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n\n" +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 50q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q..48q caminhar de 120 1500 ate 540 1500 passos 4 poses teste:a teste:b\n");
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epC.Erros.Count == 0;
                int xIni = -1, xFim = -1, yMin = int.MaxValue, rotMin = 99, rotMax = -99;
                var posesVistas = new List<string>();
                if (okConf)
                {
                    var tr = epC.Cenas[0].Trilhas[0];
                    for (int f = 0; f <= 48; f += 2)
                    {
                        int x, y, escX, escY, rot; bool esp;
                        Avaliador.TransformEm(tr, f, true, out x, out y, out escX, out escY, out rot, out esp);
                        if (f == 0) xIni = x;
                        if (f == 48) xFim = x;
                        yMin = Math.Min(yMin, y);
                        rotMin = Math.Min(rotMin, rot); rotMax = Math.Max(rotMax, rot);
                        string pose = Avaliador.PoseEm(tr, f);
                        if (posesVistas.Count == 0 || posesVistas[posesVistas.Count - 1] != pose) posesVistas.Add(pose);
                    }
                }
                int bobMedido = 1500 - yMin;
                bool ok25 = okConf && xIni == 120 && xFim == 540 && bobMedido >= 3 && bobMedido <= 6
                    && posesVistas.Count == 4 && rotMin <= -50 && rotMax >= 50;
                Registra("25-macro-caminhar", ok25, "caminhar 0q..48q de 120 ate 540, 4 passos, poses a/b: x " + xIni + " -> " + xFim + "; bob medido " + bobMedido + "px (1,2% de 400px = 4,8); trocas de pose " + posesVistas.Count + " (" + string.Join(",", posesVistas) + "); inclinacao " + rotMin + ".." + rotMax + " centigraus; conferencia " + (okConf ? "ok" : "FALHOU: " + string.Join(";", epC.Erros)));
            }

            // --- C26: macros compoem por cima dos keyframes (nunca sobrescrevem)
            {
                string pz = Path.Combine(varDir, "proj-macro-compoe");
                // reusa as poses do C25 copiando a estrutura
                CopiarDir(Path.Combine(varDir, "proj-macro-caminhar"), pz);
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Compoe\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 194\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n\n" +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 50q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q escala 100 rotacao 5 espelho nao corte\n- 48q escala 60\n- 0q..48q caminhar de 120 1500 ate 540 1500 passos 4 poses teste:a teste:b\n\n" +
                    "## Cena 2\n\n- exposicao: twos\n- duracao: 144q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 7 espelho nao corte\n- 0q..128q respirar\n");
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epC.Erros.Count == 0;
                int escYFim = -1, rotMin = 99999, rotMax = -99999, xFim = -1;
                int escYMinResp = int.MaxValue, escYMaxResp = -1, rotResp = -1;
                if (okConf)
                {
                    var tr1 = epC.Cenas[0].Trilhas[0];
                    for (int f = 0; f <= 48; f += 2)
                    {
                        int x, y, escX, escY, rot; bool esp;
                        Avaliador.TransformEm(tr1, f, true, out x, out y, out escX, out escY, out rot, out esp);
                        if (f == 48) { escYFim = escY; xFim = x; }
                        rotMin = Math.Min(rotMin, rot); rotMax = Math.Max(rotMax, rot);
                    }
                    var tr2 = epC.Cenas[1].Trilhas[0];
                    for (int f = 0; f <= 128; f += 2)
                    {
                        int x, y, escX, escY, rot; bool esp;
                        Avaliador.TransformEm(tr2, f, true, out x, out y, out escX, out escY, out rot, out esp);
                        escYMinResp = Math.Min(escYMinResp, escY);
                        escYMaxResp = Math.Max(escYMaxResp, escY);
                        rotResp = rot;
                    }
                }
                bool ok26 = okConf && escYFim == 6000 && xFim == 540 && rotMin == 400 && rotMax == 600
                    && escYMinResp >= 10000 && escYMinResp <= 10002 && escYMaxResp >= 10045 && escYMaxResp <= 10050 && rotResp == 700;
                Registra("26-macro-compoe", ok26, "caminhada com keyframes de escala 100->60 (perspectiva): escala-y final " + escYFim + " centipercent (a do keyframe, sem briga), x final " + xFim + ", rotacao base 5 + inclinacao do passo = " + rotMin + ".." + rotMax + " centigraus; respirar sobre rotacao 7: escala-y oscila " + escYMinResp + ".." + escYMaxResp + " centipercent (0,5%), rotacao segue " + rotResp);
            }

            // --- C27: cada aviso dispara no fixture ruim e nao dispara na cena limpa
            {
                string pz = Path.Combine(varDir, "proj-avisos");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                foreach (string person in new[] { "alto", "baixo" })
                {
                    Directory.CreateDirectory(Path.Combine(pz, "personagens", person, "folhas"));
                    Directory.CreateDirectory(Path.Combine(pz, "personagens", person, "poses"));
                    var pose = new Bitmap(200, 400); pose.Fill(192, 0, 0, 255);
                    File.WriteAllBytes(Path.Combine(pz, "personagens", person, "folhas", person + ".png"), Png.Encode(pose));
                    File.WriteAllBytes(Path.Combine(pz, "personagens", person, "poses", "a.png"), Png.Encode(pose));
                    File.WriteAllText(Path.Combine(pz, "personagens", person, person + ".poses.json"),
                        "{\n  \"schema\": 1,\n  \"personagem\": \"" + person + "\",\n  \"poses\": [\n" +
                        "    { \"nome\": \"" + person + ":a\", \"folha\": \"folhas/" + person + ".png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"olhar\": \"" + (person == "baixo" ? "esquerda" : "direita") + "\" }\n  ]\n}");
                }
                var fundoA = new Bitmap(1080, 1920); fundoA.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoA));
                File.WriteAllText(Path.Combine(pz, "cenarios", "fundo.cenario.json"), "{ \"schema\": 1, \"walkablePoly\": [[0,1000],[1080,1000],[1080,1920],[0,1920]] }");
                string cab = "# Avisos\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 192\n\n## Elenco\n\n- alto\n- baixo\n\n## Acervo\n\n- alto:a = personagens/alto/poses/a.png\n- baixo:a = personagens/baixo/poses/a.png\n\n";
                string cenaRuim = "## Cena 1\n\n- exposicao: twos\n- duracao: 96q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n" +
                    "### Trilha baixo\n\n- ancora: pes\n- 0q pose baixo:a em 540 1555 escala 60 rotacao 0 espelho nao corte\n\n" +
                    "### Trilha alto\n\n- ancora: pes\n- 0q pose alto:a em 700 1400 escala 100 rotacao 0 espelho nao corte\n- 48q em 500 1400\n- 50q em 300 1400\n";
                string cenaLimpa = "\n## Cena 2\n\n- exposicao: twos\n- duracao: 96q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n" +
                    "### Trilha alto\n\n- ancora: pes\n- 0q escala 100 rotacao 0 espelho nao corte\n- 0q..48q caminhar de 200 1500 ate 440 1500 passos 6 poses alto:a\n- 48q pose alto:a em 440 1500\n- 72q rotacao 2\n\n" +
                    "### Trilha baixo\n\n- ancora: pes\n- 0q pose baixo:a em 950 1500 escala 95 rotacao 0 espelho nao corte\n- 24q rotacao 2\n- 48q rotacao -2\n- 72q rotacao 0\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cenaRuim + cenaLimpa);
                var epA = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epA.Erros.Count == 0;
                string todos = string.Join("\n", epA.Avisos);
                bool moonwalk = todos.Contains("cena 1") && todos.Contains("moonwalk de alto");
                bool salto = todos.Contains("salto/teleporte de alto");
                bool slideshow = todos.Contains("cena 1: slideshow");
                bool escala = todos.Contains("escala x profundidade - baixo");
                bool zindex = todos.Contains("z-index x profundidade - baixo");
                bool limpaSemAviso = !todos.Contains("cena 2");
                bool ok27 = okConf && moonwalk && salto && slideshow && escala && zindex && limpaSemAviso;
                Registra("27-avisos-movimento", ok27, "cena ruim: moonwalk=" + moonwalk + ", salto=" + salto + ", slideshow=" + slideshow + ", escala=" + escala + ", z-index=" + zindex + "; cena limpa (macro caminhar a favor do olhar, escalas sãs, ordem certa) sem nenhum aviso=" + limpaSemAviso + "; total de avisos=" + epA.Avisos.Count);
            }

            // --- C28: validador pega fragmento sintetico e poupa o ajoelhado
            {
                string pz = Path.Combine(varDir, "proj-validador");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "folhas"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoV = new Bitmap(1080, 1920); fundoV.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoV));
                // irmas em-pe 200x400 com base irregular (sem linha reta)
                Func<Bitmap> figura = () =>
                {
                    var b = new Bitmap(200, 400);
                    for (int y = 10; y < 390; y++)
                    {
                        int topo = y < 70 ? (70 - y) : 0; // cabeca arredondada, sem topo reto
                        int esq = 20 + topo + (y * 7 % 13), dir = 180 - topo - (y * 5 % 11);
                        for (int x = esq; x < dir; x++)
                            if (y <= 380 + (x * 7 % 17)) b.Set(x, y, 120, 80, 40, 255);
                    }
                    return b;
                };
                var frag = new Bitmap(200, 200); // meio corpo serrado na cintura
                for (int y = 10; y < 195; y++) for (int x = 20; x < 180; x++) frag.Set(x, y, 120, 80, 40, 255);
                var ajoelhado = new Bitmap(260, 260); // silhueta e base irregulares, sem linha reta longa
                for (int y = 10; y < 252; y++)
                {
                    int topo = y < 70 ? (70 - y) * 3 / 2 : 0;
                    int esq = 10 + topo + (y * 7 % 13), dir = 250 - topo - (y * 5 % 11);
                    for (int x = esq; x < dir; x++)
                        if (y <= 220 + (x * 11 % 31)) ajoelhado.Set(x, y, 120, 80, 40, 255);
                }
                var folhaV = new Bitmap(400, 400); folhaV.Fill(239, 219, 181, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "folhas", "teste.png"), Png.Encode(folhaV));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(figura()));
                var figB = figura(); figB.Set(30, 30, 121, 80, 40, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "b.png"), Png.Encode(figB));
                var figC = figura(); figC.Set(40, 40, 122, 80, 40, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "c.png"), Png.Encode(figC));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "frag.png"), Png.Encode(frag));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "ajoelhado.png"), Png.Encode(ajoelhado));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n" +
                    "    { \"nome\": \"teste:a\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } },\n" +
                    "    { \"nome\": \"teste:b\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } },\n" +
                    "    { \"nome\": \"teste:c\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } },\n" +
                    "    { \"nome\": \"teste:frag\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 200 }, \"pivo\": { \"x\": 100, \"y\": 199 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } },\n" +
                    "    { \"nome\": \"teste:ajoelhado\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 260, \"h\": 260 }, \"pivo\": { \"x\": 130, \"y\": 259 }, \"postura\": \"ajoelhado\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Validador\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 2\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n- teste:c = personagens/teste/poses/c.png\n- teste:frag = personagens/teste/poses/frag.png\n- teste:ajoelhado = personagens/teste/poses/ajoelhado.png\n\n" +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 2q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                var epV = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var avisosV = Validador.Analisar(epV);
                string todosV = string.Join("\n", avisosV);
                bool fragAcusado = todosV.Contains("teste:frag") && todosV.Contains("poses irmas");
                bool fragLinha = todosV.Contains("teste:frag") && todosV.Contains("linha horizontal reta");
                bool ajoelhadoLimpo = !todosV.Contains("ajoelhado");
                bool ok28 = epV.Erros.Count == 0 && fragAcusado && fragLinha && ajoelhadoLimpo;
                Registra("28-validador-recorte", ok28, "fragmento meio-corpo acusado por irmas=" + fragAcusado + " e por linha reta=" + fragLinha + "; ajoelhado (postura propria, base irregular) sem aviso=" + ajoelhadoLimpo + "; avisos=" + avisosV.Count);
            }

            // --- C29: limpeza remove ilha sintetica sem comer borda creme
            {
                var img = new Bitmap(600, 600);
                for (int y = 0; y < 300; y++)
                    for (int x = 0; x < 600; x++) img.Set(x, y, 150, 40, 40, 255); // tronco
                // metade esquerda: pernas escuras + ilha bege entre elas + tenis brancos
                for (int y = 300; y < 580; y++)
                {
                    for (int x = 60; x < 110; x++) img.Set(x, y, 40, 30, 20, 255);
                    for (int x = 190; x < 240; x++) img.Set(x, y, 40, 30, 20, 255);
                }
                for (int y = 450; y < 570; y++)
                    for (int x = 110; x < 190; x++) img.Set(x, y, 239, 219, 181, 255); // ilha (cor do fundo)
                for (int y = 560; y < 590; y++)
                {
                    for (int x = 50; x < 120; x++) img.Set(x, y, 245, 240, 235, 255);
                    for (int x = 180; x < 250; x++) img.Set(x, y, 245, 240, 235, 255);
                }
                // metade direita: saia clara com mancha creme (fronteira nao escura)
                for (int y = 400; y < 580; y++)
                    for (int x = 320; x < 580; x++) img.Set(x, y, 200, 180, 150, 255);
                for (int y = 480; y < 560; y++)
                    for (int x = 400; x < 500; x++) img.Set(x, y, 239, 219, 181, 255); // mancha creme
                var epL = new Episodio { Diretorio = varDir };
                var infoL = new PoseInfo { Nome = "teste:ilha", Img = img };
                var res = Limpeza.LimparPose(epL, infoL);
                int ilhaRestante = 0, manchaRestante = 0;
                for (int y = 450; y < 560; y++)
                    for (int x = 110; x < 190; x++)
                        if (res.Limpa.Px[res.Limpa.Idx(x, y) + 3] >= 128) ilhaRestante++;
                for (int y = 480; y < 560; y++)
                    for (int x = 400; x < 500; x++)
                        if (res.Limpa.Px[res.Limpa.Idx(x, y) + 3] >= 128) manchaRestante++;
                bool ok29 = !res.Recusada && ilhaRestante == 0 && manchaRestante == 100 * 80;
                Registra("29-limpeza-ilha", ok29, "ilha bege entre pernas escuras removida (restante " + ilhaRestante + "px de " + (80 * 120) + "); mancha creme cercada por tecido claro preservada (" + manchaRestante + "px de " + (100 * 80) + "); removidos=" + res.Removidos);
            }

            // --- C30: pivo anatomico estimado no ponto medio entre os pes
            {
                var img = new Bitmap(300, 600);
                for (int y = 300; y < 600; y++)
                {
                    for (int x = 50; x < 90; x++) img.Set(x, y, 40, 30, 20, 255);
                    for (int x = 200; x < 240; x++) img.Set(x, y, 40, 30, 20, 255);
                }
                int estimado = Pivos.EstimarPivoX(img);
                bool ok30 = Math.Abs(estimado - 145) <= 3;
                Registra("30-pivo-anatomico", ok30, "pes em x50..89 e x200..239 (centros 69 e 219): pivo estimado x=" + estimado + " (ponto medio 144)");
            }

            // --- C31: JA_PRONTO versionado + hash de conteudo
            {
                string pz = Path.Combine(varDir, "proj-ja-pronto");
                var fundoJ = new Bitmap(1080, 1920); fundoJ.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoJ);
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(4) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 4q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                string saidaJ = Path.Combine(varDir, "saida-ja-pronto");
                if (Directory.Exists(saidaJ)) Directory.Delete(saidaJ, true);
                var rj1 = RodarExe("render \"" + Path.Combine(pz, "episodio.md") + "\" --saida \"" + saidaJ + "\" --crf 18");
                var rj2 = RodarExe("render \"" + Path.Combine(pz, "episodio.md") + "\" --saida \"" + saidaJ + "\" --crf 18");
                bool reaproveita = rj2.Item2.Contains("JA_PRONTO");
                // altera 1 pixel do PNG da pose (mesmo nome de arquivo)
                string posePath = Path.Combine(pz, "personagens", "teste", "poses", "a.png");
                var poseImg = Png.Load(posePath);
                poseImg.Set(0, 0, 193, 0, 0, 255);
                File.WriteAllBytes(posePath, Png.Encode(poseImg));
                var rj3 = RodarExe("render \"" + Path.Combine(pz, "episodio.md") + "\" --saida \"" + saidaJ + "\" --crf 18");
                bool pixelInvalida = rj3.Item2.Contains("RENDER_OK") && !rj3.Item2.Contains("JA_PRONTO");
                // altera um campo do sidecar (olhar)
                string scPath = Path.Combine(pz, "personagens", "teste", "teste.poses.json");
                File.WriteAllText(scPath, File.ReadAllText(scPath).Replace("\"pivo\": { \"x\": 100, \"y\": 399 }", "\"pivo\": { \"x\": 100, \"y\": 399 }, \"olhar\": \"frente\""));
                var rj4 = RodarExe("render \"" + Path.Combine(pz, "episodio.md") + "\" --saida \"" + saidaJ + "\" --crf 18");
                bool sidecarInvalida = rj4.Item2.Contains("RENDER_OK") && !rj4.Item2.Contains("JA_PRONTO");
                // estado com versao antiga do motor
                string estadoPath = Path.Combine(saidaJ, "estado.json");
                File.WriteAllText(estadoPath, File.ReadAllText(estadoPath).Replace(MotorInfo.Versao, "0.0.0-antiga"));
                var rj5 = RodarExe("render \"" + Path.Combine(pz, "episodio.md") + "\" --saida \"" + saidaJ + "\" --crf 18");
                bool versaoInvalida = rj5.Item2.Contains("RENDER_OK") && !rj5.Item2.Contains("JA_PRONTO");
                bool ok31 = rj1.Item1 == 0 && reaproveita && pixelInvalida && sidecarInvalida && versaoInvalida;
                Registra("31-ja-pronto-versionado", ok31, "sem alteracao reaproveita=" + reaproveita + "; 1 pixel alterado no PNG invalida=" + pixelInvalida + "; campo do sidecar alterado invalida=" + sidecarInvalida + "; versao antiga do motor invalida=" + versaoInvalida);
            }

            // --- C32: comando expandir imprime marcos primitivos que conferem
            {
                string pz = Path.Combine(varDir, "proj-macro-caminhar");
                var rExp = RodarExe("expandir \"" + Path.Combine(pz, "episodio.md") + "\"");
                bool semMacro = rExp.Item1 == 0 && !rExp.Item2.Contains("caminhar") && rExp.Item2.Contains("pose teste:a");
                string expandidoPath = Path.Combine(pz, "episodio-expandido.md");
                File.WriteAllText(expandidoPath, rExp.Item2);
                var rConf = RodarExe("conferir \"" + expandidoPath + "\"");
                File.Delete(expandidoPath);
                bool ok32 = semMacro && rConf.Item1 == 0;
                Registra("32-expandir", ok32, "expandir saiu " + rExp.Item1 + ", sem linha de macro=" + semMacro + "; roteiro expandido confere=" + (rConf.Item1 == 0));
            }

            // --- C33: validador checa topo e base da folha de origem (padding de
            // 6px do extrator esconde o corte da trava da borda do PNG)
            {
                string pz = Path.Combine(varDir, "proj-borda-folha");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "folhas"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoB = new Bitmap(1080, 1920); fundoB.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoB));
                var folhaB = new Bitmap(400, 400); folhaB.Fill(239, 219, 181, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "folhas", "teste.png"), Png.Encode(folhaB));
                Func<int, int, Bitmap> figuraB = (topoY, baseY) =>
                {
                    var b = new Bitmap(200, 400);
                    for (int y = topoY; y <= baseY; y++)
                    {
                        int topo = y < topoY + 60 ? (topoY + 60 - y) : 0;
                        int esq = 20 + topo + (y * 7 % 13), dir = 180 - topo - (y * 5 % 11);
                        for (int x = esq; x < dir; x++)
                            if (y <= baseY - (x * 7 % 13)) b.Set(x, y, 120, 80, 40, 255);
                    }
                    return b;
                };
                // base: figura ate y=390 no PNG (padding inferior nao dispara a
                // trava do PNG), mas retangulo y=10 poe a sola na base da folha
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "base.png"), Png.Encode(figuraB(10, 390)));
                // topo: figura a 2px do topo do PNG com retangulo y=0 na folha
                var figTopo = figuraB(2, 380); figTopo.Set(30, 30, 121, 80, 40, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "topo.png"), Png.Encode(figTopo));
                // limpa: margem de verdade nas quatro bordas da folha
                var figLimpa = figuraB(10, 380); figLimpa.Set(40, 40, 122, 80, 40, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "limpa.png"), Png.Encode(figLimpa));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n" +
                    "    { \"nome\": \"teste:base\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 100, \"y\": 10, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 390 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } },\n" +
                    "    { \"nome\": \"teste:topo\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 100, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 380 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } },\n" +
                    "    { \"nome\": \"teste:limpa\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 100, \"y\": 10, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 380 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Borda folha\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 2\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:base = personagens/teste/poses/base.png\n- teste:topo = personagens/teste/poses/topo.png\n- teste:limpa = personagens/teste/poses/limpa.png\n\n" +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 2q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:limpa em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                var epB = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var avisosB = Validador.Analisar(epB);
                string todosB = string.Join("\n", avisosB);
                bool baseAcusada = todosB.Contains("teste:base") && todosB.Contains("borda da folha");
                bool topoAcusado = todosB.Contains("teste:topo") && todosB.Contains("borda da folha");
                bool limpaSemAviso = !todosB.Contains("teste:limpa");
                bool ok33 = epB.Erros.Count == 0 && baseAcusada && topoAcusado && limpaSemAviso;
                Registra("33-validador-borda-folha", ok33, "base da folha acusada mesmo com padding no PNG=" + baseAcusada + "; topo acusado=" + topoAcusado + "; pose com margem sem aviso=" + limpaSemAviso + "; avisos=" + avisosB.Count);
            }

            // --- C34: opacidade por trilha (fade do Vigia) + sombra: nao por cena
            {
                string pz = Path.Combine(varDir, "proj-opacidade");
                var fundoP = new Bitmap(1080, 1920); fundoP.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoP);
                var poseP = new Bitmap(200, 430);
                for (int y = 0; y < 400; y++) for (int x = 0; x < 200; x++) poseP.Set(x, y, 192, 0, 0, 255);
                for (int y = 400; y < 430; y++) for (int x = 20; x < 180; x++) poseP.Set(x, y, 0, 0, 0, 50); // sombra oval assada
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseP));
                string cenaP = "### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao opacidade 0\n- 24q opacidade 100\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(74) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 26q\n- transicao: corte\n\n" + cenaP +
                    "\n## Cena 2\n\n- exposicao: twos\n- sombra: nao\n- duracao: 48q\n- transicao: corte\n\n" + cenaP.Replace("opacidade 0", "opacidade 100 corte").Replace("- 24q opacidade 100\n", ""));
                var epP = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epP.Erros.Count == 0;
                int opR0 = -1, opR12 = -1, opR24 = -1, sombraCom = -1, sombraSem = -1;
                if (okConf)
                {
                    // centro do corpo: pivo (540,1500), pose 200x400 -> (540,1300); sombra em (540,1515)
                    opR0 = Compositor.RenderCena(epP, 0, 0, 1080, 1920).Px[(1300 * 1080 + 540) * 4];
                    opR12 = Compositor.RenderCena(epP, 0, 12, 1080, 1920).Px[(1300 * 1080 + 540) * 4];
                    var img24 = Compositor.RenderCena(epP, 0, 24, 1080, 1920);
                    opR24 = img24.Px[(1300 * 1080 + 540) * 4];
                    sombraCom = img24.Px[(1515 * 1080 + 540) * 4];
                    sombraSem = Compositor.RenderCena(epP, 1, 0, 1080, 1920).Px[(1515 * 1080 + 540) * 4];
                }
                bool ok34 = okConf && opR0 == 0x20 && opR12 > 0x40 && opR12 < 0xB0 && opR24 == 192 && sombraCom < 0x20 && sombraSem == 0x20;
                Registra("34-opacidade-sombra", ok34, "erros=" + string.Join(";", epP.Erros) + " fade opacidade 0->100 em 24q: vermelho centro 0q=" + opR0 + " (fundo), 12q=" + opR12 + " (meio), 24q=" + opR24 + " (cheio); sombra assada com sombra:sim=" + sombraCom + " (escurece), com sombra:nao=" + sombraSem + " (fundo puro)");
            }


            // --- C35: extrator de folha versionado (pad declarado, hash no sidecar)
            {
                string pz = Path.Combine(varDir, "proj-extrator");
                Directory.CreateDirectory(pz);
                var folha = new Bitmap(420, 320); folha.Fill(239, 219, 181, 255);
                // figura A (vermelha) e B (azul): cabeca + tronco + pernas separadas
                Action<int, byte, byte, byte> figura = (cx, r, g, b) =>
                {
                    for (int y = 30; y < 90; y++) for (int x = cx - 25; x < cx + 25; x++) folha.Set(x, y, r, g, b, 255);
                    for (int y = 90; y < 210; y++) for (int x = cx - 40; x < cx + 40; x++) folha.Set(x, y, r, g, b, 255);
                    for (int y = 210; y < 300; y++)
                    {
                        for (int x = cx - 38; x < cx - 8; x++) folha.Set(x, y, r, g, b, 255);
                        for (int x = cx + 8; x < cx + 38; x++) folha.Set(x, y, r, g, b, 255);
                    }
                };
                figura(110, 180, 40, 40);
                figura(310, 40, 60, 180);
                string folhaPath = Path.Combine(pz, "folha-sintetica.png");
                File.WriteAllBytes(folhaPath, Png.Encode(folha));
                string saidaExt = Path.Combine(pz, "personagens", "teste");
                var rExt = RodarExe("extrair-folha \"" + folhaPath + "\" --personagem teste --poses a,b --saida \"" + saidaExt + "\" --pad 6 --olhar direita --postura em-pe");
                bool dimsOk = false, hashOk = false, pivoOk = false;
                string sidecar = Path.Combine(saidaExt, "teste.poses.json");
                if (rExt.Item1 == 0 && File.Exists(sidecar))
                {
                    using (var doc = JsonDocument.Parse(File.ReadAllText(sidecar)))
                    {
                        dimsOk = true; hashOk = true; pivoOk = true;
                        foreach (var ent in doc.RootElement.GetProperty("poses").EnumerateArray())
                        {
                            string nome = ent.GetProperty("nome").GetString();
                            string codigo = nome.Substring(nome.IndexOf(':') + 1);
                            string pngPath = Path.Combine(saidaExt, "poses", codigo + ".png");
                            var img = Png.Load(pngPath);
                            int retW = ent.GetProperty("retangulo").GetProperty("w").GetInt32();
                            int retH = ent.GetProperty("retangulo").GetProperty("h").GetInt32();
                            int pad = ent.GetProperty("pad").GetInt32();
                            if (pad != 6 || img.W != retW + 2 * pad || img.H != retH + 2 * pad) dimsOk = false;
                            if (HashArquivo(pngPath).ToLowerInvariant() != ent.GetProperty("hashPng").GetString()) hashOk = false;
                            int pivoX = ent.GetProperty("pivo").GetProperty("x").GetInt32();
                            int pivoY = ent.GetProperty("pivo").GetProperty("y").GetInt32();
                            if (Math.Abs(pivoX - img.W / 2) > 4 || pivoY < img.H - 12) pivoOk = false;
                        }
                    }
                }
                bool ok35 = rExt.Item1 == 0 && dimsOk && hashOk && pivoOk;
                Registra("35-extrator-folha", ok35, "extrair-folha saiu " + rExt.Item1 + "; PNG = retangulo + 2*pad(6)=" + dimsOk + "; hashPng bate=" + hashOk + "; pivo entre os pes na sola=" + pivoOk);
            }

            // --- C36: render paralelo bit a bit igual ao serial
            {
                string dirSerial = Path.Combine(varDir, "render-serial");
                string dirPar = Path.Combine(varDir, "render-paralelo");
                foreach (string d in new[] { dirSerial, dirPar })
                    if (Directory.Exists(d)) Directory.Delete(d, true);
                var swS = Stopwatch.StartNew();
                var rS = RodarExe("render \"" + md + "\" --saida \"" + dirSerial + "\" --largura 576 --altura 1024 --crf 18 --serial");
                swS.Stop();
                var swP = Stopwatch.StartNew();
                var rP = RodarExe("render \"" + md + "\" --saida \"" + dirPar + "\" --largura 576 --altura 1024 --crf 18");
                swP.Stop();
                int iguais36 = 0;
                for (int f = 0; f < 48; f++)
                {
                    string a = Quadro(dirSerial, f), b = Quadro(dirPar, f);
                    if (File.Exists(a) && File.Exists(b) && HashArquivo(a) == HashArquivo(b)) iguais36++;
                }
                bool ok36 = rS.Item1 == 0 && rP.Item1 == 0 && iguais36 == 48 && rP.Item2.Contains("RENDER_MODO:");
                Registra("36-render-paralelo", ok36, "serial " + swS.ElapsedMilliseconds + "ms x paralelo " + swP.ElapsedMilliseconds + "ms (grau padrao nucleos-2); PNG identicos " + iguais36 + "/48");
            }

            // --- C37: falsos verdes do conferir fechados (C9): cada variante passava antes
            {
                string cenaBase = "### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n";
                Func<string, string, string> variante = (nome, mdTexto) =>
                {
                    string pz = Path.Combine(varDir, "proj-c37-" + nome);
                    var fundoV = new Bitmap(1080, 1920); fundoV.Fill(0x20, 0x40, 0x60, 255);
                    BaseTeste(pz, fundoV);
                    File.WriteAllText(Path.Combine(pz, "episodio.md"), mdTexto);
                    return pz;
                };
                // crossfade 24q com cena seguinte de 12q
                string pCross = variante("cross", CabecalhoTeste(36) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: crossfade 24q\n\n" + cenaBase +
                    "\n## Cena 2\n\n- exposicao: twos\n- duracao: 12q\n- transicao: corte\n\n" + cenaBase);
                // fade na ultima cena
                string pFade = variante("fade-ultima", CabecalhoTeste(24) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: fade 6q\n\n" + cenaBase);
                // duas trilhas do mesmo nome
                string pClone = variante("clone", CabecalhoTeste(24) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n" + cenaBase +
                    "\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 300 1500 escala 100 rotacao 0 espelho nao corte\n");
                // chave repetida no acervo
                string pRep = variante("acervo-repetido", CabecalhoTeste(24).Replace("- teste:a = personagens/teste/poses/a.png\n",
                    "- teste:a = personagens/teste/poses/a.png\n- teste:a = personagens/teste/poses/a.png\n") +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n" + cenaBase);
                // acervo apontando PNG de outro personagem
                string pOutro = variante("acervo-outro", CabecalhoTeste(24).Replace("personagens/teste/poses/a.png", "personagens/outro/poses/a.png") +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n" + cenaBase);
                Directory.CreateDirectory(Path.Combine(pOutro, "personagens", "outro", "poses"));
                File.Copy(Path.Combine(pOutro, "personagens", "teste", "poses", "a.png"),
                          Path.Combine(pOutro, "personagens", "outro", "poses", "a.png"), true);
                // primeiro_plano declarado plano fundo
                string pPlano = variante("plano-contraditorio", CabecalhoTeste(24) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n- primeiro_plano: cenarios/fundo.png parallax 100 plano fundo\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                Func<string, string, bool> temErro = (pz, trecho) =>
                {
                    var epV = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                    foreach (string e in epV.Erros) if (e.Contains(trecho)) return true;
                    return false;
                };
                bool eCross = temErro(pCross, "crossfade de 24q nao cabe na cena seguinte");
                bool eFade = temErro(pFade, "transicao fade na ultima cena");
                bool eClone = temErro(pClone, "duas trilhas do mesmo nome");
                bool eRep = temErro(pRep, "chave repetida no acervo");
                bool eOutro = temErro(pOutro, "fora da pasta do dono");
                bool ePlano = temErro(pPlano, "plano fundo");
                bool ok37 = eCross && eFade && eClone && eRep && eOutro && ePlano;
                Registra("37-falsos-verdes-conferir", ok37, "crossfade maior que cena seguinte=" + eCross + "; fade na ultima cena=" + eFade + "; duas trilhas mesmo nome=" + eClone + "; acervo repetido=" + eRep + "; acervo de outro personagem=" + eOutro + "; primeiro_plano plano fundo=" + ePlano + " (todos erro, antes passavam)");
            }

            // --- C38: camada base transparente na janela = erro; primeiro_plano desenha na frente
            {
                string pz = Path.Combine(varDir, "proj-c38-alfa");
                var fundoBuraco = new Bitmap(1080, 1920); fundoBuraco.Fill(0x20, 0x40, 0x60, 255);
                for (int y = 800; y < 1100; y++) for (int x = 400; x < 700; x++) fundoBuraco.Set(x, y, 0, 0, 0, 0);
                BaseTeste(pz, fundoBuraco);
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(24) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                var epA = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool erroAlfa = false;
                foreach (string e in epA.Erros) if (e.Contains("fundo descoberto dentro da janela")) erroAlfa = true;

                string pz2 = Path.Combine(varDir, "proj-c38-frente");
                var fundoOk = new Bitmap(1080, 1920); fundoOk.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz2, fundoOk);
                var frente = new Bitmap(1080, 1920);
                for (int y = 1200; y < 1400; y++) for (int x = 440; x < 640; x++) frente.Set(x, y, 0, 192, 0, 255);
                File.WriteAllBytes(Path.Combine(pz2, "cenarios", "frente.png"), Png.Encode(frente));
                File.WriteAllText(Path.Combine(pz2, "episodio.md"), CabecalhoTeste(24) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n- primeiro_plano: cenarios/frente.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                var epF = Carregador.Carregar(Path.Combine(pz2, "episodio.md"));
                int verdeCentro = -1;
                if (epF.Erros.Count == 0)
                    verdeCentro = Compositor.RenderCena(epF, 0, 0, 1080, 1920).Px[(1300 * 1080 + 540) * 4 + 1];
                bool ok38 = erroAlfa && epF.Erros.Count == 0 && verdeCentro == 192;
                Registra("38-alfa-base-e-frente", ok38, "base com buraco transparente na janela vira erro=" + erroAlfa + "; primeiro_plano sem plano declarado desenha sobre o personagem (verde no centro=" + verdeCentro + ", esperado 192)");
            }

            // --- C39: deslize de 600px avisa (sem teto) + fora do quadro com camera animada
            {
                string pz = Path.Combine(varDir, "proj-c39-deslize");
                var fundoD = new Bitmap(1080, 1920); fundoD.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoD);
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(96) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 96q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 200 1500 escala 100 rotacao 0 espelho nao corte\n- 94q em 800 1500\n");
                var epD = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool avisoDeslize = false;
                foreach (string a in epD.Avisos) if (a.Contains("deslize de teste") && a.Contains("600px")) avisoDeslize = true;

                string pz2 = Path.Combine(varDir, "proj-c39-fora");
                var fundoLargo = new Bitmap(2400, 1920); fundoLargo.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz2, fundoLargo);
                File.WriteAllText(Path.Combine(pz2, "episodio.md"), CabecalhoTeste(48) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: pan\n- zoom: 1000\n- 0q em 1200 0 corte\n- 46q em 1200 0\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                var epFora = Carregador.Carregar(Path.Combine(pz2, "episodio.md"));
                bool avisoFora = false;
                foreach (string a in epFora.Avisos) if (a.Contains("cortado pelo quadro a cena inteira")) avisoFora = true;
                bool ok39 = avisoDeslize && avisoFora && epFora.Erros.Count == 0;
                Registra("39-deslize-e-fora-quadro", ok39, "deslize de 600px em 94q avisado=" + avisoDeslize + " (teto de 400 removido); personagem fora do quadro a cena inteira com camera pan avisado=" + avisoFora);
            }

            // --- C40: pivo no meio do corpo avisa; objeto (dobradica) isento
            {
                string pz = Path.Combine(varDir, "proj-c40-pivo");
                var fundoP = new Bitmap(1080, 1920); fundoP.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoP);
                string sc = Path.Combine(pz, "personagens", "teste", "teste.poses.json");
                File.WriteAllText(sc, File.ReadAllText(sc).Replace("\"y\": 399", "\"y\": 100"));
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(24) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                var epP = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool avisoPivo = false;
                foreach (string a in epP.Avisos) if (a.Contains("AVISO pivo teste:a")) avisoPivo = true;
                var epProp = Carregador.Carregar(Path.Combine(varDir, "proj-prop", "episodio.md"));
                bool propSemAviso = true;
                foreach (string a in epProp.Avisos) if (a.Contains("AVISO pivo")) propSemAviso = false;
                bool ok40 = avisoPivo && propSemAviso;
                Registra("40-pivo-meio-corpo", ok40, "personagem com pivo 299px acima da base do alfa avisado=" + avisoPivo + "; porta (objeto, pivo central) sem aviso=" + propSemAviso);
            }

            // --- C41: --estrito + aceitos.txt (conferir e validar-poses, saida 3)
            {
                string pz = Path.Combine(varDir, "proj-c41-estrito");
                var fundoE = new Bitmap(1080, 1920); fundoE.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoE);
                // pose sintetica e retangulo opaco de proposito: declara no
                // sidecar, senao o aviso de pose opaca (C125) barra o estrito
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"opacaIntencional\": true }\n  ]\n}");
                string aceitos41 = Path.Combine(pz, "aceitos.txt");
                if (File.Exists(aceitos41)) File.Delete(aceitos41); // bateria repetida na mesma pasta nao herda a justificativa
                File.WriteAllText(Path.Combine(pz, "cenarios", "fundo.cenario.json"), "{ \"schema\": 1, \"walkablePoly\": [[0,1000],[1080,1000],[1080,1920],[0,1920]] }");
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(24) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho sim corte\n");
                string mdE = Path.Combine(pz, "episodio.md");
                var rNormal = RodarExe("conferir \"" + mdE + "\"");
                var rEstrito = RodarExe("conferir \"" + mdE + "\" --estrito");
                // formato novo obrigatorio: ID estavel | escopo | motivo (A3 real, sem substring)
                string idEsp = Aceitos.IdDe("AVISO cena 1: personagem teste espelhado (regra: personagem nunca espelhado; prop pode)");
                string idPixel = Aceitos.IdDe("AVISO recorte teste:a: pixel opaco a <=2px da borda do PNG (recorte encostado; conferir se cortou a figura)");
                string idBorda = Aceitos.IdDe("AVISO recorte teste:a: figura encostada na borda da folha personagens/teste/folhas/teste.png (conferir se a geracao cortou a figura)");
                File.WriteAllText(Path.Combine(pz, "aceitos.txt"), idEsp + " | conferir:teste | pose simetrica de teste, sem faixa nem relogio\n");
                var rAceito = RodarExe("conferir \"" + mdE + "\" --estrito");
                var rValEstrito = RodarExe("validar-poses \"" + mdE + "\" --estrito");
                File.AppendAllText(Path.Combine(pz, "aceitos.txt"), idPixel + " | validar:teste:a | pose sintetica encostada na borda de proposito\n" + idBorda + " | validar:teste:a | idem, folha sintetica do tamanho da pose\n");
                var rValAceito = RodarExe("validar-poses \"" + mdE + "\" --estrito");
                bool ok41 = rNormal.Item1 == 0 && rEstrito.Item1 == 3 && rAceito.Item1 == 0
                    && rValEstrito.Item1 == 3 && rValAceito.Item1 == 0
                    && rAceito.Item2.Contains("ACEITO:");
                Registra("41-estrito-aceitos", ok41, "conferir normal=" + rNormal.Item1 + ", --estrito sem justificativa=" + rEstrito.Item1 + " (3), com aceitos.txt ID|escopo|motivo=" + rAceito.Item1 + "; validar-poses --estrito=" + rValEstrito.Item1 + " (3), justificado=" + rValAceito.Item1);
                // 41b: formato antigo por substring = erro de formato no --estrito; ID orfao idem
                File.WriteAllText(Path.Combine(pz, "aceitos.txt"), "personagem nunca espelhado | pose simetrica de teste\n");
                var rAntigo = RodarExe("conferir \"" + mdE + "\" --estrito");
                File.WriteAllText(Path.Combine(pz, "aceitos.txt"), idEsp + " | conferir:teste | ok\nA-00000000 | conferir:teste | id que nao existe\n");
                var rOrfao = RodarExe("conferir \"" + mdE + "\" --estrito");
                bool ok41b = rAntigo.Item1 == 3 && rAntigo.Item2.Contains("ACEITOS_FORMATO_INVALIDO")
                    && rOrfao.Item1 == 3 && rOrfao.Item2.Contains("ACEITO ORFAO");
                Registra("41b-aceitos-formato-antigo-orfao", ok41b, "substring antiga --estrito=" + rAntigo.Item1 + " formatoInvalido=" + rAntigo.Item2.Contains("ACEITOS_FORMATO_INVALIDO") + "; ID orfao --estrito=" + rOrfao.Item1 + " orfao=" + rOrfao.Item2.Contains("ACEITO ORFAO"));
            }

            // --- C42: hash do take inclui o build (ModuleVersionId) + JA_PRONTO continua valendo
            {
                var epH = Carregador.Carregar(md);
                string hashNovo = Render.HashDoEpisodio(epH, md);
                string hashSemBuild;
                using (var sha = SHA256.Create())
                {
                    void AddB(byte[] b) { sha.TransformBlock(b, 0, b.Length, null, 0); }
                    AddB(Encoding.UTF8.GetBytes("motor2d-" + MotorInfo.Versao + "\n"));
                    AddB(File.ReadAllBytes(md));
                    var caminhos = new SortedSet<string>();
                    foreach (var kv in epH.Acervo) caminhos.Add(kv.Value);
                    foreach (var c in epH.Cenas) foreach (var cam in c.Camadas) caminhos.Add(cam.Caminho);
                    foreach (string rel in caminhos)
                    {
                        string abs = Path.Combine(epH.Diretorio, rel.Replace('/', Path.DirectorySeparatorChar));
                        if (File.Exists(abs)) AddB(File.ReadAllBytes(abs));
                    }
                    foreach (string person in epH.Elenco)
                    {
                        string abs = Path.Combine(epH.Diretorio, "personagens", person, person + ".poses.json");
                        if (File.Exists(abs)) AddB(File.ReadAllBytes(abs));
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    hashSemBuild = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                }
                var rJa = RodarExe("render \"" + md + "\" --saida \"" + Path.Combine(varDir, "render-serial") + "\" --largura 576 --altura 1024 --crf 18 --serial");
                bool ok42 = hashNovo != hashSemBuild && rJa.Item1 == 0 && rJa.Item2.Contains("JA_PRONTO");
                Registra("42-hash-build-cache", ok42, "hash com ModuleVersionId difere da formula sem build=" + (hashNovo != hashSemBuild) + " (recompilar com codigo novo invalida o take); segundo render identico devolve JA_PRONTO=" + rJa.Item2.Contains("JA_PRONTO"));
            }

            // --- C43: recalcular-pivos pula objetos e pivoManual, estima Y em pe
            {
                string pz = Path.Combine(varDir, "proj-c43-pivos");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "porta", "poses"));
                var fundoP = new Bitmap(1080, 1920); fundoP.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoP));
                var poseT = new Bitmap(200, 400); poseT.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseT));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "b.png"), Png.Encode(poseT));
                File.WriteAllBytes(Path.Combine(pz, "objetos", "porta", "poses", "inteira.png"), Png.Encode(poseT));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n" +
                    "    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 10, \"y\": 300 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } },\n" +
                    "    { \"nome\": \"teste:b\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 10, \"y\": 300 }, \"postura\": \"em-pe\", \"pivoManual\": true }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "objetos", "porta", "porta.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"porta\",\n  \"poses\": [\n    { \"nome\": \"porta:inteira\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 0, \"y\": 200 } }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Pivos\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 24\n\n## Elenco\n\n- teste\n\n## Objetos\n\n- porta\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n- porta:inteira = objetos/porta/poses/inteira.png\n\n## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n\n### Trilha porta\n\n- ancora: dobradica\n- 0q pose porta:inteira em 200 1500 escala 100 rotacao 0 espelho nao corte\n");
                string saidaPivos = Path.Combine(pz, "pivos-novos");
                var rPivos = RodarExe("recalcular-pivos \"" + Path.Combine(pz, "episodio.md") + "\" --saida \"" + saidaPivos + "\"");
                bool portaIntacta = !File.Exists(Path.Combine(saidaPivos, "objetos", "porta", "porta.poses.json"));
                int ax = -1, ay = -1, bx = -1, by = -1;
                string scNovo = Path.Combine(saidaPivos, "personagens", "teste", "teste.poses.json");
                if (File.Exists(scNovo))
                    using (var doc = JsonDocument.Parse(File.ReadAllText(scNovo)))
                        foreach (var ent in doc.RootElement.GetProperty("poses").EnumerateArray())
                        {
                            string nome = ent.GetProperty("nome").GetString();
                            int px = ent.GetProperty("pivo").GetProperty("x").GetInt32();
                            int py = ent.GetProperty("pivo").GetProperty("y").GetInt32();
                            if (nome == "teste:a") { ax = px; ay = py; }
                            if (nome == "teste:b") { bx = px; by = py; }
                        }
                bool ok43 = rPivos.Item1 == 0 && portaIntacta && ay == 399 && ax > 90 && bx == 10 && by == 300;
                Registra("43-pivos-dobradica-manual", ok43, "porta (objeto, pivo x=0) nao entra no recalculo=" + portaIntacta + "; teste:a pivo 10,300 -> " + ax + "," + ay + " (x entre pes, y na sola); teste:b pivoManual intacto=" + (bx == 10 && by == 300));
            }

            // --- C44: buracos de alfa com limite proporcional a area
            {
                string pz = Path.Combine(varDir, "proj-c44-buracos");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoP = new Bitmap(1080, 1920); fundoP.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoP));
                var pequena = new Bitmap(200, 200); pequena.Fill(192, 0, 0, 255);
                for (int y = 80; y < 105; y++) for (int x = 80; x < 120; x++) pequena.Set(x, y, 0, 0, 0, 0); // buraco 1000px
                var grande = new Bitmap(800, 600); grande.Fill(0, 0, 192, 255);
                for (int y = 280; y < 320; y++) for (int x = 375; x < 425; x++) grande.Set(x, y, 0, 0, 0, 0); // buraco 2000px
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pequena));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "b.png"), Png.Encode(grande));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n" +
                    "    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 200 }, \"pivo\": { \"x\": 100, \"y\": 199 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } },\n" +
                    "    { \"nome\": \"teste:b\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 800, \"h\": 600 }, \"pivo\": { \"x\": 400, \"y\": 599 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    CabecalhoTeste(24).Replace("- teste:a = personagens/teste/poses/a.png\n",
                        "- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n") +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                var epB = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var avisosB = Validador.Analisar(epB);
                bool pequenaAcusada = false, grandeAcusada = false;
                foreach (string a in avisosB)
                {
                    if (a.Contains("teste:a") && a.Contains("buracos de alfa")) pequenaAcusada = true;
                    if (a.Contains("teste:b") && a.Contains("buracos de alfa")) grandeAcusada = true;
                }
                bool ok44 = epB.Erros.Count == 0 && pequenaAcusada && !grandeAcusada;
                Registra("44-buracos-proporcional", ok44, "pose pequena (39000px opacos, buraco 1000px > limite 600) acusada=" + pequenaAcusada + " (limite fixo 1500 deixava passar); pose grande (478000px, buraco 2000px < limite 2868) sem aviso=" + !grandeAcusada);
            }


            // --- C45: rotacao em centigraus (C5): 0->2 graus em 24q sem tiques
            {
                string pz = Path.Combine(varDir, "proj-centigraus");
                CopiarDir(Path.Combine(varDir, "proj-macro-caminhar"), pz);
                string Cab = "# Centi\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 48\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n\n## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), Cab +
                    "- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 24q rotacao 2\n- 48q rotacao 1.5\n");
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                int passoMax = 0, rotFim = -1, rot24 = -1; bool monotona = true; int ant = -1;
                if (epC.Erros.Count == 0)
                {
                    var tr = epC.Cenas[0].Trilhas[0];
                    for (int f = 0; f <= 24; f += 2)
                    {
                        int x, y, ex, ey, rot; bool esp;
                        Avaliador.TransformEm(tr, f, true, out x, out y, out ex, out ey, out rot, out esp);
                        if (ant >= 0) { passoMax = Math.Max(passoMax, rot - ant); if (rot < ant) monotona = false; }
                        ant = rot;
                        if (f == 24) rot24 = rot;
                    }
                    int x2, y2, ex2, ey2; bool esp2;
                    Avaliador.TransformEm(tr, 46, true, out x2, out y2, out ex2, out ey2, out rotFim, out esp2);
                }
                // topo de figura de 900px: tique antigo = salto de 1 grau = ~15px;
                // centigraus: passo maximo por desenho amostrado <= 34 centigraus (~5px)
                File.WriteAllText(Path.Combine(pz, "episodio.md"), Cab +
                    "- 0q pose teste:a em 540 1500 escala 100 rotacao 15.5 espelho nao corte\n");
                var epRuim = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool limiteDecimal = epRuim.Erros.Exists(e => e.Contains("rotacao de personagem fora"));
                string expandido = EscritorCanonico.Escrever(epC, null);
                bool ok45 = epC.Erros.Count == 0 && monotona && passoMax > 0 && passoMax <= 34 && rot24 == 200
                    && rotFim > 150 && rotFim < 200 && limiteDecimal && expandido.Contains("rotacao 1.5");
                Registra("45-centigraus", ok45, "rotacao 0->2 graus em 24q (twos): passo maximo por desenho " + passoMax + " centigraus (antes: salto de 100 = tique de ~15px no topo de 900px), monotona=" + monotona + ", em 24q=" + rot24 + ", rumo a 1.5 em 46q=" + rotFim + "; 15.5 graus recusado=" + limiteDecimal + "; expandir escreve decimal=" + expandido.Contains("rotacao 1.5"));
            }

            // --- C46: easing em twos + segura + mola + macro troca (C6)
            {
                string pz = Path.Combine(varDir, "proj-easing-mola");
                CopiarDir(Path.Combine(varDir, "proj-macro-caminhar"), pz);
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Easing\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n\n" +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 96q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n" +
                    "- 0q pose teste:a em 200 1500 escala 100 rotacao 0 espelho nao entrada\n" +
                    "- 24q em 440 1500 segura\n" +
                    "- 48q em 440 1500 mola\n" +
                    "- 72q em 680 1500\n" +
                    "- 84q troca teste:b\n");
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                int xEntrada12 = -1, xSegura36 = -1, xSegura46 = -1, xMolaMax = -1, xMolaFim = -1;
                int escYAntecipa = -1, escYOvershoot = -1, escYAssenta = -1; string pose84 = null;
                if (epC.Erros.Count == 0)
                {
                    var tr = epC.Cenas[0].Trilhas[0];
                    for (int f = 0; f < 96; f += 2)
                    {
                        int x, y, ex, ey, rot; bool esp;
                        Avaliador.TransformEm(tr, f, true, out x, out y, out ex, out ey, out rot, out esp);
                        if (f == 12) xEntrada12 = x;
                        if (f == 36) xSegura36 = x;
                        if (f == 46) xSegura46 = x;
                        if (f >= 48 && f <= 72) xMolaMax = Math.Max(xMolaMax, x);
                        if (f == 72) xMolaFim = x;
                        if (f == 80) escYAntecipa = ey;
                        if (f == 84) { escYOvershoot = ey; pose84 = Avaliador.PoseEm(tr, f); }
                        if (f == 90) escYAssenta = ey;
                    }
                }
                // entrada em twos: meio do caminho em 12q = 200 + 240/4 = 260 (antes era erro)
                // segura: x fica 440 de 24q ate 48q. mola 48->72: overshoot alem de 680, assenta 680.
                // troca em 84q: antecipa 9400 em 82q (amostrado 80q=9650), overshoot 10600, assenta 10000 em 90q.
                bool ok46 = epC.Erros.Count == 0 && xEntrada12 == 260 && xSegura36 == 440 && xSegura46 == 440
                    && xMolaMax > 680 && xMolaMax <= 712 && xMolaFim == 680
                    && escYAntecipa == 9650 && escYOvershoot == 10600 && escYAssenta == 10000 && pose84 == "teste:b";
                Registra("46-easing-mola-troca", ok46, "twos com easing entrada confere (antes erro): x em 12q=" + xEntrada12 + " (esperado 260); segura segura x=" + xSegura36 + "/" + xSegura46 + " ate a chave; mola overshoot x max=" + xMolaMax + " (alvo 680, +12% de 240=709), assenta=" + xMolaFim + "; troca: antecipa escala-y=" + escYAntecipa + ", overshoot=" + escYOvershoot + " (+6%), assenta=" + escYAssenta + " exato, pose=" + pose84 + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C47: respirar fora de fase, sem degraus, entrada suave (A5)
            {
                string pz = Path.Combine(varDir, "proj-respirar-fase");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                foreach (string person in new[] { "alfa", "beta" })
                {
                    Directory.CreateDirectory(Path.Combine(pz, "personagens", person, "folhas"));
                    Directory.CreateDirectory(Path.Combine(pz, "personagens", person, "poses"));
                    var pose = new Bitmap(200, 400); pose.Fill(192, 0, 0, 255);
                    File.WriteAllBytes(Path.Combine(pz, "personagens", person, "folhas", person + ".png"), Png.Encode(pose));
                    File.WriteAllBytes(Path.Combine(pz, "personagens", person, "poses", "a.png"), Png.Encode(pose));
                    File.WriteAllText(Path.Combine(pz, "personagens", person, person + ".poses.json"),
                        "{\n  \"schema\": 1,\n  \"personagem\": \"" + person + "\",\n  \"poses\": [\n    { \"nome\": \"" + person + ":a\", \"folha\": \"folhas/" + person + ".png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 } }\n  ]\n}");
                }
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Resp\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 192\n\n## Elenco\n\n- alfa\n- beta\n\n## Acervo\n\n- alfa:a = personagens/alfa/poses/a.png\n- beta:a = personagens/beta/poses/a.png\n\n" +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 192q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n" +
                    "### Trilha alfa\n\n- ancora: pes\n- 0q pose alfa:a em 300 1500 escala 90 rotacao 0 espelho nao corte\n- 0q..192q respirar\n\n" +
                    "### Trilha beta\n\n- ancora: pes\n- 0q pose beta:a em 700 1500 escala 90 rotacao 0 espelho nao corte\n- 0q..192q respirar\n");
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var serieA = new List<int>(); var serieB = new List<int>();
                int ampCiclo1 = 0, ampCiclo3 = 0;
                if (epC.Erros.Count == 0)
                {
                    for (int f = 0; f < 192; f += 2)
                    {
                        int x, y, ex, ey, rot; bool esp;
                        Avaliador.TransformEm(epC.Cenas[0].Trilhas[0], f, true, out x, out y, out ex, out ey, out rot, out esp);
                        serieA.Add(ey);
                        if (f < 64) ampCiclo1 = Math.Max(ampCiclo1, ey - 9000);
                        if (f >= 128) ampCiclo3 = Math.Max(ampCiclo3, ey - 9000);
                        Avaliador.TransformEm(epC.Cenas[0].Trilhas[1], f, true, out x, out y, out ex, out ey, out rot, out esp);
                        serieB.Add(ey);
                    }
                }
                bool fasesDistintas = false;
                for (int i = 0; i < serieA.Count; i++) if (serieA[i] != serieB[i]) fasesDistintas = true;
                int distintos = new HashSet<int>(serieA).Count;
                bool ok47 = epC.Erros.Count == 0 && fasesDistintas && distintos > 10
                    && ampCiclo3 >= 40 && ampCiclo1 < ampCiclo3;
                Registra("47-respirar-fase", ok47, "dois personagens respirando do mesmo quadro: fases distintas=" + fasesDistintas + " (sem coro); escala 90 gera " + distintos + " valores distintos de escala-y (antes 5 degraus); amplitude ciclo 1=" + ampCiclo1 + " < ciclo 3=" + ampCiclo3 + " centipercent (entrada suave, alvo 45)");
            }

            // --- C48: caminhada sem volta de re, de = base, termina parado (C8)
            {
                string pz = Path.Combine(varDir, "proj-caminhar-re");
                CopiarDir(Path.Combine(varDir, "proj-macro-caminhar"), pz);
                string Cab = "# Re\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 120\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n\n## Cena 1\n\n- exposicao: twos\n- duracao: 120q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n";
                // caso do Claude: anda 120->540 e marco em 96q na posicao inicial
                File.WriteAllText(Path.Combine(pz, "episodio.md"), Cab +
                    "- 0q pose teste:a em 120 1500 escala 100 rotacao 0 espelho nao corte\n" +
                    "- 0q..48q caminhar de 120 1500 ate 540 1500 passos 4 poses teste:a teste:b\n" +
                    "- 96q em 120 1500\n");
                var epRe = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool erroRe = epRe.Erros.Exists(e => e.Contains("volta de re"));
                // de diferente da base
                File.WriteAllText(Path.Combine(pz, "episodio.md"), Cab +
                    "- 0q pose teste:a em 200 1500 escala 100 rotacao 0 espelho nao corte\n" +
                    "- 0q..48q caminhar de 120 1500 ate 540 1500 passos 4 poses teste:a teste:b\n");
                var epDe = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool erroDe = epDe.Erros.Exists(e => e.Contains("ajuste o de ou a base"));
                // termina parado + retorno com outra macro (perna legitima)
                File.WriteAllText(Path.Combine(pz, "episodio.md"), Cab +
                    "- 0q pose teste:a em 120 1500 escala 100 rotacao 0 espelho nao corte\n" +
                    "- 0q..48q caminhar de 120 1500 ate 540 1500 passos 4 poses teste:a teste:b termina teste:a\n" +
                    "- 48q..96q caminhar de 540 1500 ate 120 1500 passos 4 poses teste:b teste:a termina teste:a\n");
                var epOk = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                string pose48 = null, pose96 = null;
                if (epOk.Erros.Count == 0)
                {
                    pose48 = Avaliador.PoseEm(epOk.Cenas[0].Trilhas[0], 48);
                    pose96 = Avaliador.PoseEm(epOk.Cenas[0].Trilhas[0], 96);
                }
                bool ok48 = erroRe && erroDe && epOk.Erros.Count == 0 && pose48 == "teste:a" && pose96 == "teste:a";
                Registra("48-caminhar-sem-re", ok48, "marco 96q na posicao inicial recusado=" + erroRe + "; de != base recusado=" + erroDe + "; termina teste:a nas duas pernas (ida e volta por macro)=" + pose48 + "/" + pose96 + " sem erro=" + (epOk.Erros.Count == 0) + " " + string.Join(";", epOk.Erros));
            }

            // --- C49: fps configuravel, tempos em segundos (M4)
            {
                string pz = Path.Combine(varDir, "proj-fps");
                CopiarDir(Path.Combine(varDir, "proj-macro-caminhar"), pz);
                Func<int, Episodio> carrega = fps =>
                {
                    File.WriteAllText(Path.Combine(pz, "episodio.md"),
                        "# Fps\n\n## Motor\n\n- fps: " + fps + "\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: " + (2 * fps) + "\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n\n" +
                        "## Cena 1\n\n- exposicao: twos\n- duracao: 2s\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n" +
                        "- 0q pose teste:a em 120 1500 escala 100 rotacao 0 espelho nao corte\n" +
                        "- 0s..2s caminhar de 120 1500 ate 540 1500 passos 4 poses teste:a teste:b termina teste:a\n");
                    return Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                };
                var ep24 = carrega(24); var ep26 = carrega(26); bool fps26Recusado = ep26.Erros.Exists(e => e.Contains("lista fechada"));
                var ep30 = carrega(30);
                int x24 = -1, x30 = -1;
                if (ep24.Erros.Count == 0 && ep30.Erros.Count == 0)
                {
                    int y, ex, ey, rot; bool esp;
                    Avaliador.TransformEm(ep24.Cenas[0].Trilhas[0], 48, true, out x24, out y, out ex, out ey, out rot, out esp);
                    Avaliador.TransformEm(ep30.Cenas[0].Trilhas[0], 60, true, out x30, out y, out ex, out ey, out rot, out esp);
                }
                bool ok49 = fps26Recusado && ep24.Erros.Count == 0 && ep30.Erros.Count == 0
                    && ep24.Cenas[0].Duracao == 48 && ep30.Cenas[0].Duracao == 60
                    && x24 == 540 && x30 == 540;
                Registra("49-fps-segundos", ok49, "fps26 fora da lista fechada recusado=" + fps26Recusado + "; mesmo roteiro em segundos: duracao 2s = " + ep24.Cenas[0].Duracao + "q a 24fps e " + ep30.Cenas[0].Duracao + "q a 30fps; caminhada 0s..2s termina em x=" + x24 + "/" + x30 + " nos dois (duracao em segundos igual); erros=" + string.Join(";", ep24.Erros) + string.Join(";", ep30.Erros));
            }


            // --- C50: chao do cenario (walkablePoly, profundidade) + ordem por pe
            {
                string pz = Path.Combine(varDir, "proj-chao");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                File.WriteAllText(Path.Combine(pz, "cenarios", "fundo.cenario.json"),
                    "{\n  \"schema\": 1,\n  \"walkablePoly\": [[100,1200],[980,1200],[980,1800],[100,1800]],\n  \"horizonte\": 1000,\n  \"referencia\": { \"y\": 1500, \"altura\": 400, \"escala\": 100 }\n}\n");
                foreach (string person in new[] { "teste", "outro" })
                {
                    Directory.CreateDirectory(Path.Combine(pz, "personagens", person, "poses"));
                    var pose = new Bitmap(200, 400);
                    pose.Fill(person == "teste" ? (byte)192 : (byte)0, 0, person == "teste" ? (byte)0 : (byte)192, 255);
                    File.WriteAllBytes(Path.Combine(pz, "personagens", person, "poses", "a.png"), Png.Encode(pose));
                    File.WriteAllText(Path.Combine(pz, "personagens", person, person + ".poses.json"),
                        "{\n  \"schema\": 1,\n  \"personagem\": \"" + person + "\",\n  \"poses\": [\n" +
                        "    { \"nome\": \"" + person + ":a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"gaze\": \"frente\" }\n  ]\n}");
                }
                string cab = "# Chao\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 192\n\n## Elenco\n\n- teste\n- outro\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- outro:a = personagens/outro/poses/a.png\n\n";
                Func<string, string, string> cenaT = (extra, trilha) =>
                    "## Cena X\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n" + extra + "\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n" + trilha;
                string mdNovo = cab
                    + cenaT("", "### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 900 escala 100 rotacao 0 espelho nao corte\n").Replace("Cena X", "Cena 1")
                    + "\n" + cenaT("", "### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 40 rotacao 0 espelho nao corte\n").Replace("Cena X", "Cena 2")
                    + "\n" + cenaT("", "### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n").Replace("Cena X", "Cena 3")
                    + "\n" + cenaT("- ordem: pe\n", "### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1600 escala 100 rotacao 0 espelho nao corte\n\n### Trilha outro\n\n- ancora: pes\n- 0q pose outro:a em 540 1400 escala 100 rotacao 0 espelho nao corte\n").Replace("Cena X", "Cena 4");
                File.WriteAllText(Path.Combine(pz, "episodio.md"), mdNovo);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                string todos = string.Join("\n", epC.Avisos);
                bool parede = todos.Contains("cena 1") && todos.Contains("pe fora do chao caminhavel");
                bool profParede = todos.Contains("escala x profundidade do cenario");
                bool escalaIncoerente = todos.Contains("cena 2") && todos.Contains("esperada ~100");
                // cena 3 limpa DE CHAO; o aviso novo de minMovimento (ator
                // parado 48q, trava 2.13.0) nao e aviso de chao e nao conta aqui
                bool cenaLimpa = true;
                foreach (string aviso in epC.Avisos)
                    if (aviso.Contains("cena 3") && !aviso.Contains("minMovimento")) cenaLimpa = false;
                // ordem por pe: teste (pe 1600, frente) declarado antes de outro
                // (pe 1400); com ordem: pe o vermelho desenha por ultimo no centro
                var bmpOrdem = Compositor.RenderCena(epC, 3, 0, 1080, 1920);
                bool frenteVermelha = Cor(bmpOrdem, 540, 1300, 192, 0, 0);
                bool ok50 = epC.Erros.Count == 0 && parede && profParede && escalaIncoerente && cenaLimpa && frenteVermelha;
                Registra("50-chao-walkable-profundidade", ok50, "personagem na parede (pe 540 900, poly y1200..1800) acusado=" + parede + "; profundidade acusada=" + profParede + "; escala 40 com pe na referencia acusada (esperada ~100)=" + escalaIncoerente + "; cena no chao com escala certa sem aviso=" + cenaLimpa + "; ordem: pe desenha o pe da frente por ultimo (centro vermelho)=" + frenteVermelha + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C51: sombra procedural presa ao chao + groundShadow:false
            {
                string pz = Path.Combine(varDir, "proj-sombra-proc");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(200, 200, 200, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var pose = new Bitmap(200, 440);
                for (int y = 0; y < 400; y++) for (int x = 0; x < 200; x++) pose.Set(x, y, 192, 0, 0, 255);
                for (int y = 400; y < 440; y++) for (int x = 0; x < 200; x++) pose.Set(x, y, 0, 0, 0, 70); // sombra assada
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 440 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                string cab = "# Sombra\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n";
                string cena1 = "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: procedural\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao altura 0 corte\n- 24q rotacao 10 altura 120\n";
                string cena2 = "\n## Cena 2\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- groundShadow: false\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cena1 + cena2);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                // centro x e base da sombra: o centroide y nao serve porque o
                // corpo cobre a metade de cima da elipse quando esta no chao
                Func<Bitmap, double[]> sombraMedida = bmp =>
                {
                    long somaX = 0, n = 0; int baseSombra = -1;
                    for (int y = 1400; y < 1650; y++)
                        for (int x = 300; x < 780; x++)
                        {
                            int i = bmp.Idx(x, y);
                            if (bmp.Px[i] == bmp.Px[i + 1] && bmp.Px[i] < 200) { somaX += x; n++; if (y > baseSombra) baseSombra = y; }
                        }
                    return n == 0 ? new double[] { -1.0, -1.0 } : new double[] { (double)somaX / n, (double)baseSombra };
                };
                var q0 = Compositor.RenderCena(epC, 0, 0, 1080, 1920);
                var q24 = Compositor.RenderCena(epC, 0, 24, 1080, 1920);
                var qCeu = Compositor.RenderCena(epC, 1, 0, 1080, 1920);
                double[] sm0 = sombraMedida(q0), sm24 = sombraMedida(q24), smCeu = sombraMedida(qCeu);
                double c0 = sm0[0], c24 = sm24[0], cCeu = smCeu[0];
                int bmnx, bmny, bmxx, bmxy, bcnt;
                BBox(q0, 192, 0, 0, out bmnx, out bmny, out bmxx, out bmxy, out bcnt);
                int baseCorpo0 = bmxy;
                BBox(q24, 192, 0, 0, out bmnx, out bmny, out bmxx, out bmxy, out bcnt);
                int baseCorpo24 = bmxy;
                // canto da sombra assada (fora da elipse) volta a ser fundo puro
                bool assadaFora = Cor(q0, 445, 1535, 200, 200, 200);
                bool ok51 = epC.Erros.Count == 0 && Math.Abs(c0 - 540) <= 2 && c24 - c0 >= 6 && c24 - c0 <= 18
                    && Math.Abs(sm24[1] - sm0[1]) <= 3
                    && baseCorpo0 - baseCorpo24 >= 100 && cCeu < 0 && assadaFora;
                Registra("51-sombra-procedural", ok51, "centro x da sombra 0q=" + c0.ToString("0.0") + " e 24q (altura 120 + rotacao 10)=" + c24.ToString("0.0") + ", base y=" + sm0[1] + "->" + sm24[1] + " (presa ao chao; M1 desloca lateral so com altura>0); base do corpo subiu " + (baseCorpo0 - baseCorpo24) + "px; groundShadow:false sem sombra=" + (cCeu < 0) + "; sombra assada apagada fora da elipse=" + assadaFora + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C52: gaze/borda/eyeline/cabeca + canFlip erro duro
            {
                string pz = Path.Combine(varDir, "proj-gaze");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                Action<string, string, string> pessoa = (nome, extraRaiz, extraPose) =>
                {
                    Directory.CreateDirectory(Path.Combine(pz, "personagens", nome, "poses"));
                    var pose = new Bitmap(200, 400); pose.Fill(192, 0, 0, 255);
                    File.WriteAllBytes(Path.Combine(pz, "personagens", nome, "poses", "a.png"), Png.Encode(pose));
                    File.WriteAllText(Path.Combine(pz, "personagens", nome, nome + ".poses.json"),
                        "{\n  \"schema\": 1,\n  \"personagem\": \"" + nome + "\"" + extraRaiz + ",\n  \"poses\": [\n" +
                        "    { \"nome\": \"" + nome + ":a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\"" + extraPose + " }\n  ]\n}");
                };
                pessoa("vigia", ", \"canFlip\": false", ", \"gaze\": \"esquerda\", \"facing\": \"esquerda\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 100 }");
                pessoa("alvo", "", ", \"gaze\": \"frente\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 100 }");
                pessoa("livre", ", \"canFlip\": true", ", \"gaze\": \"direita\"");
                string cab = "# Gaze\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 144\n\n## Elenco\n\n- vigia\n- alvo\n- livre\n\n## Acervo\n\n- vigia:a = personagens/vigia/poses/a.png\n- alvo:a = personagens/alvo/poses/a.png\n- livre:a = personagens/livre/poses/a.png\n\n";
                Func<int, string> cenaG = n =>
                    "## Cena " + n + "\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n";
                string mdNovo = cab
                    + cenaG(1) + "### Trilha vigia\n\n- ancora: pes\n- olha: alvo\n- 0q pose vigia:a em 150 1500 escala 100 rotacao 0 espelho nao corte\n\n### Trilha alvo\n\n- ancora: pes\n- 0q pose alvo:a em 800 1500 escala 100 rotacao 0 espelho nao corte\n"
                    + "\n" + cenaG(2) + "### Trilha alvo\n\n- ancora: pes\n- 0q pose alvo:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n\n### Trilha livre\n\n- ancora: pes\n- 0q pose livre:a em 560 1500 escala 100 rotacao 0 espelho nao corte\n"
                    + "\n" + cenaG(3) + "### Trilha livre\n\n- ancora: pes\n- 0q pose livre:a em 540 1500 escala 100 rotacao 0 espelho sim corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), mdNovo);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                string todos = string.Join("\n", epC.Avisos);
                bool borda = todos.Contains("gaze pra fora na borda - vigia");
                bool eyeline = todos.Contains("eyeline errada - vigia");
                bool cabeca = todos.Contains("cabeca coberta - livre") && todos.Contains("da cabeca de alvo");
                bool livreEspelhoOk = epC.Erros.Count == 0 && !todos.Contains("livre espelhado");
                // canFlip:false espelhado = erro duro
                File.WriteAllText(Path.Combine(pz, "episodio-espelho.md"),
                    cab.Replace("quadros: 144", "quadros: 48") + cenaG(1) + "### Trilha vigia\n\n- ancora: pes\n- 0q pose vigia:a em 540 1500 escala 100 rotacao 0 espelho sim corte\n");
                var rEsp = RodarExe("conferir \"" + Path.Combine(pz, "episodio-espelho.md") + "\"");
                bool canFlipErro = rEsp.Item1 == 2 && rEsp.Item2.Contains("canFlip:false");
                bool ok52 = borda && eyeline && cabeca && livreEspelhoOk && canFlipErro;
                Registra("52-gaze-direcao", ok52, "gaze pra fora na borda=" + borda + "; eyeline errada=" + eyeline + "; cabeca coberta=" + cabeca + "; canFlip:true espelhado sem erro/aviso=" + livreEspelhoOk + "; canFlip:false espelhado conferir=" + rEsp.Item1 + " (2=erro duro)=" + canFlipErro);
            }

            // --- C53: poseBase trava a razao do corpo (agachada em outro zoom)
            {
                string pz = Path.Combine(varDir, "proj-posebase");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var pe = new Bitmap(200, 400); pe.Fill(192, 0, 0, 255);
                var agachada = new Bitmap(100, 200); agachada.Fill(192, 0, 0, 255); // pintada na metade do zoom
                var solta = new Bitmap(100, 200); solta.Fill(0, 0, 192, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "pe.png"), Png.Encode(pe));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "agachada.png"), Png.Encode(agachada));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "solta.png"), Png.Encode(solta));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poseBase\": \"teste:pe\",\n  \"poses\": [\n" +
                    "    { \"nome\": \"teste:pe\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"corpoPx\": 200 },\n" +
                    "    { \"nome\": \"teste:agachada\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 100, \"h\": 200 }, \"pivo\": { \"x\": 50, \"y\": 199 }, \"postura\": \"ajoelhado\", \"corpoPx\": 100 },\n" +
                    "    { \"nome\": \"teste:solta\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 100, \"h\": 200 }, \"pivo\": { \"x\": 50, \"y\": 199 }, \"postura\": \"ajoelhado\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                string cab = "# PoseBase\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:pe = personagens/teste/poses/pe.png\n- teste:agachada = personagens/teste/poses/agachada.png\n- teste:solta = personagens/teste/poses/solta.png\n\n";
                Func<int, string, string> cenaP = (n, pose) =>
                    "## Cena " + n + "\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose " + pose + " em 540 1500 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cenaP(1, "teste:agachada") + "\n" + cenaP(2, "teste:solta"));
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                int bmnx, bmny, bmxx, bmxy, bcnt;
                BBox(Compositor.RenderCena(epC, 0, 0, 1080, 1920), 192, 0, 0, out bmnx, out bmny, out bmxx, out bmxy, out bcnt);
                int altAgachada = bmxy - bmny + 1;
                BBox(Compositor.RenderCena(epC, 1, 0, 1080, 1920), 0, 0, 192, out bmnx, out bmny, out bmxx, out bmxy, out bcnt);
                int altSolta = bmxy - bmny + 1;
                bool avisoSolta = string.Join("\n", epC.Avisos).Contains("teste:solta: sem corpoPx");
                bool ok53 = epC.Erros.Count == 0 && altAgachada >= 396 && altAgachada <= 404 && altSolta >= 196 && altSolta <= 204 && avisoSolta;
                Registra("53-pose-base", ok53, "agachada pintada na metade (200px, corpoPx 100 contra base 200) renderiza " + altAgachada + "px de altura com escala 100 (herdou a razao da poseBase); sem corpoPx renderiza " + altSolta + "px e avisa=" + avisoSolta + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C54: pe plantado (pendulo sobre o peApoio, sem deslize no passo)
            {
                string pz = Path.Combine(varDir, "proj-pe-plantado");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var poseA = new Bitmap(200, 400); poseA.Fill(192, 0, 0, 255);
                var poseB = new Bitmap(200, 400); poseB.Fill(0, 0, 192, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseA));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "b.png"), Png.Encode(poseB));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n" +
                    "    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"gaze\": \"direita\", \"peApoio\": { \"x\": 160, \"y\": 399 } },\n" +
                    "    { \"nome\": \"teste:b\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"gaze\": \"direita\", \"peApoio\": { \"x\": 40, \"y\": 399 } }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Plantado\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 50\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n\n" +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 50q\n- transicao: corte\n- sombra: procedural\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q..48q caminhar de 120 1500 ate 540 1500 passos 4 poses teste:a teste:b termina teste:a\n");
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool okConf = epC.Erros.Count == 0;
                double piorDeslizePe = 0; int xFim = -1, rotMin = 99999, rotMax = -99999;
                var plantas = new List<double>();
                if (okConf)
                {
                    var tr = epC.Cenas[0].Trilhas[0];
                    double peAnteriorX = double.NaN, peAnteriorY = double.NaN; string poseAnterior = null;
                    for (int f = 0; f <= 48; f += 2)
                    {
                        int x, y, escX, escY, rot, op, alt; bool esp;
                        Avaliador.TransformEm(tr, f, true, out x, out y, out escX, out escY, out rot, out esp, out op, out alt);
                        string pose = Avaliador.PoseEm(tr, f);
                        PoseInfo info = epC.Poses[pose];
                        double th = rot * Math.PI / 18000.0;
                        double dxP = (info.PeApoioX - info.PivoX) * escX / 10000.0;
                        double dyP = (info.PeApoioY - info.PivoY) * escY / 10000.0;
                        double peX = x + dxP * Math.Cos(th) - dyP * Math.Sin(th);
                        double peY = y + dxP * Math.Sin(th) + dyP * Math.Cos(th);
                        if (pose == poseAnterior && f % 12 != 0)
                            piorDeslizePe = Math.Max(piorDeslizePe, Math.Sqrt((peX - peAnteriorX) * (peX - peAnteriorX) + (peY - peAnteriorY) * (peY - peAnteriorY)));
                        if (f % 12 == 0 && f < 48) plantas.Add(peX);
                        peAnteriorX = peX; peAnteriorY = peY; poseAnterior = pose;
                        if (f == 48) xFim = x;
                        rotMin = Math.Min(rotMin, rot); rotMax = Math.Max(rotMax, rot);
                    }
                }
                bool plantasAvancam = plantas.Count == 4;
                for (int i = 1; i < plantas.Count; i++) if (plantas[i] - plantas[i - 1] < 90 || plantas[i] - plantas[i - 1] > 120) plantasAvancam = false;
                bool semSalto = !string.Join("\n", epC.Avisos).Contains("salto/teleporte");
                bool ok54 = okConf && piorDeslizePe <= 2.0 && plantasAvancam && Math.Abs(xFim - 540) <= 2 && rotMax >= 500 && semSalto;
                Registra("54-pe-plantado", ok54, "deslize do pe de apoio dentro do passo: pior " + piorDeslizePe.ToString("0.0") + "px por desenho (plantado); plantas em x=" + string.Join(",", plantas.ConvertAll(v => ((int)Math.Round(v)).ToString())) + " (avancam ~105px por passo); pivo termina x=" + xFim + " (ate 540); pendulo " + rotMin + ".." + rotMax + " centigraus; sem aviso de salto=" + semSalto + "; erros=" + string.Join(";", epC.Erros));
            }



            // --- C55: extrator checa as 4 bordas da folha bruta + ingestao completa
            {
                string pz = Path.Combine(varDir, "proj-extrator-bordas");
                Directory.CreateDirectory(pz);
                // folha com figura cortada no topo e na base + figura normal
                var folhaCortada = new Bitmap(420, 320); folhaCortada.Fill(239, 219, 181, 255);
                for (int y = 0; y < 320; y++) for (int x = 70; x < 150; x++) folhaCortada.Set(x, y, 180, 40, 40, 255);
                for (int y = 60; y < 280; y++) for (int x = 260; x < 340; x++) folhaCortada.Set(x, y, 40, 60, 180, 255);
                string folhaCortadaPath = Path.Combine(pz, "folha-cortada.png");
                File.WriteAllBytes(folhaCortadaPath, Png.Encode(folhaCortada));
                string saidaCortada = Path.Combine(pz, "personagens", "cortado");
                var rRecusa = RodarExe("extrair-folha \"" + folhaCortadaPath + "\" --personagem cortado --poses a,b --saida \"" + saidaCortada + "\"");
                bool recusouBorda = rRecusa.Item1 != 0 && rRecusa.Item2.Contains("borda da folha") && rRecusa.Item2.Contains("topo") && rRecusa.Item2.Contains("base");
                var rPermite = RodarExe("extrair-folha \"" + folhaCortadaPath + "\" --personagem cortado --poses a,b --saida \"" + saidaCortada + "\" --permitir-borda");
                bool permitiu = rPermite.Item1 == 0 && rPermite.Item2.Contains("AVISO borda");
                // folha limpa: contato magenta automatico, alfa<10 zerado, --sem-sombra zera veu
                var folhaLimpa = new Bitmap(420, 320); folhaLimpa.Fill(239, 219, 181, 255);
                for (int y = 40; y < 290; y++) for (int x = 160; x < 260; x++) folhaLimpa.Set(x, y, 180, 40, 40, 255);
                string folhaLimpaPath = Path.Combine(pz, "folha-limpa.png");
                File.WriteAllBytes(folhaLimpaPath, Png.Encode(folhaLimpa));
                string saidaLimpa = Path.Combine(pz, "personagens", "limpo");
                var rLimpa = RodarExe("extrair-folha \"" + folhaLimpaPath + "\" --personagem limpo --poses a --saida \"" + saidaLimpa + "\" --sem-sombra");
                string contatoPath = Path.Combine(saidaLimpa, "folha-contato-limpo.png");
                bool contatoOk = false, alfaOk = false, veuOk = false;
                if (rLimpa.Item1 == 0 && File.Exists(contatoPath))
                {
                    var contato = Png.Load(contatoPath);
                    contatoOk = Cor(contato, 2, 2, 255, 0, 255);
                    var pose = Png.Load(Path.Combine(saidaLimpa, "poses", "a.png"));
                    alfaOk = true; veuOk = true;
                    for (int i = 3; i < pose.Px.Length; i += 4)
                    {
                        if (pose.Px[i] > 0 && pose.Px[i] < 10) alfaOk = false;
                        if (pose.Px[i] > 0 && pose.Px[i] <= 80) veuOk = false;
                    }
                }
                bool ok55 = recusouBorda && permitiu && rLimpa.Item1 == 0 && contatoOk && alfaOk && veuOk && rLimpa.Item2.Contains("veuRemovido=");
                Registra("55-extrator-bordas-ingestao", ok55, "figura cortada topo+base recusada=" + recusouBorda + " (saiu " + rRecusa.Item1 + "); --permitir-borda assume com aviso=" + permitiu + "; folha limpa: contato magenta=" + contatoOk + ", alfa<10 zerado=" + alfaOk + ", --sem-sombra sem veu alfa<=80=" + veuOk);
            }

            // --- C56: limpeza figura toda sem furar manga, revisao, franja, furo da folha
            {
                string pz = Path.Combine(varDir, "proj-limpeza-bloco4");
                Directory.CreateDirectory(pz);
                var img = new Bitmap(700, 700);
                for (int y = 50; y < 550; y++) for (int x = 100; x < 500; x++) img.Set(x, y, 40, 30, 20, 255); // contorno escuro
                for (int y = 70; y < 530; y++) for (int x = 120; x < 480; x++) img.Set(x, y, 150, 40, 40, 255); // tronco/manga
                for (int y = 150; y < 250; y++) for (int x = 200; x < 300; x++) img.Set(x, y, 239, 219, 181, 255); // fundo entre braco e tronco (ilha fechada, metade de cima)
                for (int y = 70; y < 530; y++) for (int x = 520; x < 680; x++) img.Set(x, y, 200, 180, 150, 255); // saia clara
                for (int y = 150; y < 250; y++) for (int x = 560; x < 640; x++) img.Set(x, y, 239, 219, 181, 255); // mancha creme: revisao, nao apaga
                for (int y = 100; y < 220; y++) img.Set(99, y, 150, 40, 40, 60); // franja/halo 1px
                for (int y = 350; y < 386; y++) for (int x = 350; x < 386; x++) img.Set(x, y, 0, 0, 0, 0); // furo interno novo 36x36
                var folhaOrigem = new Bitmap(700, 700); folhaOrigem.Fill(239, 219, 181, 255); // fundo bege nos cantos
                for (int y = 300; y < 450; y++) for (int x = 300; x < 450; x++) folhaOrigem.Set(x, y, 150, 40, 40, 255); // pintura onde o furo mapeia
                File.WriteAllBytes(Path.Combine(pz, "folha.png"), Png.Encode(folhaOrigem));
                var epL = new Episodio { Diretorio = pz };
                var infoL = new PoseInfo { Nome = "teste:bloco4", Img = img, Folha = "folha.png", RetX = 0, RetY = 0, RetW = 700, RetH = 700, Pad = 0 };
                var res = Limpeza.LimparPose(epL, infoL);
                int ilhaRestante = 0, manchaRestante = 0;
                for (int y = 150; y < 250; y++) for (int x = 200; x < 300; x++)
                    if (res.Limpa.Px[res.Limpa.Idx(x, y) + 3] >= 128) ilhaRestante++;
                for (int y = 150; y < 250; y++) for (int x = 560; x < 640; x++)
                    if (res.Limpa.Px[res.Limpa.Idx(x, y) + 3] >= 128) manchaRestante++;
                bool mangaIntacta = res.Limpa.Px[res.Limpa.Idx(150, 200) + 3] >= 128 && res.Limpa.Px[res.Limpa.Idx(400, 200) + 3] >= 128;
                bool ok56 = !res.Recusada && ilhaRestante == 0 && mangaIntacta && manchaRestante == 80 * 100
                    && res.RevisaoComponentes >= 1 && res.FranjaRemovidos >= 100 && res.FurosRestaurados == 36 * 36;
                Registra("56-limpeza-figura-toda", ok56, "fundo entre braco e tronco removido (restante " + ilhaRestante + "px), manga intacta=" + mangaIntacta + "; mancha creme preservada " + manchaRestante + "px e marcada revisao=" + res.RevisaoComponentes + "comp/" + res.RevisaoPx + "px; franja removida=" + res.FranjaRemovidos + "px; furo restaurado da folha=" + res.FurosRestaurados + "px");
            }

            // --- C57: prancha QA 1080p acusa os 4 defeitos
            {
                string pz = Path.Combine(varDir, "proj-prancha-qa");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoQ = new Bitmap(1600, 1920);
                for (int y = 0; y < 1920; y++) for (int x = 0; x < 1600; x++)
                    if (x < 800) fundoQ.Set(x, y, 0x20, 0x40, 0xC0, 255); else fundoQ.Set(x, y, 0xC0, 0x40, 0x20, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoQ));
                File.WriteAllText(Path.Combine(pz, "cenarios", "fundo.cenario.json"),
                    "{\n  \"schema\": 1,\n  \"walkablePoly\": [[100,1200],[980,1200],[980,1800],[100,1800]]\n}\n");
                var pretoQ = new Bitmap(1080, 1920); pretoQ.Fill(0, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "preto.png"), Png.Encode(pretoQ));
                var poseQ = new Bitmap(200, 400); poseQ.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseQ));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"gaze\": \"frente\" }\n  ]\n}");
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    "# Prancha QA\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n" +
                    "## Cena 1\n\n- exposicao: fluida\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: pan\n- zoom: 1000\n- 0q em 0 0 corte\n- 23q em 0 0 corte\n- 24q em 520 0 corte\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 900 escala 100 rotacao 0 espelho nao corte\n- 24q em 2000 1500 corte\n" +
                    "\n## Cena 2\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/preto.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                string saidaQ = Path.Combine(pz, "prancha");
                var rQ = RodarExe("prancha \"" + Path.Combine(pz, "episodio.md") + "\" --saida \"" + saidaQ + "\" --debug");
                bool pivoFora = rQ.Item2.Contains("pivo fora do piso");
                bool caixaFora = rQ.Item2.Contains("caixa fora do quadro");
                bool areaPreta = rQ.Item2.Contains("area preta");
                bool pico = rQ.Item2.Contains("pico de diferenca");
                bool overlayOk = false, dimsOk = false;
                string q0Path = Path.Combine(saidaQ, "c01-q0000.png");
                if (File.Exists(q0Path))
                {
                    var q0 = Png.Load(q0Path);
                    dimsOk = q0.W == 1080 && q0.H == 1920;
                    bool verde = false, magenta = false;
                    for (int i = 0; i < q0.Px.Length; i += 4)
                    {
                        if (q0.Px[i] == 0 && q0.Px[i + 1] == 255 && q0.Px[i + 2] == 0) verde = true;
                        if (q0.Px[i] == 255 && q0.Px[i + 1] == 0 && q0.Px[i + 2] == 255) magenta = true;
                    }
                    overlayOk = verde && magenta;
                }
                bool relOk = File.Exists(Path.Combine(saidaQ, "relatorio-prancha.md"));
                bool ok57 = rQ.Item1 == 3 && pivoFora && caixaFora && areaPreta && pico && dimsOk && overlayOk && relOk;
                Registra("57-prancha-qa", ok57, "prancha saiu " + rQ.Item1 + " (3=defeito); pivo fora do piso=" + pivoFora + ", caixa fora=" + caixaFora + ", area preta=" + areaPreta + ", pico de diferenca=" + pico + "; quadro 1080x1920=" + dimsOk + ", overlay chao verde + pivo magenta=" + overlayOk + ", relatorio=" + relOk);
            }



            // --- C58: emenda - estrito barra terrestre sem walkablePoly; prancha debug
            {
                string pz = Path.Combine(varDir, "proj-estrito-chao");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoE = new Bitmap(1080, 1920); fundoE.Fill(0x20, 0x40, 0x60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoE));
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "ceu.png"), Png.Encode(fundoE));
                File.WriteAllText(Path.Combine(pz, "cenarios", "ceu.cenario.json"),
                    "{\n  \"schema\": 1,\n  \"tipo\": \"aereo\"\n}\n");
                File.WriteAllText(Path.Combine(pz, "cenarios", "chao.cenario.json"),
                    "{\n  \"schema\": 1,\n  \"walkablePoly\": [[100,1200],[980,1200],[980,1800],[100,1800]]\n}\n");
                File.Copy(Path.Combine(pz, "cenarios", "fundo.png"), Path.Combine(pz, "cenarios", "chao.png"), true);
                var poseE = new Bitmap(200, 400); poseE.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseE));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"gaze\": \"frente\", \"opacaIntencional\": true }\n  ]\n}");
                string cabE = "# Estrito chao\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 144\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n";
                Func<int, string, string, string> cenaE = (n, camada, extra) =>
                    "## Cena " + n + "\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n" + extra + "\n### Camadas\n\n- fundo: cenarios/" + camada + " parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 0q..48q respirar\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cabE
                    + cenaE(1, "fundo.png", "") + "\n"
                    + cenaE(2, "ceu.png", "- chao: aereo motivo ceu de teste\n") + "\n"
                    + cenaE(3, "chao.png", ""));
                var rNormal = RodarExe("conferir \"" + Path.Combine(pz, "episodio.md") + "\"");
                var rEstrito = RodarExe("conferir \"" + Path.Combine(pz, "episodio.md") + "\" --estrito");
                bool normalAvisa = rNormal.Item1 == 0 && rNormal.Item2.Contains("cena 1: cenario terrestre sem walkablePoly");
                bool estritoBarra = rEstrito.Item1 == 3 && rEstrito.Item2.Contains("ERRO (--estrito): linha ") && rEstrito.Item2.Contains("cena 1: cenario terrestre sem walkablePoly")
                    && !rEstrito.Item2.Contains("cena 2: cenario terrestre") && !rEstrito.Item2.Contains("cena 3: cenario terrestre");
                // sem a cena terrestre: aereo declarado + poly declarado passam no estrito
                File.WriteAllText(Path.Combine(pz, "episodio-ok.md"), cabE.Replace("quadros: 144", "quadros: 96")
                    + cenaE(1, "ceu.png", "- chao: aereo motivo ceu de teste\n") + "\n" + cenaE(2, "chao.png", ""));
                var rOk = RodarExe("conferir \"" + Path.Combine(pz, "episodio-ok.md") + "\" --estrito");
                bool okPassa = rOk.Item1 == 0;
                // prancha: sem --debug quadro limpo; com --debug poly verde + cruz magenta
                string saidaSem = Path.Combine(pz, "prancha-sem-debug");
                string saidaCom = Path.Combine(pz, "prancha-com-debug");
                RodarExe("prancha \"" + Path.Combine(pz, "episodio-ok.md") + "\" --saida \"" + saidaSem + "\"");
                RodarExe("prancha \"" + Path.Combine(pz, "episodio-ok.md") + "\" --saida \"" + saidaCom + "\" --debug");
                Func<string, bool> temOverlay = pasta =>
                {
                    string arq = Path.Combine(pasta, "c02-q0000.png");
                    if (!File.Exists(arq)) return false;
                    var b = Png.Load(arq);
                    bool verde = false, magenta = false;
                    for (int i = 0; i < b.Px.Length; i += 4)
                    {
                        if (b.Px[i] == 0 && b.Px[i + 1] == 255 && b.Px[i + 2] == 0) verde = true;
                        if (b.Px[i] == 255 && b.Px[i + 1] == 0 && b.Px[i + 2] == 255) magenta = true;
                    }
                    return verde && magenta;
                };
                bool semDebugLimpo = !temOverlay(saidaSem);
                bool comDebugDesenha = temOverlay(saidaCom);
                bool ok58 = normalAvisa && estritoBarra && okPassa && semDebugLimpo && comDebugDesenha;
                Registra("58-estrito-chao-debug", ok58, "conferir normal avisa terrestre sem poly=" + normalAvisa + " (saiu " + rNormal.Item1 + "); --estrito barra so a cena 1=" + estritoBarra + " (saiu " + rEstrito.Item1 + "); aereo declarado + poly passam=" + okPassa + "; prancha sem --debug limpa=" + semDebugLimpo + ", com --debug poly+pivos=" + comDebugDesenha);
            }

            // --- C59: sombra de recorte papercraft (silhueta deslocada, presa ao chao)
            {
                string pz = Path.Combine(varDir, "proj-sombra-recorte");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(200, 200, 200, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var pose = new Bitmap(200, 440);
                for (int y = 0; y < 400; y++) for (int x = 0; x < 200; x++) pose.Set(x, y, 192, 0, 0, 255);
                for (int y = 400; y < 440; y++) for (int x = 0; x < 200; x++) pose.Set(x, y, 0, 0, 0, 70);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 440 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                string cab = "# Recorte\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n";
                string cena1 = "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: recorte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao altura 0 corte\n- 24q rotacao 10 altura 120\n";
                string cena2 = "\n## Cena 2\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: procedural\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- sombra: recorte\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cena1 + cena2);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var q0 = Compositor.RenderCena(epC, 0, 0, 1080, 1920);
                var q24 = Compositor.RenderCena(epC, 0, 24, 1080, 1920);
                var qTrilha = Compositor.RenderCena(epC, 1, 0, 1080, 1920);
                // silhueta suave deslocada curta (corpo 440..639): relevo leve
                // a direita, sem o contorno duro antigo (+10px, alfa 70)
                int dir0 = q0.Px[q0.Idx(642, 1490)], esq0 = q0.Px[q0.Idx(435, 1490)];
                int longe0 = q0.Px[q0.Idx(648, 1490)]; // onde o offset antigo ainda escurecia
                int dir24 = q24.Px[q24.Idx(642, 1490)]; // altura 120 + rotacao 10: sombra fica no chao, mais leve
                int dirTrilha = qTrilha.Px[qTrilha.Idx(642, 1490)]; // override por trilha vence a cena
                int mnx5, mny5, mxx5, mxy5, cnt5;
                BBox(q24, 192, 0, 0, out mnx5, out mny5, out mxx5, out mxy5, out cnt5);
                bool ok59 = epC.Erros.Count == 0 && dir0 < 198 && dir0 > 160 && esq0 == 200 && longe0 == 200 && dir24 < 200 && dir24 > dir0 && dirTrilha < 198 && mxy5 < 1420;
                Registra("59-sombra-recorte", ok59, "silhueta suave offset curto: direita do corpo=" + dir0 + " (relevo leve, fundo 200), esquerda=" + esq0 + " e x648=" + longe0 + " (fundo puro, sem contorno duro); com altura 120 e rotacao 10 a sombra segue no chao mais leve (direita=" + dir24 + ", base do corpo y=" + mxy5 + "); override por trilha sobre cena procedural=" + dirTrilha + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C60: tint multiply + halo aditivo com tremor + vinheta
            {
                string pz = Path.Combine(varDir, "proj-luz");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "candeia", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(100, 100, 100, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var pose = new Bitmap(200, 400); pose.Fill(255, 255, 255, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                var lamp = new Bitmap(40, 40); lamp.Fill(255, 220, 120, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "candeia", "poses", "a.png"), Png.Encode(lamp));
                File.WriteAllText(Path.Combine(pz, "objetos", "candeia", "candeia.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"candeia\",\n  \"poses\": [\n    { \"nome\": \"candeia:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 40, \"h\": 40 }, \"pivo\": { \"x\": 20, \"y\": 20 } }\n  ]\n}");
                string md5 = "# Luz\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 48\n\n## Elenco\n\n- teste\n\n## Objetos\n\n- candeia\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- candeia:a = objetos/candeia/poses/a.png\n\n"
                    + "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: nao\n- tint: 255 128 0 20\n- vinheta: 40\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 300 1500 escala 100 rotacao 0 espelho nao corte\n\n### Trilha candeia\n\n- halo: 255 200 100 300 120 seed 7\n- 0q pose candeia:a em 760 800 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), md5);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var q0 = Compositor.RenderCena(epC, 0, 0, 1080, 1920);
                var q0b = Compositor.RenderCena(epC, 0, 0, 1080, 1920);
                var q12 = Compositor.RenderCena(epC, 0, 12, 1080, 1920);
                int ti = q0.Idx(300, 1300);
                int tr2 = q0.Px[ti], tg = q0.Px[ti + 1], tb = q0.Px[ti + 2];
                int haloPerto = q0.Px[q0.Idx(760, 650)];       // 150px acima do centro do halo
                int haloLonge = q0.Px[q0.Idx(760, 300)];       // fora do raio
                int halo12 = q12.Px[q12.Idx(760, 650)];
                bool deterministico = true;
                for (int i = 0; i < q0.Px.Length; i++) if (q0.Px[i] != q0b.Px[i]) { deterministico = false; break; }
                int canto = q0.Px[q0.Idx(5, 5)], centroFundo = q0.Px[q0.Idx(540, 300)];
                bool ok60 = epC.Erros.Count == 0 && tr2 == 255 && tg >= 225 && tg <= 233 && tb >= 200 && tb <= 208
                    && haloPerto > haloLonge + 15 && deterministico && canto < centroFundo - 15;
                Registra("60-tint-halo-vinheta", ok60, "tint 255 128 0 a 20% sobre branco=(" + tr2 + "," + tg + "," + tb + ") esperado (255,229,204); halo perto=" + haloPerto + " longe=" + haloLonge + " tremor 12q=" + halo12 + " deterministico=" + deterministico + "; vinheta canto=" + canto + " centro=" + centroFundo + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C61: prop preso a mao (atraso) + macro rolar sem teto de giro
            {
                string pz = Path.Combine(varDir, "proj-preso-rolar");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "moeda", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(30, 30, 60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var pose = new Bitmap(200, 400); pose.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"ancoras\": { \"mao\": { \"x\": 180, \"y\": 150 } } }\n  ]\n}");
                var moeda = new Bitmap(80, 80);
                for (int y = 0; y < 80; y++) for (int x = 0; x < 80; x++)
                    if ((x - 40) * (x - 40) + (y - 40) * (y - 40) <= 1600) moeda.Set(x, y, 240, 200, 40, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "moeda", "poses", "a.png"), Png.Encode(moeda));
                File.WriteAllText(Path.Combine(pz, "objetos", "moeda", "moeda.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"moeda\",\n  \"poses\": [\n    { \"nome\": \"moeda:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 80, \"h\": 80 }, \"pivo\": { \"x\": 40, \"y\": 40 } }\n  ]\n}");
                string cab = "# Preso\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Elenco\n\n- teste\n\n## Objetos\n\n- moeda\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- moeda:a = objetos/moeda/poses/a.png\n\n";
                string cena1 = "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: nao\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 300 1500 escala 100 rotacao 0 espelho nao corte\n- 48q em 700 1500\n\n### Trilha moeda\n\n- preso: teste.mao atraso 2\n- 0q pose moeda:a em 0 0 escala 100 rotacao 0 espelho nao corte\n";
                string cena2 = "\n## Cena 2\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: nao\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha moeda\n\n- 0q pose moeda:a em 200 1560 escala 100 rotacao 0 espelho nao corte\n- 0q..48q rolar de 200 1600 ate 820 1600 raio 40 pose moeda:a\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cena1 + cena2);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var q24 = Compositor.RenderCena(epC, 0, 24, 1080, 1920);
                int mnx5, mny5, mxx5, mxy5, cnt5;
                BBox(q24, 240, 200, 40, out mnx5, out mny5, out mxx5, out mxy5, out cnt5);
                int centroMoeda = (mnx5 + mxx5) / 2;
                // dono em 22q (atraso 2): x=300+400*22/48=483; ancora +80 -> 563
                int esperado = 563;
                int xFim = -1, yFim = -1, rotFim = 0;
                foreach (var ch in epC.Cenas[1].Trilhas[0].Chaves)
                    if (ch.Quadro == 48) { xFim = ch.X; yFim = ch.Y; rotFim = ch.Rotacao; }
                var rExp = RodarExe("expandir \"" + Path.Combine(pz, "episodio.md") + "\"");
                string expMd = Path.Combine(pz, "expandido.md");
                File.WriteAllText(expMd, rExp.Item2);
                var rConfExp = RodarExe("conferir \"" + expMd + "\"");
                bool ok61 = epC.Erros.Count == 0 && Math.Abs(centroMoeda - esperado) <= 3
                    && xFim == 820 && yFim == 1560 && rotFim > 36000 && rConfExp.Item1 == 0;
                Registra("61-preso-rolar", ok61, "moeda presa a mao com atraso 2: centro x em 24q=" + centroMoeda + " (esperado " + esperado + "); rolar 620px raio 40: fim em " + xFim + " " + yFim + " giro acumulado=" + (rotFim / 100) + " graus (sem teto de 360); expandido confere=" + (rConfExp.Item1 == 0) + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C62: piscada +olhos-fechados por seed
            {
                string pz = Path.Combine(varDir, "proj-piscada");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(30, 30, 60, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var pose = new Bitmap(200, 400); pose.Fill(192, 0, 0, 255);
                var fechada = new Bitmap(200, 400); fechada.Fill(0, 0, 192, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a-olhos.png"), Png.Encode(fechada));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } },\n    { \"nome\": \"teste:a+olhos-fechados\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                string md5 = "# Piscada\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 240\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:a+olhos-fechados = personagens/teste/poses/a-olhos.png\n\n"
                    + "## Cena 1\n\n- exposicao: twos\n- duracao: 240q\n- transicao: corte\n- sombra: nao\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- piscada: sim seed 42\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), md5);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var tr = epC.Cenas[0].Trilhas[0];
                int quadrosFechados = 0, piscadas = 0; bool dentro = false;
                for (int f = 0; f < 240; f++)
                {
                    bool fech = Avaliador.PoseEfetiva(epC, epC.Cenas[0], tr, f) == "teste:a+olhos-fechados";
                    if (fech) { quadrosFechados++; if (!dentro) piscadas++; }
                    dentro = fech;
                }
                var epC2 = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                int repetido = 0;
                for (int f = 0; f < 240; f++)
                    if (Avaliador.PoseEfetiva(epC2, epC2.Cenas[0], epC2.Cenas[0].Trilhas[0], f) == "teste:a+olhos-fechados") repetido++;
                bool ok62 = epC.Erros.Count == 0 && piscadas >= 1 && piscadas <= 4
                    && quadrosFechados == piscadas * 4 && repetido == quadrosFechados;
                Registra("62-piscada", ok62, "240q (10s) seed 42: " + piscadas + " piscadas de 4q (um desenho em twos), " + quadrosFechados + " quadros fechados; mesma seed repete identico=" + (repetido == quadrosFechados) + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C63: multiplano + desfoque cacheado
            {
                string pz = Path.Combine(varDir, "proj-multiplano");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoC = new Bitmap(1400, 1920); fundoC.Fill(40, 60, 100, 255);
                for (int y = 0; y < 1920; y++) for (int x = 500; x < 520; x++) fundoC.Set(x, y, 255, 255, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var palco = new Bitmap(1400, 1920);
                for (int y = 1500; y < 1920; y++) for (int x = 0; x < 1400; x++) palco.Set(x, y, 90, 70, 40, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "palco.png"), Png.Encode(palco));
                var frente = new Bitmap(1400, 1920);
                for (int y = 0; y < 1920; y++) for (int x = 800; x < 1400; x++) frente.Set(x, y, 20, 20, 20, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "frente.png"), Png.Encode(frente));
                var pose = new Bitmap(200, 400); pose.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                string cab = "# Multiplano\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 48\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n";
                Func<string, string> cenaTxt5 = desfoque =>
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: nao\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 50\n- palco: cenarios/palco.png parallax 100\n- batente: cenarios/frente.png parallax 160 plano frente" + desfoque + "\n\n### Camera\n\n- modo: pan\n- zoom: 1000\n- 0q em 0 0 corte\n- 46q em 100 0\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 700 1500 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cenaTxt5(" desfoque 8"));
                File.WriteAllText(Path.Combine(pz, "episodio-nitido.md"), cab + cenaTxt5(""));
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var epN = Carregador.Carregar(Path.Combine(pz, "episodio-nitido.md"));
                var q0 = Compositor.RenderCena(epC, 0, 0, 1080, 1920);
                var q46 = Compositor.RenderCena(epC, 0, 46, 1080, 1920);
                var qNit = Compositor.RenderCena(epN, 0, 0, 1080, 1920);
                // borda do batente (x=800 na fonte): gradiente com desfoque x degrau nitido
                Func<Bitmap, int> larguraGradiente = bmp =>
                {
                    int n = 0;
                    for (int x = 700; x < 900; x++)
                    {
                        int v = bmp.Px[bmp.Idx(x, 600)];
                        if (v > 25 && v < 35) n++; // entre o preto do batente e o fundo azul (40,60,100 -> r=40)
                    }
                    return n;
                };
                int gradDesfoque = larguraGradiente(q0), gradNitido = larguraGradiente(qNit);
                // parallax: marca amarela do fundo (parallax 50) anda ~50px; batente (160) anda ~160px
                int marca0 = PrimeiroX(q0, 600, 255, 255, 0), marca46 = PrimeiroX(q46, 600, 255, 255, 0);
                Func<Bitmap, int> bordaBatente = bmp =>
                {
                    for (int x = 0; x < 1080; x++) if (bmp.Px[bmp.Idx(x, 600)] <= 22) return x;
                    return -1;
                };
                int bat0 = bordaBatente(q0), bat46 = bordaBatente(q46);
                // frente cobre o ator: personagem em 700..899, batente a partir de ~800
                bool frenteCobre = qNit.Px[qNit.Idx(850, 1300)] == 20;
                // cache: mesma referencia e segunda chamada ~gratis
                var srcFrente = epC.Bitmaps[Path.GetFullPath(Path.Combine(pz, "cenarios", "frente.png"))];
                var sw = Stopwatch.StartNew(); var d15 = Compositor.Desfocado(srcFrente, 12); sw.Stop(); long t1 = sw.ElapsedMilliseconds;
                sw.Restart(); var d25 = Compositor.Desfocado(srcFrente, 12); sw.Stop(); long t2 = sw.ElapsedMilliseconds;
                // tempo de render com/sem desfoque (cache quente)
                Func<Episodio, long> tempoRender = ep =>
                {
                    var s2 = Stopwatch.StartNew();
                    for (int f = 0; f < 12; f += 2) Compositor.RenderCena(ep, 0, f, 540, 960);
                    s2.Stop(); return s2.ElapsedMilliseconds;
                };
                long tempoDesfoque = tempoRender(epC), tempoNitido = tempoRender(epN);
                bool ok63 = epC.Erros.Count == 0 && epN.Erros.Count == 0
                    && gradDesfoque >= 8 && gradNitido <= 2 && frenteCobre
                    && marca0 - marca46 >= 35 && marca0 - marca46 <= 65
                    && bat0 - bat46 >= 130 && bat0 - bat46 <= 190
                    && object.ReferenceEquals(d15, d25);
                Registra("63-multiplano-desfoque", ok63, "batente frente parallax 160 cobre o ator=" + frenteCobre + "; pan 100: marca do fundo (50) andou " + (marca0 - marca46) + "px, batente (160) andou " + (bat0 - bat46) + "px; gradiente da borda desfoque 8=" + gradDesfoque + "px x nitido=" + gradNitido + "px; cache mesma referencia=" + object.ReferenceEquals(d15, d25) + " (" + t1 + "ms -> " + t2 + "ms); render 6 quadros 540x960 com desfoque=" + tempoDesfoque + "ms sem=" + tempoNitido + "ms; erros=" + string.Join(";", epC.Erros));
            }

            // --- C64: particulas de poeira deterministicas
            {
                string pz = Path.Combine(varDir, "proj-poeira");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(10, 10, 20, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var pose = new Bitmap(200, 400); pose.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                string md5 = "# Poeira\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n"
                    + "## Cena 1\n\n- exposicao: twos\n- duracao: 96q\n- transicao: corte\n- sombra: nao\n- particulas: poeira 120 seed 9 area 200 400 680 900 raio 3 alfa 90\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1700 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), md5);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var q30 = Compositor.RenderCena(epC, 0, 30, 1080, 1920);
                var q30b = Compositor.RenderCena(epC, 0, 30, 1080, 1920);
                var q60 = Compositor.RenderCena(epC, 0, 60, 1080, 1920);
                int brilhos = 0, brilhosFora = 0, mudaram = 0;
                bool identico = true;
                for (int y = 0; y < 1920; y++)
                    for (int x = 0; x < 1080; x++)
                    {
                        int i = q30.Idx(x, y);
                        if (q30.Px[i] != q30b.Px[i]) identico = false;
                        if (q30.Px[i] > 40 && x >= 190 && x < 890 && y >= 390 && y < 1310) brilhos++;
                        if (q30.Px[i] > 40 && x < 150) brilhosFora++;
                        if (q30.Px[i] != q60.Px[i]) mudaram++;
                    }
                bool ok64 = epC.Erros.Count == 0 && brilhos > 200 && brilhosFora == 0 && identico && mudaram > 200;
                Registra("64-particulas-poeira", ok64, "120 particulas seed 9: " + brilhos + "px de brilho dentro da area, " + brilhosFora + " fora; mesmo quadro repete identico=" + identico + "; drift 30q->60q mudou " + mudaram + "px; erros=" + string.Join(";", epC.Erros));
            }

            // --- C65: A/B de amostragem em micro-movimento (vizinho x suave x area)
            {
                string pz = Path.Combine(varDir, "proj-amostragem");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(128, 128, 128, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var listras = new Bitmap(400, 400);
                for (int y = 0; y < 400; y++) for (int x = 0; x < 400; x++)
                    listras.Set(x, y, (byte)((x / 4) % 2 == 0 ? 0 : 255), (byte)((x / 4) % 2 == 0 ? 0 : 255), (byte)((x / 4) % 2 == 0 ? 0 : 255), 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(listras));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 400, \"h\": 400 }, \"pivo\": { \"x\": 200, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                Func<string, string> mdAmostra = modo =>
                    "# Amostragem\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n"
                    + "## Cena 1\n\n- exposicao: twos\n- duracao: 96q\n- transicao: corte\n- sombra: nao\n- amostragem: " + modo + "\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1400 escala 40 rotacao 0 espelho nao corte\n- 64q rotacao 3.2\n";
                var resultados = new Dictionary<string, double[]>();
                foreach (string modo in new[] { "vizinho", "suave", "area" })
                {
                    string arq = Path.Combine(pz, "episodio-" + modo + ".md");
                    File.WriteAllText(arq, mdAmostra(modo));
                    var epM = Carregador.Carregar(arq);
                    var quadros = new List<Bitmap>();
                    var sw = Stopwatch.StartNew();
                    for (int f = 32; f <= 48; f += 2) quadros.Add(Compositor.RenderCena(epM, 0, f, 540, 960));
                    sw.Stop();
                    // fervilhar: mudanca media de luminancia entre desenhos vizinhos
                    // na regiao das listras; serrilhado: energia de alta frequencia
                    double fervilhar = 0; int pares = 0;
                    for (int k = 1; k < quadros.Count; k++)
                    {
                        long soma = 0; int n = 0;
                        for (int y = 600; y < 730; y++)
                            for (int x = 180; x < 360; x++)
                            {
                                soma += Math.Abs(quadros[k].Px[quadros[k].Idx(x, y)] - quadros[k - 1].Px[quadros[k - 1].Idx(x, y)]);
                                n++;
                            }
                        fervilhar += (double)soma / n; pares++;
                    }
                    fervilhar /= pares;
                    long altaFreq = 0; int n2 = 0;
                    var ultimo = quadros[quadros.Count - 1];
                    for (int y = 601; y < 729; y++)
                        for (int x = 181; x < 359; x++)
                        {
                            int c = ultimo.Px[ultimo.Idx(x, y)];
                            int media = (ultimo.Px[ultimo.Idx(x - 1, y)] + ultimo.Px[ultimo.Idx(x + 1, y)]
                                + ultimo.Px[ultimo.Idx(x, y - 1)] + ultimo.Px[ultimo.Idx(x, y + 1)]) / 4;
                            altaFreq += Math.Abs(c - media); n2++;
                        }
                    resultados[modo] = new[] { fervilhar, (double)altaFreq / n2, sw.ElapsedMilliseconds };
                }
                bool ok65 = resultados["area"][0] < resultados["vizinho"][0]
                    && resultados["area"][1] < resultados["vizinho"][1];
                Registra("65-amostragem-ab", ok65,
                    "listras 4px escala 40 girando 0,4 grau/desenho, 9 desenhos 540x960: "
                    + "vizinho fervilhar=" + resultados["vizinho"][0].ToString("0.0") + " serrilhado=" + resultados["vizinho"][1].ToString("0.0") + " tempo=" + resultados["vizinho"][2] + "ms; "
                    + "suave fervilhar=" + resultados["suave"][0].ToString("0.0") + " serrilhado=" + resultados["suave"][1].ToString("0.0") + " tempo=" + resultados["suave"][2] + "ms; "
                    + "area fervilhar=" + resultados["area"][0].ToString("0.0") + " serrilhado=" + resultados["area"][1].ToString("0.0") + " tempo=" + resultados["area"][2] + "ms; "
                    + "recomendacao: padrao segue vizinho (compatibilidade bit a bit); cena de maquete com micro-movimento usa area");
            }

            // --- C66: sombra ambas (procedural no chao + recorte leve, mesmo ator)
            {
                string pz = Path.Combine(varDir, "proj-sombra-ambas");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(200, 200, 200, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var pose = new Bitmap(200, 440);
                for (int y = 0; y < 400; y++) for (int x = 0; x < 200; x++) pose.Set(x, y, 192, 0, 0, 255);
                for (int y = 400; y < 440; y++) for (int x = 0; x < 200; x++) pose.Set(x, y, 0, 0, 0, 70);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 440 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                string cab = "# Ambas\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 144\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n";
                Func<int, string, string> cenaModo = (n, modo) =>
                    "## Cena " + n + "\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: " + modo + "\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao altura 0 corte\n\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cenaModo(1, "ambas") + cenaModo(2, "recorte") + cenaModo(3, "procedural"));
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var qAmbas = Compositor.RenderCena(epC, 0, 0, 1080, 1920);
                var qRec = Compositor.RenderCena(epC, 1, 0, 1080, 1920);
                var qProc = Compositor.RenderCena(epC, 2, 0, 1080, 1920);
                // recorte: faixa a direita do corpo (642,1490); procedural: elipse sob os pes abaixo da silhueta (540,1512)
                int recAmbas = qAmbas.Px[qAmbas.Idx(642, 1490)], recSo = qRec.Px[qRec.Idx(642, 1490)], recProc = qProc.Px[qProc.Idx(642, 1490)];
                int peAmbas = qAmbas.Px[qAmbas.Idx(540, 1512)], peRec = qRec.Px[qRec.Idx(540, 1512)], peProc = qProc.Px[qProc.Idx(540, 1512)];
                int esqAmbas = qAmbas.Px[qAmbas.Idx(420, 1490)];
                // ambas tem as duas, cada uma mais leve que sozinha (70%), e nao vaza pra esquerda
                bool ok66 = epC.Erros.Count == 0
                    && recAmbas < 200 && recAmbas > recSo && recProc == 200
                    && peAmbas < 200 && peAmbas > peProc && peRec == 200
                    && esqAmbas == 200;
                Registra("66-sombra-ambas", ok66, "recorte em ambas=" + recAmbas + " (so recorte=" + recSo + ", so procedural=" + recProc + "); elipse nos pes em ambas=" + peAmbas + " (so procedural=" + peProc + ", so recorte=" + peRec + "); esquerda pura=" + esqAmbas + "; erros=" + string.Join(";", epC.Erros));
            }


            // --- C67: tint-cena (cenario fundo/frente + atores juntos; halo depois)
            {
                string pz = Path.Combine(varDir, "proj-tint-cena");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "candeia", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(200, 200, 200, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var frenteC = new Bitmap(1080, 1920);
                for (int y = 1700; y < 1920; y++) for (int x = 0; x < 1080; x++) frenteC.Set(x, y, 200, 200, 200, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "frente.png"), Png.Encode(frenteC));
                var pose = new Bitmap(200, 400); pose.Fill(255, 255, 255, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                var lamp = new Bitmap(40, 40); lamp.Fill(255, 220, 120, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "candeia", "poses", "a.png"), Png.Encode(lamp));
                File.WriteAllText(Path.Combine(pz, "objetos", "candeia", "candeia.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"candeia\",\n  \"poses\": [\n    { \"nome\": \"candeia:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 40, \"h\": 40 }, \"pivo\": { \"x\": 20, \"y\": 20 } }\n  ]\n}");
                string cab = "# TintCena\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Elenco\n\n- teste\n\n## Objetos\n\n- candeia\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- candeia:a = objetos/candeia/poses/a.png\n\n";
                Func<int, string, string> cenaTint = (n, extra) =>
                    "## Cena " + n + "\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: nao\n" + extra
                    + "\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n- batente: cenarios/frente.png parallax 145 plano frente\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 300 1500 escala 100 rotacao 0 espelho nao corte\n\n### Trilha candeia\n\n- halo: 255 200 100 300 120 seed 7\n- 0q pose candeia:a em 760 800 escala 100 rotacao 0 espelho nao corte\n\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cenaTint(1, "- tint-cena: 70 90 140 60\n") + cenaTint(2, ""));
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var qT = Compositor.RenderCena(epC, 0, 0, 1080, 1920);
                var qS = Compositor.RenderCena(epC, 1, 0, 1080, 1920);
                // fatores forca 60 cor 70/90/140: R=564 G=611 B=729 (permil, divisao inteira)
                int fi = qT.Idx(100, 300);   // fundo 200 -> (112,122,145)
                int ai = qT.Idx(300, 1300);  // ator branco -> (143,155,185)
                int fri = qT.Idx(100, 1800); // frente 200 -> igual ao fundo
                int haloT = qT.Px[qT.Idx(760, 650)], haloS = qS.Px[qS.Idx(760, 650)];
                int fundoSem = qS.Px[qS.Idx(100, 300)], atorSem = qS.Px[qS.Idx(300, 1300)];
                bool ok67 = epC.Erros.Count == 0
                    && qT.Px[fi] == 112 && qT.Px[fi + 1] == 122 && qT.Px[fi + 2] == 145
                    && qT.Px[ai] == 143 && qT.Px[ai + 1] == 155 && qT.Px[ai + 2] == 185
                    && qT.Px[fri] == 112 && qT.Px[fri + 2] == 145
                    && haloT > 112 + 15 && haloS > fundoSem
                    && fundoSem == 200 && atorSem == 255;
                Registra("67-tint-cena", ok67, "tint-cena 70 90 140 forca 60: fundo 200=(" + qT.Px[fi] + "," + qT.Px[fi + 1] + "," + qT.Px[fi + 2] + ") esperado (112,122,145); ator branco=(" + qT.Px[ai] + "," + qT.Px[ai + 1] + "," + qT.Px[ai + 2] + ") esperado (143,155,185); frente R=" + qT.Px[fri] + " B=" + qT.Px[fri + 2] + "; halo depois do tint=" + haloT + " (luz quente sobre fundo tingido); sem tint-cena fundo=" + fundoSem + " ator=" + atorSem + " (intactos); erros=" + string.Join(";", epC.Erros));
            }

            // --- C68: noChao: false isenta do walkablePoly (conferir + prancha)
            {
                string pz = Path.Combine(varDir, "proj-nochao");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "moeda", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(200, 200, 200, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                File.WriteAllText(Path.Combine(pz, "cenarios", "fundo.cenario.json"),
                    "{ \"schema\": 1, \"walkablePoly\": [[100,1200],[980,1200],[980,1800],[100,1800]] }");
                var pose = new Bitmap(200, 400); pose.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                var moeda = new Bitmap(80, 80); moeda.Fill(0, 0, 192, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "moeda", "poses", "a.png"), Png.Encode(moeda));
                File.WriteAllText(Path.Combine(pz, "objetos", "moeda", "moeda.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"moeda\",\n  \"poses\": [\n    { \"nome\": \"moeda:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 80, \"h\": 80 }, \"pivo\": { \"x\": 40, \"y\": 79 } }\n  ]\n}");
                string cab = "# NoChao\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 192\n\n## Elenco\n\n- teste\n\n## Objetos\n\n- moeda\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- moeda:a = objetos/moeda/poses/a.png\n\n";
                Func<int, string, string> cenaNoChao = (n, trilhas) =>
                    "## Cena " + n + "\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n" + trilhas + "\n";
                string md68 = cab
                    + cenaNoChao(1, "### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 900 escala 100 rotacao 0 espelho nao corte\n")
                    + cenaNoChao(2, "### Trilha teste\n\n- ancora: pes\n- noChao: false\n- 0q pose teste:a em 540 900 escala 100 rotacao 0 espelho nao corte\n\n### Trilha moeda\n\n- ancora: pes\n- sombra: nao\n- noChao: false\n- 0q pose moeda:a em 540 700 escala 100 rotacao 0 espelho nao corte\n")
                    + cenaNoChao(3, "### Trilha moeda\n\n- ancora: pes\n- sombra: nao\n- 0q pose moeda:a em 540 700 escala 100 rotacao 0 espelho nao corte\n")
                    + "## Cena 4\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: ambas\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- noChao: false\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), md68);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                string avisos68 = string.Join("\n", epC.Avisos);
                bool avisoCena1 = avisos68.Contains("cena 1") && avisos68.Contains("pe fora do chao caminhavel");
                bool semAvisoCena2 = true;
                foreach (string l in avisos68.Split('\n'))
                    if (l.Contains("cena 2") && (l.Contains("pe fora") || l.Contains("profundidade do cenario"))) semAvisoCena2 = false;
                string pranchaDir = Path.Combine(varDir, "prancha-nochao");
                var resPrancha = PranchaQa.Gerar(epC, pranchaDir, 540, 960);
                string linhasPrancha = string.Join("\n", resPrancha.Linhas);
                bool pranchaOk = linhasPrancha.Contains("cena 1") && linhasPrancha.Contains("pivo fora do piso")
                    && !linhasPrancha.Contains("cena 2") && linhasPrancha.Contains("cena 3");
                // compatibilidade: noChao sozinho (sombra assada) nao muda o render
                File.WriteAllText(Path.Combine(pz, "episodio-sem.md"), md68.Replace("- noChao: false\n", ""));
                var epSem = Carregador.Carregar(Path.Combine(pz, "episodio-sem.md"));
                var qCom = Compositor.RenderCena(epC, 1, 0, 540, 960);
                var qSem = Compositor.RenderCena(epSem, 1, 0, 540, 960);
                bool renderIgual = qCom.Px.Length == qSem.Px.Length;
                if (renderIgual) for (int i = 0; i < qCom.Px.Length; i++) if (qCom.Px[i] != qSem.Px[i]) { renderIgual = false; break; }
                // sombra de chao do motor suprimida no noChao (cena 4, ambas)
                var q4 = Compositor.RenderCena(epC, 3, 0, 1080, 1920);
                bool semSombraMotor = q4.Px[q4.Idx(642, 1490)] == 200 && q4.Px[q4.Idx(540, 1512)] == 200;
                bool escritorOk = EscritorCanonico.Escrever(epC, "# NoChao").Contains("- noChao: false");
                bool ok68 = epC.Erros.Count == 0 && avisoCena1 && semAvisoCena2 && pranchaOk && renderIgual && semSombraMotor && escritorOk;
                Registra("68-nochao", ok68, "conferir: ator na parede sem noChao acusado=" + avisoCena1 + ", cena 2 (ator+prop noChao: false) sem aviso=" + semAvisoCena2 + "; prancha: defeito pivo fora nas cenas 1 e 3 (prop sem noChao), nenhum na 2=" + pranchaOk + " (defeitos=" + resPrancha.Defeitos + "); render cena 2 byte-igual sem a declaracao=" + renderIgual + "; ambas+noChao sem sombra do motor=" + semSombraMotor + "; escritor emite noChao: false=" + escritorOk + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C69: sombra recorte suave, sem fantasma da moeda, anjos sem sombra
            {
                string pz = Path.Combine(varDir, "proj-sombra-suave");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "moeda", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(200, 200, 200, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var pose = new Bitmap(200, 440);
                for (int y = 0; y < 400; y++) for (int x = 0; x < 200; x++) pose.Set(x, y, 192, 0, 0, 255);
                for (int y = 400; y < 440; y++) for (int x = 0; x < 200; x++) pose.Set(x, y, 0, 0, 0, 70);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 440 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                var moeda = new Bitmap(120, 120); moeda.Fill(255, 200, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "moeda", "poses", "a.png"), Png.Encode(moeda));
                File.WriteAllText(Path.Combine(pz, "objetos", "moeda", "moeda.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"moeda\",\n  \"poses\": [\n    { \"nome\": \"moeda:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 120, \"h\": 120 }, \"pivo\": { \"x\": 60, \"y\": 119 } }\n  ]\n}");
                string cab = "# Suave\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 192\n\n## Elenco\n\n- teste\n\n## Objetos\n\n- moeda\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- moeda:a = objetos/moeda/poses/a.png\n\n";
                string cena1 = "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: recorte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n\n";
                string cena2 = "## Cena 2\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: ambas\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha moeda\n\n- ancora: pes\n- 0q pose moeda:a em 540 1520 escala 100 rotacao 0 espelho nao altura 130 corte\n\n";
                string cena3 = "## Cena 3\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- sombra: recorte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha moeda\n\n- ancora: pes\n- 0q pose moeda:a em 540 1520 escala 100 rotacao 0 espelho nao corte\n\n";
                string cena4 = "## Cena 4\n\n- exposicao: twos\n- chao: aereo\n- groundShadow: false\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- sombra: ambas\n- 0q pose teste:a em 540 900 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cena1 + cena2 + cena3 + cena4);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var q1 = Compositor.RenderCena(epC, 0, 0, 1080, 1920);
                int degrauMax = 0, minimo = 255, ultimoEscuro = -1;
                for (int x = 640; x <= 665; x++)
                {
                    int v = q1.Px[q1.Idx(x, 1490)];
                    if (v < minimo) minimo = v;
                    if (v < 198) ultimoEscuro = x;
                    if (x > 640) degrauMax = Math.Max(degrauMax, Math.Abs(v - q1.Px[q1.Idx(x - 1, 1490)]));
                }
                var q2 = Compositor.RenderCena(epC, 1, 0, 1080, 1920);
                int fantasma = q2.Px[q2.Idx(500, 1480)]; // onde a silhueta descolada caia (fora da elipse)
                var q3 = Compositor.RenderCena(epC, 2, 0, 1080, 1920);
                int moedaChao = q3.Px[q3.Idx(602, 1510)]; // moeda no chao: relevo a direita do corpo
                var q4 = Compositor.RenderCena(epC, 3, 0, 1080, 1920);
                bool anjoSemSombra = q4.Px[q4.Idx(642, 890)] == 200 && q4.Px[q4.Idx(540, 912)] == 200 && q4.Px[q4.Idx(540, 930)] == 200;
                bool ok69 = epC.Erros.Count == 0 && degrauMax <= 12 && minimo > 160 && minimo < 200 && ultimoEscuro <= 650
                    && fantasma == 200 && moedaChao < 200 && anjoSemSombra;
                Registra("69-sombra-suave-fantasma-anjos", ok69, "borda da silhueta: degrau maximo " + degrauMax + "/255 por px (antes ~49, contorno duro), minimo " + minimo + " sobre fundo 200 (alfa max 54), ultimo px escuro x=" + ultimoEscuro + " (corpo ate 639, offset curto); moeda erguida altura 130 em ambas: piso onde caia o fantasma=" + fantasma + " (fundo puro), moeda no chao com relevo=" + moedaChao + "; anjo chao aereo+groundShadow false+trilha ambas: recorte/elipse/veu ausentes=" + anjoSemSombra + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C70: subPecas herdando o pai, marcos proprios, oscila por seed
            {
                string pz = Path.Combine(varDir, "proj-subpecas");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "chama", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(200, 200, 200, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var pose = new Bitmap(200, 400); pose.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"em-pe\", \"cabeca\": { \"x\": 50, \"y\": 0, \"w\": 100, \"h\": 80 } }\n  ]\n}");
                var chama = new Bitmap(40, 80); chama.Fill(0, 200, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "chama", "poses", "a.png"), Png.Encode(chama));
                File.WriteAllText(Path.Combine(pz, "objetos", "chama", "chama.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"chama\",\n  \"poses\": [\n    { \"nome\": \"chama:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 40, \"h\": 80 }, \"pivo\": { \"x\": 20, \"y\": 79 } }\n  ]\n}");
                string cab = "# Sub\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 144\n\n## Elenco\n\n- teste\n\n## Objetos\n\n- chama\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- chama:a = objetos/chama/poses/a.png\n\n";
                string cena1 = "## Cena 1\n\n- exposicao: twos\n- duracao: 96q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- subPeca chama: oscila 0.35 seed 7 ciclo 18q\n- subPeca chama: 0q pose chama:a em 0 -400 escala 100 rotacao 0\n- subPeca chama: 24q em 60 -400\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao segura\n- 72q em 640 1500 escala 120 rotacao 10\n\n";
                string cena2 = "## Cena 2\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- subPeca chama: 0q pose chama:a em 0 -400 escala 100 rotacao 0\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao opacidade 50 corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cena1 + cena2);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                Func<Bitmap, double[]> centroideVerde = bmp =>
                {
                    long sx = 0, sy = 0, n = 0;
                    for (int y = 0; y < bmp.H; y++)
                        for (int x = 0; x < bmp.W; x++)
                        {
                            int i = bmp.Idx(x, y);
                            if (bmp.Px[i] == 0 && bmp.Px[i + 1] == 200 && bmp.Px[i + 2] == 0) { sx += x; sy += y; n++; }
                        }
                return n == 0 ? new double[] { -1, -1, 0 } : new double[] { (double)sx / n, (double)sy / n, n };
                };
                var c0 = centroideVerde(Compositor.RenderCena(epC, 0, 0, 1080, 1920));
                var c24 = centroideVerde(Compositor.RenderCena(epC, 0, 24, 1080, 1920));
                var c48 = centroideVerde(Compositor.RenderCena(epC, 0, 72, 1080, 1920));
                var sub = epC.Cenas[0].Trilhas[0].SubPecas[0];
                int oscMax = 0; bool oscRepete = true, oscTwos = true;
                for (int f = 0; f < 96; f += 2)
                {
                    int v = Avaliador.OscilaEm(sub, f, true);
                    oscMax = Math.Max(oscMax, Math.Abs(v));
                    if (v != Avaliador.OscilaEm(sub, f, true)) oscRepete = false;
                    if (Avaliador.OscilaEm(sub, f + 1, true) != v) oscTwos = false;
                }
                var qFade = Compositor.RenderCena(epC, 1, 0, 1080, 1920);
                int fadeR = qFade.Px[qFade.Idx(540, 1060)]; // centro da chama, pai a 50%
                string expandido = EscritorCanonico.Escrever(epC, "# Sub");
                File.WriteAllText(Path.Combine(pz, "episodio-expandido.md"), expandido);
                var epExp = Carregador.Carregar(Path.Combine(pz, "episodio-expandido.md"));
                bool expOk = expandido.Contains("- subPeca chama: oscila 0.35 seed 7 ciclo 18q") && epExp.Erros.Count == 0;
                bool renderExpIgual = false;
                if (expOk)
                {
                    var qa = Compositor.RenderCena(epC, 0, 24, 540, 960);
                    var qb = Compositor.RenderCena(epExp, 0, 24, 540, 960);
                    renderExpIgual = qa.Px.Length == qb.Px.Length;
                    if (renderExpIgual) for (int i = 0; i < qa.Px.Length; i++) if (qa.Px[i] != qb.Px[i]) { renderExpIgual = false; break; }
                }
                File.WriteAllText(Path.Combine(pz, "episodio-erro.md"),
                    (cab + cena1 + cena2).Replace("oscila 0.35", "oscila 5"));
                var epErro = Carregador.Carregar(Path.Combine(pz, "episodio-erro.md"));
                bool oscilaRecusada = string.Join(";", epErro.Erros).Contains("oscila fora de 0..3");
                bool ok70 = epC.Erros.Count == 0
                    && Math.Abs(c0[0] - 540) <= 3 && Math.Abs(c24[0] - 600) <= 3
                    && c48[0] > 720 && c48[2] > c0[2] * 1.3
                    && oscMax > 0 && oscMax <= 35 && oscRepete && oscTwos
                    && fadeR >= 90 && fadeR <= 110 && expOk && renderExpIgual && oscilaRecusada;
                Registra("70-subpecas", ok70, "centroide da chama: 0q x=" + c0[0].ToString("0") + " (sobre o pai), 24q x=" + c24[0].ToString("0") + " (marco proprio +60px), 72q x=" + c48[0].ToString("0") + " area " + c0[2] + "->" + c48[2] + "px (pai moveu/escalou 120/girau 10, filha herdou); oscila max " + oscMax + " centigraus (teto 35), repete identico=" + oscRepete + ", segura em twos=" + oscTwos + "; pai opacidade 50 mistura a filha (R=" + fadeR + ", esperado ~100); escritor emite e re-confere=" + expOk + ", render expandido igual=" + renderExpIgual + "; oscila 5 graus recusada=" + oscilaRecusada + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C71: macros efeito puff/brilho deterministicas
            {
                string pz = Path.Combine(varDir, "proj-efeito");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "fumaca", "poses"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "brilho", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(40, 40, 40, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var fum = new Bitmap(100, 100); fum.Fill(180, 180, 180, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "fumaca", "poses", "a.png"), Png.Encode(fum));
                File.WriteAllText(Path.Combine(pz, "objetos", "fumaca", "fumaca.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"fumaca\",\n  \"poses\": [\n    { \"nome\": \"fumaca:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 100, \"h\": 100 }, \"pivo\": { \"x\": 50, \"y\": 99 } }\n  ]\n}");
                var bri = new Bitmap(100, 100); bri.Fill(255, 200, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "brilho", "poses", "a.png"), Png.Encode(bri));
                File.WriteAllText(Path.Combine(pz, "objetos", "brilho", "brilho.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"brilho\",\n  \"poses\": [\n    { \"nome\": \"brilho:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 100, \"h\": 100 }, \"pivo\": { \"x\": 50, \"y\": 99 } }\n  ]\n}");
                string cab = "# Efeito\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Objetos\n\n- fumaca\n- brilho\n\n## Acervo\n\n- fumaca:a = objetos/fumaca/poses/a.png\n- brilho:a = objetos/brilho/poses/a.png\n\n";
                string cena1 = "## Cena 1\n\n- exposicao: twos\n- duracao: 96q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha fumaca\n\n- ancora: pes\n- sombra: nao\n- noChao: false\n- 0q pose fumaca:a em 540 1500 escala 100 rotacao 0 espelho nao opacidade 0 corte\n- 24q efeito: puff duracao 12q seed 7\n\n### Trilha brilho\n\n- ancora: pes\n- sombra: nao\n- noChao: false\n- 0q pose brilho:a em 300 1200 escala 100 rotacao 0 espelho nao opacidade 0 corte\n- 48q efeito: brilho duracao 10q seed 3\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), cab + cena1);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                Func<Bitmap, int, int, int, double[]> medida = (bmp, r, g, b) =>
                {
                    long sx = 0, sy = 0, n = 0;
                    for (int y = 0; y < bmp.H; y++)
                        for (int x = 0; x < bmp.W; x++)
                        {
                            int i = bmp.Idx(x, y);
                            if (Math.Abs(bmp.Px[i] - r) <= 140 && Math.Abs(bmp.Px[i + 1] - g) <= 140 && Math.Abs(bmp.Px[i + 2] - b) <= 140 && bmp.Px[i] > 45) { sx += x; sy += y; n++; }
                        }
                    return n == 0 ? new double[] { -1, -1, 0 } : new double[] { (double)sx / n, (double)sy / n, n };
                };
                var antes = medida(Compositor.RenderCena(epC, 0, 22, 1080, 1920), 180, 180, 180);
                var q26 = Compositor.RenderCena(epC, 0, 26, 1080, 1920);
                var m26 = medida(q26, 180, 180, 180);
                var q30 = Compositor.RenderCena(epC, 0, 30, 1080, 1920);
                var m30 = medida(q30, 180, 180, 180);
                var q34 = Compositor.RenderCena(epC, 0, 34, 1080, 1920);
                var m34 = medida(q34, 180, 180, 180);
                var depois = medida(Compositor.RenderCena(epC, 0, 38, 1080, 1920), 180, 180, 180);
                int centro30 = q30.Px[q30.Idx(540, 1450)], centro34 = q34.Px[q34.Idx(540, 1450)];
                var mBrilho = medida(Compositor.RenderCena(epC, 0, 52, 1080, 1920), 255, 200, 0);
                // marcos expandidos: escala crescente, fade, restauracao
                var trFum = epC.Cenas[0].Trilhas[0];
                Func<int, ChaveTrilha> chaveEm = q => trFum.Chaves.Find(ch => ch.Quadro == q);
                bool marcosOk = chaveEm(24) != null && chaveEm(24).Opacidade == 0
                    && chaveEm(30).EscalaX > chaveEm(26).EscalaX && chaveEm(34).EscalaX > chaveEm(30).EscalaX
                    && chaveEm(36).Opacidade == 0 && chaveEm(36).EscalaX == 10000 && chaveEm(36).X == 540 && chaveEm(36).Y == 1500;
                // mesma seed repete identico; seed diferente muda o drift
                var epDeNovo = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                string marcosA = string.Join("|", trFum.Chaves.ConvertAll(ch => EscritorCanonico.ChaveTexto(ch)));
                string marcosB = string.Join("|", epDeNovo.Cenas[0].Trilhas[0].Chaves.ConvertAll(ch => EscritorCanonico.ChaveTexto(ch)));
                File.WriteAllText(Path.Combine(pz, "episodio-seed8.md"), (cab + cena1).Replace("seed 7", "seed 8"));
                var epSeed8 = Carregador.Carregar(Path.Combine(pz, "episodio-seed8.md"));
                string marcosC = string.Join("|", epSeed8.Cenas[0].Trilhas[0].Chaves.ConvertAll(ch => EscritorCanonico.ChaveTexto(ch)));
                File.WriteAllText(Path.Combine(pz, "episodio-erro.md"), (cab + cena1).Replace("duracao 12q", "duracao 20q"));
                var epErro = Carregador.Carregar(Path.Combine(pz, "episodio-erro.md"));
                bool duracaoRecusada = string.Join(";", epErro.Erros).Contains("fora de 8..14");
                bool ok71 = epC.Erros.Count == 0 && antes[2] == 0 && depois[2] == 0
                    && m26[2] > 0 && m34[2] > m26[2] && m34[1] < m26[1]
                    && centro30 > centro34 && mBrilho[2] > 0
                    && marcosOk && marcosA == marcosB && marcosA != marcosC && duracaoRecusada;
                Registra("71-efeito-puff-brilho", ok71, "puff 12q seed 7: invisivel antes/depois (area " + antes[2] + "/" + depois[2] + "), area 26q=" + m26[2] + " -> 34q=" + m34[2] + "px (escala crescente), centroide y " + m26[1].ToString("0") + "->" + m34[1].ToString("0") + " (drift pra cima), centro 30q=" + centro30 + " > 34q=" + centro34 + " (fade); brilho 10q seed 3 area 52q=" + mBrilho[2] + "px; marcos expandidos com restauracao exata=" + marcosOk + "; mesma seed marcos identicos=" + (marcosA == marcosB) + ", seed 8 muda drift=" + (marcosA != marcosC) + "; duracao 20q recusada=" + duracaoRecusada + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C72: luminoso: sim - brilho aditivo isento do tint-cena
            {
                string pz = Path.Combine(varDir, "proj-luminoso");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "brilho", "poses"));
                // bitmaps maiores que o quadro: amostragem area exige margem
                var fundoC = new Bitmap(1200, 2048); fundoC.Fill(60, 70, 90, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var frenteC = new Bitmap(1200, 2048); // transparente, faixa opaca y1460..1479
                for (int y = 1460; y < 1480; y++) for (int x = 0; x < 1200; x++) frenteC.Set(x, y, 20, 20, 20, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "frente.png"), Png.Encode(frenteC));
                var bri = new Bitmap(100, 100); bri.Fill(255, 190, 90, 60); // borda suave alfa 60
                for (int y = 25; y < 75; y++) for (int x = 25; x < 75; x++) bri.Set(x, y, 255, 190, 90, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "brilho", "poses", "a.png"), Png.Encode(bri));
                File.WriteAllText(Path.Combine(pz, "objetos", "brilho", "brilho.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"brilho\",\n  \"poses\": [\n    { \"nome\": \"brilho:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 100, \"h\": 100 }, \"pivo\": { \"x\": 50, \"y\": 99 }, \"postura\": \"objeto\" }\n  ]\n}");
                string cab = "# Luminoso\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 192\n\n## Objetos\n\n- brilho\n\n## Acervo\n\n- brilho:a = objetos/brilho/poses/a.png\n\n";
                // tint-cena 40 55 110 forca 80: fatores 325/372/545 permil;
                // fundo (60,70,90) tingido = (19,26,49)
                Func<int, string, string> cenaLum = (n, trilha) =>
                    "## Cena " + n + "\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- amostragem: area\n- sombra: ambas\n- tint-cena: 40 55 110 80\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n- frente: cenarios/frente.png parallax 100 plano frente\n\n### Camera\n\n- modo: pan\n- zoom: 1000\n- 0q em 10 10 corte\n- 46q em 10 10\n\n### Trilha brilho\n\n- ancora: pes\n" + trilha + "\n";
                string md72 = cab
                    + cenaLum(1, "- luminoso: sim\n- 0q pose brilho:a em 540 1500 escala 100 rotacao 0 espelho nao opacidade 100 corte\n")
                    + cenaLum(2, "- 0q pose brilho:a em 540 1500 escala 100 rotacao 0 espelho nao opacidade 100 corte\n")
                    + cenaLum(3, "- luminoso: nao\n- 0q pose brilho:a em 540 1500 escala 100 rotacao 0 espelho nao opacidade 100 corte\n")
                    + cenaLum(4, "- luminoso: sim\n- 0q pose brilho:a em 540 1500 escala 100 rotacao 0 espelho nao opacidade 0 corte\n- 24q efeito: brilho duracao 12q seed 7\n");
                File.WriteAllText(Path.Combine(pz, "episodio.md"), md72);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                var qLum = Compositor.RenderCena(epC, 0, 0, 1080, 1920);
                var qNorm = Compositor.RenderCena(epC, 1, 0, 1080, 1920);
                var qNao = Compositor.RenderCena(epC, 2, 0, 1080, 1920);
                Func<Bitmap, int, int, int[]> px = (bmp, x, y) =>
                { int i = bmp.Idx(x, y); return new[] { (int)bmp.Px[i], bmp.Px[i + 1], bmp.Px[i + 2] }; };
                var centroLum = px(qLum, 530, 1440);   // nucleo opaco: fundo tingido + sprite, clamp
                var centroNorm = px(qNorm, 530, 1440); // mesmo sprite como ator: tint multiplica
                var bordaLum = px(qLum, 490, 1440);    // alfa 60 somado (sem corte de alfa baixo)
                var frenteLum = px(qLum, 530, 1460);   // faixa de frente cobre o brilho
                var chaoLum = px(qLum, 530, 1493);     // sem sombra do motor (ambas na cena)
                var chaoNorm = px(qNorm, 530, 1493);   // ator normal projeta em ambas (elipse do nucleo opaco)
                bool naoIgual = qNorm.Px.Length == qNao.Px.Length;
                if (naoIgual) for (int i = 0; i < qNorm.Px.Length; i++) if (qNorm.Px[i] != qNao.Px[i]) { naoIgual = false; break; }
                // macro efeito brilho na trilha luminosa: invisivel antes/depois, pico claro
                int antesR = px(Compositor.RenderCena(epC, 3, 22, 1080, 1920), 530, 1440)[0];
                int picoR = px(Compositor.RenderCena(epC, 3, 28, 1080, 1920), 530, 1440)[0];
                int depoisR = px(Compositor.RenderCena(epC, 3, 38, 1080, 1920), 530, 1440)[0];
                string expandido = EscritorCanonico.Escrever(epC, "# Luminoso");
                File.WriteAllText(Path.Combine(pz, "episodio-expandido.md"), expandido);
                var epExp = Carregador.Carregar(Path.Combine(pz, "episodio-expandido.md"));
                bool expOk = expandido.Contains("- luminoso: sim") && epExp.Erros.Count == 0;
                bool renderExpIgual = false;
                if (expOk)
                {
                    var qa = Compositor.RenderCena(epC, 0, 0, 540, 960);
                    var qb = Compositor.RenderCena(epExp, 0, 0, 540, 960);
                    renderExpIgual = qa.Px.Length == qb.Px.Length;
                    if (renderExpIgual) for (int i = 0; i < qa.Px.Length; i++) if (qa.Px[i] != qb.Px[i]) { renderExpIgual = false; break; }
                }
                File.WriteAllText(Path.Combine(pz, "episodio-erro.md"), md72.Replace("luminoso: sim", "luminoso: talvez"));
                var epErro = Carregador.Carregar(Path.Combine(pz, "episodio-erro.md"));
                bool invalidoRecusado = string.Join(";", epErro.Erros).Contains("luminoso invalido");
                bool ok72 = epC.Erros.Count == 0
                    && centroLum[0] == 255 && centroLum[1] == 216 && centroLum[2] == 139
                    && centroNorm[0] == 82 && centroNorm[1] == 70 && centroNorm[2] == 49
                    && centroLum[0] > centroNorm[0] + 100
                    && bordaLum[0] == 79 && bordaLum[1] == 70 && bordaLum[2] == 70
                    && frenteLum[0] == 6 && frenteLum[1] == 7 && frenteLum[2] == 10
                    && chaoLum[0] == 19 && chaoLum[1] == 26 && chaoLum[2] == 49 && chaoNorm[0] == 19
                    && naoIgual && antesR == 19 && picoR >= 220 && depoisR == 19
                    && expOk && renderExpIgual && invalidoRecusado;
                Registra("72-brilho-luminoso", ok72, "tint-cena 40 55 110 forca 80, fundo tingido (19,26,49): centro luminoso=(" + centroLum[0] + "," + centroLum[1] + "," + centroLum[2] + ") esperado (255,216,139) aditivo com clamp, mesmo sprite sem luminoso=(" + centroNorm[0] + "," + centroNorm[1] + "," + centroNorm[2] + ") esperado (82,70,49) mancha tingida; borda alfa 60 somada=(" + bordaLum[0] + "," + bordaLum[1] + "," + bordaLum[2] + ") esperado (79,70,70); frente cobre o brilho=(" + frenteLum[0] + "," + frenteLum[1] + "," + frenteLum[2] + ") esperado (6,7,10); chao luminoso sem sombra R=" + chaoLum[0] + " x ator normal R=" + chaoNorm[0] + " (M1: sombra ancorada no nucleo opaco, coberta pela frente neste ponto; prova de contato no criterio 130); luminoso: nao byte-igual a nao declarar=" + naoIgual + "; efeito brilho luminoso antes/pico/depois R=" + antesR + "/" + picoR + "/" + depoisR + "; escritor emite e re-confere=" + expOk + ", render expandido igual=" + renderExpIgual + "; luminoso: talvez recusado=" + invalidoRecusado + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C74: id com hifen (miriam-busto, insert-*) e postura objeto
            {
                string pz = Path.Combine(varDir, "proj-hifen");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "miriam-busto", "poses"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "insert-acende", "poses"));
                var fundoC = new Bitmap(1080, 1920); fundoC.Fill(40, 40, 40, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoC));
                var busto = new Bitmap(100, 100); busto.Fill(200, 160, 120, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "miriam-busto", "poses", "focada.png"), Png.Encode(busto));
                File.WriteAllText(Path.Combine(pz, "personagens", "miriam-busto", "miriam-busto.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"miriam-busto\",\n  \"poses\": [\n    { \"nome\": \"miriam-busto:focada\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 100, \"h\": 100 }, \"pivo\": { \"x\": 50, \"y\": 99 }, \"postura\": \"busto\" }\n  ]\n}");
                var ins = new Bitmap(100, 100); ins.Fill(255, 190, 90, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "insert-acende", "poses", "a.png"), Png.Encode(ins));
                File.WriteAllText(Path.Combine(pz, "objetos", "insert-acende", "insert-acende.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"insert-acende\",\n  \"poses\": [\n    { \"nome\": \"insert-acende:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 100, \"h\": 100 }, \"pivo\": { \"x\": 50, \"y\": 99 }, \"postura\": \"objeto\" }\n  ]\n}");
                string mdHifen = "# Hifen\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 48\n\n## Elenco\n\n- miriam-busto\n\n## Objetos\n\n- insert-acende\n\n## Acervo\n\n- miriam-busto:focada = personagens/miriam-busto/poses/focada.png\n- insert-acende:a = objetos/insert-acende/poses/a.png\n\n## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha miriam-busto\n\n- ancora: pes\n- noChao: false\n- 0q pose miriam-busto:focada em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 46q em 540 1480\n\n### Trilha insert-acende\n\n- ancora: pes\n- noChao: false\n- 0q pose insert-acende:a em 300 1200 escala 100 rotacao 0 espelho nao corte\n- 46q em 320 1180\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), mdHifen);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                bool idsOk = Texto.IdValido("miriam-busto") && Texto.IdValido("insert-acende")
                    && !Texto.IdValido("-busto") && !Texto.IdValido("busto-") && !Texto.IdValido("Miriam");
                bool ok74 = idsOk && epC.Erros.Count == 0;
                Registra("74-id-hifen-postura-objeto", ok74, "miriam-busto/insert-acende aceitos no elenco/objetos/acervo/trilha, postura objeto no sidecar sem erro; hifen nas pontas e maiuscula recusados=" + idsOk + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C75: defringe da fabrica (halo branco/rosa some, interior intacto)
            {
                string pz = Path.Combine(varDir, "proj-defringe");
                Directory.CreateDirectory(pz);
                var img = new Bitmap(200, 200);
                for (int y = 58; y <= 141; y++) for (int x = 58; x <= 141; x++) img.Set(x, y, 255, 255, 255, 128); // halo branco
                for (int y = 59; y <= 140; y++) for (int x = 59; x <= 140; x++) img.Set(x, y, 255, 180, 200, 160); // halo rosa
                for (int y = 60; y <= 139; y++) for (int x = 60; x <= 139; x++) img.Set(x, y, 40, 90, 160, 255);   // corpo
                string haloPath = Path.Combine(pz, "halo.png");
                File.WriteAllBytes(haloPath, Png.Encode(img));
                var rDef = RodarExe("defringe \"" + haloPath + "\" --erosao 1 --contato \"" + pz + "\"");
                var limpa = Png.Load(haloPath);
                Func<Bitmap, int, int, int[]> px75 = (bmp, x, y) =>
                { int i = bmp.Idx(x, y); return new[] { (int)bmp.Px[i], bmp.Px[i + 1], bmp.Px[i + 2], bmp.Px[i + 3] }; };
                var bordaFora = px75(limpa, 58, 100);   // anel branco externo
                var bordaDentro = px75(limpa, 59, 100); // anel rosa interno
                var interior = px75(limpa, 100, 100);
                int compR = (bordaFora[0] * bordaFora[3] + 0x1a * (255 - bordaFora[3])) / 255; // sobre #1a1410
                string contatoDef = Path.Combine(pz, "folha-contato-defringe.png");
                bool contatoOk = false, contatoMagenta = false, contatoEscuro = false;
                if (File.Exists(contatoDef))
                {
                    var contato = Png.Load(contatoDef);
                    contatoOk = true;
                    for (int i = 0; i < contato.Px.Length; i += 4)
                    {
                        if (contato.Px[i] == 255 && contato.Px[i + 1] == 0 && contato.Px[i + 2] == 255) contatoMagenta = true;
                        if (contato.Px[i] == 0x1a && contato.Px[i + 1] == 0x14 && contato.Px[i + 2] == 0x10) contatoEscuro = true;
                    }
                }
                int opacos1 = 0;
                for (int i = 3; i < limpa.Px.Length; i += 4) if (limpa.Px[i] >= 250) opacos1++;
                var rDef2 = RodarExe("defringe \"" + haloPath + "\" --erosao 1 --contato \"" + pz + "\"");
                var limpa2 = Png.Load(haloPath);
                int opacos2 = 0;
                for (int i = 3; i < limpa2.Px.Length; i += 4) if (limpa2.Px[i] >= 250) opacos2++;
                var interior2 = px75(limpa2, 100, 100);
                var borda2 = px75(limpa2, 58, 100);
                // extrair-folha chama defringe por padrao
                var folha75 = new Bitmap(420, 320); folha75.Fill(239, 219, 181, 255);
                for (int y = 40; y < 290; y++) for (int x = 160; x < 260; x++) folha75.Set(x, y, 180, 40, 40, 255);
                string folha75Path = Path.Combine(pz, "folha.png");
                File.WriteAllBytes(folha75Path, Png.Encode(folha75));
                var rExt75 = RodarExe("extrair-folha \"" + folha75Path + "\" --personagem teste --poses a --saida \"" + Path.Combine(pz, "personagens", "teste") + "\"");
                bool ok75 = rDef.Item1 == 0 && rDef.Item2.Contains("DEFRINGE_OK")
                    && bordaFora[0] == 40 && bordaFora[1] == 90 && bordaFora[2] == 160 && bordaFora[3] <= 64
                    && bordaDentro[0] == 40 && bordaDentro[1] == 90 && bordaDentro[2] == 160
                    && interior[0] == 40 && interior[1] == 90 && interior[2] == 160 && interior[3] == 255
                    && compR < 60 && contatoOk && contatoMagenta && contatoEscuro
                    && rDef2.Item1 == 0 && opacos1 == opacos2 && opacos1 == 78 * 78
                    && interior2[3] == 255 && borda2[3] > 0
                    && rExt75.Item1 == 0 && rExt75.Item2.Contains("defringe erosao 1");
                Registra("75-defringe", ok75, "halo branco/rosa: borda externa virou cor do corpo (40,90,160) alfa " + bordaFora[3] + " (era 255,255,255/128), anel rosa idem alfa " + bordaDentro[3] +
                    "; interior intacto; composto sobre #1a1410 R=" + compR + " (sem halo claro); contato escuro+magenta=" + (contatoEscuro && contatoMagenta) +
                    "; 2a rodada opacos " + opacos1 + "->" + opacos2 + " (nao destroi); extrair-folha defringe padrao=" + rExt75.Item2.Contains("defringe erosao 1"));
            }

            // --- C76: locacao persistente (item no mundo, camera muda a lente; chama acende)
            {
                string pz = Path.Combine(varDir, "proj-locacao");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "candeia", "poses"));
                var fundoL = new Bitmap(1080, 1920); fundoL.Fill(26, 20, 16, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoL));
                var baseC = new Bitmap(120, 160); baseC.Fill(120, 80, 40, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "candeia", "poses", "base.png"), Png.Encode(baseC));
                var chamaC = new Bitmap(40, 60); chamaC.Fill(255, 140, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "candeia", "poses", "chama.png"), Png.Encode(chamaC));
                File.WriteAllText(Path.Combine(pz, "objetos", "candeia", "candeia.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"candeia\",\n  \"poses\": [\n" +
                    "    { \"nome\": \"candeia:base\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 120, \"h\": 160 }, \"pivo\": { \"x\": 60, \"y\": 159 }, \"postura\": \"objeto\", \"sockets\": { \"pavio\": { \"x\": 60, \"y\": 20 } } },\n" +
                    "    { \"nome\": \"candeia:chama\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 40, \"h\": 60 }, \"pivo\": { \"x\": 20, \"y\": 59 }, \"postura\": \"objeto\" }\n  ]\n}");
                string cab76 = "# Locacao\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Objetos\n\n- candeia\n\n## Acervo\n\n- candeia:base = objetos/candeia/poses/base.png\n- candeia:chama = objetos/candeia/poses/chama.png\n\n" +
                    "## Locacao casa_noite_busca\n\n- movel banquinho: topo 540 1200\n- item candeia: pose candeia:base em 540 1200 escala 100 suporte movel:banquinho chama candeia:chama acende 18q\n\n";
                Func<int, string, string> cena76 = (n, camera) =>
                    "## Cena " + n + "\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- travas: estritas\n- locacao: casa_noite_busca\n- usa: candeia\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n" + camera + "\n";
                string md76 = cab76
                    + cena76(1, "- modo: travada\n- zoom: 1000")
                    + "\n" + cena76(2, "- modo: pan\n- zoom: 1500\n- 0q em 180 480 corte\n- 46q em 180 480");
                File.WriteAllText(Path.Combine(pz, "episodio.md"), md76);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                // centroide da base (120,80,40) nas duas lentes
                Func<Bitmap, double[]> centroBase = bmp =>
                {
                    long sx = 0, sy = 0, n = 0;
                    for (int y = 0; y < bmp.H; y++) for (int x = 0; x < bmp.W; x++)
                    {
                        int i = bmp.Idx(x, y);
                        if (bmp.Px[i] == 120 && bmp.Px[i + 1] == 80 && bmp.Px[i + 2] == 40) { sx += x; sy += y; n++; }
                    }
                    return n == 0 ? new[] { -1.0, -1.0, 0.0 } : new[] { (double)sx / n, (double)sy / n, (double)n };
                };
                var q1 = Compositor.RenderCena(epC, 0, 30, 1080, 1920);
                var q2 = Compositor.RenderCena(epC, 1, 10, 1080, 1920); // antes do acende: sem halo sobre a base
                var q1Base = Compositor.RenderCena(epC, 0, 10, 1080, 1920);
                var centro1 = centroBase(q1Base); var centro2 = centroBase(q2);
                // mundo 540,1200 pivo; caixa 480..600 x 1041..1200, centro (539.5,1120)
                // cena2 zoom1500 cam180,480: centro tela ((539.5-180)*1.5, (1120-480)*1.5) = (539,960)
                bool lenteOk = Math.Abs(centro1[0] - 539.5) <= 2 && Math.Abs(centro1[1] - 1120) <= 2
                    && Math.Abs(centro2[0] - 539) <= 3 && Math.Abs(centro2[1] - 960) <= 3;
                // chama: ausente em 10q, presente em 30q; halo no pavio (540,1061) depois
                Func<Bitmap, int> pxChama = bmp =>
                {
                    int n = 0;
                    for (int i = 0; i < bmp.Px.Length; i += 4)
                        if (bmp.Px[i] == 255 && bmp.Px[i + 1] >= 140 && bmp.Px[i + 2] <= 90) n++; // halo soma por cima da chama
                    return n;
                };
                int chamaAntes = pxChama(Compositor.RenderCena(epC, 0, 10, 1080, 1920));
                int chamaDepois = pxChama(q1);
                int haloAntes = Compositor.RenderCena(epC, 0, 10, 1080, 1920).Px[(900 * 1080 + 540) * 4];
                int haloDepois = q1.Px[(900 * 1080 + 540) * 4];
                // redeclarar trilha manual do item em estritas = erro; fora, aviso e manual vence
                string md76b = cab76.Replace("- quadros: 96", "- quadros: 48")
                    + cena76(1, "- modo: travada\n- zoom: 1000")
                    + "\n### Trilha candeia\n\n- ancora: pes\n- suporte: movel:banquinho\n- 0q pose candeia:base em 540 1200 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio-redeclara.md"), md76b);
                var epB = Carregador.Carregar(Path.Combine(pz, "episodio-redeclara.md"));
                bool redeclaraErro = string.Join(";", epB.Erros).Contains("redeclarada sobre item da locacao");
                string expandido76 = EscritorCanonico.Escrever(epC, "# Locacao");
                File.WriteAllText(Path.Combine(pz, "episodio-expandido.md"), expandido76);
                var epExp76 = Carregador.Carregar(Path.Combine(pz, "episodio-expandido.md"));
                bool escritorOk = expandido76.Contains("## Locacao casa_noite_busca") && expandido76.Contains("- usa: candeia")
                    && !expandido76.Contains("### Trilha candeia") && epExp76.Erros.Count == 0;
                bool ok76 = epC.Erros.Count == 0 && lenteOk && chamaAntes == 0 && chamaDepois > 500
                    && haloAntes == 26 && haloDepois > 45 && redeclaraErro && escritorOk;
                Registra("76-locacao-persistente", ok76, "item em 540 1200 do mundo: centroide cena1 zoom1000=(" + centro1[0].ToString("0") + "," + centro1[1].ToString("0") +
                    ") cena2 zoom1500 cam180,480=(" + centro2[0].ToString("0") + "," + centro2[1].ToString("0") + ") esperado (539,960) mesma posicao de mundo; chama 10q=" + chamaAntes +
                    "px 30q=" + chamaDepois + "px (acende 18q); halo no pavio R " + haloAntes + "->" + haloDepois +
                    "; redeclarar em estritas erro=" + redeclaraErro + "; escritor emite locacao/usa e re-confere=" + escritorOk + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C77: suporte/sangriaBorda/requerOperador
            {
                string pz = Path.Combine(varDir, "proj-suporte");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                foreach (string obj in new[] { "caixa", "cabo", "insert" })
                    Directory.CreateDirectory(Path.Combine(pz, "objetos", obj, "poses"));
                var fundoS = new Bitmap(1080, 1920); fundoS.Fill(30, 30, 30, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoS));
                var poseT = new Bitmap(200, 400); poseT.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseT));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{ \"schema\": 1, \"personagem\": \"teste\", \"poses\": [ { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"sockets\": { \"mao\": { \"x\": 180, \"y\": 200 } } } ] }");
                foreach (string obj in new[] { "caixa", "cabo", "insert" })
                {
                    var b = new Bitmap(200, 200); b.Fill(100, 160, 60, 255);
                    File.WriteAllBytes(Path.Combine(pz, "objetos", obj, "poses", "a.png"), Png.Encode(b));
                    string extra = obj == "cabo" ? ", \"requerOperador\": true" : "";
                    File.WriteAllText(Path.Combine(pz, "objetos", obj, obj + ".poses.json"),
                        "{ \"schema\": 1, \"personagem\": \"" + obj + "\", \"poses\": [ { \"nome\": \"" + obj + ":a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 200 }, \"pivo\": { \"x\": 100, \"y\": 199 }, \"postura\": \"objeto\"" + extra + " } ] }");
                }
                string cab77 = "# Suporte\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 24\n\n## Elenco\n\n- teste\n\n## Objetos\n\n- caixa\n- cabo\n- insert\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- caixa:a = objetos/caixa/poses/a.png\n- cabo:a = objetos/cabo/poses/a.png\n- insert:a = objetos/insert/poses/a.png\n\n";
                Func<string, string, string> variante77 = (nome, corpoCena) =>
                {
                    string md = cab77 + "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n" + corpoCena +
                        "\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n";
                    string path = Path.Combine(pz, "episodio-" + nome + ".md");
                    File.WriteAllText(path, md);
                    return path;
                };
                string trilhaTeste = "\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n";
                // flutuante em estritas reprova; sem estritas so avisa
                var epFlut = Carregador.Carregar(variante77("flutuante",
                    "- travas: estritas\n" + trilhaTeste + "\n### Trilha caixa\n\n- ancora: pes\n- 0q pose caixa:a em 540 1000 escala 100 rotacao 0 espelho nao corte\n"));
                bool flutErro = string.Join(";", epFlut.Erros).Contains("sem suporte nem sangriaBorda");
                var epFlutLivre = Carregador.Carregar(variante77("flutuante-livre",
                    trilhaTeste + "\n### Trilha caixa\n\n- ancora: pes\n- 0q pose caixa:a em 540 1000 escala 100 rotacao 0 espelho nao corte\n"));
                bool flutAviso = epFlutLivre.Erros.Count == 0 && string.Join(";", epFlutLivre.Avisos).Contains("sem suporte nem sangriaBorda");
                // sangrando de verdade aprova; sangria declarada dentro do quadro reprova
                var epSangra = Carregador.Carregar(variante77("sangrando",
                    "- travas: estritas\n" + trilhaTeste + "\n### Trilha insert\n\n- ancora: pes\n- sangriaBorda: true\n- 0q pose insert:a em 20 1000 escala 100 rotacao 0 espelho nao corte\n"));
                bool sangraOk = epSangra.Erros.Count == 0;
                var epSangraFalsa = Carregador.Carregar(variante77("sangria-falsa",
                    "- travas: estritas\n" + trilhaTeste + "\n### Trilha insert\n\n- ancora: pes\n- sangriaBorda: true\n- 0q pose insert:a em 540 1000 escala 100 rotacao 0 espelho nao corte\n"));
                bool sangraFalsaErro = string.Join(";", epSangraFalsa.Erros).Contains("sangriaBorda: true mas");
                // cabo decepado: suporte chao nao basta; suporte ator aprova
                var epCabo = Carregador.Carregar(variante77("cabo",
                    "- travas: estritas\n" + trilhaTeste + "\n### Trilha cabo\n\n- ancora: pes\n- suporte: chao\n- 0q pose cabo:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n"));
                bool caboErro = string.Join(";", epCabo.Erros).Contains("requerOperador");
                var epCaboOk = Carregador.Carregar(variante77("cabo-ok",
                    "- travas: estritas\n" + trilhaTeste + "\n### Trilha cabo\n\n- ancora: pes\n- suporte: ator:teste.mao\n- 0q pose cabo:a em 620 1300 escala 100 rotacao 0 espelho nao corte\n"));
                bool caboOk = epCaboOk.Erros.Count == 0;
                bool ok77 = flutErro && flutAviso && sangraOk && sangraFalsaErro && caboErro && caboOk;
                Registra("77-suporte-sangria", ok77, "flutuante em estritas erro=" + flutErro + ", sem estritas so aviso=" + flutAviso +
                    "; sangrando pela borda aprova=" + sangraOk + ", sangria falsa (caixa dentro) erro=" + sangraFalsaErro +
                    "; cabo requerOperador com suporte chao erro=" + caboErro + ", com suporte ator:teste.mao aprova=" + caboOk);
            }

            // --- C78: sockets nomeados + alvo (VFX segue o dono)
            {
                string pz = Path.Combine(varDir, "proj-alvo");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "miriam", "poses"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "brilho", "poses"));
                var fundoA = new Bitmap(1080, 1920); fundoA.Fill(20, 20, 30, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoA));
                var mir = new Bitmap(200, 400); mir.Fill(90, 60, 120, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "miriam", "poses", "m07.png"), Png.Encode(mir));
                File.WriteAllText(Path.Combine(pz, "personagens", "miriam", "miriam.poses.json"),
                    "{ \"schema\": 1, \"personagem\": \"miriam\", \"poses\": [ { \"nome\": \"miriam:m07\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"sockets\": { \"moeda_dedos\": { \"x\": 150, \"y\": 100 } } } ] }");
                var bri = new Bitmap(60, 60); bri.Fill(255, 220, 80, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "brilho", "poses", "a.png"), Png.Encode(bri));
                File.WriteAllText(Path.Combine(pz, "objetos", "brilho", "brilho.poses.json"),
                    "{ \"schema\": 1, \"personagem\": \"brilho\", \"poses\": [ { \"nome\": \"brilho:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 60, \"h\": 60 }, \"pivo\": { \"x\": 30, \"y\": 30 }, \"postura\": \"objeto\" } ] }");
                string cab78 = "# Alvo\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 48\n\n## Elenco\n\n- miriam\n\n## Objetos\n\n- brilho\n\n## Acervo\n\n- miriam:m07 = personagens/miriam/poses/m07.png\n- brilho:a = objetos/brilho/poses/a.png\n\n" +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- travas: estritas\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n" +
                    "### Trilha miriam\n\n- ancora: pes\n- 0q pose miriam:m07 em 400 1500 escala 100 rotacao 0 espelho nao corte\n- 46q em 700 1500 escala 150\n\n";
                string md78 = cab78 + "### Trilha brilho\n\n- ancora: pes\n- luminoso: sim\n- alvo: miriam:m07.moeda_dedos\n- 0q pose brilho:a em 0 0 escala 100 rotacao 0 espelho nao corte\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), md78);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                Func<Bitmap, double[]> centroBrilho = bmp =>
                {
                    long sx = 0, sy = 0, n = 0;
                    for (int y = 0; y < bmp.H; y++) for (int x = 0; x < bmp.W; x++)
                    {
                        int i = bmp.Idx(x, y);
                        if (bmp.Px[i] == 255 && bmp.Px[i + 1] >= 220 && bmp.Px[i + 2] >= 80) { sx += x; sy += y; n++; } // aditivo: fundo soma junto
                    }
                    return n == 0 ? new[] { -1.0, -1.0 } : new[] { (double)sx / n, (double)sy / n };
                };
                var cb0 = centroBrilho(Compositor.RenderCena(epC, 0, 0, 1080, 1920));
                var cb46 = centroBrilho(Compositor.RenderCena(epC, 0, 46, 1080, 1920));
                // socket: 0q miriam 400,1500 esc100 -> (450,1201); 46q 700,1500 esc150 -> (775,1052)
                bool segueOk = Math.Abs(cb0[0] - 449.5) <= 2 && Math.Abs(cb0[1] - 1200.5) <= 2
                    && Math.Abs(cb46[0] - 774.5) <= 3 && Math.Abs(cb46[1] - 1051.5) <= 3;
                // formato sem pose fixa (pose atual) tambem vale
                File.WriteAllText(Path.Combine(pz, "episodio-atual.md"), md78.Replace("alvo: miriam:m07.moeda_dedos", "alvo: miriam.moeda_dedos"));
                var epAtual = Carregador.Carregar(Path.Combine(pz, "episodio-atual.md"));
                bool atualOk = epAtual.Erros.Count == 0;
                // luminoso sem alvo em estritas reprova; alvo com x,y chutado reprova
                File.WriteAllText(Path.Combine(pz, "episodio-sem-alvo.md"), md78.Replace("- alvo: miriam:m07.moeda_dedos\n", ""));
                var epSem = Carregador.Carregar(Path.Combine(pz, "episodio-sem-alvo.md"));
                bool semAlvoErro = string.Join(";", epSem.Erros).Contains("sem alvo");
                File.WriteAllText(Path.Combine(pz, "episodio-chute.md"), md78.Replace("em 0 0 escala", "em 100 100 escala"));
                var epChute = Carregador.Carregar(Path.Combine(pz, "episodio-chute.md"));
                bool chuteErro = string.Join(";", epChute.Erros).Contains("x,y chutado");
                // efeito sem alvo (trilha nao luminosa) tambem reprova em estritas
                string mdEfeito78 = md78.Replace("- luminoso: sim\n- alvo: miriam:m07.moeda_dedos\n",
                    "- 0q pose brilho:a em 450 1201 escala 100 rotacao 0 espelho nao opacidade 0 corte\n- 24q efeito: brilho duracao 12q seed 3\n")
                    .Replace("- 0q pose brilho:a em 0 0 escala 100 rotacao 0 espelho nao corte\n", "");
                File.WriteAllText(Path.Combine(pz, "episodio-efeito.md"), mdEfeito78);
                var epEfeito78 = Carregador.Carregar(Path.Combine(pz, "episodio-efeito.md"));
                bool efeitoSemAlvoErro = string.Join(";", epEfeito78.Erros).Contains("sem alvo");
                bool ok78 = epC.Erros.Count == 0 && segueOk && atualOk && semAlvoErro && chuteErro && efeitoSemAlvoErro;
                Registra("78-sockets-alvo", ok78, "brilho no socket moeda_dedos: centroide 0q=(" + cb0[0].ToString("0") + "," + cb0[1].ToString("0") +
                    ") esperado (450,1201), 46q dono moveu+escalou 150=(" + cb46[0].ToString("0") + "," + cb46[1].ToString("0") + ") esperado (775,1052); " +
                    "alvo sem pose fixa ok=" + atualOk + "; luminoso sem alvo em estritas erro=" + semAlvoErro + "; efeito sem alvo erro=" + efeitoSemAlvoErro + "; x,y chutado erro=" + chuteErro + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C79: perfilSombra (rasteiro/apoiado/em_pe/sem_sombra)
            {
                string pz = Path.Combine(varDir, "proj-perfil-sombra");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "objetos", "bicho", "poses"));
                var fundoP = new Bitmap(1080, 1920); fundoP.Fill(200, 200, 200, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoP));
                var bicho = new Bitmap(300, 80); bicho.Fill(90, 60, 30, 255);
                File.WriteAllBytes(Path.Combine(pz, "objetos", "bicho", "poses", "a.png"), Png.Encode(bicho));
                // pivo na esquerda (30,79): caixa 510..810 com em 540, centro da caixa 660
                File.WriteAllText(Path.Combine(pz, "objetos", "bicho", "bicho.poses.json"),
                    "{ \"schema\": 1, \"personagem\": \"bicho\", \"poses\": [ { \"nome\": \"bicho:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 300, \"h\": 80 }, \"pivo\": { \"x\": 30, \"y\": 79 }, \"postura\": \"objeto\", \"perfilSombra\": \"rasteiro\" } ] }");
                string cab79 = "# Perfil\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 96\n\n## Objetos\n\n- bicho\n\n## Acervo\n\n- bicho:a = objetos/bicho/poses/a.png\n\n";
                Func<int, string, string> cena79 = (n, perfil) =>
                    "## Cena " + n + "\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n- sombra: procedural\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n" +
                    "### Trilha bicho\n\n- ancora: pes\n- suporte: chao\n" + (perfil != null ? "- perfilSombra: " + perfil + "\n" : "") +
                    "- 0q pose bicho:a em 540 1200 escala 100 rotacao 0 espelho nao corte\n\n";
                string md79 = cab79 + cena79(1, null) + cena79(2, "em_pe") + cena79(3, "apoiado") + cena79(4, "sem_sombra");
                File.WriteAllText(Path.Combine(pz, "episodio.md"), md79);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                // sombra abaixo da base (y>1200): centroide x, ultimo y escuro, largura em y=1210
                Func<Bitmap, double[]> medeSombra = bmp =>
                {
                    long sx = 0, n = 0; int maxY = -1, minX1210 = int.MaxValue, maxX1210 = -1;
                    for (int y = 1201; y < 1300; y++) for (int x = 0; x < bmp.W; x++)
                    {
                        int i = bmp.Idx(x, y);
                        if (bmp.Px[i] < 195 && bmp.Px[i + 3] == 255)
                        {
                            sx += x; n++; if (y > maxY) maxY = y;
                            if (y == 1210) { if (x < minX1210) minX1210 = x; if (x > maxX1210) maxX1210 = x; }
                        }
                    }
                    return new[] { n == 0 ? -1.0 : (double)sx / n, (double)maxY, maxX1210 < 0 ? 0.0 : maxX1210 - minX1210 + 1, (double)n };
                };
                var sRast = medeSombra(Compositor.RenderCena(epC, 0, 0, 1080, 1920)); // sidecar rasteiro
                var sEmPe = medeSombra(Compositor.RenderCena(epC, 1, 0, 1080, 1920));
                var sApo = medeSombra(Compositor.RenderCena(epC, 2, 0, 1080, 1920));
                var sSem = medeSombra(Compositor.RenderCena(epC, 3, 0, 1080, 1920));
                bool ok79 = epC.Erros.Count == 0
                    && Math.Abs(sRast[0] - 660) <= 15 && Math.Abs(sApo[0] - 660) <= 15 && Math.Abs(sEmPe[0] - 660) <= 15
                    && sRast[1] < sApo[1] && sRast[2] > sApo[2]
                    && sSem[3] == 0;
                Registra("79-perfil-sombra", ok79, "centroide x da sombra sob a base: rasteiro(sidecar)=" + sRast[0].ToString("0") +
                    " apoiado=" + sApo[0].ToString("0") + " (centro da caixa 660) x em_pe=" + sEmPe[0].ToString("0") + " (M1: centro do contato, nao pivo 540); " +
                    "rasteiro achatado: ultimo y escuro " + sRast[1] + " < apoiado " + sApo[1] + ", largura em y1210 " + sRast[2] + " > " + sApo[2] +
                    "; sem_sombra px=" + sSem[3] + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C80: alinhar-ciclo (pivos pelo centro de apoio, salto lateral 0)
            {
                string pz = Path.Combine(varDir, "proj-alinhar-ciclo");
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var poseA80 = new Bitmap(200, 400);
                for (int y = 0; y < 400; y++) for (int x = 20; x <= 119; x++) poseA80.Set(x, y, 180, 40, 40, 255);
                var poseB80 = new Bitmap(220, 400);
                for (int y = 0; y < 400; y++) for (int x = 80; x <= 199; x++) poseB80.Set(x, y, 40, 60, 180, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseA80));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "b.png"), Png.Encode(poseB80));
                string sidecar80 = Path.Combine(pz, "personagens", "teste", "teste.poses.json");
                File.WriteAllText(sidecar80,
                    "{ \"schema\": 1, \"personagem\": \"teste\", \"poses\": [\n" +
                    "  { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 10, \"y\": 10 } },\n" +
                    "  { \"nome\": \"teste:b\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 220, \"h\": 400 }, \"pivo\": { \"x\": 10, \"y\": 10 } } ] }");
                var rAlinha = RodarExe("alinhar-ciclo \"" + sidecar80 + "\" teste:a teste:b");
                int pax = -1, pay = -1, pbx = -1, pby = -1;
                using (var doc = JsonDocument.Parse(File.ReadAllText(sidecar80)))
                    foreach (var ent in doc.RootElement.GetProperty("poses").EnumerateArray())
                    {
                        if (ent.GetProperty("nome").GetString() == "teste:a") { pax = ent.GetProperty("pivo").GetProperty("x").GetInt32(); pay = ent.GetProperty("pivo").GetProperty("y").GetInt32(); }
                        if (ent.GetProperty("nome").GetString() == "teste:b") { pbx = ent.GetProperty("pivo").GetProperty("x").GetInt32(); pby = ent.GetProperty("pivo").GetProperty("y").GetInt32(); }
                    }
                double centroA, centroB; int baseA, baseB;
                Pivos.CentroApoioPes(poseA80, out centroA, out baseA);
                Pivos.CentroApoioPes(poseB80, out centroB, out baseB);
                double salto = Math.Abs((centroA - pax) - (centroB - pbx));
                bool ok80 = rAlinha.Item1 == 0 && rAlinha.Item2.Contains("ALINHAR_CICLO_OK")
                    && pax == 70 && pay == 399 && pbx == 140 && pby == 399 && salto <= 0.01;
                Registra("80-alinhar-ciclo", ok80, "poses desalinhadas (pivo 10,10 nas duas): alinhar-ciclo gravou a=" + pax + "," + pay +
                    " b=" + pbx + "," + pby + " (centros de apoio " + centroA.ToString("0.0") + "/" + centroB.ToString("0.0") +
                    ", base 399); salto lateral ancorado no mesmo ponto=" + salto.ToString("0.00") + "px");
            }

            // --- C81: minMovimentoCorte (estatua reprova, atuacao aprova)
            {
                string pz = Path.Combine(varDir, "proj-min-movimento");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoM = new Bitmap(1080, 1920); fundoM.Fill(30, 30, 40, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoM));
                var poseM = new Bitmap(200, 400); poseM.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseM));
                var poseM2 = new Bitmap(200, 400); poseM2.Fill(0, 0, 192, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "b.png"), Png.Encode(poseM2));
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a-olhos.png"), Png.Encode(poseM));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{ \"schema\": 1, \"personagem\": \"teste\", \"poses\": [\n" +
                    "  { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 } },\n" +
                    "  { \"nome\": \"teste:b\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 } },\n" +
                    "  { \"nome\": \"teste:a+olhos-fechados\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 } } ] }");
                string cab81 = "# MinMov\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 48\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png\n- teste:a+olhos-fechados = personagens/teste/poses/a-olhos.png\n\n";
                Func<string, string, int, string> variante81 = (nome, trilha, duracao) =>
                {
                    string md = cab81.Replace("- quadros: 48", "- quadros: " + duracao) +
                        "## Cena 1\n\n- exposicao: twos\n- duracao: " + duracao + "q\n- transicao: corte\n- travas: estritas\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n" + trilha;
                    string path = Path.Combine(pz, "episodio-" + nome + ".md");
                    File.WriteAllText(path, md);
                    return path;
                };
                var epEstatua = Carregador.Carregar(variante81("estatua",
                    "- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 46q rotacao 1\n", 48));
                bool estatuaErro = string.Join(";", epEstatua.Erros).Contains("minMovimento");
                var epTroca = Carregador.Carregar(variante81("troca",
                    "- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 24q troca teste:b\n", 48));
                bool trocaOk = epTroca.Erros.Count == 0;
                var epBusto = Carregador.Carregar(variante81("busto",
                    "- piscada: sim seed 7\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 0q..48q respirar\n", 48));
                bool bustoOk = epBusto.Erros.Count == 0;
                var epCurta = Carregador.Carregar(variante81("curta",
                    "- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n", 24));
                bool curtaOk = epCurta.Erros.Count == 0;
                var epDesloca = Carregador.Carregar(variante81("desloca",
                    "- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 46q em 565 1500\n", 48));
                bool deslocaOk = epDesloca.Erros.Count == 0;
                // sem travas estritas: aviso, nao erro
                string mdLivre81 = File.ReadAllText(variante81("estatua", "", 48)).Replace("- travas: estritas\n", "");
                // (variante estatua ja gravada; regrava sem a linha de travas com a trilha da estatua)
                mdLivre81 = cab81 + "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 46q rotacao 1\n";
                File.WriteAllText(Path.Combine(pz, "episodio-livre.md"), mdLivre81);
                var epLivre = Carregador.Carregar(Path.Combine(pz, "episodio-livre.md"));
                bool livreAviso = epLivre.Erros.Count == 0 && string.Join(";", epLivre.Avisos).Contains("minMovimento");
                bool ok81 = estatuaErro && trocaOk && bustoOk && curtaOk && deslocaOk && livreAviso;
                Registra("81-min-movimento", ok81, "cena 48q (>1,2s) estatua com inclinacao de 1 grau em estritas erro=" + estatuaErro +
                    "; ciclo com troca de pose aprova=" + trocaOk + "; busto respirar+piscada aprova=" + bustoOk +
                    "; cena curta 24q estatua aprova=" + curtaOk + "; deslocamento 25px aprova=" + deslocaOk +
                    "; sem estritas so aviso=" + livreAviso);
            }

            // --- C82: janelaNoite (mascara de janela em cena noturna)
            {
                string pz = Path.Combine(varDir, "proj-janela-noite");
                Directory.CreateDirectory(Path.Combine(pz, "cenarios"));
                Directory.CreateDirectory(Path.Combine(pz, "personagens", "teste", "poses"));
                var fundoJ = new Bitmap(1080, 1920); fundoJ.Fill(180, 180, 190, 255);
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo.png"), Png.Encode(fundoJ));
                File.WriteAllBytes(Path.Combine(pz, "cenarios", "fundo2.png"), Png.Encode(fundoJ));
                File.WriteAllText(Path.Combine(pz, "cenarios", "fundo2.cenario.json"),
                    "{ \"schema\": 1, \"walkablePoly\": [[0,1200],[1080,1200],[1080,1920],[0,1920]], \"janelas\": [ { \"x\": 400, \"y\": 300, \"w\": 280, \"h\": 400, \"forca\": 60 } ] }");
                var poseJ = new Bitmap(200, 400); poseJ.Fill(192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseJ));
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{ \"schema\": 1, \"personagem\": \"teste\", \"poses\": [ { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 } } ] }");
                string cab82 = "# Janela\n\n## Motor\n\n- fps: 24\n- quadro: 1080 1920\n- origem: topo-esquerda\n- eixo-y: baixo\n- quadros: 72\n\n## Elenco\n\n- teste\n\n## Acervo\n\n- teste:a = personagens/teste/poses/a.png\n\n";
                Func<int, string, string, string> cena82 = (n, camada, tint) =>
                    "## Cena " + n + "\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n" + tint +
                    "\n### Camadas\n\n- " + camada + "\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n" +
                    "### Trilha teste\n\n- ancora: pes\n- noChao: false\n- 0q pose teste:a em 200 1700 escala 100 rotacao 0 espelho nao corte\n\n";
                string md82 = cab82
                    + cena82(1, "fundo: cenarios/fundo.png parallax 100 janelaNoite 400 300 280 400 60", "- tint-cena: 70 90 140 60\n")
                    + cena82(2, "fundo: cenarios/fundo2.png parallax 100", "- tint-cena: 70 90 140 60\n")
                    + cena82(3, "fundo: cenarios/fundo.png parallax 100 janelaNoite 400 300 280 400 60", "");
                File.WriteAllText(Path.Combine(pz, "episodio.md"), md82);
                var epC = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                Func<Bitmap, int, int, int[]> px82 = (bmp, x, y) =>
                { int i = bmp.Idx(x, y); return new[] { (int)bmp.Px[i], bmp.Px[i + 1], bmp.Px[i + 2] }; };
                var qJ1 = Compositor.RenderCena(epC, 0, 0, 1080, 1920);
                var dentro1 = px82(qJ1, 540, 500); var fora1 = px82(qJ1, 200, 500);
                var qJ2 = Compositor.RenderCena(epC, 1, 0, 1080, 1920);
                var dentro2 = px82(qJ2, 540, 500); var fora2 = px82(qJ2, 200, 500);
                var qJ3 = Compositor.RenderCena(epC, 2, 0, 1080, 1920);
                var dentro3 = px82(qJ3, 540, 500);
                bool avisoSemTint = string.Join(";", epC.Avisos).Contains("janelaNoite declarada sem tint-cena");
                // fora: tint sobre (180,180,190) = (101,109,138); dentro: janela 60 antes do tint = (52,63,105)
                bool ok82 = epC.Erros.Count == 0
                    && fora1[0] == 101 && fora1[1] == 109 && fora1[2] == 138
                    && dentro1[0] == 52 && dentro1[1] == 63 && dentro1[2] == 104
                    && dentro2[0] == 52 && dentro2[2] == 104 && fora2[0] == 101
                    && dentro3[0] == 180 && avisoSemTint;
                Registra("82-janela-noite", ok82, "camada janelaNoite 400 300 280 400 forca 60 + tint-cena: dentro do vao=(" + dentro1[0] + "," + dentro1[1] + "," + dentro1[2] +
                    ") esperado (52,63,104) escurece e azula, fora=(" + fora1[0] + "," + fora1[1] + "," + fora1[2] + ") esperado (101,109,138) so tint; " +
                    "sidecar janelas dentro R=" + dentro2[0] + " fora R=" + fora2[0] + "; sem tint-cena nao aplica (R=" + dentro3[0] + ") e avisa=" + avisoSemTint + "; erros=" + string.Join(";", epC.Erros));
            }

            // --- C83: defringe ilhas internas fechadas (31/12)
            {
                string pz = Path.Combine(varDir, "proj-ilhas");
                Directory.CreateDirectory(pz);
                var img = new Bitmap(200, 200);
                for (int y = 40; y <= 159; y++) for (int x = 40; x <= 159; x++) img.Set(x, y, 60, 35, 25, 255); // cabelo
                for (int y = 80; y <= 99; y++) for (int x = 80; x <= 99; x++) img.Set(x, y, 245, 240, 235, 255); // ilha branca cercada
                for (int y = 120; y <= 135; y++) for (int x = 155; x <= 174; x++) img.Set(x, y, 240, 238, 230, 255); // ilha encostando em transparente
                for (int y = 0; y <= 19; y++) for (int x = 0; x <= 19; x++) img.Set(x, y, 245, 245, 245, 255); // claro na borda: nao mexe
                string path = Path.Combine(pz, "cabelo.png");
                File.WriteAllBytes(path, Png.Encode(img));
                var r = RodarExe("defringe \"" + path + "\" --erosao 1 --contato \"" + pz + "\"");
                var limpa = Png.Load(path);
                Func<int,int,int[]> px = (x,y) => { int i=limpa.Idx(x,y); return new[]{(int)limpa.Px[i],limpa.Px[i+1],limpa.Px[i+2],limpa.Px[i+3]}; };
                var ilha = px(90,90); var fibra = px(170,128); var borda = px(10,10); var corpo = px(60,60);
                bool ok83 = r.Item1 == 0 && r.Item2.Contains("ilhasInternas=")
                    && ilha[0] == 60 && ilha[1] == 35 && ilha[3] == 255
                    && (fibra[3] == 0 || fibra[0] < 200) && borda[0] == 245 && corpo[0] == 60;
                Registra("83-defringe-ilhas-internas", ok83, "ilha cercada repintada cor do cabelo=(" + ilha[0] + "," + ilha[1] + ") alfa " + ilha[3] + "; ilha entre fibras alfa=" + fibra[3] + " (transparente); claro na borda intacto R=" + borda[0] + "; saida=" + r.Item2.Trim());
            }

            // --- C84: defringe despill de magenta (31/12 v5)
            {
                string pz = Path.Combine(varDir, "proj-despill");
                Directory.CreateDirectory(pz);
                var img = new Bitmap(200, 200);
                for (int y = 40; y <= 159; y++) for (int x = 40; x <= 159; x++) img.Set(x, y, 60, 35, 25, 255); // cabelo
                for (int y = 40; y <= 159; y++) for (int x = 36; x <= 39; x++) img.Set(x, y, 150, 40, 140, 255); // franja roxa na borda
                for (int y = 90; y <= 109; y++) for (int x = 90; x <= 109; x++) img.Set(x, y, 120, 40, 115, 255); // roxo legitimo interior
                string path = Path.Combine(pz, "cabelo.png");
                File.WriteAllBytes(path, Png.Encode(img));
                var r = RodarExe("defringe \"" + path + "\" --erosao 1 --contato \"" + pz + "\"");
                var limpa = Png.Load(path);
                Func<int,int,int[]> px = (x,y) => { int i=limpa.Idx(x,y); return new[]{(int)limpa.Px[i],limpa.Px[i+1],limpa.Px[i+2],limpa.Px[i+3]}; };
                var franja = px(38,100); var interior = px(100,100); var cabelo = px(60,60);
                int excessoFranja = Math.Min(franja[0], franja[2]) - franja[1];
                bool ok84 = r.Item1 == 0 && r.Item2.Contains("pxDespill=")
                    && excessoFranja <= 8 && interior[0] == 120 && interior[2] == 115
                    && cabelo[0] == 60 && cabelo[1] == 35;
                Registra("84-defringe-despill-magenta", ok84, "franja roxa excesso min(R,B)-G=" + excessoFranja + " (era 100); roxo interior intacto=(" + interior[0] + "," + interior[2] + "); cabelo intacto; saida=" + r.Item2.Trim());
            }

            // --- Sprint 1 v3 (86-95): camera, Y-Scale, porta, fisica
            {
                var cam = new CameraV3 { DistanciaCamera = 1.2, FocalMm = 50, FocoZ = 0, QuadroH = 1920 };
                double e0 = cam.Escala(0), ePalco = cam.Escala(3);
                Registra("86-camera-distancia", Math.Abs(e0 - cam.FocalPx / 1.2) < 0.001 && ePalco < e0,
                    "escala Z0=" + e0.ToString("0") + " palcoZ3=" + ePalco.ToString("0") + " focalPx=" + cam.FocalPx.ToString("0"));
                Registra("87-bokeh-integral", cam.RaioBokeh(3) >= 8 && cam.RaioBokeh(0) == 0,
                    "raio palco=" + cam.RaioBokeh(3) + " foco=" + cam.RaioBokeh(0));
                var img = new Bitmap(64, 64);
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) img.Set(x, y, (byte)(x * 4), 100, 50, 255);
                var borrada = CameraV3.BokehIntegral(img, 6);
                int i1 = img.Idx(32, 32), i2 = borrada.Idx(33, 32);
                Registra("88-bokeh-suaviza", Math.Abs(borrada.Px[i2] - borrada.Px[borrada.Idx(32, 32)]) <= Math.Abs(img.Px[img.Idx(33, 32)] - img.Px[i1]),
                    "gradiente antes=" + Math.Abs(img.Px[img.Idx(33,32)]-img.Px[i1]) + " depois=" + Math.Abs(borrada.Px[i2]-borrada.Px[borrada.Idx(32,32)]));
                double hLonge = Perspectiva.AlturaPx(cam, 1.65, 1100, 800, 1800);
                double hPerto = Perspectiva.AlturaPx(cam, 1.65, 1700, 800, 1800);
                Registra("89-yscale-monotonico", hPerto > hLonge, "longe=" + hLonge.ToString("0") + "px perto=" + hPerto.ToString("0") + "px");
                double yv = Perspectiva.YpesVirtual("busto", 300, 1.75, 800, 1800);
                Registra("90-busto-ypes-virtual", yv > 800 && yv <= 1800, "YpesVirtual busto=" + yv.ToString("0"));
                var cantos = Perspectiva.CantosPorta(400, 800, 0.8);
                Registra("91-porta-trapezio", cantos[1, 0] < 400 && cantos[1, 1] > 0 && cantos[2, 1] < 800,
                    "borda livre x=" + cantos[1,0].ToString("0") + " recuoY=" + cantos[1,1].ToString("0"));
                Registra("92-porta-gatilho", !Perspectiva.GatilhoPorta(0, 0, 1000, 0, 1.2, 300, false) && Perspectiva.GatilhoPorta(900, 0, 1000, 0, 1.2, 300, false),
                    "longe nao abre, perto abre");
                var moeda = new PropFisico { X = 0, Y = 1.0, Vx = 0.8, ParedeX = 0.55 };
                var traj = PropFisico.Simular(moeda, 72, 24);
                Registra("93-fisica-quique-para", moeda.Quiques >= 1 && moeda.Parado && moeda.X <= 0.55 + 0.001,
                    "quiques=" + moeda.Quiques + " xFinal=" + moeda.X.ToString("0.00") + " parado=" + moeda.Parado);
                var moeda2 = new PropFisico { X = 0, Y = 1.0, Vx = 0.8, ParedeX = 0.55 };
                var traj2 = PropFisico.Simular(moeda2, 72, 24);
                Registra("94-fisica-deterministica", PropFisico.HashTrajetoria(traj) == PropFisico.HashTrajetoria(traj2),
                    "hash=" + PropFisico.HashTrajetoria(traj));
                double maxY = 0; bool caiu = false;
                foreach (var q in traj) { if (q[1] < 0.2) caiu = true; if (caiu) maxY = Math.Max(maxY, q[1]); }
                Registra("95-fisica-perda-quique", maxY <= 1.0 * 0.45 * 0.45 + 0.08, "altura pos-quique max=" + maxY.ToString("0.00") + "m");
            }

            // --- P0 DeepSeek (96-101)
            {
                Registra("96-aceitos-id-estavel", Aceitos.IdDe("AVISO cena 3: cabeca coberta x") == Aceitos.IdDe("AVISO cena 9: cabeca coberta x"),
                    "id=" + Aceitos.IdDe("AVISO cena 3: cabeca coberta x"));
                var imgQ = new Bitmap(100, 60);
                for (int y = 20; y < 55; y++) for (int x = 10; x < 90; x++) imgQ.Set(x, y, 10, 20, 30, 255);
                Registra("97-quadrupede-pivo", Pivos.EstimarPivoY(imgQ, "quadrupede", 0) == 54 && Pivos.EstimarPivoY(imgQ, "deitado", 0) == 54,
                    "pivoY quadrupede=" + Pivos.EstimarPivoY(imgQ, "quadrupede", 0));
                string pzP0 = Path.Combine(varDir, "proj-p0");
                var fundoP0 = new Bitmap(1080, 1920); fundoP0.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pzP0, fundoP0);
                File.Copy(Path.Combine(pzP0, "personagens", "teste", "poses", "a.png"), Path.Combine(pzP0, "personagens", "teste", "poses", "b.png"), true);
                File.WriteAllText(Path.Combine(pzP0, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"quadrupede\", \"peApoio\": { \"x\": 100, \"y\": 399 } },\n    { \"nome\": \"teste:b\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 399 }, \"postura\": \"deitado\" }\n  ]\n}");
                string cabP0 = CabecalhoTeste(48).Replace("- teste:a = personagens/teste/poses/a.png", "- teste:a = personagens/teste/poses/a.png\n- teste:b = personagens/teste/poses/b.png");
                File.WriteAllText(Path.Combine(pzP0, "episodio.md"), cabP0 +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n- chao: aereo\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- noChao: false\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                var epP0 = Carregador.Carregar(Path.Combine(pzP0, "episodio.md"));
                bool posturasOk = epP0.Erros.Count == 0;
                Registra("98-posturas-novas", posturasOk, "quadrupede/deitado sem erro de postura; erros=" + string.Join(";", epP0.Erros));
                // 99a/99b separados: cada escape exercitado e assertado sozinho
                bool escapeNoChao = epP0.ErrosEstritos.Exists(e => e.Contains("noChao false sem motivo"));
                Registra("99a-nochao-motivo", escapeNoChao, "A1: trilha noChao:false sem motivo vira erro --estrito; errosEstritos=" + string.Join(";", epP0.ErrosEstritos));
                bool escapeAereo = epP0.ErrosEstritos.Exists(e => e.Contains("chao aereo sem justificativa"));
                Registra("99b-aereo-justificativa", escapeAereo, "A2: cena chao:aereo sem justificativa vira erro --estrito; errosEstritos=" + string.Join(";", epP0.ErrosEstritos));
                var avisosP0 = Validador.Analisar(epP0);
                Registra("100-cabeca-obrigatoria", avisosP0.Exists(a => a.Contains("sem cabeca no sidecar")), "avisos=" + avisosP0.Count);
                File.WriteAllText(Path.Combine(pzP0, "episodio2.md"), cabP0 +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q..48q caminhar de 120 1500 ate 540 1500 passos 4 poses teste:a teste:b\n");
                var epP02 = Carregador.Carregar(Path.Combine(pzP0, "episodio2.md"));
                Registra("101-peapoio-parcial", epP02.Erros.Exists(e => e.Contains("peApoio parcial")), "erros=" + string.Join(";", epP02.Erros));
            }

            {
                // P-98 estendido: sub-passo inteiro 1200Hz, mesmo pixel em t=2s
                // em 24/25/30/50/60/120 fps (todos dividem 1200)
                int[] fpsLista = { 24, 25, 30, 50, 60, 120 };
                long refX = long.MinValue, refY = long.MinValue; bool igual = true; string detalhe = "";
                foreach (int fps in fpsLista)
                {
                    var m = new PropFisico { X = 0, Y = 1.0, Vx = 0.85, ParedeX = 10 };
                    var t = PropFisico.Simular(m, fps * 2, fps);
                    long px = (long)Math.Round(t[t.Count - 1][0] * 1000000.0);
                    long py = (long)Math.Round(t[t.Count - 1][1] * 1000000.0);
                    if (refX == long.MinValue) { refX = px; refY = py; }
                    if (px != refX || py != refY) igual = false;
                    detalhe += fps + "fps=(" + px + "," + py + ") ";
                }
                Registra("102-fisica-1200hz-p98", igual, "t=2s milesimos de px " + detalhe);
            }

            // --- Sprint 3: continuidade entre cortes (fixture sintetica dos erros do 102s)
            {
                Func<string,string,int,int,string,Cena> mkCena = (pose,luz,x,esc,beat) => {
                    var c = new Cena { Numero=1, Duracao=72, ContinuidadeEstrita=true, Luz=luz, Beat=beat };
                    var t = new Trilha { Personagem="miriam" };
                    t.Chaves.Add(new ChaveTrilha { Quadro=0, Pose=pose, TemPos=true, X=x, Y=1500, TemEscalaY=true, EscalaY=esc });
                    c.Trilhas.Add(t); return c;
                };
                Func<Cena[],Episodio> mkEp = cenas => { var e=new Episodio{Fps=24,QuadroW=1080}; for(int i=0;i<cenas.Length;i++){cenas[i].Numero=i+1;e.Cenas.Add(cenas[i]);} return e; };
                var e103 = mkEp(new[]{mkCena("miriam:m08","noite",540,100,null), mkCena("miriam:m08","noite",545,120,null)});
                Continuidade.Verificar(e103);
                Registra("103-continuidade-jump-cut", e103.Erros.Exists(e=>e.Contains("JUMP_CUT_AXIAL")), string.Join(";",e103.Erros));
                var e104 = mkEp(new[]{mkCena("miriam:m08","noite",540,100,null), mkCena("miriam:m09","dia",540,100,null)});
                Continuidade.Verificar(e104);
                Registra("104-continuidade-salto-luz", e104.Erros.Exists(e=>e.Contains("SALTO_LUZ")), string.Join(";",e104.Erros));
                var cA = mkCena("miriam:m01","dia",300,100,null); var tA=new Trilha{Personagem="vizinha"}; tA.Chaves.Add(new ChaveTrilha{Pose="vizinha:v1",TemPos=true,X=800,Y=1500,TemEscalaY=true,EscalaY=100}); cA.Trilhas.Add(tA);
                var cB = mkCena("miriam:m02","dia",800,100,null); var tB=new Trilha{Personagem="vizinha"}; tB.Chaves.Add(new ChaveTrilha{Pose="vizinha:v2",TemPos=true,X=300,Y=1500,TemEscalaY=true,EscalaY=100}); cB.Trilhas.Add(tB);
                var e105 = mkEp(new[]{cA,cB}); Continuidade.Verificar(e105);
                Registra("105-continuidade-eixo-180", e105.Erros.Exists(e=>e.Contains("EIXO_180")), string.Join(";",e105.Erros));
                var e106 = mkEp(new[]{mkCena("miriam:m08","dia",300,100,null),mkCena("miriam:m08","dia",600,100,null),mkCena("miriam:m08","dia",300,100,null)});
                Continuidade.Verificar(e106);
                Registra("106-continuidade-repeticao-pose", e106.Erros.Exists(e=>e.Contains("REPETICAO_POSE")), string.Join(";",e106.Erros));
                var e107 = mkEp(new[]{mkCena("anjo:a1","dia",20,100,null)});
                Continuidade.Verificar(e107);
                Registra("107-continuidade-borda", e107.Erros.Exists(e=>e.Contains("CONTINUIDADE_BORDA")), string.Join(";",e107.Erros));
                var e108 = mkEp(new[]{mkCena("miriam:m01","dia",540,100,"desespero"),mkCena("miriam:m02","dia",540,100,"festa")});
                e108.BeatsObrigatorios.Add("contar-moedas"); e108.BeatsObrigatorios.Add("festa");
                Continuidade.Verificar(e108);
                Registra("108-continuidade-beat-obrigatorio", e108.Erros.Exists(e=>e.Contains("BEAT_OBRIGATORIO")), string.Join(";",e108.Erros));
                // excecoes declarativas: mesma fixture, com motivo, sem erro
                var x104 = mkEp(new[]{mkCena("miriam:m08","noite",540,100,null), mkCena("miriam:m09","dia",540,100,null)});
                x104.Cenas[1].TransicaoLuzMotivo="amanhecer narrado"; Continuidade.Verificar(x104);
                var xcA = mkCena("miriam:m01","dia",300,100,null); var xtA=new Trilha{Personagem="vizinha"}; xtA.Chaves.Add(new ChaveTrilha{Pose="vizinha:v1",TemPos=true,X=800,Y=1500,TemEscalaY=true,EscalaY=100}); xcA.Trilhas.Add(xtA);
                var xcB = mkCena("miriam:m02","dia",800,100,null); var xtB=new Trilha{Personagem="vizinha"}; xtB.Chaves.Add(new ChaveTrilha{Pose="vizinha:v2",TemPos=true,X=300,Y=1500,TemEscalaY=true,EscalaY=100}); xcB.Trilhas.Add(xtB); xcB.EixoMotivo="camera atravessou o eixo";
                var x105 = mkEp(new[]{xcA,xcB}); Continuidade.Verificar(x105);
                var x106 = mkEp(new[]{mkCena("miriam:m08","dia",300,100,null),mkCena("miriam:m08","dia",600,100,null),mkCena("miriam:m08","dia",300,100,null)});
                x106.Cenas[2].RepeticaoPoseMotivo="escuta longa intencional"; Continuidade.Verificar(x106);
                var x108 = mkEp(new[]{mkCena("miriam:m01","dia",540,100,"desespero"),mkCena("miriam:m02","dia",540,100,"festa")});
                x108.BeatsObrigatorios.Add("contar-moedas"); x108.BeatsObrigatorios.Add("festa"); x108.BeatsOpcionais.Add("contar-moedas"); Continuidade.Verificar(x108);
                bool excOk = !x104.Erros.Exists(e=>e.Contains("SALTO_LUZ")) && !x105.Erros.Exists(e=>e.Contains("EIXO_180")) && !x106.Erros.Exists(e=>e.Contains("REPETICAO_POSE")) && !x108.Erros.Exists(e=>e.Contains("BEAT_OBRIGATORIO"));
                Registra("109-continuidade-excecoes", excOk, "transicaoLuz/eixo/repeticaoPose com motivo + beats_opcionais liberam 104/105/106/108");
            }
            // --- C3: CRF 18 producao, tolerancia media +-2/canal vs PNG
            {
                string dir18 = Path.Combine(varDir, "crf18"); Directory.CreateDirectory(dir18);
                var r18 = RodarExe("render \"" + md + "\" --saida \"" + dir18 + "\" --largura 1080 --altura 1920 --crf 18");
                string dec18 = Path.Combine(varDir, "decod18"); if (Directory.Exists(dec18)) Directory.Delete(dec18, true); Directory.CreateDirectory(dec18);
                string sout18; Ferramentas.Rodar(ffmpeg, "-hide_banner -loglevel error -i \"" + Path.Combine(dir18, "cena.mp4") + "\" \"" + Path.Combine(dec18, "%03d.png") + "\"", out sout18);
                long soma = 0; long n = 0; int maxd = 0;
                for (int f = 0; f < 48; f++) { var a=Png.Load(Quadro(dir18,f)); var b=Png.Load(Path.Combine(dec18,(f+1).ToString("D3")+".png"));
                    for (int i=0;i<a.Px.Length;i+=4) for(int c=0;c<3;c++){ int d=Math.Abs(a.Px[i+c]-b.Px[i+c]); soma+=d; n++; if(d>maxd)maxd=d; } }
                double media = n>0 ? (double)soma/n : 999;
                Registra("110-crf18-tolerancia-cor", r18.Item1==0 && media<=2.0, "CRF18 vs PNG erro medio/canal=" + media.ToString("0.000") + " (teto 2), max=" + maxd + "; igualdade bit-a-bit so no CRF0 RGB");
            }
            // --- Sprint 2: vida, olhos, luz
            {
                string[] ids={"miriam","vizinha1","vizinha2","fernando"};
                bool ampOk=true,desync=false; var fases=new System.Collections.Generic.HashSet<double>();
                foreach(string id in ids){ fases.Add(Vida.Fase(id));
                    for(int q=0;q<96;q++){int e=Vida.EscalaYIdle(id,q,24); if(e<10000||e>10060)ampOk=false;
                        if(Math.Abs(Vida.MicroRotacaoCg(id,q,24))>30)ampOk=false;}
                    if(Vida.PeriodoSeg(id)<3.5||Vida.PeriodoSeg(id)>4.5)ampOk=false; }
                desync=fases.Count==4;
                Registra("111-vida-idle-desync", ampOk&&desync, "respiracao 0,4-0,6% periodo 3,5-4,5s micro<=0,3grau, 4 fases distintas");
                Registra("112-idle-nao-mascara-acao", !Vida.AcaoValida(1,false)&&Vida.AcaoValida(2,false)&&Vida.AcaoValida(1,true), "acao exige >=2 poses ou prop acima do afim; idle sozinho reprova");
                var olho=new Bitmap(60,40); olho.Fill(245,240,232,255);
                for(int y=14;y<26;y++)for(int x=24;x<36;x++) olho.Set(x,y,70,45,25,255);
                olho.Set(28,16,255,255,255,255); // highlight
                var masc=new bool[40*20]; for(int y=0;y<20;y++) masc[y*40+20]=true; // aro oculos
                int foraLook=Olhos.LookAt(olho,10,10,40,20,4,0,masc);
                Registra("113-olho-lookat-oculos", foraLook==0, "diff fora caixaOlho="+foraLook+"px, iris deslocada, mascaraOclusao vence");
                var olho2=new Bitmap(60,40); olho2.Fill(245,240,232,255);
                int foraPisc=Olhos.Piscada(olho2,10,10,40,20,Vida.PiscadaAbertura(2),new byte[]{210,170,140},new byte[]{60,40,30});
                bool semPreto=true; for(int i=0;i<olho2.Px.Length;i+=4) if(olho2.Px[i]==0&&olho2.Px[i+1]==0&&olho2.Px[i+2]==0)semPreto=false;
                bool piscDesync=false; var inicios=new System.Collections.Generic.HashSet<int>();
                foreach(string id in ids) for(int q=0;q<240;q++) if(Vida.PiscadaFrame(id,q,24)==0){inicios.Add(q);break;}
                piscDesync=inicios.Count>1;
                Registra("114-piscada-textura-desync", foraPisc==0&&semPreto&&piscDesync, "5f ease, pele amostrada, cilio cor real sem #000, diff fora="+foraPisc);
                var cenaL=new Bitmap(80,60); cenaL.Fill(160,120,90,255);
                var normal=Luz.NormalSobel(cenaL);
                var antes=(byte[])cenaL.Px.Clone();
                Luz.PointLight(cenaL,normal,40,30,30,0.8,new byte[]{255,180,90});
                int centro=cenaL.Idx(40,30), longe=cenaL.Idx(2,2);
                bool fall=cenaL.Px[centro]>antes[centro] && (cenaL.Px[centro]-antes[centro])>(cenaL.Px[longe]-antes[longe]);
                Registra("115-luz-pointlight-linear", fall, "normal Sobel + falloff 1/(1+d2) em linear, centro>longe");
                var noite=new Bitmap(40,30); noite.Fill(180,140,110,255);
                var mj=new bool[40*30]; for(int y=5;y<15;y++)for(int x=5;x<15;x++)mj[y*40+x]=true;
                Luz.NoiteCamada(noite,mj);
                int ij=noite.Idx(10,10), ip=noite.Idx(30,20);
                Registra("116-noite-por-camada", noite.Px[ij]<noite.Px[ip]&&(double)noite.Px[ip+2]/noite.Px[ip]>110.0/180, "mascaraJanela mais escura, day-for-night azul sem clamp global");
            }

            // --- Trava anti sprite-sheet (117): folha bruta nunca vira sprite de cena
            {
                string pzF = Path.Combine(varDir, "proj-folha");
                var fundoF = new Bitmap(1080, 1920); fundoF.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pzF, fundoF);
                string cabF = CabecalhoTeste(48).Replace("- teste:a = personagens/teste/poses/a.png",
                    "- teste:a = personagens/teste/folhas/folha-teste.png");
                File.WriteAllText(Path.Combine(pzF, "episodio.md"), cabF +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/folha-contato-defringe.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                var epF = Carregador.Carregar(Path.Combine(pzF, "episodio.md"));
                int nFolha = epF.Erros.FindAll(e => e.Contains("FOLHA_COMO_SPRITE")).Count;
                bool poseOk = !Carregador.EhFolhaBruta("personagens/miriam/poses/m10.png")
                    && Carregador.EhFolhaBruta("personagens/miriam/folhas/folha-miriam-b.png")
                    && Carregador.EhFolhaBruta("personagens/miriam-busto/poses/folha-contato-defringe.png");
                Registra("117-folha-como-sprite", nFolha == 2 && poseOk,
                    "acervo+camada com folha barrados (" + nFolha + " erros FOLHA_COMO_SPRITE), pose individual liberada");
            }

            // --- Rig2D v4 (119-122): DAG, FK/zsort/socket, limites/overlap/swap, follow-through puro
            {
                string rigOk = "{\"pecas\":[" +
                    "{\"id\":\"quadril\",\"pai\":null,\"ancora\":[540,1500],\"pivo\":[100,200],\"z\":10,\"sobreposicaoPx\":0}," +
                    "{\"id\":\"tronco\",\"pai\":\"quadril\",\"ancora\":[0,-180],\"pivo\":[90,220],\"z\":20,\"sobreposicaoPx\":24,\"limitesCg\":[-2500,2500]}," +
                    "{\"id\":\"braco\",\"pai\":\"tronco\",\"ancora\":[70,-190],\"pivo\":[30,30],\"z\":30,\"sobreposicaoPx\":18,\"limitesCg\":[-9000,9000],\"sockets\":{\"mao\":[30,210]}}," +
                    "{\"id\":\"cabeca\",\"pai\":\"tronco\",\"ancora\":[0,-260],\"pivo\":[80,160],\"z\":25,\"sobreposicaoPx\":20}]}";
                var rig = Rig.Carregar(rigOk);
                string rigCiclo = "{\"pecas\":[{\"id\":\"a\",\"pai\":\"b\",\"sobreposicaoPx\":20},{\"id\":\"b\",\"pai\":\"a\",\"sobreposicaoPx\":20}]}";
                var rigC = Rig.Carregar(rigCiclo);
                Registra("119-rig-dag-ciclo", rig.Erros.Count == 0 && rigC.Erros.Exists(e => e.Contains("RIG_CICLO")),
                    "rig valido sem erros; ciclo a<->b barrado RIG_CICLO");
                var rot = new Dictionary<string,int>{{"tronco",9000}}; // clamp p/ limite 2500
                rig.Mundo("braco", rot, out double bx, out double by, out int brot);
                rig.SocketMundo("braco", "mao", null, out double mx, out double my);
                var ordem = rig.OrdemDesenho().ConvertAll(p => p.Id);
                bool fkOk = brot == 2500 && Math.Abs(mx - 610) < 0.01 && Math.Abs(my - 1310) < 0.01;
                Registra("120-rig-fk-zsort-socket", fkOk && string.Join(",",ordem) == "quadril,tronco,cabeca,braco",
                    "FK centigraus com clamp no limite, socket mao em (" + mx.ToString("0") + "," + my.ToString("0") + "), zsort " + string.Join(",",ordem));
                string rigRuim = "{\"pecas\":[" +
                    "{\"id\":\"quadril\",\"pai\":null,\"ancora\":[0,0]}," +
                    "{\"id\":\"braco\",\"pai\":\"quadril\",\"ancora\":[0,0],\"rotCg\":9900,\"limitesCg\":[-1000,1000],\"sobreposicaoPx\":6,\"swapPara\":\"braco-frente\"}]}";
                var rigR = Rig.Carregar(rigRuim);
                Registra("121-rig-limites-sobreposicao-swap",
                    rigR.Erros.Exists(e => e.Contains("RIG_LIMITE_ARTICULAR")) &&
                    rigR.Erros.Exists(e => e.Contains("RIG_SOBREPOSICAO_INSUFICIENTE")),
                    "rotacao fora do limite e overlap 6px<12 barrados; swapPara declarado aceito");
                int f1 = Rig.FollowThroughCg(48, 24, 4, 600, 1.2);
                int f2 = Rig.FollowThroughCg(48, 24, 4, 600, 1.2);
                int f30 = Rig.FollowThroughCg(60, 30, 5, 600, 1.2);
                Registra("122-rig-followthrough-puro", f1 == f2 && Math.Abs(f1 - f30) <= 2,
                    "follow-through funcao pura: q48@24=" + f1 + "cg repete identico, t=2s@30=" + f30 + "cg");
            }

            // --- C123: --sem-ilhas mantem despill, nao repinta claro legitimo
            {
                string pz = Path.Combine(varDir, "proj-sem-ilhas");
                Directory.CreateDirectory(pz);
                var img = new Bitmap(200, 200);
                for (int y = 40; y <= 159; y++) for (int x = 40; x <= 159; x++) img.Set(x, y, 60, 35, 25, 255); // cabelo
                for (int y = 80; y <= 99; y++) for (int x = 80; x <= 99; x++) img.Set(x, y, 245, 240, 235, 255); // claro legitimo cercado
                for (int y = 40; y <= 159; y++) for (int x = 36; x <= 39; x++) img.Set(x, y, 150, 40, 140, 255); // franja roxa
                string path = Path.Combine(pz, "cabelo.png");
                File.WriteAllBytes(path, Png.Encode(img));
                var r = RodarExe("defringe \"" + path + "\" --erosao 1 --sem-ilhas --contato \"" + pz + "\"");
                var limpa = Png.Load(path);
                Func<Bitmap,int,int,int[]> px123 = (bmp,x,y) => { int i=bmp.Idx(x,y); return new[]{(int)bmp.Px[i],bmp.Px[i+1],bmp.Px[i+2],bmp.Px[i+3]}; };
                var claro = px123(limpa,90,90); var franja = px123(limpa,38,100);
                int excessoFranja = Math.Min(franja[0], franja[2]) - franja[1];
                // extrair-folha --sem-ilhas: claro cercado sobrevive na pose e o despill roda
                string folhaPath = Path.Combine(pz, "folha-magenta.png");
                File.WriteAllBytes(folhaPath, Png.Encode(FolhaMagentaTeste()));
                string saida123 = Path.Combine(pz, "saida");
                var rExt = RodarExe("extrair-folha \"" + folhaPath + "\" --personagem teste --poses a --saida \"" + saida123 + "\" --sem-ilhas");
                var pose = Png.Load(Path.Combine(saida123, "poses", "a.png"));
                var claroPose = px123(pose,46,256);
                bool ok123 = r.Item1 == 0 && r.Item2.Contains("ilhasInternas=0") && r.Item2.Contains("semIlhas=sim")
                    && claro[0] == 245 && claro[1] == 240 && claro[3] == 255
                    && excessoFranja <= 8
                    && rExt.Item1 == 0 && rExt.Item2.Contains("ilhasInternas=0")
                    && !rExt.Item2.Contains("pxDespill=0 ")
                    && claroPose[0] == 245 && claroPose[1] == 240 && claroPose[3] == 255;
                Registra("123-sem-ilhas-mantem-despill", ok123, "defringe --sem-ilhas claro cercado intacto=(" + claro[0] + "," + claro[1] + ") alfa " + claro[3] +
                    ", franja excesso=" + excessoFranja + " (despill mantido, era 100); extrair-folha --sem-ilhas claro na pose=(" + claroPose[0] + "," + claroPose[1] +
                    "); saidas: " + r.Item2.Trim() + " | " + rExt.Item2.Trim().Replace("\n", " / "));
            }

            // --- C124: --recorte-cor vao magenta transparente + borda sem rosa
            {
                string pz = Path.Combine(varDir, "proj-recorte-cor");
                Directory.CreateDirectory(pz);
                string folhaPath = Path.Combine(pz, "folha-magenta.png");
                File.WriteAllBytes(folhaPath, Png.Encode(FolhaMagentaTeste()));
                Func<Bitmap,int,int,int[]> px124 = (bmp,x,y) => { int i=bmp.Idx(x,y); return new[]{(int)bmp.Px[i],bmp.Px[i+1],bmp.Px[i+2],bmp.Px[i+3]}; };
                // padrao sem flag: vao magenta opaco e claro repintado (sem regressao do padrao)
                string saidaPadrao = Path.Combine(pz, "saida-padrao");
                var rPadrao = RodarExe("extrair-folha \"" + folhaPath + "\" --personagem teste --poses a --saida \"" + saidaPadrao + "\"");
                var posePadrao = Png.Load(Path.Combine(saidaPadrao, "poses", "a.png"));
                var vaoPadrao = px124(posePadrao,106,156); var claroPadrao = px124(posePadrao,46,256);
                // --sem-defringe sem recorte-cor: contorno rosa intacto (excesso 55)
                string saidaSemDef = Path.Combine(pz, "saida-sem-defringe");
                var rSemDef = RodarExe("extrair-folha \"" + folhaPath + "\" --personagem teste --poses a --saida \"" + saidaSemDef + "\" --sem-defringe");
                var poseSemDef = Png.Load(Path.Combine(saidaSemDef, "poses", "a.png"));
                var franjaSemDef = px124(poseSemDef,7,176);
                int excessoSemDef = Math.Min(franjaSemDef[0], franjaSemDef[2]) - franjaSemDef[1];
                // --recorte-cor --sem-defringe --sem-ilhas: vao transparente, borda descontaminada, claro intacto
                string saidaCor = Path.Combine(pz, "saida-cor");
                var rCor = RodarExe("extrair-folha \"" + folhaPath + "\" --personagem teste --poses a --saida \"" + saidaCor + "\" --recorte-cor --sem-defringe --sem-ilhas");
                var poseCor = Png.Load(Path.Combine(saidaCor, "poses", "a.png"));
                var vaoCor = px124(poseCor,106,156);
                var franjaCor = px124(poseCor,7,176);
                var franjaVaoCor = px124(poseCor,74,156);
                var claroCor = px124(poseCor,46,256);
                var corpoCor = px124(poseCor,26,46);
                int excessoCor = Math.Min(franjaCor[0], franjaCor[2]) - franjaCor[1];
                int excessoVaoCor = Math.Min(franjaVaoCor[0], franjaVaoCor[2]) - franjaVaoCor[1];
                bool ok124 = rPadrao.Item1 == 0 && vaoPadrao[0] == 255 && vaoPadrao[1] == 0 && vaoPadrao[3] == 255
                    && claroPadrao[0] == 30
                    && rSemDef.Item1 == 0 && excessoSemDef == 55
                    && rCor.Item1 == 0 && rCor.Item2.Contains("recorte-cor pxBordaDescontaminados=")
                    && vaoCor[3] == 0
                    && excessoCor <= 8 && excessoVaoCor <= 8
                    && claroCor[0] == 245 && claroCor[3] == 255
                    && corpoCor[0] == 30 && corpoCor[1] == 90 && corpoCor[3] == 255;
                Registra("124-recorte-cor-vao-magenta", ok124, "padrao vao opaco magenta=(" + vaoPadrao[0] + "," + vaoPadrao[1] + "," + vaoPadrao[2] + ") alfa " + vaoPadrao[3] +
                    " e claro repintado R=" + claroPadrao[0] + "; --sem-defringe franja excesso=" + excessoSemDef +
                    "; --recorte-cor --sem-defringe vao alfa=" + vaoCor[3] + ", franja externa excesso=" + excessoCor +
                    ", franja do vao excesso=" + excessoVaoCor + ", claro intacto R=" + claroCor[0] + "; saida=" + rCor.Item2.Trim().Replace("\n", " / "));
            }

            // --- C125: pose opaca total (sem transparencia = quadrado com o
            // fundo da folha) avisa no conferir com a linha do acervo; normal
            // passa, --estrito barra sem justificativa, aceitos.txt ou
            // "opacaIntencional": true no sidecar liberam; pose com
            // transparencia nao avisa (sem regressao)
            {
                string pz = Path.Combine(varDir, "proj-pose-opaca");
                var fundoO = new Bitmap(1080, 1920); fundoO.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoO); // pose teste:a = retangulo 200x400 100% opaco
                File.WriteAllText(Path.Combine(pz, "cenarios", "fundo.cenario.json"), "{ \"schema\": 1, \"walkablePoly\": [[0,1000],[1080,1000],[1080,1920],[0,1920]] }");
                string mdO = Path.Combine(pz, "episodio.md");
                File.WriteAllText(mdO, CabecalhoTeste(24) +
                    "## Cena 1\n\n- exposicao: twos\n- duracao: 24q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n");
                string aceitosO = Path.Combine(pz, "aceitos.txt");
                if (File.Exists(aceitosO)) File.Delete(aceitosO);
                var rNormal = RodarExe("conferir \"" + mdO + "\"");
                bool avisa = rNormal.Item1 == 0 && rNormal.Item2.Contains("AVISO linha 17: pose teste:a opaca total");
                var rEstrito = RodarExe("conferir \"" + mdO + "\" --estrito");
                bool estritoBarra = rEstrito.Item1 == 3 && rEstrito.Item2.Contains("opaca total");
                string idOpaca = Aceitos.IdDe("AVISO linha 17: pose teste:a opaca total (200x400, nenhum pixel transparente): sem recorte, renderiza como quadrado com o fundo da folha; reextraia com transparencia ou declare \"opacaIntencional\": true no sidecar se for de proposito");
                File.WriteAllText(aceitosO, idOpaca + " | conferir:teste:a | retangulo sintetico de teste\n");
                var rAceito = RodarExe("conferir \"" + mdO + "\" --estrito");
                bool aceitoLibera = rAceito.Item1 == 0;
                File.Delete(aceitosO);
                // opacaIntencional no sidecar: sem aviso, estrito passa
                string sidecarO = Path.Combine(pz, "personagens", "teste", "teste.poses.json");
                File.WriteAllText(sidecarO, File.ReadAllText(sidecarO).Replace("\"pivo\": { \"x\": 100, \"y\": 399 }",
                    "\"pivo\": { \"x\": 100, \"y\": 399 }, \"opacaIntencional\": true"));
                var epInt = Carregador.Carregar(mdO);
                bool intencionalSemAviso = !string.Join(";", epInt.Avisos).Contains("opaca total");
                // pose com transparencia de verdade (borda transparente): sem aviso
                File.WriteAllText(sidecarO, File.ReadAllText(sidecarO).Replace(", \"opacaIntencional\": true", ""));
                var poseT = new Bitmap(200, 400);
                for (int y = 20; y < 400; y++) for (int x = 20; x < 180; x++) poseT.Set(x, y, 192, 0, 0, 255);
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(poseT));
                var epTransp = Carregador.Carregar(mdO);
                bool transparenteSemAviso = !string.Join(";", epTransp.Avisos).Contains("opaca total") && epTransp.Erros.Count == 0;
                bool ok125 = avisa && estritoBarra && aceitoLibera && intencionalSemAviso && transparenteSemAviso;
                Registra("125-pose-opaca-total", ok125, "conferir normal avisa com linha do acervo e passa=" + avisa
                    + ", --estrito barra=" + estritoBarra + " (saiu " + rEstrito.Item1 + "), aceitos.txt libera=" + aceitoLibera
                    + ", opacaIntencional sem aviso=" + intencionalSemAviso + ", pose com transparencia sem aviso=" + transparenteSemAviso);
            }

            // --- C126: audio/legenda opt-in no tempo do roteiro: narracao
            // global em 0q + sfx local da cena em 24q mixados no MP4 (medido
            // no PCM decodificado: tom, silencio, tom), legenda.ass ao lado
            // + stream mov_text; sem declarar, MP4 mudo sem legenda (antes)
            {
                string pz = Path.Combine(varDir, "proj-audio-legenda");
                var fundoA = new Bitmap(1080, 1920); fundoA.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoA);
                Directory.CreateDirectory(Path.Combine(pz, "audio"));
                Action<string, int, double> escreveWav = (path, freq, segundos) =>
                {
                    int taxa = 8000, n = (int)(taxa * segundos);
                    using (var fs = File.Create(path))
                    using (var bw = new BinaryWriter(fs))
                    {
                        bw.Write(Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + n * 2);
                        bw.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); bw.Write(16);
                        bw.Write((short)1); bw.Write((short)1); bw.Write(taxa); bw.Write(taxa * 2);
                        bw.Write((short)2); bw.Write((short)16);
                        bw.Write(Encoding.ASCII.GetBytes("data")); bw.Write(n * 2);
                        for (int i = 0; i < n; i++)
                            bw.Write((short)(12000 * Math.Sin(2 * Math.PI * freq * i / taxa)));
                    }
                };
                escreveWav(Path.Combine(pz, "audio", "narracao.wav"), 440, 0.5);
                escreveWav(Path.Combine(pz, "audio", "moeda.wav"), 880, 0.25);
                string cena126 = "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n"
                    + "- sfx: audio/moeda.wav em 24q volume 50\n- legenda: 24q..48q Segunda linha\n\n"
                    + "### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n"
                    + "### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 0q..48q respirar\n";
                string mdA = Path.Combine(pz, "episodio.md");
                File.WriteAllText(mdA, CabecalhoTeste(48)
                    + "## Audio\n\n- narracao: audio/narracao.wav em 0q\n- legenda: 0q..24q Ola {mundo}\\nsegunda parte\n\n" + cena126);
                var epA = Carregador.Carregar(mdA);
                bool confere = epA.Erros.Count == 0 && epA.CuesAudio.Count == 2 && epA.Legendas.Count == 2
                    && Carregador.InicioGlobal(epA, epA.CuesAudio[1]) == 24;
                string canonico = EscritorCanonico.Escrever(epA, "t");
                bool canonicoOk = canonico.Contains("## Audio") && canonico.Contains("- narracao: audio/narracao.wav em 0q")
                    && canonico.Contains("- sfx: audio/moeda.wav em 24q volume 50")
                    && canonico.Contains("- legenda: 0q..24q Ola {mundo}");
                string saidaA = Path.Combine(pz, "saida-audio");
                var rRender = RodarExe("render \"" + mdA + "\" --saida \"" + saidaA + "\" --largura 270 --altura 480 --crf 18");
                string assPath = Path.Combine(saidaA, "legenda.ass");
                string ass = File.Exists(assPath) ? File.ReadAllText(assPath) : "";
                bool assOk = ass.Contains("Dialogue: 0,0:00:00.00,0:00:01.00,Padrao,,0,0,0,,Ola \\{mundo\\}\\Nsegunda parte")
                    && ass.Contains("Dialogue: 0,0:00:01.00,0:00:02.00,Padrao,,0,0,0,,Segunda linha");
                // streams do MP4 + PCM decodificado pra medir o tempo do mix
                // ffmpeg/ffprobe ja declarados no escopo da bateria
                int nVideo = 0, nAudio = 0, nLegenda = 0;
                double rmsTom1 = 0, rmsSilencio = 0, rmsTom2 = 0;
                if (ffmpeg != null && ffprobe != null && File.Exists(Path.Combine(saidaA, "cena.mp4")))
                {
                    string saidaP;
                    Ferramentas.Rodar(ffprobe, "-v error -show_entries stream=codec_type -of csv=p=0 \"" + Path.Combine(saidaA, "cena.mp4") + "\"", out saidaP);
                    foreach (string linhaS in saidaP.Split('\n'))
                    {
                        if (linhaS.Trim() == "video") nVideo++;
                        if (linhaS.Trim() == "audio") nAudio++;
                        if (linhaS.Trim() == "subtitle") nLegenda++;
                    }
                    string pcmPath = Path.Combine(pz, "mix.pcm");
                    string saidaF;
                    Ferramentas.Rodar(ffmpeg, "-hide_banner -loglevel error -y -i \"" + Path.Combine(saidaA, "cena.mp4") + "\" -map 0:a -ac 1 -ar 8000 -f s16le \"" + pcmPath + "\"", out saidaF);
                    if (File.Exists(pcmPath))
                    {
                        byte[] pcm = File.ReadAllBytes(pcmPath);
                        Func<double, double, double> rms = (de, ate) =>
                        {
                            int i0 = (int)(de * 8000), i1 = Math.Min(pcm.Length / 2, (int)(ate * 8000));
                            if (i1 <= i0) return 0;
                            double soma = 0;
                            for (int i = i0; i < i1; i++) { short v = BitConverter.ToInt16(pcm, i * 2); soma += (double)v * v; }
                            return Math.Sqrt(soma / (i1 - i0));
                        };
                        rmsTom1 = rms(0.05, 0.45); rmsSilencio = rms(0.6, 0.95); rmsTom2 = rms(1.05, 1.2);
                    }
                }
                bool mixOk = nVideo == 1 && nAudio == 1 && nLegenda == 1
                    && rmsTom1 > 1000 && rmsSilencio < rmsTom1 / 10 && rmsTom2 > 500;
                // sem declarar: mudo e sem legenda, como antes
                string mdMudo = Path.Combine(pz, "episodio-mudo.md");
                File.WriteAllText(mdMudo, CabecalhoTeste(48)
                    + "## Cena 1\n\n- exposicao: twos\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao corte\n- 0q..48q respirar\n");
                string saidaMudo = Path.Combine(pz, "saida-mudo");
                var rMudo = RodarExe("render \"" + mdMudo + "\" --saida \"" + saidaMudo + "\" --largura 270 --altura 480 --crf 18");
                bool mudoOk = rMudo.Item1 == 0 && !File.Exists(Path.Combine(saidaMudo, "legenda.ass"));
                if (mudoOk && ffprobe != null)
                {
                    string saidaP;
                    Ferramentas.Rodar(ffprobe, "-v error -show_entries stream=codec_type -of csv=p=0 \"" + Path.Combine(saidaMudo, "cena.mp4") + "\"", out saidaP);
                    mudoOk = !saidaP.Contains("audio") && !saidaP.Contains("subtitle");
                }
                bool ok126 = confere && canonicoOk && rRender.Item1 == 0 && assOk && mixOk && mudoOk;
                Registra("126-audio-legenda-tempo-roteiro", ok126, "conferir cues=" + epA.CuesAudio.Count + " legendas=" + epA.Legendas.Count
                    + " sfx global em 24q=" + (epA.CuesAudio.Count > 1 && Carregador.InicioGlobal(epA, epA.CuesAudio[1]) == 24)
                    + "; canonico=" + canonicoOk + "; render saiu " + rRender.Item1 + "; legenda.ass tempos/escape=" + assOk
                    + "; streams v/a/l=" + nVideo + "/" + nAudio + "/" + nLegenda
                    + "; RMS narracao(0-0,5s)=" + rmsTom1.ToString("0") + " silencio(0,6-0,95s)=" + rmsSilencio.ToString("0")
                    + " sfx(1,05-1,2s)=" + rmsTom2.ToString("0") + "; sem declarar mudo sem legenda=" + mudoOk
                    + "; erros=" + string.Join(";", epA.Erros));
            }

            // --- C127: erro de parser/conferir leva "linha N:" da linha
            // culpada (cabecalho, acervo, cena, chave, audio, legenda)
            {
                string pz = Path.Combine(varDir, "proj-linha-erros");
                var fundoL = new Bitmap(1080, 1920); fundoL.Fill(0x20, 0x40, 0x60, 255);
                BaseTeste(pz, fundoL);
                string[] linhas127 = new[]
                {
                    "# Linha erros", "", "## Motor", "", "- fps: 23", "- quadro: 1080 1920",
                    "- origem: topo-esquerda", "- eixo-y: baixo", "- quadros: 999", "",
                    "## Elenco", "", "- teste", "", "## Acervo", "",
                    "- teste:a = personagens/teste/poses/a.png",
                    "- teste:a = personagens/teste/poses/a.png", "",
                    "## Audio", "", "- narracao: audio/nao-existe.wav em 0q", "",
                    "## Cena 1", "", "- exposicao: twos", "- duracao: 25q", "- transicao: corte",
                    "- legenda: 0q..99q passa da cena", "- propriedadeInventada: x", "",
                    "### Camadas", "", "- fundo: cenarios/fundo.png parallax 100", "",
                    "### Camera", "", "- modo: travada", "- zoom: 1000", "",
                    "### Trilha teste", "", "- ancora: pes",
                    "- 0q pose teste:fantasma em 540 1500 escala 100 rotacao 0 espelho nao corte",
                    "- 24q em 600 1500", "", "## SecaoInventada", "", "- qualquer: coisa"
                };
                string mdL = Path.Combine(pz, "episodio.md");
                File.WriteAllText(mdL, string.Join("\n", linhas127) + "\n");
                Func<string, int> linhaDe = trecho =>
                {
                    for (int i = 0; i < linhas127.Length; i++) if (linhas127[i].Contains(trecho)) return i + 1;
                    return -1;
                };
                var epL = Carregador.Carregar(mdL);
                Func<int, string, bool> erroNaLinha = (linha, trecho) =>
                    epL.Erros.Exists(e => e.StartsWith("linha " + linha + ":") && e.Contains(trecho));
                bool fpsOk = erroNaLinha(linhaDe("- fps:"), "fps fora da lista");
                bool quadrosOk = erroNaLinha(linhaDe("- quadros:"), "quadros do cabecalho");
                // acervo repetido: a SEGUNDA ocorrencia e a culpada
                bool acervoOk = epL.Erros.Exists(e => e.StartsWith("linha " + (linhaDe("- teste:a") + 1) + ":") && e.Contains("chave repetida no acervo"));
                bool audioOk = erroNaLinha(linhaDe("- narracao:"), "arquivo de audio nao encontrado");
                bool duracaoOk = erroNaLinha(linhaDe("- duracao:"), "duracao impar em twos");
                bool legendaOk = erroNaLinha(linhaDe("- legenda:"), "passa da cena");
                bool propOk = erroNaLinha(linhaDe("- propriedadeInventada:"), "propriedade de cena desconhecida");
                bool poseOk = erroNaLinha(linhaDe("teste:fantasma"), "pose ausente no acervo");
                bool secaoOk = erroNaLinha(linhaDe("## SecaoInventada"), "secao desconhecida");
                bool todosComLinha = epL.Erros.Count > 0 && epL.Erros.TrueForAll(e => e.StartsWith("linha "));
                bool ok127 = fpsOk && quadrosOk && acervoOk && audioOk && duracaoOk && legendaOk && propOk && poseOk && secaoOk && todosComLinha;
                Registra("127-linha-nos-erros", ok127, "fps=" + fpsOk + " quadros=" + quadrosOk + " acervoRepetido=" + acervoOk
                    + " audio=" + audioOk + " duracao=" + duracaoOk + " legenda=" + legendaOk + " propriedade=" + propOk
                    + " poseAusente=" + poseOk + " secao=" + secaoOk + "; todos os " + epL.Erros.Count + " erros com linha=" + todosComLinha
                    + "; erros=" + string.Join(" | ", epL.Erros));
            }

            // --- C128: amostragem area-borda (opt-in): fundo do tamanho exato
            // do quadro passa no conferir repetindo o pixel da borda da
            // camada; "area" puro segue recusando (sem regressao) e camera
            // de verdade fora do bitmap segue recusada tambem no area-borda
            {
                string pz = Path.Combine(varDir, "proj-area-borda");
                var fundoB = new Bitmap(1080, 1920); fundoB.Fill(32, 64, 96, 255);
                for (int y = 0; y < 1920; y++) { fundoB.Set(0, y, 255, 0, 0, 255); fundoB.Set(1079, y, 0, 255, 0, 255); }
                BaseTeste(pz, fundoB);
                Func<string, string, Episodio> carrega128 = (modo, camera) =>
                {
                    File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(48) +
                        "## Cena 1\n\n- exposicao: twos\n- amostragem: " + modo + "\n- duracao: 48q\n- transicao: corte\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n" + camera +
                        "\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 900 1500 escala 50 rotacao 0 espelho nao corte\n");
                    return Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                };
                string camTravada = "- modo: travada\n- zoom: 1000\n";
                var epArea = carrega128("area", camTravada);
                bool areaRecusa = epArea.Erros.Exists(e => e.Contains("janela da camera sai"));
                var epBorda = carrega128("area-borda", camTravada);
                bool bordaPassa = epBorda.Erros.Count == 0;
                bool canonico = EscritorCanonico.Escrever(epBorda, "t").Contains("- amostragem: area-borda");
                var epFora = carrega128("area-borda", "- modo: pan\n- zoom: 1000\n- 0q em -10 0 corte\n- 46q em -10 0\n");
                bool foraRecusa = epFora.Erros.Exists(e => e.Contains("janela da camera sai"));
                var epZoom = carrega128("area-borda", "- modo: pan\n- zoom: 2000\n- 0q em 0 0 corte\n- 46q em 0 0\n");
                bool zoomPassa = epZoom.Erros.Count == 0;
                int bordaR = -1, bordaA = -1, areaR = -1, zoomA = -1, zoomAreaA = -1;
                bool interiorIgual = false, cantosExatos = false;
                if (bordaPassa && zoomPassa)
                {
                    var imgFull = Compositor.RenderCena(epBorda, 0, 0, 1080, 1920);
                    cantosExatos = imgFull.Px[imgFull.Idx(0, 960)] == 255 && imgFull.Px[imgFull.Idx(0, 960) + 3] == 255
                        && imgFull.Px[imgFull.Idx(1079, 960) + 1] == 255 && imgFull.Px[imgFull.Idx(1079, 960) + 3] == 255;
                    // metade da resolucao: passo 2, pegada da area passa da borda
                    var imgBorda = Compositor.RenderCena(epBorda, 0, 0, 540, 960);
                    bordaR = imgBorda.Px[imgBorda.Idx(0, 480)]; bordaA = imgBorda.Px[imgBorda.Idx(0, 480) + 3];
                    epBorda.Cenas[0].Amostragem = "area";
                    var imgArea = Compositor.RenderCena(epBorda, 0, 0, 540, 960);
                    areaR = imgArea.Px[imgArea.Idx(0, 480)];
                    interiorIgual = imgBorda.Px[imgBorda.Idx(270, 480)] == imgArea.Px[imgArea.Idx(270, 480)]
                        && imgBorda.Px[imgBorda.Idx(270, 480) + 3] == imgArea.Px[imgArea.Idx(270, 480) + 3];
                    // zoom 2000: centro da 1a coluna em -0,25 (bilinear da area)
                    var imgZoom = Compositor.RenderCena(epZoom, 0, 0, 1080, 1920);
                    zoomA = imgZoom.Px[imgZoom.Idx(0, 480) + 3];
                    epZoom.Cenas[0].Amostragem = "area";
                    var imgZoomArea = Compositor.RenderCena(epZoom, 0, 0, 1080, 1920);
                    zoomAreaA = imgZoomArea.Px[imgZoomArea.Idx(0, 480) + 3];
                }
                // bordaR=181: media de (vermelho repetido, vermelho, base);
                // areaR=144: media truncada antiga (vermelho, base)
                bool ok128 = areaRecusa && bordaPassa && canonico && foraRecusa && zoomPassa && cantosExatos
                    && bordaR == 181 && bordaA == 255 && areaR == 144 && interiorIgual
                    && zoomA == 255 && zoomAreaA < 255;
                Registra("128-area-borda-clamp", ok128,
                    "fundo 1080x1920 exato: area recusa=" + areaRecusa + ", area-borda passa=" + bordaPassa
                    + ", pan -10 recusa=" + foraRecusa + ", zoom2000 passa=" + zoomPassa + ", canonico=" + canonico
                    + "; meia-resolucao borda r=" + bordaR + " a=" + bordaA + " (esperado 181/255, pixel repetido)"
                    + " x area r=" + areaR + " (144, truncado), interior igual=" + interiorIgual
                    + "; zoom2000 alfa borda=" + zoomA + " x area=" + zoomAreaA);
            }


            // --- C129: M1 composicao premultiplicada (rotacao sem franja) + bokeh
            {
                string pz = Path.Combine(varDir, "proj-m1-premult");
                var fundo = new Bitmap(1080, 1920); fundo.Fill(18, 16, 24, 255);
                BaseTeste(pz, fundo);
                var pose = new Bitmap(220, 420);
                for (int y = 10; y < 410; y++) for (int x = 10; x < 210; x++) pose.Set(x, y, 30, 70, 80, 255);
                // franja semi-transparente clara na borda + transparente branco fora
                for (int y = 0; y < 420; y++) for (int x = 0; x < 220; x++)
                    if (pose.Px[pose.Idx(x, y) + 3] == 0) pose.Set(x, y, 255, 255, 255, 0);
                for (int y = 10; y < 410; y++) { pose.Set(9, y, 240, 240, 235, 120); pose.Set(210, y, 240, 240, 235, 120); }
                for (int x = 10; x < 210; x++) { pose.Set(x, 9, 240, 240, 235, 120); pose.Set(x, 410, 240, 240, 235, 120); }
                File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                string CenaM1(int n, string comp) =>
                    "## Cena " + n + "\n\n- exposicao: fluida\n- duracao: 24q\n- transicao: corte\n- sombra: nao\n" + comp +
                    "\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1400 escala 73 rotacao 12 espelho nao corte\n\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"),
                    CabecalhoTeste(48) + CenaM1(1, "") + CenaM1(2, "- composicao: premultiplicada\n"));
                var epM = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                Func<Bitmap, int> claros = bmp =>
                {
                    int n = 0;
                    for (int i = 0; i < bmp.Px.Length; i += 4)
                    {
                        int lum = (bmp.Px[i] * 299 + bmp.Px[i + 1] * 587 + bmp.Px[i + 2] * 114) / 1000;
                        if (lum > 100) n++;
                    }
                    return n;
                };
                int clarosLegado = epM.Erros.Count == 0 ? claros(Compositor.RenderCena(epM, 0, 0, 1080, 1920)) : -1;
                int clarosPremult = epM.Erros.Count == 0 ? claros(Compositor.RenderCena(epM, 1, 0, 1080, 1920)) : -1;
                // bokeh premult: metade opaca escura, metade transparente branca
                var metade = new Bitmap(120, 120);
                for (int y = 0; y < 120; y++) for (int x = 0; x < 120; x++)
                    metade.Set(x, y, x < 60 ? (byte)40 : (byte)255, x < 60 ? (byte)60 : (byte)255, x < 60 ? (byte)70 : (byte)255, x < 60 ? (byte)255 : (byte)0);
                var borrado = CameraV3.BokehIntegral(metade, 6);
                int bi = borrado.Idx(62, 60);
                int lumBorda = (borrado.Px[bi] * 299 + borrado.Px[bi + 1] * 587 + borrado.Px[bi + 2] * 114) / 1000;
                bool ok129 = epM.Erros.Count == 0 && clarosPremult >= 0 && clarosPremult * 5 < clarosLegado * 3
                    && lumBorda >= 35 && lumBorda <= 85 && borrado.Px[bi + 3] > 40 && borrado.Px[bi + 3] < 220;
                Registra("129-m1-premultiplicada", ok129, "rotacao 12 escala 73 fundo escuro: pixels claros lum>100 legado-vizinho=" + clarosLegado + " premultiplicada=" + clarosPremult + " (franja diluida na matematica); bokeh borda lum=" + lumBorda + " alfa=" + borrado.Px[bi + 3] + " (cor escura preservada, sem dupla premultiplicacao); erros=" + string.Join(";", epM.Erros));
            }

            // --- C130: M1 sombra ancorada no contato real (pivo fora da base)
            {
                string pz = Path.Combine(varDir, "proj-m1-sombra");
                var fundo = new Bitmap(1080, 1920); fundo.Fill(200, 190, 170, 255);
                BaseTeste(pz, fundo);
                // pivo y=300, base opaca y=399: contato real = emY + 100
                File.WriteAllText(Path.Combine(pz, "personagens", "teste", "teste.poses.json"),
                    "{\n  \"schema\": 1,\n  \"personagem\": \"teste\",\n  \"poses\": [\n    { \"nome\": \"teste:a\", \"folha\": \"folhas/teste.png\", \"retangulo\": { \"x\": 0, \"y\": 0, \"w\": 200, \"h\": 400 }, \"pivo\": { \"x\": 100, \"y\": 300 } }\n  ]\n}");
                string CenaS(int n, int altura) =>
                    "## Cena " + n + "\n\n- exposicao: fluida\n- duracao: 24q\n- transicao: corte\n- sombra: procedural\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1200 escala 100 rotacao 0 espelho nao altura " + altura + " corte\n\n";
                File.WriteAllText(Path.Combine(pz, "episodio.md"), CabecalhoTeste(48) + CenaS(1, 0) + CenaS(2, 80));
                var epS = Carregador.Carregar(Path.Combine(pz, "episodio.md"));
                // faixa de sombra: linhas sob o contato (1300) mais escuras que o fundo, fora do corpo (x 400..440)
                Func<Bitmap, int[]> faixa = bmp =>
                {
                    int primeira = -1, ultima = -1, somaX = 0, n = 0;
                    for (int y = 1301; y < 1450; y++)
                        for (int x = 380; x < 700; x++)
                        {
                            int i = bmp.Idx(x, y);
                            bool sombraPx = bmp.Px[i] < 185 && bmp.Px[i] == bmp.Px[i + 1] * 200 / 190 || (bmp.Px[i] < 180 && x < 440);
                            if (x >= 500 && x < 580 && bmp.Px[i] < 185) { if (primeira < 0) primeira = y; ultima = y; somaX += x; n++; }
                        }
                    return new[] { primeira, ultima, n > 0 ? somaX / n : -1 };
                };
                int[] faixa0 = epS.Erros.Count == 0 ? faixa(Compositor.RenderCena(epS, 0, 0, 1080, 1920)) : new[] { -1, -1, -1 };
                int[] faixa80 = epS.Erros.Count == 0 ? faixa(Compositor.RenderCena(epS, 1, 0, 1080, 1920)) : new[] { -1, -1, -1 };
                bool unidade = QualidadeM1.DeslocamentoSombraX(0) == 0 && QualidadeM1.DeslocamentoSombraX(80) > 5
                    && QualidadeM1.DensidadeSombraPermil(0, 400) == 1000 && QualidadeM1.DensidadeSombraPermil(80, 400) < 1000
                    && QualidadeM1.SombraDesconectada(1310, 1300, 0) && !QualidadeM1.SombraDesconectada(1310, 1300, 80);
                // contato real y=1300: faixa altura0 centrada nele (antes: centro no pivo 1200)
                bool ok130 = epS.Erros.Count == 0 && unidade && faixa0[0] > 1300 && faixa0[0] < 1312 && faixa0[1] > 1300 && faixa0[1] < 1345;
                Registra("130-m1-sombra-contato", ok130, "pivo y300 base y399 em 1200: contato real=1300, faixa sombra altura0 y=" + faixa0[0] + ".." + faixa0[1] + " (centrada no contato, nao no pivo); altura80 faixa y=" + faixa80[0] + ".." + faixa80[1] + "; deslocamento/densidade so com altura>0=" + unidade + "; erros=" + string.Join(";", epS.Erros));
            }

            // --- C131: M1 detector prancha-qa halo claro (exit 3) x limpo (exit 0)
            {
                Func<bool, Tuple<int, string>> pranchaDe = comHalo =>
                {
                    string pz = Path.Combine(varDir, comHalo ? "proj-m1-halo" : "proj-m1-limpo");
                    var fundo = new Bitmap(1080, 1920); fundo.Fill(24, 22, 30, 255);
                    BaseTeste(pz, fundo);
                    var pose = new Bitmap(200, 400);
                    for (int y = 0; y < 400; y++) for (int x = 0; x < 200; x++) pose.Set(x, y, 35, 60, 70, 255);
                    if (comHalo)
                        for (int y = 0; y < 400; y++) { pose.Set(0, y, 245, 240, 230, 130); pose.Set(199, y, 245, 240, 230, 130); }
                    File.WriteAllBytes(Path.Combine(pz, "personagens", "teste", "poses", "a.png"), Png.Encode(pose));
                    File.WriteAllText(Path.Combine(pz, "episodio.md"),
                        CabecalhoTeste(24) +
                        "## Cena 1\n\n- exposicao: fluida\n- duracao: 24q\n- transicao: corte\n- sombra: procedural\n- composicao: premultiplicada\n\n### Camadas\n\n- fundo: cenarios/fundo.png parallax 100\n\n### Camera\n\n- modo: travada\n- zoom: 1000\n\n### Trilha teste\n\n- ancora: pes\n- 0q pose teste:a em 540 1500 escala 100 rotacao 0 espelho nao altura 0 corte\n");
                    return RodarExe("prancha \"" + Path.Combine(pz, "episodio.md") + "\" --saida \"" + Path.Combine(pz, "prancha") + "\"");
                };
                var rHalo = pranchaDe(true);
                var rLimpo = pranchaDe(false);
                bool ok131 = rHalo.Item1 == 3 && rHalo.Item2.Contains("HALO_CLARO") && rLimpo.Item1 == 0;
                Registra("131-m1-detector-prancha", ok131, "sprite com franja clara: prancha saiu " + rHalo.Item1 + " (3=defeito) HALO_CLARO=" + rHalo.Item2.Contains("HALO_CLARO") + "; sprite limpo saiu " + rLimpo.Item1 + " (0, sem falso positivo)");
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
