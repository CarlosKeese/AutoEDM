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
        public static WedmContourResult Extract(object partDoc, TwoPlaneOptions options = null)
        {
            WedmCurveReadResult read = WedmCurveReader.Read(partDoc);
            if (read.Curves.Count == 0)
                return new WedmContourResult
                {
                    Message = "Nenhuma curva de construção visível na peça. Crie as curvas do perfil (botão \"Curvas das superfícies\") " +
                              "e deixe visíveis só as da figura a cortar." +
                              (read.EdgesFailed > 0 ? $" {read.EdgesFailed} aresta(s) não puderam ser lidas (veja o log)." : ""),
                };

            WedmContourResult res = WedmContours.Build(read.Curves, options);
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
