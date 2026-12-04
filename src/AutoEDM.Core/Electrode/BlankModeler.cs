using System;
using System.Reflection;
using System.Runtime.InteropServices;
using AutoEDM.Diagnostics;
using AutoEDM.Model;

namespace AutoEDM.Electrode
{
    /// <summary>
    /// Modela um BLOCO sólido (blank) num PartDocument via sketch + extrusão — a receita
    /// validada nos Logs 33/34. É operação STANDALONE (no documento da peça), então NÃO
    /// precisa de edição in-place (que está bloqueada por COM).
    ///
    /// Receita: ProfileSets.Add() → Profiles.Add(RefPlanes.Item(planeIndex)) →
    /// Lines2d.AddBy2Points×4 → Profile.End(1) → Models.AddFiniteExtrudedProtrusion(
    /// 1, SolidEdgePart.Profile[] TIPADO, side, distMetros) → ProfileSet.Delete().
    /// O array de perfis precisa ser tipado (SAFEARRAY(IDispatch)); object[] falha.
    /// A sketch é criada por código (fica travada p/ o usuário) e apagada ao fim —
    /// válido em modelagem SÍNCRONA, onde o bloco não depende da sketch.
    ///
    /// Origem da peça = CENTRO da seção, na BASE do bloco (Z=0 local); o bloco sobe +Z.
    /// Assim, ao posicionar a ocorrência com PutOrigin(centro XY, fundo Z), a base do
    /// bloco encosta no fundo do bolsão e sobe em direção à superfície.
    ///
    /// Unidades (revisão 2026-07-23, docs/REVISAO-AutoEDM.md P1.2): todo parâmetro público
    /// deste arquivo é em MILÍMETROS (sufixo Mm); a conversão para METROS (domínio da API do
    /// Solid Edge) é feita com <see cref="Units.MmToM"/> logo antes de cada chamada COM — nunca
    /// `/1000.0`/`/2000.0` soltos.
    /// </summary>
    public static class BlankModeler
    {
        private static bool _holeApiLogged;

        /// <summary>
        /// Cria o bloco (dimensões em mm) no <paramref name="partDoc"/>. Lança se a
        /// extrusão falhar. <paramref name="planeIndex"/>/<paramref name="extrudeSide"/>
        /// são calibráveis para acertar a orientação (footprint no XY, altura em +Z).
        /// </summary>
        // extrudeSide: 1=igLeft (−normal), 2=igRight (+normal), 3=igSymmetric. Para o
        // eletrodo, o bloco sobe da base (fundo) em +Z, então side=2 (Log 35: side=1 ia
        // para −Z, invertido).
        //
        // baseLiftMm: LEVANTA o bloco dentro da própria peça (2º deslocamento, pedido do
        // Carlos). A origem (Z=0) fica na SUPERFÍCIE de queima; o bloco é modelado
        // 'baseLiftMm' acima, deixando espaço para a forma copiada e o corpo do eletrodo
        // entre a superfície e a base do holder. 0 = bloco colado na origem (comportamento
        // antigo). O plano-base é criado por offset (AddParallelByDistance, mesma receita
        // validada do plano de topo dos furos) e escondido depois.
        // centerXmm/centerYmm: DESLOCA o centro da seção no plano (mm). Default 0 = na
        // origem (fluxo da montagem, onde a origem já é o centro da queima). No fluxo
        // "bloco sobre superfícies" (peça), a forma copiada pode estar longe da origem,
        // então o bloco é centrado na PEGADA das superfícies. Devolve a feature de
        // protrusão criada (p/ o Preview poder apagar).
        // liftSide: PARA QUE LADO o plano-base se desloca — 2 = igRight (+normal), 1 = igLeft
        // (−normal). Default 2, que é o único comportamento que existia antes desta opção, então
        // nenhum chamador de eletrodo muda. Existe porque a DISTÂNCIA de
        // AddParallelByDistance é positiva e quem escolhe a direção é este argumento: para
        // deslocar para o lado negativo não se passa distância negativa, passa-se liftSide=1
        // (por isso a distância vai em Math.Abs).
        public static dynamic CreateBox(dynamic partDoc, double sizeXmm, double sizeYmm, double heightMm,
            int planeIndex = 1, int extrudeSide = 2, double baseLiftMm = 0.0,
            double centerXmm = 0.0, double centerYmm = 0.0, int liftSide = 2)
        {
            double hx = Units.MmToM(sizeXmm) / 2.0, hy = Units.MmToM(sizeYmm) / 2.0; // metade da seção, em METROS
            double h = Units.MmToM(heightMm);                        // altura em METROS
            double cx = Units.MmToM(centerXmm), cy = Units.MmToM(centerYmm); // centro em METROS

            dynamic plane = partDoc.RefPlanes.Item(planeIndex);
            bool liftedPlane = false;
            if (Math.Abs(baseLiftMm) > 1e-6)
            {
                try
                {
                    plane = partDoc.RefPlanes.AddParallelByDistance(
                        partDoc.RefPlanes.Item(planeIndex), Units.MmToM(Math.Abs(baseLiftMm)), liftSide,
                        Type.Missing, Type.Missing, Type.Missing);
                    liftedPlane = true;
                }
                catch (Exception e)
                {
                    Log.Warn($"Plano-base do bloco (lift {baseLiftMm:0.0}mm) falhou; usando Item({planeIndex}): {e.GetBaseException().Message}");
                    plane = partDoc.RefPlanes.Item(planeIndex);
                }
            }
            Log.Info($"Bloco: sketch no plano '{SafeName(plane)}' (lift {baseLiftMm:0.0}mm acima da superfície), " +
                     $"{sizeXmm:0.0}×{sizeYmm:0.0}×{heightMm:0.0} mm, side={extrudeSide}.");

            dynamic profileSet = partDoc.ProfileSets.Add();
            dynamic profile = profileSet.Profiles.Add(plane);

            // Introspecção 1-shot p/ os FUROS de fixação (M6 + 2×Ø4): descobrir a API de
            // círculos (Profile.Circles2d?) e de corte (Models.AddFiniteExtrudedCutout?).
            if (!_holeApiLogged)
            {
                _holeApiLogged = true;
                try { AutoEDM.Com.ComDiagnostics.LogMembers("Profile (furos: achar Circles2d)", (object)profile); } catch { }
                try { AutoEDM.Com.ComDiagnostics.LogMembers("Models (furos: achar cutout/hole)", (object)partDoc.Models); } catch { }
            }

            dynamic lines = profile.Lines2d;
            lines.AddBy2Points(cx - hx, cy - hy, cx + hx, cy - hy);
            lines.AddBy2Points(cx + hx, cy - hy, cx + hx, cy + hy);
            lines.AddBy2Points(cx + hx, cy + hy, cx - hx, cy + hy);
            lines.AddBy2Points(cx - hx, cy + hy, cx - hx, cy - hy);
            profile.End(1); // 1 = perfil fechado

            var arr = new SolidEdgePart.Profile[] { (SolidEdgePart.Profile)profile };
            object ext = ((object)partDoc.Models).GetType().InvokeMember("AddFiniteExtrudedProtrusion",
                BindingFlags.InvokeMethod, null, partDoc.Models,
                new object[] { 1, arr, extrudeSide, h });

            // Sketch criada por código -> apagar (síncrono; o bloco sobrevive). CONFERIDO:
            // um Delete() que não lança pode não ter apagado nada, e aí o esboço fica preso no
            // nó "Ordenado" sem o usuário conseguir remover — ver AutoEDM.Com.SketchScope.
            AutoEDM.Com.SketchScope.DeleteVerified(partDoc, (object)profileSet, "Bloco");

            // O plano-base do lift é construção; some da árvore (só invisível, apagá-lo
            // poderia invalidar a feature em ordenado — lição do fix #4).
            if (liftedPlane) { try { plane.Visible = false; } catch { } }
            return ext;
        }

        /// <summary>
        /// Bloco REDONDO (blank cilíndrico do catálogo, ex.: RED) — círculo por sketch +
        /// extrusão, mesma receita validada do <see cref="CreateBox"/> (Circles2d.AddByCenterRadius
        /// é validado, Log dos furos). <paramref name="baseLiftMm"/> levanta a base como no box.
        /// </summary>
        public static dynamic CreateCylinder(dynamic partDoc, double diameterMm, double heightMm,
            int planeIndex = 1, int extrudeSide = 2, double baseLiftMm = 0.0,
            double centerXmm = 0.0, double centerYmm = 0.0, int liftSide = 2)
        {
            double r = Units.MmToM(diameterMm) / 2.0; // raio em METROS
            double h = Units.MmToM(heightMm);
            double cx = Units.MmToM(centerXmm), cy = Units.MmToM(centerYmm); // centro em METROS

            dynamic plane = partDoc.RefPlanes.Item(planeIndex);
            bool liftedPlane = false;
            if (Math.Abs(baseLiftMm) > 1e-6)
            {
                try
                {
                    plane = partDoc.RefPlanes.AddParallelByDistance(
                        partDoc.RefPlanes.Item(planeIndex), Units.MmToM(Math.Abs(baseLiftMm)), liftSide,
                        Type.Missing, Type.Missing, Type.Missing);
                    liftedPlane = true;
                }
                catch (Exception e)
                {
                    Log.Warn($"Plano-base do cilindro (lift {baseLiftMm:0.0}mm) falhou: {e.GetBaseException().Message}");
                    plane = partDoc.RefPlanes.Item(planeIndex);
                }
            }
            Log.Info($"Bloco REDONDO: sketch no plano '{SafeName(plane)}' (lift {baseLiftMm:0.0}mm), " +
                     $"Ø{diameterMm:0.0}×{heightMm:0.0} mm, side={extrudeSide}.");

            dynamic profileSet = partDoc.ProfileSets.Add();
            dynamic profile = profileSet.Profiles.Add(plane);
            profile.Circles2d.AddByCenterRadius(cx, cy, r);
            profile.End(1);

            var arr = new SolidEdgePart.Profile[] { (SolidEdgePart.Profile)profile };
            object ext = ((object)partDoc.Models).GetType().InvokeMember("AddFiniteExtrudedProtrusion",
                BindingFlags.InvokeMethod, null, partDoc.Models,
                new object[] { 1, arr, extrudeSide, h });

            AutoEDM.Com.SketchScope.DeleteVerified(partDoc, (object)profileSet, "Bloco");
            if (liftedPlane) { try { plane.Visible = false; } catch { } }
            return ext;
        }

