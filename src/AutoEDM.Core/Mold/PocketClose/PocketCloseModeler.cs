using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using AutoEDM.Com;
using AutoEDM.Diagnostics;
using AutoEDM.Drawing;
using AutoEDM.Model;
using AutoEDM.Sealing;
using AutoEDM.Selection;

namespace AutoEDM.Mold.PocketClose
{
    /// <summary>Resultado do "Fechar alojamento".</summary>
    public sealed class PocketCloseResult
    {
        public readonly List<PocketPlan> Plans = new List<PocketPlan>();
        public readonly List<string> Done = new List<string>();
        public readonly List<string> Failed = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public int Closed => Done.Count;

        public string Summary()
        {
            var sb = new System.Text.StringBuilder();
            if (Done.Count > 0) sb.AppendLine($"{Done.Count} alojamento(s) fechado(s):").AppendLine("  " + string.Join(Environment.NewLine + "  ", Done));
            if (Failed.Count > 0) sb.AppendLine($"{Failed.Count} não fechado(s):").AppendLine("  " + string.Join(Environment.NewLine + "  ", Failed));
            if (Warnings.Count > 0) sb.AppendLine("Avisos:").AppendLine("  " + string.Join(Environment.NewLine + "  ", Warnings));
            if (sb.Length == 0) sb.Append("Nada a fazer.");
            return sb.ToString().TrimEnd();
        }
    }

    /// <summary>
    /// Fecha alojamentos passantes na PEÇA ORDENADA mantendo o chanfro, e fura a passagem do fio (WEDM) no meio —
    /// o processo manual do processista (15428.200_CDU, lido em 2026-12-09), provado peça por peça num rascunho:
    /// <list type="number">
    /// <item><c>Model.Thickens.Add(lado, 1 mm, n, Face[] tipado)</c> nas paredes: a faixa cresce para DENTRO do vão
    ///   (lado 2 no rascunho; conferido pela medida, lado errado apaga e tenta o outro). Furo redondo de boca reta em
    ///   que a SE recusa a espessura (guia de extrator da 15335.203): tampão extrudado no lugar de (1) e (2).</item>
    /// <item><c>Body.CreateCollection(1 = seFaceCollection)</c> + <c>Faces.Add</c> das faces internas da faixa →
    ///   <c>Model.DeleteFaces.Add(coleção)</c>: a SE cura (Heal) e o vão fecha; o chanfro, que fica fora da faixa,
    ///   continua. (No síncrono o DeleteFaces deu E_FAIL — skill solid-edge-com; no ordenado, OK.)</item>
    /// <item>Furo liso Ø digitado no centro do vão, da tampa de cima da faixa até a de baixo (altura das paredes),
    ///   pela receita do Alívio de extratores: plano paralelo à face a 0 mm + <c>Holes.AddFinite</c>.</item>
    /// </list>
    /// </summary>
    public static class PocketCloseModeler
    {
        private const int igLeft = 1, igRight = 2;
        private const int igQueryAll = 1;
        private const int igRegularHole = 33;
        private const int seFaceCollection = 1;
        private const long igFeatureOK = 1216476310L, igFeatureFailed = 1216476311L;
        private const long igCylinderGeom = -114972029L, igConeGeom = -114972031L, igCircleGeom = 167551105L;
        private const long igPlaneGeom = -1909484335L;   // Geometry.Type de face plana (medido nas faces da Peça1, 2026-12-10)

        /// <summary>Só lê e planeja: um plano por alojamento (faces clicadas do mesmo alojamento contam uma vez).</summary>
        public static List<PocketPlan> PlanSelected(dynamic doc, IList<object> seedFaces, out List<string> problems)
        {
            problems = new List<string>();
            var plans = new List<PocketPlan>();
            object body = BodyOf(doc, seedFaces.FirstOrDefault());
            List<PocketFace> faces = ReadFaces(body, seedFaces.FirstOrDefault(), out string why);
            if (faces == null) { problems.Add("faces da peça ilegíveis — " + why); return plans; }
            FaceGeometry.TryGetExactRangeMm((object)body, out double[] bmin, out double[] bmax);   // exata: a GetRange é folgada (placa de 0 a 20 lida de -4,8 a 24,8)

            for (int i = 0; i < seedFaces.Count; i++)
            {
                string label = $"face {i + 1}";
                int id = IdOf(seedFaces[i]);
                if (id >= 0) id = SameFaceInBody(faces, seedFaces[i], id, label);
                PocketPlan p = id < 0 ? new PocketPlan { Error = "a face clicada não é do corpo da peça (superfície de construção?) e nenhuma face do corpo coincide com ela" }
                                      : PocketClosePlanner.Plan(faces, id, bmin, bmax);
                if (!p.Ok) { problems.Add($"{label}: {p.Error}"); Log.Info($"Fechar alojamento: {label} recusada — {p.Error}"); continue; }
                if (plans.Any(q => PocketClosePlanner.SamePocket(q, p))) { Log.Info($"Fechar alojamento: {label} é do mesmo alojamento de outra face — conta uma vez."); continue; }
                Log.Info($"Fechar alojamento: {label} → {p.Describe()}.");
                plans.Add(p);
            }
            return plans;
        }

        /// <summary>
        /// A face clicada não é do corpo: o clique pegou uma superfície de construção que coincide com ele (14862.100,
        /// 2026-12-09: o cone do furo da bucha veio de um ConstructionModel, ID 330; o do corpo é 68874). Vale a face do
        /// corpo com a mesma caixa e a mesma forma (redonda ou não). O ID sozinho não basta: o de uma superfície de
        /// construção pode coincidir com o de outra face do corpo. -1 = nenhuma.
        /// </summary>
        private static int SameFaceInBody(List<PocketFace> faces, object clicked, int clickedId, string label)
        {
            PocketFace c = ReadFace(clicked, readEdges: false);
            PocketFace byId = faces.FirstOrDefault(f => f.Id == clickedId);
            if (c?.MinMm == null) return byId != null ? clickedId : -1;   // ilegível: confia no ID
            if (byId != null && SameBox(byId.MinMm, c.MinMm) && SameBox(byId.MaxMm, c.MaxMm)) return clickedId;
            PocketFace twin = faces.FirstOrDefault(f => SameBox(f.MinMm, c.MinMm) && SameBox(f.MaxMm, c.MaxMm) && (f.AxisDir != null) == (c.AxisDir != null));
            if (twin == null) return -1;
            Log.Info($"Fechar alojamento: {label} é de uma superfície de construção (ID {c.Id}); vale a face do corpo no mesmo lugar (ID {twin.Id}).");
            return twin.Id;
        }

        /// <summary>Fecha os alojamentos das faces clicadas e fura a passagem do fio Ø <paramref name="holeDiameterMm"/>;
        /// 0 = só fecha, sem furo (Carlos, 2026-12-14: "nesse caso só fechamos o alojamento").</summary>
        public static PocketCloseResult Close(dynamic app, IList<object> seedFaces, double holeDiameterMm)
        {
            var res = new PocketCloseResult();
            dynamic doc = null;
            try { doc = app.ActiveDocument; } catch { }
            if (doc == null) { res.Failed.Add("documento ativo sumiu."); return res; }

            List<PocketPlan> plans = PlanSelected(doc, seedFaces, out List<string> problems);
            res.Failed.AddRange(problems);
            foreach (PocketPlan p in plans)
            {
                if (holeDiameterMm <= 0) { res.Plans.Add(p); continue; }
                if (PocketClosePlanner.FitWire(p, holeDiameterMm)) Log.Info($"{Label(p)}: o Ø{holeDiameterMm:0.##} não passa pela sobreposição das bocas — fio entre as bocas.");
                string bad = PocketClosePlanner.CheckHole(p, holeDiameterMm);
                if (bad != null) { res.Failed.Add($"{Label(p)}: {bad}"); continue; }
                res.Plans.Add(p);
            }

            int n = LastNumber(doc);
            using (var scope = new SketchScope(doc, "Fechar alojamento"))
            {
                foreach (PocketPlan p in res.Plans)
                {
                    n++;
                    try
                    {
                        if (CloseOne(app, scope, p, n, holeDiameterMm, res, out string done)) res.Done.Add(done);
                    }
                    catch (Exception e)
                    {
                        Log.Error($"Fechar alojamento {n}: falhou.", e);
                        res.Failed.Add($"{Label(p)}: {e.GetBaseException().Message}");
                    }
                }
            }
            Log.Info($"Fechar alojamento: {res.Done.Count} fechado(s), {res.Failed.Count} falha(s).");
            return res;
        }

