using System;
using System.IO;
namespace Motor2D
{
    static class FixtureS1
    {
        static Bitmap Load(string proj, string rel) { return Png.Load(Path.Combine(proj, rel)); }
        static void Over(Bitmap dst, Bitmap src, double cx, double baseY, double alturaPx)
        {
            double esc = alturaPx / src.H; int w = (int)(src.W * esc), h = (int)alturaPx;
            int x0 = (int)(cx - w / 2), y0 = (int)(baseY - h);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int dx = x0 + x, dy = y0 + y; if (dx < 0 || dy < 0 || dx >= dst.W || dy >= dst.H) continue;
                int sx = Math.Min(src.W - 1, (int)(x / esc)), sy = Math.Min(src.H - 1, (int)(y / esc));
                int si = src.Idx(sx, sy), di = dst.Idx(dx, dy); int a = src.Px[si + 3]; if (a == 0) continue;
                for (int c = 0; c < 3; c++) dst.Px[di + c] = (byte)((src.Px[si + c] * a + dst.Px[di + c] * (255 - a)) / 255);
                dst.Px[di + 3] = 255;
            }
        }
        static Bitmap Fundo(Bitmap src, int W, int H, double zoom, int blur)
        {
            var dst = new Bitmap(W, H);
            double esc = Math.Max((double)W / src.W, (double)H / src.H) * zoom;
            int sw = (int)(W / esc), sh = (int)(H / esc), ox = (src.W - sw) / 2, oy = (src.H - sh) / 2;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                int sx = Math.Min(src.W - 1, ox + (int)(x / esc)), sy = Math.Min(src.H - 1, oy + (int)(y / esc));
                int si = src.Idx(sx, sy), di = dst.Idx(x, y);
                for (int c = 0; c < 4; c++) dst.Px[di + c] = src.Px[si + c];
                dst.Px[di + 3] = 255;
            }
            return blur > 0 ? CameraV3.BokehIntegral(dst, blur) : dst;
        }
        public static int Executar(string proj, string saida)
        {
            Directory.CreateDirectory(saida);
            int W = 540, H = 960;
            var palco = Load(proj, "cenarios/casa-dia/palco.png");
            var rua = Load(proj, "cenarios/porta-rua/palco.png");
            var interior = Load(proj, "cenarios/casa-dia/fundo.png");
            var busto = Load(proj, "personagens/fernando-busto/poses/narrando.png");
            var miriam = Load(proj, "personagens/miriam/poses/m01.png");
            var fernando = Load(proj, "personagens/fernando/poses/f01.png");
            var vizinha = Load(proj, "personagens/vizinha1/poses/v1a.png");
            var porta = Load(proj, "objetos/porta/poses/a.png");
            var moedaImg = Load(proj, "objetos/dracma/poses/b.png");
            var vaso = Load(proj, "objetos/vaso_vazio/poses/a.png");
            var camClose = new CameraV3 { DistanciaCamera = 1.2, FocalMm = 50, FocoZ = 0, QuadroH = 1920 };
            var camAberta = new CameraV3 { DistanciaCamera = 4.0, FocalMm = 35, FocoZ = 0, QuadroH = 1920 };
            var moeda = new PropFisico { X = 0, Y = 1.0, Vx = 0.85, ParedeX = 0.58 };
            var traj = PropFisico.Simular(moeda, 24, 24);
            Bitmap[] meios = new Bitmap[4];
            for (int seg = 0; seg < 4; seg++) for (int f = 0; f < 24; f++)
            {
                Bitmap q;
                if (seg == 0)
                {
                    q = Fundo(palco, W, H, 1.9, camClose.RaioBokeh(3));
                    Over(q, busto, W / 2, H + 40, 760);
                }
                else if (seg == 1)
                {
                    q = Fundo(palco, W, H, 1.0, 2);
                    double[] ypes = { 560, 730, 920 }; Bitmap[] atores = { vizinha, miriam, fernando }; double[] xs = { 110, 275, 430 };
                    for (int i = 0; i < 3; i++)
                    {
                        double alt = Perspectiva.AlturaPx(camAberta, 1.65, ypes[i] * 2, 800, 1800) / 2;
                        Over(q, atores[i], xs[i], ypes[i], alt);
                    }
                }
                else if (seg == 2)
                {
                    q = Fundo(rua, W, H, 1.0, 1);
                    // interior CLIPADO estrito na caixa do vao/batente (x175..365, y300..720):
                    // nunca vaza pra fora do batente, nunca preto dentro do vao
                    var inter = Fundo(interior, 190, 420, 1.4, 3);
                    for (int y = 0; y < 420; y++) for (int x = 0; x < 190; x++)
                    { int si = inter.Idx(x, y), di = q.Idx(175 + x, 300 + y); for (int c = 0; c < 3; c++) q.Px[di + c] = (byte)Math.Max(12, (int)inter.Px[si + c]); q.Px[di + 3] = 255; }
                    double atorX = 90 + f * 7;
                    bool gatilho = Perspectiva.GatilhoPorta(atorX, 760, 395, 720, 1.2, 160, false);
                    double abertura = gatilho ? Math.Min(1, (f - 8) / 12.0) : 0;
                    var cantos = Perspectiva.CantosPorta(190, 420, Math.Max(0, abertura));
                    for (int y = 0; y < 420; y++) for (int x = 0; x < 190; x++)
                    {
                        // inverso aproximado: u pela largura na altura v
                        double v = y / 420.0;
                        double larg = cantos[1, 0] + (cantos[2, 0] - cantos[1, 0]) * v;
                        if (x > larg) continue;
                        double u = larg > 1 ? x / larg : 0;
                        int sx = Math.Min(porta.W - 1, (int)(u * porta.W)), sy = Math.Min(porta.H - 1, (int)(v * porta.H));
                        int si = porta.Idx(sx, sy); if (porta.Px[si + 3] < 40) continue;
                        int di = q.Idx(175 + x, 300 + y);
                        for (int c = 0; c < 3; c++) q.Px[di + c] = porta.Px[si + c]; q.Px[di + 3] = 255;
                    }
                    Over(q, miriam, atorX, 800, 430);
                }
                else
                {
                    q = Fundo(palco, W, H, 1.15, 2);
                    Over(q, miriam, 150, 820, 560);
                    var t = traj[f];
                    double mx = 250 + t[0] * 330, my = 800 - t[1] * 330;
                    Over(q, moedaImg, mx, my + 18, 36);
                    Over(q, vaso, 455, 830, 210);
                }
                File.WriteAllBytes(Path.Combine(saida, "q" + (seg * 24 + f).ToString("000") + ".png"), Png.Encode(q));
                if (f == (seg==3?9:16)) meios[seg] = q;
            }
            var prancha = new Bitmap(W, H);
            for (int i = 0; i < 4; i++)
            {
                int ox = (i % 2) * W / 2, oy = (i / 2) * H / 2;
                for (int y = 0; y < H / 2; y++) for (int x = 0; x < W / 2; x++)
                {
                    int si = meios[i].Idx(x * 2, y * 2), di = prancha.Idx(ox + x, oy + y);
                    for (int c = 0; c < 4; c++) prancha.Px[di + c] = meios[i].Px[si + c];
                }
            }
            File.WriteAllBytes(Path.Combine(saida, "prancha-s1.png"), Png.Encode(prancha));
            Console.WriteLine("FIXTURE_S1_OK quadros=96 bokehPalco=" + camClose.RaioBokeh(3) + " quiques=" + moeda.Quiques + " parado=" + moeda.Parado);
            return 0;
        }
    }
}
