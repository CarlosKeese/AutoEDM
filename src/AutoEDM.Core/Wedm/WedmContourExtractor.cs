using System.Collections.Generic;
using System.Linq;
using AutoEDM.Diagnostics;
using AutoEDM.WireCam.Fitting;

namespace AutoEDM.Wedm
{
    /// <summary>
    /// Lê as curvas de perfil da PEÇA aberta (<see cref="WedmCurveReader"/>, o mesmo leitor do botão 17, validado no SE)
    /// e monta o contorno de dois planos (<see cref="WedmContours"/>). Só leitura: não mexe no modelo.
    /// </summary>
    public static class WedmContourExtractor
    {
        public static WedmContourResult Extract(object partDoc, TwoPlaneOptions options = null, WedmSetup setup = null)
        {
            // 1º as curvas de perfil visíveis (o que o botão 17 exporta); sem elas, as extremidades das superfícies
            // (a leitura do botão 18, sem criar as curvas): a peça não precisa ser alterada para gerar o programa.
            WedmCurveReadResult read = WedmCurveReader.Read(partDoc);
            if (read.Curves.Count == 0)
            {
                var rimWarnings = new List<string>();
                List<object> edges = SurfaceRimCurveBuilder.ReadRimEdges(partDoc, out string source, rimWarnings);
                read = new WedmCurveReadResult();
                WedmCurveReader.ReadEdgeObjects(edges, "extremidade de superfície", read);
                read.Source = "extremidades das superfícies (" + source + ")";
                read.Warnings.AddRange(rimWarnings);
            }
            if (read.Curves.Count == 0)
                return new WedmContourResult
                {
                    Message = "Nenhuma curva de perfil nem superfície com extremidade horizontal na peça. Selecione a superfície " +
                              "da parede a cortar, ou crie as curvas do perfil (botão \"Curvas das superfícies\")." +
                              (read.EdgesFailed > 0 ? $" {read.EdgesFailed} aresta(s) não puderam ser lidas (veja o log)." : ""),
                };

            WedmContourResult res = WedmContours.Build(read.Curves, options, setup);
            foreach (string w in read.Warnings) res.Warnings.Add(w);
            if (read.EdgesStroked > 0)
                res.Warnings.Add($"{read.EdgesStroked} curva(s) lida(s) como polilinha (sem leitura exata): o ajuste por arcos segue a polilinha.");

            Log.Info("WEDM CAM: " + res.Summary() +
                     (res.Report != null && res.Report.Notes.Count > 0 ? " " + string.Join(" ", res.Report.Notes) : ""));
            foreach (string w in res.Warnings.Distinct()) Log.Warn("WEDM CAM: " + w);
            return res;
        }
    }
}
