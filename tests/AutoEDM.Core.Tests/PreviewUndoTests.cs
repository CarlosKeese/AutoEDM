using System;
using System.Collections.Generic;
using System.Linq;
using AutoEDM.Interaction;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// PreviewUndo (preview do Criar Base): Undo(n) pelo histórico, plano B apagar pelo nome,
    /// e nunca apagar o que o usuário fez. A peça é um objeto .NET falso — o código usa
    /// <c>dynamic</c>, que liga em objeto comum igual liga em COM.
    /// </summary>
    public class PreviewUndoTests
    {
        [Fact]
        public void Undo_pelo_historico_volta_ao_pathfinder_de_antes()
        {
            var doc = new FakePart("Bloco base");
            var undo = PreviewUndo.Begin(doc);
            doc.AddFeature("Protrusão 1", steps: 3);
            doc.AddFeature("Furo 1", steps: 3);
            undo.Finish(doc);

            Assert.True(undo.Revert(doc, out string problem), problem);
            Assert.Equal(new[] { "Bloco base" }, doc.Names);
            Assert.Equal(1, doc.UndoCalls);
            Assert.Equal(0, doc.Deletes);
        }

        [Fact]
        public void Historico_zerado_cai_no_plano_B_e_apaga_pelo_nome()
        {
            var doc = new FakePart("Bloco base") { RecordsUndo = false };   // peça em contexto: histórico 0
            var undo = PreviewUndo.Begin(doc);
            doc.AddFeature("Protrusão 1", steps: 3);
            doc.AddFeature("Furo 1", steps: 3);
            undo.Finish(doc);

            Assert.True(undo.Revert(doc, out string problem), problem);
            Assert.Equal(new[] { "Bloco base" }, doc.Names);
            Assert.Equal(0, doc.UndoCalls);
            Assert.Equal(2, doc.Deletes);
        }

        [Fact]
        public void Historico_zerado_no_meio_o_que_sobra_do_undo_sai_pelo_nome()
        {
            var doc = new FakePart("Bloco base");
            doc.Stack = 4;
            var undo = PreviewUndo.Begin(doc);
            doc.AddFeature("Protrusão 1", steps: 3);
            doc.Stack = 0;                                  // esboço apagado no meio zerou o histórico
            doc.AddFeature("Furo 1", steps: 3);
            doc.AddFeature("Furo 2", steps: 3);
            undo.Finish(doc);                               // 6 − 4 = 2 passos: o Undo não tira tudo

            Assert.True(undo.Revert(doc, out string problem), problem);
            Assert.Equal(new[] { "Bloco base" }, doc.Names);
        }

        [Fact]
        public void Usuario_mexeu_depois_do_preview_nada_e_desfeito()
        {
            var doc = new FakePart("Bloco base");
            var undo = PreviewUndo.Begin(doc);
            doc.AddFeature("Protrusão 1", steps: 3);
            undo.Finish(doc);
            doc.AddFeature("Arredondamento do usuário", steps: 3);

            Assert.False(undo.Revert(doc, out string problem));
            Assert.Contains("mudou", problem);
            Assert.Equal(3, doc.Names.Count);
            Assert.Equal(0, doc.UndoCalls);
        }

        [Fact]
        public void Plano_B_recusa_se_o_usuario_apagou_algo_dele()
        {
            var doc = new FakePart("Bloco base", "Chanfro") { RecordsUndo = false };
            var undo = PreviewUndo.Begin(doc);
            doc.AddFeature("Protrusão 1", steps: 3);
            undo.Finish(doc);
            doc.Remove("Chanfro");

            Assert.False(undo.Revert(doc, out string _));
            Assert.Contains("Protrusão 1", doc.Names);
            Assert.Equal(0, doc.Deletes);
        }

        // ----------------------------------------------------------- peça falsa

        public sealed class FakePart
        {
            private readonly List<FakeFeature> _features = new List<FakeFeature>();
            public bool RecordsUndo = true;
            public int Stack;
            public int UndoCalls;
            public int Deletes;

            public FakePart(params string[] names) { foreach (var n in names) _features.Add(new FakeFeature(this, n)); }

            public List<string> Names => _features.Select(f => f.Name).ToList();
            public FakeCollection DesignEdgebarFeatures => new FakeCollection(_features);
            public int UndoTransactionCount() => Stack;

            public void AddFeature(string name, int steps)
            {
                _features.Add(new FakeFeature(this, name));
                if (RecordsUndo) Stack += steps;
            }

            public void Remove(string name) => _features.RemoveAll(f => f.Name == name);

            public void Undo(int n)
            {
                UndoCalls++;
                if (n > Stack) throw new InvalidOperationException("histórico curto");
                // Tira features do fim enquanto os passos cobrem 3 por feature.
                int removeFeatures = n / 3;
                for (int i = 0; i < removeFeatures && _features.Count > 0; i++) _features.RemoveAt(_features.Count - 1);
                Stack -= n;
            }

            internal void Delete(FakeFeature f) { Deletes++; _features.Remove(f); }
        }

        public sealed class FakeFeature
        {
            private readonly FakePart _owner;
            public FakeFeature(FakePart owner, string name) { _owner = owner; Name = name; }
            public string Name { get; }
            public void Delete() => _owner.Delete(this);
        }

        public sealed class FakeCollection
        {
            private readonly List<FakeFeature> _items;
            public FakeCollection(List<FakeFeature> items) { _items = items.ToList(); }
            public int Count => _items.Count;
            public FakeFeature Item(int i) => _items[i - 1];
        }
    }
}
