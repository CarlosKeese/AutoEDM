# Memória Solid Edge COM — o que funciona, o que não, e como

> **Fonte de verdade.** Este é o primeiro arquivo a
> consultar antes de escrever, corrigir ou analisar qualquer integração COM com o
> Solid Edge. Ele registra o **comportamento real** da API — não a teoria — validado
> run a run no SE 2023 real.
>
> **Escopo:** o que a API COM do SE **deixa** fazer, o que **recusa**, as assinaturas
> reais e as armadilhas de marshaling. Para *setup* (ProgID, registro, `.csproj`, TLBs)
> veja [`COM_INTEGRATION.md`](./COM_INTEGRATION.md); para o **catálogo completo** de
> tipos, veja [`api/`](./api/) e o dump `SE_API_dump_223.00.13.05.txt`.

---

## 0. Como usar e manter esta memória

**Regras:**

1. **Nunca inventar API.** Toda assinatura vem do **dump** da typelib. Se não está no
   dump, ou não existe com aquele nome, ou falta um dump completo — **marque, não conclua**.
2. **Todo item tem STATUS + EVIDÊNCIA.** Sem log/dump/arquivo que sustente, é 🟡 hipótese,
   não fato.
3. **Versão importa.** Tudo aqui é SE 2023 (`223.00.13.05`). Para outra versão, re-dumpar
   e reconferir (enums e assinaturas mudam entre versões).
4. **Atualize após cada log numerado** (`logs/AutoEDM NNN.log`): promova 🟡→✅ quando o SE
   real confirmar, 🟡→❌ quando falhar de forma reprodutível. Cite o run.

**Legenda de status:**

| Tag | Significado |
|---|---|
| ✅ **CONFIRMADO** | Exercitado no SE real e funcionou. Cita o run. |
| ❌ **NÃO FUNCIONA** | Exercitado e falhou de forma reprodutível. Cita HRESULT + run. |
| 🟡 **HIPÓTESE** | Plausível pelo dump/domínio, ainda **não** exercitado ou inconcluso. |
| ⛔ **BLOQUEADO** | Capacidade desejada **sem** caminho COM validado (várias tentativas falharam). |
| 📖 **NO DUMP** | Assinatura existe na typelib, mas ninguém exercitou ainda. |

**Referências de linha:** o dump é
`src/AutoEDM/bin/Debug/net472/logs/SE_API_dump_223.00.13.05.txt`. Cite como `dump:NNNN`.

---

## 1. Fundamentos inegociáveis (erros previsíveis)

Cada um destes já custou pelo menos um run. Todos ✅.

| Regra | Detalhe | Por quê / erro se ignorado |
|---|---|---|
| **Unidades = METROS / RADIANOS** | 20 mm = `0.020`; leia range ×1000 para mm | Geometria 1000× errada, silenciosa |
| **Coleções 1-based** | `.Item(1)` é o primeiro; `.Count` | Índice fora dos limites |
| **x64 obrigatório** | SE 2023/2026 é 64-bit only | Processo x86 não conecta |
| **Thread STA** | UI WinForms já é STA; worker thread não é | COM marshaling quebra fora de STA |
| **Late binding (`dynamic`)** | compila sem a typelib instalada | portabilidade do build |
| **OLE Message Filter** | retry em `RPC_E_CALL_REJECTED` **e** `RPC_E_SERVERCALL_RETRYLATER` | SE ocupado/modal derruba a chamada |
| **Conectar via ROT** | `ComInterop.GetActiveObject` (P/Invoke) | `Marshal.GetActiveObject` não existe no .NET moderno |
| **`[out]`/VARIANT via `InvokeMember`** | `ParameterModifier` by-ref + `CultureInfo.InvariantCulture` | binder dinâmico não popula `[out]` nem coage VARIANT |
| **`cParams=0` num "método"** | é **propriedade-coleção**; a operação é `.Add(...)` | ex.: `CopySurfaces`, `OffsetSurfaces` |

---

## 2. Mapa de capacidades (o coração desta memória)

### 2.1. Conexão e documento ativo

| Capacidade | Status | API real | Evidência |
|---|---|---|---|
| Conectar à instância aberta | ✅ | `ComInterop.GetActiveObject("SolidEdge.Application")` | run 2026-07-02 |
| Ler documento ativo | ✅ | `Application.ActiveDocument`; `.Type` (3 = `.asm`, 1 = part) | log 027:6 |
| Tipo do doc ativo | ✅ | `Application.ActiveDocumentType` | log 027:80 |
| Add-in in-process pega `Application` direto | ✅ | `OnConnection(Application, …)` — sem ROT | validação 2026-07-06 |

### 2.2. Leitura de faces (geometria de origem)

| Capacidade | Status | API real | Evidência |
|---|---|---|---|
| Percorrer faces | ✅ | `PartDocument.Models → Model.Body → Body.Faces[1] → Face`; **queryType 1 = igQueryAll** | fixado em `FaceSelector` |
| **Cor da face** | ✅ | `Face.Style.Diffuse{Red,Green,Blue}` (0..1, ×255); tb `Style.GetDiffuse(out r,g,b)` | logs 3/4; log 027:23-27 |
| **Bounding box da face** | ✅ | `Face.GetRange(MinPt, MaxPt)` / `GetExactRange` — 2 args **`[in,out]` SAFEARRAY(double)** de 3 doubles (metros) | dump:14-15; log 027:28 (124/124) |
| — marshaling do bbox | ✅ | late binding: **`new double[0]` + `ParameterModifier(2)` by-ref + `InvariantCulture`**. `new double[3]` dá `DISP_E_TYPEMISMATCH` | Log 11 |
| Fallback bbox por vértices | 📖 | `Face.Vertices → Vertex.GetPointData(out pt)` (`[out]`, metros) | dump; não precisou (GetRange resolveu) |
| Área | 📖 | `Face.Area -> double` | dump:12 |
| ID/Tag da face e aresta | ✅ | `Face.ID`, `Face.Tag`, `Edge.ID` (conectividade) | Runs 6/7 |
| Reference key da face | 📖 | `Face.GetReferenceKey(out key)` (SAFEARRAY byte) — insumo do TopologyReference | dump; log 027:8 |

