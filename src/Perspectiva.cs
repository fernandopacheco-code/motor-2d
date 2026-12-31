using System;
namespace Motor2D
{
    // Sprint 1: Y-Scale Lock + porta homografia/gatilho.
    static class Perspectiva
    {
        // distancia (m) do ator pela Y dos pes: horizonte = infinito, base = perto.
        public static double DistanciaPorYpes(double yPes, double horizonteY, double baseY, double distBase, double distHorizonte)
        {
            double t = Math.Max(0, Math.Min(1, (yPes - horizonteY) / Math.Max(1, baseY - horizonteY)));
            return distHorizonte + (distBase - distHorizonte) * t;
        }
        // altura renderizada px de ator corpo_inteiro.
        public static double AlturaPx(CameraV3 cam, double alturaMetros, double yPes, double horizonteY, double baseY)
        {
            double d = DistanciaPorYpes(yPes, horizonteY, baseY, cam.DistanciaCamera, cam.DistanciaCamera + 6);
            return alturaMetros * cam.FocalPx / d;
        }
        // Busto/meio_corpo sem pes: Ypes virtual. fracaoVisivel = alturaCabecaPx/alturaMetros
        // normalizada: busto mostra ~0,32 do corpo, meio ~0,55. Trava pela distancia camera-rosto.
        public static double YpesVirtual(string enquadramento, double alturaCabecaPx, double alturaMetros, double horizonteY, double baseY)
        {
            double fracao = enquadramento == "busto" ? 0.32 : enquadramento == "meio_corpo" ? 0.55 : 1.0;
            double cabecaMetros = 0.24;
            double escala = alturaCabecaPx / cabecaMetros; // px por metro no rosto
            double alturaCorpoPx = alturaMetros * escala;
            double visivelPx = alturaCorpoPx * fracao;
            // pes virtuais ficam abaixo do corte visivel; ancora no terco inferior do quadro
            return Math.Min(baseY, horizonteY + (baseY - horizonteY) * 0.72 + visivelPx * 0.1);
        }
        public static double EscalaBusto(CameraV3 cam, double distanciaRosto)
        {
            return cam.FocalPx / Math.Max(0.05, distanciaRosto);
        }
        // Porta: cantos do trapezio. abertura 0..1, dobradica esquerda.
        // Retorna 4 cantos (x,y): sup-esq, sup-dir, inf-dir, inf-esq em px do retangulo w x h.
        public static double[,] CantosPorta(double w, double h, double abertura)
        {
            double a = Math.Max(0, Math.Min(1, abertura));
            double compressao = Math.Cos(a * Math.PI * 0.46); // borda livre comprime
            double recuoY = Math.Sin(a * Math.PI * 0.46) * h * 0.06; // e sobe/desce em perspectiva
            double xLivre = w * compressao;
            return new double[,] { { 0, 0 }, { xLivre, recuoY }, { xLivre, h - recuoY }, { 0, h } };
        }
        public static bool GatilhoPorta(double atorX, double atorY, double portaX, double portaY, double raioMetros, double pxPorMetro, bool beatDeclarado)
        {
            if (beatDeclarado) return true;
            double dx = (atorX - portaX) / pxPorMetro, dy = (atorY - portaY) / pxPorMetro;
            return Math.Sqrt(dx * dx + dy * dy) <= raioMetros;
        }
        // Homografia: mapeia (u,v) 0..1 da textura para o quadrilatero destino.
        public static void MapearQuad(double[,] q, double u, double v, out double x, out double y)
        {
            double topX = q[0, 0] + (q[1, 0] - q[0, 0]) * u, topY = q[0, 1] + (q[1, 1] - q[0, 1]) * u;
            double botX = q[3, 0] + (q[2, 0] - q[3, 0]) * u, botY = q[3, 1] + (q[2, 1] - q[3, 1]) * u;
            x = topX + (botX - topX) * v; y = topY + (botY - topY) * v;
        }
    }
}
