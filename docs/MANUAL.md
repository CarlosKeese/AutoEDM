# AutoEDM — Manual de funcionamento

> **O que é:** o manual único do projeto — a camada COM, as duas APIs (Core e MCP), a skill `solid-edge-com` e as 27 funcionalidades entregues, com as regras de negócio e seus valores exatos.
> **Para quem:** quem vai manter ou estender o AutoEDM (pessoa ou agente), e quem precisa saber *por que* um número é aquele antes de mudá-lo.
> **Como ler:** cada afirmação traz `arquivo:linha`. O código é a fonte da verdade; quando este manual divergir dele, o código vence e o manual é que está errado.
> **Levantado em:** 2026-09-21, contra o commit `20c58ee`. Conferido nesta data: 25 botões na ribbon, 12 ferramentas MCP (3 de escrita), 369 casos de teste, `GuiVersion = 16`.

---

## Índice

| Parte | Assunto |
|---|---|
| [0](#parte-0--o-terreno) | O terreno: projetos, glossário, onde ficam os arquivos |
| [1](#parte-1--com-a-camada-solid-edge) | **COM** — conexão, registro, ciclo de vida, geometria, escopos, armadilhas |
| [2](#parte-2--api-o-core-e-a-ponte-mcp) | **API** — o Core em C# e as 12 ferramentas MCP |
| [3](#parte-3--a-skill-solid-edge-com) | **SKILL** — `solid-edge-com`: o que impõe e quando carrega o quê |
| [4](#parte-4--funcionalidades) | **Funcionalidades** — os 27 comandos e suas regras de negócio |
| [5](#parte-5--operação) | Operação — build, registro, deploy, o ciclo com a SE aberta |
| [A](#apêndice-a--estado-da-documentação-2026-09-21) | Apêndice — estado da documentação |

---

# Parte 0 — O terreno

## 0.1 O que o AutoEDM é

Um add-in COM que vive **dentro do processo da Solid Edge** (`Edge.exe`) e automatiza o trabalho de ferramentaria de moldes: eletrodos de EDM, corte a fio, alojamento de anel de vedação, listas de corte e a folha de revisões. Cinco projetos na solução:

| Projeto | Alvo | Papel |
|---|---|---|
| `AutoEDM.Core` | `net472` **+** `net8.0-windows` | Toda a lógica. Multi-target porque o add-in exige Framework e o servidor MCP exige .NET moderno — o contrato e o catálogo são escritos uma vez só |
| `AutoEDM.AddIn` | `net472` | A ribbon, as janelas, o hospedeiro da ponte. É o artefato principal |
| `AutoEDM.Register` | `net472` | Registra o add-in em `HKCU` e faz o deploy para `%LOCALAPPDATA%` |
| `AutoEDM.Mcp` | `net8.0-windows` | Servidor MCP em stdio; fala com o add-in por named pipe |
| `AutoEDM` | `net472` | GUI de depuração, fora do CAD |

**Restrição de linguagem:** C# **7.3** no `Core` — sem `switch` de expressão, sem `new` de tipo-alvo, sem tupla nomeada atravessando `dynamic` (o nome do elemento não existe em runtime).

**Convenção de idioma** (`CONTRIBUTING.md`): identificadores em inglês, tudo que a pessoa lê — mensagem, log, comentário — em português.

## 0.2 Glossário

| Termo | O que é |
|---|---|
| **Eletrodo** | Peça de cobre que queima a cavidade por EDM. Sai subdimensionada pelo GAP |
| **GAP** (faísca) | Folga entre eletrodo e aço. Depende do Ra desejado: de 0,05 a 0,30 mm |
| **Ra** | Rugosidade alvo em µm. Determina o GAP e, no AutoEDM, é codificado por **cor de face** |
| **Blank** | Barra de cobre bruta do estoque, de seção padronizada. **Não leva sobremetal** |
| **Bloco / holder** | Corpo do eletrodo acima da queima; é por ele que a máquina segura |
| **Faixa de medição** | Degrau menor no topo do bloco, com chanfro de orientação, usado para zerar |
| **Pegada** | Caixa envolvente XY da região de queima |
| **Desbaste × acabamento** | Dois eletrodos do mesmo detalhe em Ra diferentes; o de desbaste é o mais grosso |
| **Postiço** | Inserto do molde |
| **WEDM** | Corte a fio. O AutoEDM exporta o perfil em `.igs`, um por altura Z, e gera o programa ISO da GF CUT 20 a partir da peça de corte `CUTnn` |
| **Pitágoras** | O CAM de corte a fio da casa, consumidor final dos `.igs` |
| **Síncrono × ordenado** | Os dois ambientes de modelagem da SE. Métodos COM **diferentes**; o AutoEDM nunca troca no meio de uma operação — só `se_trocar_ambiente`, como passo à parte |
| **Ponte** | O named pipe que liga um agente à Solid Edge viva |

## 0.3 Onde ficam os arquivos

| O quê | Onde |
|---|---|
| Add-in instalado (CodeBase registrado) | `%LOCALAPPDATA%\AutoEDM\addin` |
| Configuração | `%LOCALAPPDATA%\AutoEDM\config.json` |
| Log da sessão | `%LOCALAPPDATA%\AutoEDM\logs\AutoEDM_{yyyyMMdd_HHmmss}.log` |
| Mapa da API COM (cumulativo) | `%LOCALAPPDATA%\AutoEDM\logs\SE_API_dump_<versão>.txt` |
| Catálogo de anéis de vedação | `%LOCALAPPDATA%\AutoEDM\oring-catalog.txt` |
| Eletrodos gerados | subpasta `Eletrodos` ao lado da montagem |
| Perfis WEDM | pasta da peça, `{peça} Z = XX.XX.igs` |
| Programa CUT 20 | pasta da peça de corte, `{peça}_wedm.cutNN_autoedm.ISO` |
| Perfil da máquina (CUT 20) | `%LOCALAPPDATA%\AutoEDM\wedm\cut20.json`, opcional; sem ele vale o modelo embutido (formato da amostra do Pitágoras) |
| Folha de revisões | `.xlsx` onde o usuário escolher; estado em `{montagem}_revisoes.json` ao lado da montagem |

---

# Parte 1 — COM (a camada Solid Edge)

Toda a integração é **late binding com `dynamic`**: compila e roda sem as type libraries da SE instaladas (`src/AutoEDM.Core/Com/SolidEdgeConnector.cs:11-15`). O preço é que nenhum erro de assinatura aparece na compilação — daí a regra-mãe do projeto: **nunca inventar assinatura**; introspeccionar antes de chamar.

## 1.1 Conexão

| Cenário | Como |
|---|---|
| Fora do CAD (console, GUI de depuração) | `new SolidEdgeConnector().Connect(...)` — registra o message filter, procura na ROT, e só então inicia instância nova |
| Dentro do add-in | `SolidEdgeConnector.Attach(app)` — o `Application` chega pronto no `OnConnection` |

`Marshal.GetActiveObject` não existe no .NET moderno; há P/Invoke próprio de `CLSIDFromProgID` + `GetActiveObject` em `src/AutoEDM.Core/Com/ComInterop.cs:19-45`. O `PreserveSig=false` converte `MK_E_UNAVAILABLE (0x800401E3)` em `COMException`, lido como "nenhuma SE rodando" (`SolidEdgeConnector.cs:185-190`).

**A thread tem de ser STA** (`SolidEdgeConnector.cs:23-24`). No add-in tudo já roda na thread da própria SE.

## 1.2 As leis invioláveis

Seis restrições que, violadas, **não estouram exceção — produzem resultado errado em silêncio**:

| # | Lei | Onde |
|---|---|---|
| 1 | **A API é em METROS e RADIANOS**; o domínio é em milímetros. Converter só por `Units.MmToM` / `Units.MToMm` — nunca `/1000.0` solto | `Model/Units.cs:3-22` |
| 2 | **Toda coleção COM é 1-based** | marcado `// 1-based` em cada laço |
| 3 | **x64 obrigatório**, **STA obrigatório** | `Directory.Build.props`, `AutoEDM.Register/Program.cs:20` |
| 4 | **Parâmetro `[out]` exige `ParameterModifier`** marcando by-ref; sem isso a leitura volta **vazia**, sem erro | `Selection/FaceGeometry.cs:238-249` |
| 5 | **Array passado ao COM tem de ser TIPADO** (`SolidEdgeGeometry.Face[]`, `SolidEdgePart.Profile[]`). `object[]` marshala como `SAFEARRAY(VARIANT)` e a SE rejeita | `Electrode/BlankModeler.cs:16-17` |
| 6 | **O message filter é obrigatório** em processo externo: sem ele qualquer operação demorada derruba a chamada com `RPC_E_CALL_REJECTED` | `Com/OleMessageFilter.cs:6-19` |

Sobre ângulos **não há regra única**: `GetTransform` devolve radianos, `HoleData.BottomAngle` é em **graus**, e só `ThreadTaperAngle` volta a ser radiano (`BlankModeler.cs:706-707`). Confira a propriedade, não o objeto.

## 1.3 Ciclo de vida dos objetos COM

A regra está escrita em `Com/ComLifetime.cs:6-17`:

> Cada acesso via `dynamic` cria um RCW que segura uma referência do lado do CAD. Num laço sobre milhares de faces sem soltar, a SE acumula memória e handles e pode não fechar direito.

**Quem obtém, libera:**
- **Libere** o que você enumerou e descartou num laço quente — faces reprovadas, corpos, coleções temporárias.
- **NUNCA** libere o que o chamador ainda vai usar (a face vencedora), nem o `Application`, nem o documento ativo.

`ComLifetime.Release(o)` só age se `Marshal.IsComObject(o)` e nunca lança. `ComLifetime.Scoped(o)` devolve um descartável para `using`.

`Marshal.FinalReleaseComObject` no `Application` **só quando o AutoEDM iniciou a instância** — num add-in in-process o `Application` pertence à Solid Edge (`SolidEdgeConnector.cs:262-267`).

### Proxies mortos — a outra metade

Depois de um `Feature.Add` a peça regenera, e a chamada seguinte pode falhar:

| HRESULT | Quando | Tratamento |
|---|---|---|
| `0x80010114` "o objeto não existe" | logo após um `Add` bem-sucedido | `RetryStaleCom` com backoff `{200, 400, 800, 1500}` ms — uma retentativa de 250 ms **não bastava** (`BlankModeler.cs:956-982`) |
| `RPC_E_DISCONNECTED (0x80010108)` | após `Holes.AddSync`; ao trocar `ModelingMode` | re-adquirir `app.ActiveDocument` e reconstruir plano e perfil a partir dele |

Passar um `dynamic` como **argumento** amarra o call site ao proxy **antes** de o método rodar — com o proxy morto isso lança `RPC_E_DISCONNECTED` sem sequer entrar no método. Daí o cast `(object)` em `Sealing/ORingGrooveModeler.cs:214-219`.

## 1.4 Geometria: os padrões de acesso

**Caminho canônico até as faces:**

```
PartDocument.Models → Model.Item(i) → Model.Body → Body.Faces[queryType] → Face
```

`Body.Faces` é **indexada por tipo de consulta de topologia**, não por posição, e o valor de `igQueryAll` **varia entre versões da SE**. O projeto validou `1` no SE 2023 e fixou `FaceSelector.ForcedFaceQueryType = 1` (`Selection/FaceSelector.cs:40-52`); pôr `null` reativa a sondagem automática em outra versão.

**Caixa envolvente** (`Selection/FaceGeometry.cs`) — três executores, com ordens diferentes de propósito:

| Método | Ordem das tentativas | Por quê |
|---|---|---|
| `TryGetRangeMm` | `GetRange` → `GetExactRange` → varredura de vértices | quem agrupa detalhe por proximidade prefere errar **para maior** |
| `TryGetExactRangeMm` | `GetExactRange` primeiro | em aresta **B-spline** o `GetRange` infla a caixa **±0,005 mm**; o exato dá Δ=0,00000 mm (medido 2026-09-15) |
| `TryGetBodyRangeMm` | o corpo inteiro | rede de segurança: o bbox por-face perde faces ilegíveis e já subestimou o topo Z em 0,2 mm. Usado só para **expandir**, nunca encolher |

**Identidade de face:** `Face.ID`, lido com `Convert.ToString` porque o tipo não é assumido. É a chave do mapa `faceID → cor` (`FaceSelector.cs:265`) e o que liga a face de uma feature à face do corpo — é assim que a folha de revisões pinta o que mudou.

**Cor de face — três camadas, nesta ordem** (`FaceSelector.EnumerateColoredFaces`):
1. `face.Style.Diffuse{Red,Green,Blue}` — canais 0..1.
2. `Face.GetRGBAVals([out] R,G,B,A)` — é a cor do **corpo**.
3. **Mapa por FEATURE** — a cor aplicada pelo menu de pintura da SE **não aparece** em nenhuma das duas; só em `feature.GetStyle()`. A cor de feature sobrepõe a do corpo (`FaceSelector.cs:211-280`).

Para **pintar**, o caminho é `Body.SetFacesStyle`: escrever em `Face.Style.Diffuse*` falha em silêncio porque `Face.Style` vem nulo. Só faces entram (a seleção costuma trazer um item que não é face), uma chamada por corpo, e o resultado é conferido lendo `Face.Style.StyleName` de volta (`Electrode/FaceColorPainter.cs`).

**Aresta** não se pega pelo `SelectSet`: a ferramenta Selecionar da SE, em ambiente de peça, só localiza face e feature. É preciso um comando **nosso** com filtro de localização — `Application.CreateCommand` → `Command.Start()` → `Mouse.AddToLocateFilter` → evento `MouseClick`, cujo último argumento **é** o objeto clicado (`Core/Interaction/SePicker.cs:7-26`).

## 1.5 Os três escopos

### `SketchScope` (`IDisposable`) — o dono dos esboços temporários

Garante que todo esboço e plano criado por código seja apagado no fim, **conferido pela contagem da coleção** e, se resistir, logado como ERRO com instrução ao usuário.

Existe por três motivos concretos (`Com/SketchScope.cs:12-29`): (a) `ProfileSets.Add()` cria esboço **ORDENADO mesmo em peça síncrona** — consumido por um recurso síncrono, vira órfão que a interface da SE se recusa a apagar; (b) cada corte criava até cinco esboços, e não dá para juntá-los porque **um `ProfileSet` aceita UM perfil** (o segundo `Profiles.Add` dá `E_FAIL`); (c) todos os `Delete()` estavam em `catch` mudo.

- `AddProfileSet()` — use sempre, em vez de `doc.ProfileSets.Add()`.
- **`Release(item)`** — tira do escopo: o item **fica** na peça. Em ambiente ordenado, esboço e plano são **filhos do recurso**; apagá-los mata o recurso recém-nascido.
- `DeleteVerified(...)` — um `Delete()` que não lança **pode não ter apagado nada**; confira contando a coleção antes e depois.

### `ModelingEnvironment` — uma porta, não um escopo

**Premissa do projeto** (`Com/ModelingEnvironment.cs:17-37`): **nenhum comando troca o `ModelingMode` da peça do usuário.** A troca reconstrói o corpo e transforma toda Face/Edge já lida em proxy morto — era o bug do "Aplicar GAP".

Em vez de trocar, **cada comando declara** o ambiente que exige. Na ribbon isso é a tabela `Specs` (`ElectrodeRibbon.cs:982-1032`), aplicada em dois níveis: um relógio de 750 ms mantém o botão **cinza** no ambiente errado, e o clique ainda passa por `AllowedHere(..., explain: true)`, que explica em vez de só falhar.

### `EditInPlaceScope` — ⚠ não usar em produção

Documenta uma **premissa falsa**, confirmada em ~11 runs: `Occurrence.Activate = true` **NÃO** entra em edição in-place — é a flag de carga da ocorrência. Os sinais reais são `AssemblyDocument.ModelingInAssembly` e `.InPlaceActivated`. Consequência: **Inter-Part Copy por COM está bloqueada**, e o fluxo real cria o eletrodo como peça standalone + `AddByFilename` + `PutOrigin`. A classe sobrevive só para experimentos.

## 1.6 Receita mínima

O menor trecho que respeita as convenções da casa: abrir, pegar uma face, medir e criar geometria.

```csharp
// Fora do add-in: Connect() registra o OleMessageFilter e lê a ROT. Thread STA.
// Dentro do add-in: SolidEdgeConnector.Attach(app) — o Application é da SE e NÃO se libera.
using (var connector = new SolidEdgeConnector())
{
    dynamic app = connector.Connect(startIfNotRunning: true, makeVisible: true);
    dynamic doc = connector.OpenDocument(@"C:\jobs\cavidade.par");

    // Porta de ambiente: sketch + extrusão é receita SÍNCRONA. Nunca trocar o modo no meio.
    if (!ModelingEnvironment.Require(doc, ModelingEnv.Synchronous, "Receita mínima")) return;

    dynamic models = doc.Models;
    dynamic model  = models.Item(1);   // 1-based
    dynamic body   = model.Body;       // referência COM própria: sobrevive ao Model
    dynamic faces  = body.Faces[1];    // INDEXADA POR QUERY TYPE (1 = igQueryAll no SE 2023)

    object face = null;
    int n = (int)faces.Count;
    for (int i = 1; i <= n; i++)       // 1-based
    {
        object f = faces.Item(i);
        if (face == null) face = f;    // a que fica viva é do chamador
        else ComLifetime.Release(f);   // laço quente: solte o que descartou
    }
    ComLifetime.Release((object)faces);
    ComLifetime.Release((object)model);
    ComLifetime.Release((object)models);

    // [out] em late binding exige ParameterModifier — FaceGeometry encapsula isso E o mm.
    double[] minMm, maxMm;
    if (!FaceGeometry.TryGetRangeMm(face, out minMm, out maxMm)) return;  // nunca chute um range

    double hx = Units.MmToM(maxMm[0] - minMm[0]) / 2.0;
    double hy = Units.MmToM(maxMm[1] - minMm[1]) / 2.0;
    double cx = Units.MmToM((minMm[0] + maxMm[0]) / 2.0);
    double cy = Units.MmToM((minMm[1] + maxMm[1]) / 2.0);

    using (var scope = new SketchScope(doc, "Receita mínima"))
    {
        dynamic profileSet = scope.AddProfileSet();                          // nunca doc.ProfileSets.Add()
        dynamic profile    = profileSet.Profiles.Add(doc.RefPlanes.Item(1)); // UM perfil por ProfileSet

        dynamic lines = profile.Lines2d;
        lines.AddBy2Points(cx - hx, cy - hy, cx + hx, cy - hy);
        lines.AddBy2Points(cx + hx, cy - hy, cx + hx, cy + hy);
        lines.AddBy2Points(cx + hx, cy + hy, cx - hx, cy + hy);
        lines.AddBy2Points(cx - hx, cy + hy, cx - hx, cy - hy);
        profile.End(1);                                                      // 1 = perfil FECHADO

        // Array TIPADO: object[] viraria SAFEARRAY(VARIANT) e a SE rejeita.
        var arr = new SolidEdgePart.Profile[] { (SolidEdgePart.Profile)profile };

        ((object)doc.Models).GetType().InvokeMember(
            "AddFiniteExtrudedProtrusion", BindingFlags.InvokeMethod, null, doc.Models,
            new object[] { 1, arr, 2, Units.MmToM(10.0) });   // side: 1=-normal, 2=+normal, 3=simétrico
        // Em ORDENADO seria scope.Release(profileSet): lá o esboço é filho do recurso.
    }

    ComLifetime.Release(face);
}
```

No add-in, troque o bloco de conexão por `Attach` e ponha o corpo dentro do wrapper `Run(...)` (`ElectrodeRibbon.cs:1137-1154`), que já confere documento e ambiente, loga início e fim, e captura tudo em `Fail`: **nenhuma exceção deve subir para a Solid Edge**.

## 1.7 Armadilhas — sintoma → causa → correção

As que custaram rodada de teste. A tabela completa (25 linhas) está na skill, em `errors.md`.

| Sintoma | Causa | Correção |
|---|---|---|
| `[out]` volta vazio (`Face.GetRange` zerado, cavidade sempre em 0,0,0) | late binding não popula `[out]` sozinho | `ParameterModifier` by-ref; placeholder `new double[0]` — `double[3]` semeado dá `DISP_E_TYPEMISMATCH` |
| `DISP_E_TYPEMISMATCH` passando array | `object[]` = `SAFEARRAY(VARIANT)` | array tipado |
| `DISP_E_TYPEMISMATCH` passando `null` | vira `VT_EMPTY`, não `VT_DISPATCH` nulo | `new DispatchWrapper(null)` |
| `Add` "deu certo" e a geometria está errada | a SE não lança em feature falha, e ainda mescla os **defaults de diálogo salvos** do usuário | checar `Status == igFeatureOK (1216476310)` como uint32; `IgnoreSavedDefaultValues = true`; **medir** a geometria |
| Rastro de features vermelhas ao repetir um `Add` | a SE não faz rollback | `Delete()` entre tentativas |
| `0x80010114` logo após um `Add` | a regeneração desconectou o proxy | retry com backoff; recriar refs de coleção (não cachear `model.Holes`) |
| `RPC_E_DISCONNECTED` dentro do próprio binder `dynamic` | um dos **argumentos** é proxy morto | tipar os locais; nunca apagar a única coisa que referencia um plano recém-criado |
| Furo M6 sai liso, sem rosca | `HoleType` de furo roscado é `igRegularHole (33)`, **não** `igTappedHole (37)` — o 37 é `TreatmentType`; errado, a SE cai nos defaults salvos em silêncio | usar 33. Custou meses de M6 sem rosca |
| `Documents.Open` devolve **null** após um `File.Copy` | a cópia byte a byte carrega o ID interno do original | `SaveCopyAs` — **nunca** `SaveAs`, que renomeia o documento dentro da montagem do usuário |
| `E_INVALID_MODELING_MODE`, ou no-op silencioso | método da família errada (`AddThickenFeature` só existe em ordenado) | ramificar por `ModelingMode` |
| `TypeInitializationException` no `System.Text.Json` dentro do add-in | hospedado pelo `Edge.exe`, o `.config` que vale é o **da SE**, sem os binding redirects | `AssemblyRedirect` no `AssemblyResolve` (ver §5.2) |
| `RuntimeBinder: não contém definição para 'ToList'` | LINQ sobre retorno de chamada `dynamic`; o DLR não acha métodos de extensão | variável local tipada quebra a cadeia |
| Ribbon não muda depois de alterar o XML | a SE cacheia o layout por add-in | incrementar `AddInEx.GuiVersion` |
| O código novo não roda | a SE carrega do CodeBase registrado, não do `bin/` | `tools\deploy-dev.ps1` com o `Edge.exe` fechado |
| Corte bom reprovado ("não vingou") e, depois, `E_FAIL` em tudo na peça | peça em contexto com `Body.Faces` → `E_FAIL`; a contagem `-1 > -1` reprovava, e a limpeza apagava o esboço **pai** do corte (feature quebrada → cascata) | contagem ilegível ≠ zero: vale o `Status`; nunca apagar o esboço de uma feature que existe (2026-10-23) |

---

# Parte 2 — API: o Core e a ponte MCP

O AutoEDM tem **duas superfícies de programação**: o `AutoEDM.Core` em C#, usado pela ribbon e por quem escreve código novo; e as **12 ferramentas MCP**, usadas por um agente conversando com a Solid Edge viva.

## 2.1 A API do Core — pontos de entrada por tarefa

Todo namespace do Core é `AutoEDM.<pasta>`. Os pontos de entrada que valem conhecer:

| Tarefa | Chamada |
|---|---|
| Conectar / anexar | `Com.SolidEdgeConnector.Connect` / `.Attach` |
| Declarar ambiente exigido | `Com.ModelingEnvironment.Require(doc, env, what)` |
| Converter unidade | `Model.Units.MmToM` / `.MToMm` |
| Soltar RCW | `Com.ComLifetime.Release` / `.Scoped` |
| Esboço temporário | `new Com.SketchScope(doc, what)` |
| Ler faces por cor | `Selection.FaceSelector.SelectByRaColorMap` / `.SelectByColor` |
| Medir face / aresta | `Selection.FaceGeometry.TryGetRangeMm` / `.TryGetExactRangeMm`; `Selection.EdgeGeometry` |
| Analisar eletrodos por Z | `Electrode.ElectrodeBuilder.AnalyzeElectrodesByZWithSource` |
| Criar eletrodos | `Electrode.ElectrodeBuilder.CreateElectrodesWithBlank` / `.CreateElectrodeFromSelection` |
| Dimensionar bloco | `Electrode.SurfaceBlockBuilder.Plan` → `.Build` |
| Aplicar GAP | `Electrode.SurfaceBlockBuilder.ApplyGapToUnitedSurfaces` |
| Planejar corte de barra | `Electrode.SawCutPlanner.Identify` / `.ForBlank` |
| Varrer revisões | `Revisions.RevisionScanner.Scan` |
| Gerar a folha `.xlsx` | `Reporting.ChangeReportXlsx.Build` → `Reporting.Xlsx.XlsxWriter.Save` |
| Curvas e perfis de corte a fio | `Wedm.SurfaceRimCurveBuilder.Build`; `Wedm.WedmProfileExporter.Export` |
| Alojamento de vedação | `Sealing.ORingGrooveCalculator.Rank`/`.Compute` → `Sealing.ORingGrooveModeler.Cut` |
| Reconhecer malha | `Reverse.SurfaceRecognizer.Recognize` (puro, sem COM) → `Reverse.SurfaceReport.Format`/`.Identify` |
| Malha → sólido | `Reverse.PrismaticSection.Plan` → `Reverse.BoundaryCorrections.Plan` → `Reverse.PrismaticBuilder.Build` → `Reverse.PrismaticReport.Format` |
| Ponto dentro da malha / desvio | `Reverse.MeshSolid.Winding`; `Reverse.MeshDeviation.Compute` (puros) |
| Introspeccionar objeto vivo | `Com.ComDiagnostics.DumpObject` |
| Configuração | `Config.AutoEdmConfig.Load()` |

**Divisão de responsabilidade:** a lógica pura (tabelas, cálculo, formatação) fica no Core e **é testável sem CAD** — é por isso que existem 369 testes. O que toca COM fica isolado nos arquivos que dizem isso no nome (`*Modeler`, `*Builder`, `*Scanner`, `*Probe`).

## 2.2 A ponte MCP — arquitetura

```
Claude Code (agente)
   │  JSON-RPC 2.0, uma mensagem por LINHA, em stdio
   ▼
AutoEDM.Mcp.exe                       processo separado, net8.0-windows, x64
   │  BridgeClient.Call(tool, argsJson)
   ▼
named pipe "AutoEDM.Bridge.v1"        1 instância, DACL do usuário atual, linha-JSON UTF-8 sem BOM
   ▼
BridgeServer                          thread de fundo DENTRO do Edge.exe
   │  Control.BeginInvoke  (Control oculto criado na thread da SE)
   ▼
SeToolRunner.Execute                  thread STA da Solid Edge, COM ao vivo
```

**Versão do protocolo MCP (2026-11-29):** o servidor fala as **duas eras** do MCP, em `src/AutoEDM.Mcp/McpProtocol.cs` (o `Program.cs` é só o laço de stdio). Revisão **2026-07-28**, sem handshake: cada pedido traz `_meta["io.modelcontextprotocol/protocolVersion"]` e `["io.modelcontextprotocol/clientCapabilities"]` (faltou um = `-32602`; versão desconhecida = `-32022` com `data.supported`), há `server/discover`, todo resultado leva `resultType: "complete"` e `_meta["io.modelcontextprotocol/serverInfo"]`, `tools/list` e `server/discover` levam `ttlMs = 3600000` e `cacheScope = "public"` (catálogo fixo enquanto o processo vive), ferramenta desconhecida é erro JSON-RPC `-32602`; `arguments` que não é objeto volta como resultado com `isError` (nas duas eras, sem chamar a ponte — spec: argumento inválido é erro da ferramenta) e `ping` não existe mais (`-32601`). **Revisões antigas** (2025-11-25, 2025-06-18, 2025-03-26, 2024-11-05): `initialize` ecoa a versão pedida se for uma delas, senão oferece 2025-11-25; daí em diante `tools/list`, `tools/call` e `ping` funcionam sem `_meta`, como antes. Pedido sem `_meta` e sem `initialize` anterior é recusado com `-32602` listando as versões. Anotações: `readOnlyHint = !Writes` e `openWorldHint = false` (a outra ponta é a SE local). Não usados de propósito: tarefas, MRTR (`input_required`), elicitação, `subscriptions/listen` — a confirmação de escrita é a chave da ribbon, não o cliente.

**Por que dois processos:** o add-in é obrigatoriamente `net472` (a SE hospeda .NET Framework in-process) e um servidor MCP precisa de .NET 8+. O contrato e o catálogo moram no `Core`, que multitargeta os dois — escritos uma vez, sem duas cópias divergindo.

| Parâmetro | Valor | Onde |
|---|---|---|
| Nome do pipe | `AutoEDM.Bridge.v1` (fixo: o servidor não teria como descobrir um nome sorteado) | `Mcp/BridgeProtocol.cs:29` |
| Versão do contrato | `1` — divergência é **recusada** com explicação | `BridgeProtocol.cs:34` |
| Enquadramento | uma linha de JSON compacto por mensagem; texto multilinha viaja escapado | `BridgeProtocol.cs:36-45` |
| Timeout de conexão | 3.000 ms | `BridgeClient.cs:26` |
| Diagnóstico do cliente | 1 linha por era por processo (cliente, versão, revisão MCP) no stderr e em `%LOCALAPPDATA%\AutoEDM\logs\mcp-servidor.log` | `Program.cs` (`Note`) |
| Pipe de teste | variável `AUTOEDM_BRIDGE_PIPE` troca o pipe (e desliga o arquivo acima) — usada pelo `McpProcessTests` | `Program.cs` |
| Timeout de uma operação na SE | 300.000 ms. O servidor continua lendo o stdin enquanto isso (`McpDispatcher`, 2026-11-30): `tools/list`/`ping` respondem na hora; `tools/call` entra numa fila atendida em ordem; `notifications/cancelled` tira da fila a chamada que ainda não chegou à SE, ou descarta a resposta da que já está rodando (a operação na SE não é interrompida); com `_meta.progressToken`, `notifications/progress` a cada 5 s e, a cada etapa, a linha `Info` que a ferramenta escreveu no log (M7, 2026-12-01: o pedido ao pipe leva `"progress": true` e a ponte manda `{"id":N,"progress":"…"}` antes da resposta, no máximo 1/s, sem `[DIAG]`; contrato segue v1, as duas pontas antigas ignoram) | `McpBridgeHost.cs:32`, `AutoEDM.Mcp/McpDispatcher.cs` |

**Serialização:** a thread do pipe fica **bloqueada** até a SE responder. É o desejado — nenhum agente consegue pedir duas modelagens ao mesmo tempo.

**Nada nunca lança para fora:** `BridgeClient.Call` e `SeToolRunner.Execute` devolvem `Ok=false` com texto acionável. Uma exceção subindo morreria na thread da SE e o agente só veria o pipe fechar. Quando a ponte não responde, a mensagem ensina o passo a passo de ligá-la.

**A armadilha do stdout:** stdout **é** o transporte JSON-RPC, e o `Log` do Core escreve com `Console.WriteLine`. A primeira linha do `Main` guarda o stdout real e faz `Console.SetOut(Console.Error)`. Sem isso, a primeira linha de log corromperia a sessão.

### As duas travas

1. **A ponte não sobe sozinha.** Só pelo botão "Ligar ponte" na ribbon.
2. **Nasce sempre em SOMENTE-LEITURA.** "Liberar escrita" pede confirmação, e o modo **volta a somente-leitura** quando a ponte é desligada ou a SE fecha.

**Nenhuma ferramenta MCP alcança essa chave** — ela é só da ribbon. Um teste garante que *toda* ferramenta de escrita seja recusada em modo leitura, e que a recusa diga o que fazer.

**Trava da edição em contexto (2026-11-30, `Mcp/InPlaceGuard.cs`):** enquanto o documento ativo ou qualquer aberto tiver `InPlaceActivated` (ou, na montagem, `ModelingInAssembly`) verdadeiro, `se_abrir_documento`, `se_fechar_documento` e `se_com_chamar` com membro `Open*`, `Close`, `SaveAs*` ou `SaveCopyAs*` são **recusados** — foi um SaveCopyAs + Open + Close de outro documento, com o EE01 em contexto, que apagou o corpo dele (2026-10-19). Ler continua liberado. Validado ao vivo com uma peça de teste editada em contexto.

**Trava do destino de gravação (2026-11-30, `Mcp/SavePathGuard.cs`):** `se_com_chamar` com membro `SaveAs*` ou `SaveCopyAs*` e 1º argumento texto confere o destino antes: caminho completo, nome de arquivo válido e **pasta existente**. Para uma pasta que não existe, a SE abre o aviso modal "Caminho não encontrado" e a ponte só volta no timeout (300 s), com o CAD parado até alguém clicar OK.

**Rascunhos do agente (2026-12-01, `Mcp/DraftRegistry.cs`, `SeToolRunner.Drafts.cs`):** depois de cada `se_modelar` e `se_com_chamar`, a ponte compara os documentos abertos com os de antes (identidade COM, o `IUnknown`) e registra os novos que nunca foram salvos. `se_rascunhos` lista; `se_limpar_rascunhos` fecha **sem salvar** só esses (`Close(false)`, avisos desligados). Documento do usuário nunca entra; rascunho que o usuário salvou sai da lista sem ser fechado; peça em contexto = recusa. Outras ferramentas de escrita (desenho 2D, nova peça codificada) não registram: o que elas criam é trabalho pedido, não experimento.

**Lista tipada no `se_com_chamar` (2026-12-01):** `{"tipo":"Face","refs":["c1","c2"]}` ou `{"tipo":"Face","todos":"caminho da coleção"}` vira `Face[]` do interop (`Array.CreateInstance`), para membros que recusam `object[]` (`DISP_E_TYPEMISMATCH`). Tipos numa lista fixa (Face, Edge, Vertex, Body, Occurrence, objeto); cada elemento passa por `QueryInterface` antes da chamada. Validado: `Constructions.CopySurfaces.Add(n, Face[])` na própria peça cria o `CopySurface` (2 faces e as 19 do corpo).

## 2.3 Referência das 54 ferramentas

26 de leitura, 28 de escrita (a seção 2.3.1 traz as que espelham os botões da ribbon, mais a troca de ambiente). Fonte: `Mcp/ToolCatalog.cs` (schema) e `Mcp/SeToolRunner.cs` (implementação e guardas).

> **Criar eletrodos inteligente (2026-11-12).** `se_criar_eletrodos` (e o botão) agora: em PEÇA cria a montagem `<código>_EDM.asm` (origem na face de fechamento e no centro da peça); acha a queima em todas as peças — rosa "17 - EROS. CAVIDADES" (Ra 1,6), cores de Ra e roxo "16" que a fresa não faz (Ra 3,2); divide por aresta compartilhada, une o que cabe num perfil de cobre e dobra geometria idêntica; com `confirmar` constrói cada eletrodo como SÓLIDO (prisma sobre a pegada − corpo da peça até o plano exato de fechamento, e um pescoço RETO de 1 mm: a seção da ponta no fechamento extrudada na vertical) mais faixa, bloco e fixação. Argumentos: `confirmar`, `margemMm` (1), `unir` (true), `folgaUniaoMm` (5), `roxoNaoFresavel` (true). Só AVISA quando o eletrodo não é fresável; dividir, corte a fio, GAP e pintura ainda não estão no fluxo. Estado, rota e regras: `docs/PLANO_CRIAR_ELETRODOS.md`.

> **Autonomia do agente (2026-11-10).** Oito ferramentas existem para o agente não depender de clique do usuário nem de uma ferramenta dedicada por pergunta: `se_captura` (ver), `se_documentos` / `se_ativar_documento` / `se_abrir_documento` / `se_fechar_documento` (trocar de documento), `se_selecionar` (montar a seleção) e `se_com_ler` / `se_com_chamar` (a API COM inteira por um caminho escrito). Raízes de caminho: `app`, `doc`, `sel`, `janela`, `docs` e `$N` (objeto devolvido por uma chamada anterior). Escrita: `se_abrir_documento`, `se_fechar_documento` (recusa documento alterado sem `salvar`/`descartar`) e `se_com_chamar` (método ou `definir` propriedade; `args` com `{"ref":caminho}`, `{"doubles":[…]}`, `{"out":"doubles","n":3}`…). Código em `Core/Mcp/SeToolRunner.Autonomy.cs` e `ComPath.cs`. Validadas contra o SE 2023 vivo por processo externo (mesmo `SeToolRunner`); falta o 1º run pela ponte.

### Leitura

| Ferramenta | Exige | Parâmetros | Devolve |
|---|---|---|---|
| `se_status` | nada | — | versão da SE, **modo da ponte**, documento ativo e tipo, caminho, ambiente de modelagem, tamanho da seleção. A última linha é para máquina (`Mcp/StatusLine.cs`), também com a ponte desligada: `estado: {"ponte":"escrita"\|"leitura"\|"desligada","documento":…,"tipo":"peca"\|"conjunto"\|"desenho"\|"chapa"\|…,"ambiente":"sincrono"\|"ordenado"\|null}`, lida pelo mod `ponte-autoedm` |
| `se_inspecionar_selecao` | documento | `profundidade` int 0–3, **padrão 1** | introspecção ao vivo de cada item selecionado: tipo COM real, propriedades com valor, métodos, coleções |
| `se_arvore` | documento | — | montagem: as ocorrências (até 500). Peça: corpos, features na ordem da árvore, superfícies e curvas de construção |
| `se_medir_selecao` | documento | — | por objeto: tipo de geometria traduzido e `min`/`max`/`tamanho` **em mm**. Tenta `GetExactRange` primeiro |
| `se_analisar_z` | **montagem** | — | eletrodos propostos por nível de Z, contagem de faces, laudo de detecção por cor e a seção de **usinabilidade** |
| `se_coordenadas` | **montagem** | — | por eletrodo selecionado: X, Y, Z em mm, giro Z em graus, Ra e GAP gravados, área de queima em cm² |
| `se_planos` | **peça** | — | os `RefPlanes` por índice, com nome, normal e ponto por onde passam |
| `se_captura` | janela 3D ou folha de desenho (`SheetWindow.SaveAsImage`, 2026-12-01) | `largura` 320–3840 (**1280**), `altura` 240–2160 (**800**), `ajustar` (Fit; muda o zoom **e marca o documento como alterado**) | **imagem** (JPG) da janela ativa como o usuário a vê — cores, ocultos, seleção realçada. `View.SaveAsImage`; `.png` não grava no SE 2023 (falha silenciosa), por isso JPG. Desenho ainda não |
| `se_documentos` | nada | — | documentos abertos: nome, tipo, caminho, alterado/não salvo, qual é o ativo |
| `se_rascunhos` | nada | — | os documentos que a ponte criou nesta sessão (`se_modelar`, `se_com_chamar`) e nunca foram salvos, com o estado; `se_limpar_rascunhos` (escrita) fecha esses sem salvar |
| `se_ativar_documento` | documento aberto | `nome` (nome, caminho ou índice) | troca o documento ativo (`Activate`) e confere se trocou |
| `se_selecionar` | documento | `ocorrencias` (nome ou índice), `caminhos` (caminho COM), `limpar` (**true**) | monta o `SelectSet` sem clique do usuário; sem argumentos, limpa |
| `se_com_ler` | nada | `caminho`, `profundidade` 0–2, `assinaturas` [nomes] | **leitura livre da API COM**: anda um caminho (`doc.Models.Item(1).Body.Faces(1).Count`) e devolve o valor, ou o tipo COM + identificador `$N`; com `profundidade`, propriedades e métodos; com `assinaturas`, os parâmetros reais do método. Só lê propriedade (e `Item`) — nenhum método é executado. **Trava do FWKAUTO (2026-11-30):** `Item` num `PropertySets` (`doc.Properties`), aqui e no `se_com_chamar`, nunca repassa a chave à SE — índice só em 1..Count, nome procurado percorrendo 1..Count por `Name`; `Item(0)`, fora da faixa ou conjunto inexistente é recusado com a lista dos que existem (`ComPath.SafeItem`), porque na SE isso desreferencia nulo no FWKAUTO.DLL |
| `se_log` | nada | `linhas` int 1–2000, **padrão 200** | as últimas N linhas do log desta sessão da SE, e o caminho do arquivo |
| `se_reconhecer_malha` | **peça** | ver abaixo | abre pela **identificação** (furos/pinos, raios, chanfros/cones, faces inclinadas, agrupados pela medida) e lista planos, cilindros, cones, toros e esferas ajustados sobre os triângulos, cada um com o **RMS do próprio ajuste**; a área que sobra como "livre" |
| `se_converter_malha` | **peça** com corpo de malha | `corpo`, `construir`, `arredondarMm` (0,01; 0 desliga), `toleranciaCilindroMm` (0,005 — suba para malha de scanner), `direcao` (`auto`/`X`/`Y`/`Z`); **lote:** `corpos` (lista) ou `todos`, `montagem` (com `construir`: salva as peças e monta), `pasta` | identificação + direção de extrusão escolhida + plano 2,5D (níveis, contornos, correções de fronteira, volumes, **previsão do erro de forma**, avisos). Com `construir: true` (**exige escrita liberada**) cria a peça nova e devolve volume e **desvio geométrico** nos dois sentidos, com o veredito "exato" ou não |

Parâmetros de `se_reconhecer_malha` — todos opcionais e **clampados** na faixa, nunca viram erro:

| Nome | Unidade | Padrão | Faixa |
|---|---|---|---|
| `corpo` | índice 1-based | 1 | 1…1000 |
| `toleranciaMm` | mm (tesselação) | 0,01 | 0,0001…5,0 |
| `anguloPlanoGraus` | graus | 2 | 0,1…30,0 |
| `distanciaPlanoMm` | mm | 0,05 | 0,0001…5,0 |
| `anguloQuinaGraus` | graus | 35 | 1,0…89,0 |

> **Normal dos planos (corrigido em 2026-11-10):** `se_planos` lê `RefPlane.GetNormal` e `GetRootPoint` (`[out] double[3]`, via `ProfilePlaneFrame.OfRefPlane`). Antes chamava `GetNormalVector`, que é de `Plane` (geometria de face) e não existe no RefPlane — daí o `DISP_E_UNKNOWNNAME` nos três planos base. Sonda no SE 223.00.13.05, peça nova: **1 = +Z (XY), 2 = +X (YZ), 3 = −Y (XZ)**; o registro anterior dizia "XY = 1, XZ = 2", então o mapeamento **não é fixo** (versão/modelo de peça) e deve ser lido, não suposto. **Validado no SE pela ferramenta em 2026-11-10** (peça nova criada por `se_modelar`): os três planos base com normal e ponto, mais os planos que a extrusão síncrona deixa ocultos (uma caixa deixou 3).

**`se_wedm_programa_plano`** — peça de corte `CUTnn` ativa, ou montagem WEDM (a ocorrência selecionada ou a única CUTnn). Monta o programa da CUT 20 (seção 4.5) e devolve o resumo e o texto do ISO, relido para conferir. Não grava nada.

### Escrita (recusadas em modo somente-leitura)

**`se_modelar`** — exige **peça em ambiente SÍNCRONO** (verificado por dentro, porque com `novaPeca=true` o documento nasce durante a chamada).

| Parâmetro | Tipo | Significado |
|---|---|---|
| `exemplo` | `"carrinho"` | carga de teste pronta, 6 primitivas |
| `planoXY` / `planoXZ` | int | índices dos planos — só com `exemplo` (padrão 1 e 2) |
| `novaPeca` | bool | cria peça nova e modela nela; **não salva** |
| `primitivas` | array | os sólidos a criar, **em milímetros** |

Cada primitiva (`kind` e `heightMm` obrigatórios): `kind` `"caixa"`/`"cilindro"`, `name`, `sizeXMm`, `sizeYMm`, `diameterMm`, `heightMm`, `planeIndex` (é o que **define o eixo**), `extrudeSide` 1=contra a normal / 2=a favor / 3=simétrico, `liftMm` (≥0, distância — o sentido é `liftSide`), `liftSide` 1/2, `centerXMm`, `centerYMm`.

**Valida tudo antes de tocar na peça**: se alguma primitiva for inválida, nada é criado. Uma que falhe no CAD **não aborta as outras**, e o relatório diz qual falhou e por quê. Protrusões sucessivas fundem no mesmo corpo.

**`se_curvas_superficies`** — peça síncrona. Cria curvas derivadas sobre as extremidades paralelas a XY das superfícies (selecionadas, ou todas as de construção). Nascem como `WEDM Z = XX.XX`; rodar de novo **substitui** as anteriores.

**`se_exportar_perfis_wedm`** — peça síncrona **já salva**. Grava um `.igs` por altura Z ao lado da peça. **Escreve em disco, não altera o modelo.**

**`se_wedm_programa`** — o mesmo que `se_wedm_programa_plano`, e grava `{peça}_wedm.cutNN_autoedm.ISO` ao lado do `.par` da peça de corte (substitui se existir). **Escreve em disco, não altera o modelo.**

**`se_dxf_cnc`** — o botão DXF de corte (seção 4.5f). Peça/chapa ativa, ou montagem com ocorrências selecionadas. Argumento opcional `processo` (`cnc`, `laser`, `plasma`, `oxicorte`; omitido = o sugerido pelo material e espessura). Grava um `.dxf` por chapa na pasta do processo (`CORTES CNC`, `CORTES LASER`…) ao lado do documento. **Escreve em disco; só altera o modelo quando a chapa (.psm) aberta não tem padrão plano (cria um, sem salvar).**

### 2.3.1 Os botões da ribbon e a troca de ambiente

Cada botão virou uma ferramenta que chama **o mesmo método do Core**. Só a borda muda: onde o botão abre janela ou pergunta Sim/Não, a ferramenta recebe a resposta como argumento. Nada abre diálogo. Fonte: `Mcp/SeToolRunner.Buttons.cs`.

| Ferramenta | Botão | Exige | Escreve | Argumentos |
|---|---|---|---|---|
| `se_trocar_ambiente` | (barra de status da SE) | peça | sim | `ambiente` `sincrono`/`ordenado` — **descarta a seleção** |
| `se_criar_eletrodos` | Criar eletrodos | montagem | sim | `confirmar` — sem ele devolve só a conferência da queima |
| `se_criar_eletrodo_manual` | Criar eletrodo (manual) | montagem + faces selecionadas | sim | — |
| `se_duplicar_eletrodo` | Duplicar eletrodo | montagem + 1 ocorrência | sim | — |
| `se_lista_corte` | Lista de corte | montagem + ocorrências | não | — (texto; a impressão fica na janela) |
| `se_lista_modificacoes` | Lista de modificações | montagem | não | — (só a varredura; o .xlsx fica na janela) |
| `se_ficha` | Ficha (spec-sheet) | montagem | arquivos | — |
| `se_desenho_dobra` | Des. 2D › Chaparia | chapa (`.psm` ou `.par` com recursos de chapa) salva | sim (desenho novo; padrão plano se faltar; título/Nº da peça) | `quantidade` |
| `se_desenho_chapa` | Des. 2D › Chapa plana | peça/chapa plana salva | sim (desenho novo; título/Nº da peça) | `quantidade` |
| `se_dxf_cnc` | DXF de corte | peça/chapa salva, ou montagem salva + ocorrências | arquivos | — |
| `se_criar_base` | Criar Base | peça **síncrona** | sim | `apenasPlanejar`, `material`, `blank` (nº da lista), `afastamentoMm`, `alturaMm`, `fixacao`, `faixa` |
| `se_unir_superficies` | Unir superfícies | peça **síncrona** | sim | — |
| `se_aplicar_gap` | Aplicar GAP | peça **ordenada** | sim | `ra` — omitido = o Ra gravado na peça |
| `se_alojamento_oring` | Alojamento de O'ring | peça **ordenada** + a FACE selecionada | sim | `apenasPlanejar` (**padrão true**), `arestas`, `tipo`, `vedacao`, `elastomero`, `pressao`, `metricos`, `secaoMm`, `afastamentoMm`, `anel`, `aceitarForaDaNorma` |
| `se_fechar_alojamento` | Fechar alojamento | peça **ordenada** + uma parede de cada alojamento selecionada | sim | `apenasPlanejar` (**padrão true**: lista vão, altura e centro), `diametroMm` (Ø do furo do fio, exigido para fechar) |
| `se_porta_molde_plano` / `se_porta_molde` | Porta-molde | montagem **salva** | só o segundo | `familia` (polimold/mud/babyplast/zamak), `guias`, `pinosRetorno`, `automatico`, `serie`, `p1Mm`, `p2Mm`, `curso`, `tipo`, `aco`, `montagem`, `colunamento`, `centro`, `particaoMm`, `ladoFixoNegativo`, `girar`, `margemMm`, `fundoMm`, `folgaCursoMm`, `alturaExtrairMm`, `canalMm`, `excluir[]`, `produtos[]` — o que não vier sai das escolhas gravadas do projeto e, com porta-molde existente, da configuração dele |
| `se_sonda_malha` | — (só MCP) | peça | só com `seccionamento` | `seccionamento` — conferido contra a chave de escrita na hora |
| `se_sonda_interpart` | — (só MCP) | montagem | peças descartáveis | — |
| `se_sonda_rosca` | — (só MCP) | nada | peça descartável | `ligarExibicaoRosca` (opção global da SE) |
| `se_gravador_iniciar` / `se_gravador_gravar` | Iniciar / Gravar leitura | documento | não | — (snapshot próprio, separado do da ribbon) |

**O O'ring sem clique:** a janela coleta a aresta com um clique no modelo, e a ferramenta Selecionar da SE normalmente não deixa selecionar aresta. Por isso a entrada é **só a face**: as arestas circulares dela saem numeradas, e `arestas` escolhe quais viram alojamento.

**Fora de propósito:** os cinco botões do grupo MCP. A chave de escrita é do usuário.

**A troca de ambiente é um passo à parte.** A regra de nunca trocar **no meio** de uma operação continua valendo, e nenhuma outra ferramenta troca. `se_trocar_ambiente` limpa o `SelectSet` antes (a troca reconstrói o corpo, e o que estava selecionado vira proxy morto), desliga `DisplayAlerts` só durante a troca e relê o ambiente por um documento fresco. Fluxo típico: trocar → o usuário seleciona → a ferramenta do botão.

## 2.4 Como adicionar uma ferramenta

1. Definir nome, descrição e `InputSchemaJson` em `Mcp/ToolCatalog.cs`. Marcar `Writes = true` se alterar o modelo ou gravar arquivo.
2. Declarar o pré-requisito de documento e ambiente na tabela `Requirements` de `SeToolRunner.cs`.
3. Implementar em `SeToolRunner`. **Nunca deixar exceção subir**; devolver texto que o agente possa agir em cima.
4. Recompilar **os dois processos**: `powershell -ExecutionPolicy Bypass -File tools\deploy-dev.ps1 -Configuration Release -IncludeMcp`, com a SE **e** o Claude Code fechados. O agente lê o catálogo do **servidor**, não do add-in, e cada um carrega sua própria cópia do `Core` — esquecer o `-IncludeMcp` é a causa nº 1 de "minha ferramenta nova não aparece".

## 2.5 Testar a ponte sem CAD

- **Sem SE nenhuma:** `tests/AutoEDM.Core.Tests/McpBridgeTests.cs` sobe servidor e cliente num pipe real, com nome único por teste e um marshaler falso no lugar da SE — cobre ida e volta, reconexão, segundo hospedeiro recusado e versão de contrato incompatível.
- **Protocolo sem processo:** `McpProtocolTests` exercita `McpProtocol` com uma ponte falsa — as duas eras (`server/discover`, `_meta`, `-32022`, cache; `initialize` + `ping`), erros JSON-RPC e notificações.
- **Servidor sozinho:** como é stdio linha a linha, dá para alimentar por stdin `server/discover` / `tools/list` / `tools/call` com `_meta` (revisão 2026-07-28) ou `initialize` seguido dos mesmos sem `_meta` (revisões antigas). Sem a SE, a chamada devolve o texto que ensina a ligar a ponte.
- **À unha:** `NamedPipeClientStream(".", "AutoEDM.Bridge.v1", PipeDirection.InOut)`, escrever uma linha `{"id":1,"tool":"se_status","args":"{}","v":1}` e ler uma linha de resposta. O `v` tem de ser **1**.
- **Num piscar:** o botão "Status da ponte" mostra se está no ar, o nome do pipe, a versão do contrato, o modo, quantos pedidos foram atendidos e a última ferramenta pedida.

---

# Parte 3 — A skill `solid-edge-com`

Uma skill do Claude Code que mora no repositório próprio [`solid-edge-skills`](https://github.com/CarlosKeese/solid-edge-skills) (desde 2026-12-01; antes ficava em `.claude/skills/` deste repo) e é instalada como plugin: `/plugin marketplace add CarlosKeese/solid-edge-skills` e `/plugin install solid-edge-com@solid-edge-skills`. No AutoEDM, `python tools/apiq.py` acha a skill instalada (ou o clone ao lado do AutoEDM) e repassa a consulta. Existe porque **cada assinatura chutada custa um round-trip humano dentro de uma Solid Edge licenciada** — o agente não pode testar sozinho.

## 3.1 Quando dispara

O `description` do frontmatter é um gatilho: enumera as tarefas (ler faces, cores e geometria; criar features; malha e engenharia reversa; edição em contexto; add-ins de ribbon) e os erros COM pelo nome (`RPC_E_CALL_REJECTED`, `RPC_E_DISCONNECTED`, `DISP_E_TYPEMISMATCH`, `E_NOINTERFACE`, erros do RuntimeBinder, marshaling de `[out]`). Manda disparar **mesmo que o usuário nunca mencione o SDK, e mesmo que a pergunta pareça C# puro**.

## 3.2 Os arquivos e quando carregar cada um

`SKILL.md` (255 linhas) é a entrada: regras duras + índice. Os apoios carregam **um de cada vez**, conforme a tarefa:

| Carregue | Quando |
|---|---|
| `api-signatures.md` (545 l.) | precisa de assinatura ou enum confirmado: cor de face, bbox, transform de ocorrência, in-place, **grupos da árvore ordenada**, propriedades de documento, cache de `GuiVersion` |
| `modeling-recipes.md` (476 l.) | vai construir geometria: sketch+extrusão, cilindros, furos, roscas, canais anulares, síncrono × ordenado, colocar peça em montagem |
| `discovery.md` (166 l.) | vai montar a descoberta: dump da typelib, SPY, gravador de ação, tabelas DATA do install |
| `addin-ribbon.md` (186 l.) | botão dentro da SE: registro, XML da ribbon, ícones, HKCU, pasta de deploy, diálogos modeless, escolher face ou aresta, ids de botão ao fundir branches |
| `edm-electrode.md` (143 l.) | fluxo do eletrodo: cópia da superfície de queima, costura, anexar ao bloco, offset de GAP |
| `mesh-reverse.md` (238 l.) | malha: ler facetas, o que a SE ajusta e o que não, seccionar (nunca na altura de um vértice), escrever reconhecedor (plano, cilindro, cone, toro, raio de concordância por hipótese), malha → sólido por faixas + correções, lote numa montagem, conferir por desvio |
| `errors.md` (76 l.) | um HRESULT específico, erro do binder, ou "funcionou e nada aconteceu" |

> `SKILL.md` referencia os apoios como `references/<arquivo>.md`, relativos à pasta da skill. O histórico anterior a 2026-12-01 (incluindo as versões `OLD/`) fica no git do AutoEDM.

## 3.3 O que a skill impõe ao agente

**A regra-mãe:** nunca deduzir uma assinatura da memória. Introspecção antes de chamar.

As restrições não-negociáveis repetem as leis da Parte 1 (metros, 1-based, x64, STA, late binding, message filter, ROT por P/Invoke). Além delas, a skill lista o que **gera resultado errado em silêncio**: checar `Status` da feature e apagá-la antes de repetir; `ParameterModifier` no `[out]`; SAFEARRAY tipado; **nunca usar método ordenado em peça síncrona** (pode *suceder* no ambiente errado); **nunca trocar o `ModelingMode` do documento do usuário**; desabilitar o botão no ambiente errado em vez de só falhar; ler as propriedades de volta depois de um `Add` e **medir** a geometria; `.Type` de Face/Edge é topologia — a forma está em `.Geometry.Type`; enum que **indexa** coleção ≠ enum que a propriedade **devolve**.

E dois laços de trabalho: o de **descoberta** em 6 passos (sondas não-destrutivas primeiro) e o de **trabalho com o humano operando a SE** em 7 passos — **uma pergunta por rodada**, logs numerados, fechar a GUI antes de recompilar, carimbar o build com o caminho completo, isolar operação arriscada do entregável.

## 3.4 Como manter

Política escrita no fim do `SKILL.md`: registrar **data e fonte** de cada confirmação; o **dump ao vivo vence** reflexão e documentação; e manter os erros corrigidos marcados como corrigidos, para ninguém contornar um problema que já não existe.

Na prática: quando uma sessão descobre algo no CAD, o achado entra em `api-signatures.md` (com a data da medição) ou em `errors.md` (sintoma → causa → correção), e a linha do índice no `SKILL.md` é atualizada se um assunto novo passou a existir.

---

# Parte 4 — Funcionalidades

## 4.1 Os comandos

A fonte canônica é dupla: `Ribbon.xml` define id, rótulo e grupo; a tabela `Specs` (`ElectrodeRibbon.cs`, perto do fim) define o pré-requisito. **No ambiente errado o botão fica cinza** (relógio de 750 ms) e, se clicado, explica.

| id | Rótulo | Grupo | Documento | Ambiente |
|---|---|---|---|---|
| 39 | Novo plano EDM (atalho do 32 com EDM marcado) | Eletrodos | peça (salva), ou montagem com a peça selecionada | qualquer |
| 3 | Analisar (Z) | Eletrodos | montagem | qualquer |
| 1 | Criar eletrodos | Eletrodos | montagem | qualquer |
| 10 | Criar eletrodo (manual) | Eletrodos | montagem | qualquer |
| 12 | Duplicar eletrodo | Eletrodos | montagem | qualquer |
| 2 | Coordenadas | Relatórios | montagem | qualquer |
| 16 | Lista de corte | Relatórios | montagem | qualquer |
| 25 | Lista de modificações | Relatórios | montagem | qualquer |
| 4 | Ficha (spec-sheet) | Relatórios | montagem | qualquer |
| 5 | Criar Base | Eletrodos | peça | **SÍNCRONO** |
| 7 | Unir superfícies | Eletrodos | peça | **SÍNCRONO** |
| 11 | Aplicar GAP | Eletrodos | peça | **ORDENADO** |
| 26 | Nova peça | Molde | montagem | qualquer |
| 34 | Porta-molde | Molde | montagem (salva) | qualquer |
| 27 | Refrigeração | Molde | peça | **ORDENADO** |
| 35 | Alívio de extratores | Molde | peça | **ORDENADO** |
| 14 | Alojamento de anel | Molde | peça | **ORDENADO** |
| 18 | Curvas das superfícies | WEDM | peça | **SÍNCRONO** |
| 17 | Exportar perfis (IGES) | WEDM | peça | **SÍNCRONO** |
| 37 | Programa CUT 20 | WEDM | peça de corte, ou montagem WEDM | qualquer |
| 38 | Simular programa | WEDM | qualquer (nem precisa de documento) | qualquer |
| 30 | Des. 2D | Desenho | peça ou chapa | qualquer |
| 36 | DXF de corte | Desenho | peça, chapa ou montagem (com seleção) | qualquer |
| 40 | Fechar alojamento | Desenho | peça; as paredes são clicadas na janela | **ORDENADO** |
| 28 | Malha → sólido | Eng. Reversa | peça (com corpo de malha) | qualquer — cria peça nova **ordenada** |
| 19 / 21 / 22 / 23 / 20 | Ligar ponte / Status / Liberar escrita / Somente leitura / Desligar | MCP | — | — |

Os cinco comandos MCP ficam **fora** da tabela `Specs` de propósito: a ponte precisa subir com a SE vazia.

**Ids aposentados (2026-11-09):** 6 (Inspecionar seleção), 8/9 (gravador), 13 (Sonda de rosca), 15 (Sonda inter-part) e 24 (Sonda de malha) saíram da ribbon — continuam como ferramentas MCP (`se_inspecionar_selecao`, `se_gravador_*`, `se_sonda_rosca`, `se_sonda_interpart`, `se_sonda_malha`). Cada botão tem o seu ícone (`tools/make_ribbon_res.ps1`, ids de imagem 1–5 e 7–34); mudou a ribbon, sobe o `GuiVersion` (hoje 33).

## 4.2 Eletrodos

### Analisar (Z) — id 3
Lê a cavidade **sem alterar nada** e propõe quantos eletrodos existem, segmentando as faces de queima por nível de Z. Saída em janela e log; nenhum arquivo.

| Regra | Valor | Onde |
|---|---|---|
| Mesmo nível de Z se o `MinZ` difere em até | **1,0 mm** | `ElectrodeZAnalyzer.cs:19` |
| Mesmo eletrodo dentro do nível se as regiões distam em XY até | **50,0 mm** (o tamanho dos blanks) | `ElectrodeZAnalyzer.cs:26` |
| Origem do eletrodo | **Z mínimo** — o fundo do bolsão, não o topo | `ElectrodeBuilder.cs:797-799` |
| Tolerância de cor por canal | **8** (0–255) | `RaColorMap.cs:29` |

O alarme de usinabilidade só aparece **quando reprovou algo**: silêncio é resultado bom. Há também o aviso "cor dominante não mapeada" — existe cor não mapeada com mais faces que a queima detectada, sinal de que se ia criar eletrodo sobre cor residual.

### Criar eletrodos — id 1
Cria uma peça `.par` por eletrodo proposto e a posiciona na montagem. Exige **confirmação explícita** ("A queima detectada está CORRETA?") antes de criar.

- Saída: subpasta **`Eletrodos`** ao lado da montagem, nome `{montagem}_EE##`. O índice é o maior `EE##` já existente **+1** — não é contador estático, sobrevive entre sessões.
- A montagem **não é salva** automaticamente.
- **Padrão (T9, 2026-11-17):** só as faces **rosa** ("17 - EROS. CAVIDADES") queimam; o roxo ("16") é usinado no aço (`roxoNaoFresavel` liga o comportamento antigo). Um eletrodo **inteiro** por região (o planejador ainda une regiões e reconhece as idênticas). Depois de construir, o **juiz** (`MillJudge`, com o GAP do Ra: raio côncavo passa se r + GAP ≥ 0,5) lista cada achado com a posição em mm na montagem `_EDM`; o veredito é "fresável" ou "precisa dividir: N achados" — nunca "corte a fio". `dividir: "quina"` (T6–T8) e `dividir: true`/`"guilhotina"` (T2) são **experimentais**.
- **Semiautomático (T9):** com faces selecionadas (na peça sozinha ou na peça dentro da montagem), o botão faz **um** eletrodo só com elas: pegada = retângulo das faces + a margem; avisa as faces de queima **não** selecionadas que caem na pegada e as selecionadas que não são de queima. O índice `EE##` olha as ocorrências da `_EDM` **e** os arquivos já gravados em `Eletrodos` (rodar de novo não sobrescreve o anterior). Pelo MCP, chame direto com `confirmar` (a chamada sem `confirmar` abre a `_EDM` e a seleção se perde); `usarSelecao: false` ignora a seleção.
- As coordenadas da análise são locais da cavidade e passam pelo transform da ocorrência, **translação e rotação**; sem a rotação o bloco sai atravessado. Para cavidade inclinada, prefere-se a pose completa (`GetMatrix`).

| Parâmetro | Valor | Configurável |
|---|---|---|
| Altura do holder | 15,0 mm | `HolderHeightMm` |
| Folga do fundo do holder sobre o zero-máquina | 1,0 mm | `HolderBaseClearanceMm` |
| Folga de segmentação por proximidade | 1,0 mm | `DetailGapMm` |
| Margem do blank por lado | **0,0 mm** — o blank não leva sobremetal | `ElectrodeParams.cs:73` |

### Criar eletrodo (manual) — id 10
Mesmo pipeline, mas o candidato vem do bounding box das **faces escolhidas à mão**. Tenta identificar o Ra pela cor e grava na peça.

**Material (2026-12-08).** Logo depois de criar a peça nova (antes da cópia das superfícies, para as cores de Ra
repintadas ficarem), aplica o material do Solid Edge por `GetMaterialTable().ApplyMaterialToDoc(doc, material, biblioteca)`:
padrão "COBRE ELETROLITICO Cu-ETP" da biblioteca "Panflight Materials" (chaves `ElectrodeSeMaterial` /
`ElectrodeSeMaterialLibrary`; material vazio desliga). Falha só gera aviso no log. O eletrodo de interpolação (id 33) não aplica.

Desde 2026-09-24 o botão **não exige pré-seleção**: abre a janela modeless `ManualElectrodeForm`, que assume o mouse da SE (`SePicker`, filtro de FACE). Cada clique no modelo soma uma face; clicar de novo na mesma face a retira (identidade = ocorrência + `Face.ID`). "Criar eletrodo" chama `ElectrodeBuilder.CreateElectrodeFromFaces`, limpa a lista e recomeça a coleta para o próximo eletrodo. O que já estava selecionado ao abrir entra na lista, e "Usar seleção" é o modo reserva quando a SE não deixa assumir o mouse. **A face escolhida é a primeira À VISTA, decidida pelo AutoEDM**: a localização da SE dentro do comando não respeita profundidade (peça de trás ganhava) e o SmartLocate não entrega geometria. Por isso cada clique monta o raio de visão (câmera da janela + ponto sob o cursor, convertido do PIXEL pela vista — `DrawHwnd` + `View.TransformDCToModel`; o (x, y, z) do evento `MouseClick` não está sob o cursor) e `VisibleFacePicker` acha o primeiro impacto entre as ocorrências de peça visíveis do 1º nível (`Body.FacesByRay` + malha da face); a face que a SE localizou só vale se o raio falhar (submontagem, por exemplo). A ferramenta MCP `se_criar_eletrodo_manual` continua lendo o `SelectSet` (`CreateElectrodeFromSelection`, casca sobre o mesmo método).

**Eixos da montagem (2026-10-19).** O eletrodo nasce com os eixos da MONTAGEM (rotação identidade). A origem fica no centro XY e no Z mais fundo das faces, medidos na montagem: cada caixa de face é levada pela pose da sua ocorrência. Antes ele herdava a orientação da cavidade (decisão de 2026-09-10) e nascia invertido quando a peça estava virada na montagem (14973.102: Z local → −Z). O "Criar eletrodos" automático ainda herda a orientação.

**Cópia da queima para dentro da peça (2026-10-19).** Com a peça nova ainda aberta, o
`BurnSurfaceCopier` põe a peça em **síncrono** e, para cada ocorrência dona de faces, faz o seguinte:
1. `CoordinateSystems.AddByMatrix(M)`, com M = pose da dona vista do eletrodo (`OccurrenceTransform.SeenFrom`);
2. `CopyConstructions.Add` do **arquivo** da dona;
3. acha as faces escolhidas pelo **mesmo `Face.ID`**;
4. `CopySurfaces.Add`;
5. repinta cada face com o estilo da origem, porque em síncrono a cor não chega;
6. apaga a cópia do corpo e o sistema de coordenadas.

A superfície fica com o nome "Queima - {peça} #{n}", sem vínculo com a cavidade. Não precisa de edição em contexto (docs/INTER-PART.md §8). Se a peça aberta difere da salva, o relatório avisa. Validado pela sonda `tools/ElectrodeCopyProbe --real`: duas ocorrências com poses diferentes, 24 vértices conferidos na montagem, erro 0,0000 mm.

O Ra é gravado como **`Variable.Formula` (string), nunca `Variable.Value`** — `Value` é escalado pela unidade do documento. Nome da variável: **`AutoEDM_Ra`**.

### Duplicar eletrodo — id 12
A partir de um eletrodo com GAP aplicado, gera a cópia de **desbaste** no próximo Ra da escada (mais grosso) e a insere em **todas** as posições onde o original aparece — molde multicavidade.

- Nome: `{base}_Ra{X.X}.par`; se existir, `_2`, `_3`…
- No topo da escada não há mais grosso: devolve o mesmo.
- Casamento do Ra gravado com a tabela: tolerância **0,05 µm** (o número vai e volta de string).

### Criar Base — id 5 (peça, **síncrona**)
Dimensiona e modela o bloco, a faixa de medição e a fixação, sobre as superfícies de queima já copiadas na peça. A superfície vem da seleção, da **superfície costurada** (desde 2026-10-19; antes o botão não achava nada depois que a queima era fechada e costurada) ou da `CopySurface`. Janela com resumo ao vivo e Preview.

**Preview** (`PreviewUndo`, desde 2026-12-09): modela de verdade e, no Cancelar, no X ou num novo Preview, desfaz com
`Undo(n)` (n = passos que o preview deixou no histórico, 3 por feature síncrona). Se o histórico não registrou nada
(peça em contexto) ou sobrou algo depois do Undo, apaga as features novas pelo nome. Se a peça mudou depois do
preview, nada é desfeito e uma mensagem avisa. OK com parâmetros diferentes dos do preview (material, base, gap,
altura, fixação, faixa) desfaz o preview e refaz a base; OK com os mesmos só passa para ordenado. A limpeza antiga (apagar `Models` além de uma contagem) nunca
funcionou: `Model` não tem `Delete`, e a faixa e os furos entram no mesmo corpo.

| Regra | Valor | Onde |
|---|---|---|
| **Sobremetal do bloco sobre a pegada** | **+0,5 mm por lado** | `SurfaceBlockBuilder.cs:45` |
| Espaço topo-da-superfície → base-do-bloco | **0,0 mm** (vão solto atrapalha a união) | `SurfaceBlockBuilder.cs:33` |
| Onde a faixa apoia | no topo da superfície pela caixa **exata** (`GetExactRange`; o `GetRange` vem folgado: 2,5429 contra 2,5006 no EE03 do 15428.100). Se a borda (rim) está no topo (a ≤ 0,01 mm) e varia até **0,05 mm**, apoia no **ponto mais baixo da borda**: o bloco cobre o rim inteiro, como estender a superfície à mão (EE05: borda 8,1228…8,1409, degrau de 0,018 mm num canto) | `Plan`, `RimZRangeMm` |
| Altura do bloco | 15,0 mm | `:36` |
| Faixa de medição | altura **5,0 mm**, margem **0,5 mm/lado**, chanfro de orientação **3,0 mm a 45°** no canto **X+ Y−** | `:59`, `:62`, `:68` |
| Em blank redondo | o mesmo valor vira a profundidade do **flat**, voltado para **Y−** | `:64-67` |
| Comprimento máximo de barra | 500 mm | `:25` |

**Fixação — furos ou eixo** (`BlankModeler.FixationHolesFit`), com borda mínima de 2,0 mm:
- `span = 15 + 4 + 4 = 23 mm` (eixo dos dois pinos Ø4)
- `cross = 4 + 4 = 8 mm`
- `diag = 15/√2 + 4 + 4 = 18,61 mm` (arranjo a 45°)
- Cabem furos se `(maior ≥ 23 e menor ≥ 8)` **ou** `menor ≥ 18,61`. Senão, **eixo** no topo.

**Padrão de fixação** (`FixationPattern.cs`): rosca central **M6**, broca-guia **Ø5,0**, profundidade do furo **10,0 mm** até o ombro, profundidade da **rosca 6,0 mm** — menor de propósito, o macho não chega ao fundo; ponta da broca 118°; chanfro de entrada 0,5 × 45°; pinos **2 × Ø4,0 × 7,0 mm de profundidade até o ombro, ponta de broca 118°, chanfro de entrada 0,4 × 45°, 15,0 mm entre centros** (Carlos, 2026-11-09). Eixo alternativo: **Ø9,6** padrão, **Ø6,1** só quando o 9,6 não cabe, altura 20,0 mm. Os 2 pinos saem num **grupo** (um `HoleData` compartilhado, `Holes.AddSync(2, …)`): editar um edita os dois, e o "Separar" do SE solta um deles; se o grupo falhar, saem um por um. Furos lisos com `IgnoreSavedDefaultValues = true`.

**Escolha do blank:** o mais **compacto** primeiro (área `BlockX·BlockY`), desempate pela menor altura imposta. Barra redonda **não deita**. Corte deitado arredonda para mm inteiro. Blank de material especial (CuW80) só entra se a peça pedir aquele material.

**Catálogo de barras de cobre** (conferido contra o estoque real, `IBlankLibrary.cs:285-305`): QUAD 19 / 32 / 50 · RED 6 CuW80, 10, 12 CuW80, 12,7, 16, 16 CuW80, 25,4, 38 · RET 25,4×12,7, 38×16, 50×19, 102×25,4.

### Unir superfícies — id 7 (peça, **síncrona**)
Une a superfície de queima ao sólido do bloco, fechando antes as regiões abertas com patch de contorno ("Limite"). **Isolado do "Criar Base"** porque o thicken, ao falhar, envenenava o documento e derrubava a fixação.

A superfície de queima vem da seleção, da **superfície costurada** ou da `CopySurface`.

**Classificação das arestas abertas (2026-10-19, `OpenEdgeLoops.Analyze`, validada no EE01 do 14973.102):**
- Duas extremidades a ≤ **0,01 mm** são o mesmo ponto (encadeamento de arestas abertas).
- **Pares de arestas coincidentes** (mesmas pontas e mesma caixa) são separados ANTES do encadeamento. São **costura não fechada**, não buraco: "Limite" sobre uma fenda de largura zero dá `E_FAIL`. O botão avisa para refazer "Costurar" com uma tolerância maior.
- **Rim** = o contorno fechado mais ALTO (empate → o de maior pegada XY): a boca da superfície, onde o bloco encosta. Fica aberto. Se ficar abaixo da base do bloco, o aviso pede "Estender superfície".
- **Qualquer outro contorno fechado** é região aberta a fechar, em qualquer orientação. Antes só se fechava contorno com aresta vertical, e um furo de pino no piso passava como "rim".
- Contorno que não fecha (pontas soltas) vira aviso.

**Costura de consolidação** (superfície + patches): `StitchSurfaces.Add` recebe os **corpos** das superfícies (`Faces[1].Item(1).Body`), não as features. Com features, tipadas pela PIA ou não, dava `E_NOINTERFACE` em toda rodada. O array é `SAFEARRAY(IDispatch)`, montado por `Com/DispatchArray.cs` (interface com o IID do próprio `IDispatch`); assim aceita tipos misturados (costura do usuário + `SurfaceByBoundary`). A costura nova **consome** as entradas: as referências antigas morrem (`0x80010114`) e não podem nem ser passadas numa chamada `dynamic`. O bloco é relido antes de unir.

**União:** `Model.BooleanFeatures.Add` primeiro (hoje dá `E_NOINTERFACE` com o array tipado pela PIA); depois `Model.Attach(Body[], bAdd=true, fpcSide=2)`, que uniu o EE01 (corpo de 14 → 37 faces). O `Attach` não deixa recurso na árvore.

**Depois da união o botão não mexe nas superfícies usadas** (nem exclui, nem esconde). O `Attach` põe o corpo da
superfície dentro do sólido: excluir a StitchSurface apagou a forma unida, e escondê-la (`Visible = false`) ocultou o
sólido inteiro (Carlos, 2026-12-08).

### Aplicar GAP — id 11 (peça, **ordenada**)
Aplica o offset de faísca **para dentro** nas faces de queima, pinta a cor do Ra e nomeia a feature na árvore como `GAP: {gap} - Ra: {ra}`.

**A tabela que é o coração do add-in** (`IOffsetPolicy.cs:53-59`) — o Ra é o limite **superior** da faixa:

| Ra (µm) | Offset para dentro |
|---|---|
| ≤ 0,8 | **0,05 mm** |
| ≤ 1,6 | **0,10 mm** |
| ≤ 3,2 | **0,20 mm** |
| ≤ 6,3 | **0,30 mm** |
| > 6,3 | usa a maior faixa |

**Mapa cor → Ra** (`RaColorMap.cs:74-81`): azul → 6,3 · vermelho → 3,2 · marrom → 1,6 · verde → 0,8 · amarelo → 0,1. Tolerância de 8 por canal.

O sinal é sempre para **dentro**: o eletrodo é subdimensionado. `OffsetOverrideMm > 0` prevalece sobre a tabela.

**Exige ordenado e nunca troca sozinho** — `Model.FaceOffsets` só existe lá, e trocar o ambiente mataria os proxies das faces já lidas.

### Coordenadas — id 2
Lista os eletrodos selecionados com posição, GAP e Ra gravados, e a **área da secção de queima** em cm². Somente leitura; a janela copia para a área de transferência.

- A secção é medida num plano horizontal **no meio da altura** das faces de GAP, no corpo **já com o offset**.
- Face de queima plana em Z (sem "meio"): corta **0,05 mm acima** do plano.
- Quem é malhado é o **corpo sólido**, fechado por construção — malhar as faces de queima dava contorno aberto e a coluna vinha vazia (corrigido em 2026-09-02).

## 4.3 Lista de corte — id 16

Uma linha por **arquivo** de eletrodo: quantas posições ocupa na montagem, o perfil de cobre identificado pelas medidas, a orientação e a medida de corte na serra.

Peça escolhida **dentro de uma submontagem** (ex.: `Eletrodo Submarino D12.par` dentro de `Eletrodo submarino.asm`) entra como a própria peça, e as posições contam todas as cópias da submontagem. O material é lido com o laço `1..Count` em `doc.Properties`: pedir pelo nome um conjunto que a peça não tem fechava o SE.

**Peça redonda:** caixa quadrada em XY + face cilíndrica de eixo Z com Ø = lado da caixa ⇒ a pegada é o círculo, e a peça cabe na barra redonda de Ø ≥ o dela (Ø12 → RED 12,7 em pé). Sem essa leitura, a diagonal da caixa (16,97 mm para 12 × 12) não cabia em redondo e saía retangular.

| Regra | Valor |
|---|---|
| **Sobremetal de serra** | **+5,0 mm** |
| **Faceamento no centro de usinagem** | **+1,0 mm**, só no caso **deitado**, em que a altura vem da seção da barra e não passa pela serra — não se faceia material que não existe |
| Medida na serra | `Math.Ceiling(comprimento − 0,01) + 5` — o −0,01 existe porque a caixa do SE chega como `42,000000001` e não pode virar 43 |
| Folga para dizer que a medida da peça **é** a da barra | **0,3 mm** — é o que separa RED 12 de RED 12,7 |
| Barra inteira | 500 mm; corte maior vira aviso |

**A regra de material, dita pelo Carlos:** *o material só não pode ser MENOR que o modelo* — sobra vira cavaco, falta perde o eletrodo.

**Critério de escolha da barra**, nesta ordem: (1) o material que a peça pede (CuW80 pedido = 0, cobre padrão = 1, especial não pedido = 2); (2) **menos material gasto** = área da seção × corte; (3) em pé antes de deitado. Empate real vira a nota "gasta o mesmo que X — confira". Nada serve ⇒ "comprar material (ou escolher o perfil à mão)", e a coluna Perfil passa a mostrar **as medidas X×Y×Z da peça** — quem vai ao almoxarifado precisa delas.

Barra **redonda** comporta a pegada se a caixa é o próprio cilindro (Ø×Ø, ±0,3) ou se a **diagonal** da pegada cabe no Ø. Redondo não deita.

Detalhes que custaram correção: as posições são contadas na **montagem inteira**, não na seleção; a caixa envolvente usa `GetExactRange` primeiro; o aviso é escrito "ATENÇÃO:" e não "⚠" porque o símbolo não existe em toda fonte de impressora; e o clipboard grava os **bytes** UTF-8, não a string — dentro do `Edge.exe` o WinForms grava ANSI e o Excel mostra `Posi綷s`.

A miniatura impressa tem 1 polegada de lado e a câmera vem **de baixo** (Z−), do canto X+ Y− — o do chanfro —, porque os eletrodos têm a figura embaixo.

## 4.4 Lista de modificações — id 25

Varre as peças **do projeto** na montagem, acha em cada uma o grupo `Rev.N` mais recente da árvore ordenada (ou a propriedade de revisão, no caso de peça nova), e gera a folha de revisões no layout da folha MD.

**Como uma peça entra na lista:**
- **Alterada:** tem um **grupo da árvore ordenada** nomeado `Rev.N`. O grupo é reconhecido pelo `SystemName` começando com `"Group_"`, independentemente do nome que o usuário deu. O nome é lido tolerantemente: `Rev.2`, `Rev 2`, `REV-2`, `Revisão 3`, `rev2`. O texto depois do número vira rascunho da descrição.
- **Nova:** tem a **propriedade de arquivo** de revisão preenchida. Vale número sozinho ("2", "02"); **zero, vazio e negativo não contam** — um projeto novo nasce com tudo em 0, e é exatamente isso que separa a peça nova.
- Empate entre as duas fontes fica com o grupo. Vale sempre a revisão **mais recente** do projeto.

> ⚠ **Nunca usar a propriedade padrão "Número da Revisão" da Solid Edge**: é contador de salvamentos. Casar por pedaço do nome trouxe 43 peças como novas e a revisão do relatório virou 153. A comparação é do **nome inteiro** (acento e caixa não importam), contra a lista `RevisionPropertyNames` = `["Revisão", "Revision"]`.

**Preenchimento automático das caixas** — o único que o add-in faz, e é a regra binária do Carlos:
- peça **nova** ⇒ marca `FABRICAR, QUANTIDADE` com as posições na montagem **e** `VERIF. MATERIAL EM ESTOQUE / COMPRAR`;
- peça **alterada** ⇒ marca `RECUPERAR PEÇA NÃO CONFORME`.

O que estiver no `.json` manda sobre isso.

**Ações indicadas:** só a feature que o usuário **numerou** ("1 - Ajustar a chaveta") vira ação e ganha cor e balão na miniatura. Nome automático da SE ("Recorte 6") fica de fora.

**Miniaturas:** duas por peça, isométricas de **cima (Z+)** e de **baixo (Z−)**, 300 px — a alteração pode estar de qualquer lado. As faces das features da revisão saem em **roxo** RGB(198,76,196), o mesmo que ele usa à mão, com balões numerados ligados por linha ao **maior blob conectado** da feature (não ao centro da peça). As imagens flutuam nas colunas C e D, ao lado das caixas de seleção, para não esticar a linha.

**Saídas:**
- `.xlsx` — nome sugerido `MD-{molde} Rev.{N} - lista de modificações.xlsx`.
- `{montagem}_revisoes.json` ao lado da montagem, **por revisão**: a Rev.3 nasce em branco em vez de herdar o texto da Rev.2, e o histórico fica no arquivo. As caixas são guardadas pelo **rótulo**, não pelo índice, porque a lista pode crescer.
- **Nada é alterado no modelo** — o varredor é só leitura e nunca chama `Ungroup()`.

Os códigos do cabeçalho saem do **caminho**: a pasta `MD-14309 [PN-13972] [PA-10925]` é lida **do fim para o começo**, porque projeto dentro de projeto vale o mais próximo.

O `.xlsx` é escrito **à mão** (zip + XMLs) para não carregar ClosedXML ou EPPlus dentro do processo da SE — seria o mesmo conflito de binding que derrubou o `System.Text.Json`. Texto vai como `inlineStr`; imagem flutuante em `oneCellAnchor`; 9525 EMU por pixel. Num intervalo mesclado, **as células cobertas recebem o estilo**, senão a borda fecha só em volta da primeira e o contorno sai pela metade.

## 4.5 Corte a fio (WEDM)

### Curvas das superfícies — id 18 (peça, síncrona)
Cria na peça uma curva derivada sobre cada extremidade paralela ao plano XY — o contorno de fundo (Z mín.) e o de topo (Z máx.), por onde o fio corta. Nascem como **`WEDM Z = XX.XX`**; rodar de novo substitui as anteriores.

- Aresta é horizontal se ΔZ ≤ **0,001 mm**; arestas a ≤ **0,005 mm** são o mesmo nível.
- **Só o Z mínimo e o máximo viram curva**; degrau horizontal no meio da parede é descartado e contado.
- Contorno **aberto é normal** em corte reto; só vira ATENÇÃO quando as pontas ficam a menos de **1,0 mm** uma da outra — aí é encadeamento quebrado, não abertura de projeto.
- Se o rename falhar, a próxima rodada **não** substituiria e o perfil sairia duplicado no `.igs`. A janela avisa.

### Exportar perfis (IGES) — id 17 (peça, síncrona)
Lê as curvas de construção **visíveis** (o sólido é ignorado), agrupa por altura e grava **um `.igs` por nível**, em mm e nas coordenadas da própria peça.

- Entidades IGES 5.3: **110** reta, **100** arco/círculo anti-horário visto de +Z, **126** B-spline com polos e nós **originais**.
- Unidade MM, escala 1.0, **sem matriz de transformação** — cada ponto exatamente onde está no modelo. Resolução mínima 0,0001 mm, só ASCII.
- Rótulo Z com 2 casas, arredondando para longe do zero, nunca `-0.00`. Dois níveis que arredondam para o mesmo nome são **fundidos num arquivo só**.
- Curva sem leitura exata sai como polilinha de 0,001 mm.
- Exige a peça **salva**: os `.igs` vão na pasta dela, com o nome dela.

Cadeia validada ponta a ponta até o Pitágoras em 2026-09-16.

### Programa CUT 20 — id 37 (peça de corte ou montagem WEDM, qualquer ambiente)
CAM próprio da GF CUT 20 (plano e decisões em `docs/PLANO_WEDM_CAM.md`). Só lê o modelo.

- **Peça de corte:** `<peça>_WEDM.CUTnn.par`, modelada já montada como vai na máquina (Carlos, 2026-12-02). Com a montagem WEDM ativa, vale a ocorrência selecionada ou, sem seleção, a única CUTnn dela; a peça é lida em contexto, sem abrir, salvar nem fechar.
- **Parede:** nesta ordem, as curvas de perfil visíveis (leitor do id 17), as faces selecionadas ou as superfícies de construção (fase de leitura do id 18). O nível de Z mínimo é o **plano principal**, o de Z máximo o **plano de cima**; níveis do meio são ignorados com aviso; um nível só = corte reto.
- **Contorno:** curvas encadeadas (folga até 0,01 mm, unidas no ponto médio). Contorno aberto é **recusado** com as pontas soltas. Base e topo no mesmo sentido (horário), casados pela rotação que aproxima os inícios; reta só com reta e arco só com arco no mesmo sentido.
- **Figuras e furos (F6):** cada contorno fechado da base é uma figura, casada com a do topo de centro mais perto. Um **círculo de até Ø3** que não contém nada é **furo de partida**: dentro de uma figura = matriz (G42, horário, como em todas as amostras); fora de todas = **macho** da figura mais perto (anti-horário com G42, a convenção do corte externo da 15335.211; macho fechado ainda sem amostra). Figura sem círculo parte do centro de área (se cair dentro). Círculo pequeno sozinho é figura, não furo. Ordem: do furo mais perto da origem para o seguinte (empate: menor Y, depois X); o Pitágoras deixa o usuário escolher a ordem.
- **Perfil aberto (F6):** contorno **aberto** na CUT = corte a partir da borda da chapa, desenhado sem a linha da borda (Carlos, 2026-12-04). O fio passa por fora da área fechada pelo perfil e a corda entre as pontas (anti-horário + G42, como a 15335.211 cut01). Entrada e saída na direção da corda, `OpenLeadLength` além de cada ponta (2 mm), retas de entrada/saída sem offset (`H000`, `OpenLeadWithoutOffset`); sem ponte; a 2ª passada volta no sentido contrário com o lado trocado. Reta solta é recusada: não diz o lado.
- **Passadas:** o botão pergunta (padrão 2); as ferramentas MCP aceitam `passadas`.
- **Spline:** trocada por biarcos dentro de 0,001 mm, dividindo base e topo **juntos** (o topo acompanha a base pelo ponto mais próximo), para os dois planos saírem com o mesmo número de elementos do mesmo tipo.
- **Entrada:** círculo a 0° (os 31 furos das amostras 2D; a 109 entrou a 90°, escolha de lá); contorno com retas, meio da reta mais longa; sem retas, meio do elemento mais longo; curva fechada única, ponto de X máximo (hipóteses até o Carlos confirmar). Volta inteira em 4 partes; outros arcos inteiros até 180° (o Pitágoras guarda os elementos do CAD).
- **Programa:** coordenadas absolutas da peça (`G92 X0 Y0` = origem da peça). Furo fora da origem: `M50`, `[G40] G00` até o furo, `M60`, `( FURO X Y )`, `G92 X Y`, como o Pitágoras faz em cada figura. Corte reto sai **2D** (um plano só, sem `G61`/`G60` nem alturas no cabeçalho, amostra 15335.201); cônico com `:` e `G61`/`G60`. Entrada/saída R0,5, ponte de 1 mm no plano mais longo, passadas C001–C003/H001–H003, pelo perfil da máquina (`cut20.json` em `%LOCALAPPDATA%\AutoEDM\wedm`, ou o embutido). O ISO é **relido** pelo interpretador antes de gravar; se a releitura acusar algo, nada é gravado.
- **Arquivo:** `{peça}_wedm.cutNN_autoedm.ISO` ao lado do `.par`. O nome sem o sufixo é o que o Pitágoras grava na mesma pasta: o sufixo impede substituí-lo enquanto o AutoEDM não for validado na máquina.

Conferido em 2026-12-02 contra os programas do Pitágoras (sonda `tools/WireCamProbe --plano [--passadas=N] referencia.ISO`, que compara bloco a bloco e figura a figura): a CUT01 da 15335.109 a menos de 0,002 mm (topo R3,833 = 1,5° exato no modelo; o Pitágoras tem R3,835); a 15335.201 (2D) e as 30 figuras da CUT01 da 15335.203 **iguais**, figura a figura (só a ordem muda). O relatório `.rel` que o Pitágoras grava ao lado do `.cnc` diz o tipo (Dois perfis / Paralela 2D / Perfil aberto), o produto (Matriz) e a compensação de cada usinagem.

### Simular programa — id 38 (qualquer documento)
Janela sem modal (`WireSimulationForm`) com o ISO da peça de corte ativa, se já existir, ou o que o usuário abrir. Lê o **programa**, não o modelo.

- Planta XY (base azul, plano de cima laranja, entradas tracejadas, M00 marcado) e vista 3D com os planos nas alturas do cabeçalho (`Altura do Plano Principal`, `Altura da Peça`) e as réguas do fio.
- Reproduzir/pausar (Espaço), velocidade, setas ←/→ por movimento, barra de posição, filtro por passada; o rodapé mostra a linha do ISO em execução.
- Resumo: movimentos, passadas (pelo registrador H), paradas, comprimento, inclinação máxima do fio (entradas incluídas, é o que se compara com o limite da máquina) e avisos de leitura.
- O caminho é o **programado**: a compensação do fio (H) é aplicada pela máquina e não aparece.
- Sem SE: `tools\WireCamProbe\bin\Release\net472\WireCamProbe.exe --simular arquivo.ISO`.

## 4.5b Nova peça (molde) — id 26 (montagem)

Cria uma peça **vazia** do molde, codificada e posicionada a partir de faces clicadas na montagem. Usa a mesma janela de seleção do "Criar eletrodo (manual)" (`FacePickForm`: face à vista pelo raio do cursor, lista, realce), com o painel `NewPartOptionsPanel`. Core: `AutoEDM.Mold` (`MoldPartNaming`, `NewPartPlacement`, `MoldProjectSettings`, `NewPartBuilder`). MCP: `se_nova_peca`.

| Regra | Valor | Onde |
|---|---|---|
| Nome | `{código do molde}.{NNN}.par` | `MoldPartNaming.FileName` |
| Séries | fixa **100–199**, móvel **200–299**, extração **300–399** | `MoldSection` |
| Próximo número | maior número **em uso na série + 1**; série vazia começa no próprio 100/200/300. Contam os arquivos da pasta da montagem (qualquer extensão — um `.dft` ocupa o número) **e** as ocorrências da montagem | `MoldPartNaming.NextNumber`, `NewPartBuilder.PlanName` |
| Código do molde | o prefixo mais frequente entre os arquivos codificados; sem nenhum, o `MD-XXXXX` do nome da pasta | `MoldPartNaming.GuessPrefix` |
| Pasta | a da montagem (recusa se a montagem não estiver salva) | `NewPartBuilder.PlanName` |
| Orientação | **a da montagem** (matriz identidade) — diferente do eletrodo, que herda a da cavidade | `NewPartBuilder.Create` |
| Origem | caixa das faces **nas coordenadas da montagem** (cada face pela pose da sua ocorrência); centro nos dois eixos de planta, ponto mais **baixo** ou mais **alto** no eixo de altura | `NewPartPlacement.OriginMm` |
| Eixo de altura | X, Y ou Z da montagem, escolhido por projeto | `MoldProjectSettings` |
| Preferências | eixo, lado da origem e última parte, por montagem, em `%LOCALAPPDATA%\AutoEDM\mold-projects.json` | `MoldProjectSettings` |

O nome é recalculado no momento de criar (outra peça pode ter nascido desde a prévia) e a criação recusa se o arquivo já existir. A montagem não é salva.

## 4.5c Refrigeração — id 27 (peça, **ordenada**)

As linhas retas de um **esboço 3D da placa** viram canais. Janela modeless `CoolingChannelForm`; Core `AutoEDM.Mold.Cooling` (`CoolingPlanner` puro, `CoolingLineReader`, `HoleDatabase`, `CoolingChannelModeler`, `CoolingService`). MCP: `se_refrigeracao_plano` (só leitura) e `se_refrigeracao`.

| Regra | Valor | Onde |
|---|---|---|
| Linhas | as arestas retas de `Constructions.Sketch3DFeatures[i].Edges[igQueryAll]`, pontas por `Edge.GetEndPoints`; clicadas (filtro linha + aresta) ou todas | `CoolingLineReader` |
| Ø do canal | 6 / 8 / 10 / 12 mm | `CoolingService.Diameters` |
| Passada de broca | linhas **colineares** encadeadas viram **um** furo | `CoolingPlanner` |
| Automático | a janela abre com **todas** as linhas dos esboços 3D (ou a seleção, se houver linha selecionada) e o plano pronto | `CoolingChannelForm.OnShown` |
| Boca na face | ponta que chega na face (medida na peça: raio de saída do material ≤ 0,5 mm); chave `L3:I` (início) / `L3:F` (fim) | `CoolingPlanner`, `CoolingExitProbe` |
| Prolongamento | passada cujas duas pontas ficam **dentro** da placa (cantos do caminho): prolongada até a face pela ponta de saída mais curta, preferindo a face **externa** (na caixa do corpo) a um bolsão; avisa se o prolongamento passar a menos de 1 Ø de outro canal | `CoolingPlanner.Plan`, `CoolingExitProbe` |
| Terminação automática | boca de prolongamento = **tampão**; ponta do caminho na face = **engate**; o usuário troca por boca na tabela | `CoolingPlanner.AutoTerminal` |
| Entrada | uma boca na face (com duas, a mais aberta: engate > tampão > passante > cega) ou a boca do prolongamento; entrada cega = **problema** | `CoolingPlanner.Plan` |
| Fundo | cruzamento → comprimento + **sobrefuro** (padrão **Ø/2**) e ponta de broca **118°** (profundidade até o ombro); ponta cega → ponta de broca na ponta desenhada; ponta aberta → fundo reto, **+0,5 mm** além da face | `CoolingPlanner.Plan` |
| Engate / tampão | furo **roscado coaxial** em cada ponta que pede: rosca de tubo da **base de furos da SE** (`Preferences\Holes\*.xlsx`, aba Threaded — strings exatas), profundidade da rosca da planilha ou **12 mm**, furo = rosca + 2 mm. Padrões: engate G1/4, tampão G1/8 | `HoleDatabase`, `CoolingChannelModeler.HoleData` |
| Modelagem | recurso de **furo** (`Holes.AddFinite` / `AddFiniteEx` com rosca cosmética). Plano: canal paralelo a um eixo → `AddParallelByDistance` do plano-base perpendicular, na boca (não depende da aresta, que morre a cada furo); inclinado → `AddNormalToCurve` na aresta **relida** antes de cada furo | `CoolingChannelModeler` |
| Roscas oferecidas | ISO Metric + ANSI Inch da base (as outras normas repetem as mesmas G/R); padrão engate **G1/4**, tampão **G1/8** | `CoolingService` |
| Conferência | referencial do esboço (origem na ponta, normal no eixo) e o furo **medido** (as faces cobrem um ponto de dentro do canal); lado errado → apaga e refaz do outro lado | `CoolingChannelModeler.TryHole` |
| Nome na árvore | `Refrigeração Ø8 - L1+L2`, `Engate G1/4 - L1:I`, `Tampão G1/8 - L3:F` | `CoolingPlanner` |

## 4.5c2 Alívio de extratores — id 35 (peça, **ordenada**)

Clica-se na face de **trás** da placa/postiço (lado da placa extratora); os furos que abrem nela ganham alívio a partir dela e a **guia** do extrator fica na outra ponta, junto à moldagem. Janela modeless `EjectorReliefForm`; Core `AutoEDM.Mold.Ejector` (`EjectorReliefPlanner` puro, `EjectorHoleReader`, `EjectorReliefModeler`). Sem ferramenta MCP por enquanto.

| Regra | Valor | Onde |
|---|---|---|
| Face | plana, perpendicular a X, Y ou Z (`seLocateFace`); ou a 1ª da seleção ao abrir | `EjectorHoleReader.ReadFace` |
| Furo da face | faces de revolução com eixo paralelo à normal, agrupadas por eixo (coaxial ≤ 0,02 mm), encostando no plano e com o eixo dentro da caixa da face; lado do material = para onde os furos vão (desempate: caixa do corpo) | `EjectorReliefPlanner.Plan` |
| Trechos | o grupo coaxial é dividido pelo **menor Ø** (onde o extrator desliza): **boca** = o que vem antes dele, desde a face de trás; **saída** = o que vem logo depois. Na saída só conta o que **fecha** o furo; raio, cone ou Ø maior da superfície da moldagem em volta dela são ignorados (MD-15428, 2026-11-09) | `EjectorReliefPlanner.Classify` |
| Fora | **roscado** (faces de Furo com `TreatmentType = igTappedHole` e de recursos Rosca); **dois Ø** (rebaixo de cabeça, escalonado ou já aliviado — o botão pode rodar de novo); **cone na boca** (chanfro, escareado) ou **cone que estreita** na saída (ponta de broca); cone que **alarga** na saída (sede do lado da moldagem) passa, e a guia vai até o começo dele; **toro na boca** (raio) ou **toro que fecha** a saída (fundo arredondado); **fundo plano** (cego); **incompleto** (caixas não cobrem o Ø); **curto** (alívio < 1 mm) | `EjectorReliefPlanner.Classify` |
| Comprimento | da face até a ponta **mais curta**: o menor começo das arestas que não encostam na face (saída inclinada/curva); as retas da costura e da divisão em metades não contam | idem |
| Guia | **2 × Ø, entre 10 e 20 mm**, para cima em 0,5 mm (convenção HASCO/DME/literatura: 1,5–3 × Ø; as normas DIN ISO 8694/6751 fixam o pino, não o furo) | `EjectorReliefOptions.GuideLengthMm` |
| Alívio | Ø + **0,5** até Ø6, Ø + **1,0** acima, para cima em 0,1 mm; profundidade = comprimento − guia; fundo reto | `EjectorReliefOptions.ReliefDiameterMm` |
| Aviso | alívios vizinhos com parede < 0,5 mm | `EjectorReliefPlanner.Plan` |
| Prévia | realce verde (aliviar) / laranja (fora); passar o mouse numa linha da tabela destaca o furo em **amarelo** no modelo | `EjectorReliefForm` |
| Escolha por furo | a caixa da tabela vale para todos: desmarcar um aprovado pula; **marcar um reprovado força** o alívio ("FORÇADO — motivo", também no log); furo curto (alívio < mínimo) não pode ser forçado. As medidas saem para todos | `EjectorHole.UserChoice`, `EjectorReliefPlanner.Plan(…, choices)` |
| Modelagem | um recurso por **grupo** de mesmo Ø e profundidade de alívio (`EjectorReliefPlan.Groups`), como o Furo de vários furos da interface: um esboço com um perfil por furo, semente `Holes.AddFinite` no 1º e `UserDefinedPatterns.AddByProfiles(N, todos os perfis, semente)` — um item só na árvore (provado em `tools/UndoProbe --multifuro`); se a SE recusar, sai um por um (`Holes.AddFinite`, `HoleDataCollection.Add` liso), esboço num plano paralelo à **face** a 0 mm (reserva: paralelo ao plano-base); centro **preso ao furo**: `IncludeEdge` da aresta da boca (relida a cada furo), construção, `Relations2d.AddConcentric(Hole2d, círculo)` (reserva `AddKeypoint`); se a SE recusar, sai solto com aviso no log; lado conferido pela medida (faces cobrem um ponto 1 mm dentro do alívio), e o lado bom vale para os seguintes | `EjectorReliefModeler` |
| Nome na árvore | grupo: `Alívio Ø5,5 × 21,5 (E20, E21, E22)`; furo sozinho: `Alívio E1 Ø6,5` (E1… pela posição na face). A conferência exige o ponto de dentro de **cada** furo coberto por uma face do recurso | idem |

## 4.5d Porta-molde — id 34 (montagem)

Monta o porta-molde — **Polimold de 2 placas, MUD (tipo gaveta), Babyplast ou Zamak** — pelas peças dispostas na montagem ativa e, rodando de novo, **troca de porta-molde nas mesmas peças** — sem reimportar modelo. Core: `AutoEDM.Mold.MoldBase` (`PolimoldCatalog`, `MoldBaseStandards`, `MoldBasePlanner`, `MoldBasePlateModeler`, `MoldBaseComponentModeler`, `MoldBaseBuilder`, `MoldBaseReport`). Janela: `MoldBaseForm` + desenho `MoldBaseView` (plano refeito a cada mudança, nada criado antes do OK). MCP: `se_porta_molde_plano` / `se_porta_molde`. Provado ao vivo por `tools/MoldBaseProbe --build` (2026-10-23): criar e trocar 25.35 → 35.40 (P1 mais grossa, Tipo 2, montagem 4, colunamento C) → 40.40 com uma placa aberta pelo usuário → 20.20 → 25.35, com caixa e volume exatos em cada placa e os volumes finais iguais aos da criação. 2ª rodada (mesmo dia): ciclo Polimold automático → 30.35 com P1 46 / P2 36 → MUD → Babyplast → Polimold, com colunas, buchas e pinos de retorno, cada placa, bolsão e componente com caixa e volume exatos e as peças dos componentes reaproveitadas na volta ao Polimold. 3ª rodada (mesmo dia, "MUD é o tipo gaveta; os padrões estão em `W:\01 - Biblioteca\Padrões\Moldes`"): gaveta e Babyplast refeitos pelos padrões da casa (`TIPO GAVETA\000.asm`, `BABY PLAST - 75 X 75\PADRAO.asm`, medidos e com as poses das peças de biblioteca lidas), com ciclo Polimold → gaveta → gaveta com a 200 do padrão → Babyplast → Polimold provado no SE: placas, ressalto, rasgos, travas e furos com volume exato, os 2 furos do meio dos lados medidos em (±72; 0), guias/puxadores/batente/M8/quadro e engate nas posições do padrão. 4ª rodada (respostas do Carlos): 100 e 200 da gaveta alteráveis sem aviso (100 = 46 por padrão); Babyplast passa ao padrão `BABY PLAST` (76 × 76, o mais usado); tipo **Zamak** (`ZAMAK\MINI`). Ciclo com Babyplast 76 e Zamak provado no SE com volumes exatos.

| Regra | Valor | Onde |
|---|---|---|
| Catálogo | 53 séries de 2 placas, sub-séries, cursos e coordenadas gerais do **CATPM2P (jun/2013)**, transcritos das páginas 5–7. R1 `E's = curso + CPE + PE + 4`, R2 `X = P − 2`, R3 `Y = I − Ø guia − 8` fecham nas 53 linhas e estão travadas por teste | `PolimoldCatalog` |
| Tipo | **Polimold** (catálogo), **MUD = tipo gaveta** (a unidade que desliza no quadro de troca rápida 7160), **Babyplast 76 × 76** ou **Zamak MINI 160 × 160**; escolhido na janela ou `familia` no MCP. Gaveta, Babyplast e Zamak seguem os **padrões da casa** em `W:\01 - Biblioteca\Padrões\Moldes` (`TIPO GAVETA\000.asm`, `BABY PLAST\PADRAO.asm`, `ZAMAK\MINI\Matriz -  via metal 2.asm`), medidos no SE e fechados sem salvar em 2026-10-23; gaveta e Babyplast levam o **número da casa** no nome do arquivo (`100 - Placa Fixa.par`, `201 - Placa Suporte.par` …). Trocar o tipo solta as espessuras e o curso forçados | `MoldBaseStandards` |
| MUD (gaveta) | unidade **246 × 170**: **100** placa fixa **46** por padrão (pode ser trocada, sem aviso — Carlos), com os rasgos das guias (7 × 23, a 12–35 da partição); **200** placa móvel de **32** (mais grossa só se as peças pedirem) com o **ressalto 186 × 110 × 5** por baixo e a rosca dos 6 M8; **201** placa suporte = **87 − 200** (o canal do lado móvel), com o **alojamento passante 186 × 110**, os 6 M8 (Ø9 + rebaixo Ø15 × 9 por baixo, em ±72 × −92/0/92) e o degrau das guias (23 do topo); **301/302** extratoras 184 × 108 × 12 dentro da 201, a 0,7 do fundo, a 302 com o rebaixo 72 × 72 × 6 do batente. **Curso = 201 − 5 − 2 × 12 − 0,7** (25,3 com a 200 de 32): a 200 mais grossa come curso, e curso insuficiente reprova. Os Ø10 com cabeça Ø16 × 5 que aparecem nos moldes são os extratores DO QUADRO — o padrão não tem pino de retorno | `MoldBasePlanner.PlanMud`, `BuildMud` |
| Babyplast | padrão `BABY PLAST` (o mais usado): metades **100 = 40** e **200 = 44**, **76 × 76** nos primeiros 19 / 23 mm a partir da partição e **75 × 75 nos 21 de trás** (degrau de 0,5 por lado), alinhadas pelas **travas dos 4 cantos** (ressalto 12 × 4,1 na fixa, rebaixo 12,1 × 4,2 na móvel — não há pino-guia); 4 M6 em 28,2 × 28,2 nas costas de cada metade (12 de fundo; finalidade a confirmar); placas de apoio **101/201** de 74 × 74 × **6**, presas por 4 M6 em 63 × 63 (Ø6,2 passante; rosca 15 nas metades); extratoras **300/301** de 70 × 70 × 12 unidas por 4 M6 em 31,2 × 31,2 (rebaixo Ø11 × 6,5 na 301), a um **curso** da placa de apoio móvel (o padrão tem 26). Espessura diferente de 40/44 = aviso. A pasta `BABY PLAST - 75 X 75` é a versão antiga (toda 75, travas de 11,5) e não é usada. Não gira | `MoldBasePlanner.PlanBabyplast`, `BuildBabyplast` |
| Zamak | padrão `ZAMAK\MINI`: **FIXO** 160 × 160 × **39** e **MÓVEL** × **40** (mais grossas só se as peças pedirem), presas por 4 M8 que entram **pela partição** (Ø9 + rebaixo Ø15 × 9, em ±70 × ±60) no cavalete fixo e nos paralelos; **4 guias Ø12** com a furação **1 mm fora de centro em C** (anti-inversão: ±51 × −55,5 / 57,5), cegas na FIXO deixando 2,6 atrás e passantes na MÓVEL — só os furos, como no padrão; **paralelos** 37,9 × 160 × (2 × 16 + curso; 45 no padrão) nas bordas de A, com a rosca dos M8 da MÓVEL (20) e dos 6 M8 do cavalete móvel (16 — no padrão o paralelo não tem essa rosca); **extratoras 1/2** de 130 × 80 × 16 sobre o cavalete móvel, unidas por 6 M8 também 1 mm fora de centro (Ø7,8 + rebaixo Ø13 × 10 na de baixo, como no padrão); **4 pinos de retorno Ø8 sem cabeça** (±22,5 × ±55) cravados 13,4 na extratora de cima, passantes na MÓVEL — peça `PR 08 x L` (L = MÓVEL + curso + 13,4); **cavaletes** fixo e móvel 220 × 200 × 20 com janela passante 91 × 91; curso = o pedido, no mínimo 13 (o do padrão) | `MoldBasePlanner.PlanZamak`, `BuildZamak` |
| Componentes e biblioteca | **Polimold**: caixas "Colunas e buchas" e "Pinos de retorno", uma **peça por código** em todas as posições — coluna `CG`/`C` (sem guia na PBS quando o colunamento é A) com a cabeça rebaixada 6 no topo da P1 e ponta no menor L1 padrão que passa a P2 + 5 (ex.: `CG 24 046 046`), bucha `BG`/`B` com a cabeça no fundo da P2, a de **anti-inversão** com o Ø menor no canto (+A, −C) como no 15354 (3035); pino de retorno `PR d x L` com cabeça Ø d+8 × 7 no fundo da CPE. **Zamak**: "Pinos de retorno" gera os `PR 08 x L` sem cabeça; as guias são só furos (o padrão não tem colunas como peças). **Gaveta**: a caixa "Quadro 7160, guias e puxadores (biblioteca)" põe **por referência**, na pose lida do `000.asm` (girada 90°, porque o padrão tem o comprimento em X), o quadro `7160 - PORTA MOLDE ESPECIAL 256X296MM.asm`, as 4 guias `8760.001v3`, os puxadores `8748.007/008`, o batente `8760.018` e os 6 M8 `10395`; ficam de fora engates e bujões da refrigeração (são do molde) e os parafusos que pedem furo lateral. **Babyplast**: "Engate de extração (biblioteca)" põe o `8760.019` no centro da 301. Os caminhos são relativos à raiz `ToolroomFolder` do config.json (`ToolroomPaths`); arquivo de biblioteca fora do alcance (rede, outro computador) ou raiz vazia vira aviso | `BuildPolimoldComponents`, `MoldBaseStandards.LibraryParts`, `MoldBaseBuilder.PutLibraryParts` |
| Janela | à esquerda o tipo, as caixas, a grade das peças, disposição, regras da casa e as espessuras Polimold (desligadas nos outros tipos); à direita o **desenho**: corte (placas coloridas por lado fixo/móvel/extração, alojamento, ressalto, travas, rasgos e guias da gaveta, peças hachuradas, componentes, partição e seta do curso) e planta (placa, área útil tracejada, área pedida pontilhada, peças, furos, componentes, travas e guias). Passar o mouse numa placa mostra as medidas e os recursos dela. Tudo segue as caixas de seleção | `MoldBaseForm`, `MoldBaseView` |
| Peças lidas | ocorrências do 1º nível, caixa por `Occurrence.GetRangeBox` (coordenadas da montagem). Ocultas, **eletrodos** (`_EE`, `_EDM`) e **porta-molde/quadro já referenciado** (caminho com "PORTA MOLDE" ou peça de biblioteca dos padrões) ficam fora por padrão; as peças da pasta do porta-molde não aparecem. Com ocorrências do 1º nível selecionadas, só elas entram; seleção que não casa com nenhuma (o porta-molde, uma face, algo dentro de subconjunto) é ignorada. A janela deixa marcar o que entra e o que é **produto**, e a escolha fica lembrada para o projeto | `MoldBaseBuilder.Scan`, `InitialOptions`, `RememberItems` |
| Produto | peça cujo nome **não** segue `NNNNN.NNN` (os postiços seguem). A altura dele é a altura a extrair; sem produto, usa a altura das peças acima da partição e avisa | `Scan`, `MoldBasePlanner.Plan` |
| Eixo de altura | o do projeto (`MoldProjectSettings`, o mesmo do "Nova peça"); lado fixo (P1, PBS) para **+** ou **−** | `PlanAxes`, `Place` |
| Partição | automática = **0** quando as peças atravessam a origem; senão a base delas. Pode ser digitada | `MoldBaseBuilder.Content` |
| Centro | origem da montagem (padrão) ou centro das peças; com centro na origem a área conta o deslocamento | `MoldBasePlanner.Plan` |
| Série | a de **menor placa A×C** cuja área útil X×Y comporta as peças + **margem lateral** (padrão 20 mm por lado, o espaço da refrigeração), testando também a planta **girada 90°** | `MoldBasePlanner.Plan` |
| P1 / P2 | a menor espessura da faixa da série ≥ altura das peças daquele lado + **fundo mínimo** (padrão 20). Sub-série = (índice P1 − 1)·n + índice P2. Espessura forçada fora da faixa da série = **reprovação** (placa fora do catálogo; o código sai com `??`); trocar a série solta P1/P2/curso forçados | `PolimoldCatalog.SubSeries` |
| Curso | o menor dos 3 da série ≥ altura a extrair + **folga** (padrão 10); define a altura dos espaçadores. Curso forçado com série automática faz subir de série até ele atender | `MoldBasePlanner.Plan` |
| Código | `série tipo sub-série aço curso montagem+colunamento`, ex.: `3035 4 15 1 2 5B` — o mesmo dos arquivos Polimold da casa | `MoldBasePlan.OrderCode` |
| Pilha | PBS / P1 // P2 / PS / espaçadores / PBI; CPE e PE entre os espaçadores, PE sobre encostos de 4 mm. Tipo 4 = placas base com largura **B** (aba), Tipo 2 = **A** | `MoldBasePlanner.BuildPlates` |
| Furos | colunas D×E Ø D2 (A: P1/P2; B: + PBS e PS; C: + PBI), parafusos F×G (passante nas placas base, cego 2·d em P1 e PS), guias da extratora H×I (montagens 2/4 saem da PBI, 3/5 da PS; H = 0 → 2 furos na linha de centro), pinos de retorno L×M (montagens 4–6: P2, PS, CPE), parafusos Pf3 J×K (PE passante, CPE cego 1,5·d — passante quando o cego não deixa 2 mm), **espaçadores**: Pf2 sempre e colunas no colunamento C, fora do centro da peça — a ocorrência do lado −A vai girada 180°. Parafuso no **Ø nominal** (referência de posição) | `BuildPlates`, `SpacerHole` |
| Conferências | área útil; fundo de P1/P2; curso; **corredor de refrigeração** (eixo de um canal reto, de borda a borda, entre as peças + 5 mm de aço e a face externa − 15 mm, fora de todo furo da placa + 5 mm); **flexão da placa suporte** (MISUMI #017, 40 MPa sobre a área do produto, limite 0,05 mm) | `MoldBasePlanner.Check`, `CoolingWindow` |
| Arquivos | `<pasta da montagem>\Porta Molde - <montagem>\Porta Molde.asm` + uma peça por placa (`PBS - Placa Base Superior.par` …; os dois espaçadores são a mesma peça; gaveta `100 - Placa Fixa.par`, `200 - Placa Móvel.par`, `201 - Placa Suporte.par`, `301`/`302`; Babyplast `100 - Metade Fixa.par`, `101`, `200`, `201`, `300`, `301`; Zamak `PBS - Placa Cavalete Fixa.par`, `P1 - Fixo.par`, `P2 - Móvel.par`, `ESP - Paralelo.par`, `CPE - Extratora 1.par` …) e uma por componente (`CG 24 046 046.par`, `PR 14 x <L>.par` …); as peças de biblioteca entram por referência, sem cópia. Placas, componentes e peças de biblioteca que o plano novo não usa saem da submontagem. Uma pasta **por montagem**: o botão rodado na montagem de EDM, na mesma pasta do molde, não mexe no porta-molde do molde. Criação que falha no meio apaga o que gravou | `FolderFor`, `CreateBase` |
| Variáveis da placa | `Largura`, `Comprimento`, `Espessura`; por grupo `<Grupo>_EntreA`, `_EntreC`, `_D`, `_Prof`, `_Forma`; `Bolsao_*`, `Ressalto_*` (ligadas às cotas); `Cantos_*`, `Rasgo_*` e `Degrau_*` guardam a medida com que travas, rasgos e degrau foram feitos (mudou = refeitos, porque não seguem as cotas da placa); recursos `PM_Placa`, `PM_<Grupo>`, `PM_Bolsao`, `PM_Ressalto`, `PM_Cantos`, `PM_Rasgos`, `PM_Degrau` (anel aninhado: `End(1 | 8192)`). Grupos com a furação fora de centro (Zamak) levam os centros um a um, sem cota de posição. Rasgos desenhados em coordenadas reais da peça (`Profile.Convert3DCoordinate`) e cortados simétricos | `MoldBasePlateModeler` | `MoldBasePlateModeler` |
| Variáveis da submontagem | `AutoEDM_PortaMolde` (marca), `PM_Familia`, `PM_Guias`, `PM_PinosRetorno`, `PM_Serie` (0 fora do Polimold), `PM_SubSerie`, `PM_P1`, `PM_P2`, `PM_Curso`, `PM_CursoN`, `PM_Espacador`, `PM_Tipo`, `PM_Aco`, `PM_Montagem`, `PM_Colunamento`, `PM_Girado`, `PM_LadoFixo` — relidas na próxima vez | `WriteConfig`, `ReadExisting` |
| Trocar | as mesmas peças recebem os valores novos; grupo de furos que mudou de **forma** (4 ↔ 2 furos, um lado, passante ↔ cego) ou apareceu/sumiu é refeito; pilha reposicionada. **Duas fases**: todas as placas em memória e só então grava; antes, cópia dos arquivos em `_antes\<data-hora>` (apagada no sucesso). Arquivo do porta-molde aberto numa janela com alteração não salva = **recusa antes de tocar em qualquer coisa**; aberto e limpo = atualizado e a janela continua aberta. Cada placa é conferida por caixa, **volume** (placa − furos) e status dos recursos `PM_*` | `UpdateBase`, `OpenForEdit`, `MoldBasePlateModeler.Verify` |
| Posição | giro de 90° e lado fixo vão na **matriz da ocorrência** da submontagem (as placas são sempre modeladas com A no X local); a matriz é **lida de volta** e comparada com a gravada (desvio 0 mm medido, com e sem giro) | `MoldBaseBuilder.Place` |

A montagem ativa **não é salva**; a pasta `Porta Molde` e os arquivos dela são. Rodar de novo começa pela configuração do porta-molde existente (conferida com as peças de agora); "Série, P1/P2 e curso automáticos" recalcula. Editar à mão uma variável da placa no Solid Edge funciona (a peça acompanha), mas a pilha só é reposicionada quando o botão roda de novo.

**Não modelado (ainda):** parafusos como peças no Polimold (os furos estão no Ø nominal); guias da extratora como peças; encostos; rasgo de fixação do Tipo 2; anel de centragem e bucha de injeção (o catálogo Polimold não os tabela); porta-molde de 3 placas; na gaveta, os furos laterais dos parafusos das guias e dos puxadores e os do batente (os parafusos não são postos); engates e bujões da refrigeração.

**A confirmar com o Carlos:** para que servem os 4 M6 em 28,2 × 28,2 nas costas das metades do Babyplast; as roscas dos 6 M8 do cavalete móvel do Zamak nos paralelos (o padrão não tem); se a furação 1 mm fora de centro das extratoras do Zamak é proposital; o canto da anti-inversão (+A, −C) nos outros Polimold; se `MINI MOLDES` vira tipo.

## 4.5e Des. 2D — id 30 (peça ou chapa)

O botão abre a escolha **Torno / Chaparia (dobra) / Chapa plana** com a opção do documento já marcada: chapa plana (`PlateDrawingBuilder.LooksFlat`) → Chapa plana; `.psm` (tipos 4 e 9) ou `.par` com padrão plano → Chaparia; senão Torno. A que não serve fica desabilitada com o motivo. A **quantidade** (Chaparia e Chapa plana) vai nas NOTAS. O desenho nasce do template da casa e fica **aberto, sem salvar**; título e Nº vazios/genéricos da peça são preenchidos (a peça fica alterada, sem salvar).

**Torno com chatos** (2026-12-04, 15428.309-CDT) — plano PARALELO ao eixo não recusa mais a peça: vira `FlatFace` em `TurnedProfile.Flats` (`TurnedProfileReader.ToFlat`). Regra pura em `FlatPlan` (`FlatPlanTests`): par de normais opostas = uma cota entre os planos (material entre eles = coluna de eixos; rasgo = coluna de furos), chato sozinho = eixo até o chato, valores iguais (sextavado) uma vez só. No desenho a vista lateral olha de frente para o chato (`ViewFrame.For`), na vista de topo os chatos viram retas e a cota sai embaixo dela, com a tolerância da cor; os cliques seguem a ordem da Chaparia (o 1º par mediu o comprimento da reta, 12,845 em vez de 26). Comprimento do chato no eixo ainda não é cotado. Plano inclinado em relação ao eixo continua recusando. Faces de revolução partidas pelo chato (mesmo tipo, Z, raio e cor) contam uma vez (`TurnedDimensionPlan.Unsplit`): antes saía "2x Ø30" e "6x" chanfro.

**Modos Torno e CDT** (Carlos, 2026-12-08, 14862.100 — placa de cavidade torneada) — a janela do Des. 2D tem **Torno** e **CDT** (centro de torneamento, SEM eixo Y). `TurnedProfileReader` lê cada face como `TurnedFaceSample` (geometria, arestas circulares com `Edge.IsClosed`, total de arestas fechadas, normal no meio) e `TurnedFaceClassifier` (puro, `TurnedFaceClassifierTests`) decide:

| Face | Torno | CDT |
|---|---|---|
| cilindro/cone/toro no eixo; plano perpendicular no Z onde termina uma face de revolução | perfil (cotado) | perfil (cotado) |
| plano paralelo ao eixo | ignorado (mas a vista lateral continua de frente para ele, `PreferredView`) | chato/rasgo (`FlatPlan`) |
| cilindro paralelo fora do centro com círculo fechado, voltado para o próprio eixo (+ cone de ponta, fundo plano) | ignorado | **furo axial** (`CdtHole`): Ø, raio e ângulo C, profundidade, ponta de broca, lado de entrada |
| cilindro perpendicular cuja linha passa pelo centro, com aresta fechada | ignorado | **furo radial**: Ø, Z, ângulo; entrada no Ø de fora é curva de sela (sem círculo): círculo só no fundo; sem nenhum = passante |
| cilindro paralelo com arco, plano perpendicular fora das pontas do perfil, arredondamento reto (sem aresta fechada) | ignorado | fresamento na face (C+X), listado, ainda sem cota |
| plano inclinado, superfície livre, furo radial deslocado, furo/parede curva inclinada | ignorado | **fora dos limites**: o botão lista e pergunta antes de desenhar |

Regras que a 14862.100 ensinou: o eixo vem do MAIOR cilindro (o primeiro pode ser um furo fora do centro); a aresta circular que conta para o perfil é só a centrada no eixo (furo na ponta não muda o anel da face); ter arco no Ø de fora não faz de um plano perpendicular uma face de perfil (fundo de rasgo radial e degrau de chato também têm). Furos iguais (`CdtHolePlan`) saem numa cota: na vista de topo (arestas ocultas ligadas), Ø de cada trecho com "Nx" e `SubfixString` = profundidade/"PASSANTE" (+ "Nx A 90°" quando a passo igual), e a posição do centro do furo a partir do centro da peça na horizontal/vertical (a SE às vezes mede o raio da furação: vale, e a linha fica paralela). Furo radial: a vista lateral olha de frente para ele (sem chato), Ø e posição a partir da face zero. Com detalhe não cotado, caixa "NOTAS: DEMAIS DETALHES CONFORME 3D." no canto superior esquerdo. GD&T: face plana partida em pedaços dá um quadro por Z. Medido no SE 2023: cota entre dois pontos-chave com `TrackDistance = 0` fica degenerada (pontos-chave zerados); `PlaceAcross` resolve pela resposta linear do ponto 4 amostrada em 0,01 e 0,02. Faces internas no eixo são listadas para a **vista em corte**, ainda a fazer: rota da API `DrawingView.CuttingPlanes.Add()` → `CuttingPlane.Profile` → `CuttingPlane.CreateView(DraftSectionViewType)` (não provada ao vivo). MCP: argumento `modo` (`torno`/`cdt`) em `se_desenho_2d_plano` e `se_desenho_2d`.

**Disposição do torno/CDT** (Carlos, 2026-12-08: "espaço mal aproveitado, cotas se sobrepondo") — `TurnedLayoutRules` (puro, `TurnedLayoutRulesTests`) estima as faixas de cota de cada vista (`SideRoom`/`EndRoom`) e escolhe a maior escala da casa em que topo + lateral cabem entre o carimbo e a tabela de revisões; o conjunto fica centrado e a vista de topo pode descer ao lado do carimbo. A isométrica vai embaixo à esquerda e, depois das cotas, cresce até o que de fato está acima dela (`GrowIso`). Ø dos furos na vista de topo: chamada horizontal para a direita (esquerda só se a direita cruzar outro furo), texto sempre deitado (`Style.TextOrientation = 1`, depois da ponta), rebaixo e furo no mesmo furo, um embaixo do outro, PROF./PASSANTE no Ø menor. Posição do furo na horizontal/vertical (`MeasurementAxisEx = 3`); cotas de chato em fileiras por direção. 14862.100: 1:1 → 2:1.

**Corte A-A e GD&T do torno/CDT** (Carlos ajustou o Desenho21 à mão, 2026-12-08). Peça com face interna ganha o corte A-A embaixo da vista de topo, pela linha de centro; os Ø, ângulos e quadros internos saem da lateral e vão para ele: Ø de baixo embaixo com o quadro à esquerda, ângulo interno colado no topo do corte (texto à direita do eixo), Ø de cima uma fileira acima; altura do chato à direita do corte. Na lateral: cotas de estação a ~9 mm da peça (36 mm se houver ângulo/chanfro externo); o B é a face zero escolhida; o quadro de outra face plana pendura na linha de chamada da estação dela, no topo e para fora; o fundo de furo cego não leva quadro; o Ø de ponta a ponta fica do lado oposto à face zero, com o A logo abaixo. Vista de topo: posições do furo empacotadas em fileiras pelo comprimento (a menor perto da peça), rasgos com "PROF." em cima à esquerda, chamadas de Ø radiais (inclinam 45° quando sairiam na vertical, preferindo o furo de lado), profundidade do rebaixo contando o chanfro de entrada, marcas de centro. Isométrica embaixo à esquerda com o balão de propriedades acima dela. A janela do botão já vem com **Torno** marcado em toda peça que não é chapa (um disco parecia chapa plana). Lista de face zero (`TurnedZeroFace.Candidates`): as mais remotas primeiro — as duas pontas, depois os ressaltos da ponta para o meio —, com o lado de menor Ø na frente (Ø da maior face plana de cada ponta; o chanfro de 0,5 da 14862.100 decide); a 1ª vem marcada.

**Símbolo de referência (A/B)** — triângulo na feição, chamada e caixa fora da peça (`DatumSymbol`). Medido no SE 2023: `DatumFrames.AddByTerminator` sozinho dá só a caixa colada; `AddVertex` liga chamada e triângulo, e a chamada sai sempre perpendicular ao elemento preso (o Y do vértice é ignorado, `BreakLine` não aparece). Face plana: preso na linha de chamada da cota no eixo dela, 6 mm acima da peça, chamada de 10 mm para o lado de fora. Eixo: ponta de baixo da cota de Ø, chamada para baixo (ainda não visto no SE). Peça vinda de Cópia de peça não traz a rosca: o furo roscado sai como Ø da broca.

**Chaparia** — `Drawing/SheetMetalDrawingBuilder.cs` (regras puras em `SheetMetalDrawingRules`, cobertas por `SheetMetalDrawingRulesTests`):

| Passo | Regra / valor | Onde |
|---|---|---|
| Padrão plano ausente | `FlatPatternModels.Add` + `FlatPatterns.Add(aresta, face, vértice, 0)` pela maior face plana e a aresta reta mais longa; a chapa fica alterada, sem salvar | `CreateFlatPattern` |
| Escala | a maior da casa em que a planificada com as fileiras de cota de cada lado cabe na coluna esquerda (64 %) e, abaixo dela, a dobrada + lateral + NOTAS até o carimbo; a vista é criada em 1:1, planejada e reescalada (`ScaleFactor`). Altura do perfil × profundidade pela linha de dobra mais comprida (`FoldProfile`: perfil U 118×42×30 → 42 × 30; caixa 178×178×63 → 63 × 178) | `ChooseScale`, `FoldProfile` |
| Planificada | `AddSheetMetalView(…, 2)`, deitada (`SetRotationAngle(π/2)`) quando sai em pé; dobra = `DVLine2d.EdgeType 6`; canto sup. esquerdo do quadro | `Create` |
| Cotas da planificada | `SheetDimPlan.Flat` (regra pura, `SheetDimPlanTests`), tudo em linha de base: ACIMA dobras verticais e degraus do contorno (recortes/entalhes) a partir da esquerda, comprimento por fora; DIREITA dobras/degraus horizontais a partir de baixo; ESQUERDA altura dos centros de furo e a largura por fora; ABAIXO posição dos centros de furo; um Ø por diâmetro com "Nx". Degrau a ≤ 3 mm de uma dobra = alívio (não cota); coordenada repetida = uma cota; escada de 7 mm | `SheetDimPlan`, `DimWriter.Apply` |
| Tabela de dobras | `DraftBendTables.Add`; cabeçalhos SEQ. / RAIO / ÂNGULO / SENTIDO, colunas Feature e Included Angle escondidas; canto sup. direito. Todas as dobras no mesmo sentido: coluna SENTIDO escondida e nota "TODAS AS DOBRAS PARA BAIXO/CIMA" (o texto da célula Down/Up **não** aceita sobrescrita, medido 2026-12-07) | `BendTable`, `DirectionNote` |
| Dobrada | entre as vistas 4, 1 e 2, a de mais arcos de raio de dobra; abaixo da planificada; pontas das abas curtas (retornos) e comprimento embaixo (espessura só nas NOTAS); altura na própria vista se topo e base se sobrepõem em X, senão na lateral; largura na lateral | `Create`, `FoldSteps` |
| Solda | dobras verticais **e** horizontais = cantos fechados: chamada "PREENCHER FOLGAS COM SOLDA" na isométrica, como o balão do Carlos no BASE.dft (`Balloons.Add` no ponto do texto, `Callout = 1`, `Leader`, `AddVertex` no canto, `SetTerminator` na aresta, `BreakLine`). Medido: vértice 1 = seta, último = texto; `SetTerminator` desloca o balão inteiro, por isso os vértices são repostos depois | `WeldNote`, `HasClosedCorners` |
| Layout (Carlos afinou no BASE, 2026-12-07) | conjunto planificada + dobradas empurrado para a direita (metade da sobra da coluna, até 25 mm); tabela de dobras presa pelo canto superior direito (`AnchorPoint = 1`) a 15 mm da borda, 0,86 × altura; isométrica na maior escala da casa que caiba entre o carimbo (0,222 × altura) e a tabela, alinhada à direita; NOTAS no canto inferior esquerdo (14 mm) | `ShiftRight`, `TableBottom`, `IsoBox`, `PlaceIso`, `Notes` |
| Ø | Ø **radial** (`AddRadialDiameter`) com o texto fora da peça: `TerminatorPosition = false`, `BreakPosition = 3`, `SetKeyPoint(3, joelho)`; joelho no canto direito alto/baixo da vista, passando a fileira de cotas da direita, ou chamada curta a 45° quando o canto fica a mais de 65 mm do furo. O patamar com texto horizontal (`Leader`) é só leitura pela API — sai só arrastando na tela | `DimWriter.PullOut` |
| Cota apertada | menos de 8 mm no papel: texto e setas por fora, do lado da borda de referência (`BreakPosition` 3/1, `TerminatorPosition = true`, `BreakDistance` 4,5 mm) | `DimWriter.TextOutside` |
| NOTAS | caixa no canto inferior esquerdo: material (`MechanicalModeling/Material`, lido por índice), espessura, quantidade, corte a laser, sentido das dobras, furos passantes, solda dos cantos | `PlateDrawingRules.BentNotes` |
| Conferência | cliques alinhados (mesma altura / mesma abscissa), depois linha ↔ ponto final; aceita só \|valor − esperado\| ≤ 0,02 mm **e** a linha de cota no alvo e no eixo certo | `PickOrder`, `DimWriter` |

Chapa dobrada modelada como peça comum (`.par`, sem recurso de chapa) não planifica — refazer como `.psm`. `.par` com recursos de chapa e padrão plano (o BASE.par) funciona.

**Conferência das cotas de furo e degrau** (2026-12-07): clique na aresta pelo **meio** dela; a Solid Edge escolhe sozinha o eixo da cota e às vezes mede o outro — `DimWriter.Measure` lê o valor e, se não bate, inverte `MeasurementAxisDirection` e lê de novo (resolveu os 5 furos do BASE e a "aba a 13"). Furo aceita também a distância da borda oposta (L − x).

**Chapa plana** — `Drawing/PlateDrawingBuilder.cs` (regras em `PlateDrawingRules`): mesma leitura do DXF CNC (`PlateCncDxfExporter.Analyze`); vista principal deitada no canto sup. esquerdo com o mesmo `SheetDimPlan` da planificada (recortes, furos, comprimento, largura), escala pela fileira de cotas (`ChooseScale` com fileiras: 62 % × 58 % da folha); vista da espessura embaixo; isométrica embaixo à direita e NOTAS no canto inferior esquerdo (mesmo arranjo da Chaparia); NOTAS com material, quantidade, nome do arquivo de corte, furos e canais. Contorno sem borda reta (disco) cai nas cotas totais pelos extremos. Gerado pela sonda no TAMPA DO TANQUE (2026-12-07: 12 cotas conferidas); falta o clique no botão.

## 4.5f DXF de corte — id 36 (peça, chapa ou montagem)

DXF de corte de chapa. Nasceu para a fresadora de chapa plástica com canais de encaixe — trazido da revisão PVC/PC do
SaltSpray (2026-11-24), onde gerou os 29 arquivos de `4- CORTES CNC`; botão validado no SE em 2026-11-30. Desde
2026-12-08 serve a qualquer processo (pedido do Carlos): fresadora CNC, laser, plasma ou oxicorte, e chapa dobrada
pela planificada. Código: `Drawing/PlateCncDxfExporter.cs` (COM), `Drawing/PlateCncDxf.cs` e `Drawing/CutProcess.cs`
(regras puras, cobertas por `PlateCncDxfTests` e `CutProcessTests`); janela `UI/CutProcessForm.cs`. Só lê o modelo,
exceto a chapa (.psm) aberta sozinha e dobrada sem padrão plano, que ganha um (fica alterada, sem salvar).

| Processo | Regra / valor | Onde |
|---|---|---|
| Sugerido na janela | plástico → CNC; aço carbono (e material desconhecido) até 12,7 mm → laser, até 25,4 → plasma, acima → oxicorte; inox/alumínio/cobre até 12 → laser, acima → plasma. Material e espessura da peça ativa ou da 1ª ocorrência selecionada (espessura = menor lado da planificada, se houver) | `CutProcessRules.Suggest`, `PlateCncDxfExporter.Peek` |
| Pasta | `CORTES CNC`, `CORTES LASER`, `CORTES PLASMA`, `CORTES OXICORTE` ao lado do documento; nome do arquivo igual | `CutProcessRules.FolderName` |
| Furo mínimo (térmicos) | laser = espessura (≥ 1 mm), plasma = 1,5 × espessura (≥ 5 mm), oxicorte = 2 × espessura (≥ 10 mm). Círculo de `CORTE` menor que isso (e que não é o contorno da peça) vira cruz do tamanho do furo na camada `FURAR`, para furar depois | `CutProcessRules.MinHoleMm`, `Apply` |
| Canal (térmicos) | `CANAL_*` sai do arquivo e o resumo lista as camadas ignoradas | `CutProcessRules.Apply` |
| Avisos de material | PVC no térmico (solta cloro); oxicorte em inox/alumínio; aço na fresadora | `CutProcessRules.MaterialWarning` |
| Chapa dobrada | peça com padrão plano é lida pelo corpo da planificada (`FlatPatternModels.Item(1).Body`); padrão desatualizado (`IsUpToDate` falso) = pulada com aviso. Zona de dobra = face do lado visto cuja área fica entre a da face interna (r) e a da externa (r + e) de uma dobra do dobrado (faces cilíndricas parciais, ≥ 4 arestas, pareadas por raio r / r+e e razão de áreas r/(r+e)); a linha de centro (meio das duas retas que ela divide com as abas) vai para `DOBRA`. Aresta dividida por duas faces coplanares não é corte. Medido no BASE.par: dobras R2/R5 com 527,8/1319,5 mm² e faixa de 789; R1/R4 com 263,9/1055,6 e faixa de 525,1 | `Analyze`, `CutProcessRules.PairBends`, `IsBendZone`, `BendCenterLine` |

| Passo | Regra / valor | Onde |
|---|---|---|
| Quais peças | peça/chapa ativa = ela, quantidade 1; montagem = arquivos das ocorrências selecionadas (subconjunto selecionado = todas as peças dele), quantidade = ocorrências na montagem inteira, filho × pai em cada nível | `ExportActive`, `CountOccurrences` |
| É chapa? | espessura = menor lado da caixa; recusa se espessura > largura / 3 ou se não há face plana nas duas pontas da espessura | `Analyze` |
| Canal | face plana paralela entre as duas extremas; abre para o lado da normal (`Face.GetNormal` no meio do parâmetro); profundidade medida dessa face | `Analyze` |
| Parede de canal | laço do fundo entra no canal se alguma aresta é coberta por face lateral que **sobe** do fundo para a abertura; furo passante no fundo desce e fica fora (sem isso, o anel de 4 mm da 201.01 virava um rebaixo de 618 × 504) | `PlateCncDxf.IsGrooveWall` |
| Contorno | todos os laços da face **inteira**, a do lado oposto aos canais — do lado dos canais a face sai partida em tiras quando o canal atravessa a peça | `Analyze` |
| Vista | pelo lado dos canais (maioria); x = maior lado, y = normal × x; origem no canto mínimo | `Entities` |
| Entidades | reta = LINE; 3 amostras sobre um círculo = ARC (anti-horário) ou CIRCLE; senão polilinha de 24 segmentos | `PlateCncDxf.FromSamples` |
| Arquivo | R12 (AC1009), mm; camadas `CORTE`, `CANAL_PROF_<d>MM` (`CANAL_VERSO_PROF_` para canal do outro lado), `DOBRA`, `FURAR`; nome `código - MATERIAL - esp mm - N pc.dxf`, `PC` → `POLICARBONATO`; pasta do processo ao lado do documento ativo | `PlateCncDxf.Write`, `FileName` |
| Conferência | contorno do DXF contra a caixa da peça (±0,05 mm); diferença aparece no relatório | `Write` |

Por que não `SaveAsFlatDXFEx`: com canais de profundidade parcial ele exporta uma tira só (301.03: 204 × 133 em
vez de 204 × 300) ou, do lado inteiro, mistura furo passante e parede de canal nas camadas `UP_FEATURES`/
`DOWN_FEATURES` e acrescenta linhas de centro — a fresa cortaria o que era para rebaixar.

## 4.5g Montagens EDM e WEDM — ids 32 e 39 (peça, ou montagem com a peça selecionada)

O **Desenho de processo** (id 32) prepara a peça para CDU, CDT, EDM e WEDM numa janela só (Carlos, 2026-12-16). CDU/CDT
continuam sendo peças vinculadas em `_WP.asm` (`ProcessDrawingBuilder`). A janela abre sem nada marcado. EDM e WEDM são uma **montagem com a peça original
já posicionada**. O **Novo plano EDM** (id 39) abre a mesma janela só com EDM marcado, e o **Criar Eletrodos** numa peça
usa o mesmo construtor, no automático. Código: `Mold/ProcessSetupBuilder.cs` (pasta + COM), `Mold/ProcessPose.cs` (pose,
pura), `Mold/ProcessSetupPick.cs` (plano e ponto clicados), janela `UI/ProcessMachineForm.cs`, testes em `ProcessSetupTests`.

| Passo | EDM | WEDM |
|---|---|---|
| Montagem nova | `<código>\<código>_EDM\<código>_EDM.asm` + subpasta `Eletrodos` | `<código>\WEDM\<código>_WEDM.asm` + `<código>_WEDM.CUT01.par` vazia, na origem (nome que o Programa CUT 20 lê) |
| Já existe (só abre) | procurada em `<código>_EDM\`, `EDM\`, na pasta do item e na da peça | idem, com `<código>_WEDM\` e `WEDM\` |
| `<código>.asm` na pasta do item (montagem feita à mão, ex. 13069.106) | a janela avisa e mostra "Abrir `<código>.asm`", já marcado; desmarcar cria a `_EDM`. O Criar Eletrodos cria e avisa | idem, com a `_WEDM` |
| Lado de cima | automático (face de fechamento pintada; sem ela, +Z), um eixo, ou plano clicado | +Z, outro eixo, ou plano clicado |
| X0 Y0 | centro do bloco | centro do bloco, ou ponto clicado |
| Z0 | plano clicado; senão a face `10 - FECHAM.` virada para o lado escolhido; senão o topo, com aviso | **base da peça** (o plano principal do Pitágoras é Z 0 e a altura vai para cima). Com calço informado, a base do calço: a peça começa em Z = altura dele |

| Regra | Valor | Onde |
|---|---|---|
| Peça | peça ativa, ou a ocorrência selecionada na montagem; precisa estar salva | `ProcessDrawingBuilder.ResolveSource` |
| Pasta | primeira `02 - PROCESSO` (`ProcessFolderName`) subindo da pasta da peça; sem ela, `ProcessFolderDialog` pergunta onde criá-la, e ela só nasce no Build. O Criar Eletrodos não pergunta: sem a pasta, salva ao lado da peça | `ProcessSetupBuilder.Plan` |
| Código | nome da peça sem `_CDU`/`_CDT`/`_WP` | `CodeOf` |
| Clique no modelo | raio de visão pelo pixel (peça sozinha ou montagem do molde, levado ao espaço da peça pela pose); recusa face de outra peça. Face plana já selecionada na peça entra como plano clicado | `ProcessMachineForm.PickByView` |
| Ponto | o mais próximo do clique entre vértices, meios de aresta reta e centros de círculo da face; no círculo inteiro, clicar na borda vale pelo centro | `ProcessSetupPick.Nearest` |
| Face inclinada | eixo a mais de 0,01° = inclinada: base e centro saem da malha do corpo (0,01 mm), porque a caixa girada é maior que a peça | `ReadPose` |
| Matriz | layout do `PutMatrix` detectado ao vivo (`PutOrigin` conhecido, `GetMatrix` + `GetTransform`); depois relê e confere | `Build`, `OccurrenceTransform.FromMatrix` |
| Fixação | `Relations3d.AddGround`; a montagem é salva e fica aberta | `Build` |

De fora: `DrawingProbe --plano-edm=<par> [--fio] [--lado=PlusX] [--zero=x,y,z] [--calco=mm]`, numa pasta de teste. Medido em 2026-12-08 (EDM,
versão antiga): placa 788 × 338 × 1,5 com +Z → caixa (−394…394, −169…169, −1,5…0); com +X → (−0,75…0,75, −169…169, −788…0).
WEDM rodado pelo Carlos em 2026-12-16 na 13069.106 (pino 17,2 × 1,82 × 2,52): plano +Z e canto clicados, base em Z 0, origem no
canto, `CUT01` vazia na montagem. Faltam no SE: EDM pelo fechamento pintado, calço, face inclinada e clique na montagem do molde.

## 4.5h Fechar alojamento — id 40 (peça, **ordenada**)

Prepara a peça de processo para o CAM de fio (Carlos, 2026-12-09). O processista fazia à mão: espessura nas paredes
do alojamento, excluir o furo que sobra e furar a passagem do fio. Agora o botão faz isso em cada alojamento
**passante** (encaixe de postiço, furo de extrator) de que uma parede foi escolhida. Código:
`Mold/PocketClose/PocketClosePlanner.cs` (regras puras, testes em `PocketClosePlannerTests`) e
`PocketCloseModeler.cs` (COM); janela modeless `UI/PocketCloseForm.cs`.

As paredes são clicadas DEPOIS do botão (Carlos, 2026-12-14): em peça importada no ordenado (Cópia de peça) a
Seleção nativa só pega a feature, nunca a face. A janela assume o mouse da SE (`SePicker`, SmartLocate) e quem
decide a face é o raio de visão pelo pixel do cursor (`VisibleFacePicker.PickNearestInPart`: `Body.FacesByRay` +
malha, a menor distância ganha); a face que a SE localizar fica de reserva. Cada clique soma, clicar de novo tira;
a cada mudança o plano é refeito (só leitura) e a janela lista os alojamentos e as faces recusadas. O que já estava
selecionado antes do botão entra na lista. O Ø fica na janela e é lembrado na sessão; desmarcando "Furar o fio" o
botão só fecha, sem furo (MCP: `diametroMm` 0).

Eixo da parede plana: primeiro a espessura da peça (placa); se nela não sai um alojamento fechado, os outros eixos
perpendiculares à parede. Peça que não é placa (postiço alto da 14862.201, 2026-12-14) tem o vão pelo lado mais
comprido. O motivo da espessura só é trocado quando o outro eixo chega a um contorno fechado longe da borda (o
chanfro continua "não é parede").

Alojamento passante com rebaixo cego na boca (14862.201, regra do Carlos em 2026-12-14): fecha só o que atravessa.
Os pisos do rebaixo (faces perpendiculares ao eixo, ligadas às paredes, entre as pontas) apontam para a boca; as
paredes que chegam ao fim do outro lado recebem a faixa de 1 mm e são excluídas, as que param num piso ficam, e a SE
estende o piso sobre o vão. A conferência do fechamento olha só do piso ao fim. Pisos virados para os dois lados,
ou parede que para fora de um piso, continuam recusados. O "ressalto" agora é decidido pelo voto de todas as
paredes (pesado pelo tamanho), não só pela clicada: num contorno recortado a parede de um recorte aponta para fora.

| Passo | Regra / valor | Onde |
|---|---|---|
| Face clicada | se ela não é do corpo (o clique pegou uma superfície de construção coincidente, como na 14862.100), vale a face do corpo com a mesma caixa e a mesma forma | `SameFaceInBody` |
| Eixo | furo redondo (cilindro ou cone): o eixo da face, se for X, Y ou Z; parede plana: a espessura da placa (menor lado do corpo; a 14862.100 tem a espessura em X) | `ChooseAxis` |
| Paredes | da face clicada, as faces com \|normal·eixo\| < 0,26 (aceita saída/conicidade até ~15°; chanfro de 45° fica de fora) ligadas por aresta comum (mesmo `Edge.ID`), em busca em largura | `Plan` |
| Recusas | topo/fundo clicado, chanfro clicado, contorno que não fecha, parede na borda da peça, paredes de alturas diferentes, ressalto (normal para fora do vão), vão ≤ 2,5 mm; furo inclinado sem as 2 bocas, com bocas que não se sobrepõem vistas pelo eixo do fio, ou pino (normal para fora do eixo) | `Plan`, `PlanInclined` |
| Furo inclinado | cilindro ou cone com eixo fora de X, Y e Z (a faixa não serve: a SE não exclui as faces numa boca elíptica). Tampão de superfícies, o jeito do Carlos: `Constructions.SurfaceByBoundaries.Add(1, Edge[])` em cada boca, `CopySurfaces.Add(1, Face[])` da parede, `StitchSurfaces.Add(3, Body[], true)` (tem de dar `IsSolid`), `Model.Unions.Add(1, Body[]{corpo}, 1, Body[]{costura}, 0, 0)`, conferido pelo sumiço da parede; qualquer falha apaga o criado do último ao primeiro. Boca qualquer (círculo ou elipse); disco que sai curvo (aresta da boca não plana: 0,1 mm no bloco do Carlos) com normal em X, Y ou Z vira plano por `ReplaceFaces` na cota de dentro do material. **O fio é vertical** (espessura da placa), não no eixo do furo (Carlos, à mão na Peça1). O eixo do fio é o eixo principal em que as duas bocas são mais achatadas (`MouthAxis`, o das faces onde estão; empate fica com o mais perto do eixo do furo), não o lado mais fino do corpo: o `GetRange` do corpo é folgado e, num bloco 56,9 × 27,8 × 25,4, deu Y e recusou (2026-12-10). Quando as bocas não se sobrepõem vistas por esse eixo, ou quando o Ø digitado não cabe na sobreposição (`FitWire`, chamado antes do `CheckHole`: sobreposição de Ø2,2 recusava um fio Ø2), o fio vai **entre as bocas** (`WireBetween`, pedido do Carlos: furar vertical é mais fácil que inclinado): no meio dos centros, de fora a fora do corpo pela caixa EXATA (`GetExactRange`: a `GetRange` deu a placa de 0–20 como −4,8–24,8 e o furo começou no ar), com o ponto de prova no meio do furo fechado; Ø máximo = Ø do furo; provado numa placa de 10 mm com furo Ø6 a 60° (Ø3 passante). Com sobreposição, o fio fica: no meio da sobreposição das caixas das bocas vistas pelo eixo do fio, de logo abaixo da boca de baixo até 0,5 mm acima da de cima; Ø máximo pelas elipses inscritas nas caixas (`WireFits`, teste conservador pelo canto). Unir só as duas superfícies de limite, sem a cópia da parede, falhou | `PlanInclined`, `CloseInclined`, `FlattenMouths` |
| Mesmo alojamento | duas faces do mesmo alojamento contam uma vez | `SamePocket` |
| Faixa | `Model.Thickens.Add(lado, 1 mm, n, Face[])` nas paredes; lado 2 cresce para dentro do vão, conferido pelas faces internas novas (lado errado apaga e tenta o outro). Face plana da faixa é "de dentro" quando é a parede deslocada da faixa com a mesma normal, "lado errado" com a normal oposta (`ClassifyBandFace`); a caixa encolhida do vão só decide face curva, porque num contorno recortado a faixa de um lóbulo passa dela. As tampas da ponta da faixa (largura ≤ faixa, onde a parede passante encontra o rebaixo cego) não contam (`IsBandCap`). Se a de 1 mm não fecha, apaga e tenta **0,1 mm** (a que o Carlos usou à mão na 14862.201); só então o tampão. Provado na cópia da 14862.201 (36 paredes, rebaixo cego na boca): fechou com 1 mm, 20 faces, 2026-12-14 | `CloseOne`, `InnerFaces` |
| Fechar | `Body.CreateCollection(1)` + `Faces.Add` das faces internas da faixa → `Model.DeleteFaces.Add`: a SE cura e o vão fecha; o chanfro, fora da faixa, fica. Se não fechar, apaga os dois recursos | `CloseOne`, `IsClosed` |
| Fundo plano | parede cônica: as tampas da faixa saem normais à parede (cônicas rasas) e sobravam. Excluí-las junto (versão de 2026-12-09) estendia o escareado até o furo do fio; o certo, como o Carlos fez à mão, é `Model.ReplaceFaces.Add(tampa, plano)` com um plano ⟂ ao eixo na cota da boca (de cima ou de baixo), uma tampa por vez, relendo. Tampa que não vira plano: apaga a substituição e avisa | `FlattenCaps`, `TiltedCaps` |
| Tampão | se a SE recusa a espessura nos dois lados e o alojamento é **um cilindro de boca reta** (2 arestas circulares perpendiculares ao eixo): círculo do Ø do furo no plano da ponta de baixo, `ExtrudedProtrusions.AddFinite` até a de cima; conferido pelo sumiço do cilindro. Caso da guia Ø4,05 de extrator da 15335.203 | `PlugFits`, `Plug` |
| Furo | Ø digitado (< menor vão − 0,2 mm), no centro da caixa do vão, da tampa de cima até 1 mm além do lado de baixo do **corpo** (`WireDepthMm`; parar no fim das paredes deixava fundo); furo com face plana de fundo vira aviso (`HasBottom`); plano paralelo à tampa a 0 mm (sem chanfro a tampa some no topo: cai no plano de base) + `Holes.AddFinite`, lado conferido | `WireHole` |
| Nomes | "Fechar alojamento N (faixa 1 mm)", "Fechar alojamento N" (ou "Fechar alojamento N (tampão)") e "Passagem do fio N Ø…"; inclinado: "(boca 1)", "(boca 2)", "(parede)", "(tampão)" e "Fechar alojamento N" na união; cônico: "(fundo plano de cima/de baixo)". N continua do maior já na árvore (a SE recusa nome repetido, 0x807B003F) | `CloseOne`, `CloseInclined`, `LastNumber` |

As faces lidas morrem a cada recurso: antes de cada alojamento o plano é refeito pela caixa da parede clicada.
Provado pela ponte MCP em rascunhos: 60 × 60 × 20 com alojamento 20 × 30 e chanfro de 1 mm (fechou, chanfro ficou,
furo Ø3 de Z 0 a 19 no centro) e dois alojamentos 20 × 20 (Ø4 em cada). MCP: `se_fechar_alojamento`.
Botão clicado pelo Carlos (2026-12-09): fechou na 15428.200. Pelo harness, em cópias: furo cônico da bucha da
14862.100 (eixo X, clique na superfície de construção) e guia Ø4,05 da 15335.203 (tampão). Furo inclinado (Ø10 do pino
da 15428.102): a espessura entra, mas a exclusão das faces falha porque a boca é uma elipse; foi para o tampão de superfícies.
Teste do Carlos depois do deploy (2026-12-09): furos e alojamentos paralelos aos eixos, ok; furo cônico, fecha, mas o
furo do fio **não sai passante**; furo inclinado, recusado como previsto. Causa, pelo log: o furo parava no fim das
paredes, coincidindo com a face de baixo, e a SE deixava fundo (furo com 2 faces; no Ø13,17 em Z também). Corrigido: o furo
vai até 1 mm além do corpo; na cópia da 14862.100 saiu passante (1 face, 15 mm).
Furo inclinado pelo tampão de superfícies (2026-12-10), harness na cópia da 15428.102: as 5 etapas igFeatureOK, costura
sólida, parede sumiu, fio Ø1 passante (1 face, 20,22 mm) da boca de baixo (0; 13,055; 5,237) pelo eixo; as superfícies
de construção ficam consumidas (nada visível sobra). Regressão no cone da 14862.100 depois da mudança, ok.
Teste do Carlos (2026-12-10, Peça1): no furo cônico com escareado, excluir as tampas só estreitava o furo (o escareado
descia até o fio); ele mostrou o certo trocando as tampas por planos. Corrigido com `ReplaceFaces`; na cópia da 14862.100
as duas tampas viraram plano (X 6,841 e 14) e o fio Ø1 passou (cônico validado pelo Carlos depois do deploy).
Inclinado, 2º teste dele: furo cônico a 20° com duas bocas elípticas, recusado ("nenhuma boca em círculo ⟂"). Ele fechou
à mão (espessura, planos nas bocas por Substituir face, excluir face, furo Ø4 **vertical** no meio da sobreposição dos
fundos). O fio passou a ser vertical; na cópia da peça dele (recursos manuais apagados) o tampão fechou, a boca de baixo
curva virou plano em Z 1,006 e o Ø4 passou em (-24,389; 0,567), a 0,16 mm do furo dele; 15428.102 de novo, ok
(Ø máx. 3,43). Falta deploy e clicar.

## 4.6 Alojamento de anel de vedação — id 14 (peça, **ordenada**)

Captura uma face (cilíndrica = eixo ou furo; plana = vedação de face) e arestas circulares, mede o diâmetro, escolhe o anel no catálogo, dimensiona o canal e corta como retângulo revolvido 360°. É a **única janela modeless** do add-in, porque a seleção de aresta precisa que o usuário clique na SE com a janela aberta.

**Anéis métricos (opcional):** a caixa *Incluir anéis métricos (DL Seals)* soma à escolha o catálogo milimétrico da DL Seals (set/2025) — 731 medidas em Nitrílica 70 e 283 em Viton (marrom, preto, verde), extraídas do PDF do fornecedor, em `%LOCALAPPDATA%\AutoEDM\oring-catalog-metrico.txt` (6º campo = composto). Cada anel só aparece no elastômero dele (NBR ↔ Nitrílica 70, FKM ↔ Viton); Nitrílica 90, silicone e EPDM ficam de fora. Com a seção em automático, entram também seções vizinhas (±30 %), porque as métricas não são as da série AS568. Desligada por padrão. Na escolha do anel, **folga pesa o dobro de aperto**; no canal de furo, compressão até 1,5× o limite da norma é aviso, não reprovação.

**Tabela primeiro, cálculo depois:** a cota vem da tabela Parker quando a seção está tabelada e o movimento não é rotativo; a origem (tabela ou cálculo) sai escrita no relatório. Catálogo: 349 medidas do Parker 001-5 BR / SAE AS 568-A, em `%LOCALAPPDATA%\AutoEDM\oring-catalog.txt`.

| Regra | Estática | Recíproca | Rotativa |
|---|---|---|---|
| Esmagamento alvo (fração de d2) | **0,20** (0,15–0,30) | **0,15** (0,10–0,20) | **0,05** (0,02–0,08) |
| Preenchimento alvo | **0,75** | **0,72** | **0,65** |
| Estiramento máximo (canal de eixo), NBR | 0,05 | 0,05 | **0,00** |

- **FKM subtrai 0,03** do preenchimento (dilata mais) e baixa o estiramento máximo para 0,03.
- **Rotativa tem estiramento ZERO** por causa do efeito Gow-Joule: borracha esticada contrai ao esquentar e aperta o eixo até queimar. O alvo em rotativa é **−0,02**.
- Preenchimento máximo admissível: **0,90** — acima disso é ERRO, o próprio anel arrebenta o alojamento.
- Trava de largura: entre **1,10·d2** e **1,70·d2**. Raio do fundo `0,10·d2` limitado a [0,20; 0,50] mm; quebra de canto na entrada `0,05·d2` limitada a [0,10; 0,30] mm.
- **Afinamento por estiramento:** `d2_efetivo = d2·(1 − 0,5·estiramento)`, e é o d2 efetivo que entra no esmagamento.
- **Parede mínima num canal de face: 1,0 mm**, medida até a **borda** do canal, não até o centro.
- O perfil de corte ultrapassa a superfície em **0,05 mm**: sem essa sobra o corte fica tangente e o modelador pode não abrir o canal.
- **Canal de face apoia o anel do lado da pressão** (combo *Pressão*, só habilitado em canal de face): pressão **interna** encosta o Ø externo do anel na parede externa do canal (Ø ext. do canal = Ø ext. do anel − 1 %); pressão **externa**/vácuo encosta o d1 na parede interna (Ø int. do canal = d1 + 1 %). A folga fica toda do lado de onde vem a pressão. Canal de eixo/furo não muda: o anel já se apoia no próprio diâmetro.
- **A feature recebe o nome do anel**: `O'ring <código> - d2 <seção> x d1 <Ø interno> - <n>`. O `n` é o maior em uso **para o mesmo anel** + 1, lido da árvore na hora (apagar o `- 1` não faz o próximo herdar o nome).
- **As faces do canal saem pintadas de laranja** (vedação): usa o estilo de face `Orange` da peça (ou `Laranja`), sem alterá-lo; se a peça não tiver nenhum, cria `AutoEDM_Vedacao` em RGB 255,128,0. Nome e cor são cosméticos — se falharem, o canal fica e o log diz por quê.
- **Folga com o conjugado (eixo/furo):** lida em contexto (cilindro coaxial que cobre o canal em outra peça da montagem) ou digitada. A altura do alojamento é medida **até o conjugado**, então o canal sai **metade do jogo diametral mais raso** e o esmagamento se mantém (ex.: eixo Ø22 / furo Ø22,5, anel 2-116: profundidade 2,10 → 1,85). Sem conjugado achado, supõe o mesmo Ø nominal (jogo 0).
- **Limite do jogo diametral:** o da tabela (0,13 mm até d2 2,62; 0,16 / 0,18 / 0,20 nas seções maiores); em seção não tabelada (métricos), **interpolado** pela seção. Acima do limite: **aviso** na estática (vira "use anel de apoio" acima de 100 bar) e **erro** na dinâmica (o anel é arrastado para a folga e morde). O aviso lembra que, com o eixo encostado, o lado oposto fica meio jogo mais alto que o calculado — a compensação assume folga centrada.
- **Sucesso do corte:** `Status` OK **e** faces do corpo aumentaram. Se `Body.Faces` estiver ilegível (visto em peça em contexto), vale só o `Status`, com aviso no log. Corte reprovado com a feature já na árvore **mantém o esboço** (é pai do corte) — o usuário apaga a feature e o esboço vai junto.
- A janela abre encostada no **lado direito** da tela onde está o mouse, centrada na altura.
- **Vínculo com a peça:** o canal é um **recorte extrudado de uma coroa circular**, com o esboço preso a uma face plana que a aresta toca e os dois círculos **concêntricos à aresta** (com cota de Ø), para acompanhar a peça quando ela é editada (furo movido ou Ø alterado). Se a aresta não tocar face plana perpendicular ao eixo, cai no corte revolvido com o esboço num plano **normal à aresta clicada** (`RefPlanes.AddNormalToCurve`), que acompanha o furo movido mas não a mudança de Ø. Ser ordenado não basta: o esboço antigo (plano base + linhas em coordenada absoluta) não tinha referência nenhuma à peça; sem plano amarrado, o log avisa "NÃO vai acompanhar". Validado ao vivo em 2026-09-21: o revolvido acompanha o furo movido e **falha** na mudança de Ø; o **extrudado** (coroa concêntrica, perfil aninhado `End(1|8|8192)`, extrusão simétrica — a distância é o total) cria o canal de face e o de eixo com a cota medida certa.

**Filosofia: avisar, não recusar** — quem decide cortar é o operador. Candidato reprovado vai para o fim da fila, mas continua na lista.

## 4.7 Engenharia reversa de malha — ids 24 e 28

**Por que o ajuste é nosso:** o dump da typelib provou que a SE **não expõe por COM** nenhum ajuste
de plano/cilindro/cone sobre região de malha, nem segmentação, nem seleção de região. Ela **lê**
malha (`Body.GetFacetData`) e **reconstrói** corpo a partir dela, mas não a **entende** por você.
Num corpo de facetas `Body.Faces` é inacessível: a segmentação sai da sopa de triângulos.

**Sonda de malha** (só pela ferramenta MCP `se_sonda_malha`) — só-leitura: corpos e faces de malha, triângulos por rota, caixa
envolvente e quais membros da API existem nesta versão. O teste de seccionamento (o único que
escreve) é opcional e perguntado.

### Reconhecimento (`Reverse.SurfaceRecognizer`)

A ordem é correção, não estilo: solda de vértices → quebra por **quina** (diedral ≥ 35°) → ajuste
do componente **inteiro** (plano, cilindro, cone). Tentar planos primeiro faz cada faceta de um
cilindro tesselado virar um "plano" perfeito — um Ø20 sairia como 64 plaquinhas.

| Superfície | Como sai |
|---|---|
| Plano | normal média; todo vértice a ≤ 0,05 mm e toda normal a ≤ 2° |
| Cilindro | eixo = autovetor de menor autovalor de `Σ área·n·nᵀ`; raio por círculo de Kåsa na projeção. Tolerância radial 0,005 mm (relativa 0,1 % com teto de 5×), arco ≥ 5°, **flecha da tesselação ≤ 0,1 mm** (três pontos de perfil sempre cabem num círculo: parede + rampa davam "Ø53,57 de RMS zero") |
| Cone | eixo = direção de menor variância das normais; **ápice** = ponto que melhor satisfaz `n·x = n·c` de todas as facetas (todo plano tangente de cone passa pelo ápice); semi-ângulo por `ρ = h·tanβ`, a menos de 0,05° de grau inteiro vira inteiro |
| Toro / esfera | toda normal de superfície de revolução **corta o eixo** — linear em coordenadas de Plücker (sistema 6×6); refino do eixo por Nelder–Mead sobre os **vértices** (a normal da faceta erra ~13° na tesselação a 15°); perfil = círculo no meridiano (ρ, h). Raio maior ~0 = esfera |

**Componente misto** (raio tangente a plano, sem quina): partido em retalhos planos — faixas
estreitas que sobram só formam "cadeia de superfície curva" se as vizinhas estiverem a até 25°
(passo de tesselação); a 41° são faces distintas (ressalto de encaixe) e cada uma é testada como
plano; a semente de
cilindro só junta vizinhos que concordam no **eixo** (produto vetorial das normais), cresce com
**reajuste a cada retalho**, e o retalho só entra se o cilindro continuar regrado (vértices em
geratrizes — fragmento de concordância de canto não passa). O que sobra em cilindros curtos e
regiões livres é testado como **toro**: primeiro o grupo conectado inteiro (par a par o eixo fica
indeterminado), depois absorção de vizinho de qualquer tipo enquanto couber.

**Raio de concordância** (`FilletRecognizer`), depois de tudo: o que sobrou livre (mais retalhos
< 1 mm²) é testado como raio entre duas superfícies já reconhecidas em volta — entre dois planos,
cilindro de eixo n₁ × n₂; entre um plano e um cilindro perpendicular a ele, toro no eixo do
cilindro. O centro fica a r das duas, então só r é livre: busca de consenso, refino com os pontos
que concordam, cobertura de ≥ 60% do arco, pedaço conexo, raio redondo (múltiplo de 0,05 a menos de
0,015 mm). Pega o raio de tesselação torcida que o crescimento não pega. Antes disso, cilindro de
poucos retalhos devolve o que cabe no vizinho maior (disputa) e pedaço coaxial a um cilindro maior
volta para ele.

**Medida de projeto:** offset de plano, Ø e posição do eixo no passo de 0,01 mm; direção a menos
de 0,05° de X/Y/Z vira o eixo, e componente a menos disso de zero vira zero (parede "vertical" de
0,02° é vertical); pontas de arco a menos de 1° de X/Y/Z encostam no eixo (raio de 90° não sai de
90,4°). **Toda superfície sai com o RMS do próprio ajuste** — sem esse número o reconhecimento
seria opinião.

### Construção — Malha → sólido (28)

Sempre numa **peça nova em modelagem ordenada, não salva** (a peça do usuário nunca tem o ambiente
trocado). Esboços, CS e planos de referência saem **ocultos**.

0. **Direção de extrusão** (`MeshToSolidPlanner`, `ExtrusionFrame`): Z por padrão. Se a
   **previsão** em Z (abaixo) acusar erro de forma acima de 0,5% do volume, X e Y também são
   planejadas — e também as normais dos 4 maiores grupos de planos FORA dos eixos (peça girada no
   espaço: as tampas de uma extrusão têm a normal na direção dela) — e vence a de menor erro
   previsto (quase empatadas — até 1 mm³ ou 0,1% do volume —, vence a de menos faixas e menos
   trechos copiados da malha); `direcao` impõe X, Y ou Z. **Fora do alcance**: se mesmo a melhor
   direção prevê erro de forma acima de 2% do volume, o relatório e o resumo dizem isso no topo
   ("o sólido NÃO vai se parecer com a peça") e no botão a resposta padrão vira "Não". Direção fora dos eixos usa base ortonormal, e no frame
   local componente < 1e-5 vira zero (o ajuste da face girada traz erro de 1e-7). A troca de direção é uma
   **permutação cíclica dos eixos** aplicada à malha e às superfícies reconhecidas (rotação
   própria: normal para fora continua para fora, e normal arredondada em ±Y vira ±Z exata) — a
   secção e as correções rodam sem mudança no frame local, e só o construtor volta ao mundo
   (matriz do sistema de coordenadas com os eixos locais). Medido na vector_v2-6 (canal em U
   dobrado, 65 mil triângulos): Z previa ~3.200 mm³ de erro, X ~4.800, **Y ~29**. No
   frame-fidget-mini-claw-machine, quatro corpos girados 30° em volta de Y saem na normal das
   tampas com 0–7,5 mm³ previstos e o volume construído a menos de 1 mm³ da malha.
1. **Faixas** (`PrismaticSection`): níveis dos planos perpendiculares à direção **e o alto e o
   baixo de todo cilindro deitado** (eixo perpendicular à direção, volta inteira ou arco ≥ 180°
   passando por ali) — sem isso, um pino atravessando um vão era cortado no meio da faixa e virava
   uma ponte da espessura inteira — **e o começo e o fim de toda face inclinada** de 2 mm² ou mais
   (o ressalto de encaixe da Enclosure Bottom: sem nível no alto da rampa, a faixa da parede era
   cortada abaixo dele e saía lisa); secção da malha no meio de cada
   faixa, afastada 0,1 µm de qualquer altura de vértice (corte exatamente num vértice perde o
   segmento e o laço pula trechos); cada trecho trocado pela superfície exata (reta, arco, círculo) com os vértices pela
   interseção exata das vizinhas; uma protrusão por faixa e os furos como recorte. Trecho que não
   é parede reconhecida sai como polilinha da malha **simplificada** (Douglas–Peucker, 0,005 mm —
   abaixo da flecha da tesselação; na vector_v2-6, 6.855 → 2.881 trechos de esboço). Reta exata
   que sai **andando para trás** em relação à malha (retalho de tesselação reconhecido como plano
   à parte entre duas paredes) é tirada e as vizinhas se encontram direto; contorno que ainda se
   **cruza** é denunciado no plano — a SE recusa a faixa sem dizer onde.
2. **Correções de fronteira** (`BoundaryCorrections`): no plano em que a superfície vira curva, ela
   parte uma região pequena em duas, e a **malha** (número de enrolamento) diz se cada uma tem
   material → protrusão ou recorte. As duas operações são idempotentes contra o sólido prismático,
   que só erra dentro dessas regiões.

   | Superfície | Região | Feature |
   |---|---|---|
   | Cone de volta inteira | os dois triângulos da caixa (r, h) cortada pela geratriz; bocas encostadas nos planos reconhecidos | revolução 360° |
   | Cilindro de eixo X/Y | canto entre arco e tangentes + segmento entre arco e corda (arco > 92° em pedaços) | extrusão ao longo do eixo |
   | Plano inclinado | os dois triângulos da linha de maior declive | extrusão ao longo da horizontal da face |
   | Toro / esfera | as regiões do arco do perfil, no meridiano | revolução **parcial**, esboço no meio do arco, extensão simétrica |
   | Cone **deitado** (eixo ⟂ à extrusão, de volta inteira ou não) | anel entre as bocas (revolvido pelo arco); miolo dentro da boca menor e cantos fora da maior | revolução parcial + extrusões ao longo do eixo |
   | Cilindro deitado em arco ≥ 180° | também o leque do centro até o arco (fundo de rasgo em U) | extrusão ao longo do eixo |
   | **Degrau de faixa** (cilindro deitado e plano inclinado) | em cada faixa, entre o arco/reta e a borda REAL da faixa (vertical tirada dos contornos dela), partido onde se cruzam; entra só se deixar ≥ 0,5 mm³ fora das outras correções | extrusão ao longo do eixo / da horizontal da face |

   Pontos de teste: grade dentro da região, a ≥ 0,04 mm da borda (acima da flecha da malha). Região
   meio cheia (outra superfície a atravessa) **não** é corrigida — vira aviso. Região em que o
   prismático já concorda é pulada.

   Por que o degrau (tool-organizer_v2, 2026-10-12): canto, segmento e os triângulos da rampa
   só cobrem o erro quando a faixa termina dentro deles. Nas divisórias (rampa de 45° + R20 até o
   topo) sobrava um triângulo de material acima da tangente e a rampa da fileira de cima ficava em
   degrau — os 5 pontos de teste dos triângulos caíam do lado que a faixa já acerta, "igual"; na
   parede da frente (rebaixo para os dedos, R20 → R32 → R36 → R513 em Y) sobravam blocos de até
   3,4 mm acima da curva. A cobertura do degrau pelas outras correções é medida por grade densa
   (não pelos 5 pontos), e o "dentro da malha?" dos degraus usa a grade de colunas da previsão
   (o enrolamento exato em 65 mil triângulos custava 91 s na vector_v2-6). Pontas de degrau a
   menos de 0,001 mm do nível vão ao nível, e as extensões ao longo do eixo vão às faces planas
   reconhecidas — sem isso ficavam frestas e lâminas de 1e-5 a 4e-4 mm no sólido. Junção de
   parede reconhecida com trecho copiado da malha é levada **à parede** (até 0,05 mm).

   Plano que precisa de degrau não é "Z limpo": as outras direções são avaliadas e o desempate
   (menos faixas) decide — o tool-organizer_v2 sai em Y (15 faixas, 82 correções) e não em Z
   (18 faixas, 123).
3. **Previsão, antes de construir** (`PlanEvaluator`, conferida contra o construído no
   frame-fidget: previsto 19,3 / 16 / 4,7 mm³ além de 0,05 / 0,1 / 0,3 mm, medido 20 / 16,8 / 4,5): 60 mil pontos na caixa; "dentro da malha"
   por enrolamento numa grade de colunas (casca sobreposta conta como material, como na SE) contra
   "dentro do sólido previsto" (faixa + correções na ordem). A
   discordância a mais de 0,3 mm da superfície é o **erro de forma**, com os aglomerados (onde).
   Nos corpos exatos do Rack dá 0; é ela que escolhe a direção e entra no relatório.
4. **Conferência**: volume e **desvio geométrico** (`MeshDeviation`, nos dois sentidos, sólido
   re-tesselado a 0,005 mm). O veredito "**exato**" exige desvio ≤ 0,05 mm **e** nenhum trecho do
   contorno copiado da malha sem correção — raio que virou retas encosta na malha por construção, e
   o desvio sozinho não o denuncia.

Receitas da SE provadas para isto (226): revolução por `Profile.SetAxisOfRevolution(linha)` +
`Revolved{Protrusions,Cutouts}.AddFinite(perfil, eixo, 2, lado, ângulo)` (lado 3 = simétrico);
**perfil de extrusão desenhado anti-horário nas coordenadas do ESBOÇO** — horário, o `igLeft` do
recorte é o lado de fora e a feature leva a fatia inteira; feature com falha é apagada, nunca fica
na árvore. Feature recusada (status igFeatureFailed, sem descrição) é tentada de novo em
variantes que não mudam o que ela faz: **cantos arco–reta chanfrados em 0,05 mm** (o enchimento do
R20 das divisórias tem as pontas do arco TANGENTES ao topo e à rampa — 10 de 16 recusados; aparar
o arco mantendo o vértice no ponto de tangência não basta) e, no recorte, **passando 0,01 mm das
faces** ao longo da extrusão (pontas coplanares com a parede). Reta de comprimento zero no perfil
(borda da faixa passando pela ponta do arco) dava End = −103 e é tirada antes de desenhar.

**Lote e montagem** (`MeshToSolidBatch`): vários corpos de uma vez, cada um numa peça nova. Com
montagem, cada peça é salva (nome "&lt;peça&gt; - &lt;corpo&gt;.par", nunca sobrescreve — repetido ganha
" (2)") e fechada, e entra numa montagem nova por `Occurrences.AddByFilename` + `PutMatrix`
identidade: como cada sólido foi construído nas coordenadas da sua malha, o arranjo original sai
sem posicionar nada. A montagem é salva na mesma pasta. No botão, um corpo sem montagem mantém o
fluxo detalhado; vários corpos mostram o plano de todos, pedem uma confirmação e terminam com uma
linha por corpo (exato ou desvio, volume, arquivo) — o relatório completo vai para o log. Medido:
as 6 malhas do Rack_Anghinoni em 100 s.

**Desempenho** (2026-10-11): o reconhecimento da vector_v2-6 caiu de 177 s para 68 s com o mesmo
resultado — o grupo que não coube num toro não é mais reajustado a cada semente dele. A
construção na SE custa pelo número de trechos de esboço e de features: é por isso que os trechos
copiados da malha são simplificados.

**Limites conhecidos:** cone parcial e cilindro de eixo inclinado em relação à direção escolhida
são avisados, não corrigidos (na direção Y da vector_v2-6 o eixo da perna inclinada fica
perpendicular, e é corrigido); arredondamento pequeno (R0,5 em centenas de arestas) sai como
polilinha da malha — uma "quina viva" que os troque pela interseção das faces vizinhas foi
tentada por cirurgia na malha e deixada de lado (criava retalhos e pontos fora); uma
sequência de superfícies não-Z sem canto vivo entre elas só fecha se cada uma tiver a sua região;
concordância orgânica (forma livre) fica de fora e o desvio a denuncia.

## 4.8 Usinabilidade (dentro do "Analisar (Z)")

Responde, só por leitura do B-Rep, o que a ferramentaria **não** consegue produzir e por isso exige erosão.

**Escada de fresas real da casa** (`ToolLadder.Shop()`) — topo reto Ø1×3, Ø1×10 longneck, Ø1,5×4, Ø2×6, Ø2,5×6, Ø3×8, Ø4×11, Ø5×12, Ø6×15; esférica Ø1×4, Ø1×10 longneck, Ø1,5×4, Ø2×6, Ø2×20 longneck, Ø3×6, Ø4×8, Ø5×10, Ø6×12. Daí saem o **raio mínimo de 0,5 mm** e os tetos de alcance de 10 e 20 mm.

**A calibração que decide tudo:** partir de "Ø1×3" marcaria como EDM uma pilha de bolsões que hoje se fresa. O limite a R0,5 é **10 mm**, não 3.

- Um ponto é usinável se **qualquer** fresa da escada o alcança — o comprimento útil é o daquela fresa, não o da cavidade.
- Vereditos separados de propósito: `BelowMinimumRadius` (geometria pura, nenhuma fresa existe) × `BeyondReach` (às vezes se resolve comprando ferramenta mais longa, não queimando).
- **O falso positivo corrigido:** um Ø8 × 25 mm saiu como "só EDM" porque a fresa mais longa para em 20 mm — sendo furo trivial, broca DIN 338 Ø8 tem 75 mm de canal. Daí o jogo de brocas Ø1–Ø19 no cálculo, consultado pelo diâmetro tabelado **imediatamente abaixo** (erra para o lado conservador). *Cair nesse falso positivo é o que faz o usuário parar de abrir o relatório.*
- **Canto vivo:** não tem face curva para medir — é uma aresta entre dois planos, raio zero. Toda fresa deixa ali o próprio raio. É EDM por definição, e ferramenta mais longa não resolve. Só conta canto **vertical** (a aresta pode fugir de Z em até 20°, o que cobre saída de molde de 1 a 3° com folga).
- **A concavidade é calibrada, não chutada:** o sinal do produto vetorial depende de uma convenção da SE que não está no dump, então as arestas verticais na borda da caixa envolvente — convexas por construção — servem de referência. Se elas não concordarem entre si, a análise **se recusa a classificar** e diz isso no log.

## 4.9 Diagnóstico (pela ponte MCP)

Sem botões desde 2026-11-09; as mesmas rotinas do Core, chamadas pela ponte:

| Ferramenta | O que faz |
|---|---|
| `se_inspecionar_selecao` | SPY sobre o objeto COM selecionado; cada chamada **engorda** o `SE_API_dump_<versão>.txt` |
| `se_gravador_iniciar` + `se_gravador_gravar` | snapshot das coleções → o usuário faz a operação à mão na SE → diff → dump `[REC]`/`[SPY]`. É como se descobriu a receita de costura das superfícies e a do Furo de vários furos (`UserDefinedPattern` com um perfil por furo) |
| `se_sonda_interpart` | mapeia as rotas de cópia inter-part em peças descartáveis; não toca na cavidade |
| `se_sonda_rosca` | peça descartável 120×40×15 com 4 furos M6, uma receita de API por furo. Ø real esperado **5,0 mm** (broca de M6), não 6,0 |
| `se_sonda_malha` | só leitura sobre a malha (ver 4.7) |

Sondas fora da SE: `tools/UndoProbe` (`--multifuro controle|set|padrao-simples|padrao-manual|padrao-preso|botao` para furos agrupados), `tools/*Probe` — sempre em peça descartável.

## 4.10 Configuração e logs

`%LOCALAPPDATA%\AutoEDM\config.json`. Se não existir, o add-in devolve os defaults **e grava o arquivo**, para o usuário achar e editar em vez de descobrir o formato sozinho. **Nunca lança**: erro de leitura vira aviso no log e segue com o default. Lido uma vez por sessão.

| Chave | Default | Efeito |
|---|---|---|
| `ElectrodeNamePrefix` | `"ELD"` | prefixo de fallback (hoje o nome real vem da montagem) |
| `Material` | `"Cobre"` | filtra o catálogo de blanks |
| `ColorTolerance` | `8` | tolerância por canal RGB |
| `DetailGapMm` | `1.0` | folga da segmentação por proximidade |
| `HolderHeightMm` | `15.0` | altura do holder |
| `HolderBaseClearanceMm` | `1.0` | folga do fundo do holder sobre o zero-máquina |
| `RevisionPropertyNames` | `["Revisão","Revision"]` | nomes **inteiros** da propriedade de revisão de peça nova. Lista vazia = modo diagnóstico |
| `RaOffsetBands` | `null` | null ⇒ tabela de fábrica de Ra → offset |
| `RaColorEntries` | `null` | null ⇒ paleta de fábrica de cor → Ra |

**Log:** um arquivo por sessão, `AutoEDM_{yyyyMMdd_HHmmss}.log`, append, UTF-8 sem BOM, com flush automático — se a SE morrer, o log sobrevive. Linha: `yyyy-MM-dd HH:mm:ss.fff [Nível] mensagem`. **A primeira linha traz a versão e o caminho dos binários carregados** — é o que responde "você está rodando o build que pensa que está?". O caminho do log aparece em toda mensagem de erro.

## 4.11 Testes

**369 casos** (261 métodos: 230 `[Fact]` + 31 `[Theory]`), em 27 arquivos, rodando **sem Solid Edge**:

```
dotnet test tests/AutoEDM.Core.Tests/AutoEDM.Core.Tests.csproj
```

Distribuição: `ORingGroove` 30 · `PrimitiveModel` 21 · `McpBridge` 16 · `SawCutPlanner` 16 · `ToolLadder` 14 · `SurfaceRecognizer` 13 · `XlsxWriter` 13 · `OpenEdgeLoops` 12 · `WireCurve` 12 · `ElectrodeThumbnail` 11 · `NewPartRevision` 10 · `ChangeReport` 9 · `OccurrenceTransform` 9 · `DrillSet` 8 · `RevisionName` 8 · `ChangeReportStore` 7 · `SawCutReportFormatter` 7 · `SectionAreaCalculator` 7 · `AutoEdmConfig` 6 · `ModelingEnvironment` 6 · `IgesWriter` 5 · `StandardBlankLibrary` 5 · `SurfaceRims` 4 · `WedmLevels` 4 · `RaColorMap` 3 · `Units` 3 · `RaOffsetTablePolicy` 2.

**Lacunas conhecidas de cobertura:** não há teste dedicado para `ElectrodeZAnalyzer` (a segmentação por nível de Z — as regras de 1,0 mm e 50 mm), nem para `ElectrodeSpecSheet`, `BurnReportFormatter` e `FixationPattern`.

---

# Parte 5 — Operação

## 5.1 Build e instalação

```powershell
dotnet build AutoEDM.sln -c Release -p:Platform=x64      # x64 é obrigatório
powershell -ExecutionPolicy Bypass -File tools\pack.ps1 -Version 2026.9.18                   # gera dist\AutoEDM-<versão>.zip
```

O ZIP traz `instalar.cmd`, que roda o `AutoEDM.Register`: ele copia tudo para `%LOCALAPPDATA%\AutoEDM\addin` e registra em **HKCU** (sem admin) — `InprocServer32` com `mscoree.dll` e `CodeBase` apontando para a pasta de deploy, `AutoConnect=1`, as categorias de add-in e de ambiente, e o ProgId.

Se `AutoEDM.AddIn.dll` estiver em uso, o registrador **falha com exit 1** em vez de registrar a versão velha — decisão explícita, porque "instalou com sucesso" e rodar o código antigo é pior que não instalar.

> `pack.ps1` **não** empacota o servidor MCP. Quem usa a ponte roda `tools\deploy-dev.ps1 -Configuration Release -IncludeMcp`, que instala o servidor em `%LOCALAPPDATA%\AutoEDM\mcp` — é para lá que o `.mcp.json` do repositório aponta (não para `bin/`: o Claude Code aberto travaria o exe e o build da solução falharia).

## 5.2 O ciclo de desenvolvimento com a SE

```powershell
powershell -ExecutionPolicy Bypass -File tools\deploy-dev.ps1                                 # SE fechada
powershell -ExecutionPolicy Bypass -File tools\deploy-dev.ps1 -Configuration Release -IncludeMcp   # + Claude Code fechado
```

**Ciclo sem clique (2026-11-10):** `powershell -ExecutionPolicy Bypass -File tools\ciclo-se.ps1` fecha a SE por `Application.Quit()` (recusa se houver documento marcado como alterado; `-Descartar` fecha sem salvar — um `View.Fit` já marca o documento, então o aviso nem sempre é trabalho de verdade), roda o `deploy-dev.ps1`, reabre a SE e os documentos que estavam abertos. `-SemDeploy` só reinicia. Não instala o servidor MCP (isso exige o Claude Code fechado).

> **A SE só carrega o add-in quando o primeiro documento abre** (medido em 2026-11-10: SE iniciada sem documento ficou 90 s sem log do add-in; ao abrir uma montagem o `OnConnection` rodou na hora). Com `McpAutoStart`, portanto, a ponte só sobe depois de haver um documento aberto. Quando a ponte não responde, o servidor MCP diz qual das três causas é (`BridgeClient.DetectHost`, 2026-12-01): SE fechada (nenhum `Edge.exe`), SE aberta com o add-in ainda não carregado (nenhum `AutoEDM_*.log` criado depois do início da SE; os DLLs .NET não aparecem na lista de módulos do processo) ou add-in carregado com a ponte desligada.

Quatro coisas que custaram rodada de teste:

1. **`dotnet build` sozinho não muda nada do que a SE executa.** Ela carrega do CodeBase registrado, `%LOCALAPPDATA%\AutoEDM\addin`. Confira a linha "Build carregado" do log.
2. **O executável da Solid Edge chama-se `Edge.exe`**, não `msedge.exe`. Com ele aberto, os DLLs estão travados.
3. **Mudou a ribbon? Incremente `AddInEx.GuiVersion`** (`ElectrodeAddIn.cs:44`). Sem isso a SE serve o layout em cache e o botão novo aparece no grupo errado — ou não aparece.
4. **Mudou o catálogo MCP? Use `-IncludeMcp`.** O agente lê a lista de ferramentas do **servidor**, e os dois processos carregam cópias diferentes do `Core`.

**`AssemblyRedirect`** (`AddIn/AssemblyRedirect.cs`) é a primeiríssima linha do `OnConnection`, antes do `base`. Hospedado in-process pelo `Edge.exe`, o `.config` que vale é o **da Solid Edge**, e o `bindingRedirect` que o MSBuild geraria num `.exe` próprio não existe: o `System.Text.Json` pedia `System.Runtime.CompilerServices.Unsafe 4.0.4.1` enquanto o NuGet implantava 6.0.0.0, o construtor estático morria, e **o `config.json` nunca era lido nem gravado — o AutoEDM rodava nos defaults em silêncio**. O gancho resolve por nome simples e nunca lança.

## 5.3 Subir a ponte MCP

1. Solid Edge aberta com o add-in ativo.
2. Aba AutoEDM ▸ grupo MCP ▸ **"Ligar ponte"**.
3. Opcional: **"Liberar escrita"** (confirma com Sim/Não). Vale só até a ponte cair ou a SE fechar.
4. O Claude Code sobe o `AutoEDM.Mcp.exe` instalado (`%LOCALAPPDATA%\AutoEDM\mcp`) — pelo `.mcp.json` na raiz do repositório ou pelo registro de usuário feito pelo `-IncludeMcp`. A ponte atende **um** servidor por vez: uma segunda sessão do Claude Code recebe "ponte OCUPADA".
5. Conferência: **"Status da ponte"**.

## 5.4 Quando algo der errado

| Sintoma | Primeira coisa a olhar |
|---|---|
| O botão não faz o que eu mudei | a linha "Build carregado" na 1ª linha do log — provavelmente falta deploy |
| O botão está cinza | o ambiente: a peça é síncrona e o comando pede ordenado (ou o contrário) |
| O botão apareceu no grupo errado | `GuiVersion` não foi incrementado |
| A ferramenta MCP nova não aparece | faltou `-IncludeMcp` |
| A ponte não responde | ela não sobe sozinha: o botão "Ligar ponte" |
| Uma escrita MCP foi recusada | a ponte nasce em somente-leitura, por desenho |
| Qualquer erro numa janela | o caminho do log vem junto na mensagem; `se_log` traz as últimas linhas sem sair do agente |

---

# Apêndice A — Estado da documentação (2026-09-21)

Esta revisão conferiu os documentos existentes contra o código. O que segue é o resultado, para ninguém tratar como corrente um documento que é histórico.

## A.1 Documentos correntes

| Documento | Papel |
|---|---|
| `README.md` | vitrine e manual do usuário final: instalação, catálogo dos comandos em linguagem de ferramentaria |
| `PROJECT_STATE.md` | estado por ferramenta, decisões travadas, histórico datado |
| `docs/MANUAL.md` | **este arquivo** — o funcionamento técnico |
| `docs/GUIA_SOLID_EDGE_COM.md` | a "pedra de Roseta": 12 receitas COM validadas, reaproveitáveis fora deste projeto |
| `docs/MEMORIA_SOLID_EDGE_COM.md` | só o que é do projeto (peças da casa, código que contraria a skill) e o mapa de onde está cada assunto na skill `solid-edge-com` |
| `docs/INTER-PART.md` | post-mortem do inter-part: 13 tentativas, e o que **nunca** foi executado |
| `docs/api/` | gerado da typelib e por reflexão — não editar à mão |
| `CONTRIBUTING.md` | as regras de equipe |

## A.2 Documentos históricos — ler com data na mão

`docs/PROJECT.md` (roadmap de julho, fala em **um** botão), `docs/MAPEAMENTO_INTEGRACAO_COM.md` (auto-declarado "parcialmente superado"; a tabela de "camada MCP futura" propõe ferramentas que **não existem** — o MCP foi construído com outros 12 nomes e outra arquitetura), `docs/PLANO_TESTE_SE.md` (02/07/2026; cita o modo `copy-test`, que não existe mais), `docs/recomendacoes_arquitetura.md` (estágio de stubs; recomenda `AddCopiedPart`, que o `PROJECT.md` chama de causa nº 1 de erro), `docs/REVISAO-AutoEDM.md` (revisão externa de 23/07; várias recomendações já implementadas) e `docs/AutoEDM_Logs_Consolidated_Analysis.md` (arqueologia dos runs 001–047).

## A.3 Divergências conhecidas, não corrigidas nesta passagem

1. **`docs/COM_INTEGRATION.md:212`** afirma que `Occurrence.Activate = true` entra em edição in-place. **É falso** — refutado na skill `solid-edge-com` (`api-signatures.md`, edição em contexto) e no código (`EditInPlaceScope.cs:6-17`). O mesmo documento diz que "add-ins não fazem parte do MVP", quando o add-in é hoje o artefato principal.
2. **Dez referências** a `src/AutoEDM/bin/.../SE_API_dump_223.00.13.05.txt` como "fonte da verdade" apontam para um arquivo que o `.gitignore` barra: **quem clona o repositório não o tem**. O caminho atual é `%LOCALAPPDATA%\AutoEDM\logs\SE_API_dump_<versão>.txt`, e ele se gera clicando em "Inspecionar seleção".
3. ~~`MEMORIA_SOLID_EDGE_COM.md` marcava o inter-part como bloqueado sem apontar para o `INTER-PART.md`~~ — resolvido em 2026-12-09: a MEMORIA foi enxugada e aponta para a rota do arquivo.
4. **`docs/MAPEAMENTO_INTEGRACAO_COM.md:35-43`** ainda chama de "bloqueio técnico atual" o `DISP_E_TYPEMISMATCH` em `Face.GetRange` — resolvido há muitas sessões — e diz que o `InterPartCopier` lança `NotImplementedException`, o que não é verdade desde então.
5. **`docs/REVISAO-AutoEDM.md`** cita tamanhos de arquivo e contagens de julho (`ElectrodeRibbon.cs` com 483 linhas, hoje 1.210; doze comandos, hoje 25). Vale como backlog técnico, não como retrato.

## A.4 Corrigido nesta passagem

| Arquivo | O que mudou |
|---|---|
| `PROJECT_STATE.md` | contagem de testes na tabela de estado (272 → **369**); a descrição do `SeToolRunner` deixou de citar um número de ferramentas, que envelhecia a cada ferramenta nova; a nota do `pack.ps1` perdeu a condição que já tinha caducado |
| `README.md` | entrou o comando **"Sonda inter-part"**, que existia na ribbon e não estava documentado; a Sonda de rosca dizia "cinco furos M6" e são **quatro**; entrou a chave **`RevisionPropertyNames`**, a única de configuração que faltava — e a mais fácil de errar; a lista de documentação ganhou ordem de leitura e a ressalva sobre o in-place |
| `docs/INDEX.md` | passou a listar o manual, o `PROJECT_STATE.md` e o `CONTRIBUTING.md`, e a linha da skill agora nomeia os sete arquivos de apoio em vez de tratá-la como arquivo único |

**Deliberadamente não alterado:** as entradas datadas do `PROJECT_STATE.md` (por exemplo `GuiVersion = 15` na seção de 2026-09-17, ou "272 testes" no histórico). Eram verdade naquela data; reescrevê-las falsificaria o registro. O valor corrente está na tabela de estado e neste manual.
