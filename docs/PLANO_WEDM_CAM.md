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

- **Planos (medido no SE, 02/12):** o Pitágoras cortou a 15335.109 **virada**. No modelo o cone tem R3,7283 em Z0 e
  R2,0867 em Z62,691 (afina para cima); o plano principal do programa é a face Z66 (o cone prolongado dá R2,000 ali) e
  o plano de cima fica 70 mm acima, além do fundo da peça (66 mm). Ou seja: os planos são escolhidos pelo usuário e a
  parede é prolongada até eles; as bordas da face não são os planos.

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
| F3 ✅ 02/12 | Extração do SE: `WireCam/Fitting` (`ContourChainer`, `BiarcFitter`, `TwoPlaneBuilder` com `Restack`), `Core/Wedm/WedmContours` (+ `WedmSetup`: peça virada, plano principal, altura do plano de cima) e `WedmContourExtractor`, que lê, nesta ordem, as curvas de perfil visíveis (leitor do botão 17), as FACES selecionadas ou as superfícies de construção (fase de leitura do botão 18), sem alterar a peça. Contorno aberto ou mais de uma figura por nível é recusado com as pontas soltas | Testes em `tests/.../Wedm/ContourExtractionTests.cs`. **No SE (02/12, sonda `tools/WireCamProbe`):** face 7 (cone) da 15335.109 com `--virada --principal=66 --altura=70` gera o programa da amostra a menos de 0,002 mm (topo R3,833 = 1,5° exato; o Pitágoras tem Ø7,67 arredondado) |
| F4 | Simulação: janela no add-in com o caminho lido **do ISO gerado** (planta XY dos dois planos + vista 3D do fio). Não mexe no modelo | Carlos confere com a simulação da CUT 20 |
| F5 | Botões "Programa CUT 20" e "Simular programa" (peça síncrona, como o id 17), ferramentas MCP, MANUAL e README | Botões e MCP no SE |
| F6 | Contorno externo (macho, G41?), 2 eixos puro, topo com forma diferente da base, várias figuras por programa | Amostras de cada caso |

Desenhar o caminho como curvas no modelo é opcional e vem depois da F4. A rota COM sai da skill `solid-edge-com` e da
introspecção, **nunca** de `ProfileSets.Add` numa peça síncrona.

**MCP:**
- `se_wedm_programa_plano`: só leitura; devolve o resumo do caminho e o texto do ISO sem gravar nada.
- `se_wedm_programa`: grava o `.ISO` ao lado do `.par`, com o nome `<peça>_wedm.cutNN.ISO` (o padrão da amostra). A trava de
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
6. Peça virada: qual giro você usa na mesa, em torno de X (Y troca de sinal, o que o AutoEDM assume) ou de Y?
   O plano de cima a 70 mm (peça de 66) é um padrão seu (altura + folga) ou foi digitado nesta peça?
   E o Ø7,67 do topo foi digitado (arredondado de 7,666)?