        /// <summary>
        /// FAIXA DE MEDIÇÃO (anatomia real, [[electrode-anatomy]]): um degrau um pouco
        /// MENOR que o blank, <paramref name="bandHeightMm"/> mm de altura (default 5),
        /// logo ABAIXO do bloco (topo da faixa = base do bloco), com um CHANFRO de
        /// orientação 1×45° no canto X+ Y− para o operador medir/orientar o eletrodo.
        ///
        /// O chanfro é desenhado DIRETO no perfil 2D (corta o canto X+ Y− com uma linha a
        /// 45°) e extrudado — MUITO mais robusto que a feature de Chamfer 3D, que exigiria
        /// achar a aresta vertical certa (frágil por COM). Mesma receita validada de
        /// sketch+extrusão (<see cref="CreateBox"/>). Extrusão +Z (side=2) a partir de um
        /// plano na base da faixa; funde com o bloco (protrusão). Devolve o handle.
        ///
        /// NUNCA lança: a faixa é secundária ao bloco.
        /// </summary>
        public static dynamic AddMeasurementBand(dynamic partDoc,
            double blockXmm, double blockYmm, double bandTopZmm,
            double bandHeightMm = 5.0, double marginMm = 0.5, double chamferLegMm = 3.0,
            double centerXmm = 0.0, double centerYmm = 0.0)
        {
            object ext = null;
            try
            {
                double bandBaseZmm = bandTopZmm - bandHeightMm;
                double hx = Units.MmToM(blockXmm / 2.0 - marginMm); // meia-seção (m)
                double hy = Units.MmToM(blockYmm / 2.0 - marginMm);
                double cx = Units.MmToM(centerXmm), cy = Units.MmToM(centerYmm);
                double h = Units.MmToM(bandHeightMm);

                // Perna do chanfro limitada a ~40% do menor lado (não engolir a seção).
                double leg = Units.MmToM(chamferLegMm);
                double maxLeg = Math.Min(2 * hx, 2 * hy) * 0.4;
                if (leg > maxLeg) leg = maxLeg;
                if (leg < 1e-5 || hx <= 0 || hy <= 0)
                {
                    Log.Warn($"Faixa de medição: seção {blockXmm - 2 * marginMm:0.0}×{blockYmm - 2 * marginMm:0.0} pequena demais — pulada.");
                    return null;
                }

                dynamic plane = partDoc.RefPlanes.Item(1);
                bool lifted = false;
                if (Math.Abs(bandBaseZmm) > 1e-6)
                {
                    try
                    {
                        plane = partDoc.RefPlanes.AddParallelByDistance(
                            partDoc.RefPlanes.Item(1), Units.MmToM(bandBaseZmm), 2,
                            Type.Missing, Type.Missing, Type.Missing);
                        lifted = true;
                    }
                    catch (Exception e)
                    {
                        Log.Warn($"Plano da faixa (Z={bandBaseZmm:0.0}mm) falhou: {e.GetBaseException().Message}");
                        plane = partDoc.RefPlanes.Item(1);
                    }
                }

                Log.Info($"Faixa de medição: {blockXmm - 2 * marginMm:0.0}×{blockYmm - 2 * marginMm:0.0}×{bandHeightMm:0.0} mm " +
                         $"(margem {marginMm:0.0}/lado), chanfro 45° {Units.MToMm(leg):0.0}mm no canto X+ Y−, base Z={bandBaseZmm:0.0}, topo Z={bandTopZmm:0.0}.");

                dynamic profileSet = partDoc.ProfileSets.Add();
                dynamic profile = profileSet.Profiles.Add(plane);
                dynamic lines = profile.Lines2d;
                // Retângulo centrado com o canto X+ Y− (cx+hx, cy−hy) cortado a 45°.
                lines.AddBy2Points(cx - hx,       cy - hy,       cx + hx - leg, cy - hy);        // base (até o chanfro)
                lines.AddBy2Points(cx + hx - leg, cy - hy,       cx + hx,       cy - hy + leg);  // chanfro 45° (canto X+ Y−)
                lines.AddBy2Points(cx + hx,       cy - hy + leg, cx + hx,       cy + hy);        // lado direito (X+)
                lines.AddBy2Points(cx + hx,       cy + hy,       cx - hx,       cy + hy);        // topo (Y+)
                lines.AddBy2Points(cx - hx,       cy + hy,       cx - hx,       cy - hy);        // lado esquerdo (X−)
                profile.End(1);

                var arr = new SolidEdgePart.Profile[] { (SolidEdgePart.Profile)profile };
                ext = RetryStaleCom(() =>
                    ((object)partDoc.Models).GetType().InvokeMember("AddFiniteExtrudedProtrusion",
                        BindingFlags.InvokeMethod, null, partDoc.Models,
                        new object[] { 1, arr, 2, h }), "Faixa de medição (extrusão)");

                AutoEDM.Com.SketchScope.DeleteVerified(partDoc, (object)profileSet, "Faixa de medição");
                if (lifted) { try { plane.Visible = false; } catch { } }
                Log.Info(FeatureFailed(ext) ? "  Faixa: feature com Status FALHA." : "  Faixa de medição criada ✓.");
            }
            catch (Exception ex) { Log.Warn($"Faixa de medição falhou (bloco preservado): {ex.GetBaseException().Message}"); }
            return ext;
        }