### 2.3. Segmentação (detalhes → eletrodos)

| Capacidade | Status | Nota | Evidência |
|---|---|---|---|
| Conectividade por aresta compartilhada | ✅ (mas inadequada) | as 124 faces marrons formam **um** patch conexo → não separa "detalhes" | Runs 6/7 |
| **Segmentação por proximidade espacial** | ✅ | single-linkage por folga entre bboxes (`DetailGapMm`, default 1 mm) | Log 11; log 027:29 |
| 1 cor = vários detalhes | ✅ (domínio) | cada detalhe conexo/próximo = 1 eletrodo | correção do Carlos |

### 2.4. Contexto de montagem (ocorrências)

| Capacidade | Status | API real | Evidência |
|---|---|---|---|
| Listar ocorrências | ✅ | `AssemblyDocument.Occurrences` (1-based); nomes vêm com `:1` | run 2026-07-02 |
| Documento da ocorrência | ✅ | `Occurrence.OccurrenceDocument` (= a **peça**, sem `.Occurrences`) | Log 15 (bug corrigido) |
| **Posição/coordenada de queima** | ✅ | `Occurrence.GetTransform(out x,y,z, out ax,ay,az)` (metros/rad); cavidade na origem = zero-máquina | Log 21; relatório OK |
| Posicionar | ✅ | `Occurrence.PutOrigin(x,y,z)` / `PutTransform` | Log 21 |
| Opção global Inter-Part | ✅ | `Application.SetGlobalParameter(253,true)`+`(254,true)`; leia de volta com `ParameterModifier` no `[out] Value` | Log 24 (`Allow=True, CopyCmd=True`) |

### 2.5. Criar peça / geometria

| Capacidade | Status | API real | Evidência |
|---|---|---|---|
| **Criar peça EM CONTEXTO** | ✅ | `Occurrences.AddByTemplate(novoPartPath, template)` — **arg1 = caminho do NOVO part**, arg2 = template | Log 21/22; log 027:74-77 |
| Template padrão de part | ✅ | `Application.GetDefaultTemplatePath(1)` (`1 = igPartDocument`) | Log 21 |
| — armadilha | ✅ | passar só o template (como arg1) insere o próprio template read-only como ocorrência **standalone** → cópia falha | Log 21 |
| Box (blank) | 🟡 | `Models.AddBoxByTwoPoints(x1,y1,z1,x2,y2,z2,dAngle,dDepth,pPlane,ExtentSide,vbKeyPointExtent,pKeyPointObj,pKeyPointFlags)` — 13 args, `pPlane = RefPlanes.Item(1)`, `ExtentSide` igLeft=1/igRight=2/igSymmetric=3 | Log 8 (assinatura); ainda `DISP_E_TYPEMISMATCH` no draw — **secundário** |
| **Bloco sólido via sketch+extrude** | ✅ | `PartDocument.ProfileSets.Add() → .Profiles.Add(RefPlanes.Item(1)=plano XY) → Lines2d.AddBy2Points(x1,y1,x2,y2)×4 → Profile.End(1) → Models.AddFiniteExtrudedProtrusion(1, Profile[] TIPADO, side, distMetros)`. ProfileArray precisa ser `SolidEdgePart.Profile[]` (SAFEARRAY(IDispatch), como o Face[]); object[] falha. **side = direção: 1=igLeft (−normal/−Z), 2=igRight (+normal/+Z), 3=simétrico** (Log 35). Modelar na peça é STANDALONE (não precisa in-place). Em SÍNCRONO, apagar a sketch depois (`ProfileSet.Delete()`). | **Logs 33–35 ✓** |
| Eixos U/V do perfil no plano de normal +X (YZ) | ✅ | Peça nova síncrona do SE 2026 (226.00.10.03), índice 2 = normal +X lido por `se_planos`. Perfil nesse plano: **U = Y, V = Z** — cilindro Ø6 de `se_modelar` com centro (U=8, V=15) mm e extrusão simétrica de 88 mm saiu com o eixo em Y=8, Z=15, ao longo de X (conferido na captura). Na mesma rodada, `Models.AddFiniteExtrudedProtrusion` chamado pela `se_com_chamar` com um `Profile` só (não `Profile[]`) deu `DISP_E_TYPEMISMATCH`, como esperado: a chamada livre não monta SAFEARRAY de objetos. | **Ponte MCP, 2026-11-14 ✓** |
| Criar peça + inserir posicionada na montagem | ✅ | `app.Documents.Add("SolidEdge.PartDocument")` → modela/`SaveAs(path)`/`Close()` → `AssemblyDocument.Occurrences.AddByFilename(path)` → `Occurrence.PutOrigin(x,y,z)` (metros). Sem inter-part copy, sem in-place. | **Log 35 ✓** (6 eletrodos); **Log 045 ✓** (3/3 eletrodos com furos) |
| **Furos de fixação simples (M6 Ø5 + 2×Ø4)** | ✅ | `HoleDataCollection.Add(33, diameter)` (`igRegularHole=33`) + `Profile.Holes2d.Add(x,y)` + `Profile.End(1)` + `Holes.AddSync(1, Profile[], side=1, 13, depth, holeData)`. Funciona em síncrono. | **Log 045 ✓** |
| **Furo roscado (`igTappedHole=37`)** | ❌ | `HoleDataCollection.Add(37, ...)` cria o `HoleData`, mas `Holes.AddSync` retorna **E_FAIL** e corrompe o proxy (`0x80010114`), abortando o eletrodo. | **Logs 046–047 ❌** |
| Box via `AddBoxByTwoPoints` | ❌ | `DISP_E_TYPEMISMATCH` recorrente — use sketch+extrude acima. Também usado em `ElectrodeBuilder.CreateBlankAndHolder` — deve ser substituído. | Logs 8–30; revisão 2026-07-10 |
| Cilindro (holder) | 📖 | `Models.AddCylinderByCenterAndRadius(x,y,z,dRadius,dDepth,pPlane,ExtentSide,vbKeyPointExtent,pKeyPointObj,pKeyPointFlags)` — 10 args | Log 8 |
| Revolução | 📖 (assinatura confirmada, não usado no projeto ainda) | `Models.AddFiniteRevolvedProtrusion(NumberOfProfiles, ProfileArray SAFEARRAY(IDispatch), ReferenceAxis, ProfilePlaneSide, AngleofRevolution:double, [opt]KeyPointOrTangentFace, [opt]KeyPointFlags)` (+ `Sync`) | dump:19658/20133 |
| Arredondamento (SE chama de **"Round"**, não "Fillet") | 📖 | `Model.Rounds.Add(NumberOfEdgeSets, EdgeSetArray:VARIANT, RadiusArray:VARIANT, [opt]RollAcrossTangentEdges, [opt]RollOrCapAcrossSharpEdges, [opt]RollAlongBlendEdges, [opt]ApplyVertexBlends) → Round` (tb. `AddVariable`/`AddBlend`/`AddSurfaceBlend`) | dump:4008 |
| Chanfro | 📖 | `Model.Chamfers.AddEqualSetback(NumberOfEdgeSets, EdgeSetArray:VARIANT, SetbackDistance:double) → Chamfer` (tb. `AddUnequalSetback`/`AddSetbackAngle`/`RecognizeAndCreateChamfers`) | dump:4224 |

