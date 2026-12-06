using System.Collections.Generic;
using System.Linq;

namespace AutoEDM.Interaction
{
    /// <summary>
    /// Realce no modelo por <c>HighlightSet</c> (a cor é do conjunto, não do item). É cosmético:
    /// quem chama decide se loga a falha; <see cref="Delete"/> e <see cref="Redraw"/> nunca lançam,
    /// porque o documento pode já ter fechado ou o realce já ter sumido.
    /// </summary>
    public static class SeHighlight
    {
        /// <summary>COLORREF (0x00BBGGRR), o formato de <c>HighlightSet.Color</c>.</summary>
        public static int Rgb(int r, int g, int b) => r | (g << 8) | (b << 16);

        public static readonly int Hover = Rgb(255, 235, 110);     // amarelo: passar o mouse
        public static readonly int Picked = Rgb(255, 128, 0);      // laranja: já escolhido

        /// <summary>
        /// Conjunto novo com a cor e os itens (item recusado fica de fora); null se não houver item.
        /// Lança se o documento não deixar criar o conjunto.
        /// </summary>
        public static object Create(object doc, int color, IEnumerable<object> items)
        {
            if (doc == null || items == null) return null;
            List<object> list = items.Where(o => o != null).ToList();
            if (list.Count == 0) return null;
            dynamic hs = ((dynamic)doc).HighlightSets.Add();
            hs.Color = color;
            foreach (object o in list) { try { hs.AddItem(o); } catch { } }
            hs.Draw();
            return (object)hs;
        }

        /// <summary>
        /// Põe <paramref name="item"/> em <paramref name="set"/> (cria o conjunto na 1ª vez).
        /// <paramref name="append"/> false troca o conteúdo (realce de "passar o mouse"); true acumula
        /// (mantém visível o que já foi marcado). Lança se o SE recusar.
        /// </summary>
        public static void Add(object doc, ref object set, int color, object item, bool append = true)
        {
            if (doc == null || item == null) return;
            if (set == null) set = ((dynamic)doc).HighlightSets.Add();
            dynamic hs = set;
            if (!append) hs.RemoveAll();
            hs.Color = color;
            hs.AddItem(item);
            hs.Draw();
        }

        /// <summary>Redesenha (o conjunto volta à cor dele depois de outro realce por cima).</summary>
        public static void Redraw(object set)
        {
            if (set == null) return;
            try { ((dynamic)set).Draw(); } catch { }
        }

        /// <summary>Apaga o realce e zera a referência.</summary>
        public static void Delete(ref object set)
        {
            object s = set;
            set = null;
            if (s == null) return;
            try
            {
                dynamic hs = s;
                hs.RemoveAll();
                hs.Draw();
                hs.Delete();
            }
            catch { /* documento já fechado ou realce já sumiu */ }
        }
    }
}