        /// <summary>
        /// Maior N de "Fechar alojamento N" / "Passagem do fio N" já na árvore. A numeração recomeçava em 1 a cada clique e
        /// o 2º clique repetia o nome: a SE recusa nome repetido (0x807B003F, Peça1 do Carlos, 2026-12-10).
        /// </summary>
        private static int LastNumber(dynamic doc)
        {
            int last = 0;
            var rx = new System.Text.RegularExpressions.Regex(@"^(?:Fechar alojamento|Passagem do fio) (\d+)");
            try
            {
                dynamic feats = doc.Models.Item(1).Features;
                int count = (int)feats.Count;
                for (int i = 1; i <= count; i++)
                {
                    string name = null;
                    try { name = (string)feats.Item(i).Name; } catch { }
                    var m = name == null ? null : rx.Match(name);
                    if (m != null && m.Success && int.TryParse(m.Groups[1].Value, out int k) && k > last) last = k;
                }
            }
            catch (Exception e) { Log.Warn("Fechar alojamento: nomes da árvore ilegíveis — " + e.GetBaseException().Message); }
            return last;
        }

        private static string Label(PocketPlan p)
        {
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            if (p.Inclined) return string.Format(pt, "furo inclinado Ø{0:0.##}", p.MinSpanMm);
            return string.Format(pt, "alojamento {0:0.##} × {1:0.##} mm", p.SpanAMm, p.SpanBMm);
        }

        // ------------------------------------------------------------------ um alojamento

        private static bool CloseOne(dynamic app, SketchScope scope, PocketPlan planned, int n, double diaMm, PocketCloseResult res, out string done)
        {
            done = null;
            if (planned.Inclined) return CloseInclined(app, scope, planned, n, diaMm, res, out done);
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            dynamic doc = app.ActiveDocument;

            // As faces lidas no planejamento morrem a cada recurso: replaneja pela parede clicada, reachada pela caixa.
            PocketPlan p = Replan(doc, planned, out List<object> walls, out List<PocketFace> wallFaces, out string why);
            if (p == null) { res.Failed.Add($"{Label(planned)}: {why}"); return false; }
            Log.Info($"Fechar alojamento {n}: {p.Describe()}.");

            // (1) Adicionar espessura nas paredes, para dentro do vão; (2) excluir as faces internas da faixa: a SE cura e o
            // vão fecha. Faixa de 1 mm; se não fechar, de novo com 0,1 mm (contorno recortado: as faixas de 1 mm de paredes
            // vizinhas se encontram — 14862.201, que o Carlos fechou à mão com 0,1 mm em 2026-12-14).
            object thicken = null, deleteFace = null;
            bool thickenEver = false, closed = false;
            double band = PocketClosePlanner.BandMm;
            foreach (double tryBand in new[] { PocketClosePlanner.BandMm, PocketClosePlanner.ThinBandMm })
            {
                band = tryBand;
                if (p.MinSpanMm <= 2 * band + 0.5) continue;
                List<object> inner = null;
                thicken = null;
                foreach (int side in new[] { igRight, igLeft })
                {
                    var typed = walls.Select(w => (SolidEdgeGeometry.Face)w).ToArray();
                    try { thicken = Invoke((object)app.ActiveDocument.Models.Item(1).Thickens, "Add", side, Units.MmToM(band), typed.Length, typed); }
                    catch (Exception e) { Log.Warn($"  Thickens.Add {band:0.##} mm lado {side}: " + e.GetBaseException().Message); thicken = null; continue; }
                    string st = StatusOf(thicken);
                    inner = InnerFaces(thicken, p, wallFaces, band, out string measure);
                    Log.Info($"  adicionar espessura {band:0.##} mm lado {side}: {st}; {measure}.");
                    if (st != "igFeatureFailed" && inner != null && inner.Count > 0) break;
                    if (!TryDelete(thicken, "espessura do lado errado"))
                    {
                        // Feature falhada não sai sozinha: modelar mais por cima dela só esconde o problema.
                        res.Failed.Add($"{Label(planned)}: a espessura do lado {side} não serviu e a SE não deixou apagá-la — apague-a à mão na árvore e clique de novo.");
                        return false;
                    }
                    thicken = null;
                    inner = null;
                    // as paredes morreram com o recurso: relê
                    p = Replan(app.ActiveDocument, planned, out walls, out wallFaces, out why);
                    if (p == null) { res.Failed.Add($"{Label(planned)}: {why}"); return false; }
                }
                if (thicken == null) continue;
                thickenEver = true;

                deleteFace = null;
                try
                {
                    dynamic body = app.ActiveDocument.Models.Item(1).Body;
                    object coll = (object)body.CreateCollection(seFaceCollection, Type.Missing, Type.Missing);
                    foreach (object f in inner) ((dynamic)coll).Add(f);
                    deleteFace = (object)app.ActiveDocument.Models.Item(1).DeleteFaces.Add(coll);
                }
                catch (Exception e) { Log.Warn("  DeleteFaces.Add: " + e.GetBaseException().Message); }
                string dst = StatusOf(deleteFace);
                string notClosed = "";
                closed = deleteFace != null && dst != "igFeatureFailed" && IsClosed(app.ActiveDocument, p, band, out notClosed);
                Log.Info($"  excluir face ({inner.Count} face(s)): {dst}" + (deleteFace == null ? "" : closed ? "; vão fechado" : "; vão NÃO fechou — " + notClosed));
                if (closed) break;
                bool gone = TryDelete(deleteFace, "exclusão de faces que não fechou");
                gone &= TryDelete(thicken, "espessura do alojamento que não fechou");
                thicken = deleteFace = null;
                if (!gone)
                {
                    res.Failed.Add($"{Label(p)}: a exclusão das faces internas não fechou o vão e a SE não deixou apagar o que foi criado — apague à mão as features novas na árvore.");
                    return false;
                }
                p = Replan(app.ActiveDocument, planned, out walls, out wallFaces, out why);
                if (p == null) { res.Failed.Add($"{Label(planned)}: {why}"); return false; }
            }
            if (!thickenEver)
            {
                // 15335.203 (2026-12-09): a SE recusou a espessura na guia Ø4,05 do extrator nos dois lados, também com a
                // peça aberta sozinha e numa cópia (0,5 mm idem); o alívio Ø4,5 logo abaixo aceitou. Na cópia, um tampão
                // extrudado (círculo Ø4,05 da ponta de baixo à de cima) fechou a guia e deixou o raio da boca.
                if (!PlugFits(walls, p, out string notRound))
                {
                    res.Failed.Add($"{Label(p)}: a SE recusou o \"Adicionar espessura\" nos dois lados, e o tampão não serve ({notRound}) — veja o log.");
                    return false;
                }
                object plug = Plug(app.ActiveDocument, scope, p, out string plugWhy);
                if (plug == null)
                {
                    res.Failed.Add($"{Label(p)}: a SE recusou o \"Adicionar espessura\" nos dois lados e o tampão — {plugWhy}.");
                    return false;
                }
                Rename(plug, string.Format(pt, "Fechar alojamento {0} (tampão)", n));
                return DrillWire(app, scope, TopCap(plug, p), p, n, diaMm, res, out done);
            }
            if (!closed)
            {
                res.Failed.Add($"{Label(p)}: a exclusão das faces internas não fechou o vão, nem com a faixa de 1 mm nem com a de 0,1 mm (veja o log).");
                return false;
            }
            Rename(thicken, string.Format(pt, "Fechar alojamento {0} (faixa {1:0.##} mm)", n, band));
            Rename(deleteFace, string.Format(pt, "Fechar alojamento {0}", n));

            // (2b) Parede cônica: as tampas da faixa saem normais à parede (cônicas rasas). Excluí-las estendia o escareado
            // até o furo do fio (botão do Carlos, 2026-12-10); o certo é o que ele fez à mão: substituir cada uma por um
            // plano perpendicular ao eixo na boca (Substituir face), e o escareado acaba num fundo plano.
            int caps = FlattenCaps(app.ActiveDocument, scope, thicken, p, n, out int left);
            if (left > 0)
                res.Warnings.Add($"{Label(p)}: fechado, mas {left} de {caps + left} tampa(s) cônica(s) da faixa não virou plano — substitua à mão por um plano na boca.");
            return DrillWire(app, scope, TopCap(thicken, p), p, n, diaMm, res, out done);
        }