        /// <summary>
        /// FAIXA DE MEDIÇÃO REDONDA (Carlos, 2026-07-17): para blank REDONDO a faixa acompanha
        /// o diâmetro do bloco (menos a margem) e, em vez do chanfro de canto (que não existe
        /// num círculo), leva um FLAT — uma face chata voltada para Y− — como referência de
        /// orientação. Perfil = arco MAIOR (contorna por cima, longe do flat) + uma linha reta
        /// fechando o flat embaixo (Y−). <paramref name="flatDepthMm"/> é o quanto o flat
        /// "morde" o círculo (mesma ideia/valor do <c>ChamferLegMm</c> do blank quadrado/retangular).
        ///
        /// Arco por 3 PONTOS (`Arcs2d.AddByStartAlongEnd`) — confirmado real pelo log do Carlos
        /// (2026-07-17: `AddByCenterStartEndAngle` NÃO existe; os membros reais de Arcs2d são
        /// `AddAsFillet/AddAsFilletNoTrim/AddByCenterStartEnd/AddByStartAlongEnd`). Escolhido
        /// `AddByStartAlongEnd` (start+ponto-do-meio+end, todos NO círculo) em vez de
        /// `AddByCenterStartEnd` de propósito: 3 pontos sobre o arco definem ele SEM ambiguidade
        /// de sentido (o "along" = topo do círculo, longe do flat, força o arco MAIOR) — com
        /// centro+start+end haveria 2 arcos possíveis (maior/menor) e nenhuma flag de qual usar
        /// foi confirmada. Se mesmo assim falhar, o catch loga as ASSINATURAS reais (via
        /// LogSignatures) para corrigir sem adivinhar de novo. NUNCA lança: a faixa é secundária.
        /// </summary>
        public static dynamic AddMeasurementBandRound(dynamic partDoc,
            double blockDiameterMm, double bandTopZmm,
            double bandHeightMm = 5.0, double marginMm = 0.5, double flatDepthMm = 3.0,
            double centerXmm = 0.0, double centerYmm = 0.0)
        {
            object ext = null;
            try
            {
                double bandBaseZmm = bandTopZmm - bandHeightMm;
                double radiusMm = blockDiameterMm / 2.0 - marginMm;
                if (radiusMm <= 0)
                {
                    Log.Warn($"Faixa de medição (redonda): diâmetro {blockDiameterMm - 2 * marginMm:0.0} pequeno demais — pulada.");
                    return null;
                }

                // Flat limitado a 60% do raio (não pode "morder" mais que meio círculo).
                double flatLeg = Math.Min(flatDepthMm, radiusMm * 0.6);
                double chordDistMm = radiusMm - flatLeg;        // distância do centro à corda do flat (mm)
                double halfWidthMm = Math.Sqrt(Math.Max(0.0, radiusMm * radiusMm - chordDistMm * chordDistMm));
                if (flatLeg < 1e-5 || halfWidthMm < 1e-5)
                {
                    Log.Warn($"Faixa de medição (redonda): raio {radiusMm:0.0}mm pequeno demais p/ o flat {flatDepthMm:0.0}mm — pulada.");
                    return null;
                }

                double r = Units.MmToM(radiusMm), cx = Units.MmToM(centerXmm), cy = Units.MmToM(centerYmm);
                double chordY = Units.MmToM(chordDistMm), halfW = Units.MmToM(halfWidthMm);
                double h = Units.MmToM(bandHeightMm);

                dynamic plane = partDoc.RefPlanes.Item(1);
                bool lifted = false;
                if (Math.Abs(bandBaseZmm) > 1e-6)
                {
                    try
                    {
                        plane = partDoc.RefPlanes.AddParallelByDistance(
                            partDoc.RefPlanes.Item(1), Units.MmToM(bandBaseZmm), 2,
                            Type.Missing, Type.Missing, Type.Missing);
                        lifted = true;
                    }
                    catch (Exception e)
                    {
                        Log.Warn($"Plano da faixa redonda (Z={bandBaseZmm:0.0}mm) falhou: {e.GetBaseException().Message}");
                        plane = partDoc.RefPlanes.Item(1);
                    }
                }

                Log.Info($"Faixa de medição REDONDA: Ø{radiusMm * 2:0.0}×{bandHeightMm:0.0} mm (margem {marginMm:0.0}), " +
                         $"flat {flatLeg:0.0}mm em Y−, base Z={bandBaseZmm:0.0}, topo Z={bandTopZmm:0.0}.");

                dynamic profileSet = partDoc.ProfileSets.Add();
                dynamic profile = profileSet.Profiles.Add(plane);

                // Pontos onde o flat corta o círculo (y = cy - chordY) + um ponto no TOPO
                // (longe do flat) para o arco de 3 pontos passar por cima, nunca pelo flat.
                double xLeft = cx - halfW, xRight = cx + halfW, yFlat = cy - chordY;
                double xTop = cx, yTop = cy + r;

                try
                {
                    profile.Arcs2d.AddByStartAlongEnd(xRight, yFlat, xTop, yTop, xLeft, yFlat);
                }
                catch (Exception exArc)
                {
                    Log.Warn($"Faixa redonda: Arcs2d.AddByStartAlongEnd falhou ({exArc.GetBaseException().Message}) — dumping assinaturas reais de Arcs2d p/ corrigir sem adivinhar.");
                    try { AutoEDM.Com.ComDiagnostics.LogSignatures((object)profile.Arcs2d, "AddByStartAlongEnd", "AddByCenterStartEnd", "AddAsFillet", "AddAsFilletNoTrim"); } catch { }
                    AutoEDM.Com.SketchScope.DeleteVerified(partDoc, (object)profileSet, "Faixa redonda");
                    return null;
                }
                profile.Lines2d.AddBy2Points(xLeft, yFlat, xRight, yFlat); // fecha o flat (corda em Y−)
                profile.End(1);

                var arr = new SolidEdgePart.Profile[] { (SolidEdgePart.Profile)profile };
                ext = RetryStaleCom(() =>
                    ((object)partDoc.Models).GetType().InvokeMember("AddFiniteExtrudedProtrusion",
                        BindingFlags.InvokeMethod, null, partDoc.Models,
                        new object[] { 1, arr, 2, h }), "Faixa de medição redonda (extrusão)");

                AutoEDM.Com.SketchScope.DeleteVerified(partDoc, (object)profileSet, "Faixa redonda");
                if (lifted) { try { plane.Visible = false; } catch { } }
                Log.Info(FeatureFailed(ext) ? "  Faixa redonda: feature com Status FALHA." : "  Faixa de medição redonda criada ✓.");
            }
            catch (Exception ex) { Log.Warn($"Faixa de medição redonda falhou (bloco preservado): {ex.GetBaseException().Message}"); }
            return ext;
        }

        private static string SafeName(dynamic o) { try { return (string)o.Name; } catch { return "?"; } }

        /// <summary>
        /// Os furos de fixação (M6 central + 2×Ø4 a DowelCenterDistance) CABEM no bloco
        /// (com folga <paramref name="fixEdge"/> até a borda)? Considera as duas colocações:
        /// ao longo do maior lado (eixo) OU na diagonal a 45° (bloco pequeno/quadrado). Se
        /// nenhuma couber, o chamador usa o EIXO de fixação (<see cref="AddShaft"/>).
        /// </summary>
        public static bool FixationHolesFit(double blockXmm, double blockYmm, FixationPattern fix, double fixEdge = 2.0)
        {
            fix = fix ?? new FixationPattern();
            double span  = fix.DowelCenterDistance + fix.DowelDiameter + 2 * fixEdge;                 // eixo dos 2×Ø4
            double cross = fix.DowelDiameter + 2 * fixEdge;                                            // largura
            double diag  = fix.DowelCenterDistance / Math.Sqrt(2.0) + fix.DowelDiameter + 2 * fixEdge; // 45°
            double lng = Math.Max(blockXmm, blockYmm), sht = Math.Min(blockXmm, blockYmm);
            bool axisFits = lng >= span && sht >= cross;
            bool diagFits = sht >= diag;
            return axisFits || diagFits;
        }

        /// <summary>
        /// Fixação ALTERNATIVA por EIXO: quando os furos M6+2×Ø4 não cabem, modela um EIXO
        /// cilíndrico no TOPO do bloco (para prender num suporte com furo + parafuso lateral).
        /// Usa Ø <see cref="FixationPattern.ShaftDiameterLarge"/> (9,6) quando cabe no topo com
        /// folga; senão o menor (6,1). Cilindro por sketch(círculo)+extrusão +Z, no plano de topo.
        /// NUNCA lança (fixação é secundária ao bloco).
        /// </summary>
        public static dynamic AddShaft(dynamic partDoc, double blockXmm, double blockYmm, double blockTopZmm,
            FixationPattern fix = null, double centerXmm = 0.0, double centerYmm = 0.0)
        {
            fix = fix ?? new FixationPattern();
            object shaft = null;
            try
            {
                double margin = 2.0; // folga do eixo até a borda do topo (mm)
                double maxDia = Math.Min(blockXmm, blockYmm) - 2 * margin;
                double dia = fix.ShaftDiameterLarge <= maxDia ? fix.ShaftDiameterLarge : fix.ShaftDiameterSmall;
                bool tight = dia > maxDia;
                double cx = Units.MmToM(centerXmm), cy = Units.MmToM(centerYmm); // centro do eixo (= centro do bloco), METROS
                Log.Info($"Eixo de fixação Ø{dia:0.#}×{fix.ShaftHeight:0.0} no topo (bloco {blockXmm:0.0}×{blockYmm:0.0}, topo Z={blockTopZmm:0.0})" +
                         (tight ? " [APERTADO na borda — confira]" : "") + ".");

                dynamic plane;
                try
                {
                    plane = partDoc.RefPlanes.AddParallelByDistance(
                        partDoc.RefPlanes.Item(1), Units.MmToM(blockTopZmm), 2,
                        Type.Missing, Type.Missing, Type.Missing);
                }
                catch (Exception e) { Log.Warn($"Plano do topo p/ eixo falhou: {e.GetBaseException().Message}"); return null; }

                dynamic ps = partDoc.ProfileSets.Add();
                try
                {
                    dynamic prof = ps.Profiles.Add(plane);
                    prof.Circles2d.AddByCenterRadius(cx, cy, Units.MmToM(dia) / 2.0);
                    prof.End(1);
                    var arr = new SolidEdgePart.Profile[] { (SolidEdgePart.Profile)prof };
                    // side=2: sobe +Z a partir do topo do bloco (protrusão, funde com o bloco).
                    shaft = RetryStaleCom(() =>
                    {
                        return ((object)partDoc.Models).GetType().InvokeMember("AddFiniteExtrudedProtrusion",
                            BindingFlags.InvokeMethod, null, partDoc.Models,
                            new object[] { 1, arr, 2, Units.MmToM(fix.ShaftHeight) });
                    }, "Eixo (extrusão)");
                    Log.Info(FeatureFailed(shaft) ? "  Eixo: feature com Status FALHA." : $"  Eixo Ø{dia:0.#} criado ✓.");
                }
                finally { AutoEDM.Com.SketchScope.DeleteVerified(partDoc, (object)ps, "Eixo de fixação"); }
                try { plane.Visible = false; } catch { }
            }
            catch (Exception ex) { Log.Warn($"Eixo de fixação falhou (bloco preservado): {ex.GetBaseException().Message}"); }
            return shaft;
        }

