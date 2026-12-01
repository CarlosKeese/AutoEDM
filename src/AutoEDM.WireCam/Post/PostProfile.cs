using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AutoEDM.WireCam.Post
{
    /// <summary>
    /// Perfil de pós-processamento de uma máquina de fio: como o ISO é escrito. É dado (JSON),
    /// não código, para que a cópia real da máquina fique fora do repositório público.
    /// O modelo versionado é Profiles/cut20-pitagoras.json (formato lido de um programa do
    /// Pitágoras para a CUT 20).
    /// </summary>
    public sealed class PostProfile
    {
        public string Name { get; set; }

        /// <summary>Nome da codificação do arquivo. O controle recebe texto de 8 bits; o Pitágoras grava "Peça" com ç em 1 byte.</summary>
        public string Encoding { get; set; } = "iso-8859-1";

        public string LineEnding { get; set; } = "\r\n";

        /// <summary>Fim de um bloco que termina em palavra: "G01 X1. Y2. ;".</summary>
        public string BlockEnd { get; set; } = " ;";

        /// <summary>Fim de um bloco que termina em comentário: "N0003 ( USINAGEM 0002 );".</summary>
        public string BlockEndAfterComment { get; set; } = ";";

        /// <summary>Fim de uma linha só de comentário: "( ... );".</summary>
        public string CommentLineEnd { get; set; } = ";";

        /// <summary>Fim de uma linha de registrador: "H001=0.;".</summary>
        public string RegisterLineEnd { get; set; } = ";";

        /// <summary>Entre o plano principal (base) e o plano de cima no mesmo bloco.</summary>
        public string PlaneSeparator { get; set; } = " : ";

        /// <summary>Casas decimais das coordenadas; zeros à direita somem e inteiro sai com ponto ("2.").</summary>
        public int Decimals { get; set; } = 4;

        /// <summary>Endereços inteiros e quantos dígitos levam: N0001, G01, M00, C001, H001.</summary>
        public Dictionary<string, int> IntegerDigits { get; set; } = new Dictionary<string, int>();

        /// <summary>Estrutura do programa em volta das passadas (cabeçalho, prólogo, epílogo).</summary>
        public ProgramFormat Program { get; set; }

        /// <summary>Padrões de corte (entrada, ponte, passadas) que a peça pode sobrescrever.</summary>
        public AutoEDM.WireCam.Toolpath.CutParameters Cut { get; set; }

        public const string DefaultResource = "AutoEDM.WireCam.Profiles.cut20-pitagoras.json";

        static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        };

        /// <summary>O perfil da CUT 20 que vem embutido (formato do Pitágoras).</summary>
        public static PostProfile Cut20Pitagoras()
        {
            var asm = typeof(PostProfile).Assembly;
            using (var s = asm.GetManifestResourceStream(DefaultResource))
            {
                if (s == null)
                    throw new InvalidOperationException("Perfil embutido não encontrado: " + DefaultResource);
                using (var r = new StreamReader(s, System.Text.Encoding.UTF8))
                    return Parse(r.ReadToEnd());
            }
        }

        public static PostProfile Load(string path)
        {
            return Parse(File.ReadAllText(path, System.Text.Encoding.UTF8));
        }

        public static PostProfile Parse(string json)
        {
            var p = JsonSerializer.Deserialize<PostProfile>(json, Options);
            if (p == null)
                throw new FormatException("Perfil de pós vazio.");
            if (p.Decimals < 0 || p.Decimals > 6)
                throw new FormatException("Perfil de pós: Decimals fora de 0..6 (" + p.Decimals + ").");
            if (p.IntegerDigits == null)
                p.IntegerDigits = new Dictionary<string, int>();
            // as chaves são letras de endereço; normaliza para maiúscula
            var norm = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in p.IntegerDigits)
                norm[kv.Key.ToUpperInvariant()] = kv.Value;
            p.IntegerDigits = norm;
            return p;
        }

        public Encoding GetEncoding()
        {
            return System.Text.Encoding.GetEncoding(Encoding);
        }

        /// <summary>Dígitos do endereço inteiro, ou -1 se o endereço é decimal (coordenada).</summary>
        public int DigitsOf(char address)
        {
            int d;
            return IntegerDigits.TryGetValue(char.ToUpperInvariant(address).ToString(), out d) ? d : -1;
        }
    }
}