### 2.6. Cópia de superfícies / Inter-Part (⛔ **o nó atual**)

Ver a saga completa e os caminhos ainda abertos na **§4**.

| Capacidade | Status | Resumo |
|---|---|---|
| Copiar faces de OUTRA peça (associativo) | ⛔ **BLOQUEADO** | `CopySurfaces.Add` aceita `Face[]` tipado mas dá **E_FAIL**; `InterpartConstructions`/`CreateReference` também recusam. Ver §4. |
| `CopySurfaces` como cópia **intra**-peça | ✅ (2026-12-01, pela ponte) | `doc.Constructions.CopySurfaces.Add(n, Face[] tipado, null, null)` com faces da própria peça (síncrona, nova) cria o `CopySurface` — 2 faces e as 19 do corpo. `object[]` = `DISP_E_TYPEMISMATCH`; n diferente da lista = `E_INVALIDARG`. Não serve para inter-part |
| Offset (spark gap, encolhe) | 📖 | `Constructions.OffsetSurfaces.Add(Side, distance, FaceSet, Boundary)` — depende da cópia primeiro | dump/introspecção |
| Stitch em sólido | 📖 | `Constructions.StitchSurfaces.Add(n, SurfaceArray, Heal, Tolerance)` | introspecção |

### 2.7. Cor, save, relatório

| Capacidade | Status | API real | Evidência |
|---|---|---|---|
| Escrever cor de face | 🟡 | `FaceStyle.SetDiffuse(r,g,b)` (0..1) + `Body.SetFacesStyle`; `AssemblyDocument.FaceStyles` | lado da escrita conhecido, não exercitado no fluxo |
| Salvar `.par` nativo | 📖 | `Document.SaveAs(path)` (entrega é sempre `.par`) | domínio |
| **Relatório de coordenadas de queima** | ✅ | reusa `GetTransform` + bbox por detalhe; grava `.txt`+`.csv` | Log 21/024; **Ferramenta 1 pronta** |
| **Spec-sheet por eletrodo** | ✅ | reusa `PlanFromAssemblyDocument` (Ra/pegada/blank/offset por Ra/fixação); grava `.txt`+`.csv` (1 linha/passe) | **Ferramenta 2 validada (Log 30)** |

### 2.8. União de superfície→sólido, GAP editável, variáveis (2026-07-20/21)

