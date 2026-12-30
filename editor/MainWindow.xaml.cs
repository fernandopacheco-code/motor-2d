using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Motor2D;
using Bmp = Motor2D.Bitmap;

namespace Motor2DEditor
{
    public partial class MainWindow : Window
    {
        const int PrevW = 576, PrevH = 1024;

        Episodio _ep;
        string _mdPath;
        string _titulo = "# Episodio Motor 2D";
        int _cenaIdx;
        int _frame;
        bool _dirty;
        bool _atualizando;
        bool _tocando;
        DispatcherTimer _timer;

        bool _arrastando;
        double _grabDx, _grabDy;
        int _dragX, _dragY;

        public MainWindow()
        {
            InitializeComponent();
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(41) };
            _timer.Tick += (s, e) => AvancarQuadro();
            Loaded += (s, e) =>
            {
                string padrao = ProjetoPadrao();
                if (padrao != null) CarregarProjeto(padrao);
                else Log("Nenhum projeto padrao encontrado. Use Abrir projeto para escolher um episodio.md.");
            };
        }

        // ---------- projeto ----------

        static string ProjetoPadrao()
        {
            var candidatos = new List<string>();
            try
            {
                string raiz = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", ".."));
                candidatos.Add(Path.Combine(raiz, "cena-real-2", "projeto", "episodio.md"));
                candidatos.Add(Path.Combine(raiz, "cena-real", "projeto", "episodio.md"));
            }
            catch { }
            candidatos.Add(@"E:\Motor2D\cena-real-2\projeto\episodio.md");
            candidatos.Add(@"E:\Motor2D\cena-real\projeto\episodio.md");
            foreach (string c in candidatos) if (File.Exists(c)) return c;
            return null;
        }

        void CarregarProjeto(string path)
        {
            try
            {
                _mdPath = path;
                string[] linhas = File.ReadAllLines(path);
                _titulo = linhas.Length > 0 && linhas[0].StartsWith("#") ? linhas[0] : "# Episodio Motor 2D";
                _ep = Carregador.Carregar(path);
                _cenaIdx = 0; _frame = 0; _dirty = false;
                TxtProjeto.Text = path;
                foreach (string a in _ep.Avisos) Log("aviso: " + a);
                foreach (string e in _ep.Erros) Log("ERRO: " + e);
                Log(_ep.Erros.Count == 0 ? "Projeto carregado e conferido: OK." : "Projeto carregado com erros de conferencia (veja acima).");
                PreencherCenas();
                SelecionarCena(0);
            }
            catch (Exception ex) { Log("Falha ao carregar: " + ex.Message); }
        }

        Cena CenaAtual() { return _ep != null && _ep.Cenas.Count > 0 ? _ep.Cenas[_cenaIdx] : null; }

        Trilha TrilhaSel()
        {
            var cena = CenaAtual(); if (cena == null) return null;
            string nome = LstPersonagens.SelectedItem as string;
            if (nome == null) return null;
            return cena.Trilhas.Find(t => t.Personagem == nome);
        }

        void PreencherCenas()
        {
            _atualizando = true;
            CmbCena.Items.Clear();
            foreach (var c in _ep.Cenas) CmbCena.Items.Add("Cena " + c.Numero + " (" + c.Duracao + "q)");
            if (CmbCena.Items.Count > 0) CmbCena.SelectedIndex = 0;
            _atualizando = false;
        }

        void SelecionarCena(int idx)
        {
            if (_ep == null || idx < 0 || idx >= _ep.Cenas.Count) return;
            _cenaIdx = idx; _frame = 0;
            var cena = CenaAtual();
            _atualizando = true;
            SldQuadro.Minimum = 0; SldQuadro.Maximum = Math.Max(0, cena.Duracao - 1); SldQuadro.Value = 0;
            _atualizando = false;
            LstPersonagens.Items.Clear();
            foreach (var tr in cena.Trilhas) LstPersonagens.Items.Add(tr.Personagem);
            if (LstPersonagens.Items.Count > 0) LstPersonagens.SelectedIndex = 0;
            LblStatus.Text = "Cena " + cena.Numero + " · " + cena.Duracao + " quadros · " + _ep.Fps + " fps" + (_dirty ? " · alteracoes nao salvas" : "");
            AtualizarPrevia();
        }

