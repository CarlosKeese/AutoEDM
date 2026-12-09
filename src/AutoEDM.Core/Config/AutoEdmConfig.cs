using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using AutoEDM.Diagnostics;
using AutoEDM.Model;

namespace AutoEDM.Config
{
    /// <summary>Uma faixa Ra-superior -> offset (mm); espelha <see cref="Electrode.RaOffsetTablePolicy"/>.</summary>
    public sealed class RaOffsetBand
    {
        public double RaUpper { get; set; }
        public double OffsetMm { get; set; }
    }

    /// <summary>Uma cor de queima (RGB 0-255) -> Ra alvo; espelha <see cref="Selection.RaColorMap.Entry"/>.</summary>
    public sealed class RaColorEntry
    {
        public int R { get; set; }
        public int G { get; set; }
        public int B { get; set; }
        public double Ra { get; set; }
    }

    /// <summary>
    /// Configuração externa do AutoEDM (revisão 2026-07-23/24, docs/REVISAO-AutoEDM.md A3):
    /// prefixo do eletrodo, tabela de offset por Ra e mapa de cor de queima viviam só como
    /// defaults fixos no código — certo enquanto só o Carlos usa a ferramenta, mas a
    /// primeira pergunta de qualquer outra pessoa que instalar o add-in ("como mudo o
    /// prefixo?", "minha tabela de Ra é diferente", "aqui a cor de queima é outra").
    ///
    /// Arquivo em <see cref="DefaultPath"/> (%LOCALAPPDATA%\AutoEDM\config.json). Ausente OU
    /// com uma lista vazia/null em <see cref="RaOffsetBands"/>/<see cref="RaColorEntries"/> ->
    /// cai nos MESMOS defaults que já estavam no código (ver [[autoedm-decisions]]) — nenhum
    /// comportamento muda para quem nunca tocar no arquivo.
    /// </summary>
    public sealed class AutoEdmConfig
    {
        public string ElectrodeNamePrefix { get; set; } = "ELD";
        public string Material { get; set; } = "Cobre";
        /// <summary>Material da biblioteca da SE aplicado à peça do eletrodo manual (Carlos, 2026-12-08: o do EE05 do 15428.100).</summary>
        public string ElectrodeSeMaterial { get; set; } = "COBRE ELETROLITICO Cu-ETP";
        /// <summary>Biblioteca de materiais de <see cref="ElectrodeSeMaterial"/>.</summary>
        public string ElectrodeSeMaterialLibrary { get; set; } = "Panflight Materials";
        public int ColorTolerance { get; set; } = 8;
        public double DetailGapMm { get; set; } = 1.0;
        public double HolderHeightMm { get; set; } = 15.0;
        public double HolderBaseClearanceMm { get; set; } = 1.0;

        /// <summary>
        /// Sobe a ponte MCP sozinha quando a Solid Edge carrega o add-in (Carlos, 2026-10-21).
        /// Desligado por padrão: quem decide se um agente alcança o CAD é o usuário. Mesmo
        /// ligado, a ponte nasce em SOMENTE-LEITURA — a escrita continua só pelo botão.
        /// </summary>
        public bool McpAutoStart { get; set; }

        /// <summary>
        /// Com <see cref="McpAutoStart"/>, a ponte já nasce com a ESCRITA LIBERADA, sem o clique em
        /// "Liberar escrita" (Carlos, 2026-11-10: o agente opera a SE com autonomia). Desligado por
        /// padrão — é uma decisão por máquina, tomada por quem aceita que um agente altere o que
        /// estiver aberto. Sem McpAutoStart não faz nada: ligar a ponte pelo botão segue nascendo
        /// em somente-leitura.
        /// </summary>
        public bool McpAutoWrite { get; set; }

        /// <summary>
        /// Raiz da ferramentaria: a pasta que contém "01 - Biblioteca" (templates PanFlight, peças dos padrões de
        /// porta-molde) e "09 - Projetos" (o quadro 7160). Tudo o que o AutoEDM busca na rede sai daqui, por
        /// caminho relativo (Carlos, 2026-12-09: outro computador, outra unidade). Padrão = o servidor da casa
        /// (é o mesmo compartilhamento que o W:). Vazio = sem biblioteca da casa: templates pela cópia local
        /// ou o padrão da SE, e o porta-molde sai sem as peças de biblioteca (avisando).
        /// </summary>
        public string ToolroomFolder { get; set; } = ToolroomPaths.DefaultRoot;

        /// <summary>
        /// Pasta dos templates da casa (PanFlight Part/Assembly/Draft) de onde nascem as peças,
        /// montagens e desenhos novos (Carlos, 2026-10-27). Ausente (null) = a pasta dos templates dentro de
        /// <see cref="ToolroomFolder"/>; vazia = só a cópia local e o padrão da SE; preenchida = essa pasta.
        /// </summary>
        public string TemplateFolder { get; set; }

        /// <summary>
        /// Nome da pasta de processo do molde, procurada subindo a partir da pasta da peça pelo "Desenho de
        /// processo" e pelo "Novo plano EDM". Caixa e espaços em volta do hífen não importam. Quando ela não
        /// existe, o botão pergunta onde criá-la.
        /// </summary>
        public string ProcessFolderName { get; set; } = ToolroomPaths.DefaultProcessFolderName;

