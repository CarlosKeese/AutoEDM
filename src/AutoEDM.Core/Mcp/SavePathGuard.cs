using System;
using System.IO;

namespace AutoEDM.Mcp
{
    /// <summary>
    /// Trava do caminho de gravação no <c>se_com_chamar</c>. Um <c>SaveAs</c> para uma pasta que não
    /// existe abre na SE o aviso modal "Caminho não encontrado" e a ponte só volta no timeout (300 s),
    /// com o CAD parado até alguém clicar OK (visto em 2026-11-30, PLANO_TESTE_MCP B7). Aqui o
    /// caminho é conferido antes: completo, nome válido e pasta existente.
    /// </summary>
    public static class SavePathGuard
    {
        /// <summary>Membros cujo 1º argumento é o arquivo de destino (SaveAs, SaveAsFlatDXFEx, SaveCopyAs…).</summary>
        public static bool IsSaveToPath(string member) =>
            !string.IsNullOrEmpty(member)
            && (member.StartsWith("SaveAs", StringComparison.OrdinalIgnoreCase)
                || member.StartsWith("SaveCopyAs", StringComparison.OrdinalIgnoreCase));

        /// <summary>Recusa (texto "RECUSADO: …") ou null se o destino serve.</summary>
        public static string Check(string member, object[] args, Func<string, bool> directoryExists = null)
        {
            if (!IsSaveToPath(member) || args == null || args.Length == 0 || !(args[0] is string path)) return null;
            directoryExists = directoryExists ?? Directory.Exists;

            if (string.IsNullOrWhiteSpace(path))
                return $"RECUSADO: '{member}' sem arquivo de destino.";
            if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                return $"RECUSADO: o caminho tem caractere inválido: {path}";
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return $"RECUSADO: o nome do arquivo é inválido: {path}";
            if (!Path.IsPathRooted(path))
                return $"RECUSADO: passe o caminho COMPLETO do arquivo (ex.: C:\\pasta\\peca.par), não '{path}'.";
            string dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir) || !directoryExists(dir))
                return $"RECUSADO: a pasta não existe: {dir}. A SE abriria o aviso modal \"Caminho não encontrado\" " +
                       "e ficaria parada até alguém clicar OK. Crie a pasta antes.";
            return null;
        }
    }
}
