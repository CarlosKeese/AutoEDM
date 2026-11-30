using System;
using System.Globalization;
using System.Reflection;

namespace AutoEDM.Mcp
{
    /// <summary>
    /// Trava da edição em contexto. Em 2026-10-19 um SaveCopyAs + Documents.Open + Close de OUTRO
    /// documento, feito enquanto o usuário editava o 14973.102_EDM_EE01 em contexto, descarregou o
    /// corpo da peça e o trabalho não salvo se perdeu. Por isso, enquanto QUALQUER documento da
    /// sessão estiver em edição em contexto, o agente não abre, fecha nem salva cópia de nada.
    ///
    /// Sinal (skill solid-edge-com, api-signatures.md): em contexto o documento ATIVO é a própria
    /// peça, com <c>InPlaceActivated == True</c> (dispid 78 em Part/SheetMetal/AssemblyDocument);
    /// o flag da montagem não é confiável, então se olha o ativo e todos os abertos. Na montagem
    /// conta também <c>ModelingInAssembly</c>. Late binding por reflexão: testável com objetos .NET.
    /// </summary>
    public static class InPlaceGuard
    {
        /// <summary>Membros de <c>se_com_chamar</c> que abrem, fecham ou gravam documento.</summary>
        public static bool IsRiskyMember(string member)
        {
            if (string.IsNullOrEmpty(member)) return false;
            return member.StartsWith("Open", StringComparison.OrdinalIgnoreCase)
                || member.Equals("Close", StringComparison.OrdinalIgnoreCase)
                || member.StartsWith("SaveAs", StringComparison.OrdinalIgnoreCase)
                || member.StartsWith("SaveCopyAs", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Nome do documento em edição em contexto, ou null se não há nenhum.</summary>
        public static string FindInPlaceDocument(object app)
        {
            if (app == null) return null;

            string hit = Check(Get(app, "ActiveDocument"));
            if (hit != null) return hit;

            object docs = Get(app, "Documents");
            if (docs == null) return null;
            int count = 0;
            try { count = Convert.ToInt32(Get(docs, "Count"), CultureInfo.InvariantCulture); } catch { }
            for (int i = 1; i <= count; i++)
            {
                object d = null;
                try
                {
                    d = docs.GetType().InvokeMember("Item", BindingFlags.InvokeMethod | BindingFlags.GetProperty, null, docs,
                        new object[] { i }, CultureInfo.InvariantCulture);
                }
                catch { }
                hit = Check(d);
                if (hit != null) return hit;
            }
            return null;
        }

        public static string Refusal(string inPlaceDoc, string action) =>
            $"RECUSADO: '{inPlaceDoc}' está em edição em contexto. {action} com uma peça em contexto já apagou o corpo " +
            "de uma peça do usuário (EE01, 2026-10-19). Peça ao usuário para sair da edição em contexto e tente de novo; " +
            "ler (se_com_ler, se_documentos, se_captura) continua liberado.";

        private static string Check(object doc)
        {
            if (doc == null) return null;
            if (IsTrue(doc, "InPlaceActivated") || IsTrue(doc, "ModelingInAssembly"))
                return Convert.ToString(Get(doc, "Name"), CultureInfo.InvariantCulture) ?? "(sem nome)";
            return null;
        }

        private static bool IsTrue(object o, string prop)
        {
            try { return Get(o, prop) is bool b && b; } catch { return false; }
        }

        private static object Get(object o, string prop)
        {
            try { return o.GetType().InvokeMember(prop, BindingFlags.GetProperty, null, o, new object[0], CultureInfo.InvariantCulture); }
            catch { return null; }
        }
    }
}
