# Plano de testes — servidor MCP e skill (2026-11-30)

Avaliação do servidor depois da revisão **2026-07-28** do MCP (`src/AutoEDM.Mcp/McpProtocol.cs`, commit `158851c`)
e testes propostos para otimizar o servidor e a skill `solid-edge-com`. Arquitetura e travas: `docs/MANUAL.md` §2.2.

## 1. Conferência com a spec publicada

Fonte: modelcontextprotocol.io/specification/2026-07-28 (basic, versioning, stdio, tools, caching, changelog).

**Conforme:** `_meta` obrigatório por pedido (`io.modelcontextprotocol/protocolVersion` e `.../clientCapabilities`,
faltou = `-32602`); `server/discover` com `supportedVersions`, `capabilities`, `instructions`; `resultType: "complete"`
em todo resultado; `serverInfo` em `result._meta["io.modelcontextprotocol/serverInfo"]`; `ttlMs` ≥ 0 e
`cacheScope` `public`; `-32022` com `data.supported` / `data.requested`; `ping`, `initialize` e `logging/setLevel`
fora da era nova; servidor de duas eras é permitido ("MAY implement both"); lote JSON-RPC recusado (a spec só
admite mensagem única). Conferido também por processo real (stdio) com a ponte viva.

**Desvios e lacunas:**

| # | Ponto | Spec | Hoje |
|---|---|---|---|
| D1 | `arguments` que não é objeto | argumento inválido = resultado com `isError: true` | ✅ corrigido (2026-11-30): `isError` nas duas eras, sem chamar a ponte |
| D2 | Cancelamento | servidor SHOULD parar o trabalho | ✅ (B2): stdin lido sempre; cancelada na fila não chega à SE, em andamento tem a resposta descartada (a operação na SE não para no meio) |
| D3 | Progresso | `notifications/progress` quando o pedido traz `_meta.progressToken` | ✅ (B2): a cada 5 s enquanto a SE trabalha, nenhum depois da resposta |
| D4 | `clientInfo` / `logLevel` em `_meta` | clientInfo SHOULD vir em todo pedido | `clientInfo` registrado (B1): Claude Code 2.1.332 usa a era nova; `logLevel` ignorado |
| D5 | Anotações | dicas não confiáveis, opcionais | ✅ (2026-12-01): escrita declara `destructiveHint` (false só em `se_modelar` e `se_nova_peca`, que só acrescentam) e `idempotentHint` (true em `se_ordenar_pathfinder` e `se_curvas_superficies`); lista travada em teste |
| D6 | `structuredContent` / `outputSchema` | opcionais; com estruturado, repetir o JSON em texto | tudo em texto formatado — mantido (B5) |
| D7 | `title` da ferramenta | opcional | ausente |

Não confirmado no schema: os subcampos de `annotations` na revisão nova (o `schema.ts` não foi lido na íntegra).

## 2. O que a experiência acrescenta

- **Catálogo:** 48 ferramentas, `tools/list` = 62 KB (~14 mil tokens: 23 mil caracteres de descrição, 26 mil de
  schema). No Claude Code as ferramentas MCP são adiadas e achadas por busca: o que mais conta é a descrição levar
  à ferramenta certa. Maiores: `se_converter_malha` (ex-`se_malha_para_solido`) 1.534, `se_porta_molde` 937, `se_modelar` 914.
- **Escrita automática:** com `McpAutoWrite` a ponte sobe já em escrita; para o cliente, a única distinção entre
  ler e escrever passa a ser a anotação (D5).
- **Peça em contexto:** Open/Close/SaveCopyAs com peça em edição em contexto já apagou o corpo do EE01.
  `se_abrir_documento` / `se_fechar_documento` só avisam na descrição; o código não recusa (B3).
- **FWKAUTO:** `PropertySets.Item(0)` ou conjunto inexistente desreferencia nulo no FWKAUTO.DLL (+0x7dc57).
  Coberto pelo A4.
- **Testar antes do deploy:** PowerShell 5.1 + `GetActiveObject` + `SeToolRunner` carregado de fora.

