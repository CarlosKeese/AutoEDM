using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using AutoEDM.Com;
using AutoEDM.Diagnostics;

namespace AutoEDM.Drawing
{
    public sealed class TurnedDrawingOptions
    {
        /// <summary>Template de desenho. Null/inexistente = o da casa (<see cref="HouseTemplates"/>).</summary>
        public string TemplatePath { get; set; }

        /// <summary>Escalas aceitas, da maior para a menor (ISO 5455).</summary>
        public double[] Scales { get; set; } = { 10, 5, 2, 1, 0.5, 0.2, 0.1 };

        /// <summary>Fração da folha que a vista lateral pode ocupar (largura, altura).</summary>
        public double MaxWidthFraction { get; set; } = 0.45;
        public double MaxHeightFraction { get; set; } = 0.30;

        /// <summary>Diferença aceita entre a cota criada e o valor que o 3D manda (mm).</summary>
        public double CheckToleranceMm { get; set; } = 0.01;

        /// <summary>
        /// Face.ID da face plana "zero" (<see cref="TurnedZeroFace"/>): as cotas de comprimento partem
        /// dela e ela fica virada para a direita. Null = <see cref="TurnedZeroFace.Default"/>.
        /// </summary>
        public int? ZeroFaceId { get; set; }
    }

    public sealed class TurnedDrawingResult
    {
        public bool Ok { get; set; }
        public object Document { get; set; }
        public double Scale { get; set; }
        public int Created { get; set; }
        public List<string> Failed { get; } = new List<string>();
        public string Summary { get; set; }
    }

    /// <summary>Faixas de cota em volta de uma vista (m de folha).</summary>
    public sealed class ViewRoom
    {
        public double Left, Right, Top, Bottom;
    }

    /// <summary>Escala e disposição planejadas do desenho de torno (m de folha).</summary>
    public sealed class TurnedLayout
    {
        public double Scale;
        /// <summary>Centro da peça na vista lateral (X) e linha de centro das duas vistas (Y).</summary>
        public double SideCenterX, CenterY;
        /// <summary>Centro da vista de topo (X).</summary>
        public double EndCenterX;
        /// <summary>Caixa da isométrica {x0, y0, x1, y1}: embaixo à esquerda, com lugar para o balão à direita.</summary>
        public double[] IsoBox;
        /// <summary>A escala escolhida cabe (false = a menor da lista, apertada).</summary>
        public bool Fits;
        /// <summary>Corte A-A embaixo da vista de topo: centro da peça no corte (Y de folha); NaN = sem corte.</summary>
        public double SectionCenterY = double.NaN;
        /// <summary>Com o corte a isométrica fica à esquerda dele e o balão de propriedades vai ACIMA dela.</summary>
        public bool IsoBalloonAbove;
    }

    /// <summary>
    /// Disposição do "Des. 2D" de torno (Carlos, 2026-12-08: "espaço mal aproveitado, cotas se sobrepondo" na 14862.100
    /// a 1:1 — cabia 2:1). Como na chaparia: estima as faixas de cota de cada vista, escolhe a maior escala da casa em
    /// que vista de topo + lateral cabem entre o carimbo e a tabela de revisões, e centra o conjunto nessa faixa. A
    /// isométrica vai embaixo à esquerda, à esquerda do carimbo, com o balão de propriedades ao lado. Puro (testável).
    /// </summary>
    public static class TurnedLayoutRules
    {
        /// <summary>Moldura do template (borda a 10 mm), topo do carimbo e começo dele (frações da folha A3 PanFlight).</summary>
        public const double Margin = 0.012, TitleTopFrac = 0.188, TitleLeftFrac = 0.64;
        /// <summary>Faixa de cima reservada (tabela de revisões, NOTAS) e vão entre as vistas.</summary>
        public const double TopReserve = 0.022, Gap = 0.014;
        /// <summary>Largura do balão de propriedades à direita da isométrica.</summary>
        public const double BalloonRoom = 0.085;
        private const double FirstStep = 0.014, Pitch = 0.009, Text = 0.006, FrameRow = 0.008;

        /// <summary>Fileira das cotas no eixo acima da peça: longe quando há ângulo ou chanfro de cima entre elas e a
        /// peça (desenho à mão do 15142.101), perto quando não há (o Carlos baixou para ~9 mm no 14862.100).</summary>
        public const double StationGapFar = 0.036, StationGapNear = 0.009;

        /// <param name="diameters">Cotas de Ø da lateral (escadinha dividida entre os dois lados).</param>
        /// <param name="topFrames">Quadros de GD&amp;T de Ø (acima da escadinha).</param>
        /// <param name="bottomFrames">Quadros abaixo da peça (faces planas sem cota no eixo, símbolo A).</param>
        /// <param name="belowLabels">Chanfro/raio com rótulo descendo abaixo da peça.</param>
        /// <param name="radialHoles">Furos radiais (posição cotada embaixo da peça).</param>
        /// <param name="stationGap"><see cref="StationGapFar"/> ou <see cref="StationGapNear"/>.</param>
        public static ViewRoom SideRoom(int diameters, int topFrames, int bottomFrames, bool belowLabels, int radialHoles = 0,
                                        double stationGap = StationGapFar)
        {
            int perSide = (diameters + 1) / 2;
            double ladder = FirstStep + perSide * Pitch + Text;
            return new ViewRoom
            {
                Left = ladder, Right = ladder,
                // fileira de cotas no eixo + texto em pé com tolerância (~19 mm); os quadros de Ø ficam entre a peça e
                // essa fileira, só os que passam de dois empurram a faixa
                Top = stationGap + 0.020 + Math.Max(0, topFrames - 2) * FrameRow,
                Bottom = 0.010 + bottomFrames * FrameRow + (belowLabels ? 0.014 : 0) + radialHoles * Pitch,
            };
        }

        /// <param name="holeGroups">Grupos de furos axiais (posição à esquerda e embaixo, Ø com chamada para fora).</param>
        /// <param name="belowDims">Cotas de chato entre faces de fora (embaixo da vista).</param>
        /// <param name="slotDims">Cotas de rasgo (vão para o lado livre, em cima).</param>
        public static ViewRoom EndRoom(int holeGroups, int belowDims, bool holeLeaders, int slotDims = 0)
        {
            // Medido no desenho que o Carlos afinou (14862.100, 2026-12-08): posições em duas colunas à esquerda
            // (as que vão para cima e para baixo do centro dividem a coluna), embaixo a menor perto e o chato por
            // fora (~22 mm), chamadas de Ø saindo na diagonal com o texto deitado (~47 mm à direita).
            int rowsBelow = belowDims + (holeGroups > 0 ? 1 : 0);
            return new ViewRoom
            {
                Left = holeGroups > 0 ? 0.010 + Math.Min(holeGroups, 2) * Pitch + Text + 0.008 : 0.008,
                Right = holeLeaders ? 0.048 : 0.008,
                Top = holeLeaders || slotDims > 0 ? 0.030 : 0.008,
                Bottom = rowsBelow > 0 ? 0.008 + rowsBelow * Pitch + 0.005 : 0.008,
            };
        }

        /// <param name="above">Ø internos cotados acima do corte.</param>
        /// <param name="below">Ø internos cotados abaixo (com o quadro de GD&amp;T ao lado).</param>
        /// <param name="flatSteps">Altura de chato cotada à direita do corte.</param>
        public static ViewRoom SectionRoom(int above, int below, bool flatSteps)
        {
            return new ViewRoom
            {
                Left = 0.004,
                Right = flatSteps ? 0.016 : 0.004,
                // a legenda "SECTION A-A" vai no canto de cima à direita
                Top = Math.Max(0.012, above > 0 ? 0.010 + above * Pitch : 0.004),
                Bottom = below > 0 ? 0.010 + below * Pitch : 0.004,
            };
        }

        /// <param name="section">Faixas do corte A-A embaixo da vista de topo; null = sem corte.</param>
        public static TurnedLayout Plan(double sheetW, double sheetH, double lengthMm, double diaMm, ViewRoom side, ViewRoom end,
                                        double[] scales, ViewRoom section = null)
        {
            double x0 = Margin, x1 = sheetW - Margin;
            double y0 = TitleTopFrac * sheetH, y1 = sheetH - TopReserve;
            double[] list = scales == null || scales.Length == 0 ? new[] { 1.0 } : scales;
            foreach (double s in list)
            {
                TurnedLayout l = Try(s, lengthMm, diaMm, side, end, section, x0, x1, y0, y1, sheetW);
                if (l.Fits) return l;
            }
            return Try(list[list.Length - 1], lengthMm, diaMm, side, end, section, x0, x1, y0, y1, sheetW);
        }

        private static TurnedLayout Try(double s, double lengthMm, double diaMm, ViewRoom side, ViewRoom end, ViewRoom section,
                                        double x0, double x1, double y0, double y1, double sheetW)
        {
            double len = lengthMm / 1000.0 * s, dia = diaMm / 1000.0 * s;
            double endW = end.Left + dia + end.Right;
            double sideW = side.Left + len + side.Right;
            double w = endW + Gap + sideW;
            double left = x0 + Math.Max(0, (x1 - x0 - w) / 2);
            double titleLeft = TitleLeftFrac * sheetW;
            double endL = left, endR = left + endW, sideL = endR + Gap, sideR = left + w;

            // Piso de cada vista: o carimbo só ocupa a direita — o que fica à esquerda dele desce até deixar o
            // mínimo da isométrica; o que passa por cima dele fica acima do carimbo.
            double isoFloor = Margin + IsoMin;
            double endCx = endL + end.Left + dia / 2;
            double floorEnd = endR > titleLeft ? y0 : isoFloor;
            double secL = 0, secTop = 0;
            if (section != null)
            {
                // Corte A-A embaixo da vista de topo, no mesmo X (rebatimento); desce até a moldura se não passa por
                // cima do carimbo — a isométrica fica à esquerda dele.
                secL = endCx - dia / 2 - section.Left;
                double secR = endCx + dia / 2 + section.Right;
                secTop = section.Top + len + section.Bottom;
                floorEnd = (secR > titleLeft ? y0 : Margin) + secTop + Gap;
            }
            double floorSide = sideR > titleLeft ? y0 : isoFloor;
            double cyMin = Math.Max(floorEnd + end.Bottom, floorSide + side.Bottom) + dia / 2;
            double cyMax = y1 - Math.Max(side.Top, end.Top) - dia / 2;
            // as duas vistas dividem a linha de centro (rebatimento); a sobra vai metade para cima (mais isométrica)
            double cy = cyMax >= cyMin ? (cyMin + cyMax) / 2 : cyMin;
            var l = new TurnedLayout
            {
                Scale = s,
                Fits = w <= x1 - x0 + 1e-9 && cyMax >= cyMin - 1e-9,
                EndCenterX = endCx,
                SideCenterX = sideL + side.Left + len / 2,
                CenterY = cy,
            };

            // Isométrica embaixo à esquerda do carimbo, até a base das vistas que passam por cima dessa faixa;
            // o balão de propriedades fica à direita dela.
            double boxR = titleLeft - BalloonRoom;
            double top = y1;
            if (endL < titleLeft) top = Math.Min(top, cy - dia / 2 - end.Bottom);
            if (sideL < titleLeft) top = Math.Min(top, cy - dia / 2 - side.Bottom);
            l.IsoBox = new[] { x0 + 0.003, Margin + 0.003, boxR, Math.Max(Margin + 0.02, top - 0.004) };
            if (section != null)
            {
                l.SectionCenterY = cy - dia / 2 - end.Bottom - Gap - section.Top - len / 2;
                // com o corte: isométrica entre a moldura e o corte, balão de propriedades em cima dela
                if (secL - 0.006 - (x0 + 0.003) >= 0.030)
                {
                    l.IsoBox = new[] { x0 + 0.003, Margin + 0.003, secL - 0.006, Math.Max(Margin + 0.02, top - 0.004 - IsoBalloonH) };
                    l.IsoBalloonAbove = true;
                }
            }
            return l;
        }

        /// <summary>Altura do balão de propriedades (5 linhas) quando ele vai acima da isométrica.</summary>
        public const double IsoBalloonH = 0.026;

        /// <summary>Altura mínima reservada para a isométrica embaixo das vistas (m).</summary>
        public const double IsoMin = 0.040;

        private static double Area(double[] b) => Math.Max(0, b[2] - b[0]) * Math.Max(0, b[3] - b[1]);
    }

    /// <summary>
    /// Monta o desenho 2D de uma peça torneada a partir do <see cref="TurnedDimensionPlan"/>:
    /// documento novo do template da casa, vista lateral com o eixo na horizontal, vista de topo
    /// por rebatimento e isométrica, e as cotas com a tolerância da cor.
    ///
    /// RECEITA COM (descoberta ao vivo no SE 2023, 2026-10-19 — cada item custou uma rodada):
    /// • A cota se prende à <c>Reference</c> da aresta da vista (<c>DVLine2d.Reference</c>), NÃO
    ///   ao DVLine2d: com o objeto cru a Solid Edge lê as coordenadas LOCAIS da vista como se
    ///   fossem da folha, e a cota vai parar no canto inferior esquerdo com valor sem sentido.
    ///   Os pontos de pega são em coordenadas da FOLHA (metros) = origem da vista + escala × local.
    /// • <c>DVLine2d.GetStartPoint/GetEndPoint</c> e <c>DrawingView.ModelToView</c> falam o mesmo
    ///   espaço LOCAL da vista (metros do modelo, sem escala) — é por eles que cada estação/Ø do
    ///   plano acha a sua aresta 2D, pela geometria.
    /// • <c>DrawingView.SetViewOrientation(vetor de vista, eixo X local)</c> põe o eixo da peça na
    ///   horizontal qualquer que seja o eixo no modelo.
    /// • Cota coordenada: <c>AddCoordinateOriginEx(ref, pega, texto)</c> — o 3º ponto (texto da
    ///   origem) ACIMA da vista faz a medida correr ao longo do eixo; ao lado dela mediria na
    ///   vertical. As demais: <c>AddCoordinateEx(origem, ref, pega, texto)</c>.
    /// • Ø simétrico: <c>AddSymmetricalDiameter(linhaDeCentro, ..., ref)</c> nasce medindo na
    ///   direção errada; inverter <c>MeasurementAxisDirection</c> dá o Ø. A linha de centro sai
    ///   de <c>CenterLines.Add(pontos)</c> — o <c>AddBetweenTwoLines</c> recusa (E_FAIL).
    /// • Ângulo entre as geratrizes do cone nasce suplementar (180,5°); inverter
    ///   <c>MeasureLineDirection</c> dá o incluído (0,5°).
    /// • Chanfro: <c>AddChamfer(linha vizinha, ..., linha do chanfro com keypoint)</c> — na
    ///   ordem contrária mede a vizinha. Nasce com <c>TrackDistance</c> = −123456 (sentinela) e o
    ///   texto vai parar fora da folha; 6 mm o põe junto do canto.
    /// LAYOUT = o do desenho à mão do Carlos (15142.101-CDT, lido ponto a ponto em 2026-10-19):
    /// • Ø: linha de cota VERTICAL fora da peça, em escadinha de 9 mm — as feições da metade direita
    ///   à direita da ponta, as da esquerda à esquerda, o Ø menor mais perto. O lado sai da pega na
    ///   linha de centro (a ponta dela daquele lado) e a distância é o <c>TrackDistance</c>, medido da
    ///   pega na feição. O Ø maior (flange) vai na vista de topo, como diâmetro circular.
    /// • Raios: pegam o arco de BAIXO; o rótulo desce em diagonal, ~11 mm por raio, da direita para
    ///   a esquerda (<c>SetKeyPoint</c> no joelho da linha de chamada).
    /// • Ângulo: arco no meio do cone (<c>TrackDistance</c> 0). Chanfro: chamada vertical para baixo.
    /// • Isométrica na mesma escala, com o balão de propriedades da peça.
    /// • Estilo: <c>dim.Style.Name = "PAN (mm)"</c> troca pelo estilo do template (o PAN mostra
    ///   0,5°; o ISO arredonda ângulo para grau inteiro). Tolerância com classe de ajuste usa
    ///   DisplayType 14 — o 9 (o do desenho à mão) grava os números mas não os mostra no PAN.
    /// • Carimbo: <c>UpdatePropertyTextCacheAndDisplay</c> depois do vínculo, senão "Erro: Sem
    ///   referência" em todo campo.
    /// Como a Solid Edge não acusa erro quando a cota pega a coisa errada, TODA cota é conferida
    /// contra o valor do 3D; a que não bate depois das inversões conhecidas é apagada e
    /// relatada — o desenho nunca sai com cota de valor errado.
    /// </summary>
    public static class TurnedDrawingBuilder
    {
        private const int DraftViewFront = 4;          // igFrontView
        private const int DraftViewIso = 9;            // igTopFrontRightView
        private const int FoldLeft = 4;                // igFoldLeft
        private const int DisplayTolerance = 2;        // igDimDisplayTypeTolerance
        private const int DisplayHoleShaftWithTol = 14; // igDimDisplayTypeHoleShaftWithTol: "Ø27 g6 (-0,01/-0,02)"
        private const int ChamferAlongAxis = 0;        // igDimChamferModeAlongAxis

