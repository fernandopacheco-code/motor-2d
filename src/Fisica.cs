using System;
using System.Collections.Generic;
namespace Motor2D
{
    // Sprint 1 (fechamento): PropFisico deterministico cross-plataforma.
    // Integrador de sub-passo FIXO 1200 Hz (divide 24/25/30/40/48/50/60/100/120 fps),
    // loop 100% inteiro/ponto fixo: posicao em milesimos de px (1 m = 1000 px,
    // logo milesimo de px = micrometro), velocidade em milesimos de px/s,
    // tempo em ticks de 1/1200 s. Nenhum float dentro do loop: os doubles
    // publicos sao so a vista de entrada/saida, sincronizada fora do tick.
    // Posicao interna escalada x1200 pra integracao exata sem perda por tick.
    sealed class PropFisico
    {
        public double X, Y;          // metros, Y altura acima do chao (vista)
        public double Vx, Vy;        // m/s (vista)
        public double Raio = 0.03, Restituicao = 0.45, Atrito = 0.82;
        public double RotacaoGraus, VelAngular;
        public double ParedeX = double.PositiveInfinity; // vaso/parede: para atras dela
        public int Quiques;
        public bool Parado;

        public const int Hz = 1200;
        long xEsc, yEsc;             // milesimos de px x Hz
        long vx, vy;                 // milesimos de px/s
        long rotEsc;                 // miligraus x Hz
        long velAng;                 // miligraus/s
        long raio, parede;
        int restituicaoMil, atritoMil;
        bool iniciado;

        static long ParaMilliPx(double metros) { return (long)Math.Round(metros * 1000000.0); }

        void Iniciar()
        {
            if (iniciado) return;
            iniciado = true;
            xEsc = ParaMilliPx(X) * Hz;
            yEsc = ParaMilliPx(Y) * Hz;
            vx = ParaMilliPx(Vx);
            vy = ParaMilliPx(Vy);
            rotEsc = (long)Math.Round(RotacaoGraus * 1000.0) * Hz;
            velAng = (long)Math.Round(VelAngular * 1000.0);
            raio = Math.Max(1, ParaMilliPx(Raio));
            parede = double.IsPositiveInfinity(ParedeX) ? long.MaxValue / 4 : ParaMilliPx(ParedeX) * Hz;
            restituicaoMil = (int)Math.Round(Restituicao * 1000.0);
            atritoMil = (int)Math.Round(Atrito * 1000.0);
        }

        void Sincronizar()
        {
            X = xEsc / (double)Hz / 1000000.0;
            Y = yEsc / (double)Hz / 1000000.0;
            Vx = vx / 1000000.0;
            Vy = vy / 1000000.0;
            RotacaoGraus = rotEsc / (double)Hz / 1000.0;
            VelAngular = velAng / 1000.0;
        }

        void RolarSemDeslizar()
        {
            // velAngular (miligraus/s) = vx/raio rad/s em miligraus, inteiro
            velAng = vx * 57296L / Math.Max(5000L, raio);
        }

        public void PassoTick()
        {
            Iniciar();
            if (Parado) return;
            vy -= 9810000L / Hz;             // gravidade 9,81 m/s2 em milesimos de px/s por tick (exato: 8175)
            xEsc += vx;                      // posicao escalada: += velocidade por tick de 1/Hz s
            yEsc += vy;
            rotEsc += velAng;
            long chao = raio * Hz;
            if (yEsc <= chao && vy < 0)
            {
                yEsc = chao; Quiques++;
                vy = -vy * restituicaoMil / 1000L;
                vx = vx * atritoMil / 1000L;
                RolarSemDeslizar();
                if (Math.Abs(vy) < 350000L) vy = 0; // 0,35 m/s: para de quicar, rola
            }
            if (yEsc <= chao + 1000L * Hz && vy == 0)
            {
                // atrito de rolagem: 0,35^(1/1200) ~= 999125/1000000 por tick, inteiro
                vx = vx * 999125L / 1000000L;
                RolarSemDeslizar();
                if (Math.Abs(vx) < 20000L) { vx = 0; velAng = 0; Parado = true; } // 0,02 m/s
            }
            if (xEsc >= parede)
            {
                xEsc = parede; vx = 0; velAng = 0;
                if (yEsc <= chao + 1000L * Hz) Parado = true;
            }
        }

        public static List<double[]> Simular(PropFisico p, int quadros, int fps)
        {
            if (fps <= 0 || Hz % fps != 0)
                throw new ArgumentException("fps " + fps + " nao divide o sub-passo fixo de " + Hz + " Hz (use divisor de 1200: 24/25/30/40/48/50/60/100/120)");
            var traj = new List<double[]>();
            int passosPorQuadro = Hz / fps;
            for (int f = 0; f < quadros; f++)
            {
                for (int s = 0; s < passosPorQuadro; s++) p.PassoTick();
                p.Sincronizar();
                traj.Add(new[] { p.X, p.Y, p.RotacaoGraus });
            }
            return traj;
        }

        public static string HashTrajetoria(List<double[]> t)
        {
            long h = 1469598103934665603L;
            foreach (var q in t) foreach (var v in q)
            { long bits = (long)Math.Round(v * 1000000.0); h = (h ^ bits) * 1099511628211L; }
            return h.ToString("x16");
        }
    }
}