        /// <summary>
        /// Troca as tampas inclinadas da faixa por planos perpendiculares ao eixo na cota da boca (de cima ou de baixo):
        /// <c>Model.ReplaceFaces.Add(face, plano)</c>. Uma por vez, relendo: cada recurso recria o corpo. Devolve quantas
        /// viraram plano; <paramref name="left"/> = quantas ficaram.
        /// </summary>
        private static int FlattenCaps(dynamic doc, SketchScope scope, object thicken, PocketPlan p, int n, out int left)
        {
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            int ax = p.Axis, done = 0;
            double[] axisVec = ProfilePlaneFrame.AxisVector(ax);
            List<object> caps = TiltedCaps(thicken, p);
            left = caps.Count;
            for (int k = 0; k < 2 && caps.Count > 0; k++)
            {
                PocketFace cap = ReadFace(caps[0], readEdges: false);
                if (cap?.MinMm == null) break;
                bool top = (cap.MinMm[ax] + cap.MaxMm[ax]) / 2 > (p.AxisMinMm + p.AxisMaxMm) / 2;
                double[] at = (double[])p.CenterMm.Clone();
                at[ax] = top ? p.AxisMaxMm : p.AxisMinMm;
                object plane = FacePlane(doc, scope, null, at, axisVec, out bool isBase);
                if (plane == null) { Log.Warn("  tampa cônica: o plano na boca não saiu."); break; }

                object rf = null;
                try { rf = Invoke((object)doc.Models.Item(1).ReplaceFaces, "Add", caps[0], plane); }
                catch (Exception e) { Log.Warn("  ReplaceFaces.Add: " + e.GetBaseException().Message); }
                string st = StatusOf(rf);
                List<object> after = rf == null || st == "igFeatureFailed" ? caps : TiltedCaps(thicken, p);
                bool ok = after.Count < caps.Count;
                Log.Info($"  tampa cônica {(top ? "de cima" : "de baixo")} → plano em {at[ax]:0.###} mm: {st}" + (ok ? "" : "; a tampa continua"));
                if (!ok)
                {
                    TryDelete(rf, "substituição da tampa que não serviu");
                    break;
                }
                if (!isBase) scope.HideTempPlane(plane);
                Rename(rf, string.Format(pt, "Fechar alojamento {0} (fundo plano {1})", n, top ? "de cima" : "de baixo"));
                done++;
                caps = after;
            }
            left = caps.Count;
            return done;
        }

        /// <summary>Para onde o furo do fio entra no material: do alto do eixo para baixo; no inclinado, da boca de baixo para cima.</summary>
        private static double[] WireDir(PocketPlan p)
        {
            if (p.Inclined) return ProfilePlaneFrame.AxisVector(p.WireAxis);   // vertical, de baixo para cima
            var into = new double[3];
            into[p.Axis] = -1;
            return into;
        }

        /// <summary>
        /// (3) Furo do fio a partir de <see cref="PocketPlan.CenterMm"/> na direção <see cref="WireDir"/>, num plano paralelo
        /// a <paramref name="capFace"/> (a tampa de cima da faixa ou do tampão; no inclinado, a boca de baixo já fechada).
        /// </summary>
        private static bool DrillWire(dynamic app, SketchScope scope, object capFace, PocketPlan p, int n, double diaMm, PocketCloseResult res, out string done)
        {
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            if (diaMm <= 0) { done = Label(p) + ": fechado, sem furo do fio (como pedido)"; return true; }
            object hole = WireHole(app.ActiveDocument, scope, capFace, p, diaMm, out string holeWhy);
            if (hole == null)
            {
                res.Warnings.Add(string.Format(pt, "{0}: fechado, mas o furo do fio não saiu — {1}. Faça o furo Ø{2:0.##} à mão no centro ({3:0.###}; {4:0.###}; {5:0.###}).",
                    Label(p), holeWhy, diaMm, p.CenterMm[0], p.CenterMm[1], p.CenterMm[2]));
                done = Label(p) + ": fechado, SEM furo";
                return true;
            }
            Rename(hole, string.Format(pt, "Passagem do fio {0} Ø{1:0.##}", n, diaMm));
            bool bottom = HasBottom(hole, WireDir(p));
            if (bottom)
                res.Warnings.Add(string.Format(pt, "{0}: o furo do fio Ø{1:0.##} saiu com fundo — não atravessou a peça. Confira e aprofunde à mão.", Label(p), diaMm));
            done = string.Format(pt, "{0}: fechado, furo Ø{1:0.##} {2} ({3:0.##} mm) em ({4:0.###}; {5:0.###}; {6:0.###})",
                Label(p), diaMm, bottom ? "COM FUNDO" : "passante", p.WireDepthMm, p.CenterMm[0], p.CenterMm[1], p.CenterMm[2]);
            return true;
        }

        /// <summary>Replaneja pela parede clicada (reachada pela caixa): as faces vivas e o plano atualizado.</summary>
        private static PocketPlan Replan(dynamic doc, PocketPlan planned, out List<object> walls, out List<PocketFace> wallFaces, out string why)
        {
            walls = null;
            wallFaces = null;
            why = null;
            object body = BodyOf(doc, null);
            var comById = new Dictionary<int, object>();
            List<PocketFace> faces = ReadFaces(body, null, out why, comById);
            if (faces == null) { why = "faces da peça ilegíveis — " + why; return null; }
            PocketFace seed = faces.Where(f => PocketClosePlanner.IsWall(f, planned.Axis))
                                   .FirstOrDefault(f => SameBox(f.MinMm, planned.SeedMinMm) && SameBox(f.MaxMm, planned.SeedMaxMm));
            if (seed == null) { why = "a parede clicada não foi reachada no corpo depois do recurso anterior"; return null; }
            FaceGeometry.TryGetExactRangeMm((object)body, out double[] bmin, out double[] bmax);   // exata: a GetRange é folgada (placa de 0 a 20 lida de -4,8 a 24,8)
            PocketPlan p = PocketClosePlanner.Plan(faces, seed.Id, bmin, bmax);
            if (!p.Ok) { why = p.Error; return null; }
            walls = p.WallIds.Select(id => comById[id]).ToList();
            var ids = new HashSet<int>(p.WallIds);
            wallFaces = faces.Where(f => ids.Contains(f.Id)).ToList();
            return p;
        }