## 3. Testes

Situação: ✅ feito · 🔶 parcial · ⏳ pendente.

### A — automáticos (sem SE)

| # | Teste | Situação |
|---|---|---|
| A1 | Processo real: subir o `AutoEDM.Mcp.exe`, mandar as duas eras pelo stdin, conferir que o stdout só tem JSON de uma linha (log do Core não vaza) | ✅ `McpProcessTests` (2 casos: duas eras + notificações + ponte fora do ar + JSON inválido; `tools/list` em ASCII numa linha). Pipe sorteado por `AUTOEDM_BRIDGE_PIPE`: não toca a SE aberta |
| A2 | Orçamento do catálogo: descrição ≤ ~1.200 caracteres e total ≤ ~15 mil tokens | ✅ `ToolCatalogBudgetTests`: descrição ≤ 1.200 (exceção travada no tamanho de hoje: `se_malha_para_solido` 1.534, só pode encolher); catálogo ≤ 52 mil caracteres. Medido: 48 ferramentas, 47.504 caracteres (~12 mil tokens) — **o schema (25.995) pesa mais que as descrições (20.744)** |
| A3 | Nome no padrão da spec (1–128, `A-Za-z0-9_-.`), `inputSchema` objeto, sem parâmetro → `additionalProperties: false` (hoje passa; trava regressão) | ✅ `ToolCatalogBudgetTests` (também: `required` só cita propriedade existente) |
| A4 | `PropertySets.Item` com índice fora de 1..Count ou nome inexistente é recusado antes da SE, em `se_com_ler`, `se_com_chamar` (membro `Item`), `{"ref": …}` e `se_selecionar` | ✅ `ComPath.SafeItem`, `ComPathTests` (7 casos); validado ao vivo em 2026-11-30 numa peça nova não salva (`Item(0)`, `[99]`, nome inexistente recusados; `MechanicalModeling` e `SummaryInformation` achados; 0 APPCRASH, 0 dump) |

### B — ao vivo na SE (pela ponte, peça de teste descartável, limpar no fim)

