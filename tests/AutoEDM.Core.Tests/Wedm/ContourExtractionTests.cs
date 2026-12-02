using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoEDM.Wedm;
using AutoEDM.WireCam.Fitting;
using AutoEDM.WireCam.Geometry;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Post;
using AutoEDM.WireCam.Toolpath;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Fase F3 do CAM de fio (docs/PLANO_WEDM_CAM.md): das curvas de perfil da peça (WireCurve, como o leitor do
    /// botão 17 entrega) ao contorno de dois planos. Encadear, casar base com topo, ajustar B-spline por biarcos.
    /// </summary>
    public class ContourExtractionTests
    {
        const double Tol = 0.001;

        static double[] P(double x, double y, double z) { return new[] { x, y, z }; }

        static WireCurve Line(double x0, double y0, double x1, double y1, double z)
        {
            return WireCurve.Line(P(x0, y0, z), P(x1, y1, z));
        }

        static WireCurve Circle(double cx, double cy, double r, double z)
        {
            var s = P(cx + r, cy, z);
            return WireCurve.HorizontalArc(P(cx, cy, z), r, s, s, P(cx - r, cy, z));
        }

        /// <summary>Arco anti-horário de a0 a a1 (graus).</summary>
        static WireCurve Arc(double cx, double cy, double r, double a0, double a1, double z)
        {
            Func<double, double[]> at = a => P(cx + r * Math.Cos(a * Math.PI / 180), cy + r * Math.Sin(a * Math.PI / 180), z);
            return WireCurve.HorizontalArc(P(cx, cy, z), r, at(a0), at(a1), at((a0 + a1) / 2));
        }

        /// <summary>Retângulo centrado na origem, cantos com raio <paramref name="r"/>; elementos embaralhados e alguns invertidos.</summary>
        static List<WireCurve> RoundedRect(double w, double h, double r, double z)
        {
            double x = w / 2, y = h / 2;
            return new List<WireCurve>
            {
                Line(x - r, y, -x + r, y, z),            // topo (16 mm em 20 x 10 R2)
                Arc(x - r, -y + r, r, 270, 360, z),
                Line(-x, -y + r, -x, y - r, z),          // esquerda, invertida
                Arc(-x + r, y - r, r, 90, 180, z),
                Line(x - r, -y, -x + r, -y, z),          // baixo, invertida
                Arc(x - r, y - r, r, 0, 90, z),
                Line(x, -y + r, x, y - r, z),
                Arc(-x + r, -y + r, r, 180, 270, z),
            };
        }

        /// <summary>Círculo exato como NURBS quadrática de 9 polos (como o SE pode devolver).</summary>
        static WireCurve NurbsCircle(double r, double z)
        {
            double w = Math.Sqrt(0.5);
            var poles = new[]
            {
                P(r, 0, z), P(r, r, z), P(0, r, z), P(-r, r, z), P(-r, 0, z), P(-r, -r, z), P(0, -r, z), P(r, -r, z), P(r, 0, z),
            };
            var knots = new double[] { 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 4 };
            var weights = new[] { 1, w, 1, w, 1, w, 1, w, 1 };
            return WireCurve.BSpline(2, knots, weights, poles, 0, 4);
        }

        /// <summary>Gota: reta embaixo, cúbica de (20,0) a (0,10), reta à esquerda; escalada em torno de (8;4).</summary>
        static List<WireCurve> Drop(double scale, double z)
        {
            Func<double, double, double[]> s = (x, y) => P(8 + (x - 8) * scale, 4 + (y - 4) * scale, z);
            var spline = WireCurve.BSpline(3, new double[] { 0, 0, 0, 0, 1, 1, 1, 1 }, null,
                new[] { s(20, 0), s(20, 8), s(10, 12), s(0, 10) }, 0, 1);
            return new List<WireCurve>
            {
                WireCurve.Line(s(0, 0), s(20, 0)),
                spline,
                WireCurve.Line(s(0, 10), s(0, 0)),
            };
        }

        static double MaxDistance(WireCurve spline, IList<Segment> segs)
        {
            double max = 0;
            for (int i = 0; i <= 400; i++)
            {
                var p = spline.Evaluate(spline.ParamStart + (spline.ParamEnd - spline.ParamStart) * i / 400.0);
                var q = new Point2(p[0], p[1]);
                max = Math.Max(max, segs.Min(s => s.DistanceTo(q)));
            }
            return max;
        }

        [Fact]
        public void Chainer_LinksShuffledAndReversedCurves_IntoOneClosedContour()
        {
            var curves = RoundedRect(20, 10, 2, 0).Select(WedmContours.ToPlaneCurve);
            var chain = ContourChainer.Chain(curves);

            Assert.Empty(chain.Open);
            var c = Assert.Single(chain.Closed);
            Assert.Equal(8, c.Count);
            Assert.True(c.MaxGap < 1e-9);
            Assert.Equal(20 * 10 - (4 - Math.PI) * 4, Math.Abs(c.SignedArea), 1);
        }

        [Fact]
        public void Chainer_ReportsOpenContour_WithLooseEnds()
        {
            var curves = new[] { Line(0, 0, 10, 0, 0), Line(10, 0, 10, 5, 0), Line(10, 5, 0, 5.5, 0) };
            var chain = ContourChainer.Chain(curves.Select(WedmContours.ToPlaneCurve));

            Assert.Empty(chain.Closed);
            var open = Assert.Single(chain.Open);
            Assert.Equal(3, open.Count);

            var res = WedmContours.Build(curves);
            Assert.False(res.Ok);
            Assert.Contains("aberto", res.Message);
        }

        [Fact]
        public void Circles_FromTheModel_GenerateThePitagorasProgram_ByteForByte()
        {
            var res = WedmContours.Build(new[] { Circle(0, 0, 3.835, 70), Circle(0, 0, 2, 0) });
            Assert.True(res.Ok, res.Message);
            Assert.Equal(0, res.LowerZ, 6);
            Assert.Equal(70, res.Height, 6);
            Assert.True(res.SuggestedStart.HasValue);
            Assert.Equal(0, res.SuggestedStart.Value.DistanceTo(new Point2(0, 0)), 6);

            var profile = PostProfile.Cut20Pitagoras();
            var path = WirePathBuilder.Build(res.Contour, profile.Cut);
            var job = new WireJob
            {
                Title = "PECA_WEDM.CUT01 - 1",
                SourcePath = @"X:\PROJETO\WEDM\PECA_WEDM.CUT01.PTG",
                Created = new DateTime(2026, 12, 1, 14, 11, 32),
                MainPlaneHeight = res.LowerZ,
                PartHeight = res.Height,
                Operation = 2,
            };
            var bytes = IsoWriter.ToBytes(Cut20Post.Generate(path, job, profile), profile);
            var expected = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Wedm", "Golden", "furo_conico_3passadas.ISO"));
            Assert.Equal(expected, bytes);
        }

        [Fact]
        public void ConicalRoundedRectangle_PairsLinesAndArcs_AndEntersMidLongestLine()
        {
            var curves = RoundedRect(20, 10, 2, 0).Concat(RoundedRect(21, 11, 2.5, 30)).ToList();
            var res = WedmContours.Build(curves);
            Assert.True(res.Ok, res.Message);

            var c = res.Contour;
            Assert.Equal(9, c.Count); // 8 elementos + a reta da entrada dividida ao meio
            Assert.Equal(SegmentKind.Line, c.Lower[0].Kind);
            Assert.Equal(0, c.Lower[0].Start.X, 9);
            Assert.Equal(5, Math.Abs(c.Lower[0].Start.Y), 9);
            Assert.Equal(5.5, Math.Abs(c.Upper[0].Start.Y), 9);
            Assert.All(c.Lower.Where(s => s.IsArc), s => Assert.True(s.Clockwise));
            for (int i = 0; i < c.Count; i++)
                if (c.Lower[i].IsArc)
                {
                    Assert.Equal(2, c.Lower[i].Radius, 9);
                    Assert.Equal(2.5, c.Upper[i].Radius, 9);
                }

            // o caminho e o programa saem e o ISO relido fecha os arcos
            var profile = PostProfile.Cut20Pitagoras();
            var path = WirePathBuilder.Build(c, profile.Cut);
            var program = Cut20Post.Generate(path, new WireJob { Title = "T", SourcePath = "x", Created = DateTime.Now, PartHeight = 30 }, profile);
            var text = profile.GetEncoding().GetString(IsoWriter.ToBytes(program, profile));
            var interpreted = IsoInterpreter.Interpret(IsoReader.Parse(text));
            Assert.Empty(interpreted.Warnings);
            Assert.Empty(IsoInterpreter.CheckArcs(interpreted));
        }

        [Fact]
        public void NurbsCircle_IsFittedBackToArcsOnTheSameCircle()
        {
            var res = WedmContours.Build(new[] { NurbsCircle(5, 0), NurbsCircle(6, 40) });
            Assert.True(res.Ok, res.Message);

            Assert.All(res.Contour.Lower, s => { Assert.True(s.IsArc); Assert.Equal(5, s.Radius, 6); Assert.True(s.Clockwise); });
            Assert.All(res.Contour.Upper, s => { Assert.True(s.IsArc); Assert.Equal(6, s.Radius, 6); });
            Assert.True(res.Report.Fit.MaxDeviation <= Tol);
            // entrada no ponto de Y máximo, como no círculo do Pitágoras
            Assert.Equal(5, res.Contour.Lower[0].Start.Y, 6);
        }

        [Fact]
        public void BSplineSide_IsFittedWithinTolerance_InBothPlanes_WithMatchedElements()
        {
            var lower = Drop(1, 0);
            var upper = Drop(1.05, 25);
            var res = WedmContours.Build(lower.Concat(upper));
            Assert.True(res.Ok, res.Message);

            var c = res.Contour; // o construtor já confere: mesmo número e mesmo tipo nos dois planos
            Assert.True(res.Report.Fit.Pieces >= 2);
            Assert.True(MaxDistance(lower[1], c.Lower) <= Tol * 1.01, "base: " + MaxDistance(lower[1], c.Lower));
            Assert.True(MaxDistance(upper[1], c.Upper) <= Tol * 1.01, "topo: " + MaxDistance(upper[1], c.Upper));

            // a entrada é no meio da reta mais longa (a de baixo, 20 mm)
            Assert.Equal(0, new Point2(10, 0).DistanceTo(c.Lower[0].Start), 9);
        }

        [Fact]
        public void DifferentElementCounts_AreRefused_WithExplanation()
        {
            var curves = new[] { Line(-10, -5, 10, -5, 0), Line(10, -5, 10, 5, 0), Line(10, 5, -10, 5, 0), Line(-10, 5, -10, -5, 0) }
                .Concat(RoundedRect(21, 11, 2.5, 30));
            var res = WedmContours.Build(curves);
            Assert.False(res.Ok);
            Assert.Contains("4 elemento(s)", res.Message);
            Assert.Contains("8", res.Message);
        }

        [Fact]
        public void LineOnBase_ArcOnTop_IsRefused()
        {
            // base: retângulo; topo: o lado de cima vira arco (mesma contagem, forma diferente)
            var bottom = new[] { Line(-10, -5, 10, -5, 0), Line(10, -5, 10, 5, 0), Line(10, 5, -10, 5, 0), Line(-10, 5, -10, -5, 0) };
            double r = Math.Sqrt(100 + 9);
            var top = new[] { Line(-10, -5, 10, -5, 20), Line(10, -5, 10, 5, 20),
                              Arc(0, 2, r, Math.Atan2(3, 10) * 180 / Math.PI, 180 - Math.Atan2(3, 10) * 180 / Math.PI, 20),
                              Line(-10, 5, -10, -5, 20) };
            var res = WedmContours.Build(bottom.Concat(top));
            Assert.False(res.Ok);
            Assert.Contains("reta na base e arco no topo", res.Message);
        }

        [Fact]
        public void TwoFiguresOnOneLevel_AreRefused()
        {
            var res = WedmContours.Build(new[] { Circle(0, 0, 2, 0), Circle(10, 0, 2, 0) });
            Assert.False(res.Ok);
            Assert.Contains("2 contornos fechados", res.Message);
        }

        [Fact]
        public void SingleLevel_IsAStraightCut()
        {
            var res = WedmContours.Build(RoundedRect(20, 10, 2, 5));
            Assert.True(res.Ok, res.Message);
            Assert.Equal(0, res.Height, 9);
            for (int i = 0; i < res.Contour.Count; i++)
                Assert.Equal(0, res.Contour.Lower[i].End.DistanceTo(res.Contour.Upper[i].End), 9);
            Assert.Contains(res.Warnings, w => w.Contains("corte reto"));
        }

        [Fact]
        public void BuchaFria_UpsideDown_OnTheTopFace_IsThePitagorasCone()
        {
            // 15335.109 medida no SE (02/12): cone R3,7283 em Z0 e R2,0867 em Z62,691; o Pitágoras cortou a peça virada,
            // plano principal na face Z66 e plano de cima a 70 mm. O cone prolongado dá R2 e R3,833 (1,5° por lado).
            var curves = new[] { Circle(0, 0, 3.7283, 0), Circle(0, 0, 2.0867, 62.691) };
            var res = WedmContours.Build(curves, null, new WedmSetup { UpsideDown = true, MainPlaneZ = 66, UpperHeight = 70 });
            Assert.True(res.Ok, res.Message);
            Assert.Equal(70, res.Height, 9);
            Assert.Equal(2.0, res.Contour.Lower[0].Radius, 3);
            Assert.Equal(2 + 70 * Math.Tan(1.5 * Math.PI / 180), res.Contour.Upper[0].Radius, 3);
        }

        [Fact]
        public void UpsideDown_MirrorsY_AndKeepsTheCutClockwise()
        {
            var rect = new[] { Line(5, 2, 15, 2, 0), Line(15, 2, 15, 6, 0), Line(15, 6, 5, 6, 0), Line(5, 6, 5, 2, 0) };
            var curves = rect.Concat(rect.Select(c => WireCurve.Line(P(c.Start[0], c.Start[1], 10), P(c.End[0], c.End[1], 10))));
            var res = WedmContours.Build(curves, null, new WedmSetup { UpsideDown = true });
            Assert.True(res.Ok, res.Message);

            Assert.Equal(10, res.Height, 9);
            Assert.All(res.Contour.Lower, s => Assert.InRange(s.Start.Y, -6 - 1e-9, -2 + 1e-9));
            var area = new Contour(res.Contour.Lower.Select(s => (PlaneCurve)new LineCurve(s.Start, s.End)), true);
            Assert.True(area.Clockwise);
        }

        [Fact]
        public void Restack_ExtendsTheWall_ToTheMachinePlanes()
        {
            var read = TwoPlaneContour.Circles(new Point2(0, 0), 2, new Point2(1, 0), 3); // R2 em z0, R3 em z10, eixo inclinado
            var c = TwoPlaneBuilder.Restack(read, 0, 10, -5, 20);
            Assert.Equal(1.5, c.Lower[0].Radius, 9);
            Assert.Equal(4, c.Upper[0].Radius, 9);
            Assert.Equal(-0.5, c.Lower[0].Center.X, 9);
            Assert.Equal(2, c.Upper[0].Center.X, 9);

            Assert.Throws<ArgumentException>(() => TwoPlaneBuilder.Restack(read, 0, 10, -30, 10)); // raio negativo
        }

        [Fact]
        public void Biarc_OfAQuarterCircle_IsTheCircle()
        {
            var segs = BiarcFitter.Biarc(new Point2(5, 0), new Point2(0, 1), new Point2(0, 5), new Point2(-1, 0));
            Assert.All(segs, s =>
            {
                Assert.True(s.IsArc);
                Assert.False(s.Clockwise);
                Assert.Equal(5, s.Radius, 9);
                Assert.Equal(0, s.Center.Length, 9);
            });
        }
    }
}