        /// <summary>
        /// Onde ficam os 2 pinos em relação ao centro do bloco: ao longo do MAIOR lado se couber (borda ≥ 2 mm);
        /// senão (bloco pequeno, ex. QUAD 19) na DIAGONAL a 45°, que aproveita mais espaço até a borda (regra do
        /// Carlos: "blocos 19×19 -> furos a 45°"). Lógica pura.
        /// </summary>
        public static double[][] DowelOffsets(double blockXmm, double blockYmm, FixationPattern fix, out string layout)
        {
            double half = fix.DowelCenterDistance / 2.0;
            double fixEdge = 2.0; // folga mínima do furo até a borda do bloco (mm)
            double longDim = Math.Max(blockXmm, blockYmm), shortDim = Math.Min(blockXmm, blockYmm);
            bool axisFits = longDim >= fix.DowelCenterDistance + fix.DowelDiameter + 2 * fixEdge
                         && shortDim >= fix.DowelDiameter + 2 * fixEdge;
            if (axisFits)
            {
                bool alongX = blockXmm >= blockYmm;
                layout = "eixo " + (alongX ? "X" : "Y");
                return alongX ? new[] { new[] { -half, 0.0 }, new[] { half, 0.0 } } : new[] { new[] { 0.0, -half }, new[] { 0.0, half } };
            }
            double c = half / Math.Sqrt(2.0); // projeção do meio-vão na diagonal
            layout = "diagonal 45°";
            return new[] { new[] { -c, -c }, new[] { c, c } };
        }

        /// <summary>
        /// Fura a fixação no TOPO da base, cega: M6 central (Ø5×8) + 2×Ø4×9 a 15 mm,
        /// alinhados ao MAIOR lado do blank (quadrado => X). Os perfis são desenhados num
        /// PLANO OFFSET no topo (AddParallelByDistance, aridade 6) — desenhar direto na
        /// face de topo dava InvalidCastException no cast do Profile (Log 49). Cada furo
        /// é 1 perfil (2 Holes2d num perfil só fazia 1); corta side=1 (–normal, p/ dentro).
        ///
        /// AUTO-VERIFICAÇÃO: após furar, lê as faces CILÍNDRICAS do corpo e loga o centro
        /// XY/Ø/faixa Z reais de cada furo, comparando com o pedido — se o frame 2D do
        /// plano offset estiver deslocado (suspeita do Log 48, Ø4 fora do lugar), o log
        /// mostra o delta exato em vez de depender de inspeção visual.
        ///
        /// O M6 central sai ROSCADO pelo recurso de furação (Carlos, 2026-07-15): HoleData
        /// igTappedHole=37 + props de rosca preenchidas NA MÃO (M6×1,0) + AddSync — Receita A,
        /// validada nos Logs 55/58 ("FURO CRIADO ✓"). O E_FAIL antigo vinha de HoleData de
        /// rosca INCOMPLETO (`ThreadDataByDescription` falhava); com os valores na mão o furo
        /// é criado. Se ainda assim não vingar, cai no FALLBACK Ø5 simples (broca de rosca; o
        /// operador tapea) em doc fresco — nunca perde o furo central. Ver [[electrode-anatomy]].
        ///
        /// NUNCA lança: furos são secundários ao bloco, então qualquer falha é logada e
        /// o bloco segue para o SaveAs.
        /// </summary>
        public static System.Collections.Generic.List<object> AddFixationHoles(dynamic partDoc, double blockXmm, double blockYmm, double holderHmm,
            double baseLiftMm = 0.0, FixationPattern fix = null, double centerXmm = 0.0, double centerYmm = 0.0)
        {
            fix = fix ?? new FixationPattern();
            var created = new System.Collections.Generic.List<object>();
            try
            {
                int mode = 1; try { mode = (int)partDoc.ModelingMode; } catch { }
                dynamic model = partDoc.Models.Item(1);

                // Diagnóstico da direção/posição da extrusão: com a origem na SUPERFÍCIE e o
                // bloco levantado, esperado Z ∈ [baseLift, baseLift+H]. Se sair [-H,...], o
                // side do CreateBox está invertido.
                FindTopPlanarFace(model, out double bzMin, out double bzMax);
                Log.Info($"  Bloco Z ∈ [{bzMin:0.0}, {bzMax:0.0}] mm (esperado [{baseLiftMm:0.0}, {baseLiftMm + holderHmm:0.0}]: origem na superfície de QUEIMA, bloco levantado {baseLiftMm:0.0}mm).");

                double topZmm = baseLiftMm + holderHmm; // topo do bloco (cada furo cria seu plano)

                // Orientação dos 2×Ø4: ao longo do MAIOR lado SE couber (borda >= fixEdge);
                // senão (bloco pequeno, ex. QUAD 19) na DIAGONAL a 45°, que aproveita mais
                // espaço até a borda (regra do Carlos: "blocos 19×19 -> furos a 45°").
                double[][] at = DowelOffsets(blockXmm, blockYmm, fix, out string layout);
                double d1x = at[0][0], d1y = at[0][1], d2x = at[1][0], d2y = at[1][1];
                Log.Info($"Furos (ModelingMode={mode}): {fix.CenterThread} ROSCADO — broca Ø{fix.CenterTapDrillDiameter:0.#}, " +
                         $"furo {fix.CenterHoleDepth:0.#} (até o ombro, ponta {fix.CenterBottomAngle:0.#}°), " +
                         $"rosca {fix.CenterThreadDepth:0.#}, chanfro {fix.CenterChamferSetback:0.##}×{fix.CenterChamferAngle:0.#}° + " +
                         $"2×Ø{fix.DowelDiameter:0.#}×{fix.DowelDepth:0.#} (até o ombro, ponta {fix.DowelBottomAngle:0.#}°, chanfro {fix.DowelChamferSetback:0.##}×{fix.DowelChamferAngle:0.#}°) " +
                         $"@ {fix.DowelCenterDistance:0.#} ({layout}); bloco {blockXmm:0.0}×{blockYmm:0.0}.");

                // RAIZ dos furos (log 2026-07-15): o `Holes.AddSync` do M6 DESCONECTA o proxy
                // da peça (RPC_E_DISCONNECTED 0x80010108) — nem retry nem DelayCompute salvam
                // (o objeto morre; bloco/faixa por AddFiniteExtrudedProtrusion NÃO desconectam).
                // SOLUÇÃO: cada furo RE-ADQUIRE o documento FRESCO de Application.ActiveDocument
                // (o Application sobrevive) e cria plano/HoleData/perfil próprios. Assim a
                // desconexão do furo anterior não contamina o próximo.
                dynamic app = null; try { app = partDoc.Application; } catch { }
                if (app == null) { Log.Warn("  Fixação: sem Application para re-adquirir o doc por furo — abortando furos."); return created; }

                LogBodiesDiag(partDoc); // diagnóstico: quantos corpos (surface copiada + bloco?)

                // Central = M6 ROSCADO. A designação vai como o SE a conhece na base de furos
                // ("M6"); "M6x1.0" NÃO existe em tabela nenhuma do SE (o passo grosso é o "M6"
                // seco). Se a rosca não vingar, refaz como Ø5 simples (broca de rosca; o
                // operador tapea) em doc FRESCO — nunca perde o furo central.
                object m6 = HoleAt(app, topZmm, fix.CenterTapDrillDiameter, fix.CenterHoleDepth, centerXmm + 0.0, centerYmm + 0.0, "M6 roscado", fix.CenterThread, fix);
                if (m6 == null || FeatureFailed(m6))
                {
                    Log.Warn("  M6 roscado não vingou — refazendo o furo central como Ø5 simples (broca de rosca).");
                    m6 = HoleAt(app, topZmm, fix.CenterTapDrillDiameter, fix.CenterHoleDepth, centerXmm + 0.0, centerYmm + 0.0, "M6 (Ø5 simples)");
                }
                created.Add(m6);
                // Os 2 pinos são IGUAIS: um grupo, como a interface faz (Carlos, 2026-11-09) — editar um
                // edita os dois, e "Separar" no SE solta um deles. Se o grupo não vingar, um por um.
                object pins = PinGroup(app, topZmm, fix,
                    new[] { new[] { centerXmm + d1x, centerYmm + d1y }, new[] { centerXmm + d2x, centerYmm + d2y } });
                if (pins != null) created.Add(pins);
                else
                {
                    created.Add(HoleAt(app, topZmm, fix.DowelDiameter, fix.DowelDepth, centerXmm + d1x, centerYmm + d1y, "Ø4 #1", dowel: fix));
                    created.Add(HoleAt(app, topZmm, fix.DowelDiameter, fix.DowelDepth, centerXmm + d2x, centerYmm + d2y, "Ø4 #2", dowel: fix));
                }
                created.RemoveAll(f => f == null);

                // Verificação numérica: onde os furos REALMENTE caíram (doc fresco).
                try
                {
                    VerifyHoles((dynamic)app.ActiveDocument.Models.Item(1),
                        new[] { centerXmm + 0.0, centerXmm + d1x, centerXmm + d2x }, new[] { centerYmm + 0.0, centerYmm + d1y, centerYmm + d2y },
                        new[] { fix.CenterTapDrillDiameter, fix.DowelDiameter, fix.DowelDiameter },
                        new[] { "M6 (Ø5)", "Ø4 #1", "Ø4 #2" });
                }
                catch (Exception e) { Log.Warn("  [verif] falhou: " + e.GetBaseException().Message); }
            }
            catch (Exception ex)
            {
                Log.Warn($"Furação de fixação falhou (bloco preservado): {ex.GetBaseException().Message}");
            }
            return created;
        }