        /// <summary>
        /// As faces internas da faixa (lado do vão); null = lado errado ou ilegível. Face plana: pelo deslocamento da parede
        /// de origem (<see cref="PocketClosePlanner.ClassifyBandFace"/>); face curva: pela caixa do vão encolhida.
        /// </summary>
        private static List<object> InnerFaces(object thicken, PocketPlan p, List<PocketFace> wallFaces, double band, out string measure)
        {
            measure = "faces ilegíveis";
            if (thicken == null) return null;
            int ax = p.Axis, a = (ax + 1) % 3, b = (ax + 2) % 3;
            var inner = new List<object>();
            int outside = 0, caps = 0;
            try
            {
                dynamic faces = ((dynamic)thicken).Faces[igQueryAll];
                int n = (int)faces.Count;
                for (int i = 1; i <= n; i++)
                {
                    object f = (object)faces.Item(i);
                    PocketFace pf = ReadFace(f, readEdges: false);
                    if (pf == null || !PocketClosePlanner.IsWall(pf, ax)) continue;
                    int kind = PocketClosePlanner.ClassifyBandFace(pf, wallFaces ?? new List<PocketFace>(), band);
                    if (kind == 0 && PocketClosePlanner.IsBandCap(pf, ax, band)) { caps++; continue; }
                    bool inside;
                    if (kind != 0) inside = kind > 0;
                    else
                    {
                        // face curva: a caixa da face cabe no vão encolhido da faixa (com folga de até 0,1 mm)
                        double slack = Math.Min(0.1, band / 2);
                        double halfA = p.SpanAMm / 2 - band + slack, halfB = p.SpanBMm / 2 - band + slack;
                        inside = pf.MinMm[a] >= p.CenterMm[a] - halfA && pf.MaxMm[a] <= p.CenterMm[a] + halfA &&
                                 pf.MinMm[b] >= p.CenterMm[b] - halfB && pf.MaxMm[b] <= p.CenterMm[b] + halfB;
                    }
                    if (inside) inner.Add(f);
                    else
                    {
                        outside++;
                        Log.Info(string.Format(CultureInfo.InvariantCulture, "    faixa fora (ID {0}, {1}): ({2:0.###}; {3:0.###}; {4:0.###}) a ({5:0.###}; {6:0.###}; {7:0.###})",
                            pf.Id, kind < 0 ? "lado errado" : "pela caixa", pf.MinMm[0], pf.MinMm[1], pf.MinMm[2], pf.MaxMm[0], pf.MaxMm[1], pf.MaxMm[2]));
                    }
                }
                measure = $"{n} face(s), {inner.Count} parede(s) da faixa dentro do vão, {outside} fora" + (caps > 0 ? $", {caps} tampa(s) da ponta" : "");
            }
            catch (Exception e) { measure = "faces da espessura ilegíveis (" + e.GetBaseException().Message + ")"; return null; }
            return outside == 0 && inner.Count > 0 ? inner : null;
        }

        /// <summary>
        /// Tampas da faixa que NÃO são perpendiculares ao eixo. A espessura cria as tampas normais à parede: numa parede
        /// reta elas ficam no plano da boca e somem; numa parede cônica (furo da bucha da 14862.100, 1,25°) viram duas faces
        /// cônicas rasas que sobravam depois de fechar (Carlos, 2026-12-09). Entram na mesma exclusão de faces, e a SE
        /// estende as faces vizinhas da placa por cima.
        /// </summary>
        private static List<object> TiltedCaps(object thicken, PocketPlan p)
        {
            var caps = new List<object>();
            try
            {
                dynamic faces = ((dynamic)thicken).Faces[igQueryAll];
                int n = (int)faces.Count;
                for (int i = 1; i <= n; i++)
                {
                    object f = (object)faces.Item(i);
                    PocketFace pf = ReadFace(f, readEdges: false);
                    if (pf?.Normal == null || PocketClosePlanner.IsWall(pf, p.Axis)) continue;
                    double na = Math.Abs(pf.Normal[p.Axis]);
                    if (na > 0.9 && (pf.AxisDir != null || na < 0.99999)) caps.Add(f);
                }
            }
            catch (Exception e) { Log.Warn("  tampas da faixa ilegíveis: " + e.GetBaseException().Message); }
            return caps;
        }

        /// <summary>Fechou = nenhuma parede (face paralela ao eixo) do corpo dentro do vão encolhido da faixa.</summary>
        private static bool IsClosed(dynamic doc, PocketPlan p, double band, out string measure)
        {
            measure = "";
            int ax = p.Axis, a = (ax + 1) % 3, b = (ax + 2) % 3;
            List<PocketFace> faces = ReadFaces(BodyOf(doc, null), null, out string why);
            if (faces == null) { measure = why; return true; }   // ilegível: confia no Status
            double halfA = p.SpanAMm / 2 - band / 2, halfB = p.SpanBMm / 2 - band / 2;
            int left = faces.Count(f => PocketClosePlanner.IsWall(f, ax) &&
                f.MaxMm[ax] > p.CheckMinMm + 0.01 && f.MinMm[ax] < p.CheckMaxMm - 0.01 &&   // com degrau: só o que atravessa
                f.MinMm[a] > p.CenterMm[a] - halfA && f.MaxMm[a] < p.CenterMm[a] + halfA &&
                f.MinMm[b] > p.CenterMm[b] - halfB && f.MaxMm[b] < p.CenterMm[b] + halfB);
            measure = $"{left} parede(s) dentro do vão";
            return left == 0;
        }

        // ------------------------------------------------------------------ furo inclinado (tampão de superfícies)

        /// <summary>
        /// Furo redondo inclinado, o jeito do Carlos (2026-12-10), provado na cópia da 15428.102: a espessura não serve (a
        /// SE não exclui as faces de uma faixa inclinada), então o furo vira um sólido de superfícies e é unido ao corpo.
        /// <list type="number">
        /// <item><c>Constructions.SurfaceByBoundaries.Add(1, Edge[] {boca})</c> em cada boca;</item>
        /// <item><c>Constructions.CopySurfaces.Add(1, Face[] {parede})</c>;</item>
        /// <item><c>Constructions.StitchSurfaces.Add(3, Body[] {cópia, boca 1, boca 2}, true)</c> → corpo sólido;</item>
        /// <item><c>Model.Unions.Add(1, Body[] {corpo}, 1, Body[] {costura}, 0, 0)</c>: a parede do furo some;</item>
        /// <item>furo do fio VERTICAL (espessura da placa) no meio da sobreposição das bocas, de logo abaixo da de baixo até
        ///   passar a de cima — o Carlos, à mão na Peça1: o fio da WEDM não segue o eixo do furo.</item>
        /// </list>
        /// Unir direto as duas superfícies de limite (sem a cópia da parede) falhou; costurar só cópia sem bocas não fecha.
        /// </summary>
        private static bool CloseInclined(dynamic app, SketchScope scope, PocketPlan planned, int n, double diaMm, PocketCloseResult res, out string done)
        {
            done = null;
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            dynamic doc = app.ActiveDocument;
            Log.Info($"Fechar alojamento {n}: {planned.Describe()}.");

            object wall = LiveInclinedWall(doc, planned, out List<object> mouths, out string why);
            if (wall == null) { res.Failed.Add($"{Label(planned)}: {why}"); return false; }

            var made = new List<object>();   // apagados do último ao primeiro se der errado
            Func<string, bool> fail = msg =>
            {
                bool cleaned = true;
                for (int i = made.Count - 1; i >= 0; i--) cleaned &= TryDelete(made[i], "tampão inclinado que não fechou");
                res.Failed.Add($"{Label(planned)}: {msg}" + (cleaned ? "." :" — e a SE não deixou apagar o que foi criado: apague à mão as features novas na árvore."));
                return false;
            };

            // (1) superfície de limite em cada boca
            var patches = new List<object>();
            foreach (object edge in mouths)
            {
                object sb = null;
                try { sb = Invoke((object)doc.Constructions.SurfaceByBoundaries, "Add", 1, new[] { (SolidEdgeGeometry.Edge)edge }, Type.Missing, Type.Missing, Type.Missing); }
                catch (Exception e) { Log.Warn("  SurfaceByBoundaries.Add: " + e.GetBaseException().Message); }
                if (sb != null) made.Add(sb);
                string st = StatusOf(sb);
                Log.Info($"  superfície de limite na boca {patches.Count + 1}: {st}");
                if (sb == null || st == "igFeatureFailed") return fail("a SE recusou a superfície de limite numa boca do furo (veja o log)");
                patches.Add(sb);
            }

            // (2) cópia da parede do furo
            object copy = null;
            try { copy = Invoke((object)doc.Constructions.CopySurfaces, "Add", 1, new[] { (SolidEdgeGeometry.Face)wall }, Type.Missing, Type.Missing); }
            catch (Exception e) { Log.Warn("  CopySurfaces.Add: " + e.GetBaseException().Message); }
            if (copy != null) made.Add(copy);
            Log.Info($"  cópia da parede do furo: {StatusOf(copy)}");
            if (copy == null || StatusOf(copy) == "igFeatureFailed") return fail("a SE recusou copiar a parede do furo (veja o log)");

            // (3) costura das três num sólido
            var pieces = new List<object> { copy };
            pieces.AddRange(patches);
            var bodies = new List<SolidEdgeGeometry.Body>();
            foreach (object piece in pieces)
            {
                try { bodies.Add((SolidEdgeGeometry.Body)((dynamic)piece).Faces[igQueryAll].Item(1).Body); }
                catch (Exception e) { Log.Warn("  corpo da superfície: " + e.GetBaseException().Message); return fail("uma das superfícies do tampão não deu o corpo"); }
            }
            object stitch = null;
            try { stitch = Invoke((object)doc.Constructions.StitchSurfaces, "Add", bodies.Count, bodies.ToArray(), true, Type.Missing); }
            catch (Exception e) { Log.Warn("  StitchSurfaces.Add: " + e.GetBaseException().Message); }
            if (stitch != null) made.Add(stitch);
            object plugBody = null;
            bool solid = false;
            try { plugBody = (object)((dynamic)stitch).Faces[igQueryAll].Item(1).Body; solid = (bool)((dynamic)plugBody).IsSolid; } catch { }
            Log.Info($"  costura (parede + 2 bocas): {StatusOf(stitch)}" + (solid ? "; sólido" : "; NÃO é sólido"));
            if (stitch == null || !solid) return fail("a costura da parede com as bocas não deu um sólido");

            // (4) união ao corpo
            object union = null;
            try
            {
                var target = new[] { (SolidEdgeGeometry.Body)doc.Models.Item(1).Body };
                var tool = new[] { (SolidEdgeGeometry.Body)plugBody };
                union = Invoke((object)doc.Models.Item(1).Unions, "Add", 1, target, 1, tool, 0, 0);
            }
            catch (Exception e) { Log.Warn("  Unions.Add: " + e.GetBaseException().Message); }
            if (union != null) made.Add(union);
            bool gone = union != null && StatusOf(union) != "igFeatureFailed" && InclinedWallGone(app.ActiveDocument, planned);
            Log.Info($"  união do tampão: {StatusOf(union)}" + (gone ? "; furo fechado" : "; furo NÃO fechou"));
            if (!gone) return fail("a união do tampão não fechou o furo");

            for (int i = 0; i < patches.Count; i++) Rename(patches[i], string.Format(pt, "Fechar alojamento {0} (boca {1})", n, i + 1));
            Rename(copy, string.Format(pt, "Fechar alojamento {0} (parede)", n));
            Rename(stitch, string.Format(pt, "Fechar alojamento {0} (tampão)", n));
            Rename(union, string.Format(pt, "Fechar alojamento {0}", n));

            // (4b) boca que não saiu plana (aresta entre a parede e o chanfro varia — 0,1 mm no bloco do Carlos) vira plano
            int warped = FlattenMouths(app.ActiveDocument, scope, planned, n, out int flat);
            if (warped > flat)
                res.Warnings.Add($"{Label(planned)}: fechado, mas {warped - flat} boca(s) do tampão ficou(aram) curva(s) — substitua à mão por um plano.");

            // (5) furo do fio vertical (espessura da placa), de logo abaixo da boca de baixo até passar a de cima, num plano
            // paralelo ao plano-base no meio da sobreposição das bocas
            return DrillWire(app, scope, null, planned, n, diaMm, res, out done);
        }