        public static TurnedDrawingResult Create(object app, object part, TurnedProfile profile,
                                                 TurnedDimensionPlan plan, TurnedDrawingOptions options)
        {
            options = options ?? new TurnedDrawingOptions();
            var result = new TurnedDrawingResult();
            dynamic seApp = app;
            string partPath = (string)((dynamic)part).FullName;

            // --- documento
            dynamic draft = File.Exists(options.TemplatePath)
                ? seApp.Documents.Add("SolidEdge.DraftDocument", options.TemplatePath)
                : HouseTemplates.Add((object)seApp, HouseDocumentKind.Draft);
            result.Document = (object)draft;
            dynamic sheet = draft.ActiveSheet;
            double sheetW = (double)sheet.SheetSetup.SheetWidth, sheetH = (double)sheet.SheetSetup.SheetHeight;
            dynamic link = draft.ModelLinks.Add(partPath);

            // Face ZERO primeiro: as cotas no eixo partem dela e a referência B é ela.
            RevolvedFace zero = options.ZeroFaceId.HasValue ? TurnedZeroFace.Find(profile, options.ZeroFaceId.Value) : null;
            if (options.ZeroFaceId.HasValue && zero == null)
                result.Failed.Add($"face zero {options.ZeroFaceId}: não é face plana da peça — usada a ponta padrão");
            zero = zero ?? TurnedZeroFace.Default(profile);
            GdtPlan gdt = GdtPlan.Build(profile, zeroZ: zero?.Z0);

            // Corte A-A (Carlos, 14862.100, 2026-12-08): com furo/alojamento no eixo, o interno vai para um corte embaixo
            // da vista de topo, com os Ø, o ângulo e o GD&T dele; a lateral fica só com o de fora.
            bool hasSection = profile.InternalFaces.Any();
            List<FlatSpec> flatSpecs = FlatPlan.Build(profile);
            int internalDiams = hasSection ? plan.Diameters.Count(d => !d.Face.External) : 0;
            bool sideAngles = plan.Angles.Any(a => !hasSection || a.Face.External);
            double stationGap = sideAngles || plan.Chamfers.Count > 1 ? TurnedLayoutRules.StationGapFar : TurnedLayoutRules.StationGapNear;

            // --- escala e disposição (Carlos, 2026-12-08: aproveitar a folha como na chaparia): a maior escala da
            // casa em que a vista de topo e a lateral, com as faixas de cota em volta, cabem entre o carimbo e a
            // tabela de revisões; o conjunto fica centrado nessa faixa.
            double diaM = 2 * profile.RMax / 1000.0;
            List<CdtHoleGroup> holeGroups = CdtHolePlan.Build(profile);
            int axialGroups = holeGroups.Count(g => !g.Radial);
            // quadros das faces planas penduram nas cotas no eixo, em cima; embaixo fica só o símbolo A
            var sideRoom = TurnedLayoutRules.SideRoom(plan.Diameters.Count - internalDiams,
                                                      gdt.Frames.Count(f => f.Face.Kind != RevolvedKind.Plane && (!hasSection || f.Face.External)),
                                                      gdt.DatumA != null ? 1 : 0,
                                                      plan.Chamfers.Count > 0 || plan.Radii.Count > 0, holeGroups.Count(g => g.Radial), stationGap);
            var endRoom = TurnedLayoutRules.EndRoom(axialGroups, flatSpecs.Count(f => f.External), axialGroups > 0, flatSpecs.Count(f => !f.External));
            ViewRoom sectionRoom = hasSection
                ? TurnedLayoutRules.SectionRoom((internalDiams + 1) / 2 + (plan.Angles.Any(a => !a.Face.External) ? 1 : 0), internalDiams / 2,
                                                flatSpecs.Any(f => f.External && FlatStep(f, profile)))
                : null;
            TurnedLayout layout = TurnedLayoutRules.Plan(sheetW, sheetH, profile.Length, 2 * profile.RMax, sideRoom, endRoom, options.Scales, sectionRoom);
            double scale = layout.Scale;
            result.Scale = scale;
            Log.Info($"Desenho: disposição {ScaleText(scale)} (cabe: {layout.Fits}); lateral em x={layout.SideCenterX * 1000:0}, topo em x={layout.EndCenterX * 1000:0}, " +
                     $"linha de centro y={layout.CenterY * 1000:0} mm; isométrica em [{string.Join("; ", layout.IsoBox.Select(v => (v * 1000).ToString("0")))}].");
            if (!layout.Fits) result.Failed.Add($"nem a {ScaleText(scale)} tudo cabe com folga na folha — conferir a disposição");

            // --- vista lateral: eixo na horizontal e a face ZERO virada para a direita, como a peça
            // vista do torno — vale para qualquer eixo e posição da peça no modelo. Sem face plana,
            // a cabeça (o Ø maior) à esquerda, como no desenho à mão.
            var frame = zero != null
                ? ViewFrame.For(profile, headAtMaxZ: TurnedZeroFace.Facing(profile, zero) < 0)
                : ViewFrame.For(profile, HeadAtMaxZ(profile));
            Log.Info(zero != null ? $"Desenho: face zero {zero.Id} em Z={N(zero.Z0)}, virada para a direita." : "Desenho: peça sem face plana — origem pela regra antiga.");
            double sideX = layout.SideCenterX, sideY = layout.CenterY;
            dynamic views = sheet.DrawingViews;
            dynamic side = views.AddPartView(link, DraftViewFront, scale, sideX, sideY, 0);
            side.SetViewOrientation(frame.View[0], frame.View[1], frame.View[2],
                                    frame.LocalX[0], frame.LocalX[1], frame.LocalX[2]);
            // Furo/alojamento só aparece na vista lateral como aresta OCULTA — liga, senão as cotas
            // dos Ø internos não têm onde pegar.
            if (profile.Faces.Any(f => !f.External && f.Kind != RevolvedKind.Plane))
                try { side.Defaults_ShowHiddenEdges = true; } catch (Exception ex) { result.Failed.Add("arestas ocultas: " + Msg(ex)); }
            side.Update();
            // A orientação nova recentra a geometria; reposiciona a vista no ponto pedido.
            try { side.SetOrigin(sideX, sideY); } catch { }

            var map = new SideViewMap((object)side, profile, frame);
            // A origem da vista não é o centro da peça: mede onde a peça caiu e leva o centro dela ao ponto planejado.
            try
            {
                double dx = sideX - map.SheetX((map.LeftLocalX + map.RightLocalX) / 2), dy = sideY - map.SheetY(0);
                if (Math.Abs(dx) > 1e-4 || Math.Abs(dy) > 1e-4)
                {
                    SheetMetalDrawingBuilder.Move((object)side, dx, dy);
                    map = new SideViewMap((object)side, profile, frame);
                }
            }
            catch (Exception ex) { result.Failed.Add("posição da vista lateral: " + Msg(ex)); }
            Log.Info($"Desenho: escala {ScaleText(scale)}, folha {sheetW * 1000:0}×{sheetH * 1000:0} mm, " +
                     $"vista lateral com {map.Lines.Count} linha(s) e {map.Arcs.Count} arco(s).");

            // --- vista de topo (rebatida à esquerda, no lugar planejado) e isométrica
            object endView = null, isoView = null;
            try
            {
                endView = (object)views.AddByFold(side, FoldLeft, layout.EndCenterX, map.SheetY(0));
                double[] er = SheetMetalDrawingBuilder.ViewRange(endView);
                double ex0 = layout.EndCenterX - (er[0] + er[2]) / 2;
                if (Math.Abs(ex0) > 1e-4) SheetMetalDrawingBuilder.Move(endView, ex0, 0);
            }
            catch (Exception ex) { result.Failed.Add("vista de topo: " + Msg(ex)); }

            object sectionView = null; ViewFrame cutFrame = null;
            if (hasSection && endView != null && !double.IsNaN(layout.SectionCenterY))
            {
                try { sectionView = CreateSection(endView, profile, frame, layout, scale, out cutFrame, seApp); }
                catch (Exception ex) { result.Failed.Add("corte A-A: " + Msg(ex) + " — os Ø internos ficam na lateral"); sectionView = null; }
            }
            try
            {
                // Isométrica deitada, como a do Carlos — no 15142.101-CDT dá (0,577; 0,577; −0,577) / (−0,707; 0; −0,707).
                double[] box = layout.IsoBox;
                dynamic iso = views.AddPartView(link, DraftViewIso, scale, (box[0] + box[2]) / 2, (box[1] + box[3]) / 2, 0);
                // Em termos do X local da lateral (que aponta para a face zero): olhar =
                // vista + cima + X, X local = X − vista. Assim a isométrica acompanha a lateral em
                // qualquer eixo e com a peça de qualquer lado no modelo.
                double[] lx = frame.LocalX;
                double[] iv = Normalize(new[] { frame.View[0] + frame.Up[0] + lx[0], frame.View[1] + frame.Up[1] + lx[1], frame.View[2] + frame.Up[2] + lx[2] });
                double[] ix = Normalize(new[] { lx[0] - frame.View[0], lx[1] - frame.View[1], lx[2] - frame.View[2] });
                iso.SetViewOrientation(iv[0], iv[1], iv[2], ix[0], ix[1], ix[2]);
                iso.Update();
                // maior escala da casa que cabe na caixa (à esquerda do carimbo, com o balão ao lado), embaixo à esquerda
                double[] ir = SheetMetalDrawingBuilder.ViewRange((object)iso);
                double iw = ir[2] - ir[0], ih = ir[3] - ir[1];
                if (iw > 0 && ih > 0)
                {
                    iso.ScaleFactor = PlateDrawingRules.StandardAtMost(scale * Math.Min((box[2] - box[0]) / iw, (box[3] - box[1]) / ih));
                    try { seApp.DoIdle(); } catch { }
                    ir = SheetMetalDrawingBuilder.ViewRange((object)iso);
                }
                SheetMetalDrawingBuilder.Move((object)iso, box[0] - ir[0], box[1] - ir[1]);
                isoView = (object)iso;
            }
            catch (Exception ex) { result.Failed.Add("isométrica: " + Msg(ex)); }

            // --- cotas
            var dims = new DimensionWriter((object)sheet, map, options, result)
            {
                EndView = endView, IsoView = isoView, AllFaces = profile.Faces, DatumA = gdt.DatumA, StationGap = stationGap,
                IsoBalloonAbove = layout.IsoBalloonAbove,
            };
            if (sectionView != null)
                try { dims.SectionMap = new SideViewMap(sectionView, profile, cutFrame); dims.CutDir = cutFrame.Up; }
                catch (Exception ex) { result.Failed.Add("corte A-A (leitura): " + Msg(ex)); }
            bool axialHoles = profile.Holes.Any(h => !h.Radial);
            if (endView != null && axialHoles)
            {
                // furo axial que entra pela outra ponta só aparece na vista de topo como círculo OCULTO
                try { ((dynamic)endView).Defaults_ShowHiddenEdges = true; ((dynamic)endView).Update(); }
                catch (Exception ex) { result.Failed.Add("arestas ocultas na vista de topo: " + Msg(ex)); }
            }
            if (endView != null && (profile.Flats.Count > 0 || axialHoles))
                try { dims.EndMap = new SideViewMap(endView, profile, frame); }
                catch (Exception ex) { result.Failed.Add("vista de topo (chatos/furos): " + Msg(ex)); }
            dims.CenterLine();
            dims.Stations(plan, zero != null ? zero.Z0 : OriginZ(profile, plan, gdt, map));
            dims.Diameters(plan);
            dims.Flats(flatSpecs, profile);
            dims.Holes(holeGroups, profile, zero != null ? zero.Z0 : OriginZ(profile, plan, gdt, map));
            dims.EndBelowArrange();
            dims.CenterMarks(profile);
            dims.Section(plan, flatSpecs, profile);
            dims.Chamfers(plan);
            dims.Angles(plan);
            dims.Gdt(gdt);
            dims.Radii(plan);   // depois do GD&T: o rótulo desce além dos quadros de baixo
            if (isoView != null) GrowIso(isoView, (object)sheet, endView, layout.IsoBox, layout.IsoBalloonAbove ? TurnedLayoutRules.IsoBalloonH : 0, seApp, result);
            dims.PropertyBalloon();

            // O que não foi cotado (Torno: fora do eixo; CDT: fresado na face e fora dos limites) fica para o 3D.
            if (profile.HasUndrawn) UndrawnNote((object)sheet, sheetH, result);

            // Carimbo: os campos ligados às propriedades da peça só resolvem depois do vínculo.
            try { draft.UpdatePropertyTextCacheAndDisplay(); } catch { }
            SetScaleText((object)sheet, scale);
            FitWindow((object)seApp);

            result.Ok = true;
            result.Summary = Summarize(result, plan);
            Log.Info(result.Summary);
            return result;
        }

        /// <summary>
        /// "SCALE: 1:2" no carimbo é TEXTO FIXO do fundo da folha no template PanFlight — o Carlos
        /// corrige à mão para a escala real. Aqui ele sai certo: só o texto deste documento muda.
        /// </summary>
        /// <summary>
        /// Enquadra a folha na janela do desenho novo. Sem isso a janela pode abrir com zoom
        /// absurdo (0,00016 no 15335.105-CDT, em 16/11/2026): a folha vira um ponto e o
        /// desenho parece em branco. Com <c>SheetWindow.Fit()</c> o zoom foi a 78,9 e tudo apareceu.
        /// </summary>
        /// <summary>
        /// Nota "DEMAIS DETALHES CONFORME 3D" (Carlos, 2026-12-08) no canto superior esquerdo da folha — o inferior
        /// esquerdo é da isométrica. Vai quando há detalhe que o desenho não cota.
        /// </summary>
        private static void UndrawnNote(object sheet, double sheetH, TurnedDrawingResult result)
        {
            try
            {
                double c = SheetMetalDrawingRules.NotesCornerM;
                dynamic tb = ((dynamic)sheet).TextBoxes.Add(c, sheetH - c, 0.0);
                tb.Text = "NOTAS:\rDEMAIS DETALHES CONFORME 3D.";
                try
                {
                    dynamic ed = tb.Edit;
                    ed.SetSelect(0, ((string)tb.Text).Length, 5);   // seTextSelectAll
                    ed.TextSize = 0.003;
                }
                catch { }
                double[] g = SheetMetalDrawingBuilder.Range((object)tb);
                tb.Move(g[0], g[3], c, sheetH - c);   // canto de cima à esquerda da caixa no canto da folha
            }
            catch (Exception ex) { result.Failed.Add("nota de detalhes conforme 3D: " + Msg(ex)); }
        }

        /// <summary>Chato que não vai de ponta a ponta: a altura dele é cotada no corte (o "7" do 14862.100).</summary>
        internal static bool FlatStep(FlatSpec f, TurnedProfile p) =>
            f.A != null && f.A.AxialLength > 0.01 && f.A.AxialLength < p.Length - 0.01;

        /// <summary>
        /// Corte A-A pelo centro da vista de topo, na horizontal, com o corte embaixo dela — como o do Carlos no
        /// 14862.100 (2026-12-08). Receita medida no SE 2023: <c>DrawingView.CuttingPlanes.Add()</c> →
        /// <c>Profile.Lines2d.AddBy2Points</c> (coordenadas da FOLHA) → <c>ViewSide = 2</c> (olha para cima: corte
        /// embaixo) → <c>CreateView(0)</c> (nasce vazia, desatualizada) → <c>Update()</c>. Legenda no canto de cima à
        /// direita por <c>SetCaptionPosition</c>. <paramref name="cut"/>: o "para cima" do mapa do corte é a direção
        /// do modelo que anda na horizontal da vista de topo.
        /// </summary>
        private static object CreateSection(object endView, TurnedProfile p, ViewFrame frame, TurnedLayout layout, double scale,
                                            out ViewFrame cut, object app)
        {
            double[] c = Add(p.AxisPoint, Mul(p.AxisDir, (p.ZMin + p.ZMax) / 2));
            double[] cs = SheetOf(endView, c);
            double[][] cands = { frame.View, Mul(frame.View, -1), frame.Up, Mul(frame.Up, -1) };
            double[] cutDir = cands.OrderByDescending(d => SheetOf(endView, Add(c, Mul(d, 10)))[0] - cs[0]).First();
            double half = p.RMax / 1000.0 * scale + 0.004;

            dynamic cp = ((dynamic)endView).CuttingPlanes.Add();
            cp.Profile.Lines2d.AddBy2Points(cs[0] - half, cs[1], cs[0] + half, cs[1]);
            try { cp.ViewSide = 2; } catch { }   // igRightProfileSide
            dynamic sv = cp.CreateView(0);       // seDraftSectionViewTypeStandard
            sv.Update();
            try { ((dynamic)app).DoIdle(); } catch { }

            // centro da peça no corte → X da vista de topo, Y planejado
            double[] now = SheetOf((object)sv, c);
            SheetMetalDrawingBuilder.Move((object)sv, cs[0] - now[0], layout.SectionCenterY - now[1]);
            double lenS = p.Length / 1000.0 * scale;
            try { sv.SetCaptionPosition(cs[0] + p.RMax / 1000.0 * scale, layout.SectionCenterY + lenS / 2 + 0.008); } catch { }

            cut = new ViewFrame { View = frame.View, LocalX = p.AxisDir, Up = cutDir };
            Log.Info($"Desenho: corte A-A em y={layout.SectionCenterY * 1000:0} mm, direção do corte ({string.Join("; ", cutDir.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture)))}).");
            return (object)sv;
        }

        /// <summary>Ponto do modelo (mm) → folha (m) numa vista: origem + escala × ModelToView.</summary>
        private static double[] SheetOf(object view, double[] ptMm)
        {
            object[] o = Call(view, "GetOrigin", new object[] { 0.0, 0.0 }, 0, 1);
            object[] r = Call(view, "ModelToView", new object[] { ptMm[0] / 1000.0, ptMm[1] / 1000.0, ptMm[2] / 1000.0, 0.0, 0.0 }, 3, 4);
            double s = (double)((dynamic)view).ScaleFactor;
            return new[] { (double)o[0] + s * (double)r[3], (double)o[1] + s * (double)r[4] };
        }

