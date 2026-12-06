using System.Collections.Generic;

namespace AutoEDM.Interaction
{
    /// <summary>
    /// Leituras do documento ativo que as janelas do add-in fazem (seleção, faces pelo ID, desfazer).
    /// As chamadas são as mesmas que viviam em cada formulário; aqui ficam num lugar só, para a
    /// interface não falar com o Solid Edge direto.
    /// </summary>
    public static class SeDocument
    {
        /// <summary>
        /// Documento FRESCO a cada operação: o Application é o único proxy que sobrevive a tudo
        /// (regra de RPC_E_DISCONNECTED do projeto). null quando não há documento ou o SE recusou.
        /// </summary>
        public static object Active(object app)
        {
            if (app == null) return null;
            try { return ((dynamic)app).ActiveDocument; } catch { return null; }
        }

        /// <summary><c>Document.Type</c> (1 = peça); -1 quando ilegível ou sem documento.</summary>
        public static int TypeOf(object doc)
        {
            if (doc == null) return -1;
            try { return (int)((dynamic)doc).Type; } catch { return -1; }
        }

        /// <summary>
        /// Itens do <c>SelectSet</c>, crus (sem desembrulhar). Contagem ilegível = vazio; item
        /// ilegível fica de fora. Lança só se o próprio <c>SelectSet</c> não puder ser lido.
        /// </summary>
        public static List<object> SelectedItems(object doc)
        {
            var items = new List<object>();
            if (doc == null) return items;
            dynamic ss = ((dynamic)doc).SelectSet;
            int n = 0;
            try { n = (int)ss.Count; } catch { }
            for (int i = 1; i <= n; i++)
            {
                try { items.Add((object)ss.Item(i)); } catch { }
            }
            return items;
        }

        /// <summary>Primeiro item do <c>SelectSet</c>, cru; null se vazio ou ilegível.</summary>
        public static object FirstSelected(object doc)
        {
            if (doc == null) return null;
            try
            {
                dynamic ss = ((dynamic)doc).SelectSet;
                return (int)ss.Count >= 1 ? (object)ss.Item(1) : null;
            }
            catch { return null; }
        }

        /// <summary>
        /// Um item de <c>SelectSet</c> pode vir EMBRULHADO (em montagem, a face vem dentro de um
        /// invólucro com <c>.Object</c>). Devolve o de dentro, ou o próprio item se já for o objeto cru.
        /// </summary>
        public static object Unwrap(object item)
        {
            if (item == null) return null;
            try
            {
                object inner = ((dynamic)item).Object;
                if (inner != null) return inner;
            }
            catch { /* item já é o objeto cru — caminho normal em documento de PEÇA */ }
            return item;
        }

        /// <summary><c>.ID</c> do objeto; -1 quando não tem.</summary>
        public static int IdOf(object o)
        {
            if (o == null) return -1;
            try { return (int)((dynamic)o).ID; } catch { return -1; }
        }

        /// <summary>Todas as faces do corpo do 1º modelo (<c>Body.Faces[igQueryAll = 1]</c>). Lança se ilegível.</summary>
        public static List<object> BodyFaces(object doc)
        {
            var list = new List<object>();
            dynamic faces = ((dynamic)doc).Models.Item(1).Body.Faces[1];   // igQueryAll
            int n = (int)faces.Count;
            for (int i = 1; i <= n; i++) list.Add((object)faces.Item(i));
            return list;
        }

        /// <summary>Face do corpo com este ID (proxy novo, depois de um Undo); null se não existe mais.</summary>
        public static object FindFace(object doc, int id)
        {
            foreach (object f in BodyFaces(doc))
                if (IdOf(f) == id) return f;
            return null;
        }

        /// <summary>Arestas da face (<c>Face.Edges</c>). Lança se ilegível.</summary>
        public static List<object> EdgesOf(object face)
        {
            var list = new List<object>();
            dynamic col = ((dynamic)face).Edges;
            int n = (int)col.Count;
            for (int i = 1; i <= n; i++) list.Add((object)col.Item(i));
            return list;
        }

        /// <summary><c>UndoTransactionCount()</c>; -1 quando ilegível.</summary>
        public static int UndoCount(object doc)
        {
            if (doc == null) return -1;
            try { return (int)((dynamic)doc).UndoTransactionCount(); } catch { return -1; }
        }

        /// <summary><c>Undo(steps)</c>. Lança se o SE recusar.</summary>
        public static void Undo(object doc, int steps) => ((dynamic)doc).Undo(steps);
    }
}
