using System;
namespace Motor2D
{
    // Sprint M1 (2026-12-31): qualidade de composicao e contato.
    // Regra de arquitetura: o motor transforma/mascara/ilumina arte real;
    // nao desenha anatomia nem pedaco de objeto com primitiva geometrica.
    // - Amostragem premultiplicada de ponta a ponta (sem des-premultiplicar
    //   no meio: o "over" consome cor*alfa direto, franja clara de pixel
    //   transparente/branco nao vaza pra borda).
    // - Sombra de contato ancorada na linha inferior real dos pixels
    //   opacos de apoio; deslocamento/densidade so mudam com altura > 0.
    // - Detector numerico pra prancha-qa: halo claro na borda alfa e
    //   sombra desconectada com altura == 0 viram defeito (saida 3).
    static class QualidadeM1
    {
        // Linha de contato no espaco mestre-tela: base real da caixa opaca
        // projetada a partir do pivo de chao (wyChao ja inclui alturaTela).
        public static double LinhaContato(PoseInfo info, double wyChao, double escZY)
        {
            return wyChao + ((info.ApoioMaxY > 0 ? info.ApoioMaxY : info.CaixaMaxY) + 1 - info.PivoY) * escZY / 100.0;
        }
        public static double CentroContatoX(PoseInfo info, double wx, double escZX, bool esp)
        {
            double c = (((info.ApoioMaxX > 0 ? info.ApoioMinX : info.CaixaMinX) + (info.ApoioMaxX > 0 ? info.ApoioMaxX : info.CaixaMaxX) + 1) / 2.0 - info.PivoX) * escZX / 100.0;
            return wx + (esp ? -c : c);
        }
        // Deslocamento lateral da sombra: 0 no contato (altura 0), cresce
        // com a altura (luz inclinada), teto de 40% da altura.
        public static double DeslocamentoSombraX(int altura)
        {
            return altura <= 0 ? 0 : Math.Min(altura * 0.10, 36.0);
        }
        // Densidade permil: 1000 no contato, cai com a altura relativa.
        public static int DensidadeSombraPermil(int altura, double alturaRender)
        {
            if (altura <= 0 || alturaRender <= 1) return 1000;
            int queda = (int)(altura * 1000.0 / (alturaRender * 0.9));
            return Math.Max(150, 1000 - queda);
        }
        // Sombra desconectada: com altura 0, o centro da elipse de contato
        // tem de estar na linha de contato (tolerancia 2px). Com altura > 0
        // o deslocamento e legitimo e nao acusa.
        public static bool SombraDesconectada(double sombraCy, double linhaContato, int altura)
        {
            return altura == 0 && Math.Abs(sombraCy - linhaContato) > 2.0;
        }
        // Halo/franja clara: pixel semi-transparente claro (lum >= 190)
        // encostado em pixel opaco bem mais escuro (lum <= 140). E a
        // assinatura do recorte com fundo claro vazando na borda; sobre
        // fundo escuro vira contorno de adesivo. Retorna contagem e razao
        // sobre os pixels opacos.
        public static int MedirHaloClaro(Bitmap img, out int opacos, out double razao)
        {
            opacos = 0; int halo = 0;
            Func<int, int, int> lum = (x, y) =>
            {
                int i = img.Idx(x, y);
                return (img.Px[i] * 299 + img.Px[i + 1] * 587 + img.Px[i + 2] * 114) / 1000;
            };
            for (int y = 0; y < img.H; y++)
                for (int x = 0; x < img.W; x++)
                {
                    int i = img.Idx(x, y);
                    int a = img.Px[i + 3];
                    if (a >= 250) { opacos++; continue; }
                    if (a < 10 || a > 210 || lum(x, y) < 190) continue;
                    bool vizinhoEscuro = false;
                    int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };
                    for (int k = 0; k < 4 && !vizinhoEscuro; k++)
                    {
                        int nx = x + dx[k], ny = y + dy[k];
                        if (nx < 0 || ny < 0 || nx >= img.W || ny >= img.H) continue;
                        int ni = img.Idx(nx, ny);
                        if (img.Px[ni + 3] >= 250 && lum(nx, ny) <= 140) vizinhoEscuro = true;
                    }
                    if (vizinhoEscuro) halo++;
                }
            razao = opacos > 0 ? (double)halo / opacos : 0;
            return halo;
        }
        // Limiar do detector: halo relevante = pelo menos 24px E mais de
        // 0,4% dos opacos (highlight legitimo de borda nao reprova sozinho).
        public static bool HaloReprova(int halo, double razao)
        {
            return halo >= 24 && razao > 0.004;
        }
    }
}
