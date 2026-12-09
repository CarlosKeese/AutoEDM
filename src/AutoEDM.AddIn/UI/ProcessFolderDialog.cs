using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using AutoEDM.Config;

namespace AutoEDM.AddIn.UI
{
    /// <summary>
    /// A pasta de processo não existe acima da peça (Carlos, 2026-12-09: outro computador, ou projeto que não segue a
    /// estrutura do molde): mostra onde ela vai nascer — ao lado da peça — e deixa escolher outra. Nada é criado
    /// aqui; a pasta nasce quando o comando gravar o primeiro arquivo.
    /// </summary>
    public static class ProcessFolderDialog
    {
        /// <summary>A pasta de processo a usar, ou null se o usuário cancelou.</summary>
        public static string Ask(string title, string partPath)
        {
            string name = ToolroomPaths.ProcessFolderName;
            using (var form = new Form
            {
                Text = title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterScreen,
                MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false,
                ClientSize = new Size(560, 172),
                Font = new Font("Segoe UI", 9F),
            })
            {
                var info = new Label
                {
                    Left = 12, Top = 10, Width = 536, Height = 52,
                    Text = $"Não achei a pasta \"{name}\" subindo a partir da pasta da peça:" + Environment.NewLine +
                           Path.GetDirectoryName(partPath) + Environment.NewLine + "Ela vai ser criada em:",
                };
                var path = new TextBox { Left = 12, Top = 66, Width = 446, Text = ToolroomPaths.SuggestProcessRoot(partPath) };
                var browse = new Button { Text = "Escolher…", Left = 464, Top = 64, Width = 84 };
                var hint = new Label
                {
                    Left = 12, Top = 96, Width = 536, Height = 34, ForeColor = Color.DimGray,
                    Text = $"Escolha a pasta do molde: a \"{name}\" nasce dentro dela (o nome vem de \"ProcessFolderName\" " +
                           "no config.json). Nada é criado antes de o comando gravar.",
                };
                var ok = new Button { Text = "Usar esta pasta", Left = 342, Top = 136, Width = 110, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Cancelar", Left = 458, Top = 136, Width = 90, DialogResult = DialogResult.Cancel };

                browse.Click += (s, e) =>
                {
                    using (var fb = new FolderBrowserDialog
                    {
                        Description = $"Pasta do molde (a \"{name}\" é criada dentro dela)",
                        SelectedPath = Path.GetDirectoryName(partPath) ?? "",
                    })
                    {
                        if (fb.ShowDialog(form) == DialogResult.OK) path.Text = ToolroomPaths.ProcessRootIn(fb.SelectedPath);
                    }
                };
                path.TextChanged += (s, e) => ok.Enabled = IsUsable(path.Text);

                form.Controls.AddRange(new Control[] { info, path, browse, hint, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                if (form.ShowDialog() != DialogResult.OK || !IsUsable(path.Text)) return null;
                return path.Text.Trim();
            }
        }

        private static bool IsUsable(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) return false;
            try { return Path.IsPathRooted(folder.Trim()) && folder.IndexOfAny(Path.GetInvalidPathChars()) < 0; }
            catch { return false; }
        }
    }
}
