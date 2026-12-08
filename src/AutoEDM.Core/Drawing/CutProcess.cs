using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoEDM.Drawing
{
    /// <summary>Processo de corte da chapa: decide a pasta, o que vai em cada camada e os avisos.</summary>
    public enum CutProcess { Cnc, Laser, Plasma, Oxicorte }

    /// <summary>
    /// Regras puras do DXF de corte por processo (Carlos, 2026-12-08): fresadora CNC, laser, plasma ou oxicorte,
    /// uma pasta por processo. Nos térmicos, furo abaixo do mínimo do processo vira marca de centro na camada
    /// FURAR (furar depois) e canal de profundidade parcial é ignorado, os dois com aviso no resumo.
    ///
    /// Valores adotados (referência de mercado; ajustar aqui se a casa usar outros):
    ///   processo sugerido: plástico → CNC; aço carbono até 12,7 mm → laser, até 25,4 → plasma, acima → oxicorte;
    ///   inox/alumínio/cobre até 12 mm → laser, acima → plasma (oxicorte não corta esses).
    ///   furo mínimo: laser = espessura (≥ 1 mm), plasma = 1,5 × espessura (≥ 5 mm), oxicorte = 2 × espessura (≥ 10 mm).
    /// </summary>
    public static class CutProcessRules
    {
        public const string BendLayer = "DOBRA";
        public const string DrillLayer = "FURAR";
        public const string GroovePrefix = "CANAL_";

        public static readonly CutProcess[] All = { CutProcess.Cnc, CutProcess.Laser, CutProcess.Plasma, CutProcess.Oxicorte };

        public static string Label(CutProcess p)
        {
            switch (p)
            {
                case CutProcess.Laser: return "Laser";
                case CutProcess.Plasma: return "Plasma";
                case CutProcess.Oxicorte: return "Oxicorte";
                default: return "Fresadora CNC";
            }
        }

        /// <summary>"CORTES CNC", "CORTES LASER", "CORTES PLASMA", "CORTES OXICORTE" (ao lado do documento).</summary>
        public static string FolderName(CutProcess p)
        {
            switch (p)
            {
                case CutProcess.Laser: return "CORTES LASER";
                case CutProcess.Plasma: return "CORTES PLASMA";
                case CutProcess.Oxicorte: return "CORTES OXICORTE";
                default: return "CORTES CNC";
            }
        }

        public static bool IsThermal(CutProcess p) => p != CutProcess.Cnc;

        /// <summary>"cnc", "laser", "plasma", "oxicorte" (nome do argumento da ferramenta MCP); null se não reconhece.</summary>
        public static CutProcess? Parse(string s)
        {
            switch (PlateCncDxf.RemoveAccents(s ?? "").Trim().ToLowerInvariant())
            {
                case "cnc": case "fresadora": case "fresa": case "router": return CutProcess.Cnc;
                case "laser": return CutProcess.Laser;
                case "plasma": return CutProcess.Plasma;
                case "oxicorte": case "oxi": case "oxigas": case "oxyfuel": return CutProcess.Oxicorte;
                default: return null;
            }
        }

        public enum MaterialFamily { Plastic, CarbonSteel, Stainless, NonFerrous, Unknown }

        /// <summary>Família do material pelo rótulo de <see cref="PlateCncDxf.MaterialLabel"/>.</summary>
        public static MaterialFamily Family(string materialLabel)
        {
            if (PlateCncDxf.IsPlastic(materialLabel)) return MaterialFamily.Plastic;
            string k = PlateCncDxf.RemoveAccents(materialLabel ?? "").ToUpperInvariant();
            if (k.Length == 0 || k == "SEM MATERIAL") return MaterialFamily.Unknown;
            if (k.Contains("INOX") || k.Contains("STAINLESS") || k.Contains("AISI 3") || k.Contains("AISI3") ||
                k.Contains("AISI 4") || k.Contains("AISI4")) return MaterialFamily.Stainless;
            if (k.Contains("ALUMIN") || k.Contains("COPPER") || k.Contains("COBRE") || k.Contains("BRASS") ||
                k.Contains("LATAO") || k.Contains("BRONZE") || k.Contains("TITANIUM") || k.Contains("TITANIO")) return MaterialFamily.NonFerrous;
            if (k.Contains("ACO") || k.Contains("STEEL") || k.Contains("SAE") || k.Contains("ASTM") || k.Contains("A36") ||
                k.Contains("1020") || k.Contains("1045") || k.Contains("FERRO") || k.Contains("IRON")) return MaterialFamily.CarbonSteel;
            return MaterialFamily.Unknown;
        }

        /// <summary>O processo que vem marcado na janela, pelo material e pela espessura.</summary>
        public static CutProcess Suggest(string materialLabel, double thicknessMm)
        {
            switch (Family(materialLabel))
            {
                case MaterialFamily.Plastic: return CutProcess.Cnc;
                case MaterialFamily.Stainless:
                case MaterialFamily.NonFerrous:
                    return thicknessMm <= 12.0 + 1e-6 ? CutProcess.Laser : CutProcess.Plasma;
                default:   // aço carbono e material desconhecido (metal é o caso comum de chapa)
                    if (thicknessMm <= 12.7 + 1e-6) return CutProcess.Laser;
                    return thicknessMm <= 25.4 + 1e-6 ? CutProcess.Plasma : CutProcess.Oxicorte;
            }
        }

        /// <summary>Menor furo que o processo corta bem (mm); 0 = sem limite (fresadora).</summary>
        public static double MinHoleMm(CutProcess p, double thicknessMm)
        {
            switch (p)
            {
                case CutProcess.Laser: return Math.Max(1.0, thicknessMm);
                case CutProcess.Plasma: return Math.Max(5.0, 1.5 * thicknessMm);
                case CutProcess.Oxicorte: return Math.Max(10.0, 2.0 * thicknessMm);
                default: return 0;
            }
        }

        /// <summary>Aviso quando o material não combina com o processo; null se combina.</summary>
        public static string MaterialWarning(CutProcess p, string materialLabel)
        {
            MaterialFamily f = Family(materialLabel);
            string m = PlateCncDxf.RemoveAccents(materialLabel ?? "").ToUpperInvariant();
            if (p == CutProcess.Cnc)
                return f == MaterialFamily.CarbonSteel || f == MaterialFamily.Stainless ? "aço na fresadora CNC: confira o processo" : null;
            if (f == MaterialFamily.Plastic)
                return m == "PVC" ? "PVC não vai ao corte térmico (solta cloro): use a fresadora CNC"
                                  : "plástico no corte térmico: confira o processo";
            if (p == CutProcess.Oxicorte && (f == MaterialFamily.Stainless || f == MaterialFamily.NonFerrous))
                return "oxicorte só corta aço carbono: use plasma ou laser";
            return null;
        }

        /// <summary>O que mudou no DXF por causa do processo (para o resumo).</summary>
        public sealed class Adjustment
        {
            /// <summary>Ø (mm) dos furos que viraram marca de centro na camada FURAR.</summary>
            public List<double> DrillDiameters { get; } = new List<double>();
            /// <summary>Camadas de canal que não foram para o arquivo (processo térmico não rebaixa).</summary>
            public List<string> DroppedGrooveLayers { get; } = new List<string>();
        }

        /// <summary>
        /// Ajusta as entidades ao processo. Fresadora: nada muda. Térmico: canal sai do arquivo; círculo da
        /// camada CORTE menor que o mínimo (e que não é o contorno da peça) vira uma cruz na camada FURAR,
        /// do tamanho do furo, centrada nele.
        /// </summary>
        public static List<CncEntity> Apply(IList<CncEntity> ents, CutProcess p, double thicknessMm,
                                            double outlineLengthMm, double outlineWidthMm, Adjustment info)
        {
            var r = new List<CncEntity>();
            if (!IsThermal(p)) { r.AddRange(ents); return r; }
            double min = MinHoleMm(p, thicknessMm);
            double outer = Math.Max(outlineLengthMm, outlineWidthMm);
            foreach (CncEntity e in ents)
            {
                if (e.Layer.StartsWith(GroovePrefix, StringComparison.Ordinal))
                {
                    if (info != null && !info.DroppedGrooveLayers.Contains(e.Layer)) info.DroppedGrooveLayers.Add(e.Layer);
                    continue;
                }
                if (e.Layer == PlateCncDxf.CutLayer && e.Kind == CncEntityKind.Circle)
                {
                    double d = 2 * e.V[2];
                    if (d < min - 1e-6 && d < outer - 0.01)
                    {
                        double cx = e.V[0], cy = e.V[1], rr = e.V[2];
                        r.Add(new CncEntity(DrillLayer, CncEntityKind.Line, cx - rr, cy, cx + rr, cy));
                        r.Add(new CncEntity(DrillLayer, CncEntityKind.Line, cx, cy - rr, cx, cy + rr));
                        info?.DrillDiameters.Add(Math.Round(d, 2));
                        continue;
                    }
                }
                r.Add(e);
            }
            return r;
        }

        /// <summary>"3x Ø6, Ø8,5" — os furos da camada FURAR para o resumo.</summary>
        public static string DrillSummary(IEnumerable<double> diameters)
        {
            var pt = new System.Globalization.CultureInfo("pt-BR");
            return string.Join(", ", diameters.GroupBy(d => Math.Round(d, 2)).OrderBy(g => g.Key)
                .Select(g => (g.Count() > 1 ? g.Count() + "x " : "") + "Ø" + g.Key.ToString("0.##", pt)));
        }

        /// <summary>
        /// Uma face do lado visto da planificada é ZONA DE DOBRA quando a área dela fica entre a da face
        /// interna (raio r) e a da externa (raio r + espessura) de uma dobra do modelo dobrado: a linha neutra
        /// planificada mede θ·(r + k·e)·L, entre θ·r·L e θ·(r+e)·L. Aba plana não deforma, então a área dela
        /// é a de uma face plana do dobrado — fora desse intervalo (medido no BASE.par, 2026-12-08: dobras
        /// R2/R5 com 527,8 e 1319,5 mm² e faixa planificada de 789; R1/R4 com 263,9 e 1055,6 e faixa de 525,1).
        /// </summary>
        /// <param name="bends">(área interna, área externa) de cada dobra, mm²</param>
        public static bool IsBendZone(double areaMm2, IEnumerable<double[]> bends, double tol = 0.5)
            => bends.Any(b => areaMm2 > b[0] + tol && areaMm2 < b[1] - tol);

        /// <summary>
        /// Dobras do modelo dobrado pelas faces cilíndricas parciais (as de furo são inteiras e ficam de
        /// fora): par (r, r + e) com mesma abertura e comprimento, isto é, áreas na razão r / (r + e).
        /// </summary>
        /// <param name="cylinders">(raio mm, área mm²) das faces cilíndricas parciais</param>
        public static List<double[]> PairBends(IList<double[]> cylinders, double thicknessMm)
        {
            var r = new List<double[]>();
            var used = new bool[cylinders.Count];
            for (int i = 0; i < cylinders.Count; i++)
            {
                if (used[i]) continue;
                for (int j = 0; j < cylinders.Count; j++)
                {
                    if (j == i || used[j]) continue;
                    double ri = cylinders[i][0], rj = cylinders[j][0], ai = cylinders[i][1], aj = cylinders[j][1];
                    if (Math.Abs(rj - ri - thicknessMm) > 0.02 || ai <= 0 || aj <= 0) continue;
                    if (Math.Abs(ai / aj - ri / rj) > 0.01) continue;
                    used[i] = used[j] = true;
                    r.Add(new[] { ai, aj });
                    break;
                }
            }
            return r;
        }
    }
}
