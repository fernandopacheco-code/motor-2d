using System;
namespace Motor2D
{
    // Etapa 0: extraido de Motor.cs sem mudanca de comportamento.
    sealed class ChaveCamera { public int Quadro; public int X, Y; public bool TemZoom; public int Zoom; public string Easing; }

    // Sprint 1 v3: camera virtual 2.5D. escala(Z)=focalPx/(DistanciaCamera+Z).
    sealed class CameraV3
    {
        public double DistanciaCamera = 4.0; // metros ate o plano Z=0
        public double FocalMm = 35;
        public double FocoZ = 0;
        public int QuadroH = 1920;
        public double FocalPx { get { return QuadroH * FocalMm / 24.0; } } // sensor 24mm altura
        public double Escala(double z) { return FocalPx / Math.Max(0.05, DistanciaCamera + z); }
        public double EscalaRelativa(double z) { return Escala(z) / Escala(0); }
        public int RaioBokeh(double z)
        {
            double r = 14.0 * Math.Abs(z - FocoZ) * (FocalMm / 35.0) / Math.Max(0.4, DistanciaCamera);
            return (int)Math.Round(Math.Min(28, r));
        }
        // Blur integral deterministico, premultiplicado de ponta a ponta
        // (M1): acumula cor*alfa e alfa em long nas duas passadas, so
        // des-premultiplica na escrita final. A versao anterior
        // premultiplicava na passada H, guardava em byte e premultiplicava
        // de novo na V (dupla premultiplicacao = borda escura/franja).
        public static Bitmap BokehIntegral(Bitmap src, int raio)
        {
            if (raio <= 0) return src;
            int W = src.W, H = src.H, n = 2 * raio + 1;
            var tmp = new long[W * H * 4]; // cor*alfa (0..65025) e alfa*255
            for (int y = 0; y < H; y++)
            {
                long[] acc = new long[4];
                for (int x = -raio; x <= raio; x++) Soma(src, Clamp(x, W), y, acc, 1);
                for (int x = 0; x < W; x++)
                {
                    int i = (y * W + x) * 4;
                    for (int c = 0; c < 4; c++) tmp[i + c] = acc[c] / n;
                    Soma(src, Clamp(x - raio, W), y, acc, -1); Soma(src, Clamp(x + raio + 1, W), y, acc, 1);
                }
            }
            var dst = new Bitmap(W, H);
            for (int x = 0; x < W; x++)
            {
                long[] acc = new long[4];
                for (int y = -raio; y <= raio; y++) SomaTmp(tmp, W, x, Clamp(y, H), acc, 1);
                for (int y = 0; y < H; y++)
                {
                    int i = dst.Idx(x, y);
                    long a255 = acc[3] / n;
                    int a = (int)Math.Min(255, (a255 + 127) / 255);
                    dst.Px[i + 3] = (byte)a;
                    if (a255 > 0)
                        for (int c = 0; c < 3; c++)
                            dst.Px[i + c] = (byte)Math.Min(255, (acc[c] / n * 255 + a255 / 2) / a255);
                    SomaTmp(tmp, W, x, Clamp(y - raio, H), acc, -1); SomaTmp(tmp, W, x, Clamp(y + raio + 1, H), acc, 1);
                }
            }
            return dst;
        }
        static void SomaTmp(long[] tmp, int W, int x, int y, long[] acc, int sinal)
        {
            int i = (y * W + x) * 4;
            for (int c = 0; c < 4; c++) acc[c] += sinal * tmp[i + c];
        }
        static int Clamp(int v, int n) { return v < 0 ? 0 : (v >= n ? n - 1 : v); }
        static void Soma(Bitmap b, int x, int y, long[] acc, int sinal)
        {
            int i = b.Idx(x, y); long a = b.Px[i + 3];
            for (int c = 0; c < 3; c++) acc[c] += sinal * (long)b.Px[i + c] * a;
            acc[3] += sinal * a * 255;
        }
    }
}
