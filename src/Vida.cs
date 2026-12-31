using System;
namespace Motor2D
{
    // Sprint 2: vida idle deterministica, desync por hash do ID.
    // Idle nao mascara acao: modo acao exige ciclo >=2 poses (ver AcaoValida).
    static class Vida
    {
        public static uint Hash(string id) { uint h=2166136261; foreach(char c in id??""){h^=c;h*=16777619;} return h; }
        public static double PeriodoSeg(string id){ return 3.5 + (Hash(id)%1000)/1000.0; } // 3,5..4,5s
        public static double Fase(string id){ return (Hash(id+"#fase")%10000)/10000.0*2*Math.PI; }
        // escala-Y em centipercent: 10000 + 40..60 (0,4..0,6%)
        public static int EscalaYIdle(string id,int quadro,int fps){
            double amp=40+(Hash(id+"#amp")%21);
            double t=quadro/(double)fps;
            return 10000+(int)Math.Round(amp*(0.5-0.5*Math.Cos(2*Math.PI*t/PeriodoSeg(id)+Fase(id))),MidpointRounding.AwayFromZero);
        }
        // micro-rotacao em centigraus, teto +-30 (0,3 grau)
        public static int MicroRotacaoCg(string id,int quadro,int fps){
            double t=quadro/(double)fps;
            return (int)Math.Round(30*Math.Sin(2*Math.PI*t/(PeriodoSeg(id)*1.7)+Fase(id)),MidpointRounding.AwayFromZero);
        }
        // piscada 5 frames ease-in/out, inicio desync por hash; retorna 0..4 ou -1
        public static int PiscadaFrame(string id,int quadro,int fps){
            int ciclo=(int)Math.Round((2.5+(Hash(id+"#pisc")%2500)/1000.0)*fps);
            int pos=(quadro+(int)(Hash(id)%(uint)Math.Max(1,ciclo)))%Math.Max(1,ciclo);
            return pos<5?pos:-1;
        }
        public static double PiscadaAbertura(int frame){ double[] a={1,0.55,0.08,0.55,1}; return frame<0||frame>4?1:a[frame]; }
        // anti-brecha: acao exige >=2 poses de ciclo ou prop/subpeca acima do afim global
        public static bool AcaoValida(int posesCiclo,bool propAcimaAfim){ return posesCiclo>=2||propAcimaAfim; }
    }
    static class Olhos
    {
        // lookAt: desloca so iris/pupila dentro da caixa do olho, preservando
        // pintura original e highlight; mascaraOclusao (aros de oculos) vence.
        // Retorna diff fora da caixa (deve ser 0).
        public static int LookAt(Bitmap img,int cx,int cy,int cw,int ch,int dx,int dy,bool[] mascaraOclusao){
            var orig=(byte[])img.Px.Clone();
            // coleta pixels escuros (iris/pupila) nao-highlight dentro da caixa
            var mover=new System.Collections.Generic.List<int[]>();
            for(int y=cy;y<cy+ch;y++)for(int x=cx;x<cx+cw;x++){int i=img.Idx(x,y);
                int lum=(img.Px[i]+img.Px[i+1]+img.Px[i+2])/3;
                bool highlight=lum>220;
                if(lum<110&&!highlight&&!(mascaraOclusao!=null&&mascaraOclusao[(y-cy)*cw+(x-cx)]))
                    mover.Add(new[]{x,y,img.Px[i],img.Px[i+1],img.Px[i+2],img.Px[i+3]});}
            // limpa origem com cor clara vizinha (esclera pintada, nao chapada nova)
            foreach(var m in mover){int i=img.Idx(m[0],m[1]); img.Px[i]=245;img.Px[i+1]=240;img.Px[i+2]=232;}
            foreach(var m in mover){int nx=Math.Max(cx,Math.Min(cx+cw-1,m[0]+dx)),ny=Math.Max(cy,Math.Min(cy+ch-1,m[1]+dy));
                if(mascaraOclusao!=null&&mascaraOclusao[(ny-cy)*cw+(nx-cx)])continue;
                int i=img.Idx(nx,ny); img.Px[i]=(byte)m[2];img.Px[i+1]=(byte)m[3];img.Px[i+2]=(byte)m[4];img.Px[i+3]=(byte)m[5];}
            int fora=0; for(int y=0;y<img.H;y++)for(int x=0;x<img.W;x++){ if(x>=cx&&x<cx+cw&&y>=cy&&y<cy+ch)continue;
                int i=img.Idx(x,y); for(int c=0;c<4;c++) if(img.Px[i+c]!=orig[i+c])fora++; }
            return fora;
        }
        // piscada: palpebra com textura de pele amostrada + sombra orbital +
        // linha de cilios na cor escura amostrada (nunca #000 procedural).
        public static int Piscada(Bitmap img,int cx,int cy,int cw,int ch,double abertura,byte[] pele,byte[] cilio){
            var orig=(byte[])img.Px.Clone();
            int fechar=(int)Math.Round(ch*(1-abertura));
            for(int y=cy;y<cy+fechar;y++)for(int x=cx;x<cx+cw;x++){int i=img.Idx(x,y);
                int sombra=(y-cy)*18/Math.Max(1,fechar); // orbital suave
                img.Px[i]=(byte)Math.Max(0,pele[0]-sombra);img.Px[i+1]=(byte)Math.Max(0,pele[1]-sombra);img.Px[i+2]=(byte)Math.Max(0,pele[2]-sombra);}
            if(fechar>0&&fechar<=ch){int y=cy+fechar-1;for(int x=cx;x<cx+cw;x++){int i=img.Idx(x,y);
                img.Px[i]=cilio[0];img.Px[i+1]=cilio[1];img.Px[i+2]=cilio[2];}}
            int fora=0; for(int y=0;y<img.H;y++)for(int x=0;x<img.W;x++){ if(x>=cx&&x<cx+cw&&y>=cy&&y<cy+ch)continue;
                int i=img.Idx(x,y); for(int c=0;c<4;c++) if(img.Px[i+c]!=orig[i+c])fora++; }
            return fora;
        }
    }
    static class Luz
    {
        static double Lin(byte v){double s=v/255.0;return s<=0.04045?s/12.92:Math.Pow((s+0.055)/1.055,2.4);}
        static byte Srgb(double l){double s=l<=0.0031308?12.92*l:1.055*Math.Pow(Math.Max(0,l),1/2.4)-0.055;return (byte)Math.Max(0,Math.Min(255,Math.Round(s*255,MidpointRounding.AwayFromZero)));}
        // normal map Sobel da luminancia, suavizado 3x3
        public static double[] NormalSobel(Bitmap img){
            var n=new double[img.W*img.H*3];
            Func<int,int,double> lum=(x,y)=>{x=Math.Max(0,Math.Min(img.W-1,x));y=Math.Max(0,Math.Min(img.H-1,y));int i=img.Idx(x,y);return (img.Px[i]+img.Px[i+1]+img.Px[i+2])/765.0;};
            for(int y=0;y<img.H;y++)for(int x=0;x<img.W;x++){
                double gx=(lum(x+1,y-1)+2*lum(x+1,y)+lum(x+1,y+1))-(lum(x-1,y-1)+2*lum(x-1,y)+lum(x-1,y+1));
                double gy=(lum(x-1,y+1)+2*lum(x,y+1)+lum(x+1,y+1))-(lum(x-1,y-1)+2*lum(x,y-1)+lum(x+1,y-1));
                double nx=-gx*2,ny=-gy*2,nz=1,len=Math.Sqrt(nx*nx+ny*ny+nz*nz);int o=(y*img.W+x)*3;
                n[o]=nx/len;n[o+1]=ny/len;n[o+2]=nz/len;}
            return n;
        }
        // point light quente, falloff 1/(1+d^2), soma em RGB linear, modulada por normal
        public static void PointLight(Bitmap img,double[] normal,int lx,int ly,double raio,double intensidade,byte[] cor){
            for(int y=0;y<img.H;y++)for(int x=0;x<img.W;x++){int i=img.Idx(x,y);if(img.Px[i+3]==0)continue;
                double dx=(x-lx)/raio,dy=(y-ly)/raio,d2=dx*dx+dy*dy;
                double fall=1.0/(1.0+d2);
                int o=(y*img.W+x)*3; double ndl=Math.Max(0,normal[o]*(-dx)+normal[o+1]*(-dy)+normal[o+2]*0.8);
                double k=intensidade*fall*(0.35+0.65*ndl);
                for(int c=0;c<3;c++) img.Px[i+c]=Srgb(Lin(img.Px[i+c])+Lin(cor[c])*k);}
        }
        // noite por camada: day-for-night azul-ardosia sem clamp global;
        // mascaraJanela (true=vao externo) escurece mais so no vao.
        public static void NoiteCamada(Bitmap img,bool[] mascaraJanela){
            for(int y=0;y<img.H;y++)for(int x=0;x<img.W;x++){int i=img.Idx(x,y);if(img.Px[i+3]==0)continue;
                bool janela=mascaraJanela!=null&&mascaraJanela[y*img.W+x];
                double f=janela?0.22:0.55;
                img.Px[i]=Srgb(Lin(img.Px[i])*f*0.75);
                img.Px[i+1]=Srgb(Lin(img.Px[i+1])*f*0.85);
                img.Px[i+2]=Srgb(Lin(img.Px[i+2])*f*1.15);}
        }
    }
}
