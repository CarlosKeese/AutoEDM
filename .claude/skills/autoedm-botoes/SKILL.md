---
name: autoedm-botoes
description: >
  Roteiro do AutoEDM para criar ou mudar um botão da aba AutoEDM no Solid Edge e a ferramenta MCP que o
  acompanha: id em Ribbon.xml e ElectrodeRibbon, CommandSpec (documento e ambiente), handler casca fina sobre
  o Core, ícone RT_BITMAP, GuiVersion, ferramenta se_* no ToolCatalog/SeToolRunner com Writes e o teste de
  trava, testes, README/MANUAL, grafo de dependências e deploy. Use sempre que o pedido for botão novo,
  comando novo, mudar um botão, nova ferramenta MCP, automação nova na ribbon ou "transformar isso em botão"
  no AutoEDM.
---

# Botão novo no AutoEDM

Carregue antes `solid-edge-com` (regras de COM) e `solid-edge-addin` (como o SE carrega add-ins). Se o botão
gera desenho, molde, malha ou animação, carregue também a skill do domínio (`solid-edge-draft`,
`solid-edge-mold`, `solid-edge-mesh`, `solid-edge-motion`). **Nenhuma assinatura COM inventada**: o que o
botão chama vem do `apiq.py`, das referências das skills, de `docs/MEMORIA_SOLID_EDGE_COM.md` ou de
`se_com_ler` ao vivo.

Exemplo completo para copiar: o commit `3509428` (botão 39, "Novo plano EDM").

## Antes de escrever código

1. **Prove a rota no SE primeiro**, pela ponte MCP (`se_status`, `se_com_ler`, `se_com_chamar`, `se_modelar`)
   num documento de rascunho, e feche com `se_limpar_rascunhos`. Só vira botão o que já funcionou.
2. **Decida documento e ambiente** (`DocKind`: Part, Assembly, PartOrSheetMetal, Any; `ModelingEnv`:
   Synchronous, Ordered, Any). O botão nunca troca o ambiente sozinho.
3. **Separe o que é lógica pura** (cálculo, plano, nome de arquivo) do que toca COM: a parte pura vira classe
   testável no Core.

## Os arquivos, na ordem