        /// <summary>
        /// Os discos do tampão saem da superfície de limite na aresta da boca: se a aresta não é plana (no bloco do Carlos, a
        /// de baixo varia 0,1 mm em Z entre a parede cônica e o chanfro), o disco vem bspline. Como ele fez à mão
        /// (Substituir face por um plano horizontal), o disco curvo com normal em X, Y ou Z vira um plano na cota de DENTRO
        /// do material (o chanfro vizinho se estende até ele). Devolve quantos discos curvos havia; <paramref name="flat"/> =
        /// quantos viraram plano.
        /// </summary>
        private static int FlattenMouths(dynamic doc, SketchScope scope, PocketPlan p, int n, out int flat)
        {
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            int warped = 0;
            flat = 0;
            for (int i = 0; i < (p.Mouths?.Count ?? 0); i++)
            {
                PocketEdge m = p.Mouths[i];
                var comById = new Dictionary<int, object>();
                List<PocketFace> faces = ReadFaces(BodyOf(doc, null), null, out string _, comById);
                PocketFace disk = faces?.FirstOrDefault(f => f.AxisDir == null && f.Normal != null && Near(f.MinMm, m.MinMm) && Near(f.MaxMm, m.MaxMm));
                if (disk == null) continue;
                object face = comById[disk.Id];
                long gt = 0;
                try { gt = Convert.ToInt64(((dynamic)face).Geometry.Type); } catch { }
                if (gt == igPlaneGeom) continue;
                warped++;
                int k = Enumerable.Range(0, 3).FirstOrDefault(j => Math.Abs(disk.Normal[j]) > 0.99);
                if (Math.Abs(disk.Normal[k]) <= 0.99) { Log.Info($"  boca {i + 1} do tampão é curva e não está de frente para X, Y ou Z — fica."); continue; }
                double[] at = { (disk.MinMm[0] + disk.MaxMm[0]) / 2, (disk.MinMm[1] + disk.MaxMm[1]) / 2, (disk.MinMm[2] + disk.MaxMm[2]) / 2 };
                at[k] = disk.Normal[k] < 0 ? disk.MaxMm[k] : disk.MinMm[k];   // a normal sai do material: dentro é o outro lado
                object plane = FacePlane(doc, scope, null, at, ProfilePlaneFrame.AxisVector(k), out bool isBase);
                if (plane == null) { Log.Warn($"  boca {i + 1}: o plano em {"XYZ"[k]} {at[k]:0.###} mm não saiu."); continue; }
                object rf = null;
                try { rf = Invoke((object)doc.Models.Item(1).ReplaceFaces, "Add", face, plane); }
                catch (Exception e) { Log.Warn("  ReplaceFaces.Add (boca): " + e.GetBaseException().Message); }
                string st = StatusOf(rf);
                Log.Info($"  boca {i + 1} do tampão curva → plano em {"XYZ"[k]} {at[k]:0.###} mm: {st}");
                if (rf == null || st == "igFeatureFailed") { TryDelete(rf, "substituição da boca que não serviu"); continue; }
                if (!isBase) scope.HideTempPlane(plane);
                Rename(rf, string.Format(pt, "Fechar alojamento {0} (boca {1} plana)", n, i + 1));
                flat++;
            }
            return warped;
        }

        private static bool Near(double[] x, double[] y) =>
            x != null && y != null && Math.Abs(x[0] - y[0]) < 0.05 && Math.Abs(x[1] - y[1]) < 0.05 && Math.Abs(x[2] - y[2]) < 0.05;

        /// <summary>A parede do furo inclinado no corpo de agora (reachada pela caixa) e as duas bocas dela.</summary>
        private static object LiveInclinedWall(dynamic doc, PocketPlan p, out List<object> mouths, out string why)
        {
            mouths = new List<object>();
            var comById = new Dictionary<int, object>();
            List<PocketFace> faces = ReadFaces(BodyOf(doc, null), null, out why, comById);
            if (faces == null) { why = "faces da peça ilegíveis — " + why; return null; }
            PocketFace seed = faces.FirstOrDefault(f => f.AxisDir != null && SameBox(f.MinMm, p.SeedMinMm) && SameBox(f.MaxMm, p.SeedMaxMm));
            if (seed == null) { why = "o furo inclinado não foi reachado no corpo"; return null; }
            object wall = comById[seed.Id];
            try
            {
                dynamic edges = ((dynamic)wall).Edges;
                int ne = (int)edges.Count;
                for (int k = 1; k <= ne; k++) mouths.Add((object)edges.Item(k));
            }
            catch (Exception e) { why = "arestas do furo ilegíveis — " + e.GetBaseException().Message; return null; }
            if (mouths.Count != 2) { why = $"o furo inclinado tem {mouths.Count} aresta(s), e não as 2 bocas"; return null; }
            return wall;
        }