        /// <summary>
        /// Lê as faces CILÍNDRICAS do corpo (Body.Faces[10] = igQueryCylinder) e loga o
        /// centro XY / Ø / faixa Z reais; casa cada furo pedido com o cilindro mais próximo
        /// e avisa se o desvio passa de 0,5 mm ou se o furo não foi achado. É a prova
        /// numérica de onde a furação caiu (dispensa inspeção visual p/ diagnosticar).
        /// </summary>
        private static void VerifyHoles(dynamic model, double[] expX, double[] expY, double[] expDia, string[] labels)
        {
            try
            {
                var cx = new System.Collections.Generic.List<double>();
                var cy = new System.Collections.Generic.List<double>();
                var cd = new System.Collections.Generic.List<double>();
                dynamic cyls = model.Body.Faces[10]; // igQueryCylinder
                int n = 0; try { n = (int)cyls.Count; } catch { }
                for (int i = 1; i <= n; i++)
                {
                    object f;
                    try { f = cyls.Item(i); } catch { continue; }
                    if (!AutoEDM.Selection.FaceGeometry.TryGetRangeMm(f, out double[] mn, out double[] mx)) continue;
                    double x = (mn[0] + mx[0]) / 2.0, y = (mn[1] + mx[1]) / 2.0, dia = mx[0] - mn[0];
                    cx.Add(x); cy.Add(y); cd.Add(dia);
                    Log.Info($"  [verif] cilindro {i}: centro ({x:0.00}, {y:0.00}) mm, Ø{dia:0.0}, Z ∈ [{mn[2]:0.0}, {mx[2]:0.0}].");
                }
                for (int k = 0; k < expX.Length; k++)
                {
                    int best = -1; double bd = double.MaxValue;
                    for (int i = 0; i < cx.Count; i++)
                    {
                        double d = Math.Sqrt((cx[i] - expX[k]) * (cx[i] - expX[k]) + (cy[i] - expY[k]) * (cy[i] - expY[k]));
                        if (d < bd) { bd = d; best = i; }
                    }
                    if (best < 0) { Log.Warn($"  [verif] {labels[k]}: NENHUM cilindro no corpo — furo não criado."); continue; }
                    if (bd > 0.5)
                        Log.Warn($"  [verif] {labels[k]}: pedido ({expX[k]:0.0}, {expY[k]:0.0}), mais próximo ({cx[best]:0.00}, {cy[best]:0.00}) — DESVIO {bd:0.00} mm!");
                    else
                        Log.Info($"  [verif] {labels[k]}: OK em ({cx[best]:0.00}, {cy[best]:0.00}) mm (Ø{cd[best]:0.0}).");
                }
            }
            catch (Exception e) { Log.Warn("  [verif] leitura dos cilindros falhou: " + e.GetBaseException().Message); }
        }

        /// <summary>
        /// Acha a face planar de MAIOR Z do corpo (a face de topo, onde vão os furos) e
        /// devolve, por out, o Z-range global do bloco (mm). Usa a leitura de bbox de face
        /// já validada (<see cref="AutoEDM.Selection.FaceGeometry.TryGetRangeMm"/>).
        /// </summary>
        private static dynamic FindTopPlanarFace(dynamic model, out double blockZminMm, out double blockZmaxMm)
        {
            blockZminMm = 0; blockZmaxMm = 0;
            dynamic best = null; double bestZ = double.NegativeInfinity;
            double gmin = double.MaxValue, gmax = double.MinValue;
            try
            {
                dynamic planar = model.Body.Faces[6]; // 6 = igQueryPlane
                int n = 0; try { n = (int)planar.Count; } catch { }
                for (int i = 1; i <= n; i++)
                {
                    object f;
                    try { f = planar.Item(i); } catch { continue; }
                    if (!AutoEDM.Selection.FaceGeometry.TryGetRangeMm(f, out double[] mn, out double[] mx)) continue;
                    if (mn[2] < gmin) gmin = mn[2];
                    if (mx[2] > gmax) gmax = mx[2];
                    if (Math.Abs(mx[2] - mn[2]) > 0.01) continue; // face não-horizontal (lateral): pula
                    if (mx[2] > bestZ) { bestZ = mx[2]; best = (dynamic)f; }
                }
            }
            catch (Exception e) { Log.Warn("FindTopPlanarFace: " + e.GetBaseException().Message); }
            if (gmin <= gmax) { blockZminMm = gmin; blockZmaxMm = gmax; }
            return best;
        }

        /// <summary>
        /// Um furo cego. RE-ADQUIRE o documento FRESCO de <c>app.ActiveDocument</c> e cria
        /// plano/HoleData/perfil próprios — porque o <c>AddSync</c> do furo ANTERIOR desconecta
        /// o proxy da peça (RPC_E_DISCONNECTED). Corta side=1 (–normal, p/ dentro). Loga a
        /// coordenada e o Status. Apaga o esboço. Não lança (furo é secundário ao bloco).
        /// </summary>
        /// <param name="tap">Só para furo ROSCADO: profundidade da rosca, ângulo de ponta de
        /// broca e chanfro de entrada. Nulo = defaults do <see cref="FixationPattern"/>.</param>
        private static object HoleAt(dynamic app, double planeZmm, double diaMm, double depthMm,
            double cxMm, double cyMm, string label, string threadDesc = null, FixationPattern tap = null, FixationPattern dowel = null)
        {
            object hole = null;
            string psName = null;
            int mode = 1;
            dynamic doc = null;
            try
            {
                doc = app.ActiveDocument; // RCW novo — sobrevive à desconexão do furo anterior
                try { mode = (int)doc.ModelingMode; } catch { }

                dynamic plane = doc.RefPlanes.AddParallelByDistance(
                    doc.RefPlanes.Item(1), Units.MmToM(planeZmm), 2, Type.Missing, Type.Missing, Type.Missing);

                object holeData;
                if (threadDesc != null)
                {
                    dynamic hd = NewTappedHoleData(doc, threadDesc, diaMm, tap ?? new FixationPattern());
                    if (hd == null) return null; // sem HoleData de rosca não adianta furar: cai no fallback Ø5
                    holeData = (object)hd;
                }
                else holeData = dowel != null ? DowelHoleData(doc, dowel) : PlainHoleData(doc, diaMm);

                dynamic ps = doc.ProfileSets.Add();
                try { psName = (string)ps.Name; } catch { }
                dynamic prof = ps.Profiles.Add(plane);
                prof.Holes2d.Add(Units.MmToM(cxMm), Units.MmToM(cyMm));
                prof.End(1);

                // Furo roscado usa a variante `…Ex`, cujo último argumento é bPhysicalThread:
                // pedir a hélice NA CRIAÇÃO é o caminho oficial (o `CreatePhysicalThread` depois
                // do furo só remenda). Furo liso segue no Add/AddSync de sempre.
                double depthM = Units.MmToM(depthMm);
                bool tapped = threadDesc != null;
                dynamic holes = doc.Models.Item(1).Holes;
                if (mode == 2)
                    hole = tapped
                        ? (object)holes.AddFiniteEx(prof, 1, depthM, holeData, true)
                        : (object)holes.AddFinite(prof, 1, depthM, holeData);
                else
                {
                    var arr = new SolidEdgePart.Profile[] { (SolidEdgePart.Profile)prof };
                    hole = tapped // side=1 (–normal), 13 = igFinite
                        ? (object)holes.AddSyncEx(1, arr, 1, 13, (object)depthM, holeData, true)
                        : (object)holes.AddSync(1, arr, 1, 13, (object)depthM, holeData);  // se-allow: holes-addsync-stale-doc — doc relido de app.ActiveDocument antes do furo; depois só por app.ActiveDocument
                }

                try { plane.Visible = false; } catch { }
                if (FeatureFailed(hole)) Log.Warn($"  Furo {label} @ ({cxMm:0.0}, {cyMm:0.0}) mm — feature com Status FALHA.");
                else                     Log.Info($"  Furo {label} @ ({cxMm:0.0}, {cyMm:0.0}) mm — ok.");

                // Se o AddSyncEx não cortou a hélice, tenta de novo pela propriedade da feature
                // (é o mesmo pedido por outra porta) e LOGA o código de erro decodificado.
                if (tapped && hole != null && !FeatureFailed(hole) && !PhysicalThreadOn(hole))
                    TryEnablePhysicalThread(hole);
            }
            catch (Exception e) { Log.Warn($"  Furo {label} @ ({cxMm:0.0}, {cyMm:0.0}) mm falhou: {e.GetBaseException().Message}"); }
            finally
            {
                // Só no SÍNCRONO o furo não depende do esboço. No ORDENADO o esboço é do furo: apagá-lo
                // apaga o furo junto (errors.md, cascata do esboço consumido) — fica, escondido pelo recurso.
                // Pelo NOME, no documento relido: o AddSync mata o proxy da peça e dos esboços.
                if ((mode != 2 || hole == null) && psName != null)
                    DeleteSketchesByName(app, new System.Collections.Generic.List<string> { psName }, $"Furo {label}");
            }
            return hole;
        }