        /// <summary>
        /// A caixa da isométrica vem da ESTIMATIVA das cotas da vista de topo, que é folgada; depois das cotas, a
        /// isométrica cresce até o que de fato está acima dela (vista de topo e cotas que caem sobre a caixa).
        /// No 14862.100 a caixa estimada tinha 37 mm de altura e o espaço real, ~70.
        /// </summary>
        private static void GrowIso(object isoView, object sheet, object endView, double[] box, double balloonH, object app, TurnedDrawingResult result)
        {
            try
            {
                double top = double.MaxValue;
                if (endView != null) top = SheetMetalDrawingBuilder.ViewRange(endView)[1];
                dynamic dims = ((dynamic)sheet).Dimensions;
                int n = (int)dims.Count;
                for (int i = 1; i <= n; i++)
                {
                    double[] g;
                    try { g = SheetMetalDrawingBuilder.Range((object)dims.Item(i)); } catch { continue; }
                    if (g[2] > box[0] && g[0] < box[2] && g[3] > box[1]) top = Math.Min(top, g[1]);
                }
                if (top == double.MaxValue) return;
                double[] nb = { box[0], box[1], box[2], top - 0.006 - balloonH };
                if (nb[3] - nb[1] <= box[3] - box[1] + 0.002) return;
                dynamic iso = isoView;
                double[] ir = SheetMetalDrawingBuilder.ViewRange(isoView);
                double iw = ir[2] - ir[0], ih = ir[3] - ir[1];
                if (iw <= 0 || ih <= 0) return;
                double sf = (double)iso.ScaleFactor;
                double want = PlateDrawingRules.StandardAtMost(sf * Math.Min((nb[2] - nb[0]) / iw, (nb[3] - nb[1]) / ih));
                if (want <= sf * 1.0001) return;
                iso.ScaleFactor = want;
                try { ((dynamic)app).DoIdle(); } catch { }
                ir = SheetMetalDrawingBuilder.ViewRange(isoView);
                SheetMetalDrawingBuilder.Move(isoView, nb[0] - ir[0], nb[1] - ir[1]);
                Log.Info($"Desenho: isométrica cresceu de {sf:0.###} para {want:0.###} (caixa real até y={nb[3] * 1000:0} mm).");
            }
            catch (Exception ex) { result.Failed.Add("isométrica (aumentar): " + Msg(ex)); }
        }

        internal static void FitWindow(object app)
        {
            try { ((dynamic)app).ActiveWindow.Fit(); }
            catch (Exception ex) { Log.Warn("Janela do desenho não enquadrada: " + Msg(ex)); }
        }

        internal static void SetScaleText(object sheet, double scale)
        {
            try
            {
                dynamic boxes = ((dynamic)sheet).Background.TextBoxes;
                for (int i = 1; i <= (int)boxes.Count; i++)
                {
                    dynamic t = boxes.Item(i);
                    string text = (string)t.Text;
                    if (text == null || !text.TrimStart().StartsWith("SCALE:", StringComparison.OrdinalIgnoreCase)) continue;
                    // Trocar .Text perde o formato (a caixa volta com a fonte padrão, maior, e sobe
                    // por cima do "NOME:"). Guarda tamanho e fonte e reaplica no texto todo.
                    double size = 0; string font = null; int vAlign = -1, just = -1;
                    try { dynamic e0 = t.Edit; e0.SetSelect(0, text.Length, 5); size = (double)e0.TextSize; font = (string)e0.Font; } catch { }
                    try { vAlign = (int)t.VerticalAlignment; just = (int)t.Justification; } catch { }
                    t.Text = "SCALE: " + ScaleText(scale);
                    // .Text zera o alinhamento (VerticalAlignment 1 / Justification 4 no template) e o
                    // texto sobe para a linha do "NOME:".
                    try { if (vAlign >= 0) t.VerticalAlignment = vAlign; if (just >= 0) t.Justification = just; } catch { }
                    try
                    {
                        dynamic e1 = t.Edit;
                        e1.SetSelect(0, ((string)t.Text).Length, 5);   // seTextSelectAll
                        if (size > 0) e1.TextSize = size;
                        if (!string.IsNullOrEmpty(font)) e1.Font = font;
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Log.Warn("Escala do carimbo não atualizada: " + Msg(ex)); }
        }

        /// <summary>A cabeça (face de maior raio) fica do lado de Z máximo do eixo?</summary>
        internal static bool HeadAtMaxZ(TurnedProfile p)
        {
            RevolvedFace head = p.Faces.Where(f => f.Kind != RevolvedKind.Plane)
                                       .OrderByDescending(f => f.RMax).ThenByDescending(GdtPlan.Area).FirstOrDefault();
            if (head == null) return true;
            return (head.Z0 + head.Z1) / 2 >= (p.ZMin + p.ZMax) / 2;
        }

        /// <summary>
        /// Origem das cotas no eixo: a referência B quando ela é uma das pontas (cota funcional, a
        /// partir do encosto); sem B, a ponta da DIREITA, como no desenho à mão.
        /// </summary>
        private static double OriginZ(TurnedProfile p, TurnedDimensionPlan plan, GdtPlan gdt, SideViewMap map)
        {
            if (gdt.DatumB != null && (Math.Abs(gdt.DatumB.Z0 - p.ZMin) < 0.01 || Math.Abs(gdt.DatumB.Z0 - p.ZMax) < 0.01))
                return gdt.DatumB.Z0;
            if (plan.Stations.Count == 0) return p.ZMin;
            return plan.Stations.OrderByDescending(st => map.LocalXOf(st.Z)).First().Z;
        }

        private static string Summarize(TurnedDrawingResult r, TurnedDimensionPlan plan)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Desenho criado: escala {ScaleText(r.Scale)}, {r.Created} cota(s).");
            if (r.Failed.Count > 0)
            {
                sb.AppendLine($"Não saíram ({r.Failed.Count}) — cotar à mão:");
                foreach (string f in r.Failed) sb.AppendLine("  • " + f);
            }
            if (plan.Skipped.Count > 0)
                sb.AppendLine($"Faces sem regra de cota ({plan.Skipped.Count}) — cotar à mão.");
            return sb.ToString();
        }

        public static string ScaleText(double s) =>
            s >= 1 ? $"{s.ToString("0.##", CultureInfo.InvariantCulture)}:1" : $"1:{(1 / s).ToString("0.##", CultureInfo.InvariantCulture)}";

        internal static string Msg(Exception ex) => (ex.InnerException ?? ex).Message;

        // ======================================================================= geometria da vista

        /// <summary>Como o sistema do eixo vira a vista lateral: direção de olhar, X local e "para cima".</summary>
        internal sealed class ViewFrame
        {
            public double[] View, LocalX, Up;

            /// <param name="headAtMaxZ">true = o Z máximo do eixo fica à ESQUERDA (o X local aponta para −eixo).</param>
            public static ViewFrame For(TurnedProfile p, bool headAtMaxZ = true)
            {
                double[] a = p.AxisDir;
                // Olha por um eixo do modelo perpendicular à peça (o "menos alinhado" com ela).
                double[][] cands = { new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 }, new double[] { 0, 0, 1 } };
                double[] e = cands.OrderBy(c => Math.Abs(Dot(c, a))).First();
                // Com chatos, olha DE FRENTE para o chato (o vetor de visada aponta para quem olha):
                // ele aparece inteiro na lateral, a silhueta de cima/baixo continua redonda (as cotas
                // de Ø pegam nela) e na vista de topo os chatos viram retas verticais.
                FlatFace flat = p.Flats.Where(f => f.Offset > 0).OrderBy(f => f.Id).FirstOrDefault()
                                ?? p.Flats.OrderBy(f => f.Id).FirstOrDefault();
                if (flat != null) e = flat.Normal;
                else if (p.PreferredView != null) e = p.PreferredView;   // torno: chato não cotado, mesma vista
                // CDT sem chato e com furo radial: olha de frente para o furo, que aparece como círculo na lateral.
                else
                {
                    CdtHole radial = p.Holes.Where(h => h.Radial).OrderByDescending(h => h.Diameter).FirstOrDefault();
                    if (radial != null) e = radial.Dir;
                }
                double[] v = Normalize(Sub(e, Mul(a, Dot(e, a))));
                double[] x = Mul(a, headAtMaxZ ? -1 : 1);   // X local = da esquerda para a direita da vista
                return new ViewFrame { View = v, LocalX = x, Up = Cross(v, x) };
            }
        }

        internal sealed class DvLine
        {
            public object Ref;
            public double X1, Y1, X2, Y2;   // local da vista, mm
            public bool Vertical => Math.Abs(X1 - X2) < 1e-3;
            public bool Horizontal => Math.Abs(Y1 - Y2) < 1e-3;
            public double MinX => Math.Min(X1, X2);
            public double MaxX => Math.Max(X1, X2);
            public double MinY => Math.Min(Y1, Y2);
            public double MaxY => Math.Max(Y1, Y2);
        }

        internal sealed class DvArc
        {
            public object Ref;
            public double Cx, Cy, R;       // local, mm
        }

        /// <summary>
        /// A vista lateral lida uma vez: as arestas 2D com coordenadas locais (mm) e a conversão
        /// eixo → local → folha. Toda busca de aresta é geométrica.
        /// </summary>
        internal sealed class SideViewMap
        {
            private readonly object _view;
            private readonly TurnedProfile _p;
            private readonly ViewFrame _f;
            public readonly double OriginX, OriginY, Scale;   // folha (m)
            public readonly List<DvLine> Lines = new List<DvLine>();
            public readonly List<DvArc> Arcs = new List<DvArc>();
            /// <summary>Círculos inteiros (furos vistos de frente, Ø sem chato na vista de topo).</summary>
            public readonly List<DvArc> Circles = new List<DvArc>();
            public const double Tol = 0.005; // mm

            public SideViewMap(object view, TurnedProfile p, ViewFrame f)
            {
                _view = view; _p = p; _f = f;
                dynamic v = view;
                object[] o = Call(view, "GetOrigin", new object[] { 0.0, 0.0 }, 0, 1);
                OriginX = (double)o[0]; OriginY = (double)o[1];
                Scale = (double)v.ScaleFactor;

                dynamic lines = v.DVLines2d;
                int n = (int)lines.Count;
                for (int i = 1; i <= n; i++)
                {
                    object l = lines.Item(i);
                    object[] s = Call(l, "GetStartPoint", new object[] { 0.0, 0.0 }, 0, 1);
                    object[] e = Call(l, "GetEndPoint", new object[] { 0.0, 0.0 }, 0, 1);
                    Lines.Add(new DvLine
                    {
                        Ref = (object)((dynamic)l).Reference,
                        X1 = (double)s[0] * 1000, Y1 = (double)s[1] * 1000, X2 = (double)e[0] * 1000, Y2 = (double)e[1] * 1000,
                    });
                }
                dynamic arcs = v.DVArcs2d;
                n = (int)arcs.Count;
                for (int i = 1; i <= n; i++)
                {
                    object a = arcs.Item(i);
                    object[] c = Call(a, "GetCenterPoint", new object[] { 0.0, 0.0 }, 0, 1);
                    Arcs.Add(new DvArc
                    {
                        Ref = (object)((dynamic)a).Reference,
                        Cx = (double)c[0] * 1000, Cy = (double)c[1] * 1000, R = (double)((dynamic)a).Radius * 1000,
                    });
                }
                try
                {
                    dynamic circles = v.DVCircles2d;
                    n = (int)circles.Count;
                    for (int i = 1; i <= n; i++)
                    {
                        object k = circles.Item(i);
                        object[] c = Call(k, "GetCenterPoint", new object[] { 0.0, 0.0 }, 0, 1);
                        Circles.Add(new DvArc
                        {
                            Ref = (object)((dynamic)k).Reference,
                            Cx = (double)c[0] * 1000, Cy = (double)c[1] * 1000, R = (double)((dynamic)k).Radius * 1000,
                        });
                    }
                }
                catch (Exception ex) { Log.Warn("Círculos da vista não lidos: " + Msg(ex)); }
            }

            /// <summary>Ponto (z no eixo, r para cima) → local da vista (mm).</summary>
            public void Local(double z, double r, out double lx, out double ly)
            {
                double[] pt = new double[3];
                for (int k = 0; k < 3; k++) pt[k] = (_p.AxisPoint[k] + z * _p.AxisDir[k] + r * _f.Up[k]) / 1000.0;
                object[] res = Call(_view, "ModelToView", new object[] { pt[0], pt[1], pt[2], 0.0, 0.0 }, 3, 4);
                lx = (double)res[3] * 1000; ly = (double)res[4] * 1000;
            }

            /// <summary>Local (mm) → folha (m), o espaço dos pontos de pega das cotas.</summary>
            /// <summary>Ponto qualquer do modelo (mm) → local da vista (mm).</summary>
            public void LocalOf(double[] ptMm, out double lx, out double ly)
            {
                object[] res = Call(_view, "ModelToView", new object[] { ptMm[0] / 1000.0, ptMm[1] / 1000.0, ptMm[2] / 1000.0, 0.0, 0.0 }, 3, 4);
                lx = (double)res[3] * 1000; ly = (double)res[4] * 1000;
            }

            public double SheetX(double lx) => OriginX + Scale * lx / 1000.0;
            public double SheetY(double ly) => OriginY + Scale * ly / 1000.0;

            public double LocalXOf(double z) { Local(z, 0, out double lx, out _); return lx; }

            /// <summary>Aresta vertical (perfil de plano ou transição) na posição z: a mais comprida.</summary>
            public DvLine VerticalAt(double z)
            {
                double lx = LocalXOf(z);
                return Lines.Where(l => l.Vertical && Math.Abs(l.X1 - lx) < Tol)
                            .OrderByDescending(l => l.MaxY - l.MinY).FirstOrDefault();
            }

            /// <summary>Geratriz de cima (y = +r) que cobre a posição z.</summary>
            public DvLine UpperGeneratrix(double z0, double z1, double rAt0, double rAt1)
            {
                Local(z0, rAt0, out double ax, out double ay);
                Local(z1, rAt1, out double bx, out double by);
                DvLine exact = Lines.FirstOrDefault(l => !l.Vertical &&
                    ((Near(l.X1, ax) && Near(l.Y1, ay) && Near(l.X2, bx) && Near(l.Y2, by)) ||
                     (Near(l.X1, bx) && Near(l.Y1, by) && Near(l.X2, ax) && Near(l.Y2, ay))));
                if (exact != null || !Near(ay, by)) return exact;
                // Cilindro com a silhueta partida (rasgo raso na ponta, 14862.100): a reta mais longa nessa altura,
                // dentro do trecho do cilindro.
                double lo = Math.Min(ax, bx) - Tol, hi = Math.Max(ax, bx) + Tol;
                return Lines.Where(l => l.Horizontal && Near(l.Y1, ay) && l.MinX >= lo && l.MaxX <= hi)
                            .OrderByDescending(l => l.MaxX - l.MinX).FirstOrDefault();
            }

            /// <summary>Geratriz de cima (não vertical) com uma ponta na posição z.</summary>
            public DvLine GeneratrixEndingAt(double z)
            {
                double lx = LocalXOf(z);
                return Lines.Where(l => !l.Vertical && ((Near(l.X1, lx) && l.Y1 > 0) || (Near(l.X2, lx) && l.Y2 > 0)))
                            .OrderByDescending(l => Math.Max(l.Y1, l.Y2)).FirstOrDefault();
            }

            public DvLine LowerGeneratrix(double z0, double z1, double rAt0, double rAt1) =>
                UpperGeneratrix(z0, z1, -rAt0, -rAt1);

            /// <summary>Arco do arredondamento (metade de cima).</summary>
            public DvArc FilletArc(RevolvedFace torus, bool below = false)
            {
                Local(torus.CenterZ, below ? -torus.MajorRadius : torus.MajorRadius, out double cx, out double cy);
                return Arcs.FirstOrDefault(a => Near(a.Cx, cx) && Near(a.Cy, cy) && Math.Abs(a.R - torus.MinorRadius) < Tol);
            }

            public double TopLocalY => Lines.Count == 0 ? 0 : Lines.Max(l => l.MaxY);
            public double BottomLocalY => Lines.Count == 0 ? 0 : Lines.Min(l => l.MinY);
            public double LeftLocalX => Lines.Count == 0 ? 0 : Lines.Min(l => l.MinX);
            public double RightLocalX => Lines.Count == 0 ? 0 : Lines.Max(l => l.MaxX);

            private static bool Near(double a, double b) => Math.Abs(a - b) < Tol;
        }

        // ======================================================================= cotas

        private sealed class DimensionWriter
        {
            private readonly dynamic _sheet;
            private readonly dynamic _dims;
            private readonly SideViewMap _m;
            private readonly TurnedDrawingOptions _o;
            private readonly TurnedDrawingResult _r;
            private object _centerLine;
            /// <summary>Fileira das cotas no eixo acima da peça (<see cref="TurnedLayoutRules.StationGapFar"/>: o vão fica para
            /// os ângulos e a chamada do chanfro de cima; sem eles, perto).</summary>
            public double StationGap { get; set; } = TurnedLayoutRules.StationGapFar;
            /// <summary>Balão de propriedades acima da isométrica (com o corte ao lado dela).</summary>
            public bool IsoBalloonAbove { get; set; }
            /// <summary>Corte A-A (eixo na vertical): os Ø, ângulos e GD&amp;T internos vão para ele.</summary>
            public SideViewMap SectionMap { get; set; }
            /// <summary>Direção do modelo que anda na horizontal do corte.</summary>
            public double[] CutDir { get; set; }
            private readonly HashSet<object> _sectionDims = new HashSet<object>();
            /// <summary>Escadinha de Ø (m de folha): 1ª linha a partir da ponta da peça, depois o passo.</summary>
            public const double FirstStep = 0.014, Pitch = 0.009;
            public object EndView, IsoView;
            /// <summary>Cota de Ø de cada face (para pendurar o GD&amp;T e o símbolo de referência nela).</summary>
            private readonly Dictionary<RevolvedFace, object> _diamDims = new Dictionary<RevolvedFace, object>();
            private readonly HashSet<object> _endViewDims = new HashSet<object>();

