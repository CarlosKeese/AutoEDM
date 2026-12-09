using System.Drawing;
using System.Windows.Forms;
using AutoEDM.Mold.PocketClose;

namespace AutoEDM.AddIn.UI
{
    /// <summary>
    /// Ø do furo de passagem do fio no "Fechar alojamento" (Carlos, 2026-12-09: "geralmente o processista digita o
    /// valor desejado", pela profundidade e pelo material). Lembra o último valor na sessão do SE.
    /// </summary>
    public static class WireHoleDialog
    {
        private static decimal _last = 4m;

        /// <summary>O Ø em mm, ou null se o usuário cancelou.</summary>
        public static double? Ask(int pockets)
        {
            using (var form = new Form
            {
                Text = "AutoEDM — Fechar alojamento",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterScreen,
                MinimizeBox = false, MaximizeBox = false,
                ClientSize = new Size(320, 110),
                Font = new Font("Segoe UI", 9F),
            })
            {
                var label = new Label { Text = "Ø do furo do fio (mm):", Left = 14, Top = 20, AutoSize = true };
                var dia = new NumericUpDown
                {
                    Left = 170, Top = 17, Width = 70, Minimum = (decimal)PocketClosePlanner.MinWireHoleMm, Maximum = (decimal)PocketClosePlanner.MaxWireHoleMm,
                    DecimalPlaces = 2, Increment = 0.5m, Value = _last,
                };
                var hint = new Label
                {
                    Text = $"{pockets} alojamento(s); furo passante no centro de cada um.",
                    Left = 14, Top = 46, AutoSize = true, ForeColor = Color.DimGray,
                };
                var ok = new Button { Text = "Fechar", DialogResult = DialogResult.OK, Left = 140, Top = 74, Width = 80 };
                var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Left = 226, Top = 74, Width = 80 };
                form.Controls.AddRange(new Control[] { label, dia, hint, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                if (form.ShowDialog() != DialogResult.OK) return null;
                _last = dia.Value;
                return (double)dia.Value;
            }
        }
    }
}