        /// <summary>A parede do furo inclinado sumiu do corpo?</summary>
        private static bool InclinedWallGone(dynamic doc, PocketPlan p)
        {
            List<PocketFace> faces = ReadFaces(BodyOf(doc, null), null, out string _);
            if (faces == null) return false;
            return !faces.Any(f => f.AxisDir != null && SameBox(f.MinMm, p.SeedMinMm) && SameBox(f.MaxMm, p.SeedMaxMm));
        }

        // ------------------------------------------------------------------ tampão (furo redondo)

        /// <summary>
        /// O tampão é um círculo extrudado da ponta de baixo à de cima: só serve para UM cilindro cujas duas arestas são
        /// círculos perpendiculares ao eixo (boca reta). Boca num plano inclinado ou numa superfície livre ficaria com
        /// degrau ou sobra — aí recusa.
        /// </summary>
        private static bool PlugFits(List<object> walls, PocketPlan p, out string why)
        {
            why = null;
            if (walls == null || walls.Count != 1) { why = "o alojamento não é um furo redondo de uma face só"; return false; }
            PocketFace w = ReadFace(walls[0], readEdges: false);
            if (w == null || !w.IsCylinder) { why = "a parede não é cilíndrica"; return false; }
            try
            {
                dynamic edges = ((dynamic)walls[0]).Edges;
                int ne = (int)edges.Count;
                if (ne != 2) { why = $"o cilindro tem {ne} aresta(s), e não as 2 da boca e do fundo"; return false; }
                for (int k = 1; k <= ne; k++)
                {
                    object e = (object)edges.Item(k);
                    long gt = Convert.ToInt64(((dynamic)e).Geometry.Type);
                    if (gt != igCircleGeom || !FaceGeometry.TryGetExactRangeMm(e, out double[] lo, out double[] hi) || hi[p.Axis] - lo[p.Axis] > 0.01)
                    { why = "a boca do furo não é um círculo perpendicular ao eixo"; return false; }
                }
            }
            catch (Exception ex) { why = "arestas do cilindro ilegíveis (" + ex.GetBaseException().Message + ")"; return false; }
            return true;
        }

        /// <summary>
        /// Tampão: círculo do Ø do furo num plano perpendicular ao eixo na ponta de baixo, extrudado até a de cima
        /// (<c>ExtrudedProtrusions.AddFinite(perfil, igRight, lado, profundidade)</c>, provado na cópia da 15335.203).
        /// Conferido pela parede: o cilindro do furo tem de sumir do corpo; senão apaga e tenta o outro lado.
        /// </summary>
        private static object Plug(dynamic doc, SketchScope scope, PocketPlan p, out string why)
        {
            why = "veja o log";
            int ax = p.Axis;
            double[] axisVec = ProfilePlaneFrame.AxisVector(ax);
            double[] bottom = (double[])p.CenterMm.Clone();
            bottom[ax] = p.AxisMinMm;
            object plane = FacePlane(doc, scope, null, bottom, axisVec, out bool isBase);
            if (plane == null) { why = "o plano na ponta de baixo do furo não saiu"; return null; }

            bool? preferRight = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                dynamic ps = scope.AddProfileSet();
                dynamic prof;
                try { prof = ps.Profiles.Add(plane); }
                catch (Exception e) { why = "esboço no plano recusado — " + e.GetBaseException().Message; scope.DropProfileSet((object)ps); return null; }
                ProfilePlaneFrame frame = ProfilePlaneFrame.Discover((object)prof);
                if (frame == null || !frame.TryTo2dMm((object)prof, bottom, out double x, out double y))
                { why = "referencial do esboço ilegível"; scope.DropProfileSet((object)ps); return null; }
                if (preferRight == null) preferRight = ProfilePlaneFrame.Dot(frame.Normal, axisVec) > 0;
                int side = (attempt == 0) == preferRight.Value ? igRight : igLeft;
                prof.Circles2d.AddByCenterRadius(Units.MmToM(x), Units.MmToM(y), Units.MmToM(p.MinSpanMm / 2));
                try { prof.End(1); } catch (Exception e) { Log.Warn("  Profile.End: " + e.GetBaseException().Message); }

                object feat;
                try { feat = (object)doc.Models.Item(1).ExtrudedProtrusions.AddFinite(prof, igRight, side, Units.MmToM(p.DepthMm)); }
                catch (Exception e) { Log.Warn($"  ExtrudedProtrusions.AddFinite lado {side}: " + e.GetBaseException().Message); scope.DropProfileSet((object)ps); continue; }
                string st = StatusOf(feat);
                bool gone = st != "igFeatureFailed" && WallGone(doc, p);
                Log.Info($"  tampão lado {side}: {st}" + (gone ? "; furo fechado" : "; furo NÃO fechou"));
                if (gone)
                {
                    scope.Release((object)ps);
                    if (!isBase) scope.HideTempPlane(plane);
                    try { prof.Visible = false; } catch { }
                    ORingGrooveModeler.HideFeatureSketch(feat);
                    return feat;
                }
                if (!TryDelete(feat, "tampão do lado errado"))
                {
                    scope.Release((object)ps);   // o esboço é do recurso que ficou: apagá-lo o mataria
                    why = $"o tampão do lado {side} não fechou e a SE não deixou apagá-lo — apague-o à mão na árvore";
                    return null;
                }
                scope.DropProfileSet((object)ps);
            }
            why = "o tampão não fechou o furo em nenhum dos dois lados";
            return null;
        }

        /// <summary>O cilindro clicado sumiu do corpo (nenhuma parede com a caixa dele)?</summary>
        private static bool WallGone(dynamic doc, PocketPlan p)
        {
            List<PocketFace> faces = ReadFaces(BodyOf(doc, null), null, out string _);
            if (faces == null) return false;
            return !faces.Any(f => PocketClosePlanner.IsWall(f, p.Axis) && SameBox(f.MinMm, p.SeedMinMm) && SameBox(f.MaxMm, p.SeedMaxMm));
        }

        // ------------------------------------------------------------------ furo do fio

        private static object WireHole(dynamic doc, SketchScope scope, object cap, PocketPlan p, double diaMm, out string why)
        {
            why = "veja o log";
            double[] into = WireDir(p);   // da boca de onde o furo sai para dentro do material

            object plane = FacePlane(doc, scope, cap, p.CenterMm, into, out bool isBase);
            if (plane == null) { why = p.Inclined ? "o plano na boca de baixo do furo não saiu" : "o plano na tampa da faixa não saiu"; return null; }

            object hd = HoleData(doc, diaMm);
            if (hd == null) { why = "o Solid Edge recusou os dados do furo (HoleData)"; return null; }

            bool? preferRight = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                // Apagar o furo do lado errado leva junto o plano do esboço (RPC_E_DISCONNECTED na 2ª tentativa,
                // 2026-12-10): refaz o plano se ele morreu.
                if (attempt > 0 && !isBase && !Alive(plane))
                {
                    plane = FacePlane(doc, scope, cap, p.CenterMm, into, out isBase);
                    if (plane == null) { why = "o plano do furo do fio não pôde ser refeito para o outro lado"; return null; }
                }
                dynamic ps = scope.AddProfileSet();
                dynamic prof;
                try { prof = ps.Profiles.Add(plane); }
                catch (Exception e) { why = "esboço no plano recusado — " + e.GetBaseException().Message; scope.DropProfileSet((object)ps); return null; }
                ProfilePlaneFrame frame = ProfilePlaneFrame.Discover((object)prof);
                if (frame == null || !frame.TryTo2dMm((object)prof, p.CenterMm, out double x, out double y))
                { why = "referencial do esboço ilegível"; scope.DropProfileSet((object)ps); return null; }
                // Pela normal do plano DESTA tentativa: o plano refeito pode ter a normal invertida.
                preferRight = ProfilePlaneFrame.Dot(frame.Normal, into) > 0;
                int side = (attempt == 0) == preferRight.Value ? igRight : igLeft;
                prof.Holes2d.Add(Units.MmToM(x), Units.MmToM(y));
                try { prof.End(1); } catch (Exception e) { Log.Warn("  Profile.End: " + e.GetBaseException().Message); }

