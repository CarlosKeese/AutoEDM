using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using AutoEDM.Mold;

namespace AutoEDM.AddIn.UI
{
    /// <summary>
    /// A escolha do botão "Novo plano EDM" (Carlos, 2026-12-08): qual lado da peça fica para cima (±X/±Y/±Z,
    /// +Z marcado, ou a normal da face plana selecionada) e para onde a montagem vai. Se ela já existe, a
    /// janela avisa que só vai abri-la.
    /// </summary>
    public sealed class EdmPlanForm : Form
    {
        private readonly RadioButton[] _options = new RadioButton[EdmPlanBuilder.All.Length];

        public EdmUp Up
        {
            get
            {
                for (int i = 0; i < _options.Length; i++) if (_options[i].Checked) return EdmPlanBuilder.All[i];
                return EdmUp.PlusZ;
            }
        }

        public EdmPlanForm(EdmPlan plan, bool unsaved, EdmUp suggested, bool fromSelection)
        {
            Text = "AutoEDM — Novo plano EDM";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(520, 290);

            string head = "Peça: " + Path.GetFileName(plan.SourcePath) + Environment.NewLine +
                          "Montagem: " + plan.AssemblyPath;
            Controls.Add(new Label { Left = 12, Top = 10, Width = 496, Height = 52, Text = head });

            if (plan.AssemblyExists)
            {
                Controls.Add(new Label
                {
                    Left = 12, Top = 66, Width = 496, Height = 40, ForeColor = Color.DarkRed,
                    Text = "Esta montagem JÁ EXISTE: ela será só aberta, sem mudar nada.",
                });
            }
            else
            {
                Controls.Add(new Label
                {
                    Left = 12, Top = 66, Width = 496, Height = 40,
                    Text = "Lado da peça que fica para cima (topo no plano XY, Z = 0, origem no centro do bloco):" +
                           (fromSelection ? Environment.NewLine + "marcado pela face selecionada." : ""),
                });
                for (int i = 0; i < _options.Length; i++)
                {
                    EdmUp up = EdmPlanBuilder.All[i];
                    // duas colunas: +Z −Z / +X −X / +Y −Y
                    var rb = new RadioButton
                    {
                        Left = 40 + (i % 2) * 120, Top = 112 + (i / 2) * 28, Width = 110,
                        Text = EdmPlanBuilder.Label(up), Checked = up == suggested,
                    };
                    Controls.Add(rb);
                    _options[i] = rb;
                }
                Controls.Add(new Label
                {
                    Left = 12, Top = 200, Width = 496, Height = 36, ForeColor = SystemColors.GrayText,
                    Text = "Cria a pasta com a subpasta \"" + EdmPlanBuilder.ElectrodesFolderName + "\", a montagem com a peça aterrada, e salva." +
                           (unsaved ? Environment.NewLine + "A peça tem alterações NÃO salvas: a montagem usa o arquivo." : ""),
                });
            }
            for (int i = 0; i < _options.Length; i++)
                if (_options[i] == null) _options[i] = new RadioButton { Checked = EdmPlanBuilder.All[i] == suggested };

            var ok = new Button { Text = plan.AssemblyExists ? "Abrir" : "Criar", Left = 332, Top = 252, Width = 85, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancelar", Left = 423, Top = 252, Width = 85, DialogResult = DialogResult.Cancel };
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
