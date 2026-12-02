using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using AutoEDM.WireCam.Geometry;
using AutoEDM.WireCam.Simulation;

namespace AutoEDM.AddIn.UI
{
    /// <summary>
    /// Desenho da simulação do fio (F4 do CAM, docs/PLANO_WEDM_CAM.md): à esquerda a PLANTA (XY) com a base em azul e o
    /// plano de cima em laranja; à direita a vista 3D com os dois planos nas alturas do programa e o fio na posição atual.
    /// Arrastar na vista 3D gira, a roda aproxima, clique duplo volta à vista inicial. Só desenha: não fala com o CAD.
    /// </summary>
    public sealed class WireSimView : Control
    {
        WireSimulation _sim;
        double _distance;
        int _pass;
        double _yaw = -35, _pitch = 30, _zoom = 1;
        Point? _drag;

        static readonly Color LowerColor = Color.FromArgb(30, 100, 200);
        static readonly Color UpperColor = Color.FromArgb(230, 120, 20);
        static readonly Color LeadColor = Color.FromArgb(150, 150, 150);
        static readonly Color WireColor = Color.FromArgb(200, 30, 30);
        static readonly Color RulingColor = Color.FromArgb(215, 215, 225);

        public WireSimView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Font = new Font("Segoe UI", 8F);
        }

        public WireSimulation Simulation
        {
            get { return _sim; }
            set { _sim = value; _distance = 0; Invalidate(); }
        }

        /// <summary>Posição do fio, em mm de caminho desde o início.</summary>
        public double Distance
        {
            get { return _distance; }
            set { _distance = value; Invalidate(); }
        }

        /// <summary>Passada mostrada (0 = todas).</summary>
        public int Pass
        {
            get { return _pass; }
            set { _pass = value; Invalidate(); }
        }

        public void ResetView()
        {
            _yaw = -35; _pitch = 30; _zoom = 1;
            Invalidate();
        }

        Rectangle PlanRect { get { return new Rectangle(8, 22, ClientSize.Width / 2 - 12, ClientSize.Height - 30); } }
        Rectangle ViewRect { get { return new Rectangle(ClientSize.Width / 2 + 4, 22, ClientSize.Width / 2 - 12, ClientSize.Height - 30); } }