        /// <summary>
        /// Furos IGUAIS num grupo, no SÍNCRONO — o que a interface faz com vários furos no mesmo comando
        /// (gravador, 2026-11-09): um recurso por furo em <c>Model.Holes</c>, um ProfileSet de UM perfil
        /// por furo e todos apontando para o MESMO <c>HoleData</c>. Pela API é uma chamada só:
        /// <c>Holes.AddSync(n, Profile[] TIPADO, lado 1, igFinite 13, profundidade, HoleData)</c> — provado
        /// em <c>tools/UndoProbe --furosync sets</c> e conferido no PathFinder pelo Carlos (agrupados,
        /// "Separar" funciona). Só no síncrono; null = quem chama faz um por um.
        /// </summary>
        private static object PinGroup(dynamic app, double planeZmm, FixationPattern fix, double[][] centersMm)
        {
            double diaMm = fix.DowelDiameter, depthMm = fix.DowelDepth;
            dynamic doc = null;
            var sets = new System.Collections.Generic.List<string>();
            object hole = null;
            try
            {
                doc = app.ActiveDocument;                              // fresco: o AddSync anterior mata o proxy
                int mode = 1; try { mode = (int)doc.ModelingMode; } catch { }
                if (mode != 1) return null;                            // agrupado só provado no síncrono

                dynamic plane = doc.RefPlanes.AddParallelByDistance(
                    doc.RefPlanes.Item(1), Units.MmToM(planeZmm), 2, Type.Missing, Type.Missing, Type.Missing);
                object holeData = DowelHoleData(doc, fix);             // UM HoleData para todos = o grupo
                var profs = new SolidEdgePart.Profile[centersMm.Length];
                for (int i = 0; i < centersMm.Length; i++)
                {
                    dynamic ps = doc.ProfileSets.Add();
                    try { sets.Add((string)ps.Name); } catch { }
                    dynamic prof = ps.Profiles.Add(plane);
                    prof.Holes2d.Add(Units.MmToM(centersMm[i][0]), Units.MmToM(centersMm[i][1]));
                    prof.End(1);
                    profs[i] = (SolidEdgePart.Profile)(object)prof;
                }
                hole = (object)doc.Models.Item(1).Holes.AddSync(profs.Length, profs, 1, 13, (object)Units.MmToM(depthMm), holeData);  // se-allow: holes-addsync-stale-doc — doc relido de app.ActiveDocument antes do furo; depois só por app.ActiveDocument
                try { plane.Visible = false; } catch { }
                if (FeatureFailed(hole))
                {
                    Log.Warn($"  Pinos Ø{diaMm:0.#} em grupo: Status FALHA — um por um.");
                    try { ((dynamic)hole).Delete(); } catch { }
                    hole = null;
                }
                else Log.Info($"  Pinos Ø{diaMm:0.#} ×{centersMm.Length} em GRUPO (um HoleData) — ok.");
            }
            catch (Exception e)
            {
                Log.Warn($"  Pinos Ø{diaMm:0.#} em grupo falharam ({e.GetBaseException().Message}) — um por um.");
                hole = null;
            }
            finally { DeleteSketchesByName(app, sets, "Pinos em grupo"); }
            return hole;
        }

        /// <summary>
        /// Apaga os esboços feitos por código PELO NOME, no documento RELIDO. <c>ProfileSets.Add()</c> cria
        /// esboço ORDENADO mesmo em peça síncrona: se ficar, aparece fora de Rascunhos e o usuário não
        /// apaga (Carlos, 2026-11-09). Depois do <c>AddSync</c> o proxy da peça — e com ele os dos
        /// esboços — morre, e o <c>Delete</c> pelo proxy velho não é confiável; pelo nome, num documento
        /// fresco, é (sonda <c>--furosync</c>: 5 → 3, sobram só os 2 que a própria SE cria para os furos).
        /// Confere pela contagem e LOGA o que resistir.
        /// </summary>
        private static void DeleteSketchesByName(dynamic app, System.Collections.Generic.List<string> names, string what)
        {
            if (names == null || names.Count == 0) return;
            dynamic doc = null;
            try { doc = app.ActiveDocument; } catch { }
            if (doc == null) { Log.Warn($"  {what}: documento sumiu — esboço(s) {string.Join(", ", names)} podem ter ficado."); return; }
            foreach (string name in names)
            {
                bool found = false;
                try
                {
                    dynamic sets = doc.ProfileSets;
                    int before = (int)sets.Count;
                    for (int i = before; i >= 1; i--)
                    {
                        dynamic ps = sets.Item(i);
                        string n = null; try { n = (string)ps.Name; } catch { }
                        if (n != name) continue;
                        found = true;
                        ps.Delete();
                        int after = (int)doc.ProfileSets.Count;
                        if (after < before) Log.Info($"  {what}: esboço {name} apagado.");
                        else Log.Warn($"  {what}: esboço {name} NÃO saiu (Delete sem erro, contagem {after}) — fica preso no ordenado.");
                        break;
                    }
                }
                catch (Exception e) { Log.Warn($"  {what}: esboço {name} não apagou — {e.GetBaseException().Message}"); continue; }
                if (!found) Log.Info($"  {what}: esboço {name} já não existe.");
            }
        }

        /// <summary>
        /// Furo liso: <c>HoleDataCollection.Add</c> com os 21 parâmetros e <c>IgnoreSavedDefaultValues = true</c>
        /// (último). O <c>Add(33, Ø)</c> curto deixava a SE misturar os padrões salvos do diálogo de furo do
        /// usuário (rebaixo fantasma, Ø trocado — errors.md, "collection Add succeeds but…"); revisão dos
        /// botões de furação, 2026-11-09.
        /// </summary>
        private static object PlainHoleData(dynamic doc, double diaMm, double bottomAngleDeg = 0)
        {
            object hdc = (object)doc.HoleDataCollection;
            var a = new object[21];
            for (int i = 0; i < a.Length; i++) a[i] = Type.Missing;
            a[0] = 33;                        // igRegularHole
            a[1] = Units.MmToM(diaMm);
            if (bottomAngleDeg > 0)
            {
                a[6] = bottomAngleDeg;        // BottomAngle — ponta de broca, em GRAUS
                a[13] = 145;                  // VBottomDimType = igVBottomDimToFlat: profundidade até o OMBRO
            }
            a[20] = true;                     // IgnoreSavedDefaultValues
            return hdc.GetType().InvokeMember("Add", System.Reflection.BindingFlags.InvokeMethod, null, hdc, a);
        }

        /// <summary>
        /// Furo de pino Ø4 (Carlos, 2026-11-09): 7 mm até o ombro, ponta 118°, chanfro de entrada 0,4 × 45°.
        /// Receita provada em <c>tools/UndoProbe --furosync sets --pino</c>: Add de 21 parâmetros com
        /// BottomAngle (graus) + VBottomDimType 145, e <c>SetStartChamfer(1, recuo m, ângulo graus)</c> no
        /// HoleData antes do AddSync — lidos de volta nos dois furos do grupo.
        /// </summary>
        private static object DowelHoleData(dynamic doc, FixationPattern fix)
        {
            object hd = PlainHoleData(doc, fix.DowelDiameter, fix.DowelBottomAngle);
            if (hd != null && fix.DowelChamferSetback > 0) EnsureStartChamfer(hd, fix.DowelChamferSetback, fix.DowelChamferAngle);
            return hd;
        }

