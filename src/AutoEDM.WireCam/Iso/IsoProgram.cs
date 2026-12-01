using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AutoEDM.WireCam.Iso
{
    /// <summary>Um programa ISO de fio, linha a linha, como está no arquivo (sem interpretar o movimento).</summary>
    public sealed class IsoProgram
    {
        public List<IsoLine> Lines { get; } = new List<IsoLine>();

        public IEnumerable<IsoBlock> Blocks { get { return Lines.OfType<IsoBlock>(); } }
    }

    public abstract class IsoLine
    {
        /// <summary>Linha no arquivo, a partir de 1 (0 quando o programa foi gerado, não lido).</summary>
        public int SourceLine { get; set; }
    }

    /// <summary>"H001=0.;": valor de um registrador (o offset da passada, preenchido na máquina).</summary>
    public sealed class IsoRegisterLine : IsoLine
    {
        public char Address { get; set; } = 'H';
        public int Index { get; set; }
        public double Value { get; set; }
    }

    /// <summary>"( ... );": linha só de comentário. <see cref="Text"/> é o miolo exato entre os parênteses.</summary>
    public sealed class IsoCommentLine : IsoLine
    {
        public string Text { get; set; }
    }

    /// <summary>Linha vazia (preservada para a reescrita sair igual).</summary>
    public sealed class IsoBlankLine : IsoLine
    {
    }

    /// <summary>
    /// "N0007 G01 X-0.4714 Y1.3333 : G01 X-0.4943 Y3.26 ;": um bloco. <see cref="Words"/> é o plano principal
    /// (base); <see cref="UpperWords"/> o plano de cima, ou null quando o bloco não tem ':'.
    /// </summary>
    public sealed class IsoBlock : IsoLine
    {
        public int? Number { get; set; }
        public List<IsoWord> Words { get; } = new List<IsoWord>();
        public List<IsoWord> UpperWords { get; set; }

        /// <summary>Comentário no fim do bloco ("N0003 ( USINAGEM 0002 )"), ou null.</summary>
        public string Comment { get; set; }

        public bool HasUpper { get { return UpperWords != null; } }

        /// <summary>Primeira palavra com o endereço, no plano principal.</summary>
        public IsoWord Find(char address)
        {
            return Words.FirstOrDefault(w => w.Address == address);
        }

        /// <summary>Tem a palavra exata (ex.: G02, M00) no plano principal?</summary>
        public bool Has(char address, int code)
        {
            return Words.Any(w => w.Address == address && w.IsCode(code));
        }
    }

    /// <summary>Endereço + valor: G02, X-0.4714, C001.</summary>
    public struct IsoWord
    {
        public IsoWord(char address, double value)
        {
            Address = char.ToUpperInvariant(address);
            Value = value;
        }

        public char Address { get; }
        public double Value { get; }

        public bool IsCode(int code)
        {
            return Value == code;
        }

        public override string ToString()
        {
            return Address + Value.ToString("0.####", CultureInfo.InvariantCulture);
        }
    }
}