        bool IsShown(SimMove m) { return _pass == 0 || m.Pass == _pass || m.Pass == 0; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            if (_sim == null || _sim.Samples.Count == 0)
            {
                TextRenderer.DrawText(g, "Abra um programa ISO.", Font, ClientRectangle, Color.DimGray,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            TextRenderer.DrawText(g, "Planta (XY): base em azul, plano de cima em laranja", Font, new Point(PlanRect.X, 4), Color.DimGray);
            TextRenderer.DrawText(g, "Vista 3D: arraste para girar, roda para aproximar, clique duplo volta", Font, new Point(ViewRect.X, 4), Color.DimGray);
            g.DrawRectangle(SystemPens.ControlLight, PlanRect);
            g.DrawRectangle(SystemPens.ControlLight, ViewRect);
            DrawPlan(g, PlanRect);
            DrawView(g, ViewRect);
        }

        // ------------------------------------------------------------------ planta

        void DrawPlan(Graphics g, Rectangle r)
        {
            double w = Math.Max(_sim.MaxX - _sim.MinX, 1e-3), h = Math.Max(_sim.MaxY - _sim.MinY, 1e-3);
            double scale = Math.Min((r.Width - 30) / w, (r.Height - 30) / h);
            double cx = (_sim.MinX + _sim.MaxX) / 2, cy = (_sim.MinY + _sim.MaxY) / 2;
            Func<Point2, PointF> map = p => new PointF((float)(r.X + r.Width / 2.0 + (p.X - cx) * scale),
                                                        (float)(r.Y + r.Height / 2.0 - (p.Y - cy) * scale));

            var state = g.Save();
            g.SetClip(r);
            foreach (var m in _sim.Moves)
            {
                if (!IsShown(m)) continue;
                DrawPolyline(g, m, true, map, m.Compensated ? LowerColor : LeadColor, m.Rapid);
                DrawPolyline(g, m, false, map, m.Compensated ? UpperColor : LeadColor, m.Rapid);
                if (m.Source.StopBefore) Marker(g, map(m.Source.Lower.Start), Color.Red, "M00");
            }
            var start = map(_sim.Samples[0].Lower);
            using (var pen = new Pen(Color.Black, 1))
            {
                g.DrawLine(pen, start.X - 5, start.Y, start.X + 5, start.Y);
                g.DrawLine(pen, start.X, start.Y - 5, start.X, start.Y + 5);
            }

            var wpos = _sim.At(_distance);
            PointF a = map(wpos.Lower), b = map(wpos.Upper);
            using (var pen = new Pen(WireColor, 2)) g.DrawLine(pen, a, b);
            Dot(g, a, LowerColor);
            Dot(g, b, UpperColor);

            // barra de escala
            double step = NiceStep(30 / scale);
            float len = (float)(step * scale);
            using (var pen = new Pen(Color.DimGray, 1))
                g.DrawLine(pen, r.X + 10, r.Bottom - 10, r.X + 10 + len, r.Bottom - 10);
            TextRenderer.DrawText(g, step.ToString("0.###") + " mm", Font, new Point(r.X + 14 + (int)len, r.Bottom - 18), Color.DimGray);
            g.Restore(state);
        }

        void DrawPolyline(Graphics g, SimMove m, bool lower, Func<Point2, PointF> map, Color color, bool dashed)
        {
            int n = m.LastSample - m.FirstSample + 1;
            if (n < 2) return;
            var pts = new PointF[n];
            for (int k = 0; k < n; k++)
            {
                var s = _sim.Samples[m.FirstSample + k];
                pts[k] = map(lower ? s.Lower : s.Upper);
            }
            using (var pen = new Pen(color, m.Compensated ? 1.4f : 1f))
            {
                if (dashed || !m.Compensated) pen.DashStyle = DashStyle.Dash;
                g.DrawLines(pen, pts);
            }
        }

        // ------------------------------------------------------------------ 3D

        void DrawView(Graphics g, Rectangle r)
        {
            double cx = (_sim.MinX + _sim.MaxX) / 2, cy = (_sim.MinY + _sim.MaxY) / 2;
            double z0 = _sim.MainPlaneHeight, z1 = _sim.UpperZ, cz = (z0 + z1) / 2;

            // escala pela caixa (8 cantos) projetada
            double uMin = double.MaxValue, uMax = double.MinValue, vMin = double.MaxValue, vMax = double.MinValue;
            foreach (double x in new[] { _sim.MinX, _sim.MaxX })
                foreach (double y in new[] { _sim.MinY, _sim.MaxY })
                    foreach (double z in new[] { z0, z1 })
                    {
                        double u, v, d;
                        WireSimulation.Project(x - cx, y - cy, z - cz, _yaw, _pitch, out u, out v, out d);
                        uMin = Math.Min(uMin, u); uMax = Math.Max(uMax, u); vMin = Math.Min(vMin, v); vMax = Math.Max(vMax, v);
                    }
            double scale = _zoom * Math.Min((r.Width - 30) / Math.Max(uMax - uMin, 1e-3), (r.Height - 30) / Math.Max(vMax - vMin, 1e-3));
            Func<Point2, double, PointF> map = (p, z) =>
            {
                double u, v, d;
                WireSimulation.Project(p.X - cx, p.Y - cy, z - cz, _yaw, _pitch, out u, out v, out d);
                return new PointF((float)(r.X + r.Width / 2.0 + u * scale), (float)(r.Y + r.Height / 2.0 - v * scale));
            };

            var state = g.Save();
            g.SetClip(r);

            // réguas do fio (a superfície cortada) na passada mostrada, ou na 1ª
            int rulingPass = _pass > 0 ? _pass : 1;
            using (var pen = new Pen(RulingColor, 1))
                foreach (var m in _sim.Moves)
                {
                    if (!m.Compensated || m.Pass != rulingPass) continue;
                    for (int k = m.FirstSample; k <= m.LastSample; k += 2)
                        g.DrawLine(pen, map(_sim.Samples[k].Lower, z0), map(_sim.Samples[k].Upper, z1));
                }

            foreach (var m in _sim.Moves)
            {
                if (!IsShown(m)) continue;
                Polyline3D(g, m, true, z0, map, m.Compensated ? LowerColor : LeadColor);
                Polyline3D(g, m, false, z1, map, m.Compensated ? UpperColor : LeadColor);
            }

            var w = _sim.At(_distance);
            PointF a = map(w.Lower, z0), b = map(w.Upper, z1);
            using (var pen = new Pen(WireColor, 2.5f)) g.DrawLine(pen, a, b);
            Dot(g, a, LowerColor);
            Dot(g, b, UpperColor);

            Axes(g, new PointF(r.X + 30, r.Bottom - 30));
            g.Restore(state);
        }

        void Polyline3D(Graphics g, SimMove m, bool lower, double z, Func<Point2, double, PointF> map, Color color)
        {
            int n = m.LastSample - m.FirstSample + 1;
            if (n < 2) return;
            var pts = new PointF[n];
            for (int k = 0; k < n; k++)
            {
                var s = _sim.Samples[m.FirstSample + k];
                pts[k] = map(lower ? s.Lower : s.Upper, z);
            }
            using (var pen = new Pen(color, m.Compensated ? 1.4f : 1f))
            {
                if (!m.Compensated) pen.DashStyle = DashStyle.Dash;
                g.DrawLines(pen, pts);
            }
        }

        void Axes(Graphics g, PointF o)
        {
            var axes = new[]
            {
                new { X = 1.0, Y = 0.0, Z = 0.0, C = Color.Red, N = "X" },
                new { X = 0.0, Y = 1.0, Z = 0.0, C = Color.Green, N = "Y" },
                new { X = 0.0, Y = 0.0, Z = 1.0, C = Color.Blue, N = "Z" },
            };
            foreach (var a in axes)
            {
                double u, v, d;
                WireSimulation.Project(a.X, a.Y, a.Z, _yaw, _pitch, out u, out v, out d);
                var end = new PointF(o.X + (float)(u * 20), o.Y - (float)(v * 20));
                using (var pen = new Pen(a.C, 1.5f)) g.DrawLine(pen, o, end);
                TextRenderer.DrawText(g, a.N, Font, new Point((int)end.X, (int)end.Y - 6), a.C);
            }
        }

        // ------------------------------------------------------------------ comum

        static void Dot(Graphics g, PointF p, Color c)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, p.X - 3.5f, p.Y - 3.5f, 7, 7);
        }

        void Marker(Graphics g, PointF p, Color c, string text)
        {
            using (var pen = new Pen(c, 1.5f)) g.DrawEllipse(pen, p.X - 4, p.Y - 4, 8, 8);
            TextRenderer.DrawText(g, text, Font, new Point((int)p.X + 5, (int)p.Y - 14), c);
        }

        static double NiceStep(double raw)
        {
            if (raw <= 0) return 1;
            double p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            foreach (double k in new[] { 1.0, 2.0, 5.0, 10.0 })
                if (k * p >= raw) return k * p;
            return 10 * p;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (ViewRect.Contains(e.Location)) _drag = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag == null || e.Button != MouseButtons.Left) return;
            _yaw += (e.X - _drag.Value.X) * 0.5;
            _pitch = Math.Max(-89, Math.Min(89, _pitch + (e.Y - _drag.Value.Y) * 0.5));
            _drag = e.Location;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _drag = null;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!ViewRect.Contains(e.Location)) return;
            _zoom = Math.Max(0.2, Math.Min(20, _zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15)));
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (ViewRect.Contains(e.Location)) ResetView();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Focus(); // a roda do mouse precisa do foco
        }
    }
}