        /// <summary>
        /// HoleData de furo ROSCADO, na receita decodificada de um furo M6 que o Carlos fez À
        /// MÃO no Solid Edge (SPY 2026-09-03, log <c>AutoEDM_20260903_085129</c>).
        ///
        /// A armadilha que fez o M6 sair sem rosca por meses: <b><c>HoleType</c> de um furo
        /// roscado é <c>igRegularHole (33)</c>, NÃO <c>igTappedHole (37)</c></b>. O 37 é um
        /// valor de <c>TreatmentType</c> — é ELE que liga a rosca. Passando 37 como HoleType, o
        /// SE recusa em SILÊNCIO e cai nos DEFAULTS SALVOS do diálogo de furo do usuário: o log
        /// de 2026-09-03 mostra o HoleData voltando <c>HoleType=36</c> (rebaixado),
        /// <c>TreatmentType=44</c> (nenhum) e o furo saindo Ø6,0 com rebaixo Ø6,9 — furo em que
        /// NÃO cabe macho M6. Daí também o <c>IgnoreSavedDefaultValues=true</c>: sem ele o SE
        /// mistura os defaults do diálogo no que a gente pediu.
        ///
        /// A forma do furo (Carlos, 2026-09-03), tudo vindo do <see cref="FixationPattern"/>:
        ///   * fundo com PONTA DE BROCA — <c>BottomAngle</c> (118°, ângulo total) +
        ///     <c>VBottomDimType = igVBottomDimToFlat (145)</c>, ou seja, a profundidade do furo
        ///     é medida até o OMBRO e o cone fica abaixo dela (é como o ferramenteiro mede);
        ///   * ROSCA MAIS CURTA que o furo — <c>ThreadDepthMethod = igFinite (13)</c> +
        ///     <c>ThreadDepth</c> (6 mm) contra 10 mm de furo: o macho não vai até o fundo;
        ///   * CHANFRO de entrada 0,5 × 45° — params StartChamfer do <c>AddEx</c>, conferidos
        ///     depois com <c>GetStartChamfer</c> e refeitos por <c>SetStartChamfer</c> se o SE
        ///     tiver ignorado.
        /// ATENÇÃO às unidades: recuo do chanfro em METROS, mas os ÂNGULOS (BottomAngle,
        /// chanfro, countersink) em GRAUS — só <c>ThreadTaperAngle</c> é radiano no HoleData.
        ///
        /// Caminho 1 = <c>AddEx</c> pela BASE DE FUROS (<c>Preferences\Holes\ISO Metric.xlsx</c>,
        /// aba Threaded): Standard = nome do .xlsx, SubType = "Standard Thread", Size = "M6".
        /// É de lá que vêm passo (1,0) e Ø menor (4,917) — a tabela LEGADA (HOLES.TXT), que o
        /// <c>ThreadDataByDescription</c> usa, não tem passo nenhum.
        /// Caminho 2 (fallback) = <c>Add</c> de 21 params com os mesmos valores na mão, para
        /// instalações cujo standard/base seja outro. Ver [[electrode-anatomy]].
        /// </summary>
        private static dynamic NewTappedHoleData(dynamic doc, string threadDesc, double tapDrillMm, FixationPattern tap)
        {
            double nominalMm = ThreadNominalMm(threadDesc, tapDrillMm);
            object hdc;
            try { hdc = (object)doc.HoleDataCollection; }
            catch (Exception e) { Log.Warn("  Rosca: HoleDataCollection indisponível: " + e.GetBaseException().Message); return null; }

            // (1) pela base de furos — AddEx(37 params; tudo [opt] depois do HoleType).
            // 1 HoleType, 2 Standard, 3 SubType, 4 Size, 5 Fit, 6 HoleDiameter,
            // 7 CounterboreDiameter, 8 CounterboreDepth, 9 CountersinkDiameter,
            // 10 CountersinkAngle, 11 BottomAngle, 12 TreatmentType, 13 TaperMethod, 14 Taper,
            // 15 ThreadMinorDiameter, 16 ThreadDepthMethod, 17 ThreadDepth, 18 VBottomDimType,
            // 19 TaperDimType, 20 CounterboreProfileLocationType, 21 TaperLValue, 22 TaperRValue,
            // 23 ThreadExternalDiameter, 24 ThreadDescription, 25 IgnoreSavedDefaultValues,
            // 26 ThreadDiameterOption, 27 ThreadTapDrillDiameter, 28 HeadClearance,
            // 29 StartChamferOn, 30 StartChamferSetback, 31 StartChamferAngle.
            try
            {
                var args = new object[31];
                for (int i = 0; i < args.Length; i++) args[i] = Type.Missing;
                args[0] = 33;                                   // HoleType = igRegularHole
                args[1] = "ISO Metric";                         // Standard = nome do .xlsx da base
                args[2] = "Standard Thread";                    // SubType (aba Threaded)
                args[3] = threadDesc;                           // Size ("M6")
                args[4] = "Close (H12)";                        // Fit
                args[5] = Units.MmToM(nominalMm);               // HoleDiameter = NOMINAL (fura no Ø da broca)
                args[10] = tap.CenterBottomAngle;               // BottomAngle — ponta de broca, em GRAUS
                args[11] = 37;                                  // TreatmentType = igTappedHole  ← liga a rosca
                args[15] = 13;                                  // ThreadDepthMethod = igFinite
                args[16] = Units.MmToM(tap.CenterThreadDepth);  // ThreadDepth (rosca mais curta que o furo)
                args[17] = 145;                                 // VBottomDimType = igVBottomDimToFlat (cota no ombro)
                args[24] = true;                                // IgnoreSavedDefaultValues
                args[25] = 0;                                   // ThreadDiameterOption = seTapDrillDiameter
                args[26] = Units.MmToM(tapDrillMm);             // ThreadTapDrillDiameter
                args[28] = 1;                                   // StartChamferOn
                args[29] = Units.MmToM(tap.CenterChamferSetback);
                args[30] = tap.CenterChamferAngle;              // em GRAUS
                object hd = hdc.GetType().InvokeMember("AddEx", BindingFlags.InvokeMethod, null, hdc, args);
                if (hd != null && TapConfirmed(hd, threadDesc, "base de furos (AddEx)"))
                {
                    EnsureStartChamfer(hd, tap);
                    return EnableThreadAnnotation(hd);
                }
            }
            catch (Exception e) { Log.Warn("  Rosca: AddEx (base de furos) falhou: " + e.GetBaseException().Message); }

            // (2) fallback — Add(21 params) com os valores na mão. Ø menor interno ISO:
            // D1 = D − 1,0825·P; passo assumido = o grosso da bitola. O Add não tem os params
            // de chanfro, então ele entra depois por SetStartChamfer.
            try
            {
                double pitchMm = CoarsePitchMm(nominalMm);
                var args = new object[21];
                for (int i = 0; i < args.Length; i++) args[i] = Type.Missing;
                args[0] = 33;                                          // HoleType = igRegularHole
                args[1] = Units.MmToM(nominalMm);                      // HoleDiameter
                args[6] = tap.CenterBottomAngle;                       // BottomAngle (GRAUS)
                args[7] = 37;                                          // TreatmentType = igTappedHole
                args[10] = Units.MmToM(nominalMm - 1.0825 * pitchMm);  // ThreadMinorDiameter
                args[11] = 13;                                         // ThreadDepthMethod = igFinite
                args[12] = Units.MmToM(tap.CenterThreadDepth);         // ThreadDepth
                args[13] = 145;                                        // VBottomDimType = igVBottomDimToFlat
                args[19] = threadDesc;                                 // ThreadDescription
                args[20] = true;                                       // IgnoreSavedDefaultValues
                object hd = hdc.GetType().InvokeMember("Add", BindingFlags.InvokeMethod, null, hdc, args);
                if (hd == null) { Log.Warn("  Rosca: Add devolveu null."); return null; }
                dynamic d = hd;
                try { d.ThreadDiameterOption = 0; } catch { }                          // seTapDrillDiameter
                try { d.ThreadTapDrillDiameter = Units.MmToM(tapDrillMm); } catch { }
                TapConfirmed(hd, threadDesc, "valores na mão (Add)");
                EnsureStartChamfer(hd, tap);
                return EnableThreadAnnotation(hd);
            }
            catch (Exception e) { Log.Warn("  Rosca: Add (valores na mão) falhou: " + e.GetBaseException().Message); return null; }
        }

        /// <summary>
        /// Confere o chanfro de entrada com <c>GetStartChamfer([out] on, [out] setback, [out]
        /// angle)</c> — os três são [out], então precisam do <see cref="ParameterModifier"/>
        /// by-ref, mesma armadilha do <c>Face.GetRange</c> — e refaz por
        /// <c>SetStartChamfer(on, setback, angle)</c> se o SE não tiver aplicado (o
        /// <c>Add</c> de 21 params nem tem esses parâmetros). Nunca lança: chanfro é acabamento.
        /// </summary>
        private static void EnsureStartChamfer(object hd, FixationPattern tap) =>
            EnsureStartChamfer(hd, tap.CenterChamferSetback, tap.CenterChamferAngle);

        private static void EnsureStartChamfer(object hd, double setbackMm, double angleDeg)
        {
            int on = 0; double setback = 0, angle = 0;
            try
            {
                object[] args = { 0, 0.0, 0.0 };
                var mod = new ParameterModifier(3);
                mod[0] = true; mod[1] = true; mod[2] = true;
                hd.GetType().InvokeMember("GetStartChamfer", BindingFlags.InvokeMethod, null, hd, args,
                    new[] { mod }, null, null);
                on = Convert.ToInt32(args[0]); setback = Convert.ToDouble(args[1]); angle = Convert.ToDouble(args[2]);
            }
            catch (Exception e) { Log.Warn("  Chanfro: GetStartChamfer falhou: " + e.GetBaseException().Message); }

            bool ok = on != 0 && Math.Abs(Units.MToMm(setback) - setbackMm) < 0.01;
            if (!ok)
            {
                try
                {
                    hd.GetType().InvokeMember("SetStartChamfer", BindingFlags.InvokeMethod, null, hd,
                        new object[] { 1, Units.MmToM(setbackMm), angleDeg });
                    Log.Info($"  Chanfro de entrada aplicado por SetStartChamfer: {setbackMm:0.##} × {angleDeg:0.#}°.");
                    return;
                }
                catch (Exception e) { Log.Warn("  Chanfro: SetStartChamfer falhou: " + e.GetBaseException().Message); return; }
            }
            Log.Info($"  Chanfro de entrada: {Units.MToMm(setback):0.##} × {angle:0.#}° (ligado={on}).");
        }