| Capacidade | Status | API real | Evidência |
|---|---|---|---|
| Unir superfície ao sólido do bloco | ✅ **validado pelo botão em 2026-09-21** | `Model.Attach(1, Body[] by-ref, bAdd=true, fpcSide=2)` → void. O array é o **`Body` da superfície** (`surf.Faces[1].Item(1).Body` — os features de superfície não têm `.Body`), não o feature: com `StitchSurface[]` deu E_FAIL nos 2 lados, com o `Body[]` da mesma superfície anexou de 1ª. Anexar a superfície que o usuário preparou (a última `StitchSurface`), NUNCA uma `CopySurface` das faces dela (a cópia deita em cima da original → E_FAIL). Rim exatamente na face do bloco basta | EE03 (20→37 faces), Teste.par (14→27) |
| Estender superfície | 🟡 API achada, chamada não funciona | `ExtendSurfaces` mora em **`Constructions.Item(i)`** (ConstructionModel), não em `Constructions` nem no Model (DISP_E_UNKNOWNNAME). `AddEx(n, Edge[], dist, tipo)` em SÍNCRONO: E_FAIL p/ tudo testado; `Add1` com face-alvo: E_INVALIDARG. **2026-12-08, refeito com `SAFEARRAY(IDispatch)` puro (`DispatchArray`, o que destravou a costura):** `AddEx` natural = E_NOINTERFACE, linear = E_FAIL; `Add(face, n, arestas, dist, 2)` = E_FAIL; `Add1` com alvo = face de baixo do bloco ou corpo do bloco (linear e natural) = E_FAIL. `ValidEdge` lança E_INVALIDARG na maioria das arestas abertas de uma `CopySurface` (só 2–3 de 30 voltam true). Nenhum recurso fica na árvore. Estender continua manual; o "Criar Base" passou a apoiar a faixa no ponto mais baixo do rim (até 0,05 mm) para cobrir degraus pequenos | sondagem 2026-09-21; cópia do EE05 do 15428.100, 2026-12-08 |
| Arestas abertas de uma superfície | ✅ | `Edge` **não tem `Faces`** — `Edge.GetFaces([out] n, [out] Face[])` com placeholder `new Face[0]` by-ref; n=1 aberta, 2 costurada | sondagem 2026-09-21 |
| Unir via booleana **REGISTRADA na árvore** — ❌ **não serve p/ superfície** | ❌ E_NOINTERFACE em TODA rodada com superfície como ferramenta (é booleana entre corpos) | `Model.BooleanFeatures.Add(NumberOfTools:int, Tools:VARIANT tipado, Function:int=3/*seBooleanUnite*/, [opt]PlaneSide) → BooleanFeature`; coleção via `InvokeMember(GetProperty)` (acesso dinâmico dá E_NOINTERFACE) | dump:8736/8743 (`_IBooleanFeaturesAuto.Add`) |
| ⚠️ Falha silenciosa da booleana/GAP | ✅ (achado 2026-07-20) | a chamada pode NÃO lançar e ainda assim a feature voltar com `.Status=igFeatureFailed` — **sempre decodificar `.Status`** antes de aceitar sucesso | log `102744` |
| GAP (offset de faísca) — aplicar | ✅ | `Model.FaceOffsets.AddEx(NumFaces, FacesToBeOffset SAFEARRAY, FaceOffsetType=1, NumOfLiveRules=0, LiveRules, LiveRulesOnOff, BlendRecreation=194, AlongOrReverseVector=20, offsetDistance:double NEGATIVO=encolhe, ToReferenceEntity, ToKeyPoint, DistanceFromKeyPoint=0, AlongOrReverseDirectionToKeyPoint=44)` — só existe em modelagem ORDENADA; `ToReferenceEntity`/`ToKeyPoint` nulos precisam de `new DispatchWrapper(null)` (`null` cru vira `VT_EMPTY` e dá `DISP_E_TYPEMISMATCH`) | log `101852`/`102744` |
| GAP — **editar** um offset já existente | 📖 assinatura confirmada; não exercitado ao vivo | `FaceOffset.Distance` é propriedade `double` get/put comum (metros, negativo=encolhe) — acesso dinâmico direto funciona (`feature.Distance = valor`), sem InvokeMember, já que o objeto vem de uma enumeração normal da coleção | dump:10753-10754 |
| Excluir superfície usada como ferramenta (limpeza pós-união) | 📖 assinatura confirmada; não exercitado ao vivo | `CopySurface.Delete()` / `StitchSurface.Delete()` — sem args, `void`. Geometria já incorporada ao corpo mesclado (consumo síncrono, não é referência paramétrica viva) → seguro excluir depois de confirmar a união | dump:17307/17509 |
| Guardar um valor simples (ex.: Ra) numa peça | 📖 assinatura confirmada; não exercitado ao vivo | `Document.Variables.Add(Name:BSTR, Formula:BSTR, [opt]UnitsType, [out]Variable)` (o `[out]` final vira retorno em late binding, igual `HoleDataCollection.Add`). **Ler/escrever por `Variable.Formula` (string), NUNCA `Variable.Value` (double)** — Value é escalado pela unidade (armadilha p/ valor que não é uma dimensão CAD de verdade) | dump:28018 (`_IVariablesAuto.Add`), 27943-27944 (`Formula`) |
| **Seleção de FACE de uma OCORRÊNCIA, direto na montagem, sem entrar em contexto** | ✅ (2026-07-21, log `101106`) | `AssemblyDocument.SelectSet.Item(i)` devolve um objeto EMBRULHO, não a `Face` crua — tem `.Object` (a `Face` de verdade: Area/Body/Edges/GetRange/Vertices) e `.ImmediateParent` (a `Occurrence` dona: Name/OccurrenceDocument/PartFileName/GetTransform), além de `.GetMatrix`/`.GetOccurrencesInPath`/`.Style`/`.Type`. Desembrulhar via `.Object` antes de chamar `GetRange`/`TryGetRangeMm` — sem isso toda leitura de geometria falha (`DISP_E_UNKNOWNNAME`) mesmo com `SelectSet.Count` correto. `.ImmediateParent` é um atalho direto pra ocorrência dona (mais confiável que casar por nome de documento). | log `101106`, SPY ao vivo |
| **Pintar face — o que falhava no botão (2026-09-21)** | ✅ validado pelo botão | A seleção traz quase sempre 1 item que não é Face; pegar o corpo de `faces[0]` cru derrubava tudo. Filtrar só faces (desembrulhar `.Object`), agrupar por corpo (1 `SetFacesStyle` por corpo — corpos misturados = E_FAIL), conferir `Face.Style.StyleName` de volta. `FaceStyle` não tem `Name`, é `StyleName`; `FaceStyles.Item(nome)` inexistente = 0x80040B50. A cor sobrevive ao `FaceOffsets.AddEx` | peça de teste + botão |
| **Pintar face SEM override próprio (a maioria)** | ✅ causa raiz achada (2026-07-21, log `101106`) | Escrever direto em `Face.Style.Diffuse{Red,Green,Blue}` só funciona se `Face.Style` já não for `null` — na maioria das faces de queima é `null` (sem override PRÓPRIO), e escrever num `Style` nulo falha SILENCIOSAMENTE (sem exceção visível pro chamador). O comando real que CRIA o override: `Body.SetFacesStyle(NumberOfFaces:int, FacesArray:SAFEARRAY(IDispatch), Style:FaceStyle) → HRESULT` (interface `_IDMDBody`); o `FaceStyle` vem de `Document.FaceStyles.Add(Name:BSTR, Parent:BSTR) → FaceStyle` (ou `.Item(Name)` se já existir) — `FaceStyle.DiffuseRed/Green/Blue` são `float` get/put. | dump:30800 (`SetFacesStyle`), 30022 (`FaceStyles.Add`), 28795-28800 (`FaceStyle.Diffuse*`) |

