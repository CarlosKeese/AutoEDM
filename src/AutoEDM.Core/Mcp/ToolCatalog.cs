using System;
using System.Collections.Generic;

namespace AutoEDM.Mcp
{
    /// <summary>Uma ferramenta MCP, como o agente a vê.</summary>
    public sealed class ToolSpec
    {
        public string Name { get; set; }
        public string Description { get; set; }

        /// <summary>JSON Schema do objeto de argumentos (o que o MCP chama de inputSchema).</summary>
        public string InputSchemaJson { get; set; }

        /// <summary>
        /// true = a ferramenta ALTERA a peça/montagem ou grava arquivo. Essas só rodam com a
        /// ponte em modo ESCRITA, ligado à mão pelo Carlos na ribbon.
        /// </summary>
        public bool Writes { get; set; }

        /// <summary>
        /// Só com <see cref="Writes"/>: a ferramenta só ACRESCENTA (documento novo, recurso novo) e
        /// nunca apaga nem altera o que existe → <c>destructiveHint: false</c>. Na dúvida, false
        /// (o cliente supõe destrutiva). Lista travada em teste.
        /// </summary>
        public bool Additive { get; set; }

        /// <summary>Só com <see cref="Writes"/>: chamar de novo com os mesmos argumentos não muda mais
        /// nada → <c>idempotentHint: true</c>.</summary>
        public bool Idempotent { get; set; }
    }

    /// <summary>Modo da ponte. Nasce em <see cref="ReadOnly"/> a cada sessão da SE.</summary>
    public enum BridgeMode
    {
        /// <summary>Só ferramentas de leitura. É o padrão, e volta a ser a cada vez que a SE abre.</summary>
        ReadOnly = 0,

        /// <summary>Leitura + as ferramentas que escrevem. Ligado explicitamente pelo usuário.</summary>
        Write = 1
    }

    /// <summary>
    /// As ferramentas que o agente pode chamar. Vive no <c>Core</c> (os dois alvos) porque o
    /// servidor MCP precisa responder <c>tools/list</c> com a Solid Edge FECHADA — o Claude
    /// Code pergunta as ferramentas ao subir, muito antes de existir um documento aberto.
    ///
    /// DESENHO: cada ferramenta pousa AO LADO da ribbon, sobre o mesmo <c>AutoEDM.Core</c> — e
    /// nunca em cima do handler da ribbon. Dois motivos concretos:
    ///
    /// • todo handler termina em <c>MessageBox.Show</c>, e um diálogo modal disparado por
    ///   agente TRAVA a thread da SE esperando um humano que não sabe que foi perguntado;
    /// • o Core é o que já está validado no SE (ver "Estado por ferramenta" no PROJECT_STATE) —
    ///   descer direto nele não cria um segundo caminho de automação para manter em pé.
    ///
    /// A guarda de ambiente (documento certo + síncrono/ordenado) continua valendo: é a mesma
    /// regra dos botões, aplicada em <see cref="SeToolRunner"/>.
    /// </summary>
    public static class ToolCatalog
    {
        private const string CoolingArgs =
            "{\"type\":\"object\",\"properties\":{" +
                    "\"diametroMm\":{\"type\":\"number\",\"description\":\"Ø do canal (6, 8, 10 ou 12). Padrão 8.\"}," +
                    "\"sobrefuroMm\":{\"type\":\"number\",\"description\":\"Quanto o furo passa do cruzamento. Padrão Ø/2.\"}," +
                    "\"roscaEngate\":{\"type\":\"string\",\"description\":\"Tamanho da rosca do engate como na base de furos (ex.: G1/4, R 1/4-19, 1/8-27 NPT). Padrão G1/4.\"}," +
                    "\"roscaTampao\":{\"type\":\"string\",\"description\":\"Tamanho da rosca do tampão. Padrão G1/8.\"}," +
                    "\"pontas\":{\"type\":\"object\",\"description\":\"Troca a terminação AUTOMÁTICA de uma boca (engate nas pontas do caminho, tampão nos prolongamentos); chave = a do plano (ex.: {\\\"L1:I\\\":\\\"engate\\\",\\\"L3:F\\\":\\\"cega\\\"}).\",\"additionalProperties\":{\"type\":\"string\"}}," +
                    "\"todasAsLinhas\":{\"type\":\"boolean\",\"description\":\"true = todas as linhas de todos os esboços 3D, ignorando a seleção.\"}}," +
                    "\"additionalProperties\":false}";

        private const string MoldBaseArgs =
            "{\"type\":\"object\",\"properties\":{" +
                    "\"familia\":{\"type\":\"string\",\"enum\":[\"polimold\",\"mud\",\"babyplast\",\"zamak\"],\"description\":\"Tipo de porta-molde: polimold (2 placas, catálogo), mud (o molde tipo gaveta: unidade 246 x 170 do quadro de troca rápida 7160) babyplast (metades 76 x 76) ou zamak (matriz MINI 160 x 160), cada um no padrão da biblioteca da casa (Padrões/Moldes). Padrão: o do porta-molde existente / o último do projeto.\"}," +
                    "\"guias\":{\"type\":\"boolean\",\"description\":\"Polimold: gerar colunas e buchas como peças. MUD/Babyplast: pôr as peças de BIBLIOTECA do padrão (quadro 7160, guias e puxadores / engate de extração). Padrão true.\"}," +
                    "\"pinosRetorno\":{\"type\":\"boolean\",\"description\":\"Gerar os pinos de retorno como peças (Polimold e Zamak; os padrões da gaveta e do Babyplast não têm). Padrão true.\"}," +
                    "\"automatico\":{\"type\":\"boolean\",\"description\":\"true = série, P1/P2, curso e partição escolhidos de novo pelas peças, mesmo com porta-molde já existente (o padrão mantém a configuração atual dele).\"}," +
                    "\"serie\":{\"type\":\"string\",\"description\":\"Força a série Polimold (ex.: 30.35 ou 3035). Série diferente da atual solta P1/P2/curso forçados (voltam ao automático, salvo se vierem junto).\"}," +
                    "\"p1Mm\":{\"type\":\"number\",\"description\":\"Força a espessura de P1 (lado fixo).\"}," +
                    "\"p2Mm\":{\"type\":\"number\",\"description\":\"Força a espessura de P2 (lado móvel).\"}," +
                    "\"curso\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":3,\"description\":\"Força o curso padronizado 1, 2 ou 3 da série.\"}," +
                    "\"tipo\":{\"type\":\"integer\",\"enum\":[2,4],\"description\":\"2 = rasgo de fixação; 4 = aba (placas base com largura B). Padrão 4.\"}," +
                    "\"aco\":{\"type\":\"integer\",\"enum\":[1,3],\"description\":\"1 = SAE 1045; 3 = P20 em P1/P2. Padrão 1.\"}," +
                    "\"montagem\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":6,\"description\":\"Montagem Polimold 1–6 (guias da extratora e pinos de retorno). Padrão 5.\"}," +
                    "\"colunamento\":{\"type\":\"string\",\"enum\":[\"A\",\"B\",\"C\"],\"description\":\"A = colunas nas cavidades; B = + placa base superior e suporte; C = todas. Padrão B.\"}," +
                    "\"centro\":{\"type\":\"string\",\"enum\":[\"origem\",\"pecas\"],\"description\":\"Centro do porta-molde na origem da montagem ou no centro das peças.\"}," +
                    "\"particaoMm\":{\"type\":[\"number\",\"string\"],\"description\":\"Linha de partição: coordenada da montagem no eixo de altura do projeto. Omitida = a gravada para o projeto, ou automática se nunca escolhida; auto (ou automatico=true) volta à automática (0 quando as peças a atravessam).\"}," +
                    "\"ladoFixoNegativo\":{\"type\":\"boolean\",\"description\":\"true = lado fixo (P1, PBS) para o sentido negativo do eixo de altura.\"}," +
                    "\"girar\":{\"type\":\"boolean\",\"description\":\"Permite girar 90° na planta quando cabe numa série menor. Padrão true.\"}," +
                    "\"margemMm\":{\"type\":\"number\",\"description\":\"Margem por lado entre as peças e a área útil X×Y (espaço da refrigeração). Padrão 20.\"}," +
                    "\"fundoMm\":{\"type\":\"number\",\"description\":\"Fundo mínimo de aço atrás das peças em P1/P2. Padrão 20.\"}," +
                    "\"folgaCursoMm\":{\"type\":\"number\",\"description\":\"Folga somada à altura a extrair. Padrão 10.\"}," +
                    "\"alturaExtrairMm\":{\"type\":\"number\",\"description\":\"Altura a extrair digitada; omitida = a dos produtos (ou das peças acima da partição).\"}," +
                    "\"canalMm\":{\"type\":\"number\",\"description\":\"Ø do canal de refrigeração para a conferência. Padrão 8.\"}," +
                    "\"excluir\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Ocorrências (nome ou arquivo) que NÃO entram na caixa.\"}," +
                    "\"produtos\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Ocorrências que são o PRODUTO (substitui a detecção: peça sem código NNNNN.NNN = produto).\"}}," +
                    "\"additionalProperties\":false}";

