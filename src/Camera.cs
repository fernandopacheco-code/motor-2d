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
        // Blur integral deterministico (soma prefixada, alfa pre-multiplicado).
        public static Bitmap BokehIntegral(Bitmap src, int raio)
        {
            if (raio <= 0) return src;
            int W = src.W, H = src.H;
            var tmp = new Bitmap(W, H); var dst = new Bitmap(W, H);
            for (int y = 0; y < H; y++)
            {
                long[] acc = new long[4];
                for (int x = -raio; x <= raio; x++) Soma(src, Clamp(x, W), y, acc, 1);
                for (int x = 0; x < W; x++)
                {
                    int n = 2 * raio + 1, i = tmp.Idx(x, y);
                    for (int c = 0; c < 4; c++) tmp.Px[i + c] = (byte)(acc[c] / n);
                    Soma(src, Clamp(x - raio, W), y, acc, -1); Soma(src, Clamp(x + raio + 1, W), y, acc, 1);
                }
            }
            for (int x = 0; x < W; x++)
            {
                long[] acc = new long[4];
                for (int y = -raio; y <= raio; y++) Soma(tmp, x, Clamp(y, H), acc, 1);
                for (int y = 0; y < H; y++)
                {
                    int n = 2 * raio + 1, i = dst.Idx(x, y);
                    long a = acc[3] / n;
                    for (int c = 0; c < 3; c++) dst.Px[i + c] = (byte)Math.Min(255, acc[c] / n);
                    dst.Px[i + 3] = (byte)a;
                    Soma(tmp, x, Clamp(y - raio, H), acc, -1); Soma(tmp, x, Clamp(y + raio + 1, H), acc, 1);
                }
            }
            return dst;
        }
        static int Clamp(int v, int n) { return v < 0 ? 0 : (v >= n ? n - 1 : v); }
        static void Soma(Bitmap b, int x, int y, long[] acc, int sinal)
        {
            int i = b.Idx(x, y); long a = b.Px[i + 3];
            for (int c = 0; c < 3; c++) acc[c] += sinal * b.Px[i + c] * a / 255;
            acc[3] += sinal * a;
        }
    }
}