            public DimensionWriter(object sheet, SideViewMap map, TurnedDrawingOptions o, TurnedDrawingResult r)
            {
                _sheet = sheet; _dims = ((dynamic)sheet).Dimensions; _m = map; _o = o; _r = r;
            }

            /// <summary>
            /// Linha de centro PRESA às arestas das duas pontas da peça (AddByStartEnd): acompanha a
            /// vista e a peça. O estilo já a prolonga ~3,5 mm além de cada ponta (medido 2026-10-20).
            /// Sem as arestas, cai na linha solta de antes.
            /// </summary>
            public void CenterLine()
            {
                double y = _m.SheetY(0);
                DvLine l = EndEdge(_m.LeftLocalX), r = EndEdge(_m.RightLocalX);
                if (l != null && r != null)
                {
                    try
                    {
                        _centerLine = (object)_sheet.CenterLines.AddByStartEnd(
                            l.Ref, _m.SheetX(l.X1), y, 0.0, false, r.Ref, _m.SheetX(r.X1), y, 0.0, false);
                        return;
                    }
                    catch (Exception ex) { _r.Failed.Add("linha de centro presa às pontas (ficou solta): " + Msg(ex)); }
                }
                try
                {
                    _centerLine = (object)_sheet.CenterLines.Add(
                        _m.SheetX(_m.LeftLocalX) - 0.004, y, 0.0, _m.SheetX(_m.RightLocalX) + 0.004, y, 0.0);
                }
                catch (Exception ex) { _r.Failed.Add("linha de centro: " + Msg(ex)); }
            }

            /// <summary>Aresta vertical mais comprida na ponta (x local) que atravessa o eixo.</summary>
            private DvLine EndEdge(double localX) =>
                _m.Lines.Where(e => e.Vertical && Math.Abs(e.X1 - localX) < SideViewMap.Tol && e.MinY < 0 && e.MaxY > 0)
                        .OrderByDescending(e => e.MaxY - e.MinY).FirstOrDefault();

            // ---------------------------------------------------------------- estações no eixo

            public void Stations(TurnedDimensionPlan plan, double originZ)
            {
                if (plan.Stations.Count == 0) return;
                double textY = _m.SheetY(_m.TopLocalY) + StationGap;
                AxialStation o = plan.Stations.OrderBy(st => Math.Abs(st.Z - originZ)).First();
                StationRef originRef = StationEdge(o);
                if (originRef == null) { _r.Failed.Add($"origem das cotas no eixo (Z={N(o.Z)}): aresta não achada"); return; }

                dynamic origin;
                try
                {
                    // Texto da origem ACIMA da vista: é isso que faz a medida correr ao longo do eixo.
                    origin = _dims.AddCoordinateOriginEx(originRef.Ref, originRef.X, originRef.Y, 0.0, originRef.KeyPoint,
                                                         originRef.X, textY, 0.0);
                    _r.Created++;
                    _stationDims.Add(new StationDim { Z = o.Z, Dim = (object)origin, X = originRef.X });
                }
                catch (Exception ex) { _r.Failed.Add("origem das cotas no eixo: " + Msg(ex)); return; }

                foreach (AxialStation s in plan.Stations.Where(st => !ReferenceEquals(st, o)))
                {
                    string what = $"cota no eixo {N(Math.Abs(s.Z - o.Z))}";
                    StationRef e = StationEdge(s);
                    if (e == null) { _r.Failed.Add(what + ": aresta não achada na vista"); continue; }
                    dynamic d;
                    try { d = _dims.AddCoordinateEx(origin, e.Ref, e.X, e.Y, 0.0, e.KeyPoint, e.X, textY, 0.0); }
                    catch (Exception ex) { _r.Failed.Add(what + ": " + Msg(ex)); continue; }
                    if (!Check((object)d, Math.Abs(s.Z - o.Z), what)) continue;
                    _stationDims.Add(new StationDim { Z = s.Z, Dim = (object)d, X = e.X });
                    // Posição de face colorida leva a tolerância da cor (coluna de eixos/ressaltos) —
                    // só os afastamentos: classe de ajuste (g6/H7) é de Ø, não de comprimento.
                    ApplyTolerance((object)d, s.Finish, true, withFit: false);
                }
            }

            private sealed class StationRef { public object Ref; public double X, Y; public bool KeyPoint; }

            /// <summary>Cota no eixo de cada estação e o X (folha) da linha de chamada dela.</summary>
            private sealed class StationDim { public double Z; public object Dim; public double X; }
            private readonly List<StationDim> _stationDims = new List<StationDim>();

            /// <summary>
            /// Onde pegar a estação: a aresta vertical (perfil de plano/transição) ou, quando a mudança
            /// é só de COR no mesmo diâmetro (faixa verde do pino), a PONTA da geratriz — ali não há
            /// aresta visível na vista, mas cada face tem a sua linha de silhueta.
            /// </summary>
            private StationRef StationEdge(AxialStation s)
            {
                DvLine v = _m.VerticalAt(s.Z);
                if (v != null) return new StationRef { Ref = v.Ref, X = _m.SheetX(v.X1), Y = _m.SheetY(v.MaxY) };
                DvLine g = _m.GeneratrixEndingAt(s.Z);
                if (g == null) return null;
                double lx = _m.LocalXOf(s.Z);
                double ly = Math.Abs(g.X1 - lx) < SideViewMap.Tol ? g.Y1 : g.Y2;
                return new StationRef { Ref = g.Ref, X = _m.SheetX(lx), Y = _m.SheetY(ly), KeyPoint = true };
            }

            // ---------------------------------------------------------------- diâmetros

            public void Diameters(TurnedDimensionPlan plan)
            {
                if (_centerLine == null) { foreach (DiameterSpec d in plan.Diameters) _r.Failed.Add($"Ø{N(d.Diameter)}: sem linha de centro"); return; }

                // O Ø do flange (maior cilindro) vai na vista de topo, como no desenho à mão.
                // Só quando o trecho é curto demais para uma cota na lateral (o flange de 2,65 mm do
                // CDT); um pino de Ø constante fica com o Ø na lateral, onde o GD&T dele cabe.
                DiameterSpec flange = plan.Diameters.Where(d => d.Face.Kind == RevolvedKind.Cylinder)
                                                    .OrderByDescending(d => d.Radius).FirstOrDefault();
                if (flange != null && flange.Face.Length * _m.Scale > 8.0) flange = null;
                if (flange != null && EndView != null && EndViewDiameter(flange)) { }
                else flange = null;

                double center = _m.SheetX((_m.LeftLocalX + _m.RightLocalX) / 2);
                double left = _m.SheetX(_m.LeftLocalX), right = _m.SheetX(_m.RightLocalX);
                var specs = plan.Diameters.Where(d => !ReferenceEquals(d, flange) && (SectionMap == null || d.Face.External)).ToList();
                // face de ponta a ponta (centrada) vai à esquerda: a face zero, o B e o chanfro ficam à direita (Carlos, 14862.100)
                var rightSide = specs.Where(d => FaceCenterX(d.Face) > center + 1e-4).OrderBy(d => d.Diameter).ToList();
                var leftSide = specs.Where(d => FaceCenterX(d.Face) <= center + 1e-4).OrderBy(d => d.Diameter).ToList();
                Ladder(rightSide, right, +1);
                Ladder(leftSide, left, -1);
            }

            /// <summary>Face da referência A: o símbolo pendura na ponta da cota de Ø dela.</summary>
            public RevolvedFace DatumA { get; set; }

            /// <summary>
            /// Escadinha de Ø para fora da ponta. Depois da cota da referência A o passo cresce:
            /// o símbolo pendura do lado de fora da linha (~6 mm) e cairia em cima do texto da próxima.
            /// </summary>
            private void Ladder(List<DiameterSpec> specs, double edge, int side)
            {
                double offset = FirstStep;
                foreach (DiameterSpec spec in specs)
                {
                    SideDiameter(spec, edge + side * offset, side);
                    offset += Pitch + (ReferenceEquals(spec.Face, DatumA) ? DatumRoom : 0);
                }
            }

            private const double DatumRoom = 0.007;

            /// <summary>Guarda a cota para a face e para as faces iguais que ela representa ("2x").</summary>
            private void Remember(DiameterSpec spec, object dim)
            {
                _diamDims[spec.Face] = dim;
                if (spec.Count > 1)
                    foreach (RevolvedFace f in AllFaces)
                        if (f.Kind == RevolvedKind.Cylinder && Math.Abs(f.R0 - spec.Radius) < 0.005 && ReferenceEquals(f.Finish, spec.Finish))
                            if (!_diamDims.ContainsKey(f)) _diamDims[f] = dim;
            }

            public List<RevolvedFace> AllFaces { get; set; } = new List<RevolvedFace>();

            private double FaceCenterX(RevolvedFace f) => (_m.SheetX(_m.LocalXOf(f.Z0)) + _m.SheetX(_m.LocalXOf(f.Z1))) / 2;

            /// <summary>Ø simétrico com a linha de cota em <paramref name="lineX"/> (folha), do lado <paramref name="side"/>.</summary>
            private void SideDiameter(DiameterSpec spec, double lineX, int side)
            {
                string what = $"Ø{N(spec.Diameter)}";
                RevolvedFace f = spec.Face;
                DvLine line = _m.UpperGeneratrix(f.Z0, f.Z1, f.R0, f.R1);
                if (line == null) { _r.Failed.Add(what + ": geratriz não achada na vista"); return; }

                double pickZ; bool keyPoint;
                if (f.Kind == RevolvedKind.Cylinder) { pickZ = (f.Z0 + f.Z1) / 2; keyPoint = false; }
                else { pickZ = Math.Abs(spec.Z - f.Z0) < Math.Abs(spec.Z - f.Z1) ? f.Z0 : f.Z1; keyPoint = true; }
                double rAtPick = f.Kind == RevolvedKind.Cylinder ? f.R0 : (pickZ == f.Z0 ? f.R0 : f.R1);
                _m.Local(pickZ, rAtPick, out double lx, out double ly);
                double pickX = _m.SheetX(lx);
                // silhueta partida (geratriz achada pela reta mais longa): pega no meio da reta que existe
                if (f.Kind == RevolvedKind.Cylinder && (lx < line.MinX || lx > line.MaxX)) pickX = _m.SheetX((line.X1 + line.X2) / 2);

                // A pega na linha de centro decide o LADO: a ponta dela do lado da escadinha.
                // Dentro do prolongamento de ~3,5 mm da linha de centro presa às pontas.
                double clX = side > 0 ? _m.SheetX(_m.RightLocalX) + 0.002 : _m.SheetX(_m.LeftLocalX) - 0.002;
                dynamic d;
                try
                {
                    d = _dims.AddSymmetricalDiameter(_centerLine, clX, _m.SheetY(0), 0.0, false,
                                                     line.Ref, pickX, _m.SheetY(ly), 0.0, keyPoint);
                }
                catch (Exception ex) { _r.Failed.Add(what + ": " + Msg(ex)); return; }

                if (!Check((object)d, 2 * rAtPick, what, dd => dd.MeasurementAxisDirection = !(bool)dd.MeasurementAxisDirection)) return;
                if (spec.Count > 1) TrySet(() => d.PrefixString = spec.Count + "x ");
                SetStyle((object)d, StylePan);
                ApplyTolerance((object)d, spec.Finish, f.External);
                TrySet(() => d.DisplayHalf = true);   // linha de cota inteira, com as duas setas
                Remember(spec, (object)d);
                // Positivo leva a linha para a ESQUERDA da pega; negativo, para a direita.
                // A SE prende a pega na PONTA da geratriz (k1), não onde clicamos: a distância sai dela.
                double attachX = KeyX((object)d, 1);
                if (double.IsNaN(attachX)) attachX = pickX;
                // k4 = ponta da linha de cota; confere só o LADO e inverte se precisar.
                PlaceAndVerify((object)d, attachX - lineX, kd => Math.Sign(KeyX(kd, 4) - attachX) == Math.Sign(lineX - attachX));
            }

            // ---------------------------------------------------------------- chatos

            /// <summary>A vista de topo lida como a lateral (arestas e ModelToView).</summary>
            public SideViewMap EndMap { get; set; }

            /// <summary>
            /// Cotas dos chatos na vista de topo, onde eles aparecem como retas (de lado): entre os dois
            /// planos do par, ou do chato ao centro. Linha de cota para fora da vista, uma atrás da outra.
            /// </summary>
            public void Flats(List<FlatSpec> specs, TurnedProfile p)
            {
                if (specs.Count == 0) return;
                if (EndMap == null) { foreach (FlatSpec s in specs) _r.Failed.Add($"chato {N(s.Value)}: sem vista de topo"); return; }
                double[] c = Add(p.AxisPoint, Mul(p.AxisDir, (p.ZMin + p.ZMax) / 2));
                EndMap.LocalOf(c, out double cx, out double cy);
                double rSheet = p.RMax / 1000.0 * EndMap.Scale;
                // fileira POR DIREÇÃO: um rasgo na diagonal não empurra a cota de baixo (14862.100: 50 embaixo, 3 e 6 na diagonal)
                var rows = new Dictionary<string, int>();
                int below = 0;
                foreach (FlatSpec s in specs)
                {
                    string what = s.B != null ? $"{N(s.Value)} {(s.External ? "entre chatos" : "largura do rasgo")}" : $"{N(s.Value)} do eixo ao chato";
                    DvLine la = FlatLine(s.A, c, out double ux, out double uy);
                    if (la == null) { _r.Failed.Add(what + ": reta do chato não achada na vista de topo"); continue; }
                    double ax = (la.X1 + la.X2) / 2, ay = (la.Y1 + la.Y2) / 2;

                    // Pares de cliques, em ordem (mesma regra da Chaparia, SheetMetalDrawingRules.PickOrder):
                    // a SE escolhe o eixo da cota pelos cliques e às vezes mede o comprimento da reta
                    // (12,845 em vez de 26 no 15428.309, 2026-12-04). Fica o 1º par cujo valor bate.
                    object refB;
                    var picks = new List<double[]>();   // ax, ay, aKey, bx, by, bKey (local, mm)
                    if (s.B != null)
                    {
                        DvLine lb = FlatLine(s.B, c, out _, out _);
                        if (lb == null) { _r.Failed.Add(what + ": reta do 2º chato não achada na vista de topo"); continue; }
                        refB = lb.Ref;
                        Foot(lb, ax, ay, out double fx, out double fy);
                        picks.Add(new[] { ax, ay, 0, fx, fy, 0 });
                        picks.Add(new[] { ax, ay, 0, lb.X1, lb.Y1, 1 });
                        picks.Add(new[] { ax, ay, 0, lb.X2, lb.Y2, 1 });
                        picks.Add(new[] { la.X1, la.Y1, 1, (lb.X1 + lb.X2) / 2, (lb.Y1 + lb.Y2) / 2, 0 });
                        picks.Add(new[] { la.X2, la.Y2, 1, (lb.X1 + lb.X2) / 2, (lb.Y1 + lb.Y2) / 2, 0 });
                        // a escolha da SE depende de onde os cliques caem na folha (o 6 do 14862.100 falhou com a vista
                        // 5 mm ao lado): mais dois pares, a 1/4 e 3/4 da reta, com o pé no outro chato
                        foreach (double t in new[] { 0.25, 0.75 })
                        {
                            double qx = la.X1 + t * (la.X2 - la.X1), qy = la.Y1 + t * (la.Y2 - la.Y1);
                            Foot(lb, qx, qy, out double gx, out double gy);
                            picks.Add(new[] { qx, qy, 0, gx, gy, 0 });
                        }
                    }
                    else
                    {
                        DvArc arc = EndMap.Arcs.Where(a => Math.Abs(a.Cx - cx) < 0.01 && Math.Abs(a.Cy - cy) < 0.01)
                                               .OrderByDescending(a => a.R).FirstOrDefault();
                        if (arc == null) { _r.Failed.Add(what + ": arco do centro não achado na vista de topo"); continue; }
                        refB = arc.Ref;
                        picks.Add(new[] { ax, ay, 0, cx, cy, 1 });   // ponto-chave do arco = centro
                    }

                    dynamic d = null;
                    var seen = new List<string>();
                    foreach (double[] k in picks)
                    {
                        dynamic t;
                        try
                        {
                            t = _dims.AddDistanceBetweenObjects(la.Ref, EndMap.SheetX(k[0]), EndMap.SheetY(k[1]), 0.0, k[2] > 0,
                                                                refB, EndMap.SheetX(k[3]), EndMap.SheetY(k[4]), 0.0, k[5] > 0);
                        }
                        catch (Exception ex) { seen.Add(Msg(ex)); continue; }
                        double got = Value(t);
                        if (Math.Abs(got - s.Value) <= _o.CheckToleranceMm)
                        {
                            d = t;
                            Log.Info($"Chato {what}: par de cliques {picks.IndexOf(k) + 1} de {picks.Count}.");
                            break;
                        }
                        seen.Add(N(got));
                        try { t.Delete(); } catch { }
                    }
                    if (d == null) { _r.Failed.Add($"{what}: a cota mediu {string.Join("/", seen)} — cotar à mão"); continue; }
                    _r.Created++;
                    SetStyle((object)d, StylePan);
                    ApplyTolerance((object)d, s.Finish, s.External, withFit: false);

                    // Linha de cota perpendicular à medida (u) e fora da vista. Entre chatos (de fora): para baixo (ou
                    // para a direita), na fileira com as posições dos furos. Rasgo: para o lado LIVRE, em cima (ou à
                    // esquerda), com a profundidade — o Carlos levou o 3 e o 6 do 14862.100 para cima à esquerda.
                    double wx = -uy, wy = ux;
                    if (wy > 1e-6 || (Math.Abs(wy) <= 1e-6 && wx < 0)) { wx = -wx; wy = -wy; }
                    if (s.External)
                    {
                        double px = -wy, py = wx;   // ao longo da medida
                        double a0 = KeyX((object)d, 0) * px + KeyY((object)d, 0) * py, a2 = KeyX((object)d, 2) * px + KeyY((object)d, 2) * py;
                        Defer((object)d, wx, wy, EndMap.SheetX(cx), EndMap.SheetY(cy), rSheet,
                              double.IsNaN(a0) || double.IsNaN(a2) ? -1 : Math.Min(a0, a2), double.IsNaN(a0) || double.IsNaN(a2) ? 1 : Math.Max(a0, a2));
                        continue;
                    }
                    wx = -wx; wy = -wy;
                    double prof = s.A?.AxialLength ?? 0;
                    if (prof > 0.001 && prof < p.Length - 0.01) TrySet(() => d.SubfixString = $"PROF. {N(prof)}");
                    string dirKey = $"{Math.Round(wx, 1)};{Math.Round(wy, 1)}";
                    rows.TryGetValue(dirKey, out int row);
                    double target = EndMap.SheetX(cx) * wx + EndMap.SheetY(cy) * wy + rSheet + 0.016 + row * 0.018;
                    PlaceAcross((object)d, wx, wy, target);
                    rows[dirKey] = row + 1;
                }
                EndBelowRows = below;
            }