        /// <summary>A pasta dos templates que vale: <see cref="TemplateFolder"/> ou a da raiz da ferramentaria.</summary>
        public string ResolveTemplateFolder() =>
            TemplateFolder ?? ToolroomPaths.Combine(ToolroomFolder, ToolroomPaths.TemplatesRelative) ?? "";

        /// <summary>
        /// Nome EXATO da propriedade do arquivo onde está a revisão de uma PEÇA NOVA (Carlos,
        /// 2026-09-18: projeto novo nasce com revisão 0/vazia; peça nova recebe o número, peça
        /// alterada só ganha o grupo na árvore). Null/vazio = não lê propriedade nenhuma.
        ///
        /// É uma LISTA porque o mesmo campo aparece com nomes diferentes: na tela de propriedades
        /// ele é o "Revisão" do grupo RESUMO (confirmado na 14309.219.par, 2026-09-18), mas o COM
        /// pode devolver o nome interno em inglês — e numa Solid Edge de outro idioma muda de novo.
        /// Basta UM da lista casar. Lista vazia = não lê propriedade e o log passa a listar todas as
        /// propriedades de revisão que existem (modo diagnóstico).
        ///
        /// ⚠ NUNCA casar por pedaço do nome: "Número da Revisão" (grupo Arquivo/Geral) é da Solid
        /// Edge e serve de CONTADOR DE SALVAMENTOS — valores 153, 24, 9 numa montagem real. Casar
        /// por "rev" trouxe 43 peças como novas e a revisão do relatório virou 153. Por isso a
        /// comparação é do nome INTEIRO (acento e maiúscula não importam).
        /// </summary>
        public List<string> RevisionPropertyNames { get; set; } = new List<string> { "Revisão", "Revision" };

        /// <summary>Null/vazio = usa a tabela de fábrica de <see cref="Electrode.RaOffsetTablePolicy"/>.</summary>
        public List<RaOffsetBand> RaOffsetBands { get; set; }

        /// <summary>Null/vazio = usa a paleta de fábrica de <see cref="Selection.RaColorMap"/>.</summary>
        public List<RaColorEntry> RaColorEntries { get; set; }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = true };

        public static string DefaultPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoEDM", "config.json");

        /// <summary>
        /// Lê config.json se existir; senão devolve os defaults e GRAVA o arquivo (para o
        /// usuário achar e editar, em vez de precisar descobrir o formato sozinho). Nunca
        /// lança — config é metadado auxiliar, um erro de leitura não pode travar a
        /// ferramenta: loga e segue com o default.
        /// </summary>
        public static AutoEdmConfig LoadOrCreateDefault(string path = null)
        {
            path = path ?? DefaultPath;
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    var cfg = JsonSerializer.Deserialize<AutoEdmConfig>(json, JsonOptions);
                    if (cfg != null)
                    {
                        Log.Info($"Configuração carregada de {path}.");
                        return cfg;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Não foi possível ler {path} ({ex.Message}) — usando configuração padrão.");
            }

            var defaultCfg = new AutoEdmConfig();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, JsonSerializer.Serialize(defaultCfg, JsonOptions));
                Log.Info($"Configuração padrão gravada em {path}.");
            }
            catch (Exception ex)
            {
                Log.Warn($"Não foi possível gravar {path} ({ex.Message}) — seguindo só em memória.");
            }
            return defaultCfg;
        }

        /// <summary>Parâmetros de eletrodo derivados desta configuração (prefixo, material,
        /// tolerância de cor, folgas). O resto de <see cref="ElectrodeParams"/> mantém os
        /// defaults de fábrica — não fazem parte do que a revisão pediu para configurar.</summary>
        public ElectrodeParams ToElectrodeParams() => new ElectrodeParams
        {
            ElectrodeName = ElectrodeNamePrefix,
            Material = Material,
            SeMaterial = ElectrodeSeMaterial,
            SeMaterialLibrary = ElectrodeSeMaterialLibrary,
            ColorTolerance = ColorTolerance,
            DetailGapMm = DetailGapMm,
            HolderHeight = HolderHeightMm,
            HolderBaseClearanceMm = HolderBaseClearanceMm,
        };

        /// <summary>Tabela de offset por Ra pronta para o núcleo; bandas vazias/nulas = default de fábrica.</summary>
        public Electrode.RaOffsetTablePolicy BuildOffsetPolicy()
        {
            if (RaOffsetBands == null || RaOffsetBands.Count == 0) return new Electrode.RaOffsetTablePolicy();
            return new Electrode.RaOffsetTablePolicy(RaOffsetBands.Select(b => (b.RaUpper, b.OffsetMm)));
        }

        /// <summary>Mapa cor->Ra pronto para o núcleo; entradas vazias/nulas = paleta de fábrica.</summary>
        public Selection.RaColorMap BuildColorMap()
        {
            var map = (RaColorEntries == null || RaColorEntries.Count == 0)
                ? new Selection.RaColorMap()
                : new Selection.RaColorMap(RaColorEntries.Select(e =>
                    new Selection.RaColorMap.Entry(System.Drawing.Color.FromArgb(e.R, e.G, e.B), e.Ra)));
            map.Tolerance = ColorTolerance;
            return map;
        }
    }
}
