using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Post;
using AutoEDM.WireCam.Simulation;

namespace AutoEDM.AddIn.UI
{
    /// <summary>
    /// "Simular programa" (F4 do CAM de fio, docs/PLANO_WEDM_CAM.md): abre um ISO da CUT 20, mostra o caminho do fio na
    /// planta e em 3D e anima o fio bloco a bloco, com o bloco do programa em execução. Lê o PROGRAMA, não o modelo:
    /// é a conferência do que vai para a máquina. Não altera nada no CAD.
    /// </summary>
    public sealed class WireSimulationForm : Form
    {
        readonly WireSimView _view = new WireSimView { Dock = DockStyle.Fill };
        readonly TrackBar _track = new TrackBar { Dock = DockStyle.Fill, Minimum = 0, Maximum = 2000, TickStyle = TickStyle.None };
        readonly Button _open = new Button { Text = "Abrir ISO…", AutoSize = true };
        readonly Button _play = new Button { Text = "▶ Reproduzir", AutoSize = true };
        readonly ComboBox _speed = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70 };
        readonly ComboBox _pass = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        readonly Label _file = new Label { AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 7, 0, 0) };
        readonly Label _block = new Label { Dock = DockStyle.Fill, Font = new Font("Consolas", 9F), TextAlign = ContentAlignment.MiddleLeft };
        readonly TextBox _info = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 8.5F), BackColor = SystemColors.Window,
        };
        readonly Timer _timer = new Timer { Interval = 30 };

        WireSimulation _sim;
        string[] _lines = new string[0];
        double _distance;
        bool _updatingTrack;

        public WireSimulationForm(string isoPath = null)
        {
            Text = "AutoEDM - Simular programa (CUT 20)";
            Font = new Font("Segoe UI", 9F);
            Size = new Size(1180, 760);
            MinimumSize = new Size(800, 520);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            foreach (var s in new[] { "0,5×", "1×", "3×", "10×" }) _speed.Items.Add(s);
            _speed.SelectedIndex = 1;
            _pass.Items.Add("Todas as passadas");
            _pass.SelectedIndex = 0;

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(6, 4, 6, 0), WrapContents = false };
            top.Controls.AddRange(new Control[]
            {
                _open, _play, new Label { Text = "Velocidade", AutoSize = true, Padding = new Padding(8, 7, 0, 0) }, _speed,
                new Label { Text = "Mostrar", AutoSize = true, Padding = new Padding(8, 7, 0, 0) }, _pass, _file,
            });

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 190, ColumnCount = 1, RowCount = 3, Padding = new Padding(6) };
            bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            bottom.Controls.Add(_track, 0, 0);
            bottom.Controls.Add(_block, 0, 1);
            bottom.Controls.Add(_info, 0, 2);

            Controls.Add(_view);
            Controls.Add(bottom);
            Controls.Add(top);

            _open.Click += (s, e) => Browse();
            _play.Click += (s, e) => TogglePlay();
            _pass.SelectedIndexChanged += (s, e) => _view.Pass = _pass.SelectedIndex;
            _track.ValueChanged += (s, e) =>
            {
                if (_updatingTrack || _sim == null) return;
                SetDistance(_sim.Length * _track.Value / _track.Maximum);
            };
            _timer.Tick += (s, e) => Step();
            KeyDown += OnKey;
            FormClosed += (s, e) => _timer.Dispose();

            if (!string.IsNullOrEmpty(isoPath)) LoadProgram(isoPath);
            else ShowInfo("Abra um programa ISO (botão \"Abrir ISO…\").");
        }

        /// <summary>Lê o ISO (Windows-1252, como a máquina recebe) e monta a simulação.</summary>
        public void LoadProgram(string isoPath)
        {
            Stop();
            try
            {
                Encoding enc = PostProfile.Cut20Pitagoras().GetEncoding();
                string text = File.ReadAllText(isoPath, enc);
                _lines = text.Replace("\r\n", "\n").Split('\n');
                _sim = WireSimulation.Build(IsoReader.Parse(text));
            }
            catch (Exception ex)
            {
                _sim = null;
                _view.Simulation = null;
                ShowInfo("Não consegui ler o programa:\r\n" + ex.Message);
                return;
            }

            _file.Text = isoPath;
            _view.Simulation = _sim;
            _pass.Items.Clear();
            _pass.Items.Add("Todas as passadas");
            for (int p = 1; p <= _sim.PassCount; p++) _pass.Items.Add("Passada " + p);
            _pass.SelectedIndex = 0;
            SetDistance(0);
            ShowInfo(Report());
        }

        string Report()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine(string.Format(inv, "{0} movimento(s), {1} passada(s), {2} parada(s) M00, caminho de {3:0.###} mm.",
                _sim.Moves.Count, _sim.PassCount, _sim.StopCount, _sim.Length));
            sb.AppendLine(string.Format(inv, "Plano principal a {0:0.###} mm, plano de cima a {1:0.###} mm{2}. Inclinação máxima do fio: {3:0.###}°.",
                _sim.MainPlaneHeight, _sim.UpperZ, _sim.HeightsFromProgram ? "" : " (altura de desenho)", _sim.MaxTaperDeg));
            sb.AppendLine(string.Format(inv, "Área: X {0:0.###} a {1:0.###}, Y {2:0.###} a {3:0.###}.", _sim.MinX, _sim.MaxX, _sim.MinY, _sim.MaxY));
            sb.AppendLine("Caminho PROGRAMADO: a compensação do fio (H) é aplicada pela máquina e não aparece aqui.");
            if (_sim.Problems.Count == 0) sb.AppendLine("Nenhum problema de leitura.");
            else
            {
                sb.AppendLine(_sim.Problems.Count + " aviso(s):");
                foreach (var p in _sim.Problems.Take(50)) sb.AppendLine("  " + p);
            }
            return sb.ToString();
        }

        void ShowInfo(string text) { _info.Text = text; }

        void Browse()
        {
            using (var dlg = new OpenFileDialog { Filter = "Programa ISO (*.iso)|*.iso|Todos os arquivos (*.*)|*.*", Title = "Programa da CUT 20" })
                if (dlg.ShowDialog(this) == DialogResult.OK) LoadProgram(dlg.FileName);
        }

        void TogglePlay()
        {
            if (_sim == null) return;
            if (_timer.Enabled) { Stop(); return; }
            if (_distance >= _sim.Length) SetDistance(0);
            _timer.Start();
            _play.Text = "⏸ Pausar";
        }

        void Stop()
        {
            _timer.Stop();
            _play.Text = "▶ Reproduzir";
        }

        /// <summary>A 1× o programa inteiro passa em ~20 s, qualquer que seja o tamanho.</summary>
        void Step()
        {
            double factor = new[] { 0.5, 1, 3, 10 }[Math.Max(0, _speed.SelectedIndex)];
            double next = _distance + _sim.Length / 20.0 * factor * _timer.Interval / 1000.0;
            if (next >= _sim.Length) { next = _sim.Length; Stop(); }
            SetDistance(next);
        }

        void SetDistance(double d)
        {
            if (_sim == null) return;
            _distance = Math.Max(0, Math.Min(_sim.Length, d));
            _view.Distance = _distance;
            _updatingTrack = true;
            _track.Value = _sim.Length <= 0 ? 0 : (int)Math.Round(_track.Maximum * _distance / _sim.Length);
            _updatingTrack = false;

            var w = _sim.At(_distance);
            var m = _sim.Moves.Count == 0 ? null : _sim.Moves[w.Move];
            if (m == null) { _block.Text = ""; return; }
            int line = m.Source.SourceLine;
            string text = line >= 1 && line <= _lines.Length ? _lines[line - 1].Trim() : "";
            _block.Text = string.Format(CultureInfo.InvariantCulture, "{0,8:0.000} / {1:0.000} mm   passada {2}   linha {3}:  {4}",
                _distance, _sim.Length, m.Pass, line, text);
        }

        /// <summary>Põe o fio numa fração (0..1) do caminho.</summary>
        public void SetFraction(double fraction)
        {
            if (_sim != null) SetDistance(_sim.Length * fraction);
        }

        /// <summary>Espaço reproduz/pausa; setas andam um movimento.</summary>
        void OnKey(object sender, KeyEventArgs e)
        {
            if (_sim == null) return;
            if (e.KeyCode == Keys.Space) { TogglePlay(); e.Handled = true; }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Left)
            {
                int i = _sim.At(_distance).Move;
                var cur = _sim.Moves[i];
                bool atStart = Math.Abs(_distance - cur.StartDistance) < 1e-9;
                if (e.KeyCode == Keys.Right)
                    SetDistance(i + 1 < _sim.Moves.Count ? _sim.Moves[i + 1].StartDistance : _sim.Length);
                else
                    SetDistance(atStart && i > 0 ? _sim.Moves[i - 1].StartDistance : cur.StartDistance);
                e.Handled = true;
            }
        }
    }
}