        // ---------- previa ----------

        void EstadoEm(Trilha tr, int f, out string pose, out int x, out int y, out int escX, out int escY, out int rot, out bool esp)
        {
            var cena = CenaAtual();
            // PoseEm, nao PoseEfetiva: arrastar durante a fala nao pode gravar a
            // pose de boca no marco (C10)
            pose = Avaliador.PoseEm(tr, f);
            Avaliador.TransformEm(tr, f, cena.Exposicao == "twos", out x, out y, out escX, out escY, out rot, out esp);
        }

        void AtualizarPrevia()
        {
            if (_ep == null || CenaAtual() == null) return;
            try
            {
                Bmp bmp = Compositor.RenderCena(_ep, _cenaIdx, _frame, PrevW, PrevH);
                ImgPreview.Source = ParaWpf(bmp);
            }
            catch (Exception ex) { Log("Previa falhou: " + ex.Message); }
            LblQuadro.Text = "quadro " + _frame + " / " + (CenaAtual().Duracao - 1);
            AtualizarSelecao();
        }

        static BitmapSource ParaWpf(Bmp b)
        {
            var px = new byte[b.Px.Length];
            for (int i = 0; i < b.Px.Length; i += 4)
            {
                px[i] = b.Px[i + 2]; px[i + 1] = b.Px[i + 1]; px[i + 2] = b.Px[i]; px[i + 3] = b.Px[i + 3];
            }
            var src = BitmapSource.Create(b.W, b.H, 96, 96, PixelFormats.Bgra32, null, px, b.W * 4);
            src.Freeze();
            return src;
        }

        // conversao entre coordenadas: tela (host) <-> mestre (QuadroW x QuadroH)
        bool HostParaMestre(Point p, out double mx, out double my)
        {
            double hw = PreviewHost.ActualWidth, hh = PreviewHost.ActualHeight;
            mx = my = 0;
            if (hw < 10 || hh < 10) return false;
            double aspecto = (double)PrevW / PrevH;
            double cw, ch, ox, oy;
            if (hw / hh > aspecto) { ch = hh; cw = hh * aspecto; ox = (hw - cw) / 2; oy = 0; }
            else { cw = hw; ch = hw / aspecto; ox = 0; oy = (hh - ch) / 2; }
            if (p.X < ox || p.X > ox + cw || p.Y < oy || p.Y > oy + ch) return false;
            mx = (p.X - ox) / cw * _ep.QuadroW;
            my = (p.Y - oy) / ch * _ep.QuadroH;
            // desfaz a janela da camera no quadro atual (pan + zoom, animados ou nao)
            var c = CenaAtual(); int zoom = Avaliador.ZoomEm(c, _frame);
            mx = mx * 1000.0 / zoom + Avaliador.CamX(c, _frame);
            my = my * 1000.0 / zoom + Avaliador.CamY(c, _frame);
            return true;
        }

        void MestreParaHost(double mx, double my, out double hx, out double hy)
        {
            double hw = PreviewHost.ActualWidth, hh = PreviewHost.ActualHeight;
            double aspecto = (double)PrevW / PrevH;
            double cw, ch, ox, oy;
            if (hw / hh > aspecto) { ch = hh; cw = hh * aspecto; ox = (hw - cw) / 2; oy = 0; }
            else { cw = hw; ch = hw / aspecto; ox = 0; oy = (hh - ch) / 2; }
            // aplica a janela da camera no quadro atual (pan + zoom, animados ou nao)
            var c = CenaAtual(); int zoom = Avaliador.ZoomEm(c, _frame);
            mx = (mx - Avaliador.CamX(c, _frame)) * zoom / 1000.0;
            my = (my - Avaliador.CamY(c, _frame)) * zoom / 1000.0;
            hx = ox + mx / _ep.QuadroW * cw;
            hy = oy + my / _ep.QuadroH * ch;
        }