            /// <summary>
            /// Reta da vista de topo que é o chato visto de lado: as duas pontas a <see cref="FlatFace.Offset"/>
            /// do centro na direção da normal. Devolve também essa direção (local, unitária).
            /// </summary>
            private DvLine FlatLine(FlatFace f, double[] c, out double ux, out double uy)
            {
                EndMap.LocalOf(Add(c, Mul(f.Normal, f.Offset)), out double fx, out double fy);
                EndMap.LocalOf(Add(c, Mul(f.Normal, f.Offset + 10)), out double tx, out double ty);
                ux = tx - fx; uy = ty - fy;
                double len = Math.Sqrt(ux * ux + uy * uy);
                if (len < 1e-6) return null;
                ux /= len; uy /= len;
                double ux0 = ux, uy0 = uy;
                return EndMap.Lines.Where(l => Math.Abs((l.X1 - fx) * ux0 + (l.Y1 - fy) * uy0) < 0.01 &&
                                               Math.Abs((l.X2 - fx) * ux0 + (l.Y2 - fy) * uy0) < 0.01)
                                   .OrderByDescending(l => Math.Pow(l.X2 - l.X1, 2) + Math.Pow(l.Y2 - l.Y1, 2)).FirstOrDefault();
            }

            private static void Foot(DvLine l, double px, double py, out double x, out double y)
            {
                double dx = l.X2 - l.X1, dy = l.Y2 - l.Y1, len2 = dx * dx + dy * dy;
                double t = len2 < 1e-12 ? 0 : ((px - l.X1) * dx + (py - l.Y1) * dy) / len2;
                x = l.X1 + t * dx; y = l.Y1 + t * dy;
            }

            /// <summary>Linha de cota (ponto-chave 4) em <paramref name="target"/> na direção w; o sinal do TrackDistance é conferido.</summary>
            private static void PlaceAcross(object dimObj, double wx, double wy, double target)
            {
                dynamic d = dimObj;
                try
                {
                    double k1 = KeyX(dimObj, 1) * wx + KeyY(dimObj, 1) * wy;
                    foreach (int sign in new[] { 1, -1 })
                    {
                        d.TrackDistance = sign * (target - k1);
                        double k4 = KeyX(dimObj, 4) * wx + KeyY(dimObj, 4) * wy;
                        if (Math.Abs(k4 - target) < 0.002) return;
                    }
                    // Nenhum dos dois sinais: mede a resposta (k4 é linear no TrackDistance) e resolve. Cota entre dois
                    // pontos-chave (posição de furo, 14862.100) não segue a regra de k1 acima. Com TrackDistance = 0 a
                    // cota fica degenerada e os pontos-chave voltam zerados: amostra em 0,01 e 0,02.
                    d.TrackDistance = 0.01;
                    double p1 = KeyX(dimObj, 4) * wx + KeyY(dimObj, 4) * wy;
                    d.TrackDistance = 0.02;
                    double p2 = KeyX(dimObj, 4) * wx + KeyY(dimObj, 4) * wy;
                    double slope = (p2 - p1) / 0.01;
                    double t = Math.Abs(slope) > 1e-6 ? 0.01 + (target - p1) / slope : 0.01;
                    d.TrackDistance = Math.Abs(t) < 1e-4 ? 1e-4 : t;
                }
                catch { }
            }

            // ---------------------------------------------------------------- furos do CDT

            /// <summary>
            /// Furos do CDT (Carlos, 2026-12-08). Axial: na vista de topo, Ø de cada trecho com "Nx" e a profundidade
            /// embaixo do valor, e a posição do centro do furo a partir do centro da peça (na horizontal e/ou vertical).
            /// Radial: na vista lateral, quando o furo está de frente (círculo), Ø e posição no eixo a partir da face zero.
            /// Toda cota é conferida contra o 3D.
            /// </summary>
            public void Holes(List<CdtHoleGroup> groups, TurnedProfile p, double originZ)
            {
                int leftRow = 0, belowRow = EndBelowRows, sideRow = 0;
                foreach (CdtHoleGroup g in groups)
                {
                    try
                    {
                        if (g.Radial) RadialHole(g, p, originZ, ref sideRow);
                        else AxialHole(g, p, ref leftRow, ref belowRow);
                    }
                    catch (Exception ex) { _r.Failed.Add($"furo {g.Describe()}: {Msg(ex)}"); }
                }
            }

            /// <summary>Fileiras de cota já usadas embaixo da vista de topo (os chatos vêm antes dos furos).</summary>
            public int EndBelowRows { get; private set; }

            /// <summary>Pontas das chamadas de Ø já postas na vista de topo (folha), para a próxima não cair em cima.</summary>
            private readonly List<double[]> _knees = new List<double[]>();

            private void AxialHole(CdtHoleGroup g, TurnedProfile p, ref int leftRow, ref int belowRow)
            {
                string what = "furo " + g.Describe();
                if (EndMap == null) { _r.Failed.Add(what + ": sem vista de topo — cotar à mão"); return; }
                double[] c = Add(p.AxisPoint, Mul(p.AxisDir, (p.ZMin + p.ZMax) / 2));
                EndMap.LocalOf(c, out double cx, out double cy);

                // representante: o furo do grupo mais perto de um eixo da vista (uma cota de posição só)
                CdtHole rep = null; DvArc circle = null; double hx = 0, hy = 0, score = double.MaxValue;
                foreach (CdtHole h in g.Members)
                {
                    EndMap.LocalOf(h.Point, out double x, out double y);
                    DvArc k = HoleCircle(EndMap, x, y, h.Diameter);
                    if (k == null) continue;
                    double sc = Math.Min(Math.Abs(x - cx), Math.Abs(y - cy));
                    if (sc < score) { score = sc; rep = h; circle = k; hx = x; hy = y; }
                }
                if (rep == null) { _r.Failed.Add(what + ": círculo do furo não achado na vista de topo — cotar à mão"); return; }

                double rSheet = p.RMax / 1000.0 * EndMap.Scale;
                double csx = EndMap.SheetX(cx), csy = EndMap.SheetY(cy);
                string spacing = g.EvenlySpaced && g.Count > 2 ? $" - {g.Count}x A {N(360.0 / g.Count)}°" : "";

                // Chamadas como o Carlos afinou no 14862.100 (2026-12-08): saem do furo para FORA da peça na direção
                // do raio, com o texto deitado (Style.TextOrientation = 1); perto da vertical a chamada tomba 45° para
                // o lado livre. O furo do grupo é o mais perto da diagonal de cima à direita que não bata nas pontas
                // já usadas; rebaixo e furo saem do MESMO furo, o 2º Ø girado 30° e um pouco mais perto.
                var members = new List<double[]>();      // local x, y; folha x, y
                foreach (CdtHole h in g.Members)
                {
                    EndMap.LocalOf(h.Point, out double x, out double y);
                    if (HoleCircle(EndMap, x, y, h.Diameter) != null) members.Add(new[] { x, y, EndMap.SheetX(x), EndMap.SheetY(y) });
                }
                if (members.Count == 0) { _r.Failed.Add(what + ": círculo do furo não achado na vista de topo"); return; }
                int bestM = 0; double bestPhi = 0, bestScore = double.MinValue;
                for (int m = 0; m < members.Count; m++)
                {
                    double phi = CalloutAngle(members[m][2] - csx, members[m][3] - csy, csx);
                    double[] knee = Knee(members[m][2], members[m][3], phi, csx, csy, rSheet + 0.018);
                    double radialPhi = Math.Atan2(members[m][3] - csy, members[m][2] - csx);
                    double sc = Math.Cos(radialPhi - Math.PI / 4);
                    if (Math.Abs(Math.Cos(radialPhi)) < 0.34) sc -= 0.5;   // chamada que precisaria tombar perde para a de lado
                    if (KneeClash(knee)) sc -= 3;
                    if (sc > bestScore) { bestScore = sc; bestM = m; bestPhi = phi; }
                }
                double hsx = members[bestM][2], hsy = members[bestM][3];
                for (int i = 0; i < rep.Diameters.Count; i++)
                {
                    double dia = rep.Diameters[i];
                    bool last = i == rep.Diameters.Count - 1;
                    double phi = i == 0 ? bestPhi : bestPhi + (Math.Cos(bestPhi) >= 0 ? -1 : 1) * i * Math.PI / 6;
                    double reach = rSheet + (i == 0 ? 0.018 : 0.014);
                    double[] knee = Knee(hsx, hsy, phi, csx, csy, reach);
                    for (int t = 0; t < 4 && KneeClash(knee); t++) { reach += 0.010; knee = Knee(hsx, hsy, phi, csx, csy, reach); }

                    DvArc k = HoleCircle(EndMap, members[bestM][0], members[bestM][1], dia);
                    if (k == null) { _r.Failed.Add($"Ø{N(dia)} do {what}: círculo não achado na vista de topo"); continue; }
                    dynamic d = _dims.AddRadialDiameter(k.Ref);
                    if (!Check((object)d, dia, $"Ø{N(dia)} ({what})")) continue;
                    SetStyle((object)d, StylePan);
                    if (g.Count > 1) TrySet(() => d.PrefixString = g.Count + "x ");
                    // o menor Ø é o furo de fato (PASSANTE ou a profundidade); o maior é rebaixo, com a profundidade dele
                    double depth = i < rep.DiameterDepths.Count ? rep.DiameterDepths[i] : 0;
                    string sub = last ? (rep.Through ? "PASSANTE" : $"PROF. {N(rep.Depth)}") + spacing
                                      : depth > 0.01 ? $"PROF. {N(depth)}" : "";
                    if (sub.Length > 0) TrySet(() => d.SubfixString = sub);
                    ApplyTolerance((object)d, rep.Finish, external: false);
                    _endViewDims.Add((object)d);
                    _knees.Add(knee);
                    try
                    {
                        TrySet(() => d.TerminatorPosition = false);
                        TrySet(() => d.BreakPosition = 3);
                        d.SetKeyPoint(3, knee[0], knee[1], 0.0);
                        // texto deitado DEPOIS da ponta: antes dela, à esquerda, o texto fica do lado de dentro (sobre a peça).
                        // Dimension.Style é a cópia da cota: não mexe nas outras (14862.100, 2026-12-08).
                        TrySet(() => d.Style.TextOrientation = 1);   // igDimStyleTextHorizontal
                    }
                    catch (Exception ex) { _r.Failed.Add($"Ø{N(dia)} ({what}): texto não foi para fora ({Msg(ex)}) — ajustar à mão"); }
                    Log.Info($"Desenho: Ø{N(dia)} ({what}) pelo furo {bestM + 1}/{members.Count}, chamada a {phi * 180 / Math.PI:0}°.");
                }

                // posição: do centro da peça ao centro do furo, na horizontal e/ou na vertical da vista
                object center = EndMap.Circles.Concat(EndMap.Arcs)
                                      .Where(a => Math.Abs(a.Cx - cx) < 0.01 && Math.Abs(a.Cy - cy) < 0.01)
                                      .OrderByDescending(a => a.R).Select(a => a.Ref).FirstOrDefault();
                if (center == null) { _r.Failed.Add(what + ": círculo/arco do centro não achado na vista de topo — posição à mão"); return; }
                double dx = Math.Abs(hx - cx), dy = Math.Abs(hy - cy), radial = Math.Sqrt(dx * dx + dy * dy);
                var wanted = new List<bool>();          // true = medida na horizontal
                if (dx > 0.01) wanted.Add(true);
                if (dy > 0.01) wanted.Add(false);
                foreach (bool horiz in wanted)
                {
                    double expected = horiz ? dx : dy;
                    dynamic d = _dims.AddDistanceBetweenObjects(center, EndMap.SheetX(cx), EndMap.SheetY(cy), 0.0, true,
                                                                circle.Ref, EndMap.SheetX(hx), EndMap.SheetY(hy), 0.0, true);
                    // Entre dois centros a SE mede ALINHADO (o raio da furação, 18,03 no 14862.100). Eixo explícito
                    // (igDimAxisModeExplicit) mede na horizontal/vertical da folha; MeasurementAxisDirection escolhe qual.
                    TrySet(() => d.MeasurementAxisEx = 3);
                    double got = Value(d);
                    if (Math.Abs(got - expected) > _o.CheckToleranceMm)
                    {
                        try { d.MeasurementAxisDirection = !(bool)d.MeasurementAxisDirection; } catch { }
                        got = Value(d);
                    }
                    bool aligned = Math.Abs(got - radial) <= _o.CheckToleranceMm && wanted.Count > 1;
                    if (Math.Abs(got - expected) > _o.CheckToleranceMm && !aligned)
                    {
                        _r.Failed.Add($"posição do {what}: a cota mediu {N(got)} e o 3D diz {N(expected)} — apagada");
                        try { d.Delete(); } catch { }
                        continue;
                    }
                    _r.Created++;
                    SetStyle((object)d, StylePan);
                    if (aligned)
                    {
                        // a SE mediu o raio da furação (do centro ao furo): linha de cota paralela, logo ao lado
                        double ux = (hx - cx) / radial, uy = (hy - cy) / radial;
                        double px = -uy, py = ux;
                        if (py < 0 || (Math.Abs(py) < 1e-9 && px < 0)) { px = -px; py = -py; }
                        PlaceAcross((object)d, px, py, EndMap.SheetX(cx) * px + EndMap.SheetY(cy) * py + 0.006);
                        break;   // uma cota basta
                    }
                    // embaixo / à esquerda; a fileira sai no fim, com as dos chatos (EndBelowArrange)
                    Defer((object)d, horiz ? 0 : -1, horiz ? -1 : 0, csx, csy, rSheet,
                          horiz ? Math.Min(csx, EndMap.SheetX(hx)) : Math.Min(csy, EndMap.SheetY(hy)),
                          horiz ? Math.Max(csx, EndMap.SheetX(hx)) : Math.Max(csy, EndMap.SheetY(hy)));
                }
            }

            /// <summary>Marcas de centro na vista de topo: na peça e em cada furo axial (o Carlos pôs as 8 no 14862.100).</summary>
            public void CenterMarks(TurnedProfile p)
            {
                if (EndMap == null) return;
                var centers = new List<double[]>();
                EndMap.LocalOf(Add(p.AxisPoint, Mul(p.AxisDir, (p.ZMin + p.ZMax) / 2)), out double cx, out double cy);
                centers.Add(new[] { cx, cy });
                foreach (CdtHole h in p.Holes.Where(h => !h.Radial))
                {
                    EndMap.LocalOf(h.Point, out double x, out double y);
                    if (!centers.Any(q => Math.Abs(q[0] - x) < 0.01 && Math.Abs(q[1] - y) < 0.01)) centers.Add(new[] { x, y });
                }
                int made = 0;
                foreach (double[] c in centers)
                {
                    DvArc k = EndMap.Circles.Concat(EndMap.Arcs).Where(a => Math.Abs(a.Cx - c[0]) < 0.01 && Math.Abs(a.Cy - c[1]) < 0.01)
                                     .OrderByDescending(a => a.R).FirstOrDefault();
                    if (k == null) continue;
                    try { _sheet.CenterMarks.AddByCenter(k.Ref, EndMap.SheetX(c[0]), EndMap.SheetY(c[1]), 0.0, true); made++; }
                    catch (Exception ex) { _r.Failed.Add("marca de centro: " + Msg(ex)); break; }
                }
                if (made > 0) Log.Info($"Desenho: {made} marca(s) de centro na vista de topo.");
            }

            // ---------------------------------------------------------------- corte A-A