        private const string NoArgs = "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}";

        private const string QtyArg =
            "{\"type\":\"object\",\"properties\":{" +
            "\"quantidade\":{\"type\":\"integer\",\"minimum\":1,\"description\":\"Quantidade de peças (vai nas NOTAS). Padrão 1.\"}}," +
            "\"additionalProperties\":false}";

        private const string FaceZeroArg =
            "{\"type\":\"object\",\"properties\":{" +
            "\"face_zero\":{\"type\":\"integer\",\"description\":\"Face.ID da face plana de onde partem as cotas de comprimento " +
            "(fica virada para a direita). Os números estão no fim de 'se_desenho_2d_plano'. Omitido = a ponta oposta à cabeça.\"}," +
            "\"modo\":{\"type\":\"string\",\"enum\":[\"torno\",\"cdt\"],\"description\":\"torno (padrão) = só o concêntrico ao eixo, o resto " +
            "não é cotado; cdt = centro de torneamento sem eixo Y: também chatos, furos axiais (posição pelo C) e radiais pelo centro, " +
            "e lista o que fica fora dos limites da máquina.\"}}," +
            "\"additionalProperties\":false}";

        public static readonly IReadOnlyList<ToolSpec> All = new List<ToolSpec>
        {
            // ---------------------------------------------------------------- leitura
            new ToolSpec
            {
                Name = "se_status",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "Estado da Solid Edge agora: versão, documentos abertos, qual é o ATIVO (nome, tipo peça/montagem/desenho), " +
                    "o ambiente de modelagem (síncrono ou ordenado), quantos objetos estão selecionados e em que modo a ponte " +
                    "está (somente-leitura ou escrita). Chame isto PRIMEIRO — quase toda outra ferramenta exige um tipo de " +
                    "documento e um ambiente específicos, e este é o jeito de saber se o pré-requisito está atendido antes de tentar."
            },
            new ToolSpec
            {
                Name = "se_inspecionar_selecao",
                Writes = false,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"profundidade\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":3," +
                    "\"description\":\"Quantos níveis de coleções filhas expandir (padrão 1). 0 = só o próprio objeto.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "INTROSPECÇÃO AO VIVO do que está selecionado na Solid Edge: tipo COM real, propriedades com valor, métodos " +
                    "e coleções expandidas. É a ferramenta para descobrir a API de verdade em vez de adivinhar uma assinatura — " +
                    "a regra do projeto é que nenhuma assinatura COM é inventada. Selecione no SE a feature, face, aresta, " +
                    "superfície ou ocorrência de interesse e chame. Não altera nada."
            },
            new ToolSpec
            {
                Name = "se_arvore",
                Writes = false,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"detalhado\":{\"type\":\"boolean\",\"description\":\"Montagem: true = uma linha por ocorrência, com o nome dela. Padrão false = agrupado por arquivo, com a contagem e os índices.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "Estrutura do documento ATIVO. Em PEÇA: corpos (sólido ou de facetas/malha), features na ordem da árvore, " +
                    "superfícies de construção e curvas de construção. Em MONTAGEM: as ocorrências do 1º nível agrupadas por " +
                    "arquivo (\"13337.par ×12 (índices 25–36)\"); os índices são os de Occurrences.Item(n) e servem em " +
                    "'se_selecionar'. Serve para saber o que existe no modelo antes de pedir qualquer operação. Não altera nada."
            },
            new ToolSpec
            {
                Name = "se_medir_selecao",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "Mede o que está selecionado: para cada face/aresta/corpo dá o tipo de geometria (plano, cilindro, cone, " +
                    "esfera, toro, B-spline, malha...) e a caixa envolvente em MILÍMETROS. Usa a leitura EXATA de extensão " +
                    "(GetExactRange), porque em aresta B-spline o GetRange devolve caixa inflada em ~0,005 mm por lado. " +
                    "Não altera nada."
            },
            new ToolSpec
            {
                Name = "se_analisar_z",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "MONTAGEM ativa: analisa (sem alterar nada) a cavidade e propõe os eletrodos por nível de profundidade Z, " +
                    "com a detecção de queima por cor e o laudo de USINABILIDADE — raio menor que a menor fresa, canto vivo, " +
                    "furo fundo demais, região fora do alcance. É o mesmo cálculo do botão 'Analisar (Z)'."
            },
            new ToolSpec
            {
                Name = "se_coordenadas",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "MONTAGEM ativa: para as ocorrências de eletrodo SELECIONADAS, devolve posição (X, Y, Z, rotação), o GAP e o " +
                    "Ra gravados na peça, a área de queima e a seção. Mesma leitura do botão 'Coordenadas'. Não altera nada."
            },
            new ToolSpec
            {
                Name = "se_planos",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "PEÇA ativa: lista os planos de referência (RefPlanes) por ÍNDICE, com nome e — onde a API deixa ler — o " +
                    "vetor NORMAL de cada um. Serve para descobrir qual índice é o plano XY, XZ ou YZ nesta peça ANTES de " +
                    "modelar, em vez de supor: é o índice que decide o EIXO da extrusão em 'se_modelar'. Chame isto antes de " +
                    "posicionar qualquer coisa cujo eixo não seja o vertical. Não altera nada."
            },
            new ToolSpec
            {
                Name = "se_log",
                Writes = false,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"linhas\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":2000," +
                    "\"description\":\"Quantas linhas do FIM do log trazer (padrão 200).\"}},\"additionalProperties\":false}",
                Description =
                    "Fim do log do add-in nesta sessão da Solid Edge. Todas as sondas e ferramentas gravam o detalhe técnico " +
                    "ali — é onde está a resposta quando uma operação 'funcionou' mas o resultado não foi o esperado."
            },

            new ToolSpec
            {
                Name = "se_reconhecer_malha",
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"corpo\":{\"type\":\"integer\",\"minimum\":1,\"description\":\"Índice do corpo na peça (padrão 1).\"}," +
                    "\"toleranciaMm\":{\"type\":\"number\",\"description\":\"Tolerância de tesselação. Só muda algo em corpo B-rep; em corpo de facetas os triângulos já existem. Padrão 0,01.\"}," +
                    "\"anguloPlanoGraus\":{\"type\":\"number\",\"description\":\"Divergência máxima de normal dentro de um mesmo plano. Padrão 2.\"}," +
                    "\"distanciaPlanoMm\":{\"type\":\"number\",\"description\":\"Distância máxima de um vértice ao plano da região. Padrão 0,05.\"}," +
                    "\"anguloQuinaGraus\":{\"type\":\"number\",\"description\":\"Ângulo diedral que conta como QUINA e separa duas superfícies curvas. Padrão 35.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "PEÇA ativa, SÓ LEITURA: lê os triângulos do corpo (Body.GetFacetData) e RECONHECE superfícies sobre a " +
                    "malha — planos (com normal, ponto e extensão), cilindros (com eixo, Ø, comprimento e quanto da volta " +
                    "cobrem, então furo sai como furo) e cones (chanfro, escareado, saída: semi-ângulo, Ø das duas bocas, " +
                    "ápice). Abre por uma IDENTIFICAÇÃO agrupada pela medida: furos/pinos, raios, chanfros/cones e faces " +
                    "inclinadas (ângulo contra a vertical e a horizontal). Cada superfície vem com o RMS do próprio ajuste, em mm: é o número " +
                    "que separa medida de palpite. O que não cabe em primitiva é reportado como região LIVRE, e a ÁREA dessa " +
                    "sobra é o que decide se a peça se reconstrói por primitivas ou se exige superfície free-form. Funciona " +
                    "em corpo de facetas (malha importada) e em sólido B-rep (que é tesselado na hora). Não cria feature, não " +
                    "altera a peça, não salva."
            },

            new ToolSpec
            {
                Name = "se_converter_malha",
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"corpo\":{\"type\":\"integer\",\"minimum\":1,\"description\":\"Índice do corpo de malha na peça (padrão 1).\"}," +
                    "\"corpos\":{\"type\":\"array\",\"items\":{\"type\":\"integer\",\"minimum\":1},\"description\":\"LOTE: índices dos corpos de malha a converter, cada um numa peça nova.\"}," +
                    "\"todos\":{\"type\":\"boolean\",\"description\":\"LOTE: todos os corpos de malha da peça.\"}," +
                    "\"montagem\":{\"type\":\"boolean\",\"description\":\"Com 'construir': salva cada peça e reúne todas numa MONTAGEM nova, cada uma na posição original. Nenhum arquivo é sobrescrito.\"}," +
                    "\"pasta\":{\"type\":\"string\",\"description\":\"Pasta das peças e da montagem. Padrão: '<peça> - sólidos' ao lado da peça da malha (que então precisa estar salva).\"}," +
                    "\"construir\":{\"type\":\"boolean\",\"description\":\"true = cria o sólido numa PEÇA NOVA (exige escrita liberada). Padrão false = só o plano.\"}," +
                    "\"direcao\":{\"type\":\"string\",\"enum\":[\"auto\",\"X\",\"Y\",\"Z\"],\"description\":\"Direção de extrusão das faixas. Padrão auto: Z, a não ser que a previsão em Z acuse erro de forma — aí vence X ou Y pelo menor erro previsto.\"}," +
                    "\"arredondarMm\":{\"type\":\"number\",\"description\":\"Passo de arredondamento das medidas reconhecidas. Padrão 0,01; 0 desliga.\"}," +
                    "\"toleranciaCilindroMm\":{\"type\":\"number\",\"description\":\"Desvio radial aceito num cilindro. Padrão 0,005 (STL de CAD); suba para malha de scanner.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "PEÇA ativa com corpo de MALHA: converte a malha em SÓLIDO pela rota prismática (2,5D). Reconhece as " +
                    "superfícies, escolhe a direção de extrusão (Z, ou X/Y se a previsão em Z acusar erro de forma; " +
                    "'direcao' impõe), secciona cada faixa e troca o contorno pela geometria EXATA (reta, arco/círculo, no " +
                    "centésimo). Devolve níveis, contornos, volumes (malha, plano, exato) e avisos: faixa não prismática " +
                    "(raio horizontal, chanfro, saída) e trecho aproximado são denunciados. Planeja as correções de " +
                    "fronteira (cone = revolução, raio X/Y e face inclinada = extrusão no eixo, protrusão ou recorte). Sem " +
                    "'construir' só lê. Com 'construir' cria uma PEÇA NOVA ordenada, mede o desvio nos dois sentidos e não " +
                    "salva. LOTE: 'corpos' ou 'todos'; com 'montagem' salva cada peça na 'pasta' e reúne todas numa " +
                    "montagem nova na posição original (resumo por corpo, detalhe no log). A peça da malha não é tocada."
            },

            // ---------------------------------------------------- escrita (modo ESCRITA)
            new ToolSpec
            {
                Name = "se_curvas_superficies",
                Writes = true,
                Idempotent = true,
                InputSchemaJson = NoArgs,
                Description =
                    "ESCREVE NA PEÇA. Exige PEÇA (.par) em modelagem SÍNCRONA. Reconhece as superfícies (as selecionadas, ou " +
                    "todas as de construção se nada estiver selecionado) e cria na peça uma curva derivada sobre cada " +
                    "extremidade paralela ao plano XY — o contorno do fundo e o do topo, que é por onde o fio do WEDM corta. " +
                    "As curvas nascem na árvore como 'WEDM Z = XX.XX'; rodar de novo substitui as da rodada anterior."
            },
            new ToolSpec
            {
                Name = "se_modelar",
                Writes = true,
                Additive = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"exemplo\":{\"type\":\"string\",\"enum\":[\"carrinho\"]," +
                    "\"description\":\"Carga de teste pronta, em vez de uma lista à mão. 'carrinho' = carrinho de brinquedo (6 primitivas).\"}," +
                    "\"planoXY\":{\"type\":\"integer\",\"minimum\":1,\"description\":\"Índice do RefPlane de normal Z (use se_planos). Só com 'exemplo'.\"}," +
                    "\"planoXZ\":{\"type\":\"integer\",\"minimum\":1,\"description\":\"Índice do RefPlane de normal Y (use se_planos). Só com 'exemplo'.\"}," +
                    "\"novaPeca\":{\"type\":\"boolean\",\"description\":\"true = cria uma PEÇA NOVA e modela nela (não salva). Padrão false = usa a peça ativa.\"}," +
                    "\"primitivas\":{\"type\":\"array\",\"description\":\"Os sólidos a criar, em MILÍMETROS.\",\"items\":{" +
                    "\"type\":\"object\",\"properties\":{" +
                    "\"kind\":{\"type\":\"string\",\"enum\":[\"caixa\",\"cilindro\"]}," +
                    "\"name\":{\"type\":\"string\",\"description\":\"Rótulo, aparece no log e no relatório.\"}," +
                    "\"sizeXMm\":{\"type\":\"number\",\"description\":\"Caixa: lado no eixo U do plano.\"}," +
                    "\"sizeYMm\":{\"type\":\"number\",\"description\":\"Caixa: lado no eixo V do plano.\"}," +
                    "\"diameterMm\":{\"type\":\"number\",\"description\":\"Cilindro: diâmetro.\"}," +
                    "\"heightMm\":{\"type\":\"number\",\"description\":\"Altura da extrusão, ao longo da normal do plano.\"}," +
                    "\"planeIndex\":{\"type\":\"integer\",\"minimum\":1,\"description\":\"RefPlane do esboço — define o EIXO. Ver se_planos.\"}," +
                    "\"extrudeSide\":{\"type\":\"integer\",\"enum\":[1,2,3],\"description\":\"1 = contra a normal, 2 = a favor, 3 = simétrico.\"}," +
                    "\"liftMm\":{\"type\":\"number\",\"minimum\":0,\"description\":\"DISTÂNCIA que a base se desloca na normal. Nunca negativa.\"}," +
                    "\"liftSide\":{\"type\":\"integer\",\"enum\":[1,2],\"description\":\"Sentido do deslocamento: 2 = a favor da normal, 1 = contra.\"}," +
                    "\"centerXMm\":{\"type\":\"number\",\"description\":\"Centro da seção no eixo U do plano.\"}," +
                    "\"centerYMm\":{\"type\":\"number\",\"description\":\"Centro da seção no eixo V do plano.\"}}," +
                    "\"required\":[\"kind\",\"heightMm\"],\"additionalProperties\":false}}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "ESCREVE NA PEÇA. Cria sólidos primitivos (caixas e cilindros) a partir de uma lista declarativa, em " +
                    "MILÍMETROS. Exige PEÇA (.par) em modelagem SÍNCRONA — é o ambiente da receita de extrusão já validada no " +
                    "SE. Protrusões sucessivas FUNDEM no mesmo corpo, então primitivas que se tocam saem como um sólido único. " +
                    "Cada primitiva declara o plano do esboço (planeIndex, que define o EIXO — descubra com 'se_planos'), o " +
                    "sentido da extrusão, o deslocamento da base e o centro da seção. Valida TUDO antes de tocar na peça: se " +
                    "alguma primitiva estiver inválida, nada é criado. Uma primitiva que falhe no CAD não aborta as outras — o " +
                    "relatório diz qual falhou e por quê. Passe 'exemplo':'carrinho' para a carga de teste pronta (um carrinho " +
                    "de brinquedo), e 'novaPeca':true para modelar numa peça nova em vez da ativa. Não salva nada."
            },
            new ToolSpec
            {
                Name = "se_exportar_perfis_wedm",
                Writes = true,
                InputSchemaJson = NoArgs,
                Description =
                    "GRAVA ARQUIVOS no disco (não altera o modelo). Exige PEÇA (.par) já salva, em modelagem SÍNCRONA. Lê as " +
                    "curvas de construção visíveis e grava na pasta da peça um .igs por altura Z, em milímetros e nas " +
                    "coordenadas da própria peça — retas e arcos exatos, B-splines com polos e nós originais, prontos para o " +
                    "Pitágoras. Rode 'se_curvas_superficies' antes se as curvas ainda não existirem."
            },
            new ToolSpec
            {
                Name = "se_wedm_programa_plano",
                InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"passadas\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":9,\"description\":\"Número de passadas (padrão 2).\"}},\"additionalProperties\":false}",
                Description =
                    "Só LEITURA. Programa ISO da CUT 20 a partir da peça de corte <peça>_WEDM.CUTnn.par (ativa, ou ocorrência " +
                    "da montagem WEDM: selecionada ou a única CUTnn), modelada já montada como na máquina: borda de baixo = " +
                    "plano principal, de cima = plano de cima. Contorno aberto = perfil aberto (corte a partir da borda da chapa). Devolve o resumo (planos, elementos, passadas, inclinação, " +
                    "partida) e o texto do ISO, relido para conferir. Não grava nada; para gravar, 'se_wedm_programa'."
            },
            new ToolSpec
            {
                Name = "se_wedm_programa",
                Writes = true,
                InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"passadas\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":9,\"description\":\"Número de passadas (padrão 2).\"}},\"additionalProperties\":false}",
                Description =
                    "GRAVA ARQUIVO (não altera o modelo). Mesmo que 'se_wedm_programa_plano', e grava <peça>_wedm.cutNN_autoedm.ISO " +
                    "ao lado do .par da peça de corte (substitui se existir). A peça precisa estar salva."
            },
            new ToolSpec
            {
                Name = "se_dxf_cnc",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"processo\":{\"type\":\"string\",\"enum\":[\"cnc\",\"laser\",\"plasma\",\"oxicorte\"],\"description\":" +
                    "\"Processo de corte. Omitido = o sugerido pelo material e pela espessura (plástico = cnc; aço até 12,7 mm = laser, " +
                    "até 25,4 = plasma, acima = oxicorte; inox/alumínio até 12 = laser, acima = plasma).\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "Botão 'DXF de corte'. GRAVA ARQUIVOS .dxf. PEÇA/CHAPA ativa: um DXF; MONTAGEM ativa: as peças das " +
                    "ocorrências SELECIONADAS (subconjunto selecionado = todas as peças dele), com a quantidade contada na " +
                    "montagem inteira. Pasta por processo ('CORTES CNC', 'CORTES LASER', 'CORTES PLASMA', 'CORTES OXICORTE') " +
                    "ao lado do documento, nome 'código - MATERIAL - esp mm - N pc.dxf'. DXF R12 em mm gerado dos laços do " +
                    "modelo — CORTE = contorno e recortes passantes; CANAL_PROF_<d>MM = canal/rebaixo de profundidade parcial " +
                    "(só na fresadora CNC; nos térmicos é ignorado e relatado); DOBRA = linha de centro de cada dobra, quando a " +
                    "peça tem padrão plano (lida pela planificada); FURAR = cruz no centro do furo abaixo do mínimo do processo " +
                    "térmico (laser = espessura, plasma = 1,5x, oxicorte = 2x). CHAPA (.psm) dobrada aberta sem padrão plano " +
                    "ganha um (fica alterada, sem salvar); na montagem ela é pulada. O contorno é conferido contra a caixa da peça."
            },

            // ------------------------------------------ ambiente de modelagem (modo ESCRITA)
            new ToolSpec
            {
                Name = "se_trocar_ambiente",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"ambiente\":{\"type\":\"string\",\"enum\":[\"sincrono\",\"ordenado\"],\"description\":\"O ambiente de destino.\"}}," +
                    "\"required\":[\"ambiente\"],\"additionalProperties\":false}",
                Description =
                    "ALTERA A PEÇA. Troca a PEÇA ativa entre modelagem SÍNCRONA e ORDENADA — o mesmo que o botão de ambiente " +
                    "da barra de status do Solid Edge. É um passo À PARTE, de propósito: nenhuma outra ferramenta troca o " +
                    "ambiente sozinha, porque a troca reconstrói o corpo e toda face/aresta lida antes vira proxy morto. Por " +
                    "isso esta ferramenta DESCARTA a seleção: troque PRIMEIRO e só então peça ao usuário para selecionar. " +
                    "Síncrono serve a 'se_criar_base', 'se_unir_superficies', 'se_modelar' e ao WEDM; ordenado serve a " +
                    "'se_aplicar_gap' e 'se_alojamento_oring'."
            },

            // ------------------------------------------------- botões: montagem
            new ToolSpec
            {
                Name = "se_criar_eletrodos",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"confirmar\":{\"type\":\"boolean\",\"description\":\"false (padrão) = só o PLANO, nada é criado. true = constrói os eletrodos.\"}," +
                    "\"margemMm\":{\"type\":\"number\",\"minimum\":0,\"maximum\":10,\"description\":\"Quanto a pegada do eletrodo passa da caixa das faces de queima, por lado. Padrão 1.\"}," +
                    "\"unir\":{\"type\":\"boolean\",\"description\":\"Unir regiões próximas num eletrodo só quando a pegada couber num perfil de cobre. Padrão true.\"}," +
                    "\"folgaUniaoMm\":{\"type\":\"number\",\"minimum\":0,\"maximum\":200,\"description\":\"Distância máxima, em planta, entre regiões para poderem ser unidas. Padrão 5.\"}," +
                    "\"roxoNaoFresavel\":{\"type\":\"boolean\",\"description\":\"Tratar como queima as faces usinadas (roxo, estilo 16) que a fresa não alcança. Padrão false (Carlos, 2026-11-17: só o rosa queima; roxo é usinado no aço).\"}," +
                    "\"dividir\":{\"type\":[\"boolean\",\"string\"],\"description\":\"EXPERIMENTAL. Ausente ou false (padrão) = eletrodo INTEIRO por região; o juiz lista cada achado (com o GAP do Ra) com a posição na montagem. \\\"quina\\\" = divisão pelo plano da parede do canto reprovado (T6–T8). true ou \\\"guilhotina\\\" = guilhotina de borda a borda pelos raios (T2).\"}," +
                    "\"usarSelecao\":{\"type\":\"boolean\",\"description\":\"Com faces selecionadas (peça aberta ou peça na montagem), constrói UM eletrodo só com elas e avisa as faces rosa não selecionadas dentro da pegada. Padrão true; false ignora a seleção e varre a peça.\"}," +
                    "\"toleranciaAlinhamentoGraus\":{\"type\":\"number\",\"minimum\":0,\"maximum\":10,\"description\":\"Quanto o eixo de um raio pode fugir de Z ou de X/Y e ainda ganhar corte (canto com saída). Padrão 5 (decisão do Carlos, 2026-11-16); 0 desliga.\"}," +
                    "\"larguraMinimaMm\":{\"type\":\"number\",\"minimum\":0.5,\"maximum\":50,\"description\":\"Menor largura de um pedaço da divisão. Padrão 2.\"}," +
                    "\"maxPedacos\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":100,\"description\":\"Máximo de pedaços por eletrodo; acima disso a divisão é abandonada. Padrão 12.\"}," +
                    "\"profFuroM6Mm\":{\"type\":\"number\",\"minimum\":0,\"maximum\":40,\"description\":\"Ensaio: profundidade forçada do furo M6 da fixação (0 = a padrão). O furo que estoura o cobre é encurtado.\"}," +
                    "\"aplicarGap\":{\"type\":\"boolean\",\"description\":\"Recuar as faces de queima o GAP do Ra (Ra 1,6 → 0,10 mm; Ra 3,2 → 0,20 mm); a peça do eletrodo termina em ORDENADO. Padrão false: em ensaio (o recuo ainda sai com falha).\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "Botão 'Criar eletrodos' (inteligente). Numa PEÇA cria/abre a montagem de erosão '<código>_EDM.asm' (na pasta de processo do molde; sem ela, ao lado da peça) com a peça " +
                    "no zero-máquina (origem na face de fechamento, centro em X e Y). Numa MONTAGEM usa-a como está. Acha a queima em " +
                    "todas as peças — rosa '17 - EROS. CAVIDADES' (Ra 1,6) e cores de Ra; o roxo '16' é usinado e só entra com 'roxoNaoFresavel' —, " +
                    "divide por faces vizinhas, une regiões que cabem num perfil de cobre e reconhece geometria idêntica. Sem " +
                    "'confirmar' devolve só o PLANO: MOSTRE ao usuário. Com 'confirmar' constrói cada eletrodo como SÓLIDO " +
                    "(prisma sobre a pegada menos o corpo da peça) com faixa de medição, bloco e fixação, e insere em cada posição. Com faces selecionadas (e 'usarSelecao'), um eletrodo só com elas. " +
                    "Não salva a montagem."
            },
            new ToolSpec
            {
                Name = "se_criar_eletrodo_manual",
                Writes = true,
                InputSchemaJson = NoArgs,
                Description =
                    "Botão 'Criar eletrodo (manual)'. MONTAGEM ativa com a(s) FACE(s) do fundo do bolsão SELECIONADA(s) (o " +
                    "usuário clica na peça e clica de novo no mesmo ponto, ou segura Alt). Cria e posiciona UMA peça no " +
                    "centro XY e no Z mais fundo das faces, com as faces escolhidas COPIADAS para dentro dela (superfície 'Queima', " +
                    "sem vínculo com a cavidade, na cor de origem, peça em síncrono), e grava o Ra lido pela cor. Não salva a montagem."
            },
            new ToolSpec
            {
                Name = "se_nova_peca",
                Writes = true,
                Additive = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"parte\":{\"type\":\"string\",\"enum\":[\"fixa\",\"movel\",\"extracao\"],\"description\":\"Série do código: fixa = .100, movel = .200, extracao = .300. Padrão: a última usada no projeto.\"}," +
                    "\"eixoAltura\":{\"type\":\"string\",\"enum\":[\"X\",\"Y\",\"Z\"],\"description\":\"Eixo da MONTAGEM que é a altura do molde. Padrão: o gravado para o projeto (Z se nunca escolhido).\"}," +
                    "\"origem\":{\"type\":\"string\",\"enum\":[\"baixo\",\"alto\"],\"description\":\"Origem no ponto mais baixo ou mais alto das faces, no eixo de altura. Padrão: o gravado para o projeto.\"}," +
                    "\"apenasPlanejar\":{\"type\":\"boolean\",\"description\":\"true = só diz o nome e a origem que sairiam, sem criar.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "Botão 'Nova peça' (grupo Molde). MONTAGEM ativa com a(s) FACE(s) de referência SELECIONADA(s). Cria uma " +
                    "peça VAZIA codificada '<código do molde>.<NNN>.par' no próximo número livre da série da parte (fixa .100, " +
                    "móvel .200, extração .300), na pasta da montagem, e a insere com a ORIENTAÇÃO DA MONTAGEM, com a origem " +
                    "no centro das faces nos dois eixos de planta e no ponto mais baixo/alto no eixo de altura. As escolhas " +
                    "ficam gravadas para o projeto. Não salva a montagem."
            },
            new ToolSpec
            {
                Name = "se_porta_molde_plano",
                Writes = false,
                InputSchemaJson = MoldBaseArgs,
                Description =
                    "SÓ LEITURA. Plano do botão 'Porta-molde' na MONTAGEM ativa (tipos: Polimold, MUD, Babyplast — 'familia'): lê a caixa das peças do 1º nível (as selecionadas, " +
                    "se houver seleção), escolhe no catálogo Polimold de 2 placas a menor série cuja área útil X×Y comporta as peças + " +
                    "margem da refrigeração, as espessuras de P1/P2 (sub-série) pelo fundo mínimo e o curso pela altura do produto, e " +
                    "devolve o código de pedido, a pilha de placas com os furos e as conferências (área, espessuras, curso, corredor " +
                    "dos canais de refrigeração, flexão da placa suporte). Com porta-molde já existente, mostra o atual conferido com " +
                    "as peças de agora (automatico=true recalcula). Nada é alterado."
            },
            new ToolSpec
            {
                Name = "se_porta_molde",
                Writes = true,
                InputSchemaJson = MoldBaseArgs,
                Description =
                    "Botão 'Porta-molde' (grupo Molde). MONTAGEM ativa e SALVA. Cria a submontagem 'Porta Molde - <montagem>/Porta Molde.asm' " +
                    "ao lado da montagem, com uma peça ORDENADA por placa (Polimold: PBS, P1, P2, PS, espaçadores, CPE, PE, PBI; MUD/gaveta: 100, 200, 201, 301, 302; Babyplast: 100, 101, 200, 201, 300, 301; Zamak: cavaletes, fixo, móvel, paralelos, extratoras 1 e 2) guiada por " +
                    "VARIÁVEIS da peça, mais colunas, buchas e pinos de retorno (Polimold) como peças com o código do catálogo ou as peças de biblioteca do padrão (MUD/Babyplast) por referência, e a posiciona na partição. Se o porta-molde já existe, TROCA de porta-molde nas mesmas peças " +
                    "(valores das variáveis, furos refeitos só quando mudam de forma, pilha reposicionada) e regrava as peças e a " +
                    "submontagem. Rode 'se_porta_molde_plano' antes e mostre o plano. Não salva a montagem ativa."
            },
            new ToolSpec
            {
                Name = "se_refrigeracao_plano",
                Writes = false,
                InputSchemaJson = CoolingArgs,
                Description =
                    "SÓ LEITURA. Plano da refrigeração (canais/furos de refrigeração da placa do molde) na PEÇA ativa: lê as linhas retas do(s) esboço(s) 3D (da seleção, ou de " +
                    "todos), prolonga até a face os trechos que acabam em cantos dentro da placa (medido na peça), acha as bocas (chaves 'L1:I' = início da linha 1, 'L1:F' = fim), junta linhas colineares " +
                    "numa passada só e lista os furos que 'se_refrigeracao' criaria — entrada, profundidade, ponta/fundo, " +
                    "roscas — e os problemas. Mostra também as roscas de tubo da base de furos. Nada é alterado."
            },
            new ToolSpec
            {
                Name = "se_refrigeracao",
                Writes = true,
                InputSchemaJson = CoolingArgs,
                Description =
                    "Botão 'Refrigeração' (grupo Molde): fura os canais de refrigeração da placa do molde. PEÇA em modelagem ORDENADA. Cria os canais a partir das linhas do esboço " +
                    "3D: um FURO do Ø escolhido por passada de broca, no plano normal à linha na ponta de entrada (fica preso à " +
                    "linha), com sobrefuro e ponta de broca nos cruzamentos; e um furo roscado de tubo coaxial em cada ponta " +
                    "marcada como engate/tampão. Rode 'se_refrigeracao_plano' antes e mostre o plano ao usuário. Não salva."
            },
            new ToolSpec
            {
                Name = "se_duplicar_eletrodo",
                Writes = true,
                InputSchemaJson = NoArgs,
                Description =
                    "Botão 'Duplicar eletrodo'. MONTAGEM ativa com a OCORRÊNCIA de UM eletrodo já com GAP aplicado " +
                    "selecionada. Cria a cópia com o GAP no PRÓXIMO Ra da escada (desbaste) e a posiciona em TODAS as " +
                    "posições onde o original aparece. Não salva a montagem."
            },
            new ToolSpec
            {
                Name = "se_lista_corte",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "Botão 'Lista de corte', em texto. MONTAGEM ativa com as ocorrências de eletrodo selecionadas: uma linha " +
                    "por arquivo com as posições, o perfil de cobre do estoque identificado pelas medidas e a medida na " +
                    "serra já com o sobremetal. Não altera nada (a impressão continua na janela do botão)."
            },
            new ToolSpec
            {
                Name = "se_ordenar_pathfinder_plano",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "Plano do botão 'Ordenar PathFinder'. MONTAGEM ativa: a ordem atual das ocorrências do 1º nível e a ordem " +
                    "em sequência pelo código do arquivo, com os números comparados pelo valor (15335.99 < 15335.100 < 15335.101; " +
                    "posições do mesmo arquivo por :1, :2…). Diz quantas mudam de lugar. Não altera nada."
            },
            new ToolSpec
            {
                Name = "se_ordenar_pathfinder",
                Writes = true,
                Idempotent = true,
                InputSchemaJson = NoArgs,
                Description =
                    "Botão 'Ordenar PathFinder'. Reordena as ocorrências do 1º nível da MONTAGEM ativa na sequência de " +
                    "'se_ordenar_pathfinder_plano' e confere a árvore lida de volta. Só a ordem muda — posição, relações e " +
                    "arquivos ficam como estão; submontagens não são abertas. Não salva a montagem."
            },
            new ToolSpec
            {
                Name = "se_lista_modificacoes",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "Botão 'Lista de modificações', só a varredura. MONTAGEM do molde ativa: lista as peças do projeto com " +
                    "grupo \"Rev.N\" na árvore ordenada, as operações do grupo e o que o usuário já escreveu na folha. " +
                    "Não altera nada e não gera a planilha (isso continua na janela)."
            },
            new ToolSpec
            {
                Name = "se_desenho_2d_plano",
                Writes = false,
                InputSchemaJson = FaceZeroArg,
                Description =
                    "SÓ LEITURA. Plano do 'Des. 2D (Torno)' para a PEÇA torneada ativa: lê cada face (plano, cilindro, cone, " +
                    "toro) no sistema do eixo, resolve a cor pela tabela da ferramentaria (estilo de face '11 - MED CALIB', " +
                    "'20 - VEDAÇÃO'... ou o RGB) e lista as cotas que 'se_desenho_2d' criaria — posições no eixo a partir da face zero, diâmetros, " +
                    "raios, chanfros e ângulos — com a tolerância de cada uma — e o GD&T (referências A/B e quadros de 0,01). " +
                    "No fim lista as faces planas que podem ser a face zero, com o número de cada uma. Modo 'torno' ignora o que não é concêntrico; " +
                    "modo 'cdt' cota também chatos e furos axiais/radiais e lista fresamento na face e o que está fora dos limites do CDT (sem eixo Y). " +
                    "Lista também as faces internas (que irão para a vista em corte). Nada é alterado."
            },
            new ToolSpec
            {
                Name = "se_desenho_2d",
                Writes = true,
                InputSchemaJson = FaceZeroArg,
                Description =
                    "Botão 'Des. 2D' › Torno ou CDT ('modo'). Cria um DESENHO NOVO (.dft, sem salvar) da PEÇA torneada ativa a partir do template " +
                    "PanFlight: vista lateral com o eixo na horizontal e a face zero virada para a DIREITA (como no torno), vista de topo, " +
                    "isométrica e as cotas do plano — as de comprimento partindo da face zero — com a " +
                    "tolerância da cor e o GD&T das faces de precisão. Toda cota é conferida contra o 3D; a que não bate é apagada e relatada. Não altera a peça."
            },
            new ToolSpec
            {
                Name = "se_desenho_dobra",
                Writes = true,
                InputSchemaJson = QtyArg,
                Description =
                    "Botão 'Des. 2D' › Chaparia (dobra). CHAPA (.psm, ou .par com recursos de chapa) ativa e salva: cria um DESENHO NOVO " +
                    "(.dft, sem salvar) no template PanFlight — planificada deitada com a posição de cada dobra e de cada recorte em linha " +
                    "de base, furos (posição e Ø agrupado), tabela de dobras (sequência, raio, ângulo; sentido como nota quando todas " +
                    "iguais), peça dobrada de perfil com as abas e na lateral, isométrica com chamada de solda nos cantos fechados, " +
                    "caixa NOTAS (material, espessura, quantidade, furos, solda) e carimbo com título, Nº e escala (preenche título/Nº " +
                    "da peça se vazios: a peça fica ALTERADA, sem salvar). Sem padrão plano, cria um. Toda cota é conferida contra o 3D; " +
                    "a que não bate é apagada e relatada."
            },
            new ToolSpec
            {
                Name = "se_desenho_chapa",
                Writes = true,
                InputSchemaJson = QtyArg,
                Description =
                    "Botão 'Des. 2D' › Chapa plana (corte CNC/laser). PEÇA plana ativa e salva: cria um DESENHO NOVO (.dft, sem salvar) " +
                    "no template PanFlight — vista principal deitada com recortes e furos (posição e Ø) em linha de base a partir das " +
                    "bordas, comprimento, largura, vista da espessura, isométrica, caixa NOTAS (material, espessura, quantidade, nome do " +
                    "arquivo de corte, furos, canais) e carimbo (preenche título/Nº da peça se vazios: a peça fica ALTERADA, sem salvar). " +
                    "Recusa peça que não seja chapa plana (para dobrada, 'se_desenho_dobra'). Toda cota é conferida contra o 3D."
            },
            new ToolSpec
            {
                Name = "se_ficha",
                Writes = true,
                InputSchemaJson = NoArgs,
                Description =
                    "Botão 'Ficha (spec-sheet)'. GRAVA ARQUIVOS (.txt e .csv) na pasta do projeto, não altera o modelo. " +
                    "MONTAGEM ativa: uma ficha por eletrodo com Ra, pegada, blank, offset por Ra e fixação; o texto volta junto."
            },

            // ---------------------------------------------------- botões: peça
            new ToolSpec
            {
                Name = "se_criar_base",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"apenasPlanejar\":{\"type\":\"boolean\",\"description\":\"true = só dimensiona e lista os blanks que servem, sem modelar.\"}," +
                    "\"material\":{\"type\":\"string\",\"enum\":[\"Cobre\",\"CuW80\"],\"description\":\"Padrão Cobre.\"}," +
                    "\"blank\":{\"type\":\"integer\",\"minimum\":0,\"description\":\"Número do blank na lista do plano. 0 (padrão) = automático, o mais compacto.\"}," +
                    "\"afastamentoMm\":{\"type\":\"number\",\"minimum\":0,\"description\":\"Espaço entre o topo das superfícies e a base. Padrão 0.\"}," +
                    "\"alturaMm\":{\"type\":\"number\",\"minimum\":3,\"description\":\"Altura do bloco. Padrão 15.\"}," +
                    "\"fixacao\":{\"type\":\"boolean\",\"description\":\"Furos/eixo de fixação. Padrão true.\"}," +
                    "\"faixa\":{\"type\":\"boolean\",\"description\":\"Faixa de medição de 5 mm com a orientação. Padrão true.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "Botão 'Criar Base', sem a janela. PEÇA ativa em SÍNCRONO, com a superfície de queima copiada. Cria o " +
                    "bloco no blank do catálogo, a faixa de medição e a fixação. Chame primeiro com 'apenasPlanejar':true " +
                    "para ver a pegada, o bloco e os blanks numerados, e depois sem ele (com 'blank':N para fixar uma " +
                    "barra). Não salva."
            },
            new ToolSpec
            {
                Name = "se_unir_superficies",
                Writes = true,
                InputSchemaJson = NoArgs,
                Description =
                    "Botão 'Unir superfícies'. PEÇA ativa em SÍNCRONO, já com o bloco. Une a superfície de queima ao bloco " +
                    "num sólido único (fecha os vãos laterais com 'Limite' quando precisa). SÓ une: o GAP vem depois, em " +
                    "ordenado, com 'se_aplicar_gap'. Não salva."
            },
            new ToolSpec
            {
                Name = "se_aplicar_gap",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"ra\":{\"type\":\"number\",\"description\":\"Ra em µm, da tabela. Omitido = o Ra gravado na peça.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "Botão 'Aplicar GAP', sem a janela. PEÇA ativa em ORDENADO, com o corpo já unido. Aplica o offset de " +
                    "faísca do Ra (Model.FaceOffsets, editável na árvore), pinta a cor do Ra e nomeia a feature. Sem 'ra' " +
                    "usa o Ra gravado na peça; se não houver, devolve a tabela de Ra/GAP para escolher. Selecione as faces " +
                    "de queima antes, ou chame logo depois de um 'se_unir_superficies' bem-sucedido. Não salva."
            },
            new ToolSpec
            {
                Name = "se_alojamento_oring",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"apenasPlanejar\":{\"type\":\"boolean\",\"description\":\"true (PADRÃO) = só calcula e lista. false = corta.\"}," +
                    "\"arestas\":{\"type\":\"array\",\"items\":{\"type\":\"integer\",\"minimum\":1},\"description\":\"Números das arestas circulares (da lista devolvida) que viram alojamento.\"}," +
                    "\"tipo\":{\"type\":\"string\",\"enum\":[\"eixo\",\"furo\",\"face\"],\"description\":\"Omitido = o que a geometria da face sugere.\"}," +
                    "\"vedacao\":{\"type\":\"string\",\"enum\":[\"estatica\",\"reciproca\",\"rotativa\"],\"description\":\"Padrão estática.\"}," +
                    "\"elastomero\":{\"type\":\"string\",\"enum\":[\"nbr\",\"fkm\"],\"description\":\"Padrão NBR.\"}," +
                    "\"metricos\":{\"type\":\"boolean\",\"description\":\"Inclui os anéis milimétricos DL Seals (no composto escolhido). Padrão false.\"}," +
                    "\"pressao\":{\"type\":\"string\",\"enum\":[\"interna\",\"externa\"],\"description\":\"Só canal de face: lado da pressão. interna (PADRÃO) = anel apoia no Ø externo do canal; externa/vácuo = no Ø interno.\"}," +
                    "\"secaoMm\":{\"type\":\"number\",\"description\":\"Seção do cordão (d2). Omitido = cada aresta usa a que o diâmetro dela pede.\"}," +
                    "\"afastamentoMm\":{\"type\":\"number\",\"minimum\":0,\"description\":\"Eixo/furo: aresta → centro do canal, no eixo (padrão 5). Face: parede entre a aresta e o canal (padrão e mínimo 1).\"}," +
                    "\"anel\":{\"type\":\"string\",\"description\":\"Designação do anel, só com UMA aresta. Omitido = o melhor da lista. Um anel trocado à mão tem o canal desenhado PARA ELE (ver 'calculo').\"}," +
                    "\"folgaMm\":{\"type\":\"number\",\"minimum\":0,\"description\":\"Eixo/furo: folga DIAMETRAL até o conjugado (furo que recebe o eixo / eixo que entra no furo) — a altura do alojamento é medida até ele, folga maior = canal mais raso. Omitido/0 = lido em contexto de montagem, senão o mesmo Ø nominal. Face: vão entre as faces montadas.\"}," +
                    "\"pressaoBar\":{\"type\":\"number\",\"minimum\":0,\"description\":\"Pressão de trabalho (padrão 10 bar, água de refrigeração). Decide se a folga pede anel de apoio.\"}," +
                    "\"ajuste\":{\"type\":\"string\",\"description\":\"Ajuste ISO furo/eixo do pior caso (padrão H7/g6; aceita H/h/g/f nos graus 6–8). 'nenhum' desliga o pior caso.\"}," +
                    "\"tolCanalMm\":{\"type\":\"number\",\"minimum\":0,\"description\":\"Tolerância ± das cotas do canal no pior caso (padrão 0,03).\"}," +
                    "\"calculo\":{\"type\":\"string\",\"enum\":[\"auto\",\"tabela\",\"anel\"],\"description\":\"auto (PADRÃO) = recomendado pela tabela (ou pelo anel quando nenhum anel serve na tabela), anel trocado à mão pelo anel. tabela/anel forçam.\"}," +
                    "\"acabamento\":{\"type\":\"boolean\",\"description\":\"Corta o raio do fundo e a quebra de canto depois do canal (PADRÃO true). Se a SE recusar, o canal fica e a resposta diz o que faltou.\"}," +
                    "\"aceitarForaDaNorma\":{\"type\":\"boolean\",\"description\":\"Corta mesmo com alojamento fora da norma. Só com o de acordo do usuário.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "Botão 'Alojamento de O'ring', sem a janela. PEÇA ativa em ORDENADO, com a FACE de vedação selecionada " +
                    "(cilíndrica = eixo/furo, plana = de face). Lista as arestas circulares da face, numeradas, e calcula por " +
                    "ISO 3601 o anel do catálogo e o canal de cada uma (esmagamento, estiramento, preenchimento). O canal criado " +
                    "recebe o nome do anel com número de instância e é pintado de laranja (vedação). Por padrão " +
                    "só PLANEJA: mostre ao usuário e corte com 'apenasPlanejar':false. Alojamento fora da norma só é cortado " +
                    "com 'aceitarForaDaNorma':true. Não salva."
            },
            new ToolSpec
            {
                Name = "se_fechar_alojamento",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"apenasPlanejar\":{\"type\":\"boolean\",\"description\":\"Padrão true: só lista.\"}," +
                    "\"diametroMm\":{\"type\":\"number\",\"description\":\"Ø do furo do fio; exigido para fechar. 0 = só fecha, sem furo.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "Botão 'Fechar alojamento'. PEÇA em ORDENADO com UMA parede de cada alojamento passante selecionada: " +
                    "espessura de 1 mm nas paredes, exclui as faces internas (fecha, chanfro fica) e fura o fio no centro. Não salva."
            },

            // ------------------------------------------------ botões: diagnóstico
            new ToolSpec
            {
                Name = "se_sonda_malha",
                Writes = false,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"seccionamento\":{\"type\":\"boolean\",\"description\":\"Inclui o teste de seccionamento, que CRIA esboços (tenta apagar, nunca salva). Exige escrita liberada.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "Botão 'Sonda de malha' (Eng. Reversa). PEÇA ativa com a malha importada: mede o que a API de malha da " +
                    "Solid Edge entrega sobre ela (corpos de facetas, triângulos, caixa, membros da API existentes). Só lê — " +
                    "a não ser com 'seccionamento':true, que cria esboços e por isso exige a escrita liberada."
            },
            new ToolSpec
            {
                Name = "se_sonda_interpart",
                Writes = true,
                InputSchemaJson = NoArgs,
                Description =
                    "Botão 'Sonda inter-part'. MONTAGEM ativa com a ocorrência da cavidade selecionada. Testa as rotas de " +
                    "cópia de faces entre peças em peças DESCARTÁVEIS (cria documentos novos, não altera a cavidade, não " +
                    "salva a montagem) e devolve o que registrou."
            },
            new ToolSpec
            {
                Name = "se_sonda_rosca",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"ligarExibicaoRosca\":{\"type\":\"boolean\",\"description\":\"Liga a opção GLOBAL do Solid Edge 'exibir roscas' se estiver desligada. Muda a SE inteira — só com o pedido do usuário.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "Botão 'Sonda de rosca'. Cria uma PEÇA NOVA descartável (não salva) com um bloco e quatro furos M6, " +
                    "um por receita da API de rosca, e mede o Ø real de cada um. Não precisa de documento aberto."
            },
            new ToolSpec
            {
                Name = "se_gravador_iniciar",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "Botão 'Iniciar gravação'. Tira a foto das features e superfícies do documento ativo ANTES " +
                    "de o usuário fazer uma ação à mão no Solid Edge. Depois da ação, chame 'se_gravador_gravar'. Não altera nada."
            },
            new ToolSpec
            {
                Name = "se_gravador_gravar",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "Botão 'Encerrar gravação'. Compara com a foto do 'se_gravador_iniciar' e devolve o tipo e as " +
                    "propriedades das features que o usuário criou à mão — é assim que uma ação manual vira receita COM. " +
                    "Não altera nada."
            },

            // ------------------------------------------------- autonomia: ver, navegar, selecionar, COM
            new ToolSpec
            {
                Name = "se_captura",
                Writes = false,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"largura\":{\"type\":\"integer\",\"minimum\":320,\"maximum\":3840,\"description\":\"Largura em pixels. Padrão 1280.\"}," +
                    "\"altura\":{\"type\":\"integer\",\"minimum\":240,\"maximum\":2160,\"description\":\"Altura em pixels. Padrão 800.\"}," +
                    "\"ajustar\":{\"type\":\"boolean\",\"description\":\"true = enquadra o modelo (ou a folha) inteiro antes (Fit) — MUDA o zoom que o usuário deixou e deixa o documento marcado como ALTERADO (Dirty). Padrão false.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "OLHOS — captura de tela (screenshot): devolve uma IMAGEM da janela ativa da Solid Edge (peça ou montagem), como o usuário a está vendo — " +
                    "cores, o que está oculto, o que está selecionado/realçado. Use para conferir o resultado de uma operação " +
                    "em vez de confiar só no 'deu certo', e para entender um modelo antes de mexer. Não altera o modelo " +
                    "(com 'ajustar' muda só o zoom). Em desenho (.dft), captura a folha ativa."
            },
            new ToolSpec
            {
                Name = "se_documentos",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "Lista os documentos ABERTOS na Solid Edge: nome, tipo (peça/montagem/desenho), caminho, se tem alterações " +
                    "não salvas e qual é o ativo. Inclui os abertos em contexto por uma montagem. É o ponto de partida para " +
                    "'se_ativar_documento' e 'se_fechar_documento'. Não altera nada."
            },
            new ToolSpec
            {
                Name = "se_ativar_documento",
                Writes = false,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"nome\":{\"type\":\"string\",\"description\":\"Nome do documento (ex.: 15428.asm), caminho completo ou o índice de 'se_documentos'.\"}}," +
                    "\"required\":[\"nome\"],\"additionalProperties\":false}",
                Description =
                    "Torna ATIVO um documento que já está aberto (troca a janela em foco). Quase toda ferramenta age no " +
                    "documento ativo e exige um tipo específico — esta é a forma de atender o pré-requisito sem pedir ao " +
                    "usuário para clicar. Não altera o modelo; a seleção não acompanha a troca."
            },
            new ToolSpec
            {
                Name = "se_abrir_documento",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"arquivo\":{\"type\":\"string\",\"description\":\"Caminho completo do .par, .asm, .psm ou .dft.\"}}," +
                    "\"required\":[\"arquivo\"],\"additionalProperties\":false}",
                Description =
                    "Abre um arquivo na Solid Edge e o deixa ativo (se já estiver aberto, só ativa). Os avisos da SE ficam " +
                    "desligados durante a abertura, para uma caixa de diálogo não travar a chamada. RECUSA enquanto qualquer " +
                    "documento estiver em edição EM CONTEXTO numa montagem — abrir/fechar nessa situação já apagou o corpo " +
                    "de um eletrodo."
            },
            new ToolSpec
            {
                Name = "se_fechar_documento",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"nome\":{\"type\":\"string\",\"description\":\"Nome, caminho completo ou índice de 'se_documentos'.\"}," +
                    "\"salvar\":{\"type\":\"boolean\",\"description\":\"true = salva antes de fechar. Padrão false.\"}," +
                    "\"descartar\":{\"type\":\"boolean\",\"description\":\"true = fecha JOGANDO FORA as alterações não salvas. Padrão false.\"}}," +
                    "\"required\":[\"nome\"],\"additionalProperties\":false}",
                Description =
                    "Fecha um documento aberto. Documento com alterações não salvas só fecha com 'salvar' ou 'descartar' " +
                    "explícito — sem um dos dois a ferramenta recusa, para nunca perder trabalho por omissão. Use para " +
                    "limpar as peças de teste que você mesmo criou. Recusa, como o 'se_abrir_documento', enquanto houver peça em contexto."
            },
            new ToolSpec
            {
                Name = "se_rascunhos",
                Writes = false,
                InputSchemaJson = NoArgs,
                Description =
                    "Rascunhos do agente: lista os documentos que a ponte criou nesta sessão da SE (por 'se_modelar' ou " +
                    "'se_com_chamar') e que nunca foram salvos, com o estado de cada um. Não altera nada."
            },
            new ToolSpec
            {
                Name = "se_limpar_rascunhos",
                Writes = true,
                Idempotent = true,
                InputSchemaJson = NoArgs,
                Description =
                    "Limpa os rascunhos do agente: fecha SEM SALVAR só os documentos que a ponte criou nesta sessão da SE " +
                    "('se_modelar', 'se_com_chamar') e que continuam nunca salvos. Documento do usuário, ou rascunho que o " +
                    "usuário salvou, não é fechado. Use no fim de todo experimento. Recusa enquanto houver peça em contexto."
            },
            new ToolSpec
            {
                Name = "se_selecionar",
                Writes = false,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"ocorrencias\":{\"type\":\"array\",\"items\":{\"type\":[\"string\",\"integer\"]},\"description\":\"MONTAGEM: ocorrências do 1º nível, pelo nome (15428.203.par:2) ou pelo índice de 'se_arvore'.\"}," +
                    "\"caminhos\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Qualquer objeto, por caminho COM (mesma sintaxe de 'se_com_ler'): face, aresta, feature, esboço... Ex.: doc.Models.Item(1).Body.Faces(1).Item(3).\"}," +
                    "\"limpar\":{\"type\":\"boolean\",\"description\":\"Limpa a seleção anterior antes. Padrão true.\"}}," +
                    "\"additionalProperties\":false}",
                Description =
                    "MÃOS: põe objetos no conjunto de seleção do documento ativo (SelectSet), como se o usuário tivesse clicado. " +
                    "Várias ferramentas agem 'no que está selecionado' (se_medir_selecao, se_inspecionar_selecao, " +
                    "se_coordenadas, se_criar_base, se_unir_superficies...) — com esta o agente monta a seleção sozinho. Sem " +
                    "argumentos, só limpa. Não altera o modelo; o que foi selecionado aparece realçado em 'se_captura'."
            },
            new ToolSpec
            {
                Name = "se_com_ler",
                Writes = false,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"caminho\":{\"type\":\"string\",\"description\":\"Caminho a partir de uma raiz: app (Application), doc (documento ativo), sel (SelectSet), janela (janela ativa), docs (Documents) ou $N (objeto devolvido antes). Passos separados por ponto; índice entre parênteses ou colchetes; texto entre aspas simples. Ex.: doc.Models.Item(1).Body.Faces(1).Count · docs[2].Name · sel[1].Geometry.Radius · doc.Occurrences.Item(5).OccurrenceFileName\"}," +
                    "\"profundidade\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":2,\"description\":\"Se o resultado for um objeto: lista as propriedades com valor e os métodos (0 = só ele; 1–2 = expande as coleções filhas). Omitido = só diz o tipo.\"}," +
                    "\"assinaturas\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Nomes de métodos cuja assinatura real (parâmetros, pela typelib do objeto vivo) deve ser devolvida.\"}}," +
                    "\"required\":[\"caminho\"],\"additionalProperties\":false}",
                Description =
                    "LEITURA LIVRE da API COM da Solid Edge viva: anda por um caminho de propriedades e devolve o valor " +
                    "(número, texto, lista) ou, se for um objeto, o tipo COM real e um identificador $N para reusar. É a " +
                    "ferramenta para responder qualquer pergunta sobre o modelo que não tenha ferramenta própria, e para " +
                    "descobrir a API de verdade (propriedades, métodos e assinaturas) em vez de supor. Só LÊ propriedade: " +
                    "nenhum método é executado, exceto Item. Comprimentos vêm em METROS, coleções começam em 1. Não altera nada."
            },
            new ToolSpec
            {
                Name = "se_com_chamar",
                Writes = true,
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{" +
                    "\"caminho\":{\"type\":\"string\",\"description\":\"O OBJETO onde chamar, na sintaxe de 'se_com_ler' (ex.: doc, doc.Models.Item(1), $3).\"}," +
                    "\"membro\":{\"type\":\"string\",\"description\":\"Nome do método (ou da propriedade, com 'definir').\"}," +
                    "\"args\":{\"type\":\"array\",\"description\":\"Argumentos na ordem da assinatura. Inteiro vira int, decimal vira double, null = opcional omitido. Formas explícitas: {\\\"ref\\\":\\\"caminho\\\"} objeto COM · lista TIPADA (membro que recusa object[], ex. CopySurfaces.Add): {\\\"tipo\\\":\\\"Face\\\",\\\"refs\\\":[\\\"c1\\\",..]} ou {\\\"tipo\\\":\\\"Face\\\",\\\"todos\\\":\\\"caminho da coleção\\\"} (Face, Edge, Vertex, Body, Occurrence) · {\\\"double\\\":0} · {\\\"int\\\":1} · {\\\"doubles\\\":[..]} · {\\\"ints\\\":[..]} · {\\\"textos\\\":[..]} · {\\\"nulo\\\":true} · saída (o tipo tem de bater com o da assinatura): {\\\"out\\\":\\\"double\\\"} / int / bool / texto para escalar, {\\\"out\\\":\\\"doubles\\\",\\\"n\\\":3}, {\\\"out\\\":\\\"ints\\\",\\\"n\\\":2}, {\\\"out\\\":\\\"valor\\\"} para VARIANT/objeto.\"}," +
                    "\"definir\":{\"type\":\"boolean\",\"description\":\"true = atribui a propriedade 'membro' com o único valor de 'args'. Padrão false = chama o método.\"}}," +
                    "\"required\":[\"caminho\",\"membro\"],\"additionalProperties\":false}",
                Description =
                    "CHAMADA LIVRE na API COM: executa qualquer método ou define qualquer propriedade de um objeto da Solid " +
                    "Edge. Devolve o retorno (objeto vira $N, utilizável no próximo caminho) e os parâmetros de saída. É o que " +
                    "permite fazer o que nenhuma ferramenta dedicada cobre — e por isso NADA aqui é conferido: confira a " +
                    "assinatura antes com 'se_com_ler' (assinaturas), lembre que comprimentos são em METROS, que parâmetro " +
                    "[in,out] precisa do array já alocado ({\"out\":\"doubles\",\"n\":3}), e que um Add que não levanta erro " +
                    "pode ter falhado (leia Status e meça depois). Não troque o ambiente de modelagem no meio de uma operação."
            }
        };

        public static ToolSpec Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (ToolSpec t in All)
                if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }
    }
}