| # | Teste | Decide | Situação |
|---|---|---|---|
| B1 | Registrar no stderr a era e o `clientInfo` do 1º pedido; ler no log do Claude Code | se cache/`resultType` têm efeito | ✅ `McpProtocol.Announce` (2 testes) → `%LOCALAPPDATA%\AutoEDM\logs\mcp-servidor.log`. Medido em 2026-11-30: **Claude Code 2.1.332 fala a era NOVA (2026-07-28, sem handshake)** — `resultType`, `_meta` e as dicas de cache estão em uso; a era antiga fica só para outros clientes |
| B2 | Ferramenta longa + cancelar (Esc); medir quando o pedido seguinte é atendido | ler o stdin em thread própria + progresso (D2, D3) | ✅ 2026-11-30: `McpDispatcher` (5 testes com "SE" presa num portão + teste de processo ajustado: a resposta não tem mais ordem fixa). **Ao vivo (2026-12-01, exe do `bin` na ponte real, SE aberta):** `se_status` ×2 + cancelamento do 2º + `tools/list` + `se_status` → `tools/list` respondeu primeiro (106 ms), o 2º saiu da fila sem chegar à SE, 1º e 4º normais. Progresso não visto (a chamada leva ~10 ms, o aviso é a cada 5 s). Falta, depois do deploy do MCP: Esc numa ferramenta longa no Claude Code e ver no log se ele manda `progressToken` |
| B3 | Montagem de teste com peça em edição em contexto: `se_fechar_documento`/`se_abrir_documento` na peça têm de RECUSAR. Antes, achar no dump/`apiq` a propriedade COM que indica a edição em contexto (regra de ouro) | trava no código | ✅ `InPlaceGuard` (13 testes); validado ao vivo em 2026-11-30: com B3_alvo.par em contexto (`InPlaceActivated = true` no ativo), `se_fechar_documento`, `se_abrir_documento` e `se_com_chamar` `Close`/`SaveCopyAs` recusados, nada alterado |
| B6 | Verbo confiável para ENTRAR em contexto: não há método no typelib nem `DoVerb` em ocorrência. Gravar o ID do comando do botão "Editar" com `ApplicationEvents.BeforeCommandRun(id)` (dispid 10) e repetir com `Application.StartCommand(id)` (dispid 79) depois de selecionar a ocorrência | testes de contexto sem clique do usuário; recurso de edição em contexto pelo agente | ✅ 2026-11-30: entrar = `StartCommand(57872)` (`AssemblyEditActivateembeddedorlinkedobject`) com a ocorrência selecionada; sair = `StartCommand(40013)` (`PartFileCloseandReturn`). Validado pela ponte, sem clique. Em seguida, inter-part `CopySurfaces.Add` dentro desse estado: **E_FAIL** (`docs/INTER-PART.md` §9). Sem ganho para a cópia, uma ferramenta `se_editar_em_contexto` fica sem motivo por ora |
| B7 | `SaveAs`/`SaveCopyAs` pelo `se_com_chamar` para pasta que não existe abre aviso modal na SE e a ponte só volta no timeout (300 s). Visto em 2026-11-30 | recusar antes, conferindo a pasta (como o `File.Exists` do abrir) | ✅ `SavePathGuard` (13 testes): caminho completo, nome válido, pasta existente. Vale depois do deploy do add-in |
| B4 | 10 pedidos típicos ("medir espessura", "eletrodo da cavidade", "DXF da chapa"…): a busca acha a ferramenta certa na 1ª? | quais descrições reescrever | 🔶 2026-11-30, pelo `ToolSearch` do Claude Code (1º resultado): **9/12 certos** (espessura, eletrodo, DXF da chapa, lista de corte, O'ring, WEDM, malha→sólido, GAP, porta-molde). Erros: "mudar para modelagem síncrona" e "ver a tela do solid edge screenshot" → `se_malha_para_solido` (o NOME casa "para" e "solid"); "canais de refrigeração do molde" → `se_porta_molde_plano`. Causas: nome ASCII não casa palavra acentuada (refrigeração ≠ refrigeracao), e `se_captura` não dizia "tela"/"captura"/"screenshot". Corrigidas as descrições de `se_captura`, `se_refrigeracao` e `se_refrigeracao_plano`; **refazer as 12 buscas depois do deploy do MCP**. Regra: a descrição abre com a palavra que o usuário fala, com acento e sinônimo comum. **Depois do deploy (mesmo dia):** com as descrições novas no ar, "screenshot" e "canais de refrigeração do molde" continuaram errando — o **nome pesa mais que a descrição**: "molde" casa `se_porta_molde_plano`, "solid" casa `se_malha_para_solido`, e "refrigeração" acentuada não casa `se_refrigeracao` (sem acento, "refrigeracao" acha). Medido com 1 resultado; a busca padrão devolve 5. `se_malha_para_solido` renomeada para **`se_converter_malha`** (pedido do Carlos). **Depois do 2º deploy:** "converter malha STL em sólido" acha `se_converter_malha` na 1ª e a malha não rouba mais buscas; as vagas seguem erradas no 1º lugar ("mudar para modelagem síncrona" → `se_exportar_perfis_wedm`; "ver a tela… screenshot" → `se_abrir_documento`). O ranking do `ToolSearch` não é controlável fino pela descrição; o agente refina a busca. Encerrado: nome com a palavra do usuário, descrição abrindo com ela |
| B5 | Piloto de `structuredContent` em `se_status` e `se_medir_selecao` | adotar ou não (D6) | ✅ decidido sem piloto (2026-11-30): **não adotar por ora**. Quem lê é o modelo, e a spec manda repetir o JSON no texto: nada muda para ele. O `outputSchema` entra no catálogo, que já está no orçamento do A2 (o schema pesa mais que as descrições), e o piloto exigiria mexer no add-in. Rever se aparecer um cliente programático (script, outro app) consumindo a ponte |

### C — skill `solid-edge-com`

| # | Teste | Situação |
|---|---|---|
| C1 | `apiq doc` em cada membro COM citado em `MEMORIA_SOLID_EDGE_COM.md` e no `SeToolRunner`: membro que não existe na typelib é assinatura inventada | ✅ 2026-11-30, em todo o `src/` (não só o `SeToolRunner`): identificador que só aparece depois de `.`, fora do índice da typelib (`scripts/index/members.txt`), dos nomes públicos do .NET e do nosso código. Achados: (1) `ProbingFaceColorReader` sondava `FaceColor`/`DiffuseColor`/`StyleTables`, que não existem — classe sem uso, removida (o leitor de verdade é o `FaceStyleColorReader`); (2) "`PartDocument.Body`" na MEMORIA, no `INTER-PART.md` e na skill — `PartDocument` não tem `Body`; era `Models.Item(1).Body`, corrigido. O resto era namespace, tipo do interop ou nome de enum. Na MEMORIA, `Tipo.Membro` conferido contra o tipo: só sobra `Diffuse{Red,Green,Blue}` (abreviação, existe) |
| C2 | `SKILL.md` aponta a fonte para `E:\Code\AutoEDM`; nesta máquina é `U:` (afeta o `diff` de sincronização) | ✅ a fonte é "`.claude\skills\solid-edge-com` no checkout do AutoEDM" e o `diff` a acha por `git rev-parse --show-toplevel` (vale em E: e U:) |
| C3 | Seção curta "dirigir a SE pela ponte AutoEDM": `se_status` primeiro, ambiente, `se_captura`, limites de A4/B3 | ✅ `SKILL.md` "Driving SE through the AutoEDM bridge (MCP)": status, ambiente, olhos e mãos, `Face[]` fora do processo, as três recusas, timeout = aviso modal, contexto sem clique |

Ordem sugerida: segurança (A4 ✅, B3) → A1, B1 → B2, B4, B5 → C.

## 4. Melhorias da ponte (2026-12-01)

Saídas do uso real (criar peça pela ponte com a SE recém-aberta). Ordem: valor por esforço.

### Feitas (só servidor MCP; valem depois do deploy com `-IncludeMcp`)

| # | O quê | Onde |
|---|---|---|
| M1 | "Ponte fora do ar" diz a causa: SE fechada / SE aberta sem o add-in carregado (nenhum documento aberto ainda) / ponte desligada. Sinal do add-in = `AutoEDM_*.log` criado depois do início do `Edge.exe` (os DLLs .NET não aparecem na lista de módulos). Medido ao vivo: `AddInLoaded` em 21 ms | `BridgeClient.DetectHost`, 6 testes |
| M2 | `mcp-servidor.log` registra uma vez se o cliente manda `_meta.progressToken` (fecha a dúvida do D3 sem precisar de operação longa) | `McpDispatcher.NoteToken`, 1 teste |
| M3 | `destructiveHint`/`idempotentHint` nas ferramentas de escrita (D5) | `ToolSpec.Additive`/`Idempotent`, 2 testes |

### M4–M6: feitas e validadas em 2026-12-01 (de fora pelo `tools/se-harness.ps1` e, depois do deploy, pela ponte no Claude Code: Peça2 + Desenho3 registrados e limpos, Peça1 de fora mantida; `CopySurfaces.Add` com 19 faces por `todos`; folha do desenho capturada)

| # | Resultado de fora (SE 223.00.13.05) |
|---|---|
| M4 | `se_modelar` (novaPeca) e `se_com_chamar` (`Documents.Add`) registraram Peça2/Peça3; `se_limpar_rascunhos` fechou só as duas; a Peça1 (criada fora das ferramentas) ficou. 4 testes puros (`DraftRegistryTests`) |
| M5 | `CopySurfaces.Add` na própria peça: `object[]` = `DISP_E_TYPEMISMATCH`; `{"tipo":"Face","refs":[2]}` e `{"tipo":"Face","todos":…}` (19 faces) criam o `CopySurface`; face como `Edge` = recusa antes da SE ("elemento 1 … não é Edge"); n errado = `E_INVALIDARG` |
| M6 | desenho novo pela ponte → `se_captura` devolveu a folha (moldura e legenda), `Fit` incluído |

O plano original fica abaixo, como registro das decisões.

### Plano original

**M4 — `se_limpar_rascunhos` (escrita) e `se_rascunhos` (leitura).** A ponte guarda os documentos que ELA criou
nesta sessão da SE e que nunca foram salvos; a ferramenta fecha só esses, sem salvar. Motivo: experimento é em
documento descartável, e hoje a limpeza depende de o agente lembrar o nome (Peça1/Peça2 ficaram abertas em 2026-12-01).
- Registro no add-in (vive com a ponte): depois de toda ferramenta de escrita, os documentos novos na coleção
  `Documents` (comparada com a de antes) entram na lista. Cobre `se_modelar` com `novaPeca` e `Documents.Add` pelo
  `se_com_chamar`. `se_nova_peca` NÃO é rascunho (cria peça codificada na pasta do molde, inserida na montagem).
- Fecha só o que ainda está na lista E não tem `FullName` (nunca salvo). Salvo pelo usuário = sai da lista e é
  relatado, não fechado. Peça em contexto: recusa (`InPlaceGuard`).
- `PartDocument.Close` tem 3 parâmetros (índice): conferir nomes e o "não salvar" no dump antes de escrever (regra de ouro).
- Testes: diferença das listas e regra de quem fecha (puros). SE: criar 2 rascunhos + abrir 1 documento do usuário →
  limpar fecha só os 2.

**M5 — lista tipada no `se_com_chamar`.** Novas formas de argumento: `{"refs":["c1","c2"],"tipo":"Face"}` e
`{"todos":"caminho da coleção","tipo":"Face"}` → `Array.CreateInstance` com o tipo do interop. Tira do caminho o
PowerShell fora do processo que a rodada 4 do Inter-Part exigiu.
- Tipos numa lista fixa no código (Face, Edge, Vertex, Body, Occurrence…), nunca `Type.GetType` com texto do agente.
- Cada elemento conferido com `IsInstanceOfType` antes da chamada; erro diz qual índice não é do tipo.
- O Core já referencia o interop (`SurfaceBlockBuilder` monta `CopySurface[]`).
- Testes: parse e lista de tipos (puros). SE: repetir o `CopySurfaces.Add` inter-part da rodada 4 (tem de dar o mesmo
  E_FAIL que o caminho de fora) e um caso que funciona com array tipado.

**M6 — `se_captura` em desenho (.dft).** `SheetWindow.SaveAsImage` existe (7 parâmetros, `SolidEdgeDraft`, índice);
conferir nomes e tipos no dump, gravar num temporário e devolver como a captura de peça. Hoje o desenho só é visto
pelo atalho do `PrintWindow`. SE: desenho descartável (como o `99002.101.dft` da rodada de botões).

**M7 — progresso real vindo do add-in** ✅ feito em 2026-12-01 por um caminho mais barato que o planejado: em vez de `IProgress` em cada botão, a ponte repassa as linhas `Info` que as ferramentas JÁ escrevem no log, etapa por etapa (`BridgeServer.ProgressText`, 1/s, sem `[DIAG]`). 7 testes (pipe real, protocolo, despachante). Validado ao vivo depois do deploy (add-in + MCP): as etapas aparecem no Claude Code durante Criar eletrodos e Porta-molde (Carlos, 2026-12-01). Plano original: ("etapa 3 de 7: aplicando GAP"). Linhas de progresso antes da resposta final
no pipe, só quando o pedido declara que aceita (compatível com o contrato v1); o `McpDispatcher` repassa como
`notifications/progress`; os botões longos recebem `IProgress<string>` do Core. Esforço grande: fazer só se as
operações longas (Criar eletrodos, porta-molde, malha) começarem a incomodar, e só se o M2 mostrar que o cliente pede
progresso.

Ordem seguida: M4 → M5 → M6 num deploy do add-in; M7 em seguida.