        /// <summary>
        /// Confere que o HoleData saiu MESMO roscado e loga o que o SE devolveu. O sinal que
        /// importa é <c>TreatmentType == 37</c> (igTappedHole): com 44 (igNone) o furo é liso,
        /// por mais que Standard/SubType/Size estejam preenchidos.
        /// </summary>
        private static bool TapConfirmed(object hd, string threadDesc, string via)
        {
            int holeType = -1, treatment = -1;
            double dia = 0, drill = 0, threadDepth = 0, bottom = 0;
            try { holeType = Convert.ToInt32(((dynamic)hd).HoleType); } catch { }
            try { treatment = Convert.ToInt32(((dynamic)hd).TreatmentType); } catch { }
            try { dia = Convert.ToDouble(((dynamic)hd).HoleDiameter); } catch { }
            try { drill = Convert.ToDouble(((dynamic)hd).ThreadTapDrillDiameter); } catch { }
            try { threadDepth = Convert.ToDouble(((dynamic)hd).ThreadDepth); } catch { }
            try { bottom = Convert.ToDouble(((dynamic)hd).BottomAngle); } catch { }
            bool ok = treatment == 37;
            string msg = $"  Rosca {threadDesc} via {via}: HoleType={holeType} (33=comum), TreatmentType={treatment} " +
                         $"(37=ROSCADO, 44=nenhum), Ø={Units.MToMm(dia):0.###}, broca={Units.MToMm(drill):0.###}, " +
                         $"prof. rosca={Units.MToMm(threadDepth):0.#}, ponta={bottom:0.#}°.";
            if (ok) Log.Info(msg); else Log.Warn(msg + " NÃO ficou roscado.");
            return ok;
        }

        /// <summary>Liga a ANOTAÇÃO de rosca (checkbox "Rosca" do diálogo) — igRegularThread=164.</summary>
        private static dynamic EnableThreadAnnotation(object hd)
        {
            try { ((dynamic)hd).ThreadSetting = 164; }
            catch (Exception e) { Log.Warn("  Rosca: ThreadSetting=igRegularThread falhou: " + e.GetBaseException().Message); }
            return (dynamic)hd;
        }

        /// <summary>Ø nominal (mm) a partir da designação métrica ("M6" -> 6). Cai no Ø da
        /// broca +1 se a designação não for métrica reconhecível.</summary>
        private static double ThreadNominalMm(string desc, double tapDrillMm)
        {
            if (!string.IsNullOrEmpty(desc) && (desc[0] == 'M' || desc[0] == 'm'))
            {
                string digits = desc.Substring(1).Split('x', 'X', ' ')[0].Replace(',', '.');
                double v;
                if (double.TryParse(digits, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0) return v;
            }
            return tapDrillMm + 1.0;
        }

        /// <summary>Passo grosso ISO da bitola (mm) — só para o fallback sem a base de furos.</summary>
        private static double CoarsePitchMm(double nominalMm)
        {
            if (nominalMm <= 3.5) return 0.5;
            if (nominalMm <= 4.5) return 0.7;
            if (nominalMm <= 5.5) return 0.8;
            if (nominalMm <= 7.0) return 1.0;   // M6
            if (nominalMm <= 9.0) return 1.25;  // M8
            if (nominalMm <= 11.0) return 1.5;  // M10
            if (nominalMm <= 13.0) return 1.75; // M12
            return 2.0;
        }

        /// <summary>true se a feature já está com a rosca FÍSICA (hélice) ligada.</summary>
        private static bool PhysicalThreadOn(object hole)
        {
            try { return Convert.ToBoolean(((dynamic)hole).CreatePhysicalThread); }
            catch { return false; }
        }

        /// <summary>
        /// Liga a rosca FÍSICA (corte real da hélice no sólido) — achado 2026-07-17: um furo
        /// roscado gravado pela UI tinha `ThreadSetting=igRegularThread` (liga só a
        /// ANOTAÇÃO/desenho, ver <see cref="NewTappedHoleData"/>) mas `CreatePhysicalThread
        /// = False`, e o Carlos confirmou que esse furo saiu SEM rosca física no sólido — a
        /// causa raiz do M6 "não sai roscado". Usado agora só como REMENDO: o caminho
        /// principal é pedir a hélice na criação, no `bPhysicalThread` do `AddSyncEx`.
        /// (`CreatePhysicalThread` TEM put no dump; este método só vem junto com o código
        /// de erro.) `CreatePhysicalThreadAndReturnStatus(bool, [out]
        /// PhysicalThreadErrorCode*)` — [out] por ParameterModifier, mesmo padrão de
        /// <see cref="AutoEDM.Selection.FaceGeometry"/>. NUNCA lança (rosca física é secundária
        /// ao furo em si).
        /// </summary>
        private static bool TryEnablePhysicalThread(object hole)
        {
            try
            {
                object[] args = { true, 0 };
                var mod = new ParameterModifier(2);
                mod[1] = true; // [out] enumPhysicalThreadErrorCode
                hole.GetType().InvokeMember(
                    "CreatePhysicalThreadAndReturnStatus", BindingFlags.InvokeMethod, null, hole, args,
                    new[] { mod }, null, null);
                int status = 0; try { status = Convert.ToInt32(args[1]); } catch { }
                Log.Info($"  Rosca FÍSICA: CreatePhysicalThreadAndReturnStatus(true) chamado, status={status} (PhysicalThreadErrorCode — confira a rosca cortada na tela).");
                return true;
            }
            catch (Exception e)
            {
                Log.Warn("  Rosca FÍSICA: CreatePhysicalThreadAndReturnStatus falhou: " + e.GetBaseException().Message);
                return false;
            }
        }

        /// <summary>
        /// Diagnóstico: lista os corpos (Models) da peça com nome/tipo/ativo — para entender a
        /// desconexão ao furar (a peça "bloco sobre superfícies" tem a SUPERFÍCIE copiada + o
        /// bloco sólido; furar o corpo errado, ou com o corpo inativo, pode desconectar).
        /// </summary>
        private static void LogBodiesDiag(dynamic partDoc)
        {
            try
            {
                dynamic models = partDoc.Models;
                int n = 0; try { n = (int)models.Count; } catch { }
                Log.Info($"  [corpos] Models.Count = {n}");
                for (int i = 1; i <= n; i++)
                {
                    try
                    {
                        dynamic m = models.Item(i);
                        string bn = "?"; int bt = -1; bool active = false;
                        try { bn = (string)m.BodyName; } catch { }
                        try { bt = (int)m.BodyType; } catch { }
                        try { active = (bool)m.IsBodyActive; } catch { }
                        Log.Info($"  [corpos]   Model[{i}]: Body='{bn}', BodyType={bt}, IsBodyActive={active}");
                    }
                    catch (Exception e) { Log.Info($"  [corpos]   Model[{i}]: {e.GetBaseException().Message}"); }
                }
            }
            catch (Exception e) { Log.Info("  [corpos] indisponível: " + e.GetBaseException().Message); }
        }

        /// <summary>
        /// Uma chamada COM logo após um Feature.Add (AddSync/AddFinite) pode falhar
        /// transitoriamente com 0x80010114 ("O objeto solicitado não existe") enquanto o
        /// modelo ainda está regenerando — visto no Log 50 mesmo com o M6 tendo sido criado
        /// SEM erro (a causa não é exclusiva de furo roscado com E_FAIL, como se pensava
        /// nos Logs 46/47). Uma ÚNICA re-tentativa de 250ms às vezes não bastava (Log de
        /// 2026-07-14: M6 ok e o 1º Ø4 morria); agora tenta VÁRIAS vezes com backoff
        /// crescente (o modelo pode levar >250ms para reconectar o proxy) antes de propagar.
        /// </summary>
        private static readonly int[] StaleBackoffMs = { 200, 400, 800, 1500 };

        private static T RetryStaleCom<T>(Func<T> action, string what)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return action(); }
                catch (Exception ex) when (IsStaleComError(ex) && attempt < StaleBackoffMs.Length)
                {
                    int ms = StaleBackoffMs[attempt];
                    Log.Warn($"  {what}: 0x80010114 (modelo regenerando) — tentativa {attempt + 2}/{StaleBackoffMs.Length + 1} em {ms}ms...");
                    System.Threading.Thread.Sleep(ms);
                }
            }
        }

        private static bool IsStaleComError(Exception ex)
            => ex.GetBaseException() is COMException ce && unchecked((uint)ce.ErrorCode) == 0x80010114u;

        /// <summary>
        /// Liga/desliga <c>Application.DelayCompute</c> — suspende a regeneração do modelo
        /// entre operações (evita o proxy da peça ficar stale/0x80010114 após um Feature.Add).
        /// Ao desligar, chama <c>DoIdle()</c> para forçar a regeneração pendente. Devolve true
        /// se o estado foi aplicado (para o chamador saber se precisa restaurar no finally).
        /// Reusado no Cleanup do preview (deletar features sem regenerar entre elas).
        /// </summary>
        internal static bool SetDelayCompute(dynamic app, bool on)
        {
            if (app == null) return false;
            try
            {
                app.DelayCompute = on;
                if (!on) { try { app.DoIdle(); } catch { } }
                Log.Info(on
                    ? "  DelayCompute=true (suspende regeneração — evita proxy stale entre operações)."
                    : "  DelayCompute=false (regeneração retomada + DoIdle).");
                return true;
            }
            catch (Exception e)
            {
                Log.Warn($"  DelayCompute({on}) indisponível: {e.GetBaseException().Message}");
                return false;
            }
        }

        /// <summary>true se a feature reporta igFeatureFailed (1216476311). SE não lança em
        /// feature que falha — só marca .Status; sem Status legível assume ok.</summary>
        private static bool FeatureFailed(dynamic feature)
        {
            try
            {
                object s = feature.Status;
                if (s == null) return false;
                return Convert.ToInt64(s) == 1216476311L; // igFeatureFailed (igFeatureOK = 1216476310)
            }
            catch { return false; }
        }
    }
}
