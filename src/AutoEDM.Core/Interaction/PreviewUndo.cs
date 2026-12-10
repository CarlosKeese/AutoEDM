using System;
using System.Collections.Generic;
using AutoEDM.Diagnostics;

namespace AutoEDM.Interaction
{
    /// <summary>
    /// Prévia que se desfaz de verdade. Antes de modelar, anota o histórico de desfazer e os nomes
    /// do PathFinder; depois, tira o que a prévia criou:
    /// <list type="number">
    /// <item><c>Undo(n)</c>, com n = passos que a prévia deixou no histórico (síncrono = 3 por feature),
    /// só se o histórico estiver exatamente onde a prévia o deixou;</item>
    /// <item>plano B (<see cref="PreviewFeatures"/>): apagar as features novas pelo nome, quando o
    /// histórico não registrou nada (peça em contexto) ou quando sobrou algo depois do Undo (um esboço
    /// apagado no meio da modelagem pode zerar o histórico).</item>
    /// </list>
    /// Nunca apaga nada se o PathFinder não for o de antes + o que a prévia criou.
    /// </summary>
    public sealed class PreviewUndo
    {
        private int _before;
        private int _steps;
        private List<string> _featuresBefore;

        private PreviewUndo() { }

        /// <summary>Foto do documento antes da prévia. Null se nem o histórico nem o PathFinder são legíveis.</summary>
        public static PreviewUndo Begin(object doc)
        {
            var p = new PreviewUndo { _before = SeDocument.UndoCount(doc), _featuresBefore = PreviewFeatures.Names(doc) };
            if (p._before < 0 && p._featuresBefore == null)
            {
                Log.Warn("[prévia] nem o histórico de desfazer nem as features da peça são legíveis — prévia sem volta.");
                return null;
            }
            return p;
        }

        /// <summary>Chamar logo depois de modelar: mede os passos que a prévia deixou no histórico.</summary>
        public void Finish(object doc)
        {
            _steps = _before < 0 ? 0 : SeDocument.UndoCount(doc) - _before;
            Log.Info($"[prévia] histórico {_before} → {_before + _steps} ({_steps} passo(s)).");
        }

        /// <summary>
        /// Tira a prévia. False com <paramref name="problem"/> preenchido se não deu (nada do usuário é apagado).
        /// </summary>
        public bool Revert(object doc, out string problem)
        {
            problem = null;
            var sw = System.Diagnostics.Stopwatch.StartNew();

            if (_steps > 0)
            {
                int now = SeDocument.UndoCount(doc);
                if (now != _before + _steps)
                {
                    problem = $"a peça mudou depois da prévia (histórico em {now}; a prévia deixou {_before + _steps})";
                    return false;
                }
                try { SeDocument.Undo(doc, _steps); }
                catch (Exception e)
                {
                    problem = "o Undo foi recusado: " + e.GetBaseException().Message;
                    return false;
                }
                Log.Info($"[prévia] Undo({_steps}) em {sw.ElapsedMilliseconds} ms.");
            }

            // Confere pelo PathFinder (e é o plano B quando o histórico não registrou nada).
            if (_featuresBefore == null)
            {
                if (_steps > 0) return true;   // Undo feito; sem lista para conferir
                problem = "o histórico não registrou a prévia e as features da peça não são legíveis";
                return false;
            }
            List<string> now2 = PreviewFeatures.Names(doc);
            List<string> left = PreviewFeatures.Added(_featuresBefore, now2);
            if (left.Count == 0) return true;

            if (_steps > 0)
                Log.Warn($"[prévia] depois do Undo({_steps}) sobrou no PathFinder: {string.Join(", ", left)} — apagando pelo nome.");
            if (!PreviewFeatures.DeleteCreated(doc, _featuresBefore, left, out List<string> stuck, out string refused))
            {
                problem = refused + " — sobrou: " + string.Join(", ", left);
                return false;
            }
            if (stuck.Count > 0)
            {
                problem = "não saiu do PathFinder: " + string.Join(", ", stuck);
                return false;
            }
            Log.Info($"[prévia] {left.Count} feature(s) apagada(s) pelo nome em {sw.ElapsedMilliseconds} ms.");
            return true;
        }
    }
}
