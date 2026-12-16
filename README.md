# AutoEDM — API de Automação para Eletrodos no Solid Edge

[![Solid Edge](https://img.shields.io/badge/Solid%20Edge-2023%2F2026-blue)](https://plm.sw.siemens.com/en-US/solid-edge/)
[![.NET](https://img.shields.io/badge/.NET-Framework%204.7.2%20%7C%20NET%2010%2B-purple)](https://dotnet.microsoft.com/)
[![COM](https://img.shields.io/badge/COM-Late%20Binding%20%7C%20Early%20Binding-orange)](./docs/COM_INTEGRATION.md)
[![Download](https://img.shields.io/github/v/release/CarlosKeese/AutoEDM?label=baixar&color=success)](https://github.com/CarlosKeese/AutoEDM/releases/latest)
[![License](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

> **Uma API funcional e open-source para extrair eletrodos de cavidades de molde no Solid Edge — sem depender do add-on pago *Electrode Design*.**

AutoEDM é uma biblioteca C# (.NET, x64, STA) que expõe, de forma reaproveitável, as operações COM do Solid Edge usadas no fluxo real de EDM: leitura de faces por cor/Ra, segmentação por proximidade, criação de peças em contexto, Inter-Part Copy, offset por rugosidade e geração de relatórios. Além da automação, ela serve como **referência prática de integração COM com o Solid Edge** para desenvolvedores que querem construir seus próprios add-ins.

---

## Instalar (versão compilada)

Baixe o ZIP na página de **[releases](https://github.com/CarlosKeese/AutoEDM/releases/latest)** — ou pela [página de downloads da Kenatec](https://kenatec.com/downloads).

**Versão atual: [2026.12.14](https://github.com/CarlosKeese/AutoEDM/releases/tag/v2026.12.14)**, com o ZIP direto em [`AutoEDM-2026.12.14.zip`](https://github.com/CarlosKeese/AutoEDM/releases/download/v2026.12.14/AutoEDM-2026.12.14.zip). O que mudou está nas notas da release. O destaque é o **Fechar alojamento**: paredes clicadas numa janela (também em peça importada no ordenado), furo do fio opcional e vão com rebaixo cego na boca.

1. **Feche o Solid Edge.** Com ele aberto os DLLs ficam travados e a instalação não completa.
2. **Extraia o ZIP numa pasta do usuário** — por exemplo `C:\Users\<você>\AutoEDM`. **Não** extraia em `C:\Arquivos de Programas`: o registro é por usuário e a pasta de programas exige admin.
3. **Execute `instalar.cmd`** (dois cliques).
4. **Abra o Solid Edge.** A aba **AutoEDM** aparece na faixa de opções.

### Qual programa registra o add-in

> **`AutoEDM.Register.exe`** — é ele que registra o add-in no Solid Edge.

O `instalar.cmd` é um invólucro que faz três coisas antes de chamá-lo, e cada uma existe por causa de uma falha real:

| O que o `instalar.cmd` faz | Por quê |
|---|---|
| Recusa rodar com o Solid Edge aberto | Os DLLs ficariam travados e o usuário seguiria na versão antiga achando que atualizou. |
| Roda `Unblock-File` nos binários | ZIP vindo de e-mail, rede ou download carrega o *Mark of the Web*, e o CLR se recusa a carregá-lo in-process. O add-in some da ribbon **sem erro nenhum** — é a causa nº 1 de "instalei e não apareceu". |
| Chama o `AutoEDM.Register.exe` | O registro em si. |

Se preferir rodar o registrador direto, ele funciona sozinho — só desbloqueie o ZIP antes (botão direito → Propriedades → **Desbloquear**, no ZIP, *antes* de extrair):

```powershell
.\AutoEDM.Register.exe        # registra
.\AutoEDM.Register.exe /u     # remove
```

**Não precisa de administrador.** O registrador faz duas coisas:

1. **Copia** o `AutoEDM.AddIn.dll` e as dependências para `%LOCALAPPDATA%\AutoEDM\addin\` — uma pasta estável, fora da árvore de build. É de lá que o Solid Edge carrega o add-in, então dá para recompilar o projeto com o SE aberto; só é preciso fechá-lo para **atualizar** o add-in.
2. **Grava as chaves COM em `HKCU\Software\Classes`** (usuário atual, não a máquina): `CLSID\{guid}\InprocServer32`, `Implemented Categories\{CATID_SolidEdgeAddIn}`, `Environment Categories` e `AutoConnect`. O COM e o Solid Edge consultam o HKCU antes do HKLM, então o add-in é descoberto sem escrever em área de máquina e sem `regasm`.

Saída esperada:

```text
Deploy: 12 dll(s) -> C:\Users\<você>\AppData\Local\AutoEDM\addin
Add-in REGISTRADO no usuário (HKCU), sem admin.
  CLSID:    {....}
Reinicie a Solid Edge. Aba 'AutoEDM' > 'Criar eletrodos'.
```

### Atualizar e remover

| Operação | Como |
|---|---|
| **Atualizar** | Fechar a SE, extrair a versão nova, rodar `instalar.cmd` de novo. Não precisa desinstalar antes. |
| **Remover** | Fechar a SE e rodar `desinstalar.cmd` (= `AutoEDM.Register.exe /u`). A pasta `%LOCALAPPDATA%\AutoEDM\` pode ser apagada à mão depois. |
| **Config do usuário** | `%LOCALAPPDATA%\AutoEDM\config.json` — criado sozinho no 1º uso, com os defaults. |
| **Logs para suporte** | `%LOCALAPPDATA%\AutoEDM\logs` — a 1ª linha traz a versão e o carimbo dos binários carregados. |

**Requisitos:** Windows x64, Solid Edge 2023+ com licença, e .NET Framework 4.7.2 (já vem no Windows 10 1803+ e no 11).

---

## O que este projeto faz

No fluxo real de usinagem por eletroerosão (EDM), o desenhista precisa:

1. Identificar as faces de queima pintadas no molde (as cores codificam o **Ra**, ou seja, a rugosidade desejada).
2. Agrupar faces próximas em **regiões / detalhes** (uma cor pode marcar vários eletrodos distantes).
3. Para cada região, criar um eletrodo em contexto da montagem.
4. Copiar as faces de queima associativamente para a peça do eletrodo.
5. Aplicar **offset para dentro** (spark gap) segundo a tabela de Ra.
6. Gerar blank, fixação e relatório de coordenadas para o CAM.

AutoEDM automatiza esse pipeline como uma **coleção de ferramentas individuais** (cada uma é um comando de add-in) que, no futuro, serão orquestradas em um fluxo "gerar todos os eletrodos".

---

## Os comandos da faixa de opções

A aba **AutoEDM** tem sete grupos. A coluna **Ambiente** é levada a sério: cada botão **declara** o que exige e, no lugar errado, fica cinza — ver [Ambiente de modelagem](#ambiente-de-modelagem-síncrono-x-ordenado).

### Eletrodos — documento de montagem

| Comando | Ambiente | O que faz |
|---|---|---|
| **Novo plano EDM** | qualquer | Atalho para o **Desenho de processo** só com EDM marcado: a peça original entra aterrada em `02 - PROCESSO\<código>\<código>_EDM\<código>_EDM.asm`, com a subpasta `Eletrodos`, X0 Y0 no centro do bloco e Z0 na face de fechamento pintada (sem ela, no topo). Montagem que já existe é só aberta. |
| **Analisar (Z)** | qualquer | Lê a peça **sem alterar nada** e propõe quantos eletrodos existem, por nível de profundidade, com a posição de cada um. Junto, faz a [análise de usinabilidade](#análise-de-usinabilidade): o que a sua ferramentaria não consegue produzir e por isso exige erosão. **Selecione a peça a analisar** antes de clicar — sem seleção ele mira pela cor de queima, e o eletrodo também tem faces pintadas. |
| **Criar eletrodos** | qualquer | Em PEÇA cria a montagem de erosão `<código>_EDM.asm` (origem na face de fechamento e no centro da peça). Acha a queima — rosa "17 - EROS. CAVIDADES" (Ra 1,6) e cores de Ra; o roxo "16" é usinado —, separa por faces vizinhas, une o que cabe num perfil de cobre e mostra o plano; confirmado, constrói cada eletrodo INTEIRO como sólido (negativo da peça dentro da pegada) com faixa, bloco e fixação, e lista o que a fresa não faz (com o GAP), com a posição na montagem. Com faces selecionadas, faz um eletrodo só com elas. Não salva a montagem. |
| **Criar eletrodo (manual)** | qualquer | Um clique por eletrodo: selecione a(s) face(s) do fundo do bolsão a erodir e ele cria **um** eletrodo, centrado em XY e no Z mais fundo das faces, **já com essas faces copiadas para dentro** (superfície "Queima", na cor de origem, sem vínculo com a cavidade, sem editar em contexto). Identifica o Ra pela cor e grava numa variável da peça. |
| **Duplicar eletrodo** | qualquer | Selecione um eletrodo que já tem GAP aplicado: gera a cópia de desbaste no **próximo Ra da escada** e a posiciona em todas as ocorrências daquele eletrodo na montagem. |

### Relatórios — documento de montagem

| Comando | Ambiente | O que faz |
|---|---|---|
| **Coordenadas** | qualquer | Lista os eletrodos selecionados com posição (mesma leitura de *Propriedades de Ocorrência*) e o GAP/Ra gravados na peça. Não altera nada. |
| **Lista de corte** | qualquer | Uma linha por arquivo de eletrodo selecionado: quantas posições ele ocupa na montagem, o perfil de cobre do estoque (identificado pelas medidas da peça, trocável na própria lista) e a medida de corte na serra já com os 5 mm de sobremetal. *Copiar para impressão* põe a tabela na área de transferência. Não altera nada. |
| **Lista de modificações** | qualquer | A folha de revisões do molde, que hoje é montada à mão no Google Sheets. Varre as peças **do projeto** (as de catálogo ficam de fora pelo caminho do arquivo), acha em cada uma o grupo **"Rev.N"** da árvore ordenada — e, nas peças NOVAS, a revisão na propriedade **Revisão** do arquivo. Abre uma janela para você escrever a descrição e as ações e marcar as caixas de serviço; gera o **.xlsx** no layout da folha MD (para subir no Drive) com duas miniaturas por peça (Z+ e Z−), as features numeradas em roxo e chamadas numeradas. O que você digita fica num `.json` ao lado da montagem, por revisão. Não altera nada no modelo. |
| **Ficha (spec-sheet)** | qualquer | Gera a ficha por eletrodo — Ra, pegada, blank, offset por Ra, fixação — em `.txt` e `.csv`. |

### Peça — documento de peça

| Comando | Ambiente | O que faz |
|---|---|---|
| **Criar Base** | **síncrono** | Cria a base (bloco no material mais próximo) com a **faixa de medição** (chanfro X+/Y− em quadrado/retângulo, flat em Y− no redondo) e a **fixação** (M6 roscado + 2×Ø4, ou eixo). Janela de parâmetros com preview. |
| **Unir superfícies** | **síncrono** | Fecha as regiões abertas da queima (furos e vãos, em qualquer orientação; o rim onde o bloco encosta fica aberto), costura e une ao bloco num sólido único. Arestas coincidentes que a costura não juntou viram aviso, não "Limite". Isolado de propósito: só une, sem GAP nem cor. |
| **Aplicar GAP** | **ordenado** | Escolha o Ra numa lista (pré-selecionada pelo Ra gravado na peça): aplica o offset de faísca via `Model.FaceOffsets`, pinta a cor do Ra e nomeia a feature na árvore. |
| **Alojamento de O'ring** | **ordenado** | Canal de anel O'ring pela **ISO 3601**. Capture uma face (cilíndrica = eixo/furo; plana = vedação de face) e uma aresta circular: ele mede o diâmetro, acha o anel mais próximo no catálogo, dimensiona o canal pelo tipo de vedação (estática / recíproca / rotativa) e pelo elastômero (NBR / FKM Viton) e corta. Mostra **esmagamento, estiramento e preenchimento antes de cortar**, e avisa quando algum sai da norma — quem decide é você. |
| **Alívio de extratores** | **ordenado** | Clique na face de **trás** da placa/postiço: os furos perpendiculares que abrem nela ganham alívio a partir dela, deixando a **guia** do extrator junto à moldagem (2 × Ø, entre 10 e 20 mm, medida da ponta mais curta; alívio Ø + 0,5 até Ø6 e Ø + 1,0 acima — editável). Roscados, com rebaixo/dois Ø (inclusive já aliviados), chanfro/escareado/raio, cegos e incompletos ficam de fora. Prévia por realce (verde/laranja) e desmarcar furo a furo; um recurso de furo por alívio. |

### Molde — documento de montagem

| Comando | Ambiente | O que faz |
|---|---|---|
| **Porta-molde** | qualquer | Porta-molde **Polimold de 2 placas, MUD (tipo gaveta), Babyplast ou Zamak** (padrões da casa em `Padrões\Moldes`), com colunas, buchas e pinos de retorno (Polimold; pinos no Zamak) ou as peças de biblioteca do padrão (quadro 7160, guias, puxadores, engate), dimensionado pelas peças dispostas na montagem: escolhe a série pela área útil (com margem para a refrigeração, testando a planta girada), as espessuras de P1/P2 pelo fundo mínimo e o curso pela altura do produto; confere área, espessuras, curso, corredor dos canais de refrigeração e flexão da placa suporte, e mostra o plano desenhado (corte e planta) com o código de pedido (ex.: `3035 4 15 1 2 5B`) antes de criar. Cria `Porta Molde - <montagem>\Porta Molde.asm` com uma peça **ordenada guiada por variáveis** por placa. Rodando de novo, **troca de porta-molde nas mesmas peças**, sem reimportar. Não salva a montagem. |
| **Nova peça** | qualquer | Peça vazia do molde codificada na série .100/.200/.300 e posicionada pelas faces clicadas. |

### Desenho — documento de peça ou de chapa

| Comando | Ambiente | O que faz |
|---|---|---|
| **Des. 2D** | qualquer | Pergunta que desenho criar, já marcando o do documento ativo (Torno em toda peça que não é chapa); no Torno/CDT, a face zero vem de uma lista com as pontas no topo, o lado de menor Ø primeiro. **Torno** (PEÇA torneada): vista lateral como no torno, cotas pela cor das faces, tolerâncias e GD&T, só do que é concêntrico ao eixo (o resto vira a nota "demais detalhes conforme 3D"); o interno vai para um corte A-A. **CDT** (centro de torneamento, sem eixo Y): o mesmo + chatos (cota entre chatos), furos axiais (Ø, profundidade e posição na vista de topo) e radiais pelo centro; o que a máquina não faz (parede com saída, superfície livre, furo deslocado) é listado antes de desenhar. **Chaparia (dobra)** (CHAPA `.psm` ou `.par` com recursos de chapa): planificada deitada com a posição de cada dobra e de cada recorte, furos (posição e Ø), comprimento e largura, tabela de dobras (sequência, raio, ângulo; sentido como nota quando todas iguais), peça dobrada de perfil e na lateral, isométrica com a chamada de solda nos cantos fechados, NOTAS com material, espessura e quantidade, título/Nº e escala no carimbo; sem padrão plano, ele é criado. **Chapa plana** (corte CNC/laser): recortes e furos cotados, espessura, isométrica e NOTAS com o arquivo de corte. Toda cota é conferida contra o 3D. O desenho fica aberto, sem salvar. |
| **Desenho de processo** | qualquer | Prepara a peça em `02 - PROCESSO` para as máquinas marcadas. CDU/CDT: peças `_CDU`/`_CDT` vinculadas à original. EDM: montagem com a peça posicionada para a erosão. WEDM: montagem com a peça posicionada para o fio (base em Z0, ou acima dele pela altura do calço informado) e a peça de corte `_WEDM.CUT01` vazia. O plano superior e, no fio, o ponto do X0 Y0 podem ser clicados no modelo. |
| **Fechar alojamento** | **ordenado** | Na peça de processo, clique no botão e, na janela que abre, clique **uma parede** de cada alojamento passante (encaixe de postiço, extrator) direto no modelo (vale também em peça importada, em que a seleção normal só pega o corpo) e digite o Ø do furo do fio. Cada alojamento recebe espessura de 1 mm nas paredes, as faces internas são excluídas (o vão fecha e o **chanfro fica**) e um furo passante com o Ø digitado entra no centro: a geometria que o CAM de fio espera. O eixo vem do próprio furo (cilindro ou cone) ou da espessura da placa (X, Y ou Z). Parede cônica até ~15° vale. Num furo redondo em que a SE recusa a espessura, fecha com um tampão. Furo inclinado fecha com um tampão de superfícies (limite nas bocas, cópia da parede, costura e união) e o fio passa vertical, no meio das bocas vistas de cima; se as bocas não se sobrepõem, ou o Ø não cabe na sobreposição, o fio fura vertical entre elas, de fora a fora da peça. Parede cônica termina em fundo plano na boca. Recusa topo/fundo, chanfro, contorno aberto, alojamento na borda da peça e ressalto. Não salva. |
| **DXF de corte** | qualquer | DXF de corte de chapa para **fresadora CNC, laser, plasma ou oxicorte**: a janela pede o processo, com o provável já marcado pelo material e pela espessura. Peça ou chapa aberta = 1 arquivo; na montagem, as peças selecionadas (subconjunto = todas as dele), com a quantidade da montagem inteira. Pasta por processo (`CORTES CNC`, `CORTES LASER`, `CORTES PLASMA`, `CORTES OXICORTE`), nome `código - MATERIAL - esp mm - N pc.dxf`. Camada `CORTE` = contorno e passantes; `DOBRA` = linha de dobra (peça com padrão plano sai planificada; chapa aberta sem padrão plano ganha um, sem salvar); `CANAL_PROF_<d>MM` = canal/rebaixo, só na fresadora; nos térmicos o canal é ignorado e o furo abaixo do mínimo (laser = espessura, plasma = 1,5×, oxicorte = 2×) vira uma cruz em `FURAR`, com aviso. Gerado dos laços do modelo, não da exportação plana da SE. |

### WEDM — documento de peça (ou a montagem WEDM)

Corte a fio. Os dois primeiros botões preparam os perfis na peça e os entregam ao Pitágoras (primeiro as curvas, depois os arquivos). Os dois últimos são o CAM próprio da **GF CUT 20**: do modelo ao programa ISO e à simulação, sem passar pelo Pitágoras. A peça de corte `<peça>_WEDM.CUTnn.par` é modelada já montada como vai na máquina, com a parede do corte (superfície de construção) indo do plano principal ao plano de cima.

| Comando | Ambiente | O que faz |
|---|---|---|
| **Curvas das superfícies** | **síncrono** | Reconhece as superfícies (as **selecionadas**; sem seleção, todas as de construção da peça) e cria uma **curva derivada sobre cada extremidade paralela ao plano XY** — o contorno do fundo (Z mínimo) e o do topo (Z máximo) de cada superfície, que é por onde o fio corta. Contorno horizontal em altura intermediária fica de fora. As curvas nascem na árvore com o nome `WEDM Z = XX.XX`; rodar de novo substitui as da rodada anterior. Não exporta nada. |
| **Exportar perfis (IGES)** | **síncrono** | Lê as **curvas de construção visíveis** da peça — o sólido é ignorado — e grava na pasta do `.par` **um `.igs` por altura Z**, com o nome da peça + `Z = XX.XX`. Retas e arcos saem exatos e as B-splines com os polos e nós originais, em milímetros e nas coordenadas da peça (Z real). Curva oculta fica de fora; curva que não está num plano horizontal é avisada em vez de sair torta. Não altera o modelo. |
| **Programa CUT 20** | qualquer | Na peça de corte `<peça>_WEDM.CUTnn.par` (aberta, ou como ocorrência da montagem WEDM: a selecionada ou a única CUTnn), lê a parede do corte (curvas de perfil visíveis, faces selecionadas ou a superfície de construção), usa a borda de baixo como **plano principal** e a de cima como **plano de cima**, troca spline por retas e arcos (0,001 mm, casando base e topo) e gera o programa com entrada R0,5, ponte e as passadas do perfil da máquina. Furo de partida: um círculo de até Ø3 desenhado na base da CUT (dentro da figura = matriz; fora = macho); sem círculo, o centro da figura. Contorno aberto = perfil aberto (corte a partir da borda da chapa). Pergunta o número de passadas. Várias figuras num programa, cortadas do furo mais perto da origem para o seguinte. Corte reto sai em 2D (um plano só), como o Pitágoras grava. Relê o próprio ISO para conferir e grava `<peça>_wedm.cutNN_autoedm.ISO` ao lado do `.par`; o sufixo evita substituir o programa que o Pitágoras grava na mesma pasta. Não altera o modelo. |
| **Simular programa** | qualquer | Abre o ISO da peça de corte ativa (ou o que você escolher) e mostra a base e o plano de cima na planta e em 3D, a superfície cortada e o fio andando bloco a bloco, com a linha do programa em execução, as passadas, as paradas M00 e a inclinação máxima do fio. Lê o **programa**, não o modelo. |

### Eng. Reversa — documento de peça

Converte a **malha** importada (STL/OBJ como corpo de facetas) em **sólido de features**, com furos,
raios, chanfros e faces inclinadas identificados e reconstruídos em geometria exata. A Solid Edge lê
malha por COM, mas **não expõe nenhum ajuste de plano/cilindro/cone sobre região de malha, nem
segmentação** (os comandos da aba nativa de Engenharia Reversa não estão no modelo de objetos), então
o reconhecimento é do AutoEDM, puro e testável sem a SE.

**Reconhecimento** (`se_reconhecer_malha`): quebra a malha pela **quina** e pergunta de cada região
qual superfície ela é — plano, cilindro, **cone** (chanfro, escareado, saída), **toro** (raio que
contorna uma curva) e **esfera**. Cada uma sai com o **RMS do próprio ajuste** e medida no centésimo;
direções a menos de 0,05° de X/Y/Z viram o eixo exato. O relatório abre por uma **identificação
agrupada pela medida**: furos/pinos, raios, chanfros/cones e faces inclinadas (com o ângulo contra a
vertical e a horizontal) — 24 chanfros iguais são uma linha.

**Construção** ("Malha → sólido" / `se_converter_malha`), sempre numa **peça nova ordenada, não
salva** — a peça da malha não é tocada:

0. **direção de extrusão**: Z por padrão; se a **previsão** do sólido contra a malha (feita antes de
   construir, por pontos) acusar erro de forma em Z, vence X ou Y — uma peça dobrada como canal em U
   sai em Y, o perfil lateral;
1. **faixas**: níveis tirados dos planos perpendiculares à direção, secção no meio de cada faixa, cada trecho
   trocado pela geometria exata (parede = reta, cilindro vertical = arco/círculo), uma protrusão por
   faixa e os furos como recorte;
2. **correções de fronteira** para o que a extrusão reta não faz: cone → recorte/protrusão
   **revolvido**; raio de eixo X/Y e face inclinada → **extrusão** ao longo do eixo; toro →
   revolução **parcial**. Se cada região leva material ou recorte, quem diz é a própria malha
   (número de enrolamento);
3. **conferência por desvio geométrico** nos dois sentidos (cada vértice da malha até o sólido, e o
   sólido re-tesselado até a malha), além do volume. O relatório só chama o sólido de **exato** se o
   desvio fica abaixo de 0,05 mm **e** nenhum trecho do contorno foi copiado da malha (raio virado
   retas também encosta na malha — o desvio sozinho não pega).

Medido nas 6 malhas do primeiro caso real (2026-10-10): **5 saem exatas** (desvio máx. 0,04 mm,
nada copiado da malha), entre elas uma bandeja com rampa a 19,47°, placas com 24 chanfros 0,5×45° e
1×45° e uma alça com R2,5 contornando as pontas R3 (toro). A sexta, com pernas de concordância
orgânica, ainda diverge e é avisada.

| Comando | Ambiente | O que faz |
|---|---|---|
| **Malha → sólido** | qualquer | Lista os corpos de malha com caixa de seleção (todos marcados): converte **um ou vários de uma vez**, cada um numa peça nova; com **"reunir numa montagem"**, salva as peças numa pasta (padrão: "&lt;peça&gt; - sólidos" ao lado da peça da malha, nada é sobrescrito) e monta todas numa montagem nova, cada uma na posição original. Para um corpo só, mostra a identificação e o plano — faixas, contornos, correções, volumes e avisos — e, confirmando, constrói o sólido numa **peça nova ordenada, não salva**, com os esboços ocultos. Termina com o volume e o **desvio geométrico** do sólido contra a malha, e diz se o resultado é exato. |

### MCP — qualquer documento (nem precisa de um)

Deixa o **Claude Code** dirigir esta instância da Solid Edge. O add-in hospeda um *named pipe*, e o
servidor MCP (`src/AutoEDM.Mcp`, um processo `net8.0` separado — o add-in é obrigatoriamente
`net472`) traduz JSON-RPC nesse pipe. O contrato de fio e o catálogo de ferramentas vivem no
`AutoEDM.Core`, que compila para os dois alvos, então nada é duplicado entre os lados.

As ferramentas MCP pousam **ao lado** da faixa de opções, sobre o mesmo `Core` — nunca em cima dos
handlers dos botões. Dois motivos: todo handler termina em `MessageBox`, e um diálogo modal
disparado por agente travaria a thread da Solid Edge esperando um humano que não sabe que foi
perguntado; e o `Core` é o que já está validado no SE, então descer direto nele não cria um segundo
caminho de automação para manter em pé. A guarda de documento e ambiente continua valendo, com a
mesma regra dos botões.

**Duas travas, de propósito.** A ponte não sobe sozinha: enquanto ninguém clicar em *Ligar ponte*,
nenhum agente alcança o CAD. E ela nasce sempre em **somente-leitura** — as ferramentas que alteram
o modelo são recusadas com explicação até o usuário clicar em *Liberar escrita*, que pede
confirmação e não sobrevive a um desligamento. Nenhuma ferramenta MCP consegue ligar essa chave.

**Ligação automática (opcional).** Com `"McpAutoStart": true` no `config.json`, a ponte sobe sozinha
quando a Solid Edge carrega o add-in — em somente-leitura; a escrita continua pelo botão, a menos que
`"McpAutoWrite": true` também esteja no `config.json` (aí a ponte já nasce com a escrita liberada:
decisão de quem aceita que o agente altere o que estiver aberto naquela máquina).
O servidor MCP é instalado por `tools\deploy-dev.ps1 -IncludeMcp` em `%LOCALAPPDATA%\AutoEDM\mcp` e
registrado no Claude Code no escopo do usuário, então aparece em qualquer pasta. O cliente reabre o
pipe a cada chamada: se a SE fechar e voltar, a próxima ferramenta reconecta sem reiniciar o Claude Code.

| Comando | O que faz |
|---|---|
| **Ligar ponte** | Sobe o pipe. Só uma instância da SE pode hospedar; a segunda diz isso em vez de brigar pelo nome em silêncio. |
| **Status da ponte** | Se está no ar, o pipe e a versão do contrato, o modo, quantos pedidos o agente já fez e qual a última ferramenta — é como se confirma num piscar que o agente chegou até a SE. Lista o catálogo, marcando quais ferramentas escrevem. |
| **Liberar escrita** | Passa para o modo escrita, com confirmação. Vale até a ponte cair ou a SE fechar. |
| **Somente leitura** | Revoga a escrita na hora; as ferramentas de leitura seguem funcionando. |
| **Desligar ponte** | Derruba o pipe. O agente passa a receber a instrução de pedir a você para religar. |

O catálogo tem 50 ferramentas. As de leitura: `se_status`, `se_inspecionar_selecao`, `se_arvore`,
`se_medir_selecao`, `se_analisar_z`, `se_coordenadas`, `se_planos`, `se_reconhecer_malha` e
`se_log` — e `se_converter_malha`, que só lê sem `construir` e com ele cria uma peça nova. As de escrita: `se_modelar`, `se_curvas_superficies`, `se_exportar_perfis_wedm`, `se_wedm_programa` e `se_dxf_cnc` (`se_wedm_programa_plano` monta o mesmo programa sem gravar). Além
delas, cada botão da ribbon tem a sua ferramenta (`se_criar_eletrodos`, `se_criar_base`,
`se_aplicar_gap`, `se_alojamento_oring`...), com as perguntas das janelas viradas em argumentos,
e `se_trocar_ambiente` alterna a peça entre síncrono e ordenado. Só os botões do grupo MCP ficam
de fora. A referência completa está em [docs/MANUAL.md](docs/MANUAL.md), seção 2.3.

`se_modelar` cria caixas e cilindros a partir de uma lista declarativa em mm, reusando
`BlankModeler.CreateBox`/`CreateCylinder` — as duas já validadas no SE pelo "Criar Base".
Protrusões sucessivas fundem, então primitivas que se tocam saem como um sólido único. É
também a peça que faltava para a rota prismática da engenharia reversa: seccionar a malha
produz exatamente essa lista. O índice do plano decide o EIXO da extrusão, e é `se_planos` que lista os
planos disponíveis, com a normal e o ponto por onde cada um passa (`RefPlane.GetNormal` /
`GetRootPoint`; até 2026-11-10 a ferramenta chamava um método que o RefPlane não tem e a normal
vinha `DISP_E_UNKNOWNNAME`). O mapeamento índice → plano **não é fixo** — numa peça nova do
SE 2023 saiu 1 = XY, 2 = YZ, 3 = XZ —, então leia-o com `se_planos` em vez de supor. A mais valiosa é
`se_inspecionar_selecao`: ela fecha o laço da regra de ouro deste projeto — descobrir a API COM
real por introspecção ao vivo, em vez de um round-trip humano copiando log a cada assinatura.

### Diagnóstico — pela ponte MCP

Os botões de diagnóstico saíram da ribbon em 2026-11-09: quem os usa é o Claude Code, pela ponte MCP (ligue a ponte e peça). Cada um continua existindo como ferramenta:

| Ferramenta MCP | O que faz |
|---|---|
| `se_inspecionar_selecao` | SPY: tipo, propriedades, métodos e coleções do objeto COM selecionado — e soma a type library ao mapa `SE_API_dump_<versão>.txt`. |
| `se_gravador_iniciar` / `se_gravador_gravar` | Foto das coleções antes da sua operação à mão e o diff depois: tipo e propriedades do que você criou, para reproduzir por COM. Foi assim que se descobriu o Furo de vários furos (um padrão). |
| `se_sonda_malha` | Na malha real: corpos e faces de facetas, triângulos por rota, caixa em mm, membros da API presentes. |
| `se_sonda_interpart` | Rotas de cópia inter-part em peças descartáveis; não encosta na cavidade. |
| `se_sonda_rosca` | Peça descartável com quatro furos M6, uma receita da API de rosca por furo. |

---

## Análise de usinabilidade

O **Analisar (Z)** não decide o que vai a erosão pela sua tinta — ele mede a peça e responde com o que a **sua** ferramentaria consegue produzir. A regra é uma só, aplicada a dois sólidos: o que a fresa não alcança na cavidade é o que exige eletrodo; o que ela não alcança no eletrodo é um eletrodo que não dá para fabricar.

### O que ele reprova

| Achado | Por quê | Veredito |
|---|---|---|
| **Canto vivo** (R0) entre duas paredes verticais | Toda fresa deixa ali o próprio raio — no mínimo R0,5 com a Ø1. Canto vivo nenhuma entrega, em profundidade nenhuma. | Erosão, e ferramenta mais longa não ajuda |
| **Raio menor que a menor fresa** | Nada abaixo de R0,5 existe na ferramentaria. | Erosão |
| **Fundo demais para a fresa do raio** | O raio aceita uma fresa, mas nenhuma delas é longa o bastante. | Erosão *ou* uma fresa mais longa |
| **Furo fundo demais para fresa** | Dá a volta completa: é furo, e furo se faz com broca. | Não é erosão — confira a broca |

O canto **piso↔parede** também é vivo e **não** é reprovado: a fresa de topo reto varre o fundo e encosta na parede. Só o canto **vertical** parede↔parede exige erosão — é a diferença que separa um bolsão de fundo chato, que se fresa todo dia, de um canto de projeto sem raio.

### A ferramentaria

Os limites saem da lista de ferramentas, não de um número fixo no código. Com a ferramentaria de fábrica (fresas de Ø1 a Ø6, topo reto e esférica, incluindo os pescoços longos, e brocas DIN 338 de Ø1 a Ø19):

| Raio exigido pela região | Alcance da fresa |
|---|---|
| menor que R0,5 | nenhuma fresa — é erosão |
| R0,5 a R1,0 | 10 mm |
| R1,0 ou mais | 20 mm |

Das 18 fresas, apenas **6** mudam essa resposta: as outras servem o mesmo raio sem ir mais fundo, e existem por rigidez, carga de cavaco e tempo de ciclo. O relatório diz, por região, qual ferramenta ela exige — então uma região que só sobrevive graças a um pescoço longo fica visível.

### O que ele ainda não faz

A análise mede **faces curvas e arestas vivas** — o raio exato, direto do modelo, sem discretizar nada. Ela ainda **não** enxerga rasgo estreito entre duas paredes planas nem região sem acesso de cima: isso exige varrer o vazio da cavidade, e é o próximo passo. Também não separa face côncava de convexa, então um pino fino é relatado junto com um canto fechado — os dois são problema de fabricação, mas o motivo sai genérico.

---

## Ambiente de modelagem: síncrono x ordenado

O add-in **nunca troca o ambiente da peça sozinho**, e nenhum botão troca no meio de uma operação. Quem troca é você, no Solid Edge, ou o agente pela ferramenta `se_trocar_ambiente`: um passo à parte, só com a escrita liberada, que descarta a seleção antes da troca. Isso é uma decisão de projeto, tomada depois de dois estragos concretos:

- **Esboços presos entre os ambientes.** `ProfileSets.Add()` cria esboço **ordenado** mesmo numa peça síncrona. Consumido por um recurso síncrono, ele fica órfão no nó "Ordenado" do PathFinder — e o usuário não consegue apagar pela interface.
- **"Aplicar GAP" falhando em peça síncrona.** Ele lia as faces selecionadas, trocava para ordenado e só então pintava/offsetava. A troca reconstrói o corpo, e as faces já lidas viram *proxies* mortos.

Por isso cada botão declara o ambiente que exige, numa tabela única (`CommandSpec`, em `ElectrodeRibbon`). No ambiente errado o botão fica cinza; se clicado assim mesmo, ele explica como trocar. As razões, comando a comando:

| Comando | Exige | Porque |
|---|---|---|
| **Criar Base** | síncrono | Extrusão e furação da família síncrona (`BlankModeler`). |
| **Unir superfícies** | síncrono | "Limite", Costurar, Anexar e a booleana de união são síncronas. Em ordenado o botão criava só uma feature de costura, e não unia. |
| **Aplicar GAP** | ordenado | `Model.FaceOffsets` — o GAP que fica **editável na árvore** — só existe em ordenado. |
| **Alojamento de O'ring** | ordenado | Em ordenado o esboço é filho legítimo do recurso e some junto quando você apaga o canal. Em síncrono viraria órfão. |
| **Curvas das superfícies** e **Exportar perfis (IGES)** | síncrono | É onde as superfícies copiadas vivem e onde os perfis de corte a fio são preparados. |
| **Programa CUT 20** e **Simular programa** | qualquer | Só leem a peça de corte (ou nem precisam de documento, no caso da simulação). |

Os comandos de montagem e os de diagnóstico não dependem do ambiente: eles só leem, ou criam documento próprio.

---

## Configuração

Na primeira execução o add-in grava `%LOCALAPPDATA%\AutoEDM\config.json` com os defaults de fábrica. Editar esse arquivo muda o comportamento sem recompilar:

```json
{
  "ElectrodeNamePrefix": "ELD",
  "Material": "Cobre",
  "ElectrodeSeMaterial": "COBRE ELETROLITICO Cu-ETP",
  "ElectrodeSeMaterialLibrary": "Panflight Materials",
  "ColorTolerance": 8,
  "DetailGapMm": 1.0,
  "HolderHeightMm": 15.0,
  "HolderBaseClearanceMm": 1.0,
  "RevisionPropertyNames": ["Revisão", "Revision"],
  "ToolroomFolder": "\\\\servidor02\\ferramentaria$",
  "ProcessFolderName": "02 - PROCESSO",
  "RaOffsetBands": null,
  "RaColorEntries": null
}
```

| Chave | O que controla |
|---|---|
| `ElectrodeNamePrefix` | Prefixo do nome das peças de eletrodo. |
| `Material` | Material gravado na ficha (cobre, grafite…). |
| `ElectrodeSeMaterial` / `ElectrodeSeMaterialLibrary` | Material (e biblioteca de materiais da SE) gravado na peça nova do **Criar eletrodo (manual)**. Vazio = não aplica. |
| `ColorTolerance` | Tolerância RGB (0–255) ao casar a cor da face com uma entrada da paleta de Ra. |
| `DetailGapMm` | Distância máxima entre faces para elas contarem como o **mesmo** detalhe na segmentação. |
| `HolderHeightMm` / `HolderBaseClearanceMm` | Altura do bloco da base e a folga sob ele. |
| `McpAutoStart` | `true` = a ponte MCP sobe sozinha ao abrir a SE, em somente-leitura. Padrão `false`. |
| `McpAutoWrite` | Com `McpAutoStart`: `true` = a ponte já nasce com a **escrita liberada**, sem o clique. Padrão `false`. |
| `ToolroomFolder` | Raiz da ferramentaria: a pasta que contém `01 - Biblioteca` (templates PanFlight, peças dos padrões de porta-molde) e `09 - Projetos` (o quadro 7160). Tudo o que o AutoEDM busca na rede sai dela por caminho relativo. Padrão `\\servidor02\ferramentaria$` (o mesmo compartilhamento do `W:`); em outro computador, aponte para onde a biblioteca está. Vazio = sem biblioteca: templates pela cópia local ou o padrão da SE, e o porta-molde sai sem as peças de biblioteca (avisando). |
| `TemplateFolder` | Pasta dos templates PanFlight, quando não segue a raiz. Ausente = `<ToolroomFolder>\01 - Biblioteca\Padrões\Preferences\Templates\PanFlight`; vazio = só a cópia local e o padrão da SE. |
| `ProcessFolderName` | Nome da pasta de processo do molde, procurada subindo a partir da pasta da peça pelo **Desenho de processo** e pelo **Novo plano EDM**. Padrão `02 - PROCESSO` (caixa e espaços em volta do hífen não importam). Se ela não existir, o botão pergunta onde criá-la (sugere ao lado da peça). |
| `RevisionPropertyNames` | Nomes da propriedade de arquivo que marca uma peça **nova** na Lista de modificações. O nome é casado **inteiro** (acento e maiúscula não importam) — nunca por pedaço, senão a propriedade padrão "Número da Revisão", que é contador de salvamentos, entra no lugar e o relatório inteiro sai errado. |
| `RaOffsetBands` | Tabela `Ra máximo → offset (mm)`. `null` ou lista vazia = tabela de fábrica. |
| `RaColorEntries` | Paleta `RGB → Ra alvo`. `null` ou lista vazia = paleta de fábrica. |

Quem nunca tocar no arquivo tem exatamente o comportamento que vivia fixo no código.

---

## Por que isso importa para a comunidade Solid Edge

A documentação COM do Solid Edge exige login, as type libraries não são distribuíveis e muitas assinaturas só são descobertas por introspecção em tempo de execução. Este projeto contribui com:

- **Uma API funcional e testada no SE 2023** — métodos reais, com parâmetros reais, validados contra uma instalação licenciada.
- **Um "SDK offline" gerado por introspecção** — o dump `SE_API_dump_*.txt` lista coclasses, interfaces, enums, direção de parâmetros (`[out]`, `[opt]`) e valores de enum.
- **Padrões de chamada COM robustos** — late binding, marshaling de `SAFEARRAY`, `ParameterModifier` para `[out]`, `InvokeMember` para VARIANT, OLE message filter para retry.
- **Add-in moderno (COM) sem admin** — registro por usuário (`HKCU`), ribbon nativa e carregamento in-process.
- **Código dividido em camadas** — `AutoEDM.Core` (lógica reaproveitável), `AutoEDM.AddIn` (ribbon), `AutoEDM` (GUI de debug) e `AutoEDM.Register` (registro HKCU).

Se você programa integrações com Solid Edge, pode usar este projeto como **ponto de partida**, **catálogo de referência** ou **biblioteca base** para seus próprios add-ins.

---

## Arquitetura

```text
AutoEDM.sln
├── src/AutoEDM.Core           # Núcleo reaproveitável (late binding + early binding opcional)
│   ├── Com/                   # Conexão COM, introspecção, OLE filter, ComLifetime, helpers
│   ├── Config/                # AutoEdmConfig — config.json externo, com defaults de fábrica
│   ├── Assembly/              # Contexto de montagem, ocorrências, edição in-place
│   ├── Selection/             # Leitura de cor, seleção de faces, geometria, segmentação
│   ├── Electrode/             # Eletrodos: plano, Ra, offset, Inter-Part Copy, nomes, blank
│   ├── Model/                 # Units — conversão metro/milímetro num lugar só
│   ├── Reporting/             # Relatórios de coordenadas (.txt / .csv)
│   └── Experiments/           # Probes de validação de API
├── src/AutoEDM.AddIn          # Add-in COM (ribbon "AutoEDM" + formulários)
├── src/AutoEDM               # GUI WinForms de debug (conecta via ROT)
├── src/AutoEDM.Register      # >>> Registrador/desregistrador HKCU (sem admin) <<<
└── tests/AutoEDM.Core.Tests  # Testes de unidade da lógica pura do núcleo
```

`AutoEDM.Core` compila para **dois** alvos: `net472` (o que o add-in carrega dentro do Solid Edge) e `net8.0-windows` (o que os testes rodam, fora do CAD).

---

## API em uso: o que você encontra aqui

A biblioteca trabalha principalmente com as type libraries do Solid Edge: `SolidEdgeFramework`, `SolidEdgeAssembly`, `SolidEdgePart` e `SolidEdgeGeometry`. Os membros mais usados no fluxo atual incluem:

| Objeto / Coleção | Membro | Uso no AutoEDM |
|---|---|---|
| `Application` | `GetActiveObject` / ROT | Conectar à instância aberta do SE |
| `Application` | `GetDefaultTemplatePath(1)` | Template padrão de `.par` (`igPartDocument = 1`) |
| `AssemblyDocument` | `Occurrences` | Acessar/montar ocorrências |
| `Occurrences` | `AddByTemplate(path, template)` | Criar peça **em contexto** (in-place) |
| `Occurrence` | `GetTransform` / `PutOrigin` | Posicionar ocorrência (metros, radianos) |
| `Occurrence` | `Activate` (bool) | Ativar/desativar ocorrência |
| `Occurrence` | `CreateTopologyReference(key)` | Referência de topologia entre peças |
| `Face` | `Style.Diffuse{Red,Green,Blue}` | Ler cor da face (0..1 → ×255) |
| `Face` | `GetRange(MinPt, MaxPt)` | Bounding box (metros) |
| `Face` | `GetReferenceKey` | Chave para `TopologyReference` |
| `Constructions` | `CopySurfaces.Add(...)` | Inter-Part Copy associativo de faces |
| `Constructions` | `OffsetSurfaces.Add(...)` / `StitchSurfaces.Add(...)` | Offset das faces por Ra/spark gap; consolidar faces soltas numa superfície coesa |
| `Model` | `Attach(nObjects, objects, bAdd, fpcSide)` | Anexar a superfície de queima ao sólido do bloco (síncrono, sem feature na árvore) |
| `Model` | `FaceOffsets.AddEx(...)` | Aplicar o GAP (spark gap) nas faces já unidas ao bloco (ordenado) |
| `Documents` / `SelectSet` | `StartCommand` | Fallback para comandos nativos interativos |

> **Regra de ouro deste projeto:** nenhuma assinatura é inventada. Toda assinatura vem do dump da typelib (`SE_API_dump_*.txt`) ou de introspecção COM ao vivo. Veja [`docs/api/`](docs/api/) e a skill [`solid-edge-com`](https://github.com/CarlosKeese/solid-edge-skills/blob/main/plugins/solid-edge-com/skills/solid-edge-com/SKILL.md).

---

## Como as chamadas funcionam

O núcleo usa **late binding** (`dynamic`) para compilar sem as typelibs do Solid Edge instaladas:

```csharp
// Conectar à instância ativa do SE via ROT
dynamic app = Marshal.GetActiveObject("SolidEdge.Application");

// Acessar documento e ocorrências
dynamic doc = app.ActiveDocument;
dynamic occurrences = doc.Occurrences;

// Criar peça em contexto (assinatura real do dump)
dynamic occurrence = occurrences.AddByTemplate(newPartPath, templatePath);
```

Para métodos com parâmetros `[out]` ou arrays tipados, usamos `InvokeMember` + `ParameterModifier`:

```csharp
// Face.GetRange precisa de by-ref em late binding
var args = new object[] { new double[0], new double[0] };
var mods = new ParameterModifier[2];
mods[0][0] = true; mods[1][0] = true;
face.GetType().InvokeMember("GetRange", BindingFlags.InvokeMethod, null, face, args, mods, null, null);
```

Para arrays de `Face` que devem marshalar como `SAFEARRAY(IDispatch)` (ex.: `CopySurfaces.Add`), usamos tipagem forte via `Interop.SolidEdge`:

```csharp
var faces = new SolidEdgeGeometry.Face[] { face1, face2 };
copySurfaces.Add(faces.Length, faces, Type.Missing, Type.Missing);
```

Detalhes completos em [`docs/COM_INTEGRATION.md`](docs/COM_INTEGRATION.md) e [`docs/INDEX.md`](docs/INDEX.md).

---

## Build a partir do código

Precisa do **.NET SDK 10** (ou 8+): ele compila os dois alvos, `net472` e `net8.0-windows`. Não precisa do Visual Studio nem das type libraries do Solid Edge instaladas — o núcleo é late-bound e o `Interop.SolidEdge` vem do NuGet.

```powershell
git clone https://github.com/CarlosKeese/AutoEDM.git
cd AutoEDM
dotnet build AutoEDM.sln -c Release -p:Platform=x64
dotnet test  tests/AutoEDM.Core.Tests/AutoEDM.Core.Tests.csproj -c Release
```

Para registrar a sua build local, rode o registrador de onde ele saiu — a pasta já tem o add-in e as dependências que ele vai copiar:

```powershell
src\AutoEDM.Register\bin\x64\Release\net472\AutoEDM.Register.exe
```

Para **rodar de verdade** é preciso o **Solid Edge 2023/2026** aberto com uma montagem ativa. Sem o SE o projeto compila e os testes passam, mas as operações COM só funcionam com a licença.

### Testes

`tests/AutoEDM.Core.Tests` cobre a lógica que não depende do CAD: leitura de `config.json` e o fallback para os defaults, mapa de cor → Ra, política da tabela de offset por Ra, biblioteca de blanks padrão, conversão de unidades, guarda de ambiente de modelagem, encadeamento de arestas em contornos, cota do canal de O'ring, plano de corte na serra e, do WEDM, os níveis de Z, o formato do IGES e a escolha das extremidades da superfície, além do CAM da CUT 20 (leitura e escrita do ISO contra o programa do Pitágoras, caminho do fio, extração e casamento base/topo, biarcos e simulação). Rodam em `net8.0-windows`, sem Solid Edge instalado.

A ponte MCP também é testada sem CAD, e não só na parte pura: `McpBridgeTests` sobe o **servidor e o
cliente num named pipe de verdade**, com um marshaler falso no lugar da Solid Edge, e verifica a ida
e a volta, duas chamadas na mesma conexão, a reconexão de um cliente novo, a recusa de um segundo
hospedeiro no mesmo pipe e a recusa por versão de contrato incompatível. O teste que mais importa é
o da trava: **toda** ferramenta marcada como de escrita tem de ser recusada em somente-leitura, e a
recusa tem de dizer o que fazer — sem isso, um `Writes` esquecido em `false` passaria a permitir
escrita sem ninguém notar.

> **Estado atual: 369 de 369 passando.** As 7 falhas antigas de `ORingGrooveTests` — testes escritos contra uma especificação anterior à implementação que ficou — foram resolvidas junto com a correção do canal de O'ring. A ferramenta de O'ring segue marcada como *aguardando validação* no roadmap por outro motivo: o teste cobre a **cota**, não a operação de corte no Solid Edge.

---

## Empacotar para distribuição

O add-in é COM in-process com registro **por usuário** (`HKCU`), então não há MSI nem `regasm`: o pacote é um **ZIP portátil** que instala sem senha de administrador.

```powershell
powershell -ExecutionPolicy Bypass -File tools\pack.ps1                    # versão = data de hoje, ex. dist\AutoEDM-2026.12.10.zip
powershell -ExecutionPolicy Bypass -File tools\pack.ps1 -Version 2026.9.20
```

O script compila em Release, remove `*.pdb`, junta `instalar.cmd` / `desinstalar.cmd` / `LEIAME.txt` (de [`tools/dist/`](tools/dist/)) e zipa. A versão vira `FileVersion`/`InformationalVersion` e aparece na primeira linha do log do add-in — é assim que se descobre, num suporte remoto, qual build a máquina está rodando. A `AssemblyVersion` fica fixa em `1.0.0.0` de propósito: ver [`Directory.Build.props`](Directory.Build.props).

Assinatura Authenticode só se algum antivírus corporativo passar a barrar o `Register.exe`; MSI/Inno com GPO só se o parque passar de ~10 máquinas.

---

## Como criar um add-in com esta biblioteca

1. **Clone e build** (acima).
2. **Registre** com o `AutoEDM.Register.exe` (acima).
3. **Crie um novo comando:** adicione um `<button>` em [`src/AutoEDM.AddIn/Ribbon.xml`](src/AutoEDM.AddIn/Ribbon.xml) — o `id` do botão é o `CommandId` que chega em `OnControlClick` — trate esse id em `ElectrodeRibbon` e **declare o ambiente** dele na tabela `CommandSpec`.
4. **Mantenha o handler como casca fina:** ele lê a UI/seleção e chama o núcleo com argumentos explícitos. A lógica mora no `AutoEDM.Core`.
5. **Use o núcleo no seu próprio projeto:** referencie `AutoEDM.Core.dll` e use `SolidEdgeConnector`, `FaceSelector`, `RegionSplitter`, `ElectrodeBuilder` etc.

---

## Status e Roadmap

Versão publicada mais recente: [2026.12.14](https://github.com/CarlosKeese/AutoEDM/releases/tag/v2026.12.14). Todas as versões estão em [releases](https://github.com/CarlosKeese/AutoEDM/releases).

| Ferramenta | Estado |
|---|---|
| Relatório de coordenadas de queima | ✅ construído |
| Spec-sheet de eletrodos (Ra/pegada/blank/fixação) | ✅ construído |
| Criar eletrodos inteligente (`CreateSmart`) | 🚧 rodado no SE pelo ensaio de fora em 2026-11-17 (peça real `15428.100`): só rosa, eletrodo inteiro por região, juiz com GAP listando os achados na montagem, modo semiautomático pelas faces selecionadas. Divisão automática (quina/guilhotina) experimental; falta o GAP no modelo e validar pelo botão |
| Criar Base (bloco + faixa de medição + fixação) | ✅ validado no SE |
| Criar eletrodo (manual) a partir da seleção | ✅ validado no SE |
| Unir superfícies (anexar a queima ao bloco) | ✅ validado no SE |
| Guarda de ambiente síncrono/ordenado por comando | ✅ construído |
| Configuração externa (`config.json`) | ✅ construído, coberto por teste |
| Análise de usinabilidade: raio mínimo, alcance e canto vivo | ✅ construído, coberto por teste — validado no SE (raio); canto vivo a confirmar |
| Análise de usinabilidade: rasgo estreito e acesso (varredura do vazio) | 📋 planejado |
| Lista de corte (perfil do estoque + medida na serra) | ✅ validado no SE (confirmado pelo Carlos em 2026-11-30) |
| Lista de modificações (folha de revisões + .xlsx) | 🚧 construído e rodado no SE; layout e miniaturas em ajuste com o Carlos |
| WEDM: exportar perfis (um `.igs` por altura Z) | ✅ validado no SE e no Pitágoras |
| WEDM: curvas nas extremidades paralelas a XY das superfícies | ✅ validado no SE (2026-09-16) |
| WEDM: programa da GF CUT 20 a partir da peça de corte (CAM próprio) | 🚧 botões rodados no SE (2026-12-02); conferido contra o Pitágoras: 15335.109 cônica (0,002 mm), 15335.201 2D e as 30 figuras da 15335.203 (iguais, figura a figura); perfil aberto (corte de pino) igual às amostras da 15335.211; falta cortar na máquina. Macho fechado sem amostra |
| WEDM: simulação do programa (planta, 3D, fio bloco a bloco) | 🚧 construída; falta comparar com a simulação da CUT 20 |
| Alojamento de O'ring pela ISO 3601 | ✅ validado no SE (confirmado pelo Carlos em 2026-11-30) |
| Alívio de extratores (furos da face, guia pela convenção) | ✅ validado no SE (2026-11-09, MD-15428) — grupos num recurso só, presos aos furos |
| Aplicar GAP (offset + cor + nome da feature) | ✅ validado no SE (confirmado pelo Carlos em 2026-11-30) |
| Duplicar eletrodo p/ o próximo Ra | ✅ validado no SE (confirmado pelo Carlos em 2026-11-30) |
| Eletrodo de interpolação (perfil pela normal, Ø final, revolução) | ✅ validado no SE (confirmado pelo Carlos em 2026-11-30) |
| Montagens EDM e WEDM no Desenho de processo (Novo plano EDM = atalho) | 🔶 pose EDM por eixo rodada pela sonda (2026-12-08); WEDM com plano e ponto clicados validado no SE (2026-12-16); faltam o fechamento pintado e o calço |
| Fechar alojamento (espessura 1 mm + excluir faces, chanfro mantido, furo do fio no centro; tampão em furo redondo quando a SE recusa a espessura) | ✅ furos e alojamentos paralelos aos eixos — botão validado pelo Carlos após o deploy (2026-12-09). ⚠️ furo do fio que não saía passante (parava na face de baixo): corrigido, provado em cópia da 14862.100, falta clicar. ✅ furo cônico com fundo plano (Carlos, 2026-12-10). ✅ furo inclinado: tampão de superfícies e fio vertical (entre as bocas quando elas não se sobrepõem), feito na peça do Carlos e aprovado por ele (2026-12-10); falta o clique depois do deploy. Tampão (15335.203) provado em cópia |
| Copiar superfícies (Inter-Part Copy) | ✅ pela rota do arquivo (`CopyConstructions`), no Criar eletrodo (manual) — validado no SE (confirmado pelo Carlos em 2026-11-30); a cópia direta (`CopySurfaces.Add`) dá E_FAIL mesmo em edição em contexto (medido em 2026-11-30) |
| Rosca física no furo M6 | 🚧 sonda de diagnóstico pronta; receita definitiva em aberto |
| Ponte MCP (Claude Code dirige a Solid Edge) | ✅ **validada no SE em 2026-09-18** — 1º run com o CAD aberto: leitura, planos, árvore e modelagem por primitivas sobre COM real. **2026-11-10:** ferramentas de autonomia (captura de tela, documentos, seleção, leitura e chamada livres da API COM) testadas contra o SE vivo; falta o 1º run pela ponte |
| Eng. Reversa: malha → sólido | ✅ **5 de 6 malhas reais exatas (2026-10-10)** — plano, cilindro, cone, toro e esfera reconhecidos; faixas Z + correções por revolução/extrusão; conferido por desvio geométrico. 🚧 concordância orgânica (forma livre) ainda diverge |
| Ordenar PathFinder (ordem natural pelo código: .99 < .100 < .1000) | ✅ validado no SE em 2026-11-30 (montagem de teste, árvore lida de volta) |
| Des. 2D › Torno (peça torneada pelas cores) | ✅ validado no SE (botão em 2026-10-19; de novo em 2026-11-30 num pino escalonado de teste) |
| Des. 2D › Torno com chatos (cota entre chatos na vista de topo) | 🧪 gerado pela sonda externa no 15428.309-CDT (2026-12-04); falta o clique no botão |
| Des. 2D › modos Torno (só concêntrico) e CDT (chatos, furos axiais/radiais, fora dos limites) | 🧪 gerado pela sonda externa no 14862.100 (2026-12-08: Torno 12 cotas; CDT 24 cotas com corte A-A dos internos, no layout que o Carlos ajustou à mão); falta o clique no botão |
| Des. 2D › Chaparia (planificada, posição das dobras, tabela de dobras) | ✅ validado no SE (confirmado pelo Carlos em 2026-11-30); receita conferida antes por script em três chapas reais do SaltSpray (502.02, 501.02, 502.01) |
| Des. 2D › Chaparia: furos, recortes, abas, NOTAS com material, solda nos cantos | 🧪 gerado pela sonda externa no BASE (2026-12-07: 20 cotas conferidas); falta o clique no botão |
| Des. 2D › Chapa plana (corte CNC/laser, cotada) | 🧪 gerado pela sonda externa no TAMPA DO TANQUE (2026-12-07: 12 cotas conferidas); falta o clique no botão |
| DXF CNC de chapa plástica com canais (camadas CORTE / CANAL_PROF) | ✅ botão validado no SE (2026-11-30); receita conferida antes por script em 29 chapas reais do SaltSpray (2026-11-24, contorno contra o 3D em todas) |
| DXF de corte por processo (laser, plasma, oxicorte; planificada com DOBRA; FURAR) | 🔶 gerado pela sonda no BASE.par (planificada, 6 dobras, 4 × Ø8 em FURAR no oxicorte) e no TAMPA DO TANQUE (2026-12-08); falta clicar o botão |
| Orquestrador completo ("gerar todos os eletrodos") | 📋 planejado |

Legenda: ✅ funcionando · 🚧 em andamento · 📋 planejado.

---

## Problemas comuns

| Sintoma | Causa provável |
|---|---|
| A aba **AutoEDM** não aparece | O `instalar.cmd` / `AutoEDM.Register.exe` não foi executado, ou o Solid Edge não foi reiniciado depois. |
| Instalou, sem erro nenhum, e a aba não aparece | *Mark of the Web*: o ZIP veio da internet e os DLLs continuam bloqueados. Rode o `instalar.cmd` (ele desbloqueia), ou desbloqueie o ZIP nas Propriedades **antes** de extrair. |
| O registrador diz "N travado(s)" | O Solid Edge estava aberto e segurava os DLLs. Feche o SE e rode de novo. |
| O botão está **cinza** | Ambiente ou tipo de documento errado — veja [Ambiente de modelagem](#ambiente-de-modelagem-síncrono-x-ordenado). Clique nele mesmo assim: ele explica o que trocar. |
| A cor da face não vira Ra | Aumente `ColorTolerance` no `config.json`, ou acrescente a sua cor em `RaColorEntries`. |
| Preciso reportar um erro | Mande o log de `%LOCALAPPDATA%\AutoEDM\logs` — a primeira linha traz a versão do build. |

---

## Documentação

- [`docs/MANUAL.md`](docs/MANUAL.md) — **o manual de funcionamento**: camada COM, as duas APIs (Core e ponte MCP), a skill, e as 25 funcionalidades com as regras de negócio e seus valores exatos. É por onde se entende **como** o add-in funciona por dentro.
- [`docs/GUIA_SOLID_EDGE_COM.md`](docs/GUIA_SOLID_EDGE_COM.md) — a "pedra de roseta": como descobrir a API do SE por introspecção.
- [`docs/MEMORIA_SOLID_EDGE_COM.md`](docs/MEMORIA_SOLID_EDGE_COM.md) — o que é só do AutoEDM sobre a API COM; o que a API aceita ou recusa em geral está na skill [`solid-edge-com`](https://github.com/CarlosKeese/solid-edge-skills).
- [`docs/INTER-PART.md`](docs/INTER-PART.md) — antes de tocar em cópia entre peças: o que já falhou e o que nunca foi tentado.
- [`docs/PROJECT.md`](docs/PROJECT.md) — direção interna e verdades do domínio. **Histórico** (julho/2026): o roadmap está superado.
- [`docs/COM_INTEGRATION.md`](docs/COM_INTEGRATION.md) — guia técnico de integração COM. **Atenção:** a seção de edição in-place afirma que `Occurrence.Activate = true` entra em contexto, o que foi **refutado** — vale a `MEMORIA_SOLID_EDGE_COM.md`.
- [`docs/INDEX.md`](docs/INDEX.md) — catálogo de API, métodos e constantes do dump.
- [`docs/api/`](docs/api/) — referências markdown por namespace do Solid Edge.
- [`docs/REVISAO-AutoEDM.md`](docs/REVISAO-AutoEDM.md) — revisão de código e decisões pendentes.
- [`solid-edge-com/SKILL.md`](https://github.com/CarlosKeese/solid-edge-skills/blob/main/plugins/solid-edge-com/skills/solid-edge-com/SKILL.md) — skill com os fatos validados de COM do SE.

---

## Contribuição

Contribuições são bem-vindas! Leia [`docs/PROJECT.md`](docs/PROJECT.md) para entender as regras do projeto e [`CONTRIBUTING.md`](CONTRIBUTING.md) para o fluxo de colaboração.

---

## Licença

Este projeto é licenciado sob a [MIT License](LICENSE).

---

**AutoEDM** — feito para modernizar o fluxo de eletrodos no Solid Edge e devolver à comunidade uma API de integração COM bem documentada e testada na prática. Parte das ferramentas abertas da [Kenatec](https://kenatec.com).
