using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutoEDM.Config
{
    /// <summary>
    /// Os caminhos que dependem de onde a ferramentaria mora (Carlos, 2026-12-09): a raiz da rede
    /// (<see cref="AutoEdmConfig.ToolroomFolder"/>), com a biblioteca e os padrões por caminho RELATIVO a ela, e a
    /// pasta de processo do molde (<see cref="AutoEdmConfig.ProcessFolderName"/>). Antes eram constantes com o
    /// W: e o \\servidor02 no código: em outro computador nada achava a biblioteca.
    /// </summary>
    public static class ToolroomPaths
    {
        /// <summary>O compartilhamento da casa (o W: mapeado aponta para ele).</summary>
        public const string DefaultRoot = @"\\servidor02\ferramentaria$";
        public const string DefaultProcessFolderName = "02 - PROCESSO";

        /// <summary>Templates PanFlight, relativos à raiz.</summary>
        public const string TemplatesRelative = @"01 - Biblioteca\Padrões\Preferences\Templates\PanFlight";
        /// <summary>A biblioteca de componentes e padrões, relativa à raiz.</summary>
        public const string LibraryRelative = @"01 - Biblioteca";
        /// <summary>Os porta-moldes de projeto (o quadro 7160), relativos à raiz.</summary>
        public const string MoldBasesRelative = @"09 - Projetos\Projetos Atuais\01 - PORTA MOLDES";

        private static string _root, _processFolderName;

        /// <summary>Raiz da ferramentaria do config.json, lida uma vez. Vazia = sem biblioteca da casa.</summary>
        public static string Root
        {
            get => _root ?? (_root = AutoEdmConfig.LoadOrCreateDefault().ToolroomFolder ?? "");
            set => _root = value;
        }

        /// <summary>Nome da pasta de processo do config.json, lido uma vez.</summary>
        public static string ProcessFolderName
        {
            get
            {
                if (_processFolderName != null) return _processFolderName;
                string n = AutoEdmConfig.LoadOrCreateDefault().ProcessFolderName;
                return _processFolderName = string.IsNullOrWhiteSpace(n) ? DefaultProcessFolderName : n.Trim();
            }
            set => _processFolderName = value;
        }

        /// <summary><paramref name="root"/>\<paramref name="relative"/>; null se a raiz estiver vazia.</summary>
        public static string Combine(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(root)) return null;
            return string.IsNullOrEmpty(relative) ? root.Trim() : Path.Combine(root.Trim(), relative);
        }

        /// <summary>Um caminho dentro da raiz configurada; null se ela estiver vazia.</summary>
        public static string InRoot(string relative) => Combine(Root, relative);

        /// <summary>
        /// O nome bate com o da pasta de processo? Caixa e espaços em volta do hífen não importam
        /// ("02-processo" = "02 - PROCESSO").
        /// </summary>
        public static bool IsProcessFolder(string folderName, string expected = null)
        {
            if (string.IsNullOrWhiteSpace(folderName)) return false;
            return string.Equals(Normalize(folderName), Normalize(expected ?? ProcessFolderName), StringComparison.OrdinalIgnoreCase);
        }

        private static string Normalize(string s) =>
            Regex.Replace(Regex.Replace(s.Trim(), @"\s*-\s*", "-"), @"\s+", " ").ToUpperInvariant();

        /// <summary>
        /// A primeira pasta de processo que aparece subindo a partir de <paramref name="startFolder"/> (a peça pode
        /// estar na raiz do molde ou numa subpasta dele). Null = nenhuma.
        /// </summary>
        public static string FindProcessRoot(string startFolder, string expectedName = null)
        {
            for (var dir = string.IsNullOrEmpty(startFolder) ? null : new DirectoryInfo(startFolder); dir != null; dir = dir.Parent)
            {
                DirectoryInfo[] subs;
                try { subs = dir.GetDirectories(); }
                catch { continue; }   // sem permissão de listar: tenta o de cima
                DirectoryInfo hit = subs.FirstOrDefault(d => IsProcessFolder(d.Name, expectedName));
                if (hit != null) return hit.FullName;
            }
            return null;
        }

        /// <summary>Onde criar a pasta de processo quando ela não existe: ao lado da peça.</summary>
        public static string SuggestProcessRoot(string partPath, string expectedName = null) =>
            string.IsNullOrWhiteSpace(partPath) ? null
                : Path.Combine(Path.GetDirectoryName(partPath) ?? "", expectedName ?? ProcessFolderName);

        /// <summary>
        /// A pasta de processo dentro da pasta que o usuário escolheu: a própria, se o nome já for o da pasta de
        /// processo; senão a subpasta com esse nome.
        /// </summary>
        public static string ProcessRootIn(string chosenFolder, string expectedName = null)
        {
            if (string.IsNullOrWhiteSpace(chosenFolder)) return null;
            string name = Path.GetFileName(chosenFolder.TrimEnd('\\', '/'));
            return IsProcessFolder(name, expectedName) ? chosenFolder : Path.Combine(chosenFolder, expectedName ?? ProcessFolderName);
        }
    }
}