---

## 3. Edição in-place — entendimento **corrigido** (2026-07-08)

> ⚠️ **Isto corrige** o que dizem [`COM_INTEGRATION.md`](./COM_INTEGRATION.md) e o briefing
> do Kimi ("`Occurrence.Activate = true` entra em edição in-place"). Aquela afirmação é
> **provavelmente falsa** e nunca foi verificada com o sinal certo.

**O que sabemos (dump + log 027):**

- `Occurrence.Activate` é uma **propriedade booleana** (`put Activate(bool)` — dump:6888).
  Na semântica do SE isso é o flag de **carregar/ativar a ocorrência** (gestão de montagem
  grande), **não** necessariamente "editar a peça in-place".
- Durante a "cópia", `Application.ActiveDocument` continuava sendo a **montagem** (`Type=3`,
  log 027:80). **Isso não é prova de falha**: ao editar uma peça in-place, a janela
  hospedeira continua sendo o `.asm`. É um proxy fraco.
- Os sinais **autoritativos** existem no dump e **nunca foram lidos**:
  - `AssemblyDocument.ModelingInAssembly -> bool` (dump:7408)
  - `AssemblyDocument.InPlaceActivated -> bool` (dump:7225)
  - relacionados: `EditAssembly()` (dump:7410), `EditAssemblyWithOptions(...)` (dump:7411)

**✅ VEREDITO (Log 29, 2026-07-08): `Occurrence.Activate=true` NÃO entra em edição in-place.**
`InterPartCopier.LogInPlaceState` logou, durante a cópia, **`ModelingInAssembly=False,
InPlaceActivated=False`** (log 029:81) mesmo com a ocorrência do eletrodo "criada in-place"
e `Activate=true`. Confirmado: `Activate` é só **carregar/ativar a ocorrência**; o
`EditInPlaceScope` **não** coloca a peça em edição in-place. **Este é o motivo do E_FAIL do
`CopySurfaces.Add`**: a cópia inter-part roda fora do modo de modelagem-em-montagem.

Consequência: falta a API/gesto que realmente faz `ModelingInAssembly=True`. Candidatos
**não** validados: comando nativo "Editar in-place" via `Application.StartCommand` +
`SelectSet` (interativo); ativar o `OccurrenceDocument` do eletrodo como janela de edição.
`AssemblyDocument.EditAssembly`/`EditAssemblyWithOptions` editam a **montagem**, não a peça.

**✅ ROTA ACHADA (2026-11-30, SE 2023 223.00.13.05, pela ponte, peça de teste vazia):** o gesto é um
**comando**, não um método. Selecionar a ocorrência (`se_selecionar` / `SelectSet.Add`) e
`Application.StartCommand(57872)` = `AssemblyEditActivateembeddedorlinkedobject` → o ativo vira a
peça com `InPlaceActivated = True` (título "B6_alvo.par … em B6_teste.asm"). Sair:
`StartCommand(40013)` = `PartFileCloseandReturn`. Descoberto gravando
`ISEApplicationEvents.BeforeCommandRun`/`AfterCommandRun` (fora do processo, com bomba de mensagens)
enquanto o Carlos clicava "Editar": entrar = 57872; sair = 45000 (seleção) → 40552 (fora do typelib) →
40013. **Testado em seguida (mesmo dia):** com a peça-alvo de verdade em contexto, o `CopySurfaces.Add`
inter-part (§4) continua dando **E_FAIL** — `Face[]` tipado das 6 faces de `PartDocument.Models.Item(1).Body` de outra
ocorrência; `Occurrence.Body` também dá E_FAIL; nada criado. Estar em contexto NÃO era o que faltava; a rota
continua sendo a do arquivo (`CopyConstructions.Add`, `docs/INTER-PART.md` §8). Nesse estado `Documents` só
lista a montagem; a peça vem de `ActiveDocument`.

Arquivo afetado: [`EditInPlaceScope.cs`](../src/AutoEDM.Core/Assembly/EditInPlaceScope.cs)
(o comentário das linhas 11-14 está incorreto).

---

## 4. Inter-Part Copy — o beco documentado (⛔ BLOQUEADO)

Objetivo: copiar **associativamente** as faces de queima da cavidade para o eletrodo,
com o eletrodo editado em contexto. ~10 runs; tudo abaixo é reprodutível.