| # | Onde | O quê |
|---|---|---|
| 1 | `src/AutoEDM.Core/<Pasta>/` | A lógica: classe `…Builder`/`…Plan` com `dynamic` (late binding), metros/radianos só via `Model/Units`, `out string error` em vez de exceção. Pasta pelo domínio (`Mold/`, `Drawing/`, `Electrode/`…). |
| 2 | `tests/AutoEDM.Core.Tests/` | Testes da parte pura (sem SE). |
| 3 | `src/AutoEDM.AddIn/Ribbon.xml` | `<button id="N" …>` no grupo certo, `label`, `screentip` curto, `supertip` dizendo pré-requisito e resultado, `imageId`. `id` = próximo inteiro livre (hoje o maior é 40; confira com `grep -o 'button id="[0-9]*"' src/AutoEDM.AddIn/Ribbon.xml`). |
| 4 | `src/AutoEDM.AddIn/ElectrodeRibbon.cs` | `private const int CmdX = N;` com comentário · `case CmdX: X(); break;` no switch · método `X()` = casca fina: `Run(CmdX, (connector, doc, p) => { … })`, lê UI/seleção, chama o Core, termina em `MessageBox` · entrada no dicionário `Specs`: `{ CmdX, new CommandSpec("TÍTULO", DocKind…, ModelingEnv…) }`. |
| 5 | `src/AutoEDM.AddIn/UI/` | Formulário, se houver: sem acesso direto ao SE (recebe dados prontos; quem fala com o SE é o handler ou o Core). |
| 6 | `tools/make_ribbon_res.ps1` → `src/AutoEDM.AddIn/Resources/AutoEDM.res` | Ícone novo: desenhar o bitmap com a cor da família (cobre = eletrodo, cinza = placa/peça, azul = água/dado, verde = criar/ligar, vermelho = revisão, laranja = escrita) e regerar o `.res`. Ou reaproveitar um `imageId` existente. |
| 7 | `src/AutoEDM.AddIn/ElectrodeAddIn.cs` | `AddInEx.GuiVersion` +1 com o motivo no comentário: sem isso o SE mantém a ribbon antiga em cache. O cache é por ambiente (síncrono `DMPart` e ordenado `Part` são separados) e o log mostra `primeira vez=True/False` em `OnCreateRibbon`: botões pequenos num grupo só no ordenado = cache velho, resolvido subindo o `GuiVersion` (v35, 2026-12-10). |
| 8 | `src/AutoEDM.Core/Mcp/ToolCatalog.cs` | `new ToolSpec { Name = "se_x", Writes = …, Additive/Idempotent se couber, InputSchemaJson, Description }`. A descrição começa com "Botão 'X'." e diz o que grava. |
| 9 | `src/AutoEDM.Core/Mcp/SeToolRunner.cs` (+ `SeToolRunner.Buttons.cs`) | `Requirements`: `{ "se_x", new Requirement(DocKind…, ModelingEnv…) }` igual ao `CommandSpec` · `case "se_x": return X(doc, argsJson);` · o método chama o **mesmo Core** que o botão, sem `MessageBox` (travaria o SE). |
| 10 | `tests/AutoEDM.Core.Tests/McpBridgeTests.cs` | Ferramenta que escreve: acrescentar o nome em `Catalog_WritingToolsAreExactlyTheExpectedSet` (lista em ordem alfabética). Se ficar fora, o teste falha: é a trava de propósito. |
| 11 | `README.md` · `docs/MANUAL.md` | Linha na tabela "Status e Roadmap" e nos "comandos da faixa de opções" (com o ambiente); como funciona por dentro no MANUAL; a ferramenta MCP na seção 2.3. |
| 12 | `docs/graph/autoedm-deps.md` | Se nasceu classe nova entre camadas ou código mudou de projeto: regerar com a skill `csharp-dep-graph` e commitar junto. |

## Regras do projeto que o botão tem de seguir

- **Ponte nasce em somente-leitura**; ferramenta que altera modelo ou grava arquivo tem `Writes = true`.
  Na dúvida entre `Additive` true/false, false.
- **Nada troca o ambiente** no meio de uma operação: a troca reconstrói o corpo e mata as faces lidas.
- **`ProfileSets.Add()` cria esboço ordenado** mesmo em peça síncrona: não use em operação síncrona.
- **Não apague o Ctrl+Z do usuário**: nada de esboço descartável nem transação de desfazer
  (`solid-edge-com`, `api-signatures.md`).
- Botão que só lê o modelo diz isso no `supertip` ("só lê o modelo").
- Texto da UI em português, sem jargão de COM.

## Fechar a tarefa

```powershell
dotnet build AutoEDM.sln -c Release -p:Platform=x64
dotnet test  tests/AutoEDM.Core.Tests/AutoEDM.Core.Tests.csproj -c Release
pwsh -File tools\deploy-dev.ps1 -IncludeMcp
```

- O deploy exige o SE **fechado**; o `-IncludeMcp` exige o Claude Code fechado (o servidor MCP trava o exe).
  Sem fechar o Claude, faça o deploy sem `-IncludeMcp` e avise que o MCP fica para depois.
- Conferir no SE: a 1ª linha do log (`%LOCALAPPDATA%\AutoEDM\logs`) tem de mostrar o build novo, e o botão
  tem de aparecer cinza no documento/ambiente errado.
- O que o SE confirmou ou refutou vai para `docs/MEMORIA_SOLID_EDGE_COM.md` (fato só do projeto) ou para a
  referência da skill no repositório `solid-edge-skills` (fato geral do SE).
