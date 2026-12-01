using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AutoEDM.Diagnostics;

namespace AutoEDM.Mcp
{
    /// <summary>Rascunhos do agente (M4): registro em <see cref="DraftRegistry"/>, listar e limpar.</summary>
    public sealed partial class SeToolRunner
    {
        private readonly DraftRegistry _drafts = new DraftRegistry();

        /// <summary>Identidades dos documentos abertos agora (vazio se não der para ler).</summary>
        private static List<(long Id, object Doc)> OpenDocuments(dynamic app)
        {
            var list = new List<(long, object)>();
            try
            {
                int n = (int)app.Documents.Count;
                for (int i = 1; i <= n; i++)
                {
                    try { object d = app.Documents.Item(i); list.Add((DraftRegistry.IdentityOf(d), d)); } catch { }
                }
            }
            catch { }
            return list;
        }

        /// <summary>
        /// Depois de uma ferramenta de <see cref="DraftRegistry.Sources"/>: registra os documentos
        /// novos que nunca foram salvos. Nunca derruba a ferramenta.
        /// </summary>
        private void TrackDrafts(string tool, List<(long Id, object Doc)> before)
        {
            try
            {
                dynamic app = _app();
                if (app == null) return;
                List<(long Id, object Doc)> after = OpenDocuments(app);
                foreach (int k in DraftRegistry.NewOnes(before.Select(b => b.Id), after.Select(a => a.Id).ToList()))
                {
                    dynamic d = after[k].Doc;
                    if (!DraftRegistry.NeverSaved(Str(() => (string)d.FullName, ""))) continue;
                    string name = Str(() => (string)d.Name, "?");
                    _drafts.Register(after[k].Id, after[k].Doc, name, tool);
                    Log.Info($"MCP: rascunho do agente registrado — {name} (criado por {tool}).");
                }
            }
            catch (Exception ex) { Log.Warn("MCP: registro de rascunhos falhou — " + ex.GetBaseException().Message); }
        }

        /// <summary>Estado de um rascunho agora: aberto e não salvo, salvo pelo usuário, ou já fechado.</summary>
        private static string DraftState(DraftRegistry.Entry e, out bool closable)
        {
            closable = false;
            dynamic d = e.Doc;
            string full;
            try { full = (string)d.FullName; }
            catch { return "já fechado"; }
            if (!DraftRegistry.NeverSaved(full)) return "SALVO pelo usuário em " + full + " — não é mais rascunho";
            closable = true;
            bool dirty = false; try { dirty = (bool)d.Dirty; } catch { }
            return dirty ? "aberto, nunca salvo, com conteúdo" : "aberto, nunca salvo";
        }

        private string ListDrafts()
        {
            IReadOnlyList<DraftRegistry.Entry> all = _drafts.Entries;
            if (all.Count == 0)
                return "Nenhum rascunho do agente nesta sessão da SE (documentos criados por 'se_modelar' ou 'se_com_chamar' e nunca salvos).";
            var sb = new StringBuilder();
            sb.AppendLine($"{all.Count} rascunho(s) do agente nesta sessão da SE:");
            foreach (DraftRegistry.Entry e in all)
                sb.AppendLine($"  {e.Name}  —  {DraftState(e, out _)}  (criado por {e.Tool} às {e.Created:HH:mm:ss})");
            sb.Append("'se_limpar_rascunhos' fecha, sem salvar, os que continuam abertos e nunca salvos.");
            return sb.ToString();
        }

        private string ClearDrafts(dynamic app)
        {
            string inPlace = InPlaceGuard.FindInPlaceDocument((object)app);
            if (inPlace != null) return InPlaceGuard.Refusal(inPlace, "Limpar rascunhos");

            IReadOnlyList<DraftRegistry.Entry> all = _drafts.Entries;
            if (all.Count == 0) return "Nenhum rascunho do agente para limpar.";

            var closed = new List<string>();
            var kept = new List<string>();
            var failed = new List<string>();
            bool alerts = true; try { alerts = (bool)app.DisplayAlerts; } catch { }
            try
            {
                try { app.DisplayAlerts = false; } catch { }
                foreach (DraftRegistry.Entry e in all)
                {
                    string state = DraftState(e, out bool closable);
                    if (!closable)
                    {
                        if (state != "já fechado") kept.Add($"{e.Name} ({state})");
                        _drafts.Remove(e);
                        continue;
                    }
                    try
                    {
                        dynamic d = e.Doc;
                        d.Close(false);   // Close([opt] SaveChanges, [opt] FileName, [opt] RouteWorkbook) — dump:7189
                        closed.Add(e.Name);
                        _drafts.Remove(e);
                    }
                    catch (Exception ex) { failed.Add($"{e.Name}: {ex.GetBaseException().Message}"); }
                }
            }
            finally { try { app.DisplayAlerts = alerts; } catch { } }

            Log.Info($"MCP: rascunhos fechados pelo agente — {(closed.Count == 0 ? "nenhum" : string.Join(", ", closed))}.");
            var sb = new StringBuilder();
            sb.AppendLine(closed.Count == 0 ? "Nenhum rascunho aberto para fechar." : $"Fechados sem salvar: {string.Join(", ", closed)}.");
            if (kept.Count > 0) sb.AppendLine("Mantidos (o usuário salvou): " + string.Join("; ", kept) + ".");
            if (failed.Count > 0) sb.AppendLine("Não fecharam: " + string.Join("; ", failed) + ".");
            sb.Append($"Ativo agora: {Str(() => (string)app.ActiveDocument.Name, "nenhum")}.");
            return failed.Count > 0 && closed.Count == 0 ? "FALHOU: " + sb : sb.ToString();
        }
    }
}