**Fato firme:** `CopySurfaces.Add` **aceita** o tipo certo (`Face[]` tipado →
`SAFEARRAY(IDispatch)`; `object[]` dava `DISP_E_TYPEMISMATCH`), mas **falha na operação
com E_FAIL**. Assinatura real (introspecção, Log 17):
`CopySurfaces.Add(NumberOfFaces: int, FaceArray: SAFEARRAY(IDispatch)*, [opt]InternalBoundary, [opt]ExternalBoundary) -> CopySurface*`.

### 4.1. O que já falhou

| # | Tentativa | Resultado | Run |
|---|---|---|---|
| 1 | Peça standalone (`AddByFilename`+`SaveAs`) + `CopySurfaces.Add` | **E_FAIL** — peça não está em contexto | Log 18 |
| 2 | Ligar opção global Inter-Part (253/254 = True) | opção **confirmada True/True**, mas E_FAIL persiste → não era a opção | Log 24 |
| 3 | Peça in-place via `AddByTemplate` + `CopySurfaces.Add(Face[])` | cria peça in-place OK; cópia **E_FAIL** | Log 22; log 027:82-84 |
| 4 | `CopySurfaces.Add(1 face)` e `(todas)` | **E_FAIL** nas duas | log 027:81-84 |
| 5 | `InterpartConstructions.Add(occ / doc / body)` via InvokeMember | **E_NOINTERFACE** (0x80004002) | Log 25 |
| 6 | `InterpartConstructions.Add2(eletrodo, occ / doc)` | **E_FAIL** | Log 25 |
| 7 | `CreateReference(occ, face)` → consumidores | `CreateReference` **OK** (retorna `__ComObject`); mas `CopySurfaces.Add(ref)`=`DISP_E_TYPEMISMATCH`, `IPC.Add(ref)`=`E_UNEXPECTED`, `Add2(eletrodo, ref)`=`E_FAIL` | Log 26 |
| 8 | `InterpartConstructions.Add2(eletrodo, Face[])` e `Add(Face[])` | **DISP_E_TYPEMISMATCH** | log 027:85-88 |

**Conclusões firmes:** (a) `CopySurfaces` quer `Face` mesmo (rejeita `Reference`), mas
não copia entre peças → é **intra-peça**. (b) `InterpartConstructions` não aceita
occ/doc/body/face/`Reference` como `AsmSource` testados até aqui. (c) A opção global e o
tipo do array **não** são a causa.

### 4.2. Fatos do dump relevantes

- `CopySurfaces` e `InterpartConstructions` **NÃO estão no dump** (parcial — o walk de
  tipos crasha antes de terminar a lib Assembly). As assinaturas vieram de **introspecção
  ao vivo**. Não conclua a partir da ausência.
- O que **está** no dump: `AssemblyDocument.CreateReference(Occurrence, Entity: VARIANT) -> IDispatch`
  (dump:7252), `CreateReference2(Object, Entity) -> IDispatch` (dump:7339),
  `Occurrence.CreateTopologyReference(ReferenceKey: SAFEARRAY(byte)) -> TopologyReference`
  (dump:7444), `Face.GetReferenceKey`.

### 4.3. Caminhos ainda abertos (🟡, ordenados por custo/promessa)

1. ~~**Diagnóstico in-place** (§3)~~ ✅ **FEITO (Log 29): `ModelingInAssembly=False`** — o
   problema É o contexto: nunca entramos em edição in-place. Falta o gesto que faz
   `ModelingInAssembly=True` (ver §3). As tentativas 2–4 abaixo só valem depois disso.
2. **TopologyReference** (🟡, intocado): `Face.GetReferenceKey(out key)` na cavidade
   → `Occurrence.CreateTopologyReference(key)` no contexto do eletrodo. É a API dedicada de
   referência de topologia in-context. **Esta é a alternativa mais promissora ao Inter-Part Copy.**
3. **Comando nativo do SE**: `AssemblyDocument.SelectSet` + `Application.StartCommand`.
   Ressalva: `StartCommand` é **interativo/assíncrono** — difícil dirigir 100% headless;
   tende ao fluxo **semi-automático**.
4. **Semi-automático (bridge pragmático)**: o desenhista faz o Inter-Part Copy no clique
   nativo; a ferramenta faz offset/blank/fixação/recolor/save. Desbloqueia o resto do
   pipeline sem resolver o nó COM.
5. **Rosca M6 via `Model.Threads.Add`** (🟡, descoberto Log 047): assinatura
   `Add(HoleData: IDispatch, NumberOfCylinders: int, CylinderArray: VARIANT, CylinderEndArray: VARIANT, ...)`
   pode renderizar rosca separadamente, sem depender do `igTappedHole` que corrompe o proxy.

> **Decisão registrada (Carlos):** após a última tentativa via COM, **pivotar** para
> outras ferramentas independentes do blocker (destacar faces, spec-sheet, checagem de
> raio, export da lista). Não ficar preso no nó.

---

## 5. Tabela mestra: erro → causa → correção