        void AtualizarSelecao()
        {
            var tr = TrilhaSel();
            if (tr == null || _ep == null) { RctSel.Visibility = Visibility.Hidden; LinPivoH.Visibility = Visibility.Hidden; LinPivoV.Visibility = Visibility.Hidden; return; }
            string pose; int x, y, escX, escY, rot; bool esp;
            EstadoEm(tr, _frame, out pose, out x, out y, out escX, out escY, out rot, out esp);
            if (_arrastando) { x = _dragX; y = _dragY; }
            PoseInfo info;
            if (pose == null || !_ep.Poses.TryGetValue(pose, out info) || info.Img == null)
            { RctSel.Visibility = Visibility.Hidden; LinPivoH.Visibility = Visibility.Hidden; LinPivoV.Visibility = Visibility.Hidden; return; }
            double x0 = x - info.PivoX * escX / 1000.0, y0 = y - info.PivoY * escY / 1000.0;
            double w = info.Img.W * escX / 1000.0, h = info.Img.H * escY / 1000.0;
            double hx0, hy0, hx1, hy1, hpx, hpy;
            MestreParaHost(x0, y0, out hx0, out hy0);
            MestreParaHost(x0 + w, y0 + h, out hx1, out hy1);
            MestreParaHost(x, y, out hpx, out hpy);
            Canvas.SetLeft(RctSel, hx0); Canvas.SetTop(RctSel, hy0);
            RctSel.Width = Math.Max(2, hx1 - hx0); RctSel.Height = Math.Max(2, hy1 - hy0);
            RctSel.Visibility = Visibility.Visible;
            LinPivoH.X1 = hpx - 14; LinPivoH.X2 = hpx + 14; LinPivoH.Y1 = hpy; LinPivoH.Y2 = hpy;
            LinPivoV.X1 = hpx; LinPivoV.X2 = hpx; LinPivoV.Y1 = hpy - 14; LinPivoV.Y2 = hpy + 14;
            LinPivoH.Visibility = Visibility.Visible; LinPivoV.Visibility = Visibility.Visible;
        }

        // ---------- arrastar o personagem ----------