                object feat;
                try { feat = (object)doc.Models.Item(1).Holes.AddFinite(prof, side, Units.MmToM(p.WireDepthMm), hd); }
                catch (Exception e) { Log.Warn($"  Holes.AddFinite lado {side}: " + e.GetBaseException().Message); scope.DropProfileSet((object)ps); continue; }
                string st = StatusOf(feat);
                // Fio entre as bocas: o ponto de prova é o meio do furo fechado (no eixo dele, dentro do tampão); a face
                // de baixo do corpo pode não ser plana naquele ponto.
                double[] inside = p.WireBetween
                    ? ProfilePlaneFrame.Add(p.CenterMm, into, Math.Abs((p.AxisMinMm + p.AxisMaxMm) / 2 - p.CenterMm[p.WireAxis]))
                    : ProfilePlaneFrame.Add(p.CenterMm, into, Math.Min(p.DepthMm / 2, 1.0));
                bool reaches = Covers(feat, inside, out string measure);
                Log.Info($"  furo do fio lado {side}: {st}; {measure}.");
                if (st != "igFeatureFailed" && reaches)
                {
                    scope.Release((object)ps);
                    if (!isBase) scope.HideTempPlane(plane);
                    try { prof.Visible = false; } catch { }
                    ORingGrooveModeler.HideFeatureSketch(feat);
                    return feat;
                }
                if (!TryDelete(feat, "furo do lado errado"))
                {
                    scope.Release((object)ps);   // o esboço é do recurso que ficou: apagá-lo o mataria
                    why = $"o furo do lado {side} não serviu e a SE não deixou apagá-lo — apague-o à mão na árvore";
                    return null;
                }
                scope.DropProfileSet((object)ps);
            }
            why = "a SE não furou em nenhum dos dois lados";
            return null;
        }

        /// <summary>
        /// O furo tem fundo (face plana com a normal no eixo)? Furo que atravessa só tem o cilindro: 15335.203 deu
        /// "1 face(s)"; o que parou na face de baixo da 14862.100 deu "2 face(s)" e não passou.
        /// </summary>
        private static bool HasBottom(object hole, double[] dir)
        {
            try
            {
                dynamic faces = ((dynamic)hole).Faces[igQueryAll];
                int n = (int)faces.Count;
                for (int i = 1; i <= n; i++)
                {
                    PocketFace pf = ReadFace((object)faces.Item(i), readEdges: false);
                    if (pf?.Normal != null && pf.AxisDir == null && Math.Abs(ProfilePlaneFrame.Dot(pf.Normal, dir)) > 0.99)
                    {
                        Log.Info("  furo do fio com FUNDO: não atravessou a peça.");
                        return true;
                    }
                }
            }
            catch (Exception e) { Log.Warn("  faces do furo do fio ilegíveis: " + e.GetBaseException().Message); }
            return false;
        }

        /// <summary>A tampa de cima da faixa: face do recurso com a normal no eixo, na cota de cima das paredes.</summary>
        private static object TopCap(object thicken, PocketPlan p)
        {
            try
            {
                dynamic faces = ((dynamic)thicken).Faces[igQueryAll];
                int n = (int)faces.Count;
                for (int i = 1; i <= n; i++)
                {
                    object f = (object)faces.Item(i);
                    PocketFace pf = ReadFace(f, readEdges: false);
                    if (pf?.Normal == null || Math.Abs(pf.Normal[p.Axis]) < 0.99) continue;
                    if (Math.Abs(pf.MaxMm[p.Axis] - p.AxisMaxMm) < 0.02 && Math.Abs(pf.MinMm[p.Axis] - p.AxisMaxMm) < 0.02) return f;
                }
            }
            catch (Exception e) { Log.Warn("  tampa da faixa ilegível: " + e.GetBaseException().Message); }
            Log.Info("  tampa de cima da faixa não achada — plano pelo plano-base.");
            return null;
        }

        /// <summary>
        /// Plano na cota da boca de cima: paralelo à tampa a 0 mm (receita do Alívio de extratores); reserva:
        /// paralelo ao plano-base perpendicular ao eixo. Conferido por GetRootPoint/GetNormal, sem esboço de sondagem.
        /// </summary>
        /// <summary>O objeto COM ainda responde (não foi apagado junto com outro recurso)?</summary>
        private static bool Alive(object com)
        {
            if (com == null) return false;
            try { object _ = ((dynamic)com).Name; return true; }
            catch { return false; }
        }

        private static object FacePlane(dynamic doc, SketchScope scope, object face, double[] onPlaneMm, double[] axisVec, out bool isBase)
        {
            isBase = false;
            Func<object, bool> fits = pl =>
            {
                ProfilePlaneFrame f = ProfilePlaneFrame.OfRefPlane(pl);
                return f == null || (Math.Abs(f.SignedDistance(onPlaneMm)) < 0.01 && Math.Abs(ProfilePlaneFrame.Dot(f.Normal, axisVec)) > 0.999);
            };
            if (face != null)
            {
                try
                {
                    object pl = (object)doc.RefPlanes.AddParallelByDistance(face, 0.0, igRight, Type.Missing, Type.Missing, Type.Missing);
                    if (pl != null && fits(pl)) { scope.TrackTempPlane(pl); return pl; }
                    Hide(pl);
                    Log.Info("  [plano] paralelo à tampa fora do lugar — tentando pelo plano-base.");
                }
                catch (Exception e) { Log.Warn("  [plano] AddParallelByDistance(tampa, 0): " + e.GetBaseException().Message); }
            }
            for (int i = 1; i <= 3; i++)
            {
                object basePlane;
                try { basePlane = (object)doc.RefPlanes.Item(i); } catch { continue; }
                ProfilePlaneFrame bf = ProfilePlaneFrame.OfRefPlane(basePlane);
                if (bf == null || Math.Abs(ProfilePlaneFrame.Dot(bf.Normal, axisVec)) < 0.9999) continue;
                double dist = Math.Abs(bf.SignedDistance(onPlaneMm));
                if (dist < 0.001) { isBase = true; return basePlane; }
                foreach (int side in new[] { igRight, igLeft })
                {
                    object pl = null;
                    try { pl = (object)doc.RefPlanes.AddParallelByDistance(basePlane, Units.MmToM(dist), side, Type.Missing, Type.Missing, Type.Missing); }
                    catch (Exception e) { Log.Warn($"  [plano] AddParallelByDistance(Item({i}), {dist:0.###} mm, lado {side}): " + e.GetBaseException().Message); continue; }
                    if (pl != null && fits(pl)) { scope.TrackTempPlane(pl); return pl; }
                    Hide(pl);
                }
            }
            return null;
        }

        /// <summary>Furo liso, fundo reto: <c>HoleDataCollection.Add</c> (21 parâmetros), Ø em metros.</summary>
        private static object HoleData(dynamic doc, double diameterMm)
        {
            try
            {
                object hdc = (object)doc.HoleDataCollection;
                var a = new object[21];
                for (int i = 0; i < a.Length; i++) a[i] = Type.Missing;
                a[0] = igRegularHole;
                a[1] = Units.MmToM(diameterMm);
                a[20] = true;                       // IgnoreSavedDefaultValues
                return hdc.GetType().InvokeMember("Add", BindingFlags.InvokeMethod, null, hdc, a);
            }
            catch (Exception e) { Log.Warn("  HoleDataCollection.Add: " + e.GetBaseException().Message); return null; }
        }

        /// <summary>O ponto de dentro do furo cai na caixa de alguma face do recurso?</summary>
        private static bool Covers(object feat, double[] pointMm, out string measure)
        {
            measure = "sem faces legíveis";
            try
            {
                object faces = feat.GetType().InvokeMember("Faces", BindingFlags.GetProperty, null, feat, new object[] { igQueryAll });
                dynamic coll = faces;
                int n = 0; try { n = (int)coll.Count; } catch { }
                if (n == 0) { measure = "furo sem faces"; return false; }
                for (int i = 1; i <= n; i++)
                {
                    if (!FaceGeometry.TryGetRangeMm((object)coll.Item(i), out double[] lo, out double[] hi)) continue;
                    bool ok = true;
                    for (int k = 0; k < 3 && ok; k++) ok = pointMm[k] >= lo[k] - 0.05 && pointMm[k] <= hi[k] + 0.05;
                    if (ok) { measure = $"{n} face(s), ponto de dentro coberto"; return true; }
                }
                measure = $"{n} face(s), ponto de dentro NÃO coberto (lado errado)";
                return false;
            }
            catch (Exception e) { measure = "faces do furo ilegíveis (" + e.GetBaseException().Message + ") — aceito pelo Status"; return true; }
        }

        // ------------------------------------------------------------------ leitura das faces

        /// <summary>O corpo: do documento; se ele recusar (peça em contexto), o da face clicada.</summary>
        private static object BodyOf(dynamic doc, object seedFace)
        {
            try { return (object)doc.Models.Item(1).Body; }
            catch (Exception e) { Log.Warn("Fechar alojamento: Models.Item(1).Body — " + e.GetBaseException().Message); }
            try { return seedFace == null ? null : (object)((dynamic)seedFace).Body; } catch { return null; }
        }

        /// <summary>Todas as faces do corpo; arestas só das paredes candidatas (normal perpendicular a X, Y ou Z).</summary>
        private static List<PocketFace> ReadFaces(object body, object seedFace, out string why, Dictionary<int, object> comById = null)
        {
            why = null;
            dynamic all = null;
            try { all = ((dynamic)body).Faces[igQueryAll]; }
            catch (Exception e)
            {
                why = "Body.Faces: " + e.GetBaseException().Message;
                try { all = ((dynamic)seedFace).Body.Faces[igQueryAll]; why = null; } catch { }
            }
            if (all == null) { why = why ?? "corpo sem faces"; return null; }
            var list = new List<PocketFace>();
            int n = (int)all.Count;
            for (int i = 1; i <= n; i++)
            {
                object f = (object)all.Item(i);
                PocketFace pf = ReadFace(f, readEdges: true);
                if (pf == null) continue;
                list.Add(pf);
                if (comById != null) comById[pf.Id] = f;
            }
            return list;
        }

        private static PocketFace ReadFace(object f, bool readEdges)
        {
            int id = IdOf(f);
            if (id < 0) return null;
            var pf = new PocketFace { Id = id };
            if (FaceGeometry.TryGetExactRangeMm(f, out double[] mn, out double[] mx)) { pf.MinMm = mn; pf.MaxMm = mx; }
            // Normal (sai do material) e o ponto onde ela foi lida, no meio do parâmetro — receita do TurnedProfileReader.
            object[] pr = TurnedProfileReader.TryCall(f, "GetParamRange", new object[] { new double[2], new double[2] }, 0, 1);
            if (pr != null)
            {
                double[] lo = ToDoubles(pr[0]), hi = ToDoubles(pr[1]);
                var par = new[] { (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2 };
                object[] pt = TurnedProfileReader.TryCall(f, "GetPointAtParam", new object[] { 1, par, new double[3] }, 1, 2);
                object[] nr = TurnedProfileReader.TryCall(f, "GetNormal", new object[] { 1, (double[])par.Clone(), new double[3] }, 1, 2);
                if (nr != null) pf.Normal = ProfilePlaneFrame.Normalize(ToDoubles(nr[2]));
                if (pt != null) pf.PointMm = ToDoubles(pt[2]).Select(Units.MToMm).ToArray();
            }
            // Cilindro/cone: o eixo da própria face (Geometry.Type é a forma; Face.Type é só topologia — skill solid-edge-com).
            try
            {
                dynamic geom = ((dynamic)f).Geometry;
                long gt = Convert.ToInt64(geom.Type);
                if (gt == igCylinderGeom || gt == igConeGeom)
                {
                    var axis = new double[3];
                    geom.GetAxisVector(ref axis);
                    pf.AxisDir = ProfilePlaneFrame.Normalize(axis);
                    pf.IsCylinder = gt == igCylinderGeom;
                }
            }
            catch { }
            if (readEdges && pf.AxisDir != null && !PocketClosePlanner.IsPrincipal(pf.AxisDir)) pf.Edges = ReadMouths(f);
            bool candidate = pf.Normal != null && (Math.Abs(pf.Normal[0]) < PocketClosePlanner.WallTol ||
                Math.Abs(pf.Normal[1]) < PocketClosePlanner.WallTol || Math.Abs(pf.Normal[2]) < PocketClosePlanner.WallTol);
            if (readEdges && candidate)
            {
                var ids = new List<int>();
                try
                {
                    dynamic edges = ((dynamic)f).Edges;
                    int ne = (int)edges.Count;
                    for (int k = 1; k <= ne; k++) { try { ids.Add((int)edges.Item(k).ID); } catch { } }
                }
                catch { }
                pf.EdgeIds = ids.ToArray();
            }
            return pf;
        }

        /// <summary>As arestas do furo redondo inclinado com forma (círculo?) e caixa exata: as bocas do tampão.</summary>
        private static List<PocketEdge> ReadMouths(object face)
        {
            var list = new List<PocketEdge>();
            try
            {
                dynamic edges = ((dynamic)face).Edges;
                int ne = (int)edges.Count;
                for (int k = 1; k <= ne; k++)
                {
                    object e = (object)edges.Item(k);
                    var pe = new PocketEdge { Id = IdOf(e) };
                    try { pe.IsCircle = Convert.ToInt64(((dynamic)e).Geometry.Type) == igCircleGeom; } catch { }
                    if (FaceGeometry.TryGetExactRangeMm(e, out double[] lo, out double[] hi)) { pe.MinMm = lo; pe.MaxMm = hi; }
                    list.Add(pe);
                }
            }
            catch (Exception ex) { Log.Warn("Fechar alojamento: arestas do furo inclinado ilegíveis — " + ex.GetBaseException().Message); }
            return list;
        }

        private static int IdOf(object f) { try { return (int)((dynamic)f).ID; } catch { return -1; } }

        private static double[] ToDoubles(object o)
        {
            if (!(o is Array a)) return new double[3];
            var d = new double[a.Length];
            for (int i = 0; i < a.Length; i++) d[i] = Convert.ToDouble(a.GetValue(i));
            return d;
        }

        private static bool SameBox(double[] x, double[] y) =>
            x != null && y != null && Math.Abs(x[0] - y[0]) < 0.01 && Math.Abs(x[1] - y[1]) < 0.01 && Math.Abs(x[2] - y[2]) < 0.01;

        // ------------------------------------------------------------------ miúdos

        private static object Invoke(object target, string method, params object[] args) =>
            target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, target, args);

        private static string StatusOf(object feature)
        {
            if (feature == null) return "(null)";
            try
            {
                long v = Convert.ToInt64(((dynamic)feature).Status);
                return v == igFeatureOK ? "igFeatureOK" : v == igFeatureFailed ? "igFeatureFailed" : v.ToString(CultureInfo.InvariantCulture);
            }
            catch { return "(sem Status)"; }
        }

        /// <summary>Apaga o recurso. False = ficou na árvore (a SE não roda de volta um recurso falhado sozinha).</summary>
        private static bool TryDelete(object feature, string what)
        {
            if (feature == null) return true;
            try { ((dynamic)feature).Delete(); Log.Info($"  {what}: apagado."); return true; }
            catch (Exception e) { Log.Warn($"  {what}: não apagou — " + e.GetBaseException().Message); return false; }
        }

        private static void Rename(object feature, string name)
        {
            if (feature == null) return;
            try { ((dynamic)feature).Name = name; }
            catch (Exception e) { Log.Warn($"  nome '{name}' não aplicado — " + e.GetBaseException().Message); }
        }

        private static void Hide(object plane) { if (plane == null) return; try { ((dynamic)plane).Visible = false; } catch { } }
    }
}