            /// <summary>
            /// Corte A-A (eixo na vertical): linha de centro, Ø internos (simétricos à linha de centro, em cima ou embaixo
            /// conforme a ponta onde cada Ø é medido), ângulo do cone interno e a altura do chato que não vai de ponta a
            /// ponta, à direita. Os quadros de GD&amp;T dos Ø internos penduram nestas cotas (<see cref="Gdt"/>).
            /// </summary>
            public void Section(TurnedDimensionPlan plan, List<FlatSpec> flats, TurnedProfile p)
            {
                SideViewMap m = SectionMap;
                if (m == null) return;
                m.Local(p.ZMin, 0, out double ax, out double ay);
                m.Local(p.ZMax, 0, out double bx, out double by);
                double clx = m.SheetX((ax + bx) / 2);
                double yLo = Math.Min(m.SheetY(ay), m.SheetY(by)), yHi = Math.Max(m.SheetY(ay), m.SheetY(by));
                object cl = null;
                try { cl = (object)_sheet.CenterLines.Add(clx, yLo - 0.004, 0.0, clx, yHi + 0.004, 0.0); }
                catch (Exception ex) { _r.Failed.Add("corte A-A, linha de centro: " + Msg(ex)); }

                int above = 0, below = 0;
                bool innerAngles = plan.Angles.Any(a => !a.Face.External);
                foreach (DiameterSpec spec in cl == null ? new List<DiameterSpec>() : plan.Diameters.Where(d => !d.Face.External).ToList())
                {
                    RevolvedFace f = spec.Face;
                    string what = $"Ø{N(spec.Diameter)} (corte)";
                    m.Local(f.Z0, f.R0, out double x0, out double y0);
                    m.Local(f.Z1, f.R1, out double x1, out double y1);
                    DvLine line = SectionLine(m, x0, y0, x1, y1);
                    if (line == null) { _r.Failed.Add(what + ": geratriz não achada no corte"); continue; }
                    double pickZ; bool keyPoint;
                    if (f.Kind == RevolvedKind.Cylinder) { pickZ = (f.Z0 + f.Z1) / 2; keyPoint = false; }
                    else { pickZ = Math.Abs(spec.Z - f.Z0) < Math.Abs(spec.Z - f.Z1) ? f.Z0 : f.Z1; keyPoint = true; }
                    double rAt = f.Kind == RevolvedKind.Cylinder ? f.R0 : (pickZ == f.Z0 ? f.R0 : f.R1);
                    m.Local(pickZ, rAt, out double px, out double py);
                    if (f.Kind == RevolvedKind.Cylinder) { px = (line.X1 + line.X2) / 2; py = (line.Y1 + line.Y2) / 2; }
                    dynamic d;
                    try
                    {
                        d = _dims.AddSymmetricalDiameter(cl, clx, m.SheetY(py), 0.0, false, line.Ref, m.SheetX(px), m.SheetY(py), 0.0, keyPoint);
                    }
                    catch (Exception ex) { _r.Failed.Add(what + ": " + Msg(ex)); continue; }
                    if (!Check((object)d, 2 * rAt, what, dd => dd.MeasurementAxisDirection = !(bool)dd.MeasurementAxisDirection)) continue;
                    if (spec.Count > 1) TrySet(() => d.PrefixString = spec.Count + "x ");
                    SetStyle((object)d, StylePan);
                    ApplyTolerance((object)d, spec.Finish, f.External);
                    TrySet(() => d.DisplayHalf = true);
                    _diamDims[f] = (object)d;
                    _sectionDims.Add((object)d);
                    // a ponta medida mais perto de baixo do corte → cota embaixo; senão em cima
                    bool down = m.SheetY(py) < (yLo + yHi) / 2;
                    // em cima, o arco do ângulo interno fica colado no corte e o Ø uma fileira acima (Carlos, 14862.100)
                    double target = down ? -(yLo - 0.010 - below++ * Pitch) : yHi + 0.010 + (innerAngles ? Pitch : 0) + above++ * Pitch;
                    PlaceAcross((object)d, 0, down ? -1 : 1, target);
                }

                foreach (AngleSpec spec in plan.Angles.Where(a => !a.Face.External))
                {
                    RevolvedFace f = spec.Face;
                    string what = $"ângulo {N(spec.IncludedDeg)}° (corte)";
                    m.Local(f.Z0, f.R0, out double a0x, out double a0y); m.Local(f.Z1, f.R1, out double a1x, out double a1y);
                    m.Local(f.Z0, -f.R0, out double b0x, out double b0y); m.Local(f.Z1, -f.R1, out double b1x, out double b1y);
                    DvLine la = SectionLine(m, a0x, a0y, a1x, a1y), lb = SectionLine(m, b0x, b0y, b1x, b1y);
                    if (la == null || lb == null) { _r.Failed.Add(what + ": geratrizes não achadas no corte"); continue; }
                    // Cone interno é quase um cilindro: o vértice fica a ~180 mm e, na combinação errada, o arco vai
                    // para o outro lado do vértice (meia-volta fora da folha). Medido no 14862.100 (2026-12-08): das 8
                    // combinações (ordem das retas × MeasureLineDirection × AngleClockwise), fica a que dá o valor E
                    // põe as pontas do arco junto do corte; depois o arco vai logo acima dele.
                    double expected = spec.IncludedDeg * Math.PI / 180.0 * 1000.0, tolA = 0.5 * Math.PI / 180.0 * 1000.0 / 60.0;
                    dynamic d = null;
                    foreach (bool swap in new[] { false, true })
                    {
                        foreach (bool mld in new[] { true, false })
                            foreach (bool cw in new[] { true, false })
                            {
                                if (d != null) break;
                                dynamic t;
                                try
                                {
                                    t = swap
                                        ? _dims.AddAngleBetweenObjects(lb.Ref, m.SheetX((b0x + b1x) / 2), m.SheetY((b0y + b1y) / 2), 0.0, false,
                                                                       la.Ref, m.SheetX((a0x + a1x) / 2), m.SheetY((a0y + a1y) / 2), 0.0, false)
                                        : _dims.AddAngleBetweenObjects(la.Ref, m.SheetX((a0x + a1x) / 2), m.SheetY((a0y + a1y) / 2), 0.0, false,
                                                                       lb.Ref, m.SheetX((b0x + b1x) / 2), m.SheetY((b0y + b1y) / 2), 0.0, false);
                                }
                                catch { continue; }
                                TrySet(() => t.MeasureLineDirection = mld);
                                TrySet(() => t.AngleClockwise = cw);
                                double k4 = KeyY((object)t, 4), k5 = KeyY((object)t, 5);
                                bool near = !double.IsNaN(k4) && !double.IsNaN(k5) &&
                                            Math.Abs(k4 - (yLo + yHi) / 2) < (yHi - yLo) + 0.03 && Math.Abs(k5 - (yLo + yHi) / 2) < (yHi - yLo) + 0.03;
                                if (Math.Abs(Value(t) - expected) <= tolA && near) { d = t; break; }
                                try { t.Delete(); } catch { }
                            }
                        if (d != null) break;
                    }
                    if (d == null) { _r.Failed.Add(what + ": nenhuma combinação deu o ângulo com o arco junto do corte — cotar à mão"); continue; }
                    _r.Created++;
                    SetStyle((object)d, StylePan);
                    // arco logo acima do corte: a ponta 4 anda linear com o TrackDistance
                    try
                    {
                        double want = yHi + 0.004;
                        d.TrackDistance = 0.01; double p1 = KeyY((object)d, 4);
                        d.TrackDistance = 0.02; double p2 = KeyY((object)d, 4);
                        double slope = (p2 - p1) / 0.01;
                        if (Math.Abs(slope) > 1e-6) d.TrackDistance = 0.01 + (want - p1) / slope;
                    }
                    catch { }
                    // texto à direita da linha de centro: à esquerda fica o Ø de cima (como o 2,5° do Carlos)
                    object angObj = d;
                    TrySet(() => Call(angObj, "SetKeyPoint", new object[] { 6, clx + 0.016, KeyY(angObj, 4) + 0.002, 0.0 }));
                }

                // Altura do chato que não vai de ponta a ponta (o "7" do Carlos): a reta do chato no corte, à direita.
                double right = m.Lines.Count == 0 ? clx : m.SheetX(m.RightLocalX);
                int col = 0;
                foreach (FlatSpec fs in flats.Where(x => x.External && FlatStep(x, p)))
                {
                    FlatFace fa = fs.A;
                    if (CutDir == null || Math.Abs(Dot(fa.Normal, CutDir)) < 0.99) continue;   // o corte não passa pelo chato
                    string what = $"altura do chato {N(fs.Value)} (corte)";
                    // os dois chatos aparecem no corte: fica o da direita (à esquerda fica a isométrica)
                    DvLine line = null; double bestX = double.MinValue;
                    foreach (double sgn in new[] { 1.0, -1.0 })
                    {
                        m.Local(fa.Z0, sgn * fa.Distance, out double x0, out double y0);
                        m.Local(fa.Z1, sgn * fa.Distance, out double x1, out double y1);
                        DvLine l = SectionLine(m, x0, y0, x1, y1);
                        if (l != null && m.SheetX(l.X1) > bestX) { bestX = m.SheetX(l.X1); line = l; }
                    }
                    if (line == null) { _r.Failed.Add(what + ": reta não achada no corte"); continue; }
                    dynamic d;
                    try { d = _dims.AddLength(line.Ref); }
                    catch (Exception ex) { _r.Failed.Add(what + ": " + Msg(ex)); continue; }
                    if (!Check((object)d, fa.AxialLength, what)) continue;
                    SetStyle((object)d, StylePan);
                    double lx = m.SheetX((line.X1 + line.X2) / 2);
                    int side = lx >= clx ? 1 : -1;
                    PlaceAcross((object)d, side, 0, side * (side > 0 ? right : m.SheetX(m.LeftLocalX)) + 0.008 + col++ * Pitch);
                }
            }

            /// <summary>Reta do corte entre dois pontos locais (mm): pontas iguais ou, sem elas, a colinear mais longa que os cobre.</summary>
            private static DvLine SectionLine(SideViewMap m, double x0, double y0, double x1, double y1)
            {
                const double tol = 0.02;
                Func<double, double, bool> near = (a, b) => Math.Abs(a - b) < tol;
                DvLine exact = m.Lines.FirstOrDefault(l =>
                    (near(l.X1, x0) && near(l.Y1, y0) && near(l.X2, x1) && near(l.Y2, y1)) ||
                    (near(l.X1, x1) && near(l.Y1, y1) && near(l.X2, x0) && near(l.Y2, y0)));
                if (exact != null) return exact;
                double dx = x1 - x0, dy = y1 - y0, len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-6) return null;
                dx /= len; dy /= len;
                Func<double, double, double> off = (x, y) => Math.Abs((x - x0) * dy - (y - y0) * dx);
                return m.Lines.Where(l => off(l.X1, l.Y1) < tol && off(l.X2, l.Y2) < tol)
                              .OrderByDescending(l => Math.Pow(l.X2 - l.X1, 2) + Math.Pow(l.Y2 - l.Y1, 2)).FirstOrDefault();
            }

            /// <summary>Direção da chamada (rad): a do raio, tombada 45° para fora quando ficaria quase vertical.</summary>
            private double CalloutAngle(double dx, double dy, double csx)
            {
                double phi = Math.Atan2(dy, dx);
                if (Math.Abs(Math.Cos(phi)) < 0.34)
                {
                    // lado livre: o que tem menos pontas já usadas (o Ø4 H7 tombou para a esquerda, longe do Ø13)
                    int right = _knees.Count(q => q[0] >= csx), left = _knees.Count(q => q[0] < csx);
                    double tilt = right > left ? 1 : -1;      // +1 = gira para a esquerda (anti-horário em cima)
                    phi += (Math.Sin(phi) >= 0 ? tilt : -tilt) * Math.PI / 4;
                }
                return phi;
            }

            /// <summary>Ponta da chamada: sai do furo na direção <paramref name="phi"/> até <paramref name="reach"/> do centro.</summary>
            private static double[] Knee(double hx, double hy, double phi, double cx, double cy, double reach)
            {
                double ux = Math.Cos(phi), uy = Math.Sin(phi);
                double ox = hx - cx, oy = hy - cy;
                double b = ox * ux + oy * uy, c = ox * ox + oy * oy - reach * reach;
                double t = -b + Math.Sqrt(Math.Max(0, b * b - c));
                return new[] { hx + t * ux, hy + t * uy };
            }

            private bool KneeClash(double[] k) => _knees.Any(q => Math.Abs(q[0] - k[0]) < 0.030 && Math.Abs(q[1] - k[1]) < 0.009);

            // ---------------------------------------------------------------- fileiras da vista de topo

            private sealed class EndRowDim { public object Dim; public double Wx, Wy, Base, Lo, Hi; }
            private readonly List<EndRowDim> _endRows = new List<EndRowDim>();

            /// <summary>Guarda a cota para a fileira: direção w (para fora), centro e raio da peça, trecho que ela mede.</summary>
            private void Defer(object d, double wx, double wy, double csx, double csy, double rSheet, double lo, double hi) =>
                _endRows.Add(new EndRowDim { Dim = d, Wx = wx, Wy = wy, Base = csx * wx + csy * wy + rSheet, Lo = lo, Hi = hi });

            /// <summary>
            /// Fileiras das cotas da vista de topo (Carlos, 14862.100): a cota menor mais perto da peça; cotas que não
            /// se sobrepõem dividem a fileira (o 14 para cima e o 21 para baixo do centro na mesma coluna).
            /// </summary>
            public void EndBelowArrange()
            {
                foreach (var grp in _endRows.GroupBy(e => $"{Math.Round(e.Wx, 1)};{Math.Round(e.Wy, 1)}"))
                {
                    var rows = new List<List<EndRowDim>>();
                    foreach (EndRowDim e in grp.OrderBy(x => x.Hi - x.Lo))
                    {
                        int r = 0;
                        while (r < rows.Count && rows[r].Any(o => e.Lo < o.Hi - 1e-4 && e.Hi > o.Lo + 1e-4)) r++;
                        if (r == rows.Count) rows.Add(new List<EndRowDim>());
                        rows[r].Add(e);
                        PlaceAcross(e.Dim, e.Wx, e.Wy, e.Base + 0.009 + r * 0.011);
                    }
                }
            }

            private void RadialHole(CdtHoleGroup g, TurnedProfile p, double originZ, ref int row)
            {
                CdtHole rep = g.Rep;
                string what = "furo " + g.Describe();
                // o furo aparece como círculo na lateral só se olha de frente para ele
                _m.Local(rep.Z0, 0, out double hx, out double hy);
                DvArc k = HoleCircle(_m, hx, hy, rep.Diameter);
                if (k == null) { _r.Failed.Add(what + ": não aparece de frente na vista lateral — cotar à mão"); return; }

                dynamic d = _dims.AddCircularDiameter(k.Ref);
                if (Check((object)d, rep.Diameter, $"Ø{N(rep.Diameter)} ({what})"))
                {
                    SetStyle((object)d, StylePan);
                    if (g.Count > 1) TrySet(() => d.PrefixString = g.Count + "x ");
                    TrySet(() => d.SubfixString = rep.Through ? "PASSANTE" : $"PROF. {N(rep.Depth)}");
                    ApplyTolerance((object)d, rep.Finish, external: false);
                    double rr = rep.Diameter / 2000.0 * _m.Scale;
                    TrySet(() => d.TrackDistance = rr + 0.012);
                    TrySet(() => d.TrackAngle = -Math.PI / 4);
                }

                // posição no eixo: da face zero ao centro do furo, embaixo da peça
                DvLine zeroLine = _m.VerticalAt(originZ);
                if (zeroLine == null) { _r.Failed.Add(what + ": aresta da face zero não achada — posição à mão"); return; }
                double expected = Math.Abs(rep.Z0 - originZ);
                dynamic pd = _dims.AddDistanceBetweenObjects(zeroLine.Ref, _m.SheetX(zeroLine.X1), _m.SheetY((zeroLine.Y1 + zeroLine.Y2) / 2), 0.0, false,
                                                             k.Ref, _m.SheetX(hx), _m.SheetY(hy), 0.0, true);
                if (!Check((object)pd, expected, $"posição do {what}",
                           dd => dd.MeasurementAxisDirection = !(bool)dd.MeasurementAxisDirection)) return;
                SetStyle((object)pd, StylePan);
                double target = -(_m.SheetY(_m.BottomLocalY)) + 0.02 + row * Pitch;
                PlaceAcross((object)pd, 0, -1, target);
                row++;
            }

            private static DvArc HoleCircle(SideViewMap m, double x, double y, double diameter) =>
                m.Circles.Where(a => Math.Abs(a.R - diameter / 2) < 0.01 && Math.Abs(a.Cx - x) < 0.02 && Math.Abs(a.Cy - y) < 0.02)
                         .FirstOrDefault();

            /// <summary>Ø do flange na vista de topo: diâmetro circular no círculo de fora, acima dele.</summary>
            private bool EndViewDiameter(DiameterSpec spec)
            {
                string what = $"Ø{N(spec.Diameter)} (vista de topo)";
                try
                {
                    dynamic ev = EndView;
                    dynamic circles = ev.DVCircles2d;
                    object best = null;
                    for (int i = 1; i <= (int)circles.Count; i++)
                    {
                        dynamic c = circles.Item(i);
                        if (Math.Abs((double)c.Radius * 1000 - spec.Radius) < SideViewMap.Tol) { best = (object)c.Reference; break; }
                    }
                    if (best == null) return false;
                    dynamic d = _dims.AddCircularDiameter(best);
                    if (!Check((object)d, spec.Diameter, what)) return false;
                    SetStyle((object)d, StylePan);
                    ApplyTolerance((object)d, spec.Finish, spec.Face.External);
                    Remember(spec, (object)d);
                    _endViewDims.Add((object)d);
                    double r = spec.Radius / 1000.0 * (double)ev.ScaleFactor;
                    object[] o = Call(EndView, "GetOrigin", new object[] { 0.0, 0.0 }, 0, 1);
                    double cy = (double)o[1];
                    TrySet(() => d.TrackDistance = r + 0.034);
                    TrySet(() => d.TrackAngle = Math.PI);           // horizontal, como no desenho à mão
                    if (KeyY((object)d, 6) < cy) TrySet(() => d.TrackAngle = 0.0); // caiu embaixo: o outro lado
                    return true;
                }
                catch (Exception ex) { _r.Failed.Add(what + ": " + Msg(ex)); return false; }
            }