        void Preview_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var tr = TrilhaSel(); if (tr == null) return;
            double mx, my;
            if (!HostParaMestre(e.GetPosition(PreviewHost), out mx, out my)) return;
            string pose; int x, y, escX, escY, rot; bool esp;
            EstadoEm(tr, _frame, out pose, out x, out y, out escX, out escY, out rot, out esp);
            _arrastando = true;
            _grabDx = mx - x; _grabDy = my - y;
            _dragX = x; _dragY = y;
            PreviewHost.CaptureMouse();
        }

        void Preview_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_arrastando) return;
            double mx, my;
            if (!HostParaMestre(e.GetPosition(PreviewHost), out mx, out my)) return;
            _dragX = (int)Math.Round(mx - _grabDx);
            _dragY = (int)Math.Round(my - _grabDy);
            AtualizarSelecao();
        }

        void Preview_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_arrastando) return;
            _arrastando = false;
            PreviewHost.ReleaseMouseCapture();
            var tr = TrilhaSel(); if (tr == null) return;
            string pose; int x, y, escX, escY, rot; bool esp;
            EstadoEm(tr, _frame, out pose, out x, out y, out escX, out escY, out rot, out esp);
            int f = QuadroEditavel();
            var ch = UpsertChave(tr, f);
            PreencherChave(ch, pose, _dragX, _dragY, escX, escY, rot, esp);
            MarcarSujo();
            PreencherMarcos();
            AtualizarPrevia();
            Log("Marco no quadro " + f + "q: " + tr.Personagem + " em " + _dragX + " " + _dragY + "." + (f != _frame ? " (quadro impar em twos arredondado pro par)" : ""));
        }

        ChaveTrilha UpsertChave(Trilha tr, int f)
        {
            var ch = tr.Chaves.Find(c => c.Quadro == f);
            if (ch == null)
            {
                ch = new ChaveTrilha { Quadro = f };
                tr.Chaves.Add(ch);
                tr.Chaves.Sort((a, b) => a.Quadro.CompareTo(b.Quadro));
            }
            return ch;
        }

        static void PreencherChave(ChaveTrilha ch, string pose, int x, int y, int escX, int escY, int rot, bool esp)
        {
            ch.Pose = pose;
            ch.TemPos = true; ch.X = x; ch.Y = y;
            ch.TemEscalaX = true; ch.EscalaX = escX;
            ch.TemEscalaY = true; ch.EscalaY = escY;
            ch.TemRotacao = true; ch.Rotacao = rot;
            ch.TemEspelho = true; ch.Espelho = esp;
            if (ch.Easing == null) ch.Easing = "corte";
        }

        // ---------- transporte ----------

        void AvancarQuadro()
        {
            var cena = CenaAtual(); if (cena == null) return;
            _frame = _frame + 1 >= cena.Duracao ? 0 : _frame + 1;
            _atualizando = true; SldQuadro.Value = _frame; _atualizando = false;
            AtualizarPrevia();
        }

        void BtnPlay_Click(object sender, RoutedEventArgs e)
        {
            _tocando = !_tocando;
            if (_tocando) { _timer.Start(); BtnPlay.Content = "⏸ Pausar"; }
            else { _timer.Stop(); BtnPlay.Content = "▶ Tocar"; }
        }

        void SldQuadro_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_atualizando || _ep == null) return;
            _frame = (int)Math.Round(SldQuadro.Value);
            AtualizarPrevia();
        }

        // ---------- listas e campos ----------

        void CmbCena_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_atualizando) return;
            SelecionarCena(CmbCena.SelectedIndex);
        }

        void LstPersonagens_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            PreencherPoses();
            PreencherMarcos();
            AtualizarPosePainel();
            AtualizarPrevia();
        }

        void PreencherPoses()
        {
            LstPoses.Items.Clear();
            string nome = LstPersonagens.SelectedItem as string;
            if (nome == null || _ep == null) return;
            foreach (var kv in _ep.Acervo)
                if (kv.Key.StartsWith(nome + ":")) LstPoses.Items.Add(kv.Key);
        }

        void LstPoses_SelectionChanged(object sender, SelectionChangedEventArgs e) { AtualizarPosePainel(); }

        string PosePainel()
        {
            string sel = LstPoses.SelectedItem as string;
            if (sel != null) return sel;
            var tr = TrilhaSel(); if (tr == null) return null;
            string pose; int x, y, escX, escY, rot; bool esp;
            EstadoEm(tr, _frame, out pose, out x, out y, out escX, out escY, out rot, out esp);
            return pose;
        }

        void AtualizarPosePainel()
        {
            string pose = PosePainel();
            PoseInfo info;
            if (pose == null || _ep == null || !_ep.Poses.TryGetValue(pose, out info))
            { ImgPose.Source = null; LblPivo.Text = ""; return; }
            try
            {
                string abs = Path.Combine(_ep.Diretorio, info.Arquivo.Replace('/', Path.DirectorySeparatorChar));
                var img = new BitmapImage();
                img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad; img.UriSource = new Uri(abs); img.EndInit();
                img.Freeze();
                ImgPose.Source = img;
            }
            catch { ImgPose.Source = null; }
            LblPivo.Text = pose + " — pivô atual: " + info.PivoX + ", " + info.PivoY + " (imagem " + (info.Img != null ? info.Img.W + "x" + info.Img.H : "?") + ")";
        }

        void ImgPose_MouseDown(object sender, MouseButtonEventArgs e)
        {
            string pose = PosePainel();
            PoseInfo info;
            if (pose == null || _ep == null || !_ep.Poses.TryGetValue(pose, out info) || info.Img == null) return;
            Point p = e.GetPosition(ImgPose);
            double ew = ImgPose.ActualWidth, eh = ImgPose.ActualHeight;
            double aspecto = (double)info.Img.W / info.Img.H;
            double cw, ch, ox, oy;
            if (ew / eh > aspecto) { ch = eh; cw = eh * aspecto; ox = (ew - cw) / 2; oy = 0; }
            else { cw = ew; ch = ew / aspecto; ox = 0; oy = (eh - ch) / 2; }
            if (p.X < ox || p.X > ox + cw || p.Y < oy || p.Y > oy + ch) return;
            int px = (int)Math.Round((p.X - ox) / cw * info.Img.W);
            int py = (int)Math.Round((p.Y - oy) / ch * info.Img.H);
            px = Math.Max(0, Math.Min(info.Img.W - 1, px));
            py = Math.Max(0, Math.Min(info.Img.H - 1, py));
            string personagem = pose.Substring(0, pose.IndexOf(':'));
            try
            {
                bool ehObjeto = _ep.Objetos.Contains(personagem) && !_ep.Elenco.Contains(personagem);
                Serializador.AplicarPivo(_ep.Diretorio, personagem, pose, px, py, ehObjeto);
                info.PivoX = px; info.PivoY = py;
                LblPivo.Text = pose + " — pivô atual: " + px + ", " + py + " (salvo no arquivo de poses)";
                Log("Pivô de " + pose + " marcado em " + px + ", " + py + " e salvo.");
                AtualizarPrevia();
            }
            catch (Exception ex) { Log("Falha ao salvar o pivô: " + ex.Message); }
        }

        void PreencherMarcos()
        {
            LstMarcos.Items.Clear();
            var tr = TrilhaSel(); if (tr == null) return;
            foreach (var ch in tr.Chaves) LstMarcos.Items.Add(DescreveChave(ch));
        }

        static string DescreveChave(ChaveTrilha ch)
        {
            var partes = new List<string>();
            if (ch.Pose != null) partes.Add(ch.Pose);
            if (ch.TemPos) partes.Add("em " + ch.X + " " + ch.Y);
            if (ch.TemEscalaX && ch.TemEscalaY) partes.Add(ch.EscalaX == ch.EscalaY ? "escala " + Texto.FormatarEscala(ch.EscalaX) : "escala " + Texto.FormatarEscala(ch.EscalaX) + " " + Texto.FormatarEscala(ch.EscalaY));
            else if (ch.TemEscalaX) partes.Add("escala-x " + Texto.FormatarEscala(ch.EscalaX));
            else if (ch.TemEscalaY) partes.Add("escala-y " + Texto.FormatarEscala(ch.EscalaY));
            if (ch.TemRotacao) partes.Add("rotacao " + Texto.FormatarRotacao(ch.Rotacao));
            if (ch.TemEspelho) partes.Add(ch.Espelho ? "espelho sim" : "espelho nao");
            if (ch.Easing != null) partes.Add(ch.Easing);
            return ch.Quadro + "q — " + string.Join(" · ", partes);
        }

        void LstMarcos_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var tr = TrilhaSel(); if (tr == null) return;
            int i = LstMarcos.SelectedIndex;
            if (i < 0 || i >= tr.Chaves.Count) return;
            var ch = tr.Chaves[i];
            _frame = ch.Quadro;
            _atualizando = true; SldQuadro.Value = _frame; _atualizando = false;
            TxtQ.Text = ch.Quadro.ToString();
            TxtX.Text = ch.TemPos ? ch.X.ToString() : "";
            TxtY.Text = ch.TemPos ? ch.Y.ToString() : "";
            TxtEsc.Text = ch.TemEscalaX && ch.TemEscalaY ? (ch.EscalaX == ch.EscalaY ? Texto.FormatarEscala(ch.EscalaX) : Texto.FormatarEscala(ch.EscalaX) + " " + Texto.FormatarEscala(ch.EscalaY)) : "";
            TxtRot.Text = ch.TemRotacao ? Texto.FormatarRotacao(ch.Rotacao) : "";
            AtualizarPrevia();
        }

        void BtnUsarPose_Click(object sender, RoutedEventArgs e)
        {
            var tr = TrilhaSel();
            string pose = LstPoses.SelectedItem as string;
            if (tr == null || pose == null) { Log("Escolha o personagem e a pose primeiro."); return; }
            string p0; int x, y, escX, escY, rot; bool esp;
            EstadoEm(tr, _frame, out p0, out x, out y, out escX, out escY, out rot, out esp);
            int f = QuadroEditavel();
            var ch = UpsertChave(tr, f);
            PreencherChave(ch, pose, x, y, escX, escY, rot, esp);
            MarcarSujo(); PreencherMarcos(); AtualizarPrevia();
            Log("Pose " + pose + " aplicada no quadro " + f + "q." + (f != _frame ? " (quadro impar em twos arredondado pro par)" : ""));
        }

        void BtnAplicarMarco_Click(object sender, RoutedEventArgs e)
        {
            var tr = TrilhaSel(); if (tr == null) return;
            int i = LstMarcos.SelectedIndex;
            if (i < 0 || i >= tr.Chaves.Count) { Log("Escolha um marco na lista primeiro."); return; }
            var ch = tr.Chaves[i];
            int v;
            if (int.TryParse(TxtQ.Text, out v))
            {
                var cena = CenaAtual();
                if (cena != null && cena.Exposicao == "twos" && v % 2 != 0)
                { Log("Quadro " + v + "q e impar em twos; arredondado pra " + (v - 1) + "q."); v -= 1; }
                ch.Quadro = v;
            }
            if (int.TryParse(TxtX.Text, out v)) { ch.TemPos = true; ch.X = v; }
            if (int.TryParse(TxtY.Text, out v)) { ch.TemPos = true; ch.Y = v; }
            var partesEsc = TxtEsc.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int ve;
            if (partesEsc.Length >= 1 && Texto.EscalaCenti(partesEsc[0], out ve))
            {
                ch.TemEscalaX = true; ch.EscalaX = ve;
                ch.TemEscalaY = true; ch.EscalaY = partesEsc.Length >= 2 && Texto.EscalaCenti(partesEsc[1], out ve) ? ve : ch.EscalaX;
            }
            int vr;
            if (Texto.RotacaoCentigraus(TxtRot.Text.Trim(), out vr)) { ch.TemRotacao = true; ch.Rotacao = vr; }
            string pose = LstPoses.SelectedItem as string;
            if (pose != null) ch.Pose = pose;
            if (ch.Easing == null) ch.Easing = "corte";
            tr.Chaves.Sort((a, b) => a.Quadro.CompareTo(b.Quadro));
            MarcarSujo(); PreencherMarcos(); AtualizarPrevia();
            Log("Marco atualizado: " + DescreveChave(ch));
        }

        void BtnExcluirMarco_Click(object sender, RoutedEventArgs e)
        {
            var tr = TrilhaSel(); if (tr == null) return;
            int i = LstMarcos.SelectedIndex;
            if (i < 0 || i >= tr.Chaves.Count) { Log("Escolha um marco na lista primeiro."); return; }
            if (tr.Chaves.Count <= 1) { Log("A trilha precisa de pelo menos um marco."); return; }
            var ch = tr.Chaves[i];
            tr.Chaves.RemoveAt(i);
            MarcarSujo(); PreencherMarcos(); AtualizarPrevia();
            Log("Marco removido: " + ch.Quadro + "q.");
        }

        // ---------- botoes principais ----------

        void BtnAbrir_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Roteiro do episodio|episodio.md|Markdown|*.md", Title = "Abrir episodio.md" };
            if (dlg.ShowDialog() == true) CarregarProjeto(dlg.FileName);
        }

        // em twos, marco so nasce em quadro par (chave impar quebra a conferencia)
        int QuadroEditavel()
        {
            var cena = CenaAtual();
            if (cena != null && cena.Exposicao == "twos" && _frame % 2 != 0) return _frame - 1;
            return _frame;
        }

        // Salvar reescreve o roteiro a partir do modelo (comentarios e macros nao
        // sobrevivem): nunca por cima de roteiro com erros de conferencia, e a
        // copia anterior ganha timestamp pra nao ser sobrescrita no proximo save.
        bool SalvarSeSujo()
        {
            if (_ep == null) return false;
            if (!_dirty) return true;
            if (_ep.Erros.Count > 0)
            {
                Log("Nao salvo: roteiro com " + _ep.Erros.Count + " erro(s) de conferencia. Corrija o episodio.md antes de salvar pelo editor, senao linhas com erro somem na reescrita.");
                return false;
            }
            string bak = _mdPath + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak";
            if (File.Exists(bak)) bak = _mdPath + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".bak";
            try { File.Copy(_mdPath, bak, false); } catch { }
            File.WriteAllText(_mdPath, Serializador.Escrever(_ep, _titulo));
            _dirty = false;
            LblStatus.Text = "Roteiro salvo (copia anterior em " + Path.GetFileName(bak) + ").";
            Log("Roteiro salvo em " + _mdPath + " (copia anterior: " + bak + ")");
            return true;
        }

        // Conferir/Renderizar leem o arquivo em disco: com alteracoes nao salvas,
        // pergunta antes em vez de salvar sozinho. Devolve false se o usuario cancelar
        // ou se o salvamento for recusado.
        bool PrepararArquivo(string acao)
        {
            if (!_dirty) return true;
            var r = MessageBox.Show(
                "Ha alteracoes nao salvas. Salvar antes de " + acao + "?\n\nSim: salva e continua. Nao: " + acao + " o arquivo em disco, sem as alteracoes. Cancelar: nao faz nada.",
                "Alteracoes nao salvas", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) { Log(acao + " cancelado; alteracoes continuam nao salvas."); return false; }
            if (r == MessageBoxResult.Yes) return SalvarSeSujo();
            Log("Atencao: " + acao + " o arquivo em disco; as alteracoes nao salvas ficaram de fora.");
            return true;
        }

        void BtnSalvar_Click(object sender, RoutedEventArgs e)
        {
            if (_ep == null) return;
            if (!_dirty) { Log("Nada para salvar."); return; }
            SalvarSeSujo();
        }

        void BtnConferir_Click(object sender, RoutedEventArgs e)
        {
            if (_ep == null) return;
            if (!PrepararArquivo("conferir")) return;
            var ep2 = Carregador.Carregar(_mdPath);
            foreach (string a in ep2.Avisos) Log("aviso: " + a);
            foreach (string er in ep2.Erros) Log("ERRO: " + er);
            Log(ep2.Erros.Count == 0 ? "CONFERENCIA_OK — o motor aceita o roteiro." : "CONFERENCIA_FALHOU — " + ep2.Erros.Count + " erro(s).");
        }

        async void BtnRenderizar_Click(object sender, RoutedEventArgs e)
        {
            if (_ep == null) return;
            if (!PrepararArquivo("renderizar")) return;
            string cli = AcharCli();
            if (cli == null) { Log("Não achei o motor (Motor2D.exe) em ..\\app nem em E:\\Motor2D\\app."); return; }
            string saida = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(_mdPath)), "saida");
            BtnRenderizar.IsEnabled = false; BtnConferir.IsEnabled = false;
            Log("Renderizando para " + saida + " …");
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = cli,
                    Arguments = "render \"" + _mdPath + "\" --saida \"" + saida + "\" --largura 1080 --altura 1920 --crf 18",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                if (Directory.Exists(@"E:\Motor2D\.dotnet")) psi.Environment["DOTNET_ROOT"] = @"E:\Motor2D\.dotnet";
                int codigo = await Task.Run(() =>
                {
                    using (var proc = Process.Start(psi))
                    {
                        string linha;
                        var leitor = proc.StandardOutput;
                        var t = Task.Run(() =>
                        {
                            string l;
                            while ((l = leitor.ReadLine()) != null)
                            {
                                string copia = l;
                                Dispatcher.Invoke(() => Log(copia));
                            }
                        });
                        proc.WaitForExit();
                        t.Wait(2000);
                        return proc.ExitCode;
                    }
                });
                Log(codigo == 0 ? "Render pronto: " + Path.Combine(saida, "cena.mp4") : "Render terminou com código " + codigo + " — confira o roteiro.");
            }
            catch (Exception ex) { Log("Render falhou: " + ex.Message); }
            BtnRenderizar.IsEnabled = true; BtnConferir.IsEnabled = true;
        }

        static string AcharCli()
        {
            var candidatos = new List<string>();
            try { candidatos.Add(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "app", "Motor2D.exe"))); } catch { }
            candidatos.Add(@"E:\Motor2D\app\Motor2D.exe");
            foreach (string c in candidatos) if (File.Exists(c)) return c;
            return null;
        }

        // ---------- util ----------

        void MarcarSujo()
        {
            _dirty = true;
            var cena = CenaAtual();
            if (cena != null)
                LblStatus.Text = "Cena " + cena.Numero + " · " + cena.Duracao + " quadros · " + _ep.Fps + " fps · alteracoes nao salvas";
        }

        void Log(string msg)
        {
            LstLog.Items.Add(msg);
            LstLog.ScrollIntoView(msg);
        }
    }
}
