# Grafo de dependências: AutoEDM

269 arquivos, 656 tipos, 2198 dependências entre tipos. Gerado por `csharp-dep-graph` (análise sintática; o grafo interativo está no `.html` ao lado).

## Camadas

```mermaid
flowchart LR
  L0["AddIn/Entrada<br/>1 tipos<br/>1 tocam COM"]
  L1["AddIn<br/>46 tipos<br/>1 tocam COM"]
  L2["GUI debug<br/>2 tipos<br/>2 tocam COM"]
  L3["Servidor MCP<br/>6 tipos"]
  L4["Register<br/>1 tipos<br/>1 tocam COM"]
  L5["WireCam<br/>49 tipos"]
  L6["Core/Com<br/>16 tipos<br/>7 tocam COM"]
  L7["Core/Mcp<br/>21 tipos<br/>2 tocam COM"]
  L8["Diagnostics<br/>3 tipos"]
  L9["Core<br/>510 tipos<br/>84 tocam COM"]
  L10["nx<br/>1 tipos"]
  L9 -->|1196| L8
  L1 -->|621| L9
  L7 -->|270| L9
  L9 -->|151| L6
  L1 -->|120| L8
  L7 -->|90| L6
  L9 -->|70| L5
  L6 -->|63| L8
  L1 -->|48| L6
  L7 -->|45| L8
  L2 -->|45| L8
  L1 -->|32| L7
  L2 -->|26| L9
  L1 -->|16| L5
  L3 -->|10| L7
  L0 -->|9| L1
  L0 -->|6| L8
  L2 -->|5| L6
  L4 -->|1| L0
  L0 -->|1| L9
  style L0 fill:#4e79a7,color:#fff
  style L1 fill:#f28e2b,color:#fff
  style L2 fill:#59a14f,color:#fff
  style L3 fill:#b07aa1,color:#fff
  style L4 fill:#76b7b2,color:#fff
  style L5 fill:#edc948,color:#fff
  style L6 fill:#9c755f,color:#fff
  style L7 fill:#bab0ac,color:#fff
  style L8 fill:#e15759,color:#fff
  style L9 fill:#ff9da7,color:#fff
  style L10 fill:#4e79a7,color:#fff
```

## Dependências proibidas

Nenhuma.

## Fronteira COM

Tipos fora de Core, Core/Com, Core/Mcp, Diagnostics, GUI debug, AddIn/Entrada, Register que tocam COM direto:

| Camada | Tipo | Marcadores | Onde |
|---|---|---|---|
| AddIn | `ElectrodeRibbon` | SolidEdgeConnector, dynamic | `src/AutoEDM.AddIn/ElectrodeRibbon.cs:444` |

## Ciclos

- 9 tipos: PlateCncDxfExporter, PlateDrawingBuilder, PlateDrawingRules, SheetMetalDrawingBuilder, DimWriter, SheetMetalDrawingRules, TurnedDrawingBuilder, DimensionWriter, TurnedZeroFace
- 3 tipos: OpenEdgeAnalysis, OpenEdgeLoop, OpenEdgeLoops
- 3 tipos: MoldBaseContent, MoldBasePlan, MoldBasePlanner
- 3 tipos: ArcCurve, FreeCurve, PlaneCurve
- 2 tipos: ComLifetime, ScopedCom
- 2 tipos: FaceRec, RegionFinder
- 2 tipos: SmartElectrode, SmartElectrodePlanner
- 2 tipos: AutoEdmConfig, ToolroomPaths
- 2 tipos: MeshToSolidPlan, MeshToSolidPlanner
- 2 tipos: McpDispatcher, ProgressTicker
