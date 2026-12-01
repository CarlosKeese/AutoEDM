using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AutoEDM.WireCam.Iso
{
    /// <summary>
    /// Lê um ISO de fio no formato da CUT 20 (docs/PLANO_WEDM_CAM.md, seção 2). É estrito: o que não
    /// está previsto no formato dá <see cref="FormatException"/> com o número da linha, em vez de ser
    /// ignorado. Um programa da máquina mal entendido é pior do que um programa recusado.
    /// </summary>
    public static class IsoReader
    {
        public static IsoProgram ReadFile(string path, Encoding encoding)
        {
            return Parse(File.ReadAllText(path, encoding));
        }

        public static IsoProgram Parse(string text)
        {
            var program = new IsoProgram();
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int count = lines.Length;
            if (count > 0 && lines[count - 1].Length == 0)
                count--; // o último fim de linha não abre uma linha nova

            for (int i = 0; i < count; i++)
            {
                var line = ParseLine(lines[i], i + 1);
                line.SourceLine = i + 1;
                program.Lines.Add(line);
            }
            return program;
        }

        static IsoLine ParseLine(string raw, int lineNo)
        {
            string s = raw.Trim();
            if (s.Length == 0)
                return new IsoBlankLine();

            if (!s.EndsWith(";", StringComparison.Ordinal))
                throw Error(lineNo, "a linha não termina em ';'", raw);
            s = s.Substring(0, s.Length - 1).TrimEnd();

            // ( ... ) sozinho na linha
            if (s.StartsWith("(", StringComparison.Ordinal))
            {
                if (!s.EndsWith(")", StringComparison.Ordinal) || s.IndexOf(')') != s.Length - 1)
                    throw Error(lineNo, "comentário sem ')' no fim", raw);
                return new IsoCommentLine { Text = s.Substring(1, s.Length - 2) };
            }

            // H001=0.
            int eq = s.IndexOf('=');
            if (eq > 0)
            {
                string left = s.Substring(0, eq).Trim(), right = s.Substring(eq + 1).Trim();
                int index;
                double value;
                if (left.Length < 2 || !char.IsLetter(left[0]) ||
                    !int.TryParse(left.Substring(1), System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out index) ||
                    !IsoNumber.TryParse(right, out value))
                    throw Error(lineNo, "atribuição de registrador fora do formato 'H001=0.'", raw);
                return new IsoRegisterLine { Address = char.ToUpperInvariant(left[0]), Index = index, Value = value };
            }

            return ParseBlock(s, lineNo, raw);
        }

        /// <summary>Palavras de um bloco sem o ';' ("G21 G90", "( USINAGEM 0002 )"), para as linhas fixas do perfil.</summary>
        public static IsoBlock ParseBlockText(string text)
        {
            return ParseBlock(text.Trim(), 0, text);
        }

        static IsoBlock ParseBlock(string s, int lineNo, string raw)
        {
            var block = new IsoBlock();
            List<IsoWord> current = block.Words;
            bool first = true;
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }

                if (block.Comment != null)
                    throw Error(lineNo, "há conteúdo depois do comentário do bloco", raw);

                if (c == '(')
                {
                    int close = s.IndexOf(')', i + 1);
                    if (close < 0)
                        throw Error(lineNo, "comentário sem ')'", raw);
                    block.Comment = s.Substring(i + 1, close - i - 1);
                    i = close + 1;
                    continue;
                }

                if (c == ':')
                {
                    if (block.UpperWords != null)
                        throw Error(lineNo, "mais de um ':' no bloco", raw);
                    block.UpperWords = new List<IsoWord>();
                    current = block.UpperWords;
                    i++;
                    continue;
                }

                if (!char.IsLetter(c))
                    throw Error(lineNo, "caractere inesperado '" + c + "'", raw);

                int start = ++i;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == '-' || s[i] == '+'))
                    i++;
                string number = s.Substring(start, i - start);
                double value;
                if (number.Length == 0 || !IsoNumber.TryParse(number, out value))
                    throw Error(lineNo, "palavra '" + c + number + "' sem número válido", raw);

                char address = char.ToUpperInvariant(c);
                if (first && address == 'N' && current == block.Words)
                    block.Number = (int)value;
                else
                    current.Add(new IsoWord(address, value));
                first = false;
            }

            if (block.UpperWords != null && block.UpperWords.Count == 0)
                throw Error(lineNo, "plano de cima vazio depois do ':'", raw);
            return block;
        }

        static FormatException Error(int lineNo, string what, string raw)
        {
            return new FormatException("ISO, linha " + lineNo + ": " + what + ": " + raw.Trim());
        }
    }
}