            // ---------------------------------------------------------------- raios, chanfros, ângulos

            public void Radii(TurnedDimensionPlan plan)
            {
                // Arcos de BAIXO, da direita para a esquerda; cada rótulo ~11 mm abaixo do anterior.
                var items = new List<Tuple<RadiusSpec, DvArc>>();
                foreach (RadiusSpec spec in plan.Radii)
                {
                    DvArc arc = _m.FilletArc(spec.Face, below: true);
                    if (arc == null) { _r.Failed.Add($"R{N(spec.Radius)}: arco não achado na vista"); continue; }
                    items.Add(Tuple.Create(spec, arc));
                }
                double bottom = _m.SheetY(_m.BottomLocalY);
                int k = 0;
                foreach (var it in items.OrderByDescending(t => t.Item2.Cx))
                {
                    RadiusSpec spec = it.Item1;
                    string what = $"R{N(spec.Radius)}";
                    dynamic d;
                    try { d = _dims.AddRadius(it.Item2.Ref); }
                    catch (Exception ex) { _r.Failed.Add(what + ": " + Msg(ex)); continue; }
                    if (!Check((object)d, spec.Radius, what)) continue;
                    if (spec.Count > 1) TrySet(() => d.PrefixString = spec.Count + "x ");
                    SetStyle((object)d, StylePanH);
                    ApplyTolerance((object)d, spec.Finish, spec.Face.External);

                    // Chamada com joelho (Leader + BreakPosition 3); o joelho (ponto-chave 3) vai para uma
                    // escada que desce ~10,5 mm por raio, da direita para a esquerda.
                    // TrackDistance aqui NÃO é a inclinação da chamada (o Carlos tem 0,61 em todas, com
                    // inclinações diferentes) — mover o ponto-chave é o controle que funciona.
                    TrySet(() => d.Leader = true);
                    TrySet(() => d.TerminatorPosition = false);
                    TrySet(() => d.BreakPosition = 3);
                    double ax = KeyX((object)d, 0), ay = KeyY((object)d, 0);   // onde a chamada toca o arco
                    if (double.IsNaN(ax)) { ax = _m.SheetX(it.Item2.Cx); ay = _m.SheetY(it.Item2.Cy - it.Item2.R); }
                    // Bem abaixo da peça: o vão logo embaixo é das chamadas do GD&T das faces planas da direita.
                    double y = Math.Min(bottom - 0.020 - k * 0.0105, ay - 0.008);
                    // O texto fica ~4 mm acima do patamar; a caixa de baixo vai até 3 mm sob o centro.
                    if (!double.IsNaN(LowestFrameY)) y = Math.Min(y, LowestFrameY - 0.011 - k * 0.0105);
                    double x = ax + Math.Max(0.010, (ay - y) * 0.5);
                    object rd = d;
                    TrySet(() => Call(rd, "SetKeyPoint", new object[] { 3, x, y, 0.0 }));
                    k++;
                }
            }

            public void Chamfers(TurnedDimensionPlan plan)
            {
                // O chanfro da ponta esquerda desce (a escada de raios fica à direita); os outros sobem,
                // entre a peça e a fileira de cotas no eixo — como no desenho à mão.
                // Chanfros iguais saem numa cota só ("2x"): a representante é o de FORA mais à esquerda
                // (o do flange) — o rótulo desce do lado oposto à escada de raios.
                foreach (ChamferSpec c in plan.Chamfers.Where(c => c.Count > 1))
                {
                    RevolvedFace best = AllFaces.Where(f => f.IsChamfer(2.0) && f.External && Math.Abs(f.Length - c.Leg) < 0.005)
                                                .OrderBy(f => _m.SheetX(_m.LocalXOf((f.Z0 + f.Z1) / 2))).FirstOrDefault();
                    if (best != null) c.Face = best;
                }
                var ordered = plan.Chamfers.OrderBy(c => _m.SheetX(_m.LocalXOf((c.Face.Z0 + c.Face.Z1) / 2))).ToList();
                for (int ci = 0; ci < ordered.Count; ci++)
                {
                    ChamferSpec spec = ordered[ci];
                    bool down = ci == 0;
                    double sgn = down ? -1 : 1;
                    RevolvedFace f = spec.Face;
                    string what = $"chanfro {N(spec.Leg)}x45°";
                    DvLine ch = down ? _m.LowerGeneratrix(f.Z0, f.Z1, f.R0, f.R1) : _m.UpperGeneratrix(f.Z0, f.Z1, f.R0, f.R1);
                    // Vizinha: a aresta VERTICAL na ponta de raio menor do chanfro (a face plana).
                    double zFlat = f.R0 < f.R1 ? f.Z0 : f.Z1;
                    DvLine flat = _m.VerticalAt(zFlat);
                    if (ch == null || flat == null) { _r.Failed.Add(what + ": arestas não achadas na vista"); continue; }

                    double rFlat = Math.Min(f.R0, f.R1);
                    _m.Local(zFlat, sgn * rFlat, out double fx, out double fy);
                    _m.Local((f.Z0 + f.Z1) / 2, sgn * (f.R0 + f.R1) / 2, out double mx, out double my);
                    dynamic d;
                    try
                    {
                        d = _dims.AddChamfer(flat.Ref, _m.SheetX(fx), _m.SheetY(fy), 0.0, false,
                                             ch.Ref, _m.SheetX(mx), _m.SheetY(my), 0.0, true, ChamferAlongAxis);
                    }
                    catch (Exception ex) { _r.Failed.Add(what + ": " + Msg(ex)); continue; }
                    if (!Check((object)d, spec.Leg, what)) continue;
                    SetStyle((object)d, StylePanOneDecimal);   // "0,4 X 45,0°", como no desenho à mão
                    if (spec.Count > 1) TrySet(() => d.PrefixString = spec.Count + "x ");
                    // Chamada vertical para fora da peça, com joelho curto (como no desenho à mão).
                    double chY = _m.SheetY(fy);
                    double drop = down ? Math.Max(chY - (_m.SheetY(_m.BottomLocalY) - 0.015), 0.010)
                                       : Math.Max((_m.SheetY(_m.TopLocalY) + 0.025) - chY, 0.010);
                    TrySet(() => d.TerminatorPosition = true);
                    // Texto para FORA da peça: o de baixo com 3 já cai à esquerda; o de cima, com 3,
                    // cairia à direita, em cima das linhas de chamada das cotas no eixo — com 1 vai à
                    // esquerda (medido na SE em 2026-10-20).
                    TrySet(() => d.BreakPosition = down ? 3 : 1);
                    TrySet(() => d.BreakDistance = 0.004);
                    PlaceAndVerify((object)d, drop, kd => down ? KeyY(kd, 4) < chY : KeyY(kd, 4) > chY);
                    if (down)
                        try { _lowestLabel = Math.Min(_lowestLabel, SheetMetalDrawingBuilder.Range((object)d)[1]); } catch { }
                }
            }

            /// <summary>Base (Y de folha) do rótulo mais baixo embaixo da peça (chanfro que desce): o GD&amp;T começa abaixo.</summary>
            private double _lowestLabel = double.MaxValue;

            public void Angles(TurnedDimensionPlan plan)
            {
                foreach (AngleSpec spec in plan.Angles.Where(a => SectionMap == null || a.Face.External))
                {
                    RevolvedFace f = spec.Face;
                    string what = $"ângulo {N(spec.IncludedDeg)}°";
                    DvLine top = _m.UpperGeneratrix(f.Z0, f.Z1, f.R0, f.R1);
                    DvLine bottom = _m.LowerGeneratrix(f.Z0, f.Z1, f.R0, f.R1);
                    if (top == null || bottom == null) { _r.Failed.Add(what + ": geratrizes não achadas na vista"); continue; }
                    double zMid = (f.Z0 + f.Z1) / 2, rMid = (f.R0 + f.R1) / 2;
                    _m.Local(zMid, rMid, out double tx, out double ty);
                    _m.Local(zMid, -rMid, out double bx, out double by);
                    dynamic d;
                    try
                    {
                        d = _dims.AddAngleBetweenObjects(top.Ref, _m.SheetX(tx), _m.SheetY(ty), 0.0, false,
                                                         bottom.Ref, _m.SheetX(bx), _m.SheetY(by), 0.0, false);
                    }
                    catch (Exception ex) { _r.Failed.Add(what + ": " + Msg(ex)); continue; }
                    // Valor em radianos; nasce suplementar.
                    if (Check((object)d, spec.IncludedDeg * Math.PI / 180.0 * 1000.0, what,
                          dd => dd.MeasureLineDirection = !(bool)dd.MeasureLineDirection,
                          tolerance: 0.5 * Math.PI / 180.0 * 1000.0 / 60.0)) // 0,5' de arco
                    {
                        SetStyle((object)d, StylePan);
                        // Texto (ponto-chave 6) acima da peça, no meio do cone — o arco vai junto.
                        double textX = _m.SheetX(_m.LocalXOf(zMid)), textY = _m.SheetY(_m.TopLocalY) + 0.002;
                        object dimObj = d;
                        TrySet(() => Call(dimObj, "SetKeyPoint", new object[] { 6, textX, textY, 0.0 }));
                    }
                }
            }

            /// <summary>
            /// GD&amp;T: só tolerância de posição. As referências levam o símbolo na própria feição
            /// (A na ponta de baixo da cota de Ø, B no pé da aresta); cada quadro tem chamada
            /// VERTICAL saindo da pega e linha de quebra (patamar) até a caixa.
            /// </summary>
            public void Gdt(GdtPlan gdt)
            {
                if (gdt.DatumA != null) DatumSymbol(gdt.DatumA, "A");
                if (gdt.DatumB != null) DatumSymbol(gdt.DatumB, "B");

                // Um quadro por (alvo, texto): o Ø "3x" é uma cota só e duas faces planas na mesma
                // aresta da vista pegam a mesma linha — sem isso saíam quadros repetidos.
                var items = new List<FrameItem>();
                foreach (GdtFrame f in gdt.Frames)
                {
                    FrameItem it = Anchor(f);
                    if (it == null) continue;
                    if (items.Any(o => ReferenceEquals(o.Target, it.Target) && o.Text == it.Text)) continue;
                    items.Add(it);
                }

                double left = _m.SheetX(_m.LeftLocalX), right = _m.SheetX(_m.RightLocalX), mid = (left + right) / 2;
                foreach (FrameItem it in items.Where(i => i.Kind == AnchorKind.EndView))
                    // Ø da vista de topo: logo acima da própria cota (a chamada não atravessa a folha).
                    Place(it, -1, KeyX(it.Target, 6), KeyY(it.Target, 6) + 0.006, vertical: false);

                // Ø da lateral: escada ACIMA da escadinha de Ø (a SE prende a chamada na ponta de CIMA
                // da linha de cota, qualquer que seja o ponto pedido). Caixa do lado de fora da pega,
                // a pega mais de fora no 1º degrau: a chamada vertical de um degrau nunca atravessa
                // a caixa de outro. Se a caixa de fora passaria da margem da folha, o lado inteiro
                // vira para dentro (caixa antes da pega, a pega mais de dentro no 1º degrau).
                double sheetRight = SheetWidth() - SheetMargin;
                var diam = items.Where(i => i.Kind == AnchorKind.Diameter).ToList();
                double y = Math.Max(DiameterEnds().DefaultIfEmpty(_m.SheetY(_m.TopLocalY)).Max(), _m.SheetY(_m.TopLocalY)) + FrameGap + 0.006;
                var rightDiam = diam.Where(i => i.Ax >= mid).ToList();
                if (rightDiam.Any(i => i.Ax + BreakLeg + i.Width > sheetRight))
                    Staircase(rightDiam.OrderBy(i => i.Ax), -1, y, +FrameRow);
                else
                    Staircase(rightDiam.OrderByDescending(i => i.Ax), +1, y, +FrameRow);
                var leftDiam = diam.Where(i => i.Ax < mid).ToList();
                if (leftDiam.Any(i => i.Ax - BreakLeg - i.Width < SheetMargin))
                    Staircase(leftDiam.OrderByDescending(i => i.Ax), +1, y, +FrameRow);
                else
                    Staircase(leftDiam.OrderBy(i => i.Ax), -1, y, +FrameRow);

                // Corte A-A: o quadro na linha de cota do Ø, à esquerda (como o Carlos pôs o do Ø4,02).
                foreach (FrameItem it in items.Where(i => i.Kind == AnchorKind.Section))
                    Place(it, -1, it.Ax - SectionFrameLead, it.Ay, vertical: false);

                // Face plana COM cota no eixo: o quadro pendura na linha de chamada dela, logo acima da peça e
                // para fora, na altura do símbolo B (Carlos, 14862.100). Duas do mesmo lado sobem um degrau.
                double topY = _m.SheetY(_m.TopLocalY) + DatumLift;
                var used = new Dictionary<int, int>();
                foreach (FrameItem it in items.Where(i => i.Kind == AnchorKind.Plane).ToList())
                {
                    StationDim st = _stationDims.FirstOrDefault(s => Math.Abs(s.Z - it.Frame.Face.Z0) < SideViewMap.Tol);
                    if (st == null) continue;
                    int side = st.X < mid ? -1 : +1;
                    used.TryGetValue(side, out int k);
                    if (side == _datumSide) k = Math.Max(k, 1);
                    used[side] = k + 1;
                    it.Target = st.Dim; it.Ax = st.X; it.Ay = topY + k * FrameRow;
                    Place(it, side, st.X, it.Ay, vertical: false);
                    items.Remove(it);
                }

                // Faces planas: em cima a chamada vertical cairia sobre a linha de chamada da cota no
                // eixo da mesma face, então todas descem — pega no pé da aresta, escada abaixo da
                // escadinha de Ø, caixa à direita, a pega mais à direita no 1º degrau. As duas metades
                // da peça começam no mesmo degrau: as da esquerda não empurram as da direita para baixo.
                var planes = items.Where(i => i.Kind == AnchorKind.Plane).ToList();
                foreach (FrameItem it in planes)
                    if (AnchorOnFace(it.Frame.Face, below: true, out object t, out double bx, out double by)) { it.Target = t; it.Ax = bx; it.Ay = by; }
                y = Math.Min(LowestDiameterEnd(), _m.SheetY(_m.BottomLocalY)) - FrameGap - 0.006;
                if (_lowestLabel < double.MaxValue) y = Math.Min(y, _lowestLabel - FrameGap - 0.004);
                // Peça curta (a caixa é mais larga que meia peça): uma escada só, senão as caixas das duas metades,
                // no mesmo degrau, se cobrem (14862.100: 14 mm de comprimento).
                double boxes = planes.Select(i => i.Width + BreakLeg).DefaultIfEmpty(0).Max();
                if (right - left < 2 * boxes + 0.010)
                    LowestFrameY = Staircase(planes.OrderByDescending(i => i.Ax), +1, y, -FrameRow);
                else
                {
                    double a = Staircase(planes.Where(i => i.Ax >= mid).OrderByDescending(i => i.Ax), +1, y, -FrameRow);
                    double b = Staircase(planes.Where(i => i.Ax < mid).OrderByDescending(i => i.Ax), +1, y, -FrameRow);
                    LowestFrameY = double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Min(a, b);
                }
            }

            /// <summary>Margem da moldura da folha (m): o template da casa desenha a borda a 10 mm.</summary>
            private const double SheetMargin = 0.012;

            private double SheetWidth()
            {
                try { return (double)_sheet.SheetSetup.SheetWidth; } catch { return 0.420; }
            }

            /// <summary>Y (folha) do degrau mais baixo usado pelo GD&amp;T embaixo da peça — os raios descem além dele.</summary>
            public double LowestFrameY { get; private set; } = double.NaN;

            private enum AnchorKind { EndView, Diameter, Plane, Section }

            /// <summary>Lado (−1/+1) da chamada do símbolo B na fileira de cima (0 = não foi para cima).</summary>
            private int _datumSide;

            private sealed class FrameItem
            {
                public GdtFrame Frame; public object Target; public double Ax, Ay, Width;
                public string Text; public AnchorKind Kind;
            }

            private const double FrameRow = 0.008, FrameGap = 0.004;
            /// <summary>Patamar da linha de quebra entre a chamada e a caixa.</summary>
            private const double BreakLeg = 0.005;