| Sintoma | Causa | Correção |
|---|---|---|
| `RuntimeBinder: não contém 'ToList'/'X'` | LINQ/membro em resultado `dynamic` COM, ou objeto errado (peça vs. montagem) | tipar a variável antes; `(object)` p/ ligação estática; conferir o objeto |
| `RPC_E_CALL_REJECTED` / `RPC_E_SERVERCALL_RETRYLATER` | SE ocupado/modal | `OleMessageFilter.Register()` (retry nos dois) |
| `[out]` volta vazio (ex.: `GetRange`) | by-ref não marcado no late binding | `new double[0]` + `ParameterModifier` by-ref + `InvariantCulture` |
| `DISP_E_TYPEMISMATCH` (0x80020005) | VARIANT errado — `object[]` onde quer `SAFEARRAY(IDispatch)`, ou placeholder `[out]` errado | array **tipado** (`Face[]`); ou placeholder `[out]` correto |
| `DISP_E_PARAMNOTOPTIONAL` (0x8002000F) | param obrigatório omitido (`Type.Missing` recusado) | passar `null` no objeto obrigatório; conferir aridade no dump |
| `E_FAIL` (0x80004005) no `CopySurfaces.Add` | operação inválida no contexto (ver §4) — **não** é tipo nem opção global | investigar in-place real (§3) / mudar de API |
| `E_NOINTERFACE` (0x80004002) | objeto não expõe a interface que o método quer (ex.: `IPC.Add(occ)`) | passar o tipo certo de `AsmSource` (provável `Reference`/topology) |
| `0x80010114` ("O objeto solicitado não existe") | proxy COM corrompido após falha anterior (ex.: `igTappedHole` E_FAIL) | abortar operação após falha crítica; não reutilizar coleção COM envenenada; usar furo simples como fallback |
| `InvalidCastException` no `IPC.Add(occ)` | binder dinâmico não coage o COM | chamar via **`InvokeMember`** (marshaling robusto) |
| `cParams=0` num método real | é **coleção-propriedade** | `.Add(...)` na coleção |
| Enum errado entre versões | valores são por versão | ler o valor **no dump** desta versão |
| `RPC_E_SERVERFAULT` (0x80010105) em `doc.Properties.Item(...)`, de fora do processo; o Windows registra APPCRASH do Edge.exe em `FWKAUTO.DLL+0x7dc57` (0xc0000005), mas o SE continua aberto | `PropertySets.Item` com índice 0 ou com conjunto que o documento não tem desreferencia nulo em vez de devolver erro (visto em doc recém-criado do template e em `OccurrenceDocument`). Evidência: 3 dumps, 2026-10-19/10-27/11-13, RTTI `CDPropertySets::IPropertySetsAutoImp` | `Count` e laço 1..Count comparando `Name`; nunca `Item(0)`; depois do erro, salvar e reiniciar o SE |
| `AccessViolation` no dump tipado | walk de ITypeInfo crasha na lib Assembly | dump grava **parcial** via StreamWriter AutoFlush; não é bug do fluxo |

---

## 6. Limites conhecidos (o que HOJE não dá / não sabemos)

- ⛔ **Inter-Part Copy via COM** — sem caminho validado (§4). Plano B = semi-automático ou `CreateTopologyReference`.
- ❌ **`Occurrence.Activate=true` NÃO entra em edição in-place** — confirmado Log 29
  (`ModelingInAssembly=False`). Falta a API real de in-place; sem ela o Inter-Part não roda (§3).
- ✅ **Bloco + furos simples via sketch+extrude** — caminho funcional (Log 045).
- ❌ **Furo roscado (`igTappedHole=37`) no síncrono** — `E_FAIL` seguido de `0x80010114`. Fallback: furo simples Ø5 + rosca manual futura via `Model.Threads.Add`.
- ❌ **Box via `AddBoxByTwoPoints`** — assinatura conhecida, ainda `DISP_E_TYPEMISMATCH`;
  há fallback sketch+extrude. Também usado em `CreateBlankAndHolder` — deve ser substituído.
- 🟡 **Escrever cor de face no fluxo** — API do lado da escrita conhecida, não exercitada.
- 📖 **Offset / Stitch** — assinaturas conhecidas, mas **dependem** da cópia funcionar
  primeiro; não exercitados. Além disso, `ModelingHelpers.AddFaceOffset`/`AddOffsetSurface`
  passam `object[]` onde a API quer `FaceSet`/`IDispatch`.
- ⚠️ **Dump tipado incompleto** — crasha antes de terminar a lib Assembly; por isso
  `CopySurfaces`/`InterpartConstructions` não aparecem nele. Um dump completo é uma
  pendência que ajudaria a fechar §4.

---

## 7. Como consultar o dump (grep primeiro, sempre)

```bash
# assinatura de um método (nome + tipos + direção)
grep -n "AddByTemplate"   src/AutoEDM/bin/Debug/net472/logs/SE_API_dump_*.txt
grep -n "CreateReference" src/AutoEDM/bin/Debug/net472/logs/SE_API_dump_*.txt

# valores de um enum
grep -n "igPartDocument"  src/AutoEDM/bin/Debug/net472/logs/SE_API_dump_*.txt
grep -n "ExtentSide"      src/AutoEDM/bin/Debug/net472/logs/SE_API_dump_*.txt
```

Para uma assinatura só (sem dump inteiro), o código tem
`ComDiagnostics.LogSignatures(obj, "Metodo", …)` — lê nome + params + tipos + direção via
ITypeInfo, ao vivo.

---

## 8. Documentos irmãos

