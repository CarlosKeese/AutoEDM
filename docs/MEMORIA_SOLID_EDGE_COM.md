# Memória Solid Edge COM — o que é só do AutoEDM

> **O fato geral mora na skill.** O que a API COM do Solid Edge aceita ou recusa, assinaturas, marshaling, erros e
> receitas está na família [`solid-edge-skills`](https://github.com/CarlosKeese/solid-edge-skills), principalmente
> na skill `solid-edge-com` (`references/*.md`). Este arquivo guarda **só o que é do AutoEDM**: decisões de domínio
> sobre a API, falhas vistas nas peças da casa e código do projeto que ainda contraria a skill.
>
> Enxugado em 2026-12-09, depois de uma auditoria contra a skill: os fatos gerais que faltavam lá foram levados
> (`solid-edge-com` 2026.12.13) e saíram daqui. A versão completa antiga está no git (qualquer commit anterior a
> 2026-12-09); o histórico das tentativas de cópia entre peças está em [`INTER-PART.md`](./INTER-PART.md).

---

## 0. Regras

1. **Nunca inventar API.** Assinatura vem de `python tools/apiq.py` (índice da typelib), do dump
   `SE_API_dump_<versão>.txt` ou de `se_com_ler` ao vivo.
2. **Fato novo do SE vai para o lugar certo.** Vale para qualquer peça: referência da skill, linha no `CHANGELOG.md`
   e `version` no `plugin.json` (repositório `solid-edge-skills`). Só do projeto (peça da casa, código do AutoEDM,
   decisão do Carlos): aqui, na tabela da seção 2.
3. **Todo item tem status e evidência** (log, data, peça). Sem evidência é 🟡.

| Tag | Significado |
|---|---|
| ✅ | Exercitado no SE real e funcionou |
| ❌ | Exercitado e falhou de forma reprodutível |
| 🟡 | Hipótese ou pendência, ainda não confirmada |

---

## 1. Onde está cada assunto

Skill `solid-edge-com`, pasta `references/`, salvo quando indicado:

| Assunto | Arquivo |
|---|---|
| Conectar, STA, filtro de mensagens (`RPC_E_CALL_REJECTED`), x64 | `connecting.md`, `com-rules.md` |
| `[out]`/`[in,out]`, `ParameterModifier`, arrays tipados (`Face[]`, `Profile[]`), `DispatchWrapper(null)` | `com-rules.md`, `api-signatures.md` |
| Erro → causa → correção (HRESULTs, proxy morto, `Properties.Item` que derruba o FWKAUTO) | `errors.md`, `properties-and-events.md` |
| Faces, arestas, bbox, cor de face (`SetFacesStyle`), plano real de um perfil (`Convert2DCoordinate`) | `geometry-and-topology.md` |
| Esboço e extrusão, revolução, caixa, peça nova, template padrão, síncrono x ordenado | `modeling-recipes.md` |
| Furos simples e roscados, `Holes.AddFinite`/`AddSync`, `HoleDataCollection` | `holes-and-threads.md` |
| `Rounds`/`Chamfers`, seleção na montagem (`.Object`, `.ImmediateParent`), edição em contexto (`StartCommand(57872)` / `40013`), Undo e prévia | `api-signatures.md` |
| Superfícies, cópia de superfícies, cópia por arquivo (`CopyConstructions`, `CopyColors`), `Attach`, espessura | `surfaces-and-booleans.md` |
| Booleanas, `DeleteFaces`, GAP (`FaceOffsets.AddEx`) | `body-booleans.md` |
| Variáveis (`Formula`, não `Value`) | `variables.md` |
| Ocorrências, relações, poses | `assembly-relations.md` |
| Descobrir API (introspecção, dump, `apiq.py`) | `discovery.md` |
| Desenho (chapa, solda, cotas, corte, balão, PDF) | skill `solid-edge-draft`, `drafts.md` |
| Eletrodo, cópia da queima, GAP; alojamento de O'ring | skill `solid-edge-mold`, `edm-electrode.md`, `annular-grooves.md` |
| Malha → sólido | skill `solid-edge-mesh` · Ribbon e registro do add-in: skill `solid-edge-addin` |

---

## 2. Fatos do projeto

| Tema | Status | O que vale no AutoEDM | Evidência |
|---|---|---|---|
| Detalhes de queima | ✅ | Conectividade por aresta compartilhada não separa os detalhes: as 124 faces marrons formam um patch só. Separar por proximidade entre caixas (single-linkage, `DetailGapMm` = 1 mm); uma cor pode ter vários detalhes, cada um vira um eletrodo | Runs 6/7, Log 11; correção do Carlos |
| Fechar alojamento: espessura recusada na 15335.203 | ❌ → contornado | Não é o contexto (corrigido): na 15335.203 aberta sozinha e numa cópia, `Model.Thickens.Add` na guia Ø4,05 do extrator deu `igFeatureFailed` nos dois lados (1 e 0,5 mm, também com o raio da boca junto); o alívio Ø4,5 logo abaixo aceitou. O corpo nasceu de superfícies costuradas + subtrações. Causa não achada; na cópia, um tampão `ExtrudedProtrusions.AddFinite` (círculo Ø4,05) fechou a guia, e o botão usa isso como reserva | 2026-12-09 |
| Fechar alojamento: clique em superfície de construção | ✅ | Na 14862.100 o `SelectSet` trouxe uma face de `ConstructionModel` (ID 330) coincidente com o cone do corpo (ID 68874): achar a face do corpo pela caixa e pela forma | 2026-12-09 |
| Fechar alojamento: furo inclinado | ❌ | Na cópia da 15428.102 (Ø10 inclinado ~18°), a espessura entra, mas `DeleteFaces` da face interna dá `igFeatureFailed`: a boca de cima é elíptica e a ponta da faixa não fecha | 2026-12-09 |
| Fechar alojamento: tampa cônica da faixa → plano | ✅ | `Model.ReplaceFaces.Add(FacesToReplace, ReplaceSurface)` com a face e um `RefPlane` paralelo ao plano-base na cota da boca: igFeatureOK nas duas tampas da cópia da 14862.100. `DeleteFaces` das tampas também dá OK, mas a SE estende o escareado vizinho até o furo (Peça1 do Carlos) | 2026-12-10 |
| Fechar alojamento: disco curvo do tampão → plano | ✅ | `SurfaceByBoundaries` numa aresta não plana (0,1 mm em Z) dá disco bspline; `ReplaceFaces.Add(disco, RefPlane)` com plano paralelo ao plano-base na cota de dentro do material: igFeatureOK, o chanfro vizinho se estende (cópia da peça do Carlos) | 2026-12-10 |
| Nome de feature repetido | ❌ | `Feature.Name` com um nome que já existe na árvore dá 0x807B003F | 2026-12-10 |
| Fechar alojamento: tampão de superfícies no furo inclinado | ✅ | Cópia da 15428.102: `SurfaceByBoundaries.Add(1, Edge[]{boca}, …)` em cada boca (a de cima é elipse, também fecha) → `CopySurfaces.Add(1, Face[]{parede})` → `StitchSurfaces.Add(3, Body[]{cópia, boca 1, boca 2}, true)` dá `IsSolid` → `Unions.Add(1, Body[]{corpo}, 1, Body[]{costura}, 0, 0)` OK; arrays tipados por valor (sem `ParameterModifier`). Falhou: `Unions.Add` com as duas superfícies de limite direto como ferramenta (opções 0,0 e 2,1), e a costura de uma cópia de 3 faces sozinha (`igFeatureWarned`, não sólida). Depois da união os 6 `ConstructionModel` dão `Body` E_FAIL (consumidos) | 2026-12-10 |
| Cópia da queima para o eletrodo | ✅ | A cópia direta entre peças continua sem caminho pela API, mesmo em contexto. A rota em produção é a do arquivo, no "Criar eletrodo (manual)" (`Electrode/BurnSurfaceCopier.cs`); histórico e medições em `INTER-PART.md` | validada pelo Carlos, 2026-11-30 |
| Edição em contexto | 🟡 | O gesto existe (`StartCommand(57872)`), mas nenhum fluxo de produção entra em contexto. `Assembly/EditInPlaceScope.cs` (que usa `Occurrence.Activate`, que não entra) só serve às sondas; o comentário dele ainda diz que falta um gesto confirmado | rota achada em 2026-11-30 |
| Sondas em peça em contexto | ❌ | `SaveCopyAs` + `Open` + `Close` com uma peça em contexto apagou o corpo do EE01. Só leitura; teste em peça da casa em contexto só com o consentimento do Carlos | 2026-10-19 |
| Material da biblioteca da casa | ❌ | A biblioteca de materiais da Panflight não tem INOX 316 (`ApplyMaterial` dá "fora do intervalo"); gravar `MechanicalModeling.Material` como texto funciona | 301.01, 2026-11-13 |
| Código que contraria a skill | 🟡 | `ModelingHelpers.AddBoxByTwoPoints` (dá `DISP_E_TYPEMISMATCH`) ainda é chamado em `ElectrodeBuilder` (o bloco do `CreateBlankAndHolder`); `ModelingHelpers.AddFaceOffset`/`AddOffsetSurface` passam `object[]` onde a API quer as faces tipadas. Trocar pela receita de esboço e extrusão e pelo `Face[]` antes de usar | conferido no código em 2026-12-09 |
| Dump da typelib | ✅ | `se_com_ler` com `assinaturas` grava `SE_API_dump_<versão>.txt` em `%LOCALAPPDATA%\AutoEDM\logs`. O caminhador do projeto dá `AccessViolation` na lib Assembly e grava o dump parcial (por isso `CopySurfaces`/`InterpartConstructions` não aparecem nele); assinatura única ao vivo: `ComDiagnostics.LogSignatures(obj, "Metodo")` | logs desde 2026-07 |