            /// <summary>
            /// Símbolo de referência como no desenho tradicional: triângulo na feição, chamada e a
            /// caixa com a letra FORA da peça (Carlos, 2026-12-04 — antes a caixa nascia colada na
            /// aresta, por cima da peça). Medido no SE 2023: com <c>AddVertex</c> o DatumFrame ganha
            /// a chamada e o triângulo, e a chamada sai sempre PERPENDICULAR ao elemento preso (o Y do
            /// vértice é ignorado). Por isso a face plana prende na linha de chamada da COTA NO EIXO
            /// dela, acima da peça, e a chamada corre na horizontal para o lado de fora.
            /// </summary>
            private void DatumSymbol(RevolvedFace face, string letter)
            {
                try
                {
                    double mid = _m.SheetX((_m.LeftLocalX + _m.RightLocalX) / 2);
                    dynamic df;
                    StationDim st = face.Kind == RevolvedKind.Plane
                        ? _stationDims.FirstOrDefault(s => Math.Abs(s.Z - face.Z0) < SideViewMap.Tol) : null;
                    if (st != null)
                    {
                        double y = _m.SheetY(_m.TopLocalY) + DatumLift;
                        int side = st.X < mid ? -1 : +1;
                        _datumSide = side;
                        df = _sheet.DatumFrames.AddByTerminator(st.Dim, st.X, y, 0.0, false);
                        df.Datum = letter;
                        df.AddVertex(st.X + side * DatumLeader, y, 0.0);
                    }
                    else if (_diamDims.TryGetValue(face, out object dim))
                    {
                        // Eixo: triângulo na LINHA DE CHAMADA de baixo, no X da linha de cota, e a caixa embaixo dela
                        // (Carlos, 14862.100). Preso na linha de cota, a chamada saía na horizontal (sai sempre
                        // perpendicular ao elemento preso) e a caixa caía ao lado.
                        int low = KeyY(dim, 4) <= KeyY(dim, 5) ? 4 : 5;
                        double x = KeyX(dim, low);
                        double y = Math.Min(KeyY(dim, 0), KeyY(dim, 2));
                        if (double.IsNaN(y)) y = KeyY(dim, low);
                        df = _sheet.DatumFrames.AddByTerminator(dim, x, y, 0.0, false);
                        df.Datum = letter;
                        df.AddVertex(x, y - DatumLeader, 0.0);
                    }
                    else
                    {
                        if (!AnchorOnFace(face, below: true, out object target, out double x, out double y))
                        { _r.Failed.Add($"referência {letter}: aresta não achada"); return; }
                        int side = x < mid ? -1 : +1;
                        df = _sheet.DatumFrames.AddByTerminator(target, x, y, 0.0, false);
                        df.Datum = letter;
                        df.AddVertex(x + side * DatumLeader, y - DatumLeader, 0.0);
                    }
                    _r.Created++;
                }
                catch (Exception ex) { _r.Failed.Add($"referência {letter}: {Msg(ex)}"); }
            }

            /// <summary>Símbolo de referência: altura acima da peça e comprimento da chamada (m de folha).</summary>
            private const double DatumLift = 0.0015, DatumLeader = 0.010;
            /// <summary>Quadro do corte: a caixa sai à esquerda do texto do Ø (o Carlos deu ~28 mm de chamada no Ø4,02).</summary>
            private const double SectionFrameLead = 0.018;

            /// <summary>
            /// Onde a chamada do quadro pega: Ø da lateral na ponta de CIMA da linha de cota (é o
            /// eixo que se controla), Ø da vista de topo na própria cota, face plana na aresta.
            /// </summary>
            private FrameItem Anchor(GdtFrame f)
            {
                // Largura da caixa (m de folha) no estilo da casa: ~6,5 mm por célula.
                // Largura medida da caixa no estilo da casa: 3 células ~20 mm, com o Ø ~27 mm.
                var it = new FrameItem { Frame = f, Text = FrameText(f), Width = f.DiameterZone ? 0.027 : f.Datum == null ? 0.014 : 0.020 };
                if (_diamDims.TryGetValue(f.Face, out object dim))
                {
                    it.Target = dim;
                    if (_sectionDims.Contains(dim))
                    {
                        // ponta na linha de cota, no lado esquerdo (a seta da esquerda)
                        it.Kind = AnchorKind.Section;
                        it.Ax = Math.Min(KeyX(dim, 0), KeyX(dim, 2)); it.Ay = KeyY(dim, 4);
                        if (double.IsNaN(it.Ax)) it.Ax = Math.Min(KeyX(dim, 4), KeyX(dim, 5));
                        return it;
                    }
                    if (_endViewDims.Contains(dim)) { it.Kind = AnchorKind.EndView; it.Ax = KeyX(dim, 4); it.Ay = KeyY(dim, 4); return it; }
                    it.Kind = AnchorKind.Diameter;
                    int high = KeyY(dim, 4) >= KeyY(dim, 5) ? 4 : 5;
                    it.Ax = KeyX(dim, high); it.Ay = KeyY(dim, high);
                    return it;
                }
                if (!AnchorOnFace(f.Face, below: false, out object target, out double ax, out double ay))
                { _r.Failed.Add("GD&T " + f + ": aresta não achada"); return null; }
                it.Target = target; it.Ax = ax; it.Ay = ay; it.Kind = AnchorKind.Plane;
                return it;
            }

            /// <summary>
            /// Degraus a partir de <paramref name="y"/>, andando <paramref name="step"/> por quadro;
            /// caixa do lado <paramref name="side"/> da pega. Devolve o último Y usado.
            /// </summary>
            private double Staircase(IEnumerable<FrameItem> ordered, int side, double y, double step)
            {
                double last = double.NaN;
                foreach (FrameItem it in ordered)
                {
                    Place(it, side, it.Ax, y, vertical: true);
                    last = y;
                    y += step;
                }
                return last;
            }

            /// <summary>Pontas (Y de folha) das linhas de cota de Ø da vista lateral.</summary>
            private IEnumerable<double> DiameterEnds() =>
                _diamDims.Values.Distinct().Where(d => !_endViewDims.Contains(d))
                         .SelectMany(d => new[] { KeyY(d, 4), KeyY(d, 5) }).Where(v => !double.IsNaN(v));

            private double LowestDiameterEnd() => DiameterEnds().DefaultIfEmpty(_m.SheetY(_m.BottomLocalY)).Min();

            /// <summary>
            /// Cria o quadro com linha de quebra: chamada da pega até (<paramref name="x"/>, y), patamar
            /// e a caixa do lado <paramref name="side"/>. Com <paramref name="vertical"/>, a ponta da
            /// chamada fica em x exato: o deslocamento entre o vértice pedido e onde a SE põe a ponta
            /// depende do lado e da largura real da caixa, então mede-se (k1) e, se errou, recria-se
            /// corrigido — o AddVertex é uma translação, uma correção basta.
            /// </summary>
            private void Place(FrameItem it, int side, double x, double y, bool vertical)
            {
                string what = "GD&T " + it.Frame;
                try
                {
                    // Palpite medido em 2026-10-20: caixa à direita, a ponta sai ~meia caixa antes do
                    // vértice; à esquerda o vértice é o centro da caixa.
                    double vx = side > 0 ? x + it.Width / 2 : x - BreakLeg - it.Width / 2;
                    dynamic fcf = Frame(it, vx, y, side);
                    if (vertical && fcf != null)
                    {
                        double err = x - KeyX((object)fcf, 1);
                        if (!double.IsNaN(err) && Math.Abs(err) > 0.0003)
                        {
                            try { fcf.Delete(); } catch { }
                            fcf = Frame(it, vx + err, y, side);
                        }
                    }
                    if (fcf != null) _r.Created++;
                }
                catch (Exception ex) { _r.Failed.Add(what + ": " + Msg(ex)); }
            }

            private dynamic Frame(FrameItem it, double vx, double y, int side)
            {
                // Ordem que funciona (2026-10-19): criar PRESO à cota, preencher, e só então
                // AddVertex — a caixa vai para o vértice e a chamada dobra até a cota. Com Add +
                // SetTerminator a caixa salta para cima da ponta da chamada e ignora a posição.
                dynamic fcf = _sheet.FeatureControlFrames.AddByTerminator(it.Target, it.Ax, it.Ay, 0.0, false);
                fcf.PrimaryFrame = it.Text;
                fcf.AddVertex(vx, y, 0.0);
                // Linha de quebra (patamar entre a chamada e a caixa); a direção põe a caixa à
                // esquerda (true) ou à direita (false) da ponta da chamada.
                TrySet(() => fcf.BreakLine = true);
                TrySet(() => fcf.BreakLineDistance = BreakLeg);
                TrySet(() => fcf.BreakLineDirection = side < 0);
                return fcf;
            }

            /// <summary>Texto do quadro na sintaxe da SE: símbolo, separador de célula e referência.</summary>
            internal static string FrameText(GdtFrame f)
            {
                string sym;
                switch (f.Symbol)
                {
                    // Códigos da própria SE (Template\Reports\DraftFCF.txt): %PO posição, %DI Ø,
                    // %CY cilindricidade, %PP perpendicularidade, %PR paralelismo; células separadas por "|".
                    case GdtSymbol.Position: sym = "%PO"; break;
                    case GdtSymbol.Cylindricity: sym = "%CY"; break;
                    case GdtSymbol.Flatness: sym = "%FL"; break;
                    case GdtSymbol.Perpendicularity: sym = "%PP"; break;
                    case GdtSymbol.Parallelism: sym = "%PR"; break;
                    default: sym = "%CR"; break;
                }
                string t = (f.DiameterZone ? "%DI" : "") + f.Tolerance.ToString("0.0##", CultureInfo.GetCultureInfo("pt-BR"));
                return f.Datum == null ? $"{sym}|{t}" : $"{sym}|{t}|{f.Datum}";
            }

            /// <summary>Ponto na aresta da face (plano: a vertical; cilindro: a geratriz) para prender anotação.</summary>
            private bool AnchorOnFace(RevolvedFace face, bool below, out object target, out double x, out double y)
            {
                target = null; x = y = 0;
                if (face.Kind == RevolvedKind.Plane)
                {
                    DvLine v = _m.VerticalAt(face.Z0);
                    if (v == null) return false;
                    target = v.Ref; x = _m.SheetX(v.X1); y = _m.SheetY(below ? v.MinY : v.MaxY);
                    return true;
                }
                DvLine g = below ? _m.LowerGeneratrix(face.Z0, face.Z1, face.R0, face.R1) : _m.UpperGeneratrix(face.Z0, face.Z1, face.R0, face.R1);
                if (g == null) return false;
                target = g.Ref; x = _m.SheetX((g.X1 + g.X2) / 2); y = _m.SheetY((g.Y1 + g.Y2) / 2);
                return true;
            }

            /// <summary>
            /// Balão de propriedades na isométrica, como no desenho à mão: o texto é PROPERTY TEXT
            /// ("%{Massa|GP}" = propriedade da peça ligada ao balão), então acompanha a peça. Os nomes
            /// são os da instalação pt-BR da SE.
            /// </summary>
            public void PropertyBalloon()
            {
                if (IsoView == null) return;
                try
                {
                    dynamic iso = IsoView;
                    dynamic lines = iso.DVLines2d;
                    if ((int)lines.Count == 0) return;
                    // Ponta do balão na aresta mais à direita da isométrica (a ponta do eixo, como no desenho à mão).
                    object l = null; object[] a = null, b = null; double best = double.MinValue;
                    for (int i = 1; i <= (int)lines.Count; i++)
                    {
                        object li = lines.Item(i);
                        object[] ai = Call(li, "GetStartPoint", new object[] { 0.0, 0.0 }, 0, 1);
                        object[] bi = Call(li, "GetEndPoint", new object[] { 0.0, 0.0 }, 0, 1);
                        // balão em cima (com o corte ao lado): a aresta mais alta; senão a mais à direita
                        double mx = IsoBalloonAbove ? ((double)ai[1] + (double)bi[1]) / 2 : ((double)ai[0] + (double)bi[0]) / 2;
                        if (mx > best) { best = mx; l = li; a = ai; b = bi; }
                    }
                    object[] o = Call(IsoView, "GetOrigin", new object[] { 0.0, 0.0 }, 0, 1);
                    double sc = (double)iso.ScaleFactor;
                    double px = (double)o[0] + sc * ((double)a[0] + (double)b[0]) / 2;
                    double py = (double)o[1] + sc * ((double)a[1] + (double)b[1]) / 2;
                    // Texto logo à direita da isométrica, um pouco acima da ponta; a chamada vem por último
                    // (SetTerminator depois das propriedades — na ordem contrária a ponta se perde).
                    double textX = px + 0.02, textY = py + 0.017;
                    try
                    {
                        object[] rg = Call(IsoView, "Range", new object[] { 0.0, 0.0, 0.0, 0.0 }, 0, 1, 2, 3);
                        textX = Math.Max(textX, (double)rg[2] + 0.004);
                        // vértice do texto: o bloco de 5 linhas vai de +3 a −16 mm dele (medido no Desenho28) →
                        // +18 mm deixa a base 2 mm acima da isométrica
                        if (IsoBalloonAbove) { textX = (double)rg[0] + 0.020; textY = (double)rg[3] + 0.018; }
                    }
                    catch { }
                    dynamic balloon = _sheet.Balloons.Add(textX, textY, 0.0);
                    TrySet(() => balloon.Leader = true);
                    TrySet(() => balloon.Callout = 1);
                    TrySet(() => balloon.BalloonType = 0);
                    balloon.BalloonText = "%{Nome do Arquivo|GP}\rMaterial: %{Material|GP}\rÁrea de superfície: %{Área de superfície|GP}" +
                                          "\rPeso: %{Massa|GP}\rVolume: %{Volume|GP}";
                    balloon.SetTerminator((object)((dynamic)l).Reference, px, py, 0.0, false);
                    // a SE ignora o ponto do Add e põe o texto junto da ponta (sobre a isométrica, 14862.100);
                    // o vértice 1 é o texto (Move não mexe nele) — medido em 2026-12-08
                    if (IsoBalloonAbove) TrySet(() => balloon.SetVertex(1, textX, textY, 0.0));
                }
                catch (Exception ex) { _r.Failed.Add("balão de propriedades: " + Msg(ex)); }
            }

            // ---------------------------------------------------------------- conferência e tolerância

            /// <summary>
            /// A cota bate com o 3D? Senão tenta as inversões conhecidas; se nada der, apaga e relata.
            /// <paramref name="expectedMm"/> é comparado com <c>Value × 1000</c> (metros → mm; para
            /// ângulo o chamador já passa rad × 1000).
            /// </summary>
            private bool Check(object dimObj, double expectedMm, string what, Action<dynamic> fix = null, double? tolerance = null)
            {
                dynamic d = dimObj;
                double tol = tolerance ?? _o.CheckToleranceMm;
                double got = Value(d);
                if (Math.Abs(got - expectedMm) > tol && fix != null)
                {
                    try { fix(d); } catch { }
                    got = Value(d);
                }
                if (Math.Abs(got - expectedMm) <= tol) { _r.Created++; return true; }

                _r.Failed.Add($"{what}: a cota mediu {N(got)} e o 3D diz {N(expectedMm)} — apagada");
                try { d.Delete(); } catch { }
                return false;
            }

            private static double Value(dynamic d)
            {
                try { return (double)d.Value * 1000.0; } catch { return double.NaN; }
            }

            private void ApplyTolerance(object dimObj, FinishClass finish, bool external, bool withFit = true)
            {
                if (finish == null) return;
                dynamic d = dimObj;
                ToleranceBand band = finish.For(external);
                if (band == null) return; // "Verificar": sem número na tabela
                string fit = withFit ? finish.FitFor(external) : null;
                try
                {
                    d.DisplayType = fit != null ? DisplayHoleShaftWithTol : DisplayTolerance;
                    if (fit != null)
                    {
                        if (external) d.ShaftClassString = fit; else d.HoleClassString = fit;
                    }
                    d.PrimaryUpperTolerance = Tol(band.Upper);
                    d.PrimaryLowerTolerance = Tol(band.Lower);
                }
                catch (Exception ex) { _r.Failed.Add($"tolerância {band} ({finish.ColorName}): {Msg(ex)}"); }
            }

            private static void TrySet(Action a) { try { a(); } catch { } }

            private const double LeaderAngle = 0.61;   // rad, a chamada dos raios no desenho à mão

            /// <summary>
            /// Põe a cota a <paramref name="track"/> e confere pelos pontos-chave se caiu do lado
            /// certo; se não, inverte o sinal. A Solid Edge não documenta o sentido do TrackDistance
            /// e ele muda com a ordem das pegas — conferir é mais seguro que decorar.
            /// </summary>
            private static void PlaceAndVerify(object dimObj, double track, Func<object, bool> ok)
            {
                dynamic d = dimObj;
                try
                {
                    d.TrackDistance = track;
                    if (!ok(dimObj)) d.TrackDistance = -track;
                }
                catch { }
            }

            private static double KeyX(object dimObj, int i) => Key(dimObj, i)[0];
            private static double KeyY(object dimObj, int i) => Key(dimObj, i)[1];

            private static double[] Key(object dimObj, int i)
            {
                try
                {
                    object[] r = Call(dimObj, "GetKeyPoint", new object[] { i, 0.0, 0.0, 0.0, 0, 0 }, 1, 2, 3, 4, 5);
                    return new[] { (double)r[1], (double)r[2] };
                }
                catch { return new[] { double.NaN, double.NaN }; }
            }

            private const string StylePan = "PAN (mm)";
            private const string StylePanOneDecimal = "PAN (x,x mm)";
            private const string StylePanH = "PAN-H (mm)";

            /// <summary>Estilo de cota do template da casa; sem ele (outro template) fica o padrão.</summary>
            private static void SetStyle(object dimObj, string name)
            {
                try { ((dynamic)dimObj).Style.Name = name; } catch { }
            }

            /// <summary>Afastamento como a SE espera no campo de texto: "-0,01", e zero como "0".</summary>
            private static string Tol(double v) =>
                Math.Abs(v) < 1e-9 ? "0" : v.ToString("0.0##", CultureInfo.GetCultureInfo("pt-BR"));

        }

        // ======================================================================= utilitários

        internal static object[] Call(object obj, string method, object[] args, params int[] outIdx)
        {
            var pm = new ParameterModifier(args.Length);
            foreach (int i in outIdx) pm[i] = true;
            obj.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, obj, args,
                new[] { pm }, CultureInfo.InvariantCulture, null);
            return args;
        }

        private static string N(double v) => v.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"));
        private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        private static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        private static double[] Mul(double[] a, double k) => new[] { a[0] * k, a[1] * k, a[2] * k };
        private static double[] Add(double[] a, double[] b) => new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
        private static double[] Cross(double[] a, double[] b) =>
            new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        private static double[] Normalize(double[] v)
        {
            double n = Math.Sqrt(Dot(v, v));
            return new[] { v[0] / n, v[1] / n, v[2] / n };
        }
    }
}
