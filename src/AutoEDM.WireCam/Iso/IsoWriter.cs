using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AutoEDM.WireCam.Post;

namespace AutoEDM.WireCam.Iso
{
    /// <summary>Escreve um <see cref="IsoProgram"/> no formato do <see cref="PostProfile"/>.</summary>
    public static class IsoWriter
    {
        public static string Write(IsoProgram program, PostProfile profile)
        {
            var sb = new StringBuilder();
            foreach (var line in program.Lines)
                sb.Append(FormatLine(line, profile)).Append(profile.LineEnding);
            return sb.ToString();
        }

        public static void WriteFile(IsoProgram program, PostProfile profile, string path)
        {
            File.WriteAllBytes(path, ToBytes(program, profile));
        }

        /// <summary>
        /// Bytes como vão para a máquina. Caractere que a codificação não tem vira '?' — só pode
        /// aparecer em comentário, e é melhor do que um byte que o controle não espera.
        /// </summary>
        public static byte[] ToBytes(IsoProgram program, PostProfile profile)
        {
            var enc = Encoding.GetEncoding(profile.Encoding, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback);
            return enc.GetBytes(Write(program, profile));
        }

        public static string FormatLine(IsoLine line, PostProfile profile)
        {
            var reg = line as IsoRegisterLine;
            if (reg != null)
                return reg.Address + Integer(reg.Address, reg.Index, profile) + "=" +
                       IsoNumber.FormatDecimal(reg.Value, profile.Decimals) + profile.RegisterLineEnd;

            var comment = line as IsoCommentLine;
            if (comment != null)
                return "(" + comment.Text + ")" + profile.CommentLineEnd;

            if (line is IsoBlankLine)
                return "";

            var block = line as IsoBlock;
            if (block != null)
                return FormatBlock(block, profile);

            throw new ArgumentException("Tipo de linha desconhecido: " + line.GetType().Name);
        }

        static string FormatBlock(IsoBlock block, PostProfile profile)
        {
            var parts = new List<string>();
            if (block.Number.HasValue)
                parts.Add("N" + Integer('N', block.Number.Value, profile));
            AddWords(parts, block.Words, profile);

            string text = string.Join(" ", parts);
            if (block.HasUpper)
            {
                var upper = new List<string>();
                AddWords(upper, block.UpperWords, profile);
                text += profile.PlaneSeparator + string.Join(" ", upper);
            }

            if (block.Comment != null)
                return (text.Length > 0 ? text + " " : "") + "(" + block.Comment + ")" + profile.BlockEndAfterComment;
            return text + profile.BlockEnd;
        }

        static void AddWords(List<string> parts, List<IsoWord> words, PostProfile profile)
        {
            foreach (var w in words)
                parts.Add(FormatWord(w, profile));
        }

        public static string FormatWord(IsoWord word, PostProfile profile)
        {
            int digits = profile.DigitsOf(word.Address);
            if (digits < 0)
                return word.Address + IsoNumber.FormatDecimal(word.Value, profile.Decimals);
            if (word.Value != Math.Floor(word.Value))
                throw new ArgumentException("Endereço inteiro com valor fracionário: " + word);
            return word.Address + IsoNumber.FormatInteger((int)word.Value, digits);
        }

        static string Integer(char address, int value, PostProfile profile)
        {
            int digits = profile.DigitsOf(address);
            return IsoNumber.FormatInteger(value, digits < 0 ? 1 : digits);
        }
    }
}
