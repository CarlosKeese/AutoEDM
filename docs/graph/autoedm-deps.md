# Grafo de dependências: AutoEDM

249 arquivos, 608 tipos, 2016 dependências entre tipos. Gerado por `csharp-dep-graph` (análise sintática; o grafo interativo está no `.html` ao lado).

## Camadas

```mermaid
flowchart LR
  L0["AddIn<br/>45 tipos<br/>12 tocam COM"]
  L1["GUI debug<br/>2 tipos<br/>2 tocam COM"]
  L2["Servidor MCP<br/>6 tipos"]
  L3["Register<br/>1 tipos<br/>1 tocam COM"]
  L4["WireCam<br/>49 tipos"]
  L5["Core/Com<br/>16 tipos<br/>7 tocam COM"]
  L6["Core/Mcp<br/>19 tipos<br/>2 tocam COM"]
  L7["Core<br/>469 tipos<br/>75 tocam COM"]
  L8["nx<br/>1 tipos"]
  L0 -->|639| L7
  L6 -->|297| L7
  L7 -->|140| L5
  L6 -->|85| L5
  L1 -->|71| L7
  L7 -->|70| L4
  L5 -->|63| L7
  L0 -->|47| L5
  L0 -->|32| L6
  L0 -->|16| L4
  L2 -->|10| L6
  L1 -->|5| L5
  L3 -->|1| L0
  style L0 fill:#4e79a7,color:#fff
  style L1 fill:#f28e2b,color:#fff
  style L2 fill:#59a14f,color:#fff
  style L3 fill:#b07aa1,color:#fff
  style L4 fill:#76b7b2,color:#fff
  style L5 fill:#edc948,color:#fff
  style L6 fill:#9c755f,color:#fff
  style L7 fill:#bab0ac,color:#fff
  style L8 fill:#e15759,color:#fff
```

## Dependências proibidas

Nenhuma.

## Fronteira COM

Tipos fora de Core, Core/Com, Core/Mcp, GUI debug que tocam COM direto:

| Camada | Tipo | Marcadores | Onde |
|---|---|---|---|
| AddIn | `ElectrodeAddIn` | SolidEdgeAddIn, SolidEdgeCommunity, SolidEdgeFramework, SolidEdgeSDK | `src/AutoEDM.AddIn/ElectrodeAddIn.cs:21` |
| AddIn | `ElectrodeRibbon` | SolidEdgeConnector, dynamic | `src/AutoEDM.AddIn/ElectrodeRibbon.cs:439` |
| AddIn | `McpBridgeHost` | Marshal | `src/AutoEDM.AddIn/McpBridgeHost.cs:65` |
| AddIn | `BlockOverSurfacesForm` | dynamic | `src/AutoEDM.AddIn/UI/BlockOverSurfacesForm.cs:27` |
| AddIn | `CoolingChannelForm` | SolidEdgeConstants, SolidEdgeFramework, dynamic | `src/AutoEDM.AddIn/UI/CoolingChannelForm.cs:28` |
| AddIn | `EjectorReliefForm` | SolidEdgeConstants, SolidEdgeFramework, dynamic | `src/AutoEDM.AddIn/UI/EjectorReliefForm.cs:25` |
| AddIn | `FacePickForm` | SolidEdgeConstants, SolidEdgeFramework, dynamic | `src/AutoEDM.AddIn/UI/FacePickForm.cs:68` |
| AddIn | `ORingGrooveForm` | SolidEdgeConstants, SolidEdgeFramework, dynamic | `src/AutoEDM.AddIn/UI/ORingGrooveForm.cs:70` |
| AddIn | `OccurrenceHighlight` | dynamic | `src/AutoEDM.AddIn/UI/OccurrenceHighlight.cs:37` |
| AddIn | `PreviewFeatures` | dynamic | `src/AutoEDM.AddIn/UI/PreviewFeatures.cs:24` |
| AddIn | `SePicker` | Marshal, SolidEdgeFramework | `src/AutoEDM.AddIn/UI/SePicker.cs:72` |
| AddIn | `TurnedZeroFaceForm` | dynamic | `src/AutoEDM.AddIn/UI/TurnedZeroFaceForm.cs:93` |
| Register | `Program` | SolidEdgeSDK | `src/AutoEDM.Register/Program.cs:142` |

## Ciclos

- Entre camadas: Core ↔ Core/Com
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