| Doc | Papel |
|---|---|
| [`COM_INTEGRATION.md`](./COM_INTEGRATION.md) | **Setup**: ProgID, registro, TLBs, `.csproj`, STA, OLE filter |
| [`api/`](./api/) + dump | **Catálogo completo** de tipos/assinaturas/constantes |
| [`MAPEAMENTO_INTEGRACAO_COM.md`](./MAPEAMENTO_INTEGRACAO_COM.md) | Mapa por estágio do pipeline (⚠️ seções de in-place e CopySurfaces **superadas** por esta memória — §3/§4) |
| [`solid-edge-com/SKILL.md`](https://github.com/CarlosKeese/solid-edge-skills/blob/main/plugins/solid-edge-com/skills/solid-edge-com/SKILL.md) | Skill com os fatos validados de COM do SE |
| [`README.md`](../README.md) | Direção, verdades do domínio, papéis |

> **Ao divergir:** esta memória (§3/§4) vence os docs mais antigos, porque reflete os logs
> 18–27. Se corrigir algo aqui, deixe o doc antigo apontar para cá em vez de repetir.

## Desenho: chapa dobrada, conjunto soldado, símbolo de solda (SE 2023 v223, 2026-11-12)

| Operação | Status | Evidência |
|---|---|---|
| Criar padrão plano por API: `FlatPatternModels.Add(Models.Item(1))` → `FlatPatterns.Add(aresta, face, vértice, 0)` → `Update()` | ✅ | corpo plano = DXF (502.01, 502.02) |
| Vista planificada `AddSheetMetalView(link, 1, esc, x, y, 2)`; linha de dobra = `DVLine2d.EdgeType 6` com `BendAngle` | ✅ | 502.02, 501.02 |
| Tabela de dobras `DraftBendTables.Add(vista, "", 1, 1)`; `Columns.Item(i).HeaderRowValue` / `Show` | ✅ | idem |
| `AddDistanceBetweenObjects`: o EIXO sai da posição dos cliques; par errado mede valor constante (25 mm) | ⚠️ contornado | regra em `SheetMetalDrawingRules.PickOrder` |
| `RetrieveDimensions()` numa chapa síncrona | ❌ 0 cotas | 502.02 |
| `WeldSymbols.Add(x,y,z)` | ❌ E_FAIL | Desenho de teste 201.00 |
| `WeldSymbols.AddByTerminator(ref, x, y, 0, false)` + `BottomType = 22` + `AddVertex` + `BreakLine` com `WeldSymbols.Style = "ISO (mm)"` antes | ✅ | copiado dos símbolos feitos à mão pelo Carlos (Desenho30) |
| Sem o estilo ISO o corpo do símbolo fica na origem da folha; `SetFreeSpacePoint`/`SetKeyPoint`/`SetVertex`/`Move` não o tiram de lá | ❌ | idem |
| PDF só da folha de trabalho: `SetGlobalParameter(172, 0)` em volta do `SaveCopyAs` | ✅ | 8 desenhos do SaltSpray |
| `ApplyMaterial(doc, "INOX 316")` | ❌ fora do intervalo — a biblioteca Panflight não tem INOX 316; gravar `MechanicalModeling.Material` como texto funciona | 301.01 (2026-11-13) |

## Desenho de torno/CDT: vista de topo, corte A-A e balão (SE 2023, 14862.100, 2026-12-08)

| Operação | Status | Evidência |
|---|---|---|
| `Dimension.Style.TextOrientation = 1` (horizontal): texto deitado com patamar mesmo com a chamada inclinada; `Dimension.Style` é da cota, as outras ficam em 3 (paralelo) | ✅ | Ø dos furos, Desenho17/21 |
| …aplicado ANTES do `SetKeyPoint(3, …)` da ponta, numa chamada para a esquerda o texto fica do lado de dentro (sobre a peça); DEPOIS, fica para fora | ⚠️ ordem importa | Desenho18 × 19 |
| `AddDistanceBetweenObjects` entre dois centros mede ALINHADO (18,028); `MeasurementAxisEx = 3` (Explicit) mede horizontal/vertical, `MeasurementAxisDirection` troca 15 ↔ 10 | ✅ | posição do 2x Ø13 |
| Keypoints de cota de distância com `TrackDistance = 0` leem 0: amostrar em 0,01 e 0,02 e resolver linear | ⚠️ contornado | `PlaceAcross` |
| Corte A-A: `vistaTopo.CuttingPlanes.Add()` → `.Profile.Lines2d.AddBy2Points` (coord. de folha) → `.ViewSide = 2` → `.CreateView(0)` → `.Update()`; depois `SetOrigin`. `SetCaptionPosition(x,y)` move o "SECTION A-A"; `ModelToView` funciona no corte | ✅ | Desenho25–29 |
| Ângulo entre retas quase paralelas (cone interno de 2,5°, vértice a ~180 mm): só 1 das 8 combinações (ordem das retas × `MeasureLineDirection` × `AngleClockwise`) dá o valor com o arco junto do corte; `TrackDistance` resolve linear no y do keypoint 4; `SetKeyPoint(6)` move o texto | ⚠️ procurar a combinação | 14862.100 |
| Símbolo de referência/FCF preso a cota: a chamada sai sempre perpendicular ao elemento; para chamada vertical numa cota de Ø vertical, prender no ponto da linha de chamada (keypoint 0/2) | ✅ | A no Ø52 |
| `CenterMarks.AddByCenter(ref, x, y, 0, true)` põe a marca de centro no arco | ✅ | 8 marcas |
| `Edge.GetEndPoints(double[3], double[3])` ([in,out]): pontas da aresta, em m | ✅ | Z0/Z1 dos chatos |
| `Balloon`: a SE ignora o ponto do `Balloons.Add` e põe o texto junto da ponta; `Move` não faz nada; `SetVertex(1, x, y, 0)` move o texto (bloco de 5 linhas vai de +3 a −16 mm do vértice) | ✅ | Desenho27/28 |
| Cota entre chatos por `AddDistanceBetweenObjects` depende de onde os cliques caem na folha: a vista 5 mm ao lado fez o rasgo 6 medir 44,8; pares extras a 1/4 e 3/4 da reta resolveram | ⚠️ frágil | Desenho26 |

Detalhes e receitas: skill `solid-edge-com`, `references/draft-properties-events.md` (seção *Sheet-metal and welded-assembly drawings*).
