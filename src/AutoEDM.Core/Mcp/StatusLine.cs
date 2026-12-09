using System.Text.Encodings.Web;
using AutoEDM.Com;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoEDM.Mcp
{
    /// <summary>
    /// Última linha do <c>se_status</c>, legível por máquina:
    /// <c>estado: {"ponte":"escrita","documento":"Eletrodo1.par","tipo":"peca","ambiente":"sincrono"}</c>.
    /// O mod <c>ponte-autoedm</c> (barra de status do Claude Code) lê esta linha em vez de caçar o texto humano
    /// com expressões regulares, que quebram a cada mudança de redação. Chaves e valores são fixos e sem
    /// acento; o texto humano acima continua igual, porque os modelos leem ele.
    /// </summary>
    public static class StatusLine
    {
        public const string Prefix = "estado: ";

        public const string BridgeWrite = "escrita";
        public const string BridgeRead = "leitura";
        public const string BridgeOff = "desligada";

        private sealed class State
        {
            [JsonPropertyName("ponte")] public string Ponte { get; set; }
            [JsonPropertyName("documento")] public string Documento { get; set; }
            [JsonPropertyName("tipo")] public string Tipo { get; set; }
            [JsonPropertyName("ambiente")] public string Ambiente { get; set; }
        }

        // Nulls ficam no JSON (o leitor conta com as quatro chaves sempre); acento e ç em nome de arquivo saem
        // como estão, não como ç. Aspas e barras invertidas continuam escapadas.
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = false,
        };

        /// <summary>A linha inteira, com o prefixo <c>estado: </c>.</summary>
        public static string Format(string ponte, string documento, string tipo, string ambiente) =>
            Prefix + JsonSerializer.Serialize(new State { Ponte = ponte, Documento = documento, Tipo = tipo, Ambiente = ambiente }, Options);

        /// <summary>Ponte fora do ar: o resto não dá para saber.</summary>
        public static string Disconnected() => Format(BridgeOff, null, null, null);

        public static string Bridge(BridgeMode mode) => mode == BridgeMode.Write ? BridgeWrite : BridgeRead;

        /// <summary><c>Document.Type</c> (<c>DocumentTypeConstants</c>) → tipo sem acento; null se não deu para ler.</summary>
        public static string Kind(int documentType)
        {
            switch (documentType)
            {
                case 1: case 8: return "peca";                       // igPartDocument, igSyncPartDocument
                case 2: return "desenho";                             // igDraftDocument
                case 3: case 10: return "conjunto";                   // igAssemblyDocument, igSyncAssemblyDocument
                case 4: case 9: return "chapa";                       // igSheetMetalDocument, igSyncSheetMetalDocument
                case 6: return "soldagem";                            // igWeldmentDocument
                case 7: return "conjunto-soldado";                    // igWeldmentAssemblyDocument
                case 11: case 12: case 13: return "visualizador";     // igAssembly/Part/DraftViewerDocument
                case 5: return "desconhecido";                        // igUnknownDocument
                default: return documentType < 0 ? null : "tipo" + documentType;
            }
        }

        /// <summary>Síncrono/ordenado; null quando não se aplica (montagem, desenho) ou não deu para ler.</summary>
        public static string Environment(ModelingEnv env) =>
            env == ModelingEnv.Synchronous ? "sincrono" : env == ModelingEnv.Ordered ? "ordenado" : null;
    }
}
