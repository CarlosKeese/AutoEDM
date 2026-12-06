# Grafo de dependências: AutoEDM

249 arquivos, 608 tipos, 2016 dependências entre tipos. Gerado por `csharp-dep-graph` (análise sintática; o grafo interativo está no `.html` ao lado).

## Camadas

```mermaid
flowchart LR
  L0["AddIn/Entrada<br/>1 tipos<br/>1 tocam COM"]
  L1["AddIn<br/>44 tipos<br/>10 tocam COM"]
  L2["GUI debug<br/>2 tipos<br/>2 tocam COM"]
  L3["Servidor MCP<br/>6 tipos"]
  L4["Register<br/>1 tipos<br/>1 tocam COM"]
  L5["WireCam<br/>49 tipos"]
  L6["Core/Com<br/>16 tipos<br/>7 tocam COM"]
  L7["Core/Mcp<br/>19 tipos<br/>2 tocam COM"]
  L8["Diagnostics<br/>3 tipos"]
  L9["Core<br/>466 tipos<br/>75 tocam COM"]
  L10["nx<br/>1 tipos"]
  L9 -->|1138| L8
  L1 -->|498| L9
  L7 -->|252| L9
  L9 -->|140| L6
  L1 -->|134| L8
  L7 -->|85| L6
  L9 -->|70| L5
  L6 -->|63| L8
  L1 -->|47| L6
  L7 -->|45| L8
  L2 -->|45| L8
  L1 -->|32| L7
  L2 -->|26| L9
  L1 -->|22| L0
  L1 -->|16| L5
  L3 -->|10| L7
  L0 -->|6| L8
  L2 -->|5| L6
  L0 -->|5| L1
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
| AddIn | `ElectrodeRibbon` | SolidEdgeConnector, dynamic | `src/AutoEDM.AddIn/ElectrodeRibbon.cs:439` |
| AddIn | `BlockOverSurfacesForm` | dynamic | `src/AutoEDM.AddIn/UI/BlockOverSurfacesForm.cs:27` |
| AddIn | `CoolingChannelForm` | SolidEdgeConstants, SolidEdgeFramework, dynamic | `src/AutoEDM.AddIn/UI/CoolingChannelForm.cs:28` |
| AddIn | `EjectorReliefForm` | SolidEdgeConstants, SolidEdgeFramework, dynamic | `src/AutoEDM.AddIn/UI/EjectorReliefForm.cs:25` |
| AddIn | `FacePickForm` | SolidEdgeConstants, SolidEdgeFramework, dynamic | `src/AutoEDM.AddIn/UI/FacePickForm.cs:68` |
| AddIn | `ORingGrooveForm` | SolidEdgeConstants, SolidEdgeFramework, dynamic | `src/AutoEDM.AddIn/UI/ORingGrooveForm.cs:70` |
| AddIn | `OccurrenceHighlight` | dynamic | `src/AutoEDM.AddIn/UI/OccurrenceHighlight.cs:37` |
| AddIn | `PreviewFeatures` | dynamic | `src/AutoEDM.AddIn/UI/PreviewFeatures.cs:24` |
| AddIn | `SePicker` | Marshal, SolidEdgeFramework | `src/AutoEDM.AddIn/UI/SePicker.cs:72` |
| AddIn | `TurnedZeroFaceForm` | dynamic | `src/AutoEDM.AddIn/UI/TurnedZeroFaceForm.cs:93` |

## Ciclos

- Entre camadas: AddIn ↔ AddIn/Entrada
- 6 tipos: ElectrodeAddIn, ElectrodeRibbon, McpBridgeHost, CoolingChannelForm, EjectorReliefForm, FacePickForm
- 3 tipos: OpenEdgeAnalysis, OpenEdgeLoop, OpenEdgeLoops
- 3 tipos: MoldBaseContent, MoldBasePlan, MoldBasePlanner
- 3 tipos: ArcCurve, FreeCurve, PlaneCurve
- 2 tipos: ComLifetime, ScopedCom
- 2 tipos: FaceRec, RegionFinder
- 2 tipos: SmartElectrode, SmartElectrodePlanner
- 2 tipos: TurnedDrawingBuilder, TurnedZeroFace
- 2 tipos: MeshToSolidPlan, MeshToSolidPlanner
- 2 tipos: McpDispatcher, ProgressTicker
