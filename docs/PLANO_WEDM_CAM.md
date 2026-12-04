# Plano: CAM de erosão a fio (CUT 20) no Solid Edge

Criado em 2026-12-01. Objetivo: gerar o programa ISO da **GF CUT 20** e simular o corte a partir do SE,
substituindo o Pitágoras no fluxo comum. Este documento é a especificação para quem construir.

## 1. Decisões (Carlos, 2026-12-01)

- O **núcleo de CAM fica sem COM** e sem SE: geometria → caminho → pós → leitura do ISO de volta. Testável só com testes unitários.
- A ligação com o SE (ler os perfis, botões, simulação, ferramentas MCP) fica **no AutoEDM**, no grupo WEDM. Não há add-in
  nem servidor MCP separados: a ponte é o pipe do próprio add-in.
- O **pós é dado, não código**: um perfil JSON da máquina. O AutoEDM é público (MIT); programas de cliente e números de
  tecnologia ficam fora do git.
- **Testes de ouro** contra programas do Pitágoras: a mesma geometria tem que gerar um programa equivalente.
- Primeira versão: contorno fechado, 2 eixos e cônico com o mesmo tipo de elemento em cima e embaixo. Topo com forma
  diferente da base (sincronização) e várias figuras por programa ficam para depois.

## 2. O formato, lido da amostra `15335.109_wedm.cut01.ISO`

Amostra: furo cônico com Ø4 no plano principal (Z 0) e Ø7,67 a 70 mm (1,5° por lado), 3 passadas, ponte na 1ª.
Gerada e pós-processada no Pitágoras em 01/12/2026. **Fatos** são o que está no arquivo; **hipóteses** precisam de
confirmação (seção 6) antes de virar regra.

### Fatos
- Texto Windows-1252 (o "ç" de "Peça"), linhas CRLF, cada linha termina em `" ;"` (espaço + ponto e vírgula), comentários
  também (`( ... );`).
- Cabeçalho: `H000=0.;` … `H006=0.;` (7 registradores zerados), depois comentários com nome do programa, caminho do `.PTG`,
  data/hora, `Altura do Plano Principal` e `Altura da Peça`. As alturas **só aparecem em comentário**: o programa não leva Z.
- Blocos numerados `N0001`… com 4 dígitos, de 1 em 1. `G21 G90` (mm, absoluto) e `G92 X0. Y0. U0. V0.` (origem no ponto
  de partida).
- **Dois planos por bloco, separados por `:`**: à esquerda o contorno do plano principal (base), à direita o do plano de
  cima, os dois em **coordenadas absolutas X/Y** (não há U/V incremental). Cada lado repete o G (`G02 … : G02 …`).
  Os dois contornos têm **o mesmo número de elementos**, casados um a um.
- Números: até 4 casas, sem zeros à direita, inteiro com ponto (`X0.`, `J-2.`). Arcos `G02/G03` com `I J` incrementais
  ao ponto inicial.
- Estrutura de uma usinagem (`N0003 ( USINAGEM 0002 )`):
  1. `G61` uma vez no começo da usinagem e `G60` no fim do programa.
  2. Passada 1: `C096`, `G42 H001`, reta de entrada, arco de entrada, `C001`, contorno até a ponte, `M00`, `C001`,
     resto da ponte, arco de saída, `C097`, `G40`, `G01 X0. Y0.` (volta ao ponto de partida).
  3. Passadas 2 e 3: `C002`/`C003` com `G42 H002`/`H003`, contorno inteiro, sem ponte nem `M00`, sem `C096`/`C097`.
  4. Fim: `G60`, `M50`, `M02`.
- Geometria medida (script de conferência, 01/12):
  - Partida no centro do furo (0,0). **Entrada = reta tangente + arco R0,5 tangente ao contorno**, nos dois planos
    (centro do arco em R−0,5 no eixo +Y; reta de √(1,5² − 0,5²) = 1,4142 na base). Entrada no ponto a 90° (topo do círculo).
  - Contorno em G02 (horário) com G42: a compensação fica para dentro do furo, como deve ser num furo.
  - **Ponte = 1,000 mm de arco no plano de cima** (o maior); na base sai o mesmo ângulo (14,94°, 0,52 mm).
  - Saída = arco R0,5 espelhado da entrada, terminando em (0,4714; 1,3333).

