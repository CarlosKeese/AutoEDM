using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoEDM.Mcp;
using Xunit;
using Xunit.Abstractions;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// PLANO_TESTE_MCP A2 e A3. O catálogo vai inteiro para o contexto do agente (tools/list), e no
    /// Claude Code a ferramenta é achada por busca na descrição: tamanho e forma são contrato.
    /// </summary>
    public class ToolCatalogBudgetTests
    {
        private readonly ITestOutputHelper _out;
        public ToolCatalogBudgetTests(ITestOutputHelper output) => _out = output;

        // ------------------------------------------------------------------ A2: orçamento

        /// <summary>Teto por descrição. Acima disso a descrição vira manual: o detalhe vai para o MANUAL.</summary>
        private const int MaxDescription = 1200;

        /// <summary>Exceções conhecidas, com o tamanho de hoje como teto (só podem encolher).</summary>
        private static readonly Dictionary<string, int> Oversized = new Dictionary<string, int>
        {
            { "se_malha_para_solido", 1534 },
        };

        /// <summary>
        /// Teto do catálogo inteiro (nome + descrição + schema), em caracteres. Em 2026-11-30: 48
        /// ferramentas, 47.504 caracteres (descrição 20.744, schema 25.995), tools/list ≈ 62 KB. O teto
        /// dá ~10% de folga; passar dele é decisão, não acidente (encurtar ou juntar ferramentas).
        /// </summary>
        private const int MaxCatalogChars = 52_000;

        [Fact]
        public void A2_Descricao_cabe_no_teto()
        {
            foreach (ToolSpec t in ToolCatalog.All)
            {
                int limit = Oversized.TryGetValue(t.Name, out int known) ? known : MaxDescription;
                Assert.True(t.Description.Length <= limit,
                    $"'{t.Name}': descrição com {t.Description.Length} caracteres (teto {limit}). Leve o detalhe para docs/MANUAL.md.");
            }
        }

        [Fact]
        public void A2_Excecoes_ainda_existem_e_ainda_passam_do_teto()
        {
            // Exceção que encolheu abaixo do teto ou sumiu tem de sair da lista, senão vira licença.
            foreach (var kv in Oversized)
            {
                ToolSpec t = ToolCatalog.Find(kv.Key);
                Assert.NotNull(t);
                Assert.True(t.Description.Length > MaxDescription,
                    $"'{kv.Key}' já cabe em {MaxDescription}: tire-a de Oversized.");
            }
        }

        [Fact]
        public void A2_Catalogo_inteiro_cabe_no_orcamento()
        {
            int desc = ToolCatalog.All.Sum(t => t.Description.Length);
            int schema = ToolCatalog.All.Sum(t => t.InputSchemaJson.Length);
            int names = ToolCatalog.All.Sum(t => t.Name.Length);
            int total = desc + schema + names;
            _out.WriteLine($"{ToolCatalog.All.Count} ferramentas: descrição {desc}, schema {schema}, nomes {names}, total {total} caracteres (~{total / 4} tokens).");
            foreach (ToolSpec t in ToolCatalog.All.OrderByDescending(t => t.Description.Length).Take(5))
                _out.WriteLine($"  {t.Name}: {t.Description.Length}");
            Assert.True(total <= MaxCatalogChars,
                $"catálogo com {total} caracteres (orçamento {MaxCatalogChars}).");
        }

        // --------------------------------------------------------- A3: forma exigida pela spec

        private static readonly Regex SpecName = new Regex("^[A-Za-z0-9_.-]{1,128}$");

        [Fact]
        public void A3_Nome_no_padrao_da_spec()
        {
            foreach (ToolSpec t in ToolCatalog.All)
                Assert.Matches(SpecName, t.Name);
        }

        [Fact]
        public void A3_Schema_e_objeto_coerente()
        {
            foreach (ToolSpec t in ToolCatalog.All)
            {
                using JsonDocument doc = JsonDocument.Parse(t.InputSchemaJson);
                JsonElement root = doc.RootElement;
                Assert.Equal("object", root.GetProperty("type").GetString());

                var props = new HashSet<string>();
                if (root.TryGetProperty("properties", out JsonElement p))
                {
                    Assert.Equal(JsonValueKind.Object, p.ValueKind);
                    foreach (JsonProperty prop in p.EnumerateObject())
                    {
                        props.Add(prop.Name);
                        Assert.True(prop.Value.ValueKind == JsonValueKind.Object, $"'{t.Name}.{prop.Name}' não é schema.");
                    }
                }

                // Sem parâmetro: o cliente não pode inventar argumento.
                if (props.Count == 0)
                    Assert.True(root.TryGetProperty("additionalProperties", out JsonElement ap) && ap.ValueKind == JsonValueKind.False,
                        $"'{t.Name}' não tem parâmetros: declare additionalProperties: false.");

                // 'required' só cita o que existe.
                if (root.TryGetProperty("required", out JsonElement req))
                    foreach (JsonElement r in req.EnumerateArray())
                        Assert.True(props.Contains(r.GetString()), $"'{t.Name}' exige '{r.GetString()}', que não está em properties.");
            }
        }
    }
}
