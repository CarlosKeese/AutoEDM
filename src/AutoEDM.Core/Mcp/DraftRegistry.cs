using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace AutoEDM.Mcp
{
    /// <summary>
    /// Rascunhos do agente (plano M4, 2026-12-01): documentos que a PONTE criou nesta sessão da SE e
    /// que nunca foram salvos. Experimento se faz em documento descartável; este registro é o que
    /// deixa o agente limpar o que criou sem depender de lembrar nomes ("Peça1", "Peça2"…) e sem
    /// risco de fechar documento do usuário.
    ///
    /// Só as ferramentas de <see cref="Sources"/> registram: são as de experimento. Um desenho 2D ou
    /// uma peça codificada pedidos de verdade nunca viram rascunho.
    /// </summary>
    public sealed class DraftRegistry
    {
        /// <summary>Ferramentas cujos documentos novos e não salvos são rascunhos.</summary>
        public static readonly IReadOnlyCollection<string> Sources =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "se_modelar", "se_com_chamar" };

        public sealed class Entry
        {
            /// <summary>Identidade COM (ponteiro IUnknown): nome repete, ponteiro não.</summary>
            public long Id;
            public object Doc;
            public string Name;
            public string Tool;
            public DateTime Created;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly object _lock = new object();

        public IReadOnlyList<Entry> Entries { get { lock (_lock) return _entries.ToList(); } }

        public void Register(long id, object doc, string name, string tool)
        {
            lock (_lock)
            {
                if (_entries.Any(e => e.Id == id)) return;
                _entries.Add(new Entry { Id = id, Doc = doc, Name = name ?? "?", Tool = tool, Created = DateTime.Now });
            }
        }

        public void Remove(Entry e) { lock (_lock) _entries.Remove(e); }

        /// <summary>Quais dos documentos de agora não estavam antes (posições em <paramref name="after"/>).</summary>
        public static List<int> NewOnes(IEnumerable<long> before, IList<long> after)
        {
            var seen = new HashSet<long>(before);
            var result = new List<int>();
            for (int i = 0; i < after.Count; i++) if (!seen.Contains(after[i])) result.Add(i);
            return result;
        }

        /// <summary>
        /// Documento "nunca salvo": a SE deixa o <c>FullName</c> sem pasta (só "Peça1"). É a mesma
        /// regra do <c>se_documentos</c>.
        /// </summary>
        public static bool NeverSaved(string fullName) =>
            string.IsNullOrEmpty(fullName) || (fullName.IndexOf('\\') < 0 && fullName.IndexOf('/') < 0);

        /// <summary>Identidade COM do objeto (regra do COM: o IUnknown de um objeto é sempre o mesmo).</summary>
        public static long IdentityOf(object com)
        {
            IntPtr p = Marshal.GetIUnknownForObject(com);
            try { return p.ToInt64(); }
            finally { Marshal.Release(p); }
        }
    }
}