- **Fluxo do Carlos (02/12):** montagem `<peça>_WEDM.asm` em `02 - PROCESSO\<peça>\WEDM\` com a peça já posicionada
  como vai na máquina e uma peça de corte por programa, `<peça>_WEDM.CUTnn.par`, com uma superfície de construção (a
  parede prolongada) de Z0 (plano principal) até o plano de cima (Z70 na 15335.109). As bordas da superfície SÃO os
  planos: o AutoEDM não vira peça nem prolonga parede.

### Mais amostras (02/12, pasta `02 - PROCESSO` do MD-15335)
O Pitágoras grava, por programa, `.cnc` (= o ISO), `.rel` (relatório de usinagem, texto) e o projeto binário `.ptg`/`.seq`.
Os `.rel` dão o tipo de cada usinagem: **Dois perfis** (15335.109), **Paralela (2D)** matriz (15335.201, 1 furo; 15335.203,
30 furos) e **Perfil aberto** (os "corte pino" e 15335.204–210/305). Nenhum **Punção**. Matriz = compensação Direita + Horário
em todos. Fatos do 2D:
- Um plano só (sem `:`), sem `G61`/`G60`, sem as alturas no cabeçalho.
- `G92 X0. Y0. U0. V0.` é a origem da **peça**; coordenadas absolutas. Cada figura: separador, `M50`, `G00 X Y` (com `G40` só
  na 1ª), `M60`, separador, `( FURO X.x Y.y )`, `G92 X Y`, passadas. Fim: `M50`, `M02`.
- Furo no centro do círculo, entrada a 0°, círculo em quartos (os elementos do CAD), ponte de 1 mm, 2 passadas.
- A ordem das 30 figuras é a do usuário no Pitágoras (nem a do CAD nem a do vizinho mais próximo).
- **15405.203** (programa do operador, 04/12): matriz 2D R6,7575 com o furo **na origem**: sem `M50`/`G00`/`M60`, só
  `( FURO X0.0 Y0.0 )` depois do separador. A 15335.109, sem furo definido no Pitágoras, tinha `( USINAGEM 0002 )`.
  O AutoEDM sempre escreve `FURO` (golden `furo_2d_na_origem.ISO`, igual). Ainda **não há amostra de macho**.
- **15335.211 cut01** (Pitágoras, 04/12; o "corte externo" do Carlos): **Perfil Aberto**, não punção. O pino é cortado a
  partir da borda da chapa: a linha y = −62 (−6,5 a 6,5) **não é cortada**. `M50`, `G40 G00 X8.5 Y-62.` (2 mm além da ponta,
  no prolongamento do 1º elemento), `M60`, `( USINAGEM 0001 )`, `G92`, `C096`, `G42 H000`, reta até a ponta, `C001`,
  `G42 H001`, perfil em sentido **anti-horário** (a área fechada pelo perfil + a corda fica à esquerda; G42 põe o fio fora),
  `C097`, `G40 H000`, reta 2 mm além da outra ponta, `M50 M02`. **1 passada, sem ponte nem M00.**
- **15335.211 cut02**: 9 perfis abertos num programa; 8 cortes curtos entrando pela borda de cima (y = 1,01), alternando
  Esquerda/Direita, 2 passadas; o 9º corta o pino em y = −62 (1 passada). Ainda não lido bloco a bloco.

### Hipóteses (não implementar como regra sem resposta)
- `G61`/`G60`: liga/desliga o modo de dois planos (cônico).
- `C0nn`: número do regime de corte da tecnologia da máquina; `C096`/`C097` são regimes especiais da entrada/saída da 1ª passada.
- `H00n`: offset da passada n, preenchido na máquina (por isso sai zerado).
- `M50`: corta o fio no fim. `M00`: parada para o operador prender o miolo antes de cortar a ponte.
- O comprimento da ponte é parâmetro do Pitágoras medido no plano maior.

## 3. Arquitetura

```
src/AutoEDM.WireCam/        (novo; net472 + net8.0-windows e C# 7.3 como o Core; sem COM, sem referência ao Core)
  Geometry/   Line2, Arc2 (sentido), Contour (fechado/aberto), TwoPlaneContour (base + topo casados)
  Fitting/    B-spline → arcos e retas (biarco) com tolerância (padrão 0,001 mm)
  Toolpath/   WirePath: partida, entrada/saída, ponte, passadas (H, C), paradas
  Post/       PostProfile (JSON) + IsoWriter
  Iso/        IsoReader: ISO → WirePath (simulação e comparação com os programas de ouro)
src/AutoEDM.Core/Wedm/      (existente) + extração: WireCurve dos níveis Z mín/máx → TwoPlaneContour
src/AutoEDM.AddIn/          botões do grupo WEDM + janela de simulação
src/AutoEDM.Mcp + Core/Mcp  ferramentas ao lado dos handlers
tests/AutoEDM.Core.Tests/Wedm/   testes do WireCam e de ouro
```

- **Perfil da máquina:** modelo versionado `cut20.default.json` só com o formato observado (prefixos, casas, separador `:`,
  códigos das passadas, entrada R0,5, ponte 1,0).
- **Regras da extração (F3, hipóteses até a pergunta 4):** base e topo no mesmo sentido (horário = furo), casados pela
  rotação que aproxima os inícios; reta só com reta e arco só com arco no mesmo sentido; curva livre casa com qualquer
  uma e é ajustada junto com o par (o topo acompanha a base pelo ponto mais próximo, que é a normal numa parede de ângulo
  constante). Entrada: círculo a 90°; contorno com retas, no meio da reta mais longa; sem retas, no meio do elemento
  mais longo; curva fechada única, no Y máximo. Partida sugerida: centro de área da base, se cair dentro. A cópia real fica em `%LOCALAPPDATA%\AutoEDM\wedm\` ou na pasta de
  padrões, lida como o `config.json`. Nada de número de tecnologia da GF no repositório.
- **Programas de ouro:** os originais ficam numa pasta fora do git (`samples/wedm/`, no `.gitignore`), porque o cabeçalho
  leva o caminho do projeto do cliente. No teste vai uma cópia com nome e caminho trocados
  (`tests/AutoEDM.Core.Tests/Wedm/Golden/`, liberada no `.gitignore` por `!tests/**/*.ISO`).
- **Regras do gerador tiradas da amostra (confirmar com mais amostras):** arco com varredura acima de 180° é dividido
  ao meio (a volta inteira sai em duas meias-voltas); a ponte é medida no plano de contorno mais longo e cortada na
  mesma fração do elemento nos dois planos; todas as passadas mantêm a divisão da ponte, mas só a que tem `Bridge` para
  (`M00` + regime de novo); a 1ª passada entra com `C096`, troca para o regime dela no contorno e sai com `C097`; as
  outras entram direto no próprio regime. O lado (G41/G42) ainda é parâmetro: decidir sozinho entre furo e macho é F6.
- **Leitor estrito:** o que o formato não prevê dá erro com o número da linha. O interpretador avisa (sem parar) os
  códigos que ainda não conhece. Hipóteses que ele assume até o manual confirmar: o G92 X Y vale para os dois planos,
  e um bloco de movimento sem `:` move os dois planos juntos (corte reto).
- **Comparação de ouro:** ler os dois ISO com o `IsoReader` e comparar bloco a bloco com tolerância de 0,0001 mm,
  ignorando data, caminho e nome. A igualdade de texto é bônus, não exigência.

## 4. Fases

| Fase | Entrega | Prova |
|---|---|---|
| F0 | Respostas da seção 6 + mais amostras | Carlos |
| F1 ✅ 01/12 | `IsoReader` + `IsoWriter` + perfil JSON, mais `IsoInterpreter` (movimentos base/topo, conferência de arcos) e `IsoComparer` | A amostra relida e reescrita sai **idêntica byte a byte**; o caminho interpretado bate com a geometria medida (entrada, R2/R3,835, ponte de 1 mm, 3 passadas). `tests/.../Wedm/IsoProgramTests.cs` |
| F2 ✅ 01/12 | `TwoPlaneContour` (base e topo casados), `WirePathBuilder` (arcos > 180° ao meio, ponte na mesma fração nos dois planos, entrada/saída tangentes por plano), `Cut20Post` (sequência do Pitágoras) e seções `Program`/`Cut` no perfil JSON | Os dois círculos + os padrões do perfil geram o programa **idêntico byte a byte** à amostra; caminho contínuo e tangente também em sentido anti-horário/G41. `tests/.../Wedm/WirePathTests.cs` |
| F3 ✅ 02/12 | Extração do SE: `WireCam/Fitting` (`ContourChainer`, `BiarcFitter`, `TwoPlaneBuilder`), `Core/Wedm/WedmContours` e `WedmContourExtractor`, que lê, nesta ordem, as curvas de perfil visíveis (leitor do botão 17), as FACES selecionadas ou as superfícies de construção (fase de leitura do botão 18), sem alterar a peça. Z mínimo = plano principal, Z máximo = plano de cima. Contorno aberto ou mais de uma figura por nível é recusado com as pontas soltas | Testes em `tests/.../Wedm/ContourExtractionTests.cs`. **No SE (02/12, sonda `tools/WireCamProbe --ocorrencia=2` na `15335.109_WEDM.asm`):** a `CUT01` gera o programa da amostra a menos de 0,002 mm (topo R3,833 = 1,5° exato no modelo; a amostra tem R3,835) |
| F4 🟡 02/12 | Simulação: `WireCam/Simulation/WireSimulation` (caminho lido DO ISO, base e topo na mesma fração, passadas pelo H, alturas pelos comentários do cabeçalho, inclinação máxima do fio, posição exata a qualquer distância) e `AddIn/UI/WireSimulationForm` + `WireSimView` (planta XY dos dois planos, 3D giratório com a superfície cortada, reproduzir/pausar, setas por movimento, filtro de passada, bloco em execução). Não mexe no modelo. Até a F5 abre pela sonda: `WireCamProbe --simular arquivo.ISO` | `tests/.../Wedm/WireSimulationTests.cs` (amostra: 3 passadas, 1 M00, alturas 0/70). **Falta:** Carlos comparar com a simulação da CUT 20 |
| F5 🟡 02/12 | Botões **37 "Programa CUT 20"** e **38 "Simular programa"** (qualquer ambiente; peça de corte CUTnn ativa ou ocorrência da montagem WEDM, selecionada ou a única CUTnn), `Core/Wedm/WedmProgram` (resolve a peça, partida no centro de área → X0 Y0, perfil `%LOCALAPPDATA%\AutoEDM\wedm\cut20.json` ou embutido, relê o ISO antes de gravar), MCP `se_wedm_programa_plano` (leitura) e `se_wedm_programa` (grava), MANUAL e README. Arquivo `<peça>_wedm.cutNN_autoedm.ISO`: o nome sem sufixo é o que o Pitágoras grava na mesma pasta | `tests/.../Wedm/WedmProgramTests.cs`; sonda `--plano` na `15335.109_WEDM.asm` acha a CUT01 sem seleção e relê o programa sem problemas. **Falta:** deploy e clicar os botões |
| F6 🟡 02/12 | **Feito:** 2D (Paralela) no formato da 15335.201; coordenadas absolutas com M50/G00/M60/FURO/G92; várias figuras por programa (vizinho mais próximo); furo de partida = círculo até Ø3 na base da CUT (Carlos, 02/12), dentro = matriz, fora = **macho** (G41, hipótese); entrada a 0° e arcos em quartos (padrão das amostras 2D); `IsoComparer.CompareFigures`. **04/12:** perfil aberto (contorno aberto na CUT; corda, H000, ida e volta), passadas no botão, macho anti-horário + G42, volta inteira em 4 e arcos até 180° inteiros. **Falta:** topo com forma diferente da base; lado da reta solta; amostra de macho fechado | Ouro: 15335.109, 15335.201 e 2 figuras da 15335.203 (`WedmProgramTests`); no SE, as 30 figuras da CUT01 da 15335.203 iguais às do Pitágoras, figura a figura; 15405.203 e 15335.211 cut01/cut02 (perfil aberto) iguais |

Desenhar o caminho como curvas no modelo é opcional e vem depois da F4. A rota COM sai da skill `solid-edge-com` e da
introspecção, **nunca** de `ProfileSets.Add` numa peça síncrona.

**MCP:**
- `se_wedm_programa_plano`: só leitura; devolve o resumo do caminho e o texto do ISO sem gravar nada.
- `se_wedm_programa`: grava o `.ISO` ao lado do `.par`, com o nome `<peça>_wedm.cutNN_autoedm.ISO` (o da amostra + sufixo, para não substituir o programa que o Pitágoras grava na mesma pasta). A trava de
  escrita segue o que o `se_exportar_perfis_wedm` já declara.

## 5. Riscos

- Um pós errado quebra o fio ou estraga a peça. Até a F6 estar coberta por amostras, todo programa passa pela simulação da máquina.
- Elementos que não casam entre base e topo: na 1ª versão, recusar com explicação em vez de sincronizar por conta própria.
- B-spline: o controle só tem reta e arco, então o biarco precisa respeitar a tolerância nos dois planos **casados** (mesmo número de elementos).

## 6. Perguntas para o Carlos (F0)

1. O que fazem `G61`/`G60`, `C096`/`C097`, `M50`? (Se houver o manual de programação ISO da CUT 20, ele responde tudo.)
2. Os `H000`–`H006` sempre saem zerados e são preenchidos na máquina?
3. `C001`–`C003`: são os regimes escolhidos no Pitágoras? Como se escolhe o número de passadas (material, altura)?
4. Ponte de 1 mm no plano maior e entrada R0,5 a partir do centro: são os seus padrões? Onde fica o ponto de entrada num
   contorno que não é círculo?
5. Mais amostras, cada uma com o `.par` ou `.igs` de origem: contorno externo (macho), 2 eixos reto, contorno com retas +
   arcos + spline, topo com forma diferente da base, várias figuras num programa.
6. O topo da `CUT01` no modelo tem Ø7,666 (1,5° exato) e o programa do Pitágoras tem Ø7,67: o diâmetro foi digitado no Pitágoras, ou ele arredonda o que lê?
