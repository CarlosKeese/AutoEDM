# Programando o Solid Edge pela API COM — do zero

> Manual em forma de livro para quem sabe C# básico e nunca automatizou o Solid Edge.
> Escrito a partir do que o projeto AutoEDM **mediu no SE ao vivo** (SE 2023 v223 e SE 2026 v226),
> do código que roda neste repositório e do índice da type library. Novembro de 2026.

## Como usar este livro

O Solid Edge expõe quase tudo o que a interface faz por uma API COM: milhares de tipos, dezenas de
milhares de membros, quase nenhum exemplo oficial que compile do jeito que está. Quem começa costuma
travar em três lugares: não sabe **por onde chegar** a um objeto, não sabe **em que unidade e de que
tipo** passar os argumentos e não sabe **quando um "deu certo" é mentira**. O livro ataca os três:

1. **O mapa mental** (Capítulo 1) — a árvore de objetos a partir de `Application`, e três perguntas
   que levam a qualquer objeto. Volte a ele sempre que se perder.
2. **As regras do COM** (Capítulos 2 a 4) — conectar, as armadilhas de marshaling, e como descobrir
   sozinho uma assinatura que este livro não traz.
3. **Os domínios** (Capítulos 5 a 10) — peça, recursos, geometria, montagem, desenho, add-in.
4. **A prática** (Capítulos 11 e 12) — depurar, e um projeto completo construído em etapas.

Leia a Parte I em ordem. Depois, vá ao domínio de que precisa — cada capítulo abre com um **mapa
local** (o pedaço da árvore que ele cobre) e fecha com resumo e exercícios.

### Os selos

| Selo | Significado |
|---|---|
| ✅ medido | Comportamento confirmado no Solid Edge ao vivo; a fonte é citada. |
| 📘 typelib | O membro existe na type library com aquela quantidade de parâmetros, mas o comportamento não foi medido aqui. Teste antes de confiar. |
| ⚠️ armadilha | Erro que alguém de fato cometeu: sintoma → causa → correção. |

### Convenções do código

- C# com **late binding** (`dynamic`), compilando em .NET Framework 4.7.2 e .NET 8 (Windows).
- A API trabalha em **metros e radianos**. Os exemplos convertem sempre com `Mm(x)` (mm → m) e
  `Deg(x)` (graus → rad); nenhum número de comprimento aparece solto.
- Coleções COM começam em **1**.
- Caminhos de arquivo citados são relativos a esta pasta `docs/`.

### A regra de ouro

> **Nenhuma assinatura é adivinhada.** Ela vem do índice da type library, de um objeto vivo ou de
> uma medição. Quando este livro não souber, ele diz — e o Capítulo 4 ensina a descobrir.

Ela existe porque a API do Solid Edge engana: membros com nome plausível que não existem no objeto
vivo, enums com o mesmo nome e valores diferentes em typelibs diferentes, chamadas que não levantam
erro e não fazem nada. Cada armadilha deste livro custou uma rodada de teste a alguém.

### Cores das ilustrações

As figuras usam a mesma cor para a mesma família de objetos em todo o livro:
**azul** = Framework/Application · **laranja** = Peça · **roxo** = Geometria/topologia ·
**verde** = Montagem · **ciano** = Desenho · **vermelho** = armadilha/erro · **âmbar** = nota.

## Sumário

**[Parte I — Fundamentos](#parte-i--fundamentos)**

- [Capítulo 1 — O que é a API do Solid Edge e o mapa mental](#capítulo-1--o-que-é-a-api-do-solid-edge-e-o-mapa-mental)
  - [1.1 COM em uma página](#11-com-em-uma-página)
  - [1.2 As type libraries: de onde vêm os nomes](#12-as-type-libraries-de-onde-vêm-os-nomes)
  - [1.3 O mapa mental: a árvore de objetos](#13-o-mapa-mental-a-árvore-de-objetos)
  - [1.4 As 3 perguntas para achar qualquer objeto](#14-as-3-perguntas-para-achar-qualquer-objeto)
  - [1.5 Roteiro de estudo](#15-roteiro-de-estudo)
- [Capítulo 2 — Preparando o ambiente e o primeiro programa](#capítulo-2--preparando-o-ambiente-e-o-primeiro-programa)
  - [2.1 O projeto](#21-o-projeto)
  - [2.2 Late binding x early binding (só a escolha)](#22-late-binding-x-early-binding-só-a-escolha)
  - [2.3 Como conectar: ROT, GetActiveObject e iniciar um SE novo](#23-como-conectar-rot-getactiveobject-e-iniciar-um-se-novo)
  - [2.4 "Hello SE" completo](#24-hello-se-completo)
  - [2.5 O que o programa enxerga](#25-o-que-o-programa-enxerga)
  - [2.6 Salvar e restaurar o estado da aplicação](#26-salvar-e-restaurar-o-estado-da-aplicação)
- [Capítulo 3 — As regras do COM que derrubam iniciantes](#capítulo-3--as-regras-do-com-que-derrubam-iniciantes)
  - [3.1 Por que o COM tem regras: três maneiras de chamar](#31-por-que-o-com-tem-regras-três-maneiras-de-chamar)
  - [3.2 Regra 1 — Comprimentos em METROS, ângulos (quase sempre) em radianos](#32-regra-1--comprimentos-em-metros-ângulos-quase-sempre-em-radianos)
  - [3.3 Regra 2 — Coleções começam em 1 (e Faces(1) não é "a primeira face")](#33-regra-2--coleções-começam-em-1-e-faces1-não-é-a-primeira-face)
  - [3.4 Regra 3 — Parâmetros \[out\]: depende de QUAL late binding](#34-regra-3--parâmetros-out-depende-de-qual-late-binding)
  - [3.5 Regra 4 — SAFEARRAY de objetos pede array TIPADO, nunca object\[\]](#35-regra-4--safearray-de-objetos-pede-array-tipado-nunca-object)
  - [3.6 Regra 5 — Omitir parâmetros opcionais: Type.Missing, e o que NÃO é opcional](#36-regra-5--omitir-parâmetros-opcionais-typemissing-e-o-que-não-é-opcional)
  - [3.7 Regra 6 — Membro que não existe vira RuntimeBinderException](#37-regra-6--membro-que-não-existe-vira-runtimebinderexception)
  - [3.8 Regra 7 — Enums: sem tipo inteiro único, e nomes iguais com valores diferentes](#38-regra-7--enums-sem-tipo-inteiro-único-e-nomes-iguais-com-valores-diferentes)
  - [3.9 Regra 8 — O \[lcid\] oculto e por que a aridade não bate](#39-regra-8--o-lcid-oculto-e-por-que-a-aridade-não-bate)
  - [3.10 Regra 9 — Status de feature: "não deu erro" não é "deu certo"](#310-regra-9--status-de-feature-não-deu-erro-não-é-deu-certo)
  - [3.11 Regra 10 — Vida dos objetos: o proxy que morre](#311-regra-10--vida-dos-objetos-o-proxy-que-morre)
  - [3.12 Regra 11 — Threading STA e o message filter](#312-regra-11--threading-sta-e-o-message-filter)
- [Capítulo 4 — Descobrindo a API sozinho](#capítulo-4--descobrindo-a-api-sozinho)
  - [4.1 A regra: introspecção, nunca adivinhação](#41-a-regra-introspecção-nunca-adivinhação)
  - [4.2 O laço de descoberta, em passos](#42-o-laço-de-descoberta-em-passos)
  - [4.3 O que a instalação já traz](#43-o-que-a-instalação-já-traz)
  - [4.4 apiq.py: consultar o inventário em vez de carregá-lo](#44-apiqpy-consultar-o-inventário-em-vez-de-carregá-lo)
  - [4.5 Exemplo trabalhado: "esta face é um cilindro? qual o raio?"](#45-exemplo-trabalhado-esta-face-é-um-cilindro-qual-o-raio)
  - [4.6 Interops da instalação e early binding no .NET 10](#46-interops-da-instalação-e-early-binding-no-net-10)
  - [4.7 O espião de objeto vivo: o tipo real por IDispatch/ITypeInfo](#47-o-espião-de-objeto-vivo-o-tipo-real-por-idispatchitypeinfo)
  - [4.8 A ponte MCP do AutoEDM como laboratório ao vivo](#48-a-ponte-mcp-do-autoedm-como-laboratório-ao-vivo)
  - [4.9 O gravador: grave a ação da interface antes de concluir que a API não consegue](#49-o-gravador-grave-a-ação-da-interface-antes-de-concluir-que-a-api-não-consegue)
  - [4.10 A sonda descartável](#410-a-sonda-descartável)
  - [4.11 As tabelas de DATA: strings mágicas sem rodar o SE](#411-as-tabelas-de-data-strings-mágicas-sem-rodar-o-se)
  - [4.12 Registrar na memória, e em quem confiar](#412-registrar-na-memória-e-em-quem-confiar)

**[Parte II — Peça](#parte-ii--peça)**

- [Capítulo 5 — O documento de peça e o esboço](#capítulo-5--o-documento-de-peça-e-o-esboço)
  - [5.1 Criar, abrir e salvar uma peça](#51-criar-abrir-e-salvar-uma-peça)
  - [5.2 Síncrono x ordenado](#52-síncrono-x-ordenado)
  - [5.3 Planos de referência](#53-planos-de-referência)
  - [5.4 O esboço: ProfileSet → Profile → geometria 2D](#54-o-esboço-profileset--profile--geometria-2d)
  - [5.5 Quem apaga o esboço? O ciclo de vida](#55-quem-apaga-o-esboço-o-ciclo-de-vida)
- [Capítulo 6 — Recursos (features)](#capítulo-6--recursos-features)
  - [6.1 Anatomia de uma chamada de feature](#61-anatomia-de-uma-chamada-de-feature)
  - [6.2 Protrusão: extrudar um esboço](#62-protrusão-extrudar-um-esboço)
  - [6.3 Recorte (corte extrudado)](#63-recorte-corte-extrudado)
  - [6.4 Revolução](#64-revolução)
  - [6.5 Furos](#65-furos)
  - [6.6 Arredondamento e chanfro](#66-arredondamento-e-chanfro)
  - [6.7 Espelho e padrões](#67-espelho-e-padrões)
  - [6.8 Variáveis dirigindo a geometria](#68-variáveis-dirigindo-a-geometria)
  - [6.9 Multi-corpo e escala](#69-multi-corpo-e-escala)
  - [6.10 Undo: o que esvazia o Ctrl+Z](#610-undo-o-que-esvazia-o-ctrlz)
  - [6.11 Fechando: o checklist de toda feature](#611-fechando-o-checklist-de-toda-feature)

**[Parte III — Geometria e Montagem](#parte-iii--geometria-e-montagem)**

- [Capítulo 7 — Geometria, topologia e seleção](#capítulo-7--geometria-topologia-e-seleção)
  - [7.1 Antes de tudo: dois helpers que o capítulo inteiro usa](#71-antes-de-tudo-dois-helpers-que-o-capítulo-inteiro-usa)
  - [7.2 A topologia B-rep em um minuto](#72-a-topologia-b-rep-em-um-minuto)
  - [7.3 Listando as faces de um corpo (primeira receita)](#73-listando-as-faces-de-um-corpo-primeira-receita)
  - [7.4 Qual é a forma da face? Geometry e os dois enums](#74-qual-é-a-forma-da-face-geometry-e-os-dois-enums)
  - [7.5 Caixas, áreas, pontos e normais](#75-caixas-áreas-pontos-e-normais)
  - [7.6 Navegando pela topologia: loops, arestas e vizinhas](#76-navegando-pela-topologia-loops-arestas-e-vizinhas)
  - [7.7 Cor e estilo de face](#77-cor-e-estilo-de-face)
  - [7.8 O proxy da face morre (e como renascer)](#78-o-proxy-da-face-morre-e-como-renascer)
  - [7.9 SelectSet: o que o usuário selecionou](#79-selectset-o-que-o-usuário-selecionou)
  - [7.10 Medir: volume, área e propriedades físicas](#710-medir-volume-área-e-propriedades-físicas)
  - [7.11 Malha e facetas (só o essencial)](#711-malha-e-facetas-só-o-essencial)
  - [7.12 O que pode dar errado — tabela de bolso](#712-o-que-pode-dar-errado--tabela-de-bolso)
- [Capítulo 8 — Montagens](#capítulo-8--montagens)
  - [8.1 O documento de montagem e as ocorrências](#81-o-documento-de-montagem-e-as-ocorrências)
  - [8.2 Inserindo uma peça: AddByFilename ATERRA](#82-inserindo-uma-peça-addbyfilename-aterra)
  - [8.3 Onde a peça está: GetTransform, PutTransform, PutOrigin e a matriz](#83-onde-a-peça-está-gettransform-puttransform-putorigin-e-a-matriz)
  - [8.4 A seleção em montagem: Reference e CreateReference](#84-a-seleção-em-montagem-reference-e-createreference)
  - [8.5 Relações 3D que realmente governam](#85-relações-3d-que-realmente-governam)
  - [8.6 A ordem no PathFinder: ReorderOccurrence](#86-a-ordem-no-pathfinder-reorderoccurrence)
  - [8.7 Editar uma peça "no contexto": o que é real e o que foi refutado](#87-editar-uma-peça-no-contexto-o-que-é-real-e-o-que-foi-refutado)
  - [8.8 Inter-Part Copy: por que ficou bloqueado — e a rota que o contornou](#88-inter-part-copy-por-que-ficou-bloqueado--e-a-rota-que-o-contornou)
  - [8.9 Ler os vínculos de uma montagem sem abrir o Solid Edge: Revision Manager](#89-ler-os-vínculos-de-uma-montagem-sem-abrir-o-solid-edge-revision-manager)
  - [8.10 O que pode dar errado — tabela de bolso](#810-o-que-pode-dar-errado--tabela-de-bolso)

**[Parte IV — Desenho, dados e integração](#parte-iv--desenho-dados-e-integração)**

- [Capítulo 9 — Desenho (Draft), propriedades e arquivos](#capítulo-9--desenho-draft-propriedades-e-arquivos)
  - [9.1 O DraftDocument novo tem SEIS folhas](#91-o-draftdocument-novo-tem-seis-folhas)
  - [9.2 Uma vista de um modelo: vínculo, orientação e escala](#92-uma-vista-de-um-modelo-vínculo-orientação-e-escala)
  - [9.3 Cotas presas a arestas do modelo](#93-cotas-presas-a-arestas-do-modelo)
  - [9.4 Tolerâncias, GD&T, balões e carimbo](#94-tolerâncias-gdt-balões-e-carimbo)
  - [9.5 Chapa dobrada e conjunto soldado (resumo medido)](#95-chapa-dobrada-e-conjunto-soldado-resumo-medido)
  - [9.6 Exportar PDF da folha ativa](#96-exportar-pdf-da-folha-ativa)
  - [9.7 Propriedades de arquivo](#97-propriedades-de-arquivo)
  - [9.8 Importar, exportar e a "vista salva" (miniatura)](#98-importar-exportar-e-a-vista-salva-miniatura)
  - [9.9 A API fala a língua da instalação](#99-a-api-fala-a-língua-da-instalação)
- [Capítulo 10 — Eventos e add-ins de ribbon](#capítulo-10--eventos-e-add-ins-de-ribbon)
  - [10.1 Por que um add-in, e o que muda](#101-por-que-um-add-in-e-o-que-muda)
  - [10.2 O contrato COM cru (medido em 2026-10-17, SE 2026)](#102-o-contrato-com-cru-medido-em-2026-10-17-se-2026)
  - [10.3 O ciclo de vida](#103-o-ciclo-de-vida)
  - [10.4 O GuiVersion: esquecer de subir = ribbon velha](#104-o-guiversion-esquecer-de-subir--ribbon-velha)
  - [10.5 A pasta de deploy: o SE não lê o bin](#105-a-pasta-de-deploy-o-se-não-lê-o-bin)
  - [10.6 O handler fino: casca sobre o núcleo](#106-o-handler-fino-casca-sobre-o-núcleo)
  - [10.7 Botão cinza quando o documento não serve](#107-botão-cinza-quando-o-documento-não-serve)
  - [10.8 Diálogos que deixam o usuário clicar no SE; pegar ARESTA](#108-diálogos-que-deixam-o-usuário-clicar-no-se-pegar-aresta)
  - [10.9 Eventos: o que chega e as duas condições](#109-eventos-o-que-chega-e-as-duas-condições)
  - [10.10 Add-in em .NET 10 pelo comhost (o que se sabe)](#1010-add-in-em-net-10-pelo-comhost-o-que-se-sabe)

**[Parte V — Prática](#parte-v--prática)**

- [Capítulo 11 — Erros e depuração](#capítulo-11--erros-e-depuração)
  - [11.1 As quatro camadas](#111-as-quatro-camadas)
  - [11.2 Tabela mestra](#112-tabela-mestra)
  - [11.3 "Chamou a instância errada do SE"](#113-chamou-a-instância-errada-do-se)
  - [11.4 Travamento ao conectar](#114-travamento-ao-conectar)
  - [11.5 O que derruba o SE (e o que só mata proxies)](#115-o-que-derruba-o-se-e-o-que-só-mata-proxies)
  - [11.6 Fluxograma de diagnóstico](#116-fluxograma-de-diagnóstico)
  - [11.7 Sonda descartável e um log útil](#117-sonda-descartável-e-um-log-útil)
- [Capítulo 12 — Projeto guiado do zero](#capítulo-12--projeto-guiado-do-zero)
  - [12.0 Regras do jogo e o que está (e o que não está) medido](#120-regras-do-jogo-e-o-que-está-e-o-que-não-está-medido)
  - [12.1 Montando o projeto](#121-montando-o-projeto)
  - [12.2 Etapa 1 — Conectar](#122-etapa-1--conectar)
  - [12.3 Etapa 2 — Nova peça](#123-etapa-2--nova-peça)
  - [12.4 Etapa 3 — Bloco 80 x 50 x 20 com furo Ø10 passante](#124-etapa-3--bloco-80-x-50-x-20-com-furo-ø10-passante)
  - [12.5 Etapa 4 — Reler o corpo e conferir](#125-etapa-4--reler-o-corpo-e-conferir)
  - [12.6 Etapa 5 — Salvar](#126-etapa-5--salvar)
  - [12.7 Etapa 6 — Nova montagem e inserir a peça (lembre: AddByFilename ATERRA)](#127-etapa-6--nova-montagem-e-inserir-a-peça-lembre-addbyfilename-aterra)
  - [12.8 Etapa 7 — Desenho com uma vista e PDF](#128-etapa-7--desenho-com-uma-vista-e-pdf)
  - [12.9 Etapa 8 — Fechar sem perder trabalho do usuário](#129-etapa-8--fechar-sem-perder-trabalho-do-usuário)
  - [12.10 Rodando tudo](#1210-rodando-tudo)
  - [12.11 Como isto vira um botão de add-in (ponte para o Capítulo 10)](#1211-como-isto-vira-um-botão-de-add-in-ponte-para-o-capítulo-10)

**[Apêndices](#apêndices)**

- [Apêndice A — Glossário português e inglês](#apêndice-a--glossário-português-e-inglês)
  - [A.1 Moldes de injeção](#a1-moldes-de-injeção)
  - [A.2 Eletroerosão](#a2-eletroerosão)
  - [A.3 CAD e Solid Edge](#a3-cad-e-solid-edge)
- [Apêndice B — Folha de cola: caminhos de objeto](#apêndice-b--folha-de-cola-caminhos-de-objeto)
  - [B.1 Aplicação e documentos](#b1-aplicação-e-documentos)
  - [B.2 Qualquer documento](#b2-qualquer-documento)
  - [B.3 Peça](#b3-peça)
  - [B.4 Geometria e topologia](#b4-geometria-e-topologia)
  - [B.5 Montagem](#b5-montagem)
  - [B.6 Desenho](#b6-desenho)
- [Apêndice C — Enums mais usados, com valores conferidos](#apêndice-c--enums-mais-usados-com-valores-conferidos)
  - [C.1 Status de recurso, FeatureStatusConstants (compare como long)](#c1-status-de-recurso-featurestatusconstants-compare-como-long)
  - [C.2 Consulta de topologia (para indexar Faces\[...\], Edges\[...\]), FeatureTopologyQueryTypeConstants](#c2-consulta-de-topologia-para-indexar-faces-edges-featuretopologyquerytypeconstants)
  - [C.3 Tipo lido de um objeto, GNTTypePropertyConstants (não é o enum que indexa)](#c3-tipo-lido-de-um-objeto-gnttypepropertyconstants-não-é-o-enum-que-indexa)
  - [C.4 Modelagem e perfis](#c4-modelagem-e-perfis)
  - [C.5 Documento e montagem](#c5-documento-e-montagem)
  - [C.6 Desenho](#c6-desenho)
  - [C.7 ApplicationGlobalConstants (use a numeração do framewrk.tlb / constant.tlb)](#c7-applicationglobalconstants-use-a-numeração-do-framewrktlb--constanttlb)
- [Apêndice D — Onde aprender mais: ordem de leitura do repositório](#apêndice-d--onde-aprender-mais-ordem-de-leitura-do-repositório)
- [Sobre este livro: de onde ele veio e como mantê-lo](#sobre-este-livro-de-onde-ele-veio-e-como-mantê-lo)

---

# Parte I — Fundamentos

*Como pensar na API, conectar, as regras do COM e como descobrir sozinho o que este livro não traz.*

## Capítulo 1 — O que é a API do Solid Edge e o mapa mental

**Neste capítulo** você vai entender, sem escrever ainda um programa, o que é a "API do Solid Edge" (SE), de onde vêm os nomes que você vai digitar e, principalmente, **quem é dono de quem**: a árvore de objetos que parte de `Application`. No fim você terá três perguntas que servem para achar qualquer objeto (a face de uma peça dentro de uma montagem, a cota de uma vista, uma variável) e um roteiro de estudo para o resto do livro.

Mapa local (o mesmo mapa do livro inteiro, em versão enxuta; a versão completa, com todas as armadilhas, está na Figura 1.3):

```mermaid
mindmap
  root((Application))
    ActiveDocument
    ActiveSelectSet
    ApplicationEvents
    AddIns
    Documents
      PartDocument / SheetMetalDocument
        RefPlanes
        ProfileSets
          Profiles
            Lines2d / Circles2d
        Models
          Model
            Body
              Faces / Edges / Vertices
            ExtrudedProtrusions / Holes / ...
        HoleDataCollection
      AssemblyDocument
        Occurrences
          Occurrence
            OccurrenceDocument
        Relations3d
      DraftDocument
        Sheets
          Sheet
            DrawingViews
            Dimensions
    em todo documento
      Variables
      Properties / PropertySets
      SelectSet
```

### 1.1 COM em uma página

O Solid Edge não é uma biblioteca (DLL) que você chama: é **um programa em execução** (`Edge.exe`) que **expõe objetos** para outros programas usarem. A tecnologia que faz isso se chama **COM** (Component Object Model), e a parte que o SE usa é a **Automation**. Você precisa de cinco palavras:

| Palavra | O que é, em uma frase |
|---|---|
| **Objeto COM** | Algo que vive dentro do SE (`Application`, um `Face`...) e que você manipula por um "controle remoto". |
| **Proxy (RCW)** | O controle remoto: um objeto no *seu* processo que repassa cada chamada ao objeto real, no processo do SE. |
| **`IDispatch`** | A interface que permite chamar por **nome**: o seu programa pergunta "qual é o número de `Documents`?" e depois pede "execute o número tal". É por isso que `dynamic` funciona. |
| **DISPID** | O número que `IDispatch` devolve para um nome. Ex. (typelib do SE): `Application.Documents` = 21, `Application.Version` = 58, `Application.Visible` = 59. 📘 typelib |
| **Type library (typelib)** | O dicionário: lista de tipos, membros, DISPIDs, parâmetros e enums. Fica em arquivos da instalação do SE. |

![COM em uma figura: programa externo x add-in](livro-api-se/img/cap01-com-explicado.svg)

*Programa externo: seu processo fala com o `Edge.exe` por proxies e atravessa a fronteira de processo a cada chamada. Add-in: sua DLL roda dentro do `Edge.exe` e recebe o `Application` pronto.*

Duas consequências práticas que o livro vai repetir:

1. **Programa externo (o caminho do Capítulo 2)**: você precisa *conectar* ao SE (ou iniciá-lo), rodar numa thread **STA** e instalar um **message filter**, porque o SE responde "estou ocupado" quando está recalculando ou mostrando um diálogo. Detalhes no Capítulo 3.
2. **Add-in (Capítulo 10)**: o SE carrega a sua DLL e entrega o `Application` em `OnConnection`. Não há conexão, nem filtro. (O `SolidEdgeConnector.Attach` do repositório, em `../src/AutoEDM.Core/Com/SolidEdgeConnector.cs`, existe exatamente para esse caso e **não** libera o `Application`, que pertence ao SE.)

Para o resto deste capítulo o que importa é isto: **tudo o que você vai usar é um membro de algum tipo do typelib**, e os tipos se ligam em árvore.

### 1.2 As type libraries: de onde vêm os nomes

O SE publica seu modelo em várias typelibs. Cada uma tem a sua cor nos diagramas deste livro. As contagens abaixo vêm do índice da skill (`python .claude/skills/solid-edge-com/scripts/apiq.py stats`, build SE 2026) e dão a ordem de grandeza; não precisa decorar.

| Typelib | Cor | O que mora lá (exemplos) | Tipos |
|---|---|---|---|
| `SolidEdgeFramework` | azul | `Application`, `Documents`, `SolidEdgeDocument`, `SelectSet`, `Variables`, `PropertySets`, `Reference`, `AddIns` | 465 |
| `SolidEdgeFrameworkSupport` | azul tracejado | 2D e cotas compartilhados: `Lines2d`, `Circles2d`, `Arcs2d`, `Dimensions`, `Dimension` | 348 |
| `SolidEdgePart` | laranja | `PartDocument`, `SheetMetalDocument`, `Models`, `Model`, `ProfileSets`, `Profile`, `RefPlanes`, `Holes`, `HoleDataCollection` | 1091 |
| `SolidEdgeGeometry` | roxo | `Body`, `Faces`, `Face`, `Edges`, `Edge`, `Vertices`, `Vertex` | 74 |
| `SolidEdgeAssembly` | verde | `AssemblyDocument`, `Occurrences`, `Occurrence`, `Relations3d` | 363 |
| `SolidEdgeDraft` | ciano | `DraftDocument`, `Sheets`, `Sheet`, `DrawingViews`, `DrawingView` | 276 |
| `SolidEdgeConstants` | (enums) | só enums (754), ex.: `DocumentTypeConstants` | 754 |

Duas observações que evitam confusão mais tarde:

- **O mesmo conceito pode estar numa typelib que você não esperava.** `Dimensions` (cotas) está em `FrameworkSupport`, não em `Draft`; `Lines2d` serve a peça *e* o desenho. Por isso o mapa tem um azul tracejado.
- **O tipo devolvido por uma propriedade nem sempre vem tipado.** Em vários pontos o typelib declara `IDispatch` (ex.: `Application.ActiveDocument`, `SolidEdgeDocument.Variables`, `Model.Body`). Em late binding isso não atrapalha; só significa que *você* precisa saber qual é o tipo real, e é para isso que serve o mapa.

A regra de ouro do livro: **nenhum nome é inventado**. Antes de escrever um membro, confira-o:

```powershell
# a partir da raiz do repositório
python .claude/skills/solid-edge-com/scripts/apiq.py members Occurrence   # todos os membros de um tipo
python .claude/skills/solid-edge-com/scripts/apiq.py find "OccurrenceDocument"   # em quais tipos existe
python .claude/skills/solid-edge-com/scripts/apiq.py sig "Documents.Add"  # assinatura
```

O Capítulo 4 mostra o laço completo de descoberta. Por ora, saiba que cada seta do mapa abaixo foi conferida assim: "a propriedade existe **no tipo pai**".

### 1.3 O mapa mental: a árvore de objetos

![Mapa mental da API do Solid Edge](livro-api-se/img/cap01-mapa-mental.svg)

*Figura 1.3. Tudo parte de `Application`. Cada seta é uma propriedade ou método do pai que devolve o filho. Os números vermelhos marcam onde o caminho real difere do intuitivo.*

Como ler o mapa:

- **De cima para baixo.** `Application` → `Documents` → um documento de um dos tipos → as coleções daquele tipo.
- **Coleção → item.** Quase toda coleção tem `Count` e `Item(i)`, com **base 1** (`Item(1)` é o primeiro). Ex.: `Models.Item(1)`, `Occurrences.Item(i)`.
- **Quatro famílias de documento**, cada uma com a sua árvore: *peça* (`PartDocument`, `SheetMetalDocument`; mesma árvore, typelib `SolidEdgePart`), *montagem*, *desenho* e, abaixo de tudo, os membros comuns de `SolidEdgeDocument` (`Variables`, `Properties`, `SelectSet`, `Windows`).
- **A geometria (roxo) só se alcança por dentro da peça**: `Model.Body`. Isso é o ponto 1 abaixo.

#### As armadilhas de navegação

São os caminhos onde a intuição erra. Cada uma é um erro que já aconteceu; os capítulos entre parênteses explicam em profundidade.

| Nº | A armadilha | O caminho certo | Confiança |
|---|---|---|---|
| 1 | "O corpo é filho do documento." Não existe `PartDocument.Body`. | `PartDocument.Models.Item(1).Body` | ✅ medido (`docs/MEMORIA_SOLID_EDGE_COM.md`, "Percorrer faces"); ausência de `Body` em `PartDocument` confirmada no índice |
| 2 | "A montagem tem `Models`." Não tem. `AssemblyDocument` expõe `Occurrences`. | `Occurrence.OccurrenceDocument.Models.Item(1).Body`; releia as faces na hora de usar | ✅ medido (`references/assembly-relations.md`, Trap 5) |
| 3 | "`DraftDocument.Sheets` são as folhas do desenho." Num documento novo são **6**: trabalho, fundos e "2D Model". | Separe por `Sections` (tipo 0 = trabalho) | ✅ medido (SE 2026, `references/draft-properties-events.md`) |
| 4 | "`Body.Faces` é uma propriedade simples." Leva um parâmetro (tipo de consulta). | `body.Faces[1]` (1 = `igQueryAll`); `igQueryPlane` = 6, `igQueryCylinder` = 10 | ✅ medido |
| 5 | "As cotas de uma vista estão em `DrawingView`." Não há `Dimensions` ali. | `Sheet.Dimensions`; a vista aparece via `Dimension.GetRelated` | 📘 ausência confirmada no índice; ✅ `GetRelated` (ver 1.4) |
| 6 | "`ProfileSets.Add` cria um esboço da modelagem em uso." Cria esboço **ordenado**, mesmo em peça síncrona. | Não usar em operação síncrona (Capítulo 5) | ✅ medido (`CLAUDE.md` do projeto, `references/modeling-recipes.md`) |
| 7 | "Furo é tudo em `Holes`." Os *dados* do furo vivem no **documento** (`HoleDataCollection`), o recurso no `Model` (`Holes`). | `doc.HoleDataCollection` + `Model.Holes.AddSync(...)` (Capítulo 6) | ✅ medido (Log 045) para o conjunto; 📘 posição das duas coleções no índice |

Mais dois detalhes que o mapa mostra e que valem uma frase:

- `Application.ActiveDocument` devolve um `IDispatch`: **o tipo real só se descobre por `.Type`** (1 = peça, 2 = desenho, 3 = montagem, 4 = chapa; ver `apiq.py enum DocumentTypeConstants`). Só depois você escolhe o ramo do mapa.
- `Occurrence` também tem uma propriedade `Body` (e `SubOccurrence.Body`) no typelib 📘. Este livro usa o caminho medido, `OccurrenceDocument.Models.Item(1).Body`, e trata `Occurrence.Body` como não verificado (assunto do Capítulo 8).

### 1.4 As 3 perguntas para achar qualquer objeto

Diante de um objeto que você quer alcançar, pergunte, na ordem:

1. **De quem ele é filho?** Qual objeto *tem* uma propriedade que o devolve? (No mapa, a seta que chega nele.)
2. **Por qual coleção?** Ele vem de um `Item(i)`, de uma propriedade direta ou de um método com parâmetro (como `Faces[1]`)? Qual o tipo de consulta?
3. **Qual documento e ambiente?** Em que *tipo* de documento ele vive (peça, montagem, desenho)? Ele está no documento ativo, num documento aberto, ou dentro de uma ocorrência? E, na peça, o ambiente é síncrono ou ordenado?

Responder as três é montar o caminho. A figura resume os três exemplos que seguem:

![Três caminhos até o objeto](livro-api-se/img/cap01-tres-caminhos.svg)

*Os três exemplos trabalhados: faces de uma peça numa montagem, cotas de uma vista, uma variável.*

Todos os trechos assumem `dynamic app` já conectado (Capítulo 2) e as convenções do livro: metros, coleções base 1.

#### Exemplo 1 — As faces de uma peça que está dentro de uma montagem

1. *De quem é filho?* A `Face` é filha de um `Body`; o `Body` é filho de um `Model`; o `Model` vem de `Models` da **peça**. A peça, por sua vez, é o `OccurrenceDocument` de uma `Occurrence` da montagem.
2. *Por qual coleção?* `Occurrences.Item(i)` → `Models.Item(1)` → `Faces[1]` → `Item(k)`.
3. *Qual documento?* A montagem ativa (`Type == 3`); depois, a peça.

```csharp
dynamic asm = app.ActiveDocument;                 // precisa ser Type == 3 (montagem)
if ((int)asm.Type != 3) throw new InvalidOperationException("Abra uma montagem.");

dynamic occ  = asm.Occurrences.Item(1);           // 1ª ocorrência (base 1)
dynamic part = occ.OccurrenceDocument;            // a PEÇA da ocorrência
dynamic body = part.Models.Item(1).Body;          // o corpo mora no Model, não no documento
dynamic faces = body.Faces[1];                    // 1 = igQueryAll (parâmetro, não propriedade)
int n = faces.Count;
dynamic face0 = faces.Item(1);                    // 1ª face
Console.WriteLine((string)occ.Name + ": " + n + " faces");
```

O que pode dar errado:

- ⚠️ **armadilha**: ler as faces, mudar a montagem (adicionar relação, reabrir) e usar a `Face` guardada. Sintoma: `E_FAIL` em `CreateReference(occ, face)` ou em `face.Vertices`. Causa: o proxy ficou velho. Correção: **releia `Body.Faces` imediatamente antes de usar** ✅ (`references/assembly-relations.md`, Trap 5).
- Se o usuário *selecionou* a face na tela, não precisa navegar: `SelectSet.Item(i)` devolve um `Reference`; `.Object` é a `Face` e `.ImmediateParent` é a `Occurrence` dona ✅ (`docs/MEMORIA_SOLID_EDGE_COM.md`, seção 2.4/seleção). Capítulo 7.
- Uma peça de superfície/malha pode não ter `Model` com `Body` utilizável; confira `Models.Count` antes (Capítulo 7).

#### Exemplo 2 — As cotas de uma vista de desenho

1. *De quem é filha?* Uma `Dimension` é filha de `Dimensions`, que é filha da **`Sheet`**, não da `DrawingView` (conferido no índice: `DrawingView` não tem `Dimensions`).
2. *Por qual coleção?* `ActiveSheet` → `Dimensions` → `Item(d)`. A vista só entra na história pelos objetos *relacionados* à cota.
3. *Qual documento?* O desenho (`Type == 2`); lembre que a "folha" que você quer é uma folha de **trabalho**.

```csharp
dynamic draft = app.ActiveDocument;               // Type == 2
dynamic sheet = draft.ActiveSheet;                // folha ativa
dynamic dims  = sheet.Dimensions;                 // cotas da FOLHA (não da vista)
int nd = dims.Count;
for (int d = 1; d <= nd; d++)
{
    dynamic dim = dims.Item(d);
    Console.WriteLine("cota " + d + " = " + (double)dim.Value);   // metros; ângulo em radianos
}
```

Para saber **a qual vista** uma cota pertence, use `Dimension.GetRelatedCount(out n)` e `GetRelated(i, out obj, out x, out y, out z, out kp)` (6 parâmetros 📘). O objeto relacionado é um `Reference` cujo `.Object` é um `DVLine2d` (linha da vista), e este tem `.DrawingView` 📘. ⚠️ **armadilha** ✅ medido (SE 2023, `references/draft-properties-events.md`): `GetRelated` precisa do objeto `Dimension` **tipado** (interop `SolidEdgeFrameworkSupport.Dimension`); com `dynamic`, o `out` de `IDispatch` falha com `DISP_E_TYPEMISMATCH`. O código completo fica para o Capítulo 9.

#### Exemplo 3 — O valor de uma variável da peça

1. *De quem é filha?* `variable` é filha de `Variables`; `Variables` é de `SolidEdgeDocument` (herança: vale para peça, montagem e desenho).
2. *Por qual coleção?* `Variables.Item(i)`; `Count` diz quantas.
3. *Qual documento?* Qualquer um que tenha variáveis; aqui, a peça ativa.

```csharp
dynamic doc = app.ActiveDocument;
dynamic vars = doc.Variables;                     // IDispatch no typelib; tipo real: Variables (Framework)
int nv = vars.Count;
for (int i = 1; i <= nv; i++)
{
    dynamic v = vars.Item(i);
    // Value é double. Para comprimento, METROS. Leia o Value; nunca "parseie" o Formula.
    Console.WriteLine((string)v.Name + " = " + (double)v.Value);
}
```

✅ medido: "leia `Value`, nunca interprete `Formula`; o `Formula` de uma constante volta vazio" (`.claude/skills/solid-edge-com/SKILL.md`, regras de ouro; `references/variables.md` no Capítulo 6).

### 1.5 Roteiro de estudo

![Roteiro de estudo do livro](livro-api-se/img/cap01-roteiro.svg)

*Cinco partes, doze capítulos e apêndices. Cada etapa termina com algo que você roda no SE.*

Como usar: leia os Capítulos 1 a 3 em ordem. O 4 ensina a descobrir sozinho o que o livro não cobre. Depois escolha a trilha: peça (5, 6), geometria (7), montagem (8), desenho (9), botão no SE (10). O 11 é consulta para quando algo falhar e o 12 junta tudo.

### Resumo

- O SE é um **programa** que expõe objetos por **COM**; seu código fala com eles por **proxies** (`IDispatch`/`dynamic` para chamar por nome).
- Todos os nomes vêm das **type libraries** (Framework, FrameworkSupport, Part, Geometry, Assembly, Draft, Constants); cada uma tem uma cor neste livro.
- Tudo parte de `Application`: `Documents` leva a quatro famílias de documento, cada uma com a sua árvore; `Variables`, `Properties`, `SelectSet` são comuns a todas.
- **Coleções são base 1** e quase sempre têm `Count` e `Item(i)`.
- O corpo (`Body`) **não** é filho do documento: `PartDocument.Models.Item(1).Body`. Na montagem, passe por `Occurrence.OccurrenceDocument`.
- Cotas estão em `Sheet.Dimensions`, não na `DrawingView`; `DraftDocument.Sheets` mistura folhas de trabalho, de fundo e "2D Model".
- Para achar qualquer objeto: **de quem é filho? qual coleção? qual documento/ambiente?**
- Antes de escrever um membro, confira com `apiq.py members <Tipo>`.

### Exercícios

1. Com o SE fechado, rode `apiq.py members Application` e liste cinco propriedades que devolvem outro objeto. Em que typelib está cada uma?
2. Pegue `apiq.py members PartDocument` e procure `Body`, `Faces` e `Holes`. O que você conclui sobre onde esses objetos moram? Compare com o ponto 1 e o ponto 7 da tabela de armadilhas.
3. No mapa, trace o caminho até `Relations3d` de uma montagem e, em seguida, até o `Name` da `Occurrence` de uma relação. Que pergunta (das três) decide cada passo?
4. Abra o SE com uma peça e uma montagem e escreva, no papel, o `Type` esperado de `ActiveDocument` em cada caso; confira no Capítulo 2 quando tiver o programa rodando.
5. Releia o Exemplo 2: por que a mesma cota "não sabe" a que vista pertence sem o `GetRelated`? Que objeto do mapa guarda a ligação entre cota e vista?

## Capítulo 2 — Preparando o ambiente e o primeiro programa

**Neste capítulo** você monta um projeto C# mínimo, escreve o "Hello SE" (conecta a um Solid Edge já aberto ou inicia um novo, lê a versão, lista os documentos e mostra o documento ativo com o seu tipo) e aprende o que foi **medido** sobre conectar: a chamada que pode travar quase 30 s, o `Activator.CreateInstance` que abre uma instância oculta e os tempos de cada operação.

Mapa local:

```mermaid
graph TD
  A[Application] --> V[Version / Name / ProcessID / Visible]
  A --> D[Documents]
  D --> C[Count]
  D --> I["Item(i)"]
  I --> N["Name / FullName / Type"]
  A --> AD[ActiveDocument]
  AD --> T["Type: 1 peça, 2 desenho, 3 montagem, 4 chapa"]
```

### 2.1 O projeto

Você precisa do .NET (SDK) e do Solid Edge 2023 ou 2026 (64 bits) instalado e licenciado. Crie uma pasta `HelloSE` com o `HelloSE.csproj` abaixo e um `Program.cs` (seção 2.4).

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <!-- net472: o mesmo runtime que roda dentro do SE. net8.0-windows: .NET moderno. -->
    <TargetFrameworks>net472;net8.0-windows</TargetFrameworks>
    <!-- x64 é obrigatório: um processo de 32 bits não conecta no SE. -->
    <PlatformTarget>x64</PlatformTarget>
    <Platforms>x64</Platforms>
    <RootNamespace>HelloSE</RootNamespace>
    <AssemblyName>HelloSE</AssemblyName>
  </PropertyGroup>

  <!-- 'dynamic' (late binding) precisa de Microsoft.CSharp. No net8 ele já vem no runtime. -->
  <ItemGroup Condition="'$(TargetFramework)'=='net472'">
    <Reference Include="Microsoft.CSharp" />
  </ItemGroup>

</Project>
```

Por que cada linha:

- **`net472;net8.0-windows`**: o mesmo código compila nos dois. `net472` é o runtime que o SE usa para hospedar add-ins; `net8.0-windows` é o .NET moderno. (O `AutoEDM.Core` do repositório faz o mesmo: `../src/AutoEDM.Core/AutoEDM.Core.csproj`.)
- **`PlatformTarget` x64**: ✅ medido, um processo de 32 bits não conecta no SE (`.claude/skills/solid-edge-com/SKILL.md`).
- **`Microsoft.CSharp`** só no `net472`: é o assembly que implementa `dynamic`. No .NET 8 ele já vem no runtime.

Compile e rode:

```powershell
dotnet build -c Release
.\bin\Release\net472\HelloSE.exe            # só anexa; se não houver SE aberto, avisa
.\bin\Release\net472\HelloSE.exe --start    # anexa; se não houver SE, inicia um visível
.\bin\Release\net472\HelloSE.exe --start --quit   # idem, e fecha o SE se FOI ELE que iniciou
```

> O código deste capítulo foi compilado com o SDK 10 para `net472` e `net8.0-windows` (0 erros, 0 avisos), mas **não foi executado contra um SE** na escrita do livro. Os comportamentos do SE citados vêm das medições registradas em `../.claude/skills/solid-edge-com/references/connecting.md`.

### 2.2 Late binding x early binding (só a escolha)

| | Late binding (`dynamic`) | Early binding (interops) |
|---|---|---|
| Referências no projeto | nenhuma (só `Microsoft.CSharp` no net472) | DLLs `interop.SolidEdge*Lib.dll` que acompanham o SE |
| Erro de nome | só em tempo de execução | em tempo de compilação |
| IntelliSense | não | sim |
| Quando usar neste livro | **padrão** | só onde o capítulo pede |

O livro usa `dynamic` porque o mesmo código compila com e sem o SDK instalado. A mecânica de interop (e como usar early binding no .NET 10) fica no Capítulo 4. Um aviso que vale já: com `dynamic`, **um erro de digitação só aparece quando a linha roda** (`RuntimeBinderException`, Capítulo 3).

### 2.3 Como conectar: ROT, `GetActiveObject` e iniciar um SE novo

Um SE aberto se registra numa tabela do Windows, a **ROT** (Running Object Table). Conectar a ele é pedir à ROT o objeto registrado com o ProgID `SolidEdge.Application`:

- No .NET Framework existia `Marshal.GetActiveObject`. **No .NET moderno ele não existe.** A solução é chamar o Windows diretamente (P/Invoke): `CLSIDFromProgID` (ole32) e `GetActiveObject` (oleaut32). É o que `ComInterop` faz no repositório (`../src/AutoEDM.Core/Com/ComInterop.cs`) e o código da seção 2.4 repete.
- ✅ medido (SE 2026, .NET 10): `CLSIDFromProgID("SolidEdge.Application")` leva 1–2 ms e devolve `{ded89db0-45b6-11ce-b307-0800363a1e02}`.
- Se não houver SE na ROT, a chamada lança `COMException` com `MK_E_UNAVAILABLE (0x800401E3)`. **Isso não é erro**: significa "o SE não está aberto".

Para **iniciar** um SE novo usa-se `Type.GetTypeFromProgID` + `Activator.CreateInstance`. E aqui mora a armadilha mais perigosa.

![Fluxo de conexão do Hello SE](livro-api-se/img/cap02-fluxo-conexao.svg)

*O fluxo do programa: filtro e STA primeiro; ROT; só inicia um SE se a ROT estiver vazia e o usuário pediu.*

#### O que foi medido (e por que o programa é assim)

**1. `GetActiveObject` pode travar, e o message filter não ajuda.** ✅ medido (SE 2026 build 226.00.08.004, `connecting.md`): ficou **~28 s em três execuções seguidas** e depois passou a responder em **5 ms**. Durante a trava o filtro registrou 0 chamadas, 0 retentativas, 0 desistências, porque um filtro só é consultado quando o servidor *rejeita*; travar não é rejeitar. Mover a chamada para uma thread MTA também **não** resolveu. A causa raiz **não foi estabelecida**. O que se sabe é a defesa: não deixar a trava virar um processo pendurado em silêncio. O Hello SE usa uma thread de fundo (vigia) que avisa após 5 s e encerra o programa após 90 s (folga sobre os 28 s medidos).

**2. `Activator.CreateInstance` NÃO anexa: inicia uma instância oculta.** ✅ medido (`connecting.md`). Na trava acima foi usado um "plano B" com ProgID, supondo que o SE fosse de instância única. O resultado:

| | antes | depois do `CreateInstance` |
|---|---|---|
| PIDs de `Edge.exe` | `[29076]` | `[29076, 19632]` |
| `Application.Visible` | | **`False`** |
| `MainWindowTitle` do PID novo | | vazio |

O objeto devolvido era um `Application` completo: 61 chamadas de teste (criar documentos, extrudar, medir faces) rodaram **numa segunda instância invisível**, e o usuário não viu nada se mexer. A instância fantasma ainda **sobreviveu ao programa**. Moral: ⚠️ **armadilha**: sintoma "tudo funciona, mas nada aparece na tela do usuário" → causa: `CreateInstance` abriu outro SE → correção: anexe **só** por `GetActiveObject`, e confira PID novo e `Visible`. Iniciar um SE é aceitável, mas **de propósito** e com `Visible = true`; sem isso ele roda sem janela.

**3. Tempos medidos** (SE 2026, `connecting.md`):

| chamada | tempo |
|---|---|
| `CLSIDFromProgID` | 1–2 ms |
| `GetActiveObject` (normal) | 5 ms |
| `GetActiveObject` (a trava) | ~28 000 ms |
| `Application.Name` (primeira chamada) | ~85 ms |
| maioria das leituras de propriedade | 0–20 ms |
| `Documents.Add(...)` | 400–3 800 ms |
| `SaveAs` | 120–900 ms |

`Documents.Add` levar alguns segundos é **normal**, não é trava.

**4. O message filter e a thread STA.** O SE é um servidor COM de thread única. Quando está recalculando ou mostrando um diálogo modal ele *rejeita* chamadas (`RPC_E_CALL_REJECTED`); o filtro manda o COM tentar de novo. Regras: registrar com `CoRegisterMessageFilter` **na mesma thread STA** que fala com o SE (`[STAThread]` em `Main`), tratar **os dois** motivos de rejeição (`SERVERCALL_RETRYLATER` e `SERVERCALL_REJECTED`) e **desistir depois de um tempo**, ou um modal pendura você para sempre. Honestidade da medição: em seis execuções o filtro registrou e revogou corretamente, mas os contadores ficaram em zero (SE ocioso, sem modal), então o **caminho de retentativa nunca foi exercitado** ali. Mantenha o filtro, mas "funcionou" não prova que a lógica de retry está certa. A teoria completa fica no Capítulo 3.

### 2.4 "Hello SE" completo

Um único arquivo, `Program.cs`. Ele implementa: ROT com vigia, início opcional, rede de segurança contra instância fantasma, message filter, salvar e restaurar `DisplayAlerts`, leitura de `Application`, `Documents` e `ActiveDocument`, e o tipo real do objeto.

```csharp
using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;

namespace HelloSE
{
    internal static class Program
    {
        private const string ProgId = "SolidEdge.Application";
        private const uint MK_E_UNAVAILABLE = 0x800401E3;   // nada registrado na ROT = SE fechado

        // [STAThread] é obrigatório: o SE é um servidor COM de thread única (STA) e o
        // message filter só vale na thread que o registrou.
        [STAThread]
        private static int Main(string[] args)
        {
            bool allowStart = args.Contains("--start");   // iniciar um SE se não houver nenhum aberto
            bool quitAtEnd = args.Contains("--quit");     // fechar o SE, mas só se FOMOS NÓS que o iniciamos

            int[] edgeBefore = EdgePids();
            OleMessageFilter.Register();
            object appObj = null;
            bool startedByUs = false;
            try
            {
                // 1) Já existe um SE aberto? Pergunte à ROT (Running Object Table).
                Console.WriteLine("Procurando um Solid Edge aberto (ROT)...");
                appObj = AttachWithWatchdog(warnAfterSeconds: 5, giveUpSeconds: 90);

                if (appObj == null)
                {
                    if (!allowStart)
                    {
                        Console.WriteLine("Nenhum Solid Edge aberto. Abra o SE ou rode de novo com --start.");
                        return 1;
                    }
                    // 2) Não há SE aberto E o usuário pediu: inicia um novo, visível.
                    appObj = StartNew();
                    startedByUs = true;
                }

                dynamic app = appObj;
                if (!startedByUs) CheckNotPhantom(app, edgeBefore);

                using (new AppState(app))        // salva DisplayAlerts, desliga, restaura no fim
                {
                    Report(app);
                }

                if (startedByUs && quitAtEnd)
                {
                    Console.WriteLine("Fechando o SE que este programa iniciou (--quit).");
                    app.Quit();
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERRO: " + ex.GetType().Name + " 0x" + ex.HResult.ToString("X8") + " - " + ex.Message);
                return 2;
            }
            finally
            {
                if (appObj != null && Marshal.IsComObject(appObj))
                {
                    try { Marshal.FinalReleaseComObject(appObj); } catch { /* ignora */ }
                }
                OleMessageFilter.Revoke();
            }
        }

        // ---------------------------------------------------------------- conectar

        /// <summary>
        /// GetActiveObject com vigia. Medido: ele já travou ~28 s sem erro nenhum (e o message
        /// filter não vê isso, porque travar não é "rejeitar"). Em vez de deixar o processo
        /// pendurado em silêncio, uma thread de fundo avisa e, no limite, encerra o programa.
        /// Devolve null se o SE não estiver aberto (MK_E_UNAVAILABLE).
        /// </summary>
        private static object AttachWithWatchdog(int warnAfterSeconds, int giveUpSeconds)
        {
            using (var done = new ManualResetEventSlim(false))
            {
                var watchdog = new Thread(() =>
                {
                    if (done.Wait(TimeSpan.FromSeconds(warnAfterSeconds))) return;
                    Console.WriteLine("  ...GetActiveObject esta demorando (ja foi medido ~28 s). Aguardando.");
                    if (done.Wait(TimeSpan.FromSeconds(giveUpSeconds - warnAfterSeconds))) return;
                    Console.WriteLine("  Desisti apos " + giveUpSeconds + " s. NAO vou iniciar outro SE como plano B.");
                    Environment.Exit(3);
                }) { IsBackground = true };
                watchdog.Start();

                var sw = Stopwatch.StartNew();
                try
                {
                    object app = ComInterop.GetActiveObject(ProgId);
                    Console.WriteLine("  encontrado em " + sw.ElapsedMilliseconds + " ms.");
                    return app;
                }
                catch (COMException ex) when ((uint)ex.HResult == MK_E_UNAVAILABLE)
                {
                    Console.WriteLine("  ROT vazia (" + sw.ElapsedMilliseconds + " ms): SE nao esta aberto.");
                    return null;
                }
                finally { done.Set(); }
            }
        }

        /// <summary>
        /// Inicia um SE novo. Só chegamos aqui se a ROT estava vazia. Sem Visible = true ele
        /// roda sem janela e "nada acontece" na tela.
        /// </summary>
        private static object StartNew()
        {
            Console.WriteLine("Iniciando um Solid Edge novo (pode levar varios segundos)...");
            Type t = Type.GetTypeFromProgID(ProgId, false);
            if (t == null)
                throw new InvalidOperationException("ProgID " + ProgId + " nao registrado: o SE esta instalado nesta maquina?");
            object app = Activator.CreateInstance(t);
            ((dynamic)app).Visible = true;
            return app;
        }

        /// <summary>
        /// Rede de segurança contra o "SE fantasma": se, ao ANEXAR, apareceu um Edge.exe novo, ou
        /// se o Application está invisível, estamos numa instância que o usuário não vê.
        /// </summary>
        private static void CheckNotPhantom(dynamic app, int[] edgeBefore)
        {
            int[] spawned = EdgePids().Except(edgeBefore).ToArray();
            if (spawned.Length > 0)
                throw new InvalidOperationException("Conectei numa instancia NOVA (PID " + string.Join(",", spawned) + "), nao na do usuario.");
            if (!(bool)app.Visible)
                Console.WriteLine("  AVISO: Application.Visible == False. Pode ser uma instancia oculta.");
        }

        private static int[] EdgePids() => Process.GetProcessesByName("Edge").Select(p => p.Id).ToArray();

        // ---------------------------------------------------------------- ler

        private static void Report(dynamic app)
        {
            Console.WriteLine();
            Console.WriteLine("Application.Name      = " + (string)app.Name);
            Console.WriteLine("Application.Version   = " + (string)app.Version);
            Console.WriteLine("Application.ProcessID = " + (int)app.ProcessID);
            Console.WriteLine("Application.Visible   = " + (bool)app.Visible);

            dynamic docs = app.Documents;
            int n = (int)docs.Count;
            Console.WriteLine("Documents.Count       = " + n);
            for (int i = 1; i <= n; i++)               // coleções COM começam em 1
            {
                dynamic d = docs.Item(i);
                Console.WriteLine("  [" + i + "] " + (string)d.Name + "  (" + DocTypeName((int)d.Type) + ")  " + (string)d.FullName);
            }

            // ActiveDocument é IDispatch: só o tempo de execução sabe o tipo. Sem documento
            // aberto pode vir null OU lançar exceção (não foi medido qual) - trate os dois.
            dynamic active = null;
            try { active = app.ActiveDocument; } catch (COMException) { }
            if (active == null)
            {
                Console.WriteLine("ActiveDocument        = (nenhum)");
                return;
            }
            int type = (int)active.Type;
            Console.WriteLine("ActiveDocument        = " + (string)active.Name);
            Console.WriteLine("  .Type               = " + type + " (" + DocTypeName(type) + ")");
            Console.WriteLine("  tipo real (typelib) = " + RealTypeName((object)active));
        }

        /// <summary>Valores de DocumentTypeConstants (conferidos com apiq.py enum).</summary>
        private static string DocTypeName(int t)
        {
            switch (t)
            {
                case 1: return "igPartDocument";
                case 2: return "igDraftDocument";
                case 3: return "igAssemblyDocument";
                case 4: return "igSheetMetalDocument";
                case 6: return "igWeldmentDocument";
                case 7: return "igWeldmentAssemblyDocument";
                case 8: return "igSyncPartDocument";
                case 9: return "igSyncSheetMetalDocument";
                case 10: return "igSyncAssemblyDocument";
                default: return "outro (" + t + ")";
            }
        }

        // ---------------------------------------------------------------- tipo real

        // Só os dois primeiros slots da vtable do IDispatch bastam e são seguros: vêm logo após IUnknown.
        [ComImport, Guid("00020400-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDispatchLite
        {
            [PreserveSig] int GetTypeInfoCount(out uint pctinfo);
            [PreserveSig] int GetTypeInfo(uint iTInfo, int lcid, out ITypeInfo ppTInfo);
        }

        /// <summary>Pergunta ao PRÓPRIO objeto quem ele é: "Interface (TypeLib)". Um __ComObject não diz nada.</summary>
        private static string RealTypeName(object comObject)
        {
            try
            {
                ((IDispatchLite)comObject).GetTypeInfo(0, 0, out ITypeInfo ti);
                ti.GetDocumentation(-1, out string name, out _, out _, out _);
                ti.GetContainingTypeLib(out ITypeLib lib, out _);
                lib.GetDocumentation(-1, out string libName, out _, out _, out _);
                return name + " (" + libName + ")";
            }
            catch (Exception ex) { return "<indisponivel: " + ex.Message + ">"; }
        }
    }

    /// <summary>
    /// Guarda o estado da aplicação e o restaura no Dispose. DisplayAlerts = false evita
    /// que um diálogo modal pendure a automação. Medido: o valor original era True.
    /// </summary>
    internal sealed class AppState : IDisposable
    {
        private readonly dynamic _app;
        private readonly bool _alerts;

        public AppState(dynamic app)
        {
            _app = app;
            _alerts = (bool)app.DisplayAlerts;
            app.DisplayAlerts = false;
        }

        public void Dispose()
        {
            try { _app.DisplayAlerts = _alerts; } catch { /* o SE pode ter sido fechado */ }
        }
    }

    // ------------------------------------------------------------------ COM de baixo nível

    /// <summary>
    /// Marshal.GetActiveObject não existe no .NET moderno. Reimplementado com P/Invoke
    /// (CLSIDFromProgID + GetActiveObject), que funciona no net472 e no net8.
    /// </summary>
    internal static class ComInterop
    {
        [DllImport("ole32.dll", PreserveSig = true)]
        private static extern int CLSIDFromProgID([MarshalAs(UnmanagedType.LPWStr)] string progId, out Guid clsid);

        // PreserveSig = false: HRESULT de falha vira COMException (MK_E_UNAVAILABLE = SE fechado).
        [DllImport("oleaut32.dll", PreserveSig = false)]
        private static extern void GetActiveObject(ref Guid rclsid, IntPtr pvReserved,
            [MarshalAs(UnmanagedType.IUnknown)] out object ppunk);

        public static object GetActiveObject(string progId)
        {
            int hr = CLSIDFromProgID(progId, out Guid clsid);
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);   // ex.: ProgID nao registrado
            GetActiveObject(ref clsid, IntPtr.Zero, out object result);
            return result;
        }
    }

    [ComImport, Guid("00000016-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IOleMessageFilter
    {
        [PreserveSig] int HandleInComingCall(int dwCallType, IntPtr hTaskCaller, int dwTickCount, IntPtr lpInterfaceInfo);
        [PreserveSig] int RetryRejectedCall(IntPtr hTaskCallee, int dwTickCount, int dwRejectType);
        [PreserveSig] int MessagePending(IntPtr hTaskCallee, int dwTickCount, int dwPendingType);
    }

    /// <summary>
    /// Message filter mínimo (a teoria fica no Capítulo 3). Quando o SE está ocupado ou com um
    /// diálogo modal ele REJEITA a chamada; o filtro manda o COM tentar de novo. Trata os DOIS
    /// motivos de rejeição e desiste depois de um tempo, senão um modal pendura você para sempre.
    /// </summary>
    internal sealed class OleMessageFilter : IOleMessageFilter
    {
        private const int SERVERCALL_ISHANDLED = 0;
        private const int SERVERCALL_REJECTED = 1;
        private const int SERVERCALL_RETRYLATER = 2;
        private const int PENDINGMSG_WAITDEFPROCESS = 2;
        private const int GiveUpAfterMs = 30000;
        private static OleMessageFilter _instance;   // mantém o objeto vivo para o GC

        [DllImport("ole32.dll")]
        private static extern int CoRegisterMessageFilter(IOleMessageFilter newFilter, out IOleMessageFilter oldFilter);

        /// <summary>Instala na thread ATUAL (que tem de ser a STA que fala com o SE).</summary>
        public static void Register()
        {
            _instance = new OleMessageFilter();
            int hr = CoRegisterMessageFilter(_instance, out _);
            if (hr != 0) throw new COMException("Falha ao registrar o message filter.", hr);
        }

        public static void Revoke() => CoRegisterMessageFilter(null, out _);

        int IOleMessageFilter.HandleInComingCall(int t, IntPtr h, int tick, IntPtr info) => SERVERCALL_ISHANDLED;

        int IOleMessageFilter.RetryRejectedCall(IntPtr h, int tick, int rejectType)
        {
            if (rejectType != SERVERCALL_RETRYLATER && rejectType != SERVERCALL_REJECTED) return -1;
            if (tick >= GiveUpAfterMs) return -1;   // -1 = cancela: a chamada falha com RPC_E_CALL_REJECTED
            return 150;                             // >= 100: espera tantos ms e tenta de novo
        }

        int IOleMessageFilter.MessagePending(IntPtr h, int tick, int type) => PENDINGMSG_WAITDEFPROCESS;
    }
}
```

Pontos para ler com calma:

- **`AttachWithWatchdog`**: a única chamada que pode travar. Devolve `null` se o SE está fechado (`MK_E_UNAVAILABLE`); qualquer outro `COMException` (por exemplo ProgID não registrado) sobe como erro de verdade.
- **Sem plano B**: se a ROT estiver vazia, só inicia com `--start`. Compare com `SolidEdgeConnector.Connect(startIfNotRunning: true)` do repositório, que inicia por padrão (`../src/AutoEDM.Core/Com/SolidEdgeConnector.cs`): é a mesma ideia, mas aqui o início é um pedido explícito.
- **`CheckNotPhantom`**: depois de anexar, aparece um `Edge.exe` novo? O `Application` está invisível? Os dois são os sintomas da instância fantasma.
- **`Application.ProcessID`**: existe no typelib 📘 (`Application.ProcessID`, 0 parâmetros, `int`) e ajuda a dizer *em qual* `Edge.exe` você está.
- **Coleções base 1**: `for (int i = 1; i <= n; i++)`.
- **`Marshal.FinalReleaseComObject`** no `finally`: este programa obteve o objeto, então ele o libera. Um **add-in** *não* faz isso com o `Application` que recebe (Capítulo 10).
- O programa não usa comprimentos, então não há conversão de unidades aqui; a partir do Capítulo 5 todo valor vira metros por helpers `Mm(x) => x / 1000.0`.

O que pode dar errado:

| Sintoma | Causa provável | O que fazer |
|---|---|---|
| "Nenhum Solid Edge aberto" mas há um aberto | processo de 32 bits, ou o SE de outro usuário/elevação (sessões diferentes não compartilham a ROT) | compile x64; rode no mesmo usuário e no mesmo nível de privilégio |
| Fica parado no "Procurando..." | a trava de `GetActiveObject` | espere até 90 s; o vigia avisa em 5 s |
| `InvalidCastException`/`RuntimeBinderException` em `Application.Name` etc. | o objeto não é o `Application` (ProgID errado) | confira `SolidEdge.Application` |
| `RPC_E_CALL_REJECTED` | SE com diálogo modal aberto e o filtro desistiu em 30 s | feche o diálogo; tabela de erros no Capítulo 11 |
| "Conectei numa instância NOVA" | apareceu outro `Edge.exe` durante a conexão | investigar; não prossiga |

### 2.5 O que o programa enxerga

![O que o Hello SE enxerga](livro-api-se/img/cap02-o-que-o-programa-ve.svg)

*`Application` leva a `Documents` e a `ActiveDocument`; o `Type` do documento (um inteiro de `DocumentTypeConstants`) diz qual ramo do mapa do Capítulo 1 você deve seguir.*

- `Application.Documents.Count` conta os documentos abertos **pelo usuário**. Componentes carregados só por uma montagem não entram na lista ✅ medido (`references/variables.md`, seção "In an assembly").
- `Type` é `DocumentTypeConstants` (conferido com `apiq.py enum "^DocumentTypeConstants$"`): 1 `igPartDocument`, 2 `igDraftDocument`, 3 `igAssemblyDocument`, 4 `igSheetMetalDocument`, 6 `igWeldmentDocument`, 7 `igWeldmentAssemblyDocument`, 8 `igSyncPartDocument`, 9 `igSyncSheetMetalDocument`, 10 `igSyncAssemblyDocument`. O código do repositório trata chapa como 4 **ou** 9 (`ElectrodeRibbon.IsSheetMetalType`), e peça comum como 1. **Não medi** o `Type` que uma peça no ambiente síncrono devolve (1 ou 8); para o ambiente use `ModelingMode` (1 síncrono, 2 ordenado; Capítulo 5).
- `ActiveDocument` não tem tipo declarado (`IDispatch`). `RealTypeName` pergunta ao próprio objeto (`IDispatch.GetTypeInfo`) qual interface e qual typelib ele é. Exemplos medidos (`connecting.md`): `Documents.Add("SolidEdge.SheetMetalDocument")` devolve um `SheetMetalDocument` da typelib **`SolidEdgePart`**; `Application.ApplicationEvents` se declara `Application`. Adivinhar a typelib errada é causa comum de cast falho em early binding.
- Sem documento aberto, `ActiveDocument` pode vir `null` ou lançar `COMException`; o código trata os dois (não medi qual dos dois acontece).

### 2.6 Salvar e restaurar o estado da aplicação

Automação mexe no estado do SE; devolva-o como encontrou.

```csharp
bool alerts = (bool)app.DisplayAlerts;   // medido: era True
app.DisplayAlerts = false;               // um diálogo modal penduraria a automação
try { /* trabalho */ } finally { app.DisplayAlerts = alerts; }
```

✅ medido (`connecting.md`): `DisplayAlerts` é lido e escrito assim. No programa isso está encapsulado em `AppState` (um `IDisposable`). `Application.ScreenUpdating` e `Application.Interactive` existem no typelib 📘 (`apiq.py members Application`), mas **não foram medidos** neste livro; só mexa neles sabendo que vai ter de restaurar.

Duas regras de convivência, também de `connecting.md`:

- Leia `Documents.Count` antes de escrever qualquer coisa. Se for maior que 0, o usuário tem trabalho aberto: liste (`FullName`, só leitura) e pare, ou limite-se estritamente a documentos que **você** criou.
- Trabalhe em pasta de rascunho e num documento seu.

### Resumo

- Programa externo precisa **conectar**: ROT (`GetActiveObject`, via P/Invoke no .NET moderno) ou iniciar com `CreateInstance`.
- `MK_E_UNAVAILABLE (0x800401E3)` = "SE fechado", não é erro.
- ✅ `GetActiveObject` já travou ~28 s sem erro e sem o filtro perceber: use um vigia/timeout. Causa raiz não estabelecida.
- ✅ `Activator.CreateInstance` abre **outra** instância, oculta (`Visible = False`): nunca como plano B; iniciar só de propósito e com `Visible = true`.
- `[STAThread]` + message filter (os dois motivos de rejeição, com limite de tempo), na mesma thread.
- Compile em **x64**; `net472` e `net8.0-windows` servem; `dynamic` é o padrão do livro.
- `Application` → `Documents` → `Item(i)` (base 1) → `Type`; `ActiveDocument` é `IDispatch` e só o `Type` diz o ramo do mapa.
- Salve `DisplayAlerts`, restaure no fim; não mexa em documentos que o usuário abriu.

### Exercícios

1. Rode o Hello SE sem nenhum SE aberto, primeiro sem `--start`, depois com. Observe a mensagem, o tempo até o SE ficar visível e o `Visible` no relatório.
2. Com o SE aberto e uma peça ativa, rode sem argumentos. Compare `ActiveDocument.Type` com a tabela da seção 2.5. Repita com uma montagem e um desenho.
3. Abra uma peça e uma montagem e confira que `Documents.Count` é 2 e que `[1]`, `[2]` seguem a ordem de abertura (ou não: anote o que viu).
4. Com o SE aberto, abra um diálogo modal (por exemplo, "Abrir arquivo") e rode o programa. O que o filtro faz? Quanto tempo passa até a desistência?
5. Mude `Report` para mostrar também `app.ActiveEnvironment` (existe no typelib 📘, devolve `BSTR`) e anote o valor em cada ambiente do SE.

## Capítulo 3 — As regras do COM que derrubam iniciantes

**Neste capítulo.** Você vai aprender as regras de marshaling e de vida dos objetos que a API do Solid Edge (SE) impõe e que NÃO aparecem em nenhuma assinatura: metros e radianos, coleções base 1, parâmetros `[out]` (e por que o mesmo código devolve zeros num caminho e o valor certo em outro), arrays tipados no lugar de `object[]`, parâmetros opcionais, enums com tipos e valores traiçoeiros, o `RuntimeBinderException`, o status de uma feature, proxies que morrem e o filtro de mensagens do OLE. Cada regra segue o mesmo molde: **o que é → exemplo que FALHA (com o erro real) → exemplo que FUNCIONA → por quê.** Ao final, uma falha de COM deixa de ser mistério e vira uma consulta à tabela do Capítulo 11.

Versões: tudo que está marcado como medido foi observado no SE 2026 (build 226.00.08.004 x64, .NET 10) ou no SE 2023 (223.00.13.05); cada seção diz qual.

**Mapa local** — os objetos que aparecem neste capítulo:

```mermaid
graph TD
    App["Application"] --> Docs["Documents"]
    App --> AD["ActiveDocument"]
    App -.-> GGP["GetGlobalParameter<br/>[in,out] VARIANT"]
    AD --> PD["PartDocument"]
    AD --> AsmD["AssemblyDocument"]
    PD --> Models["Models"]
    PD --> HDC["HoleDataCollection<br/>Add: 21 parâmetros"]
    Models --> Model["Model"]
    Models -.-> AFEP["AddFiniteExtrudedProtrusion<br/>SAFEARRAY(IDispatch)"]
    Model --> Body["Body"]
    Body --> Faces["Faces(igQueryAll=1)"]
    Faces --> Face["Face"]
    Face -.-> GR["GetRange<br/>[in,out] SAFEARRAY(double) x 2"]
    Face --> Geo["Geometry (IDispatch)"]
    Geo --> Cyl["Cylinder.Radius"]
    Body --> Edges["Edges"]
    Edges --> Edge["Edge"]
    Edge -.-> GF["GetFaces<br/>[out] int, [in,out] Face[]"]
    AsmD --> Occs["Occurrences"]
    Occs --> Occ["Occurrence"]
    Occ -.-> GT["GetTransform<br/>[out] double x 6"]
    style GR fill:#fee2e2,stroke:#dc2626
    style GT fill:#fee2e2,stroke:#dc2626
    style GF fill:#fee2e2,stroke:#dc2626
    style AFEP fill:#fee2e2,stroke:#dc2626
    style GGP fill:#fee2e2,stroke:#dc2626
```

*Os nós vermelhos são os membros em que este capítulo mostra uma falha real.*

---

### 3.1 Por que o COM tem regras: três maneiras de chamar

O SE roda em outro processo. Seu programa C# não chama o SE: chama um **proxy** (um `System.__ComObject`, o RCW) que repassa a chamada por `IDispatch` e converte tipos no caminho. A conversão (marshaling) é onde quase tudo dá errado, e ela depende de **como** você chama. Neste livro aparecem três maneiras:

| Maneira | Como é | Quando usar |
|---|---|---|
| **`dynamic`** (late binding pelo binder do C#) | `face.GetRange(ref min, ref max)` | Padrão do livro: curto, compila sem o SE instalado |
| **`Type.InvokeMember`** (late binding por reflexão) | `t.InvokeMember("GetRange", …, args, mods, …)` | Quando precisa passar muitos argumentos posicionais, `Type.Missing` ou `DispatchWrapper` |
| **Early binding** (interops que vêm com o SE) | `SolidEdge.Geometry.Interop.Face` | Quando o compilador pode pegar erro de enum/assinatura; ver Capítulo 4 |

As regras abaixo dizem, em cada caso, qual das três maneiras é afetada. `dynamic` e `InvokeMember` se comportam de forma **diferente** em `[out]` e em arrays, e é essa diferença que costuma enganar quem copia código de um lado para o outro.

Dois helpers aparecem em todos os exemplos do livro:

```csharp
static double Mm(double x)  => x / 1000.0;          // milímetros -> metros
static double Deg(double x) => x * Math.PI / 180.0; // graus -> radianos
```

---

### 3.2 Regra 1 — Comprimentos em METROS, ângulos (quase sempre) em radianos

![Unidades: tela em mm, COM em metros e radianos](livro-api-se/img/cap03-unidades.svg)

*A tela mostra mm e graus; a API recebe metros e radianos. Um fator 1000 trocado não dá exceção.*

**O que é.** Toda a API de geometria e modelagem trabalha em **metros**. 20 mm é `0.020`. O que `Face.GetRange`, `Occurrence.GetTransform` e `Occurrence.PutOrigin` devolvem ou recebem também está em metros.

**Falha** (✅ medido: o SE aceita e obedece; é o tipo de erro mais caro porque não tem sintoma):

```csharp
// Queria deslocar a ocorrência 50 mm em X, 30 mm em Y, 10 mm em Z.
occ.PutOrigin(50, 30, 10);        // sem erro — o SE entende 50 METROS
```

Não há exceção nem aviso. Você só percebe quando a peça "sumiu" da janela. O projeto AutoEDM concentra a conversão em um único arquivo justamente por causa disso: `../src/AutoEDM.Core/Model/Units.cs` explica que "um fator 1000 trocado não estoura exceção — produz um resultado PLAUSÍVEL e ERRADO".

**Funciona:**

```csharp
occ.PutOrigin(Mm(50), Mm(30), Mm(10));   // 0.050, 0.030, 0.010

// e na volta:
object min = new double[3], max = new double[3];
face.GetRange(ref min, ref max);          // metros
double larguraMm = (((double[])max)[0] - ((double[])min)[0]) * 1000.0;
```

**Por quê.** É o contrato da API, observado em todas as chamadas de geometria deste livro; a unidade que a tela mostra é só apresentação. Regra prática do repo: converta **na fronteira** (`Units.MmToM` na ida, `Units.MToMm` na volta) e deixe o resto do código em mm.

**Ângulos não têm regra única** (✅ medido, SKILL.md): `Occurrence.GetTransform` devolve **radianos** (π/2 apareceu exato); `HoleData.ThreadTaperAngle` é radianos; já `HoleData.BottomAngle` e `HoleData.CountersinkAngle` são **graus** (`118`, não `2.06`) — no mesmo objeto. Antes de converter, confira a propriedade que está usando. O índice da API não informa a unidade; só o comportamento medido informa.

---

### 3.3 Regra 2 — Coleções começam em 1 (e `Faces(1)` não é "a primeira face")

**O que é.** `Item(1)` é o primeiro elemento; `Count` diz quantos há. Não existe `Item(0)`.

**Falha.** Pedir um índice que não existe dá erro de índice: o repo registra `DISP_E_BADINDEX (0x8002000B)` para um nome inexistente em `Properties.Item("Title")` e `0x80040B50` ("item não encontrado" do próprio SE) para `FaceStyles.Item("Blue")`. Não medi aqui o HRESULT exato de `Item(0)`; o que importa é o hábito: o `for` clássico do C# é `for (int i = 0; i < n; i++)` e, no COM do SE, vira `for (int i = 1; i <= n; i++)`.

```csharp
int n = (int)app.Documents.Count;
for (int i = 1; i <= n; i++)             // 1..n, não 0..n-1
{
    dynamic d = app.Documents.Item(i);
    Console.WriteLine(d.Name);
}
```

**A segunda pegadinha: coleções "indexadas por um enum".** `Body.Faces` não é uma coleção comum: ela recebe **um tipo de consulta** (`FeatureTopologyQueryTypeConstants`). O número entre parênteses é o **filtro**, não a posição:

```csharp
// 1 = igQueryAll (todas), 6 = igQueryPlane, 10 = igQueryCylinder
dynamic todas = body.Faces(1);            // igQueryAll
int  quantas  = (int)todas.Count;
dynamic f3    = todas.Item(3);            // a 3ª face dessa lista
dynamic cil   = body.Faces(10);           // só as cilíndricas
```

`igQueryAll` é **1**, não 0. 📘 typelib: `apiq.py const "^igQuery"` mostra 1 All · 2 Roundable · 3 Straight · 4 Ellipse · 5 Spline · 6 Plane · 7 Cone · 8 Torus · 9 Sphere · 10 Cylinder. `Body.Faces` tem **1 parâmetro** no índice (`Body.Faces(1 params) -> IDispatch`); a mesma ideia vale para `Feature.Faces` (errors.md). Se uma coleção "não devolve nada" ou `.Count` lança, tente `X.Faces(1)` antes de concluir que ela está vazia. Outra variação: `Models.Count` pode ser 0 mesmo depois de um `AddFiniteExtrudedProtrusion` aceito, quando o perfil foi aceito mas nenhum sólido resultou — confira `Models.Count` antes de `Models.Item(1)` (errors.md).

---

### 3.4 Regra 3 — Parâmetros `[out]`: depende de QUAL late binding

![Parâmetro [out] em quatro caminhos](livro-api-se/img/cap03-out-params.svg)

*Mesmo método, quatro caminhos: dois devolvem o valor certo sem esforço, um exige o `ParameterModifier`, e um devolve zeros plausíveis.*

**O que é.** Vários métodos essenciais devolvem resultados por **parâmetro de saída** em vez do retorno: `Face.GetRange`, `Occurrence.GetTransform`, `Vertex.GetPointData`, `Edge.GetFaces`, `Face.GetRGBAVals`. O índice marca esses métodos (`apiq.py outparams "^Face$"` lista 19 só em `Face`).

**Falha** (✅ medido, SE 2026, 2026-10-17). O teste decisivo foi **mover a ocorrência antes** (`PutOrigin(0.050, 0.030, 0.010)`): numa peça na origem, um `0,0,0` correto e um `0,0,0` de falha são idênticos.

```csharp
// InvokeMember SEM ParameterModifier
object[] args = { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 };
occ.GetType().InvokeMember("GetTransform", BindingFlags.InvokeMethod,
    null, occ, args);
// sem exceção; args continua { 0, 0, 0, 0, 0, 0 }   <-- "origem, sem rotação"
```

A chamada **tem sucesso** e escreve nada de volta. Num caso real do AutoEDM isso moveu um eletrodo cerca de 23 mm (GUIA_SOLID_EDGE_COM, §2). Para `Face.GetRange` (cilindro R20 × 10 mm), o mesmo caminho devolve `{0,0,0}`/`{0,0,0}`.

**Funciona — três jeitos**, todos ✅ medidos:

```csharp
// 1) dynamic + out/ref  (PREFERIDO — nenhum ParameterModifier)
occ.GetTransform(out double x, out double y, out double z,
                 out double ax, out double ay, out double az);   // 0.05, 0.03, 0.01

object min = new double[3], max = new double[3];
face.GetRange(ref min, ref max);
var lo = (double[])min;   var hi = (double[])max;
```

```csharp
// 2) InvokeMember + ParameterModifier (marque CADA posição by-ref)
object[] args = { new double[3], new double[3] };
var mods = new ParameterModifier(2);
mods[0] = true; mods[1] = true;
face.GetType().InvokeMember("GetRange", BindingFlags.InvokeMethod,
    null, face, args, new[] { mods }, null, null);
var lo2 = (double[])args[0];          // o resultado volta em args[i]
```

```csharp
// 3) Early binding (interop da instalação; Capítulo 4): o compilador obriga ref/out
//    Assinatura medida por reflexão: GetRange(ref Array min, ref Array max)
Array min3 = new double[3], max3 = new double[3];
face.GetRange(ref min3, ref max3);
```

**Por quê.** O `ParameterModifier` só é necessário no caminho `Type.InvokeMember`, e lá ele é **obrigatório**, porque sem ele a chamada não falha: devolve zeros plausíveis. Com `dynamic` + `ref`/`out` o binder do C# empacota por referência sozinho. Por isso o livro prefere `dynamic`: é mais curto e elimina uma classe inteira de falha silenciosa. O guia antigo do repo (`../docs/GUIA_SOLID_EDGE_COM.md`, §2) ensina `InvokeMember` + `ParameterModifier`; a receita funciona, mas o `dynamic` é mais simples (ver "Não verificado" ao final do capítulo sobre esse histórico).

#### `[in,out]` não é `[out]`

`Face.GetRange`, `Face.GetExactRange`, `Vertex.GetPointData` e `Application.GetGlobalParameter` são **`[in,out]`**: o array ou VARIANT precisa **chegar alocado**.

```csharp
object min = null, max = null;
face.GetRange(ref min, ref max);
// E_INVALIDARG: "Could not convert argument 1 ..."     (✅ medido)
```

`Occurrence.GetTransform` e `Profile.Convert2DCoordinate` são `[out]` puros e aceitam variável vazia. Para saber qual é qual: `python .claude/skills/solid-edge-com/scripts/apiq.py sig "Face.GetRange"` (com o `api.json` completo mostra a direção por parâmetro; só com o índice embutido ele informa "tem `[out]/[in,out]`" e o número de parâmetros). O SE tem **1 406** parâmetros `[in,out]` nas typelibs (878 só em `Part.tlb`), então isto não é caso de borda.

Um detalhe que pega quem usa `[out]` **escalar** pela ponte MCP ou por `InvokeMember`: um VARIANT vazio passado por referência num `double*` dá `DISP_E_TYPEMISMATCH` (medido em `Occurrence.GetTransform`). A ponte do AutoEDM resolve pedindo o tipo da saída: `{"out":"double"}` para escalar e `{"out":"doubles","n":3}` para `[in,out]` com array (`../src/AutoEDM.Core/Mcp/SeToolRunner.Autonomy.cs`).

---

### 3.5 Regra 4 — SAFEARRAY de objetos pede array TIPADO, nunca `object[]`

![SAFEARRAY: object[] falha, Profile[] funciona](livro-api-se/img/cap03-safearray.svg)

*`object[]` vira SAFEARRAY(VARIANT); o método quer SAFEARRAY(IDispatch).*

**O que é.** Quando o índice diz `SAFEARRAY(IDispatch)*` (ou a assinatura pede `ProfileArray`, `SurfaceArray`, `Faces`…), o .NET só monta o SAFEARRAY certo se o **tipo do elemento** for o do objeto COM. Um `object[]` vira `SAFEARRAY(VARIANT)`.

**Falha** (✅ medido, SE 2026, 2026-10-17; `prof` é um `Profile` fechado, feito no Capítulo 5):

```csharp
const int igRight = 2;                       // FeaturePropertyConstants (apiq: 2 igRight)
doc.Models.AddFiniteExtrudedProtrusion(1, new object[] { prof }, igRight, Mm(10));
// E_INVALIDARG (0x80070057)
// "Could not convert argument 2 for call to AddFiniteExtrudedProtrusion."
```

Atenção ao HRESULT: com `dynamic` o erro é **`E_INVALIDARG`**, não `DISP_E_TYPEMISMATCH`. O binder do C# falha antes de a chamada sair do seu processo, então procurar `DISP_E_TYPEMISMATCH` num log não acha nada. No caminho `Type.InvokeMember` o mesmo erro vem como `DISP_E_TYPEMISMATCH (0x80020005)` (✅ medido no AutoEDM, `Edge.GetFaces` com `object[]`, 2026-09-21).

> ⚠️ armadilha — **a chamada nunca chegou ao SE.** Um erro de marshaling não diz nada sobre se o SE sabe fazer a operação. Não anote "o SE não consegue extrudar/copiar/costurar". Esse erro já foi tomado por limitação da API mais de uma vez (`CopySurfaces.Add`, as extrusões, `Sketches.CreateSectionSketches`).

**Funciona** — array tipado com o tipo do interop, **sem referência em tempo de compilação**:

```csharp
using System;
using System.IO;
using System.Reflection;

// Pasta "Program" da instalação (ver Capítulo 4 para achá-la pelo registro):
static string SeProgram = @"C:\Program Files\Siemens\Solid Edge 2026\Program";

// "SolidEdge.Part.Interop.Profile" -> interop.SolidEdgePartLib.dll
static Type ResolveInterop(string fullName)
{
    Type t = Type.GetType(fullName, false);          // já carregado?
    if (t != null) return t;
    string dominio = fullName.Split('.')[1];         // Part, Geometry, Assembly, Framework...
    string dll = Path.Combine(SeProgram, "interop.SolidEdge" + dominio + "Lib.dll");
    return Assembly.LoadFrom(dll).GetType(fullName, throwOnError: true);
}

static Array TypedArray(string interopTypeFullName, params object[] items)
{
    Type t = ResolveInterop(interopTypeFullName);
    Array arr = Array.CreateInstance(t, items.Length);   // Profile[] de verdade
    for (int i = 0; i < items.Length; i++) arr.SetValue(items[i], i);
    return arr;
}

// uso
doc.Models.AddFiniteExtrudedProtrusion(
    1, TypedArray("SolidEdge.Part.Interop.Profile", prof), igRight, Mm(10));
```

(O mapeamento nome→DLL foi conferido: `interop.SolidEdgePartLib.dll`, `…GeometryLib.dll` e `…AssemblyLib.dll` existem na instalação 2026, e `SolidEdge.Part.Interop.Profile`, `SolidEdge.Geometry.Interop.Face`, `SolidEdge.Assembly.Interop.Occurrence` são os nomes reais dos tipos; a versão com `Path.Combine` acima compila em .NET 8. Nenhuma chamada ao SE foi executada para este capítulo.)

**Variante para arrays de saída** — `Edge.GetFaces` tem um `[out] int` e um `[in,out] SAFEARRAY(IDispatch)`. O array de saída também precisa ser tipado. Código real do repo (`../src/AutoEDM.Core/Electrode/SurfaceBlockBuilder.cs`, `EdgeFaceCount`, correção de 2026-09-21):

```csharp
object[] args = { 0, new SolidEdgeGeometry.Face[0] };   // Face[] tipado; NÃO object[0]
var mod = new ParameterModifier(2);
mod[0] = true; mod[1] = true;
edge.GetType().InvokeMember("GetFaces", BindingFlags.InvokeMethod, null, edge, args,
    new[] { mod }, CultureInfo.InvariantCulture, null);
int n = Convert.ToInt32(args[0], CultureInfo.InvariantCulture);
```

O comentário daquele arquivo documenta a falha antiga: a versão que passava `object[]` dava `DISP_E_TYPEMISMATCH` e, por ser capturada em silêncio, "nenhuma aresta aberta jamais foi achada". O índice confirma o formato: `Edge.GetFaces(2 params) … OUT`.

**Alternativa sem depender do tipo do interop** (código real, `../src/AutoEDM.Core/Com/DispatchArray.cs`): declarar o próprio `IDispatch` como interface e montar `IDispatchItem[]`. Serve para misturar tipos de objetos COM no mesmo array (o repo a usa em `StitchSurfaces.Add`, onde um array de tipo do PIA exigia tipos iguais e deu `E_NOINTERFACE`, 2026-10-19):

```csharp
[ComImport, Guid("00020400-0000-0000-C000-000000000046"),
 InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
public interface IDispatchItem { }

IDispatchItem[] arr = DispatchArray.From(bodies);   // bodies: IEnumerable<object>
```

**`null` em parâmetro de objeto.** Se o parâmetro é `IDispatch` (não VARIANT) e você passa `null` por `InvokeMember`, o elemento vira `VT_EMPTY` e o SE rejeita com `DISP_E_TYPEMISMATCH`. Embrulhe: `new DispatchWrapper(null)` (✅ medido, `FaceOffsets.AddEx`: `ToReferenceEntity`/`ToKeyPoint`; errors.md).

**Namespaces.** Os interops que vêm com o SE usam `SolidEdge.<Domínio>.Interop` (`SolidEdge.Part.Interop.Profile`). O pacote NuGet da comunidade usa `SolidEdgePart.Profile`. Código escrito para um não compila no outro; confira qual está referenciado antes de copiar um trecho.

---

### 3.6 Regra 5 — Omitir parâmetros opcionais: `Type.Missing`, e o que NÃO é opcional

**O que é.** O índice marca `[opt]` nos parâmetros que podem ser omitidos (6 488 no total). Para pular um parâmetro **no meio** da lista, passe `Type.Missing`. Um parâmetro **sem** `[opt]` é obrigatório.

**Falha** (✅ medido): passar `Type.Missing` onde o parâmetro não é opcional dá `DISP_E_PARAMNOTOPTIONAL (0x8002000F)`. Foi o caso de `Model.Attach`, cujo último parâmetro (`fpcSide`, um `FeaturePropertyConstants`) "parece" ter um padrão razoável mas é obrigatório; `Model.BooleanFeatures.Add` tem um `[opt]PlaneSide` semelhante que pode ser omitido. O `[opt]` no dump é a autoridade, não a intuição.

**Funciona.** `HoleDataCollection.Add` tem **21 parâmetros**; os dois primeiros são obrigatórios e os outros 19 são `[opt]` (conferido por reflexão no interop 2026):

```csharp
//  1 HoleType   2 HoleDiameter | 3..7 opcionais | 8 TreatmentType | ... | 21 IgnoreSavedDefaultValues
const int igRegularHole = 33, igRegularThread = 164;   // FeaturePropertyConstants
doc.HoleDataCollection.Add(igRegularHole, Mm(8),
    Type.Missing, Type.Missing, Type.Missing, Type.Missing, Type.Missing,   // 3..7
    igRegularThread);                                                       // 8 = TreatmentType
```

Para chegar ao 21º parâmetro (`IgnoreSavedDefaultValues`), são 21 posições; fica mais legível com `InvokeMember` e um `object[21]` preenchido com `Type.Missing`. Repare: `IgnoreSavedDefaultValues` é um **parâmetro** de `Add`, não uma propriedade de `HoleData` (ver 3.7).

**Por quê.** `Type.Missing` diz "use o padrão deste parâmetro" e é o que o repo usa para pular posições do meio; quem manda sobre o que é omitível é o `[opt]` do índice (e, para o nome e a posição de cada parâmetro, a reflexão do interop: `HoleDataCollection.Add` mostrou `IsOptional = True` de 3 a 21).

---

### 3.7 Regra 6 — Membro que não existe vira `RuntimeBinderException`

**O que é.** Com `dynamic`, quem resolve o nome do membro é o binder do C# (consultando `IDispatch`). Se o membro não existe no objeto, a mensagem é:

```
'System.__ComObject' does not contain a definition for 'Diameter'      -> HRESULT 0x80131500
```

**Isto não vem do SE.** Significa "esse membro não existe nesse objeto". Aconteceu três vezes numa só sessão (✅ medido, 2026-10-17) e nas três vezes **o nome estava errado**:

| Escrito | Real | dispid |
|---|---|---|
| `HoleData.Diameter` | **`HoleData.HoleDiameter`** | 23 |
| `HoleData.IgnoreSavedDefaultValues` | não é propriedade — é o 21º **parâmetro** de `HoleDataCollection.Add` | — |
| `FaceStyle.Name` | **`FaceStyle.StyleName`** | 1 |

A resposta certa é consultar o índice, não tentar variações (saída real, rodada neste capítulo):

```text
$ python .claude/skills/solid-edge-com/scripts/apiq.py members HoleData | grep -i diameter
prop rw HoleData.CounterboreDiameter(0 params) -> double  [dispid 11]
prop rw HoleData.CountersinkDiameter(0 params) -> double  [dispid 13]
prop rw HoleData.HoleDiameter(0 params) -> double  [dispid 23]
prop rw HoleData.ThreadMinorDiameter(0 params) -> double  [dispid 24]
...
$ python .claude/skills/solid-edge-com/scripts/apiq.py find "^StyleName$" | grep FaceStyle
prop rw FaceStyle.StyleName(0 params) -> BSTR  [dispid 1]   (SolidEdgeFramework)
```

A resposta errada é concluir "o SE não suporta isso". Um erro irmão é `0x80040B50`, o "item não encontrado na coleção" do próprio SE (nome ou índice ruim; em instalação traduzida, quase sempre é um nome em inglês: ver Capítulo 9).

#### Armadilhas do próprio `dynamic` (parecem erro de COM, mas são do C#)

| Sintoma | Causa | Correção |
|---|---|---|
| `RuntimeBinder: '…' não contém definição para 'ToList'` | LINQ sobre resultado `dynamic` | Atribua a uma variável tipada, ou faça cast `(object)` |
| `CS8183` em `Metodo(dyn, out _)` | com argumento `dynamic` a chamada vira late-bound e o compilador não tipa o descarte `_` | Variável `out` explícita e tipada |
| `Tuple.Create(doc, flag)` não casa com `List<Tuple<object,bool>>` | `doc` dinâmico gera `Tuple<__ComObject,bool>` em tempo de execução | `Tuple.Create((object)doc, flag)` |
| `'System.ValueTuple<…>' does not contain a definition for 'created'` em runtime | método com tupla **nomeada** chamado com argumento `dynamic`: o resultado é `dynamic` e só existem `Item1/Item2` | Devolva uma classe concreta, não tupla nomeada |
| `RPC_E_DISCONNECTED` dentro do binder (`WeakReference.Create`) sem chamada sua na pilha | um dos **argumentos** da chamada dinâmica é um proxy morto; o binder restringe sobre todos os argumentos | Ver 3.11 |

Regra geral: **tipe o resultado de uma chamada `dynamic` antes de usá-lo com genéricos, LINQ ou métodos seus.**

---

### 3.8 Regra 7 — Enums: sem tipo inteiro único, e nomes iguais com valores diferentes

**O que é.** Os enums do SE vêm de typelibs; muitos valores são grandes, outros negativos.

**Falha 1 — comparar com o tipo errado.**

```csharp
// igCylinder = -114972029 (negativo)
uint t = Convert.ToUInt32(face.Geometry.Type);    // OverflowException: valor negativo
```

**Funciona:**

```csharp
const int igCylinder = -114972029;                // GNTTypePropertyConstants
bool cilindro = Convert.ToInt32(face.Geometry.Type) == igCylinder;
```

📘 typelib (índice embutido, contado neste capítulo): dos 7 803 valores de enum, **157 são negativos** e **nenhum passa de `int.MaxValue`**. Por isso: use `int` (ou `long`) e **confira o valor no índice antes de escolher o tipo** (`python .claude/skills/solid-edge-com/scripts/apiq.py value -114972029` devolve `igCylinder GNTTypePropertyConstants`). A skill do repo recomenda `uint` para `FeatureStatusConstants`; veja a nota em 3.10 e a lista "Não verificado".

**Falha 2 — confundir o enum que INDEXA com o que a propriedade DEVOLVE.** `Body.Faces(10)` usa `FeatureTopologyQueryTypeConstants` (10 = `igQueryCylinder`). Já `Face.Geometry.Type` devolve `GNTTypePropertyConstants` (cilindro = `-114972029`). São enums diferentes que cobrem os mesmos conceitos com números sem relação. E **`Face.Type` é topologia, nunca forma**: é sempre `igFace` (167551075); a forma está em `Face.Geometry.Type`, e `Face.Geometry` traz também o `Radius` exato.

```text
$ apiq.py members Face | grep -E "\.(Type|Geometry)\("
prop r Face.Geometry(0 params) -> IDispatch  [dispid 39]
prop r Face.Type(0 params) -> GNTTypePropertyConstants  [dispid 48]
$ apiq.py value 167551075
igFace    GNTTypePropertyConstants
```

**Falha 3 — o mesmo NOME com valores diferentes em typelibs diferentes.** Dos 785 nomes de enum distintos, 561 aparecem em mais de uma typelib; em 559 os valores são iguais. Em **dois** não são, e ambos estão num caminho muito usado (✅ medido na estrutura das typelibs, SE 2026):

| Enum | typelib | `…CheckInOnClose` | `…OfflineMode` |
|---|---|---|---|
| `ApplicationGlobalConstants` | `constant.tlb`, `framewrk.tlb` (497 membros) | **20** | **25** |
| `ApplicationGlobalConstants` | `DesMgr.tlb`, `RevMgr.tlb` (24 membros) | **0** | **5** |

Saída real:

```text
$ apiq.py const "OfflineMode"
          25  seApplicationGlobalOfflineMode   ApplicationGlobalConstants   (SolidEdgeConstants+SolidEdgeFramework)
           5  seApplicationGlobalOfflineMode   ApplicationGlobalConstants   (DesignManager+RevisionManager)
```

Esses valores alimentam `Application.GetGlobalParameter`/`SetGlobalParameter`. Passar o número do Revision Manager para o `Application` **lê ou escreve o parâmetro global errado, sem erro nenhum**. Use a numeração de `framewrk.tlb`/`constant.tlb` para `Application`. Com early binding, o compilador protege (são tipos distintos); em late binding com número literal, não há rede. O mesmo cuidado vale para `DocumentStatus` (7 constantes em `constant.tlb`, 6 em `DesMgr`/`RevMgr`).

**Falha 4 — o espaço de nomes plano aceita tudo.** Um valor de `FeaturePropertyConstants` que é legal para *outra* propriedade passa sem erro e o SE o **substitui**; ver 3.10.

Valores conferidos (índice `apiq.py`, ✅ onde há medição):

```text
ModelingModeConstants  : 1 seModelingModeSynchronous · 2 seModelingModeOrdered
FeaturePropertyConstants: 1 igLeft · 2 igRight · 3 igSymmetric · 33 igRegularHole · 164 igRegularThread
FeatureStatusConstants : 1216476310 igFeatureOK · …11 Failed · …12 Warned · …13 Suppressed · …14 RolledBack
GNTTypePropertyConstants: 167551075 igFace · -114972029 igCylinder
```

---

### 3.9 Regra 8 — O `[lcid]` oculto e por que a aridade não bate

**O que é.** As interfaces duais `_I…Auto` têm um parâmetro `[in, lcid] int` que o CLR preenche sozinho. Ele não existe para você:

```text
typelib : _IDrawingViewAuto.Name([in opt] VARIANT Recurse, [in,lcid] int Lcid, [out,retval] BSTR* Name) -> HRESULT
C#      : DrawingView.Name([in opt] VARIANT Recurse) -> BSTR
```

Por `dynamic`/IDispatch você usa a forma pública e nunca vê o LCID. Se, ao comparar a assinatura da typelib com a do C#, a conta de parâmetros der um ou dois a mais, `[retval]` e `[lcid]` quase sempre explicam; não é assinatura errada. O índice embutido mostra algo parecido: `_IDMDBody.Faces(2 params)` aparece ao lado de `Body.Faces(1 params)`. Minha leitura (📘 typelib, inferência não medida) é que a diferença de contagem é o `[retval]`/`[lcid]` da interface crua; para chamar, vale a forma pública de `Body`.

---

### 3.10 Regra 9 — Status de feature: "não deu erro" não é "deu certo"

**O que é.** O SE **não levanta exceção** quando uma feature falha: o `Add` devolve o objeto e a falha vai para a propriedade `Status`. Uma feature falha **fica** na árvore (PathFinder) em vermelho; o SE não faz rollback.

**Falha:**

```csharp
dynamic feat = hole;                       // o objeto devolvido por um Add
// ... segue o programa como se tivesse dado certo
// try/catch não pega nada: nenhuma exceção foi lançada
```

**Funciona:**

```csharp
const long igFeatureOK = 1216476310;       // 0x4881F496 — apiq.py value 1216476310
long st = Convert.ToInt64(feature.Status); // mesma leitura que o repo usa
if (st != igFeatureOK)
{
    feature.Delete();                      // senão fica vermelha na árvore
    throw new InvalidOperationException($"feature falhou, Status = {st}");
}
```

O repo lê assim em `SurfaceBlockBuilder.FeatureStatusText` (`Convert.ToInt64(((dynamic)feature).Status)`) e trata 1216476310 OK / …11 Failed / …12 Warned / …13 Suppressed / …14 RolledBack. Um detalhe de histórico que vale ouro: a mesma função tinha antes o valor mágico `0x4877F5D6` (errado); "nunca batia com nada" e todo log imprimia o hex cru em vez de "OK/FALHOU". O valor correto é `0x4881F496` (decimal 1216476310).

> Nota sobre o tipo: até 2026-11-20 a skill do repo dizia que `igFeatureOK` "excede `int.MaxValue`" e mandava comparar como `uint`. Não excede: 1 216 476 310 é **menor** que 2 147 483 647, e o próprio repo compara como `long`. A skill foi corrigida ao escrever este livro. Comparar como `int` ou `long` funciona; o que **não** funciona é `uint` para valores negativos (3.8). O livro usa `long` em todo lugar.

**Depois, MEÇA.** `Status = OK` não prova o resultado:

```csharp
double r = Convert.ToDouble(model.Body.Faces(10).Item(1).Geometry.Radius);  // 10 = igQueryCylinder
// pedi Ø8 mm -> medi 0.004 m  ✓
```

Dois mecanismos tornam a medição necessária, normalmente juntos: o espaço plano de enums aceita qualquer valor legal *em algum lugar* (e o SE o substitui sem avisar), e o SE **mescla os padrões salvos do diálogo do usuário** no seu objeto, a menos que você passe `IgnoreSavedDefaultValues`. Um furo reportado OK saiu Ø6,0 com rebaixo onde se pediu Ø5,0 roscado, e nada na API avisou (✅ medido, AutoEDM). Receita: leia de volta as propriedades que importam logo depois do `Add` (`TreatmentType == igTappedHole`, por exemplo) e **meça a geometria**.

Mais duas regras de higiene:

- Entre tentativas de uma feature, apague (`Delete()`) toda feature devolvida com `Status` falho. Um laço de retry que só confere "retorno nulo" acumula lixo vermelho que o usuário vai limpar à mão.
- `AddFiniteExtrudedProtrusion` que **não adiciona material** novo (a região já está dentro do corpo) falha (`igFeatureFailed`, descrição vazia): não é "lado errado" (errors.md).

---

### 3.11 Regra 10 — Vida dos objetos: o proxy que morre

![Vida do proxy: lê faces, opera, o proxy morre](livro-api-se/img/cap03-vida-proxy.svg)

*Um proxy aponta para um objeto dentro do SE. Se o SE reconstrói o modelo, o objeto some e o proxy fica apontando para o vazio.*

**O que é.** Variáveis C# (`dynamic f = …`) guardam **proxies** (RCW). Quando uma operação faz o SE regenerar o modelo, objetos internos são destruídos e recriados; o proxy antigo passa a falhar com `0x80010114`, `RPC_E_DISCONNECTED (0x80010108)`, `CO_E_OBJNOTCONNECTED (0x800401FD)` ou `E_FAIL`. O objeto `Application` nunca desconecta.

**O que mata proxies (✅ medido):**

| O que você faz | O que morre | Fonte |
|---|---|---|
| Trocar `ModelingMode` | Todas as faces lidas antes; cria esboços órfãos que o usuário não apaga | SKILL.md |
| `Holes.AddSync` | O proxy do `PartDocument` inteiro (`RPC_E_DISCONNECTED`), mesmo quando o furo deu certo; `DelayCompute = true` não evita | errors.md |
| `Delete()` de uma feature | O plano em que ela foi esboçada (`CO_E_OBJNOTCONNECTED`) | errors.md, 2026-11-09 |
| Qualquer feature `Add` | Coleções-filhas (`Models`, `HoleDataCollection`, `Holes`) desconectam por instantes: `0x80010114` na próxima chamada em cache | errors.md |
| `PartDocument.Undo(n)` | As faces antigas | api-signatures.md |
| Uma falha no meio da operação (`E_FAIL`) | "Envenena" o proxy: todas as chamadas seguintes falham | errors.md |

**Falha:**

```csharp
dynamic faces = doc.Models.Item(1).Body.Faces(1);
dynamic f = faces.Item(3);                     // 1) lê
model.Holes.AddSync(/* ... */);                // 2) regenera o modelo (Capítulo 6)
double a = f.Area;                             // 3) RPC_E_DISCONNECTED
```

**Funciona** — guarde **dados**, não proxies, e reobtenha o documento a cada operação:

```csharp
// 1) Extraia o que precisa ANTES e guarde números/nomes
double areaMm2 = (double)f.Area * 1e6;         // m² -> mm²

// 2) A cada operação, parta do Application (que nunca desconecta)
dynamic doc2 = app.ActiveDocument;             // objeto fresco
dynamic model2 = doc2.Models.Item(1);
model2.Holes.AddSync(/* ... */);

// 3) Se precisar de faces depois, RELEIA depois da operação
dynamic faces2 = app.ActiveDocument.Models.Item(1).Body.Faces(1);
```

**Receitas de segurança** (errors.md):

- Crie os objetos dependentes (`HoleData`, por exemplo) **antes** do primeiro `Add`.
- Releia coleções depois de cada `Add`; não guarde `model.Holes` entre dois `Add`.
- Tente de novo **uma vez** em `0x80010114`, depois de uma pausa curta. O chamador que quebra costuma ser uma operação **benigna que inicia a próxima feature** (o `ProfileSets.Add()` do próximo furo): ponha essa primeira chamada dentro do try/retry também.
- **Nunca apague o único consumidor de um plano recém-criado**: o SE remove o plano junto, e o `Profiles.Add(plane)` seguinte morre. Faça o esboço que *verifica* o plano ser o mesmo que *desenha* nele.
- Isole operações de risco/experimentais num comando próprio. Uma feature que falha pode envenenar o proxy e quebrar um passo que antes funcionava.

#### `Marshal.ReleaseComObject`: quando sim, quando não

Cada acesso por `dynamic` cria um RCW que segura uma referência do lado do SE. Em laços que percorrem milhares de faces, soltá-las ajuda o SE a não acumular memória. O repo tem um helper (`../src/AutoEDM.Core/Com/ComLifetime.cs`):

```csharp
public static void Release(object o)
{
    if (o == null) return;
    try { if (Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
    catch { }                                  // best-effort, nunca lança
}
```

Regra do próprio arquivo: libere **só o que você enumerou e descartou dentro do laço** (faces, corpos e coleções temporárias). **Nunca** libere um objeto que o chamador ainda vai usar (a face "vencedora" guardada para copiar depois) nem o `Application`/documento ativo. `ReleaseComObject` num proxy compartilhado derruba o uso dos outros: quem obtém, libera.

---

### 3.12 Regra 11 — Threading STA e o message filter

**O que é.** O SE é um servidor COM **STA** e ocupado. Duas consequências:

1. **Seu código tem de rodar numa thread STA** (`[STAThread]` no `Main`; a thread de UI do WinForms já é STA; uma worker comum não é). Só **x64**: um processo 32-bit não conecta.
2. Quando o SE está recalculando, renderizando ou mostrando um diálogo modal, ele **rejeita** a chamada com `RPC_E_CALL_REJECTED (0x80010001)` ou `RPC_E_SERVERCALL_RETRYLATER (0x8001010A)`. O **message filter** do OLE é o gancho que o COM consulta nessa hora; se você devolver "tente de novo em N ms", o COM repete a chamada por você em vez de lançar exceção.

**Falha:**

```text
System.Runtime.InteropServices.COMException (0x80010001): Call was rejected by callee.
   (RPC_E_CALL_REJECTED) — o SE estava com um diálogo modal aberto ou recalculando
```

**Funciona** — filtro que repete nos **dois** motivos de rejeição, com tempo limite (`SERVERCALL_REJECTED = 1`, `SERVERCALL_RETRYLATER = 2`):

```csharp
using System;
using System.Runtime.InteropServices;

[ComImport, Guid("00000016-0000-0000-C000-000000000046"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IOleMessageFilter
{
    [PreserveSig] int HandleInComingCall(int dwCallType, IntPtr hTaskCaller, int dwTickCount, IntPtr lpInterfaceInfo);
    [PreserveSig] int RetryRejectedCall(IntPtr hTaskCallee, int dwTickCount, int dwRejectType);
    [PreserveSig] int MessagePending(IntPtr hTaskCallee, int dwTickCount, int dwPendingType);
}

sealed class BusyFilter : IOleMessageFilter
{
    const int SERVERCALL_ISHANDLED = 0, SERVERCALL_REJECTED = 1, SERVERCALL_RETRYLATER = 2;
    const int PENDINGMSG_WAITDEFPROCESS = 2;
    readonly int _timeoutMs;
    BusyFilter(int timeoutMs) { _timeoutMs = timeoutMs; }

    [DllImport("Ole32.dll")]
    static extern int CoRegisterMessageFilter(IOleMessageFilter novo, out IOleMessageFilter antigo);

    // Chame NA MESMA thread STA que fala com o SE.
    public static void Register(int timeoutMs = 30000)
    {
        int hr = CoRegisterMessageFilter(new BusyFilter(timeoutMs), out _);
        if (hr != 0) throw new COMException("CoRegisterMessageFilter", hr);
    }
    public static void Revoke() => CoRegisterMessageFilter(null, out _);

    public int HandleInComingCall(int t, IntPtr h, int tick, IntPtr info) => SERVERCALL_ISHANDLED;

    public int RetryRejectedCall(IntPtr h, int tick, int rejectType)
    {
        if (rejectType != SERVERCALL_RETRYLATER && rejectType != SERVERCALL_REJECTED) return -1;
        if (tick >= _timeoutMs) return -1;       // desiste: sem limite, um modal te trava para sempre
        return 150;                              // ms até tentar de novo
    }

    public int MessagePending(IntPtr h, int tick, int type) => PENDINGMSG_WAITDEFPROCESS;
}
```

Esse código compila em .NET 8 (verificado neste capítulo). Uso: `BusyFilter.Register();` no início da thread STA e `BusyFilter.Revoke();` no fim.

**Por quê.** Tratar só `SERVERCALL_RETRYLATER` deixa passar o `RPC_E_CALL_REJECTED` que aparece enquanto há um modal aberto; por isso a regra do repo (SKILL.md, GUIA) é repetir nos **dois**. O filtro **registrado em `../src/AutoEDM.Core/Com/OleMessageFilter.cs`** repete apenas em `SERVERCALL_RETRYLATER` (devolve 250 ms) e cancela os demais, sem limite de tempo: é a versão mínima do Capítulo 2. A versão acima é a recomendada; a diferença está na lista "Não verificado".

#### O que o filtro NÃO cobre

- **Travamentos.** `GetActiveObject` já foi medido travando ~28 s com **zero** repetições do filtro: um travamento não é uma rejeição, então o filtro nem é consultado. Dê à conexão uma thread e um tempo limite próprios (✅ medido, connecting.md):

```csharp
static object ComWithTimeout(Func<object> call, TimeSpan timeout)
{
    object result = null; Exception error = null;
    var done = new ManualResetEventSlim(false);
    var t = new Thread(() =>
    {
        try { result = call(); } catch (Exception e) { error = e; } finally { done.Set(); }
    });
    t.IsBackground = true;
    t.SetApartmentState(ApartmentState.MTA);   // medido: mover para MTA não curou o travamento, mas permite o timeout
    t.Start();
    if (!done.Wait(timeout)) throw new TimeoutException("GetActiveObject não retornou");
    if (error != null) throw error;
    return result;
}
// use timeout generoso (90 s): 28 s foi real, não patológico
```

- **A validação do próprio filtro é fraca.** Em seis rodadas medidas, o filtro registrou e revogou certo, mas os contadores terminaram em zero: o SE estava ocioso, sem modal, com chamadas curtas. **O caminho de repetição nunca foi exercitado**. Mantenha o filtro (um recálculo longo ou um modal muda isso na hora), mas não trate "funcionou" como prova de que a lógica de repetição está certa.
- **Callbacks (eventos).** Uma chamada de volta do COM para um STA é uma mensagem de janela; um `Main` de console com `[STAThread]` e sem laço de mensagens nunca a despacha. Num add-in isso é grátis; num `.exe` externo é com você (Capítulo 10).
- **Diálogos modais do SE** (por exemplo, "Não é possível salvar o arquivo…" ao chamar `Save()` num `Occurrence.OccurrenceDocument`, que é `ReadOnly`) travam a chamada **para sempre** numa sessão bloqueada. Proteja com `Application.DisplayAlerts = false` durante a automação e restaure no fim (Capítulo 2).

---

### Resumo

- **Metros e radianos** sempre; ângulos de propriedades de furo misturam radianos e graus (confira a propriedade). Converta num ponto só (`Units.MmToM`/`MToMm`). Um fator 1000 trocado não dá erro.
- **Coleções são base 1**; em `Body.Faces(n)` o `n` é um **filtro** (`igQueryAll = 1`), não um índice.
- **`[out]`:** `dynamic` + `ref`/`out` funciona sozinho; `InvokeMember` **exige** `ParameterModifier` (senão devolve zeros plausíveis, sem erro). `[in,out]` exige o array **alocado**.
- **SAFEARRAY de objetos pede array tipado** (`Profile[]`, `Face[]` do interop, ou `IDispatchItem[]`), nunca `object[]`. Com `dynamic` o erro é `E_INVALIDARG`; com `InvokeMember`, `DISP_E_TYPEMISMATCH`. A chamada não chegou ao SE: não registre "o SE não consegue".
- **`[opt]` do índice manda:** `Type.Missing` só onde há `[opt]`; sem `[opt]`, `DISP_E_PARAMNOTOPTIONAL`. `RuntimeBinderException 0x80131500` quase sempre é nome de membro errado: consulte `apiq.py members`.
- **Enums:** nenhum valor passa de `int.MaxValue`, 157 são negativos; confira o valor no índice antes de escolher o tipo. O mesmo nome pode ter valores distintos em typelibs distintas (`ApplicationGlobalConstants`).
- **Status da feature** não é exceção: leia `Status` (`igFeatureOK = 1216476310`), apague a que falhou e **meça** a geometria.
- **Proxies morrem** depois de regenerar o modelo (troca de ambiente, `Holes.AddSync`, `Delete`): guarde dados, reobtenha pelo `Application`, e só chame `ReleaseComObject` no que você enumerou e descartou.
- **STA + message filter** (repetir nos dois motivos, com tempo limite) cobrem o "SE ocupado"; **não** cobrem travamento nem modal.

### Exercícios

1. Escreva um programa que conecta no SE, pega a primeira face de um corpo e imprime o `GetRange` **três vezes**: com `dynamic` + `ref`, com `InvokeMember` com `ParameterModifier` e com `InvokeMember` **sem** modificador. Antes, mova a peça para longe da origem. Observe quais dos três imprimem `0,0,0`.
2. Chame `face.GetRange(ref min, ref max)` com `object min = null, max = null;`. Anote o HRESULT e a mensagem. Em seguida use `apiq.py sig "Face.GetRange"` e diga qual direção cada parâmetro tem.
3. Extrude um perfil com `new object[] { prof }` e depois com `TypedArray("SolidEdge.Part.Interop.Profile", prof)`. Compare o erro e confira `Status` e `Models.Count` no caso que funcionou.
4. Escreva `model.Holes.AddSync(...)` (`Model.Holes`, Capítulo 6) seguido de uma leitura de uma face guardada antes (veja o Capítulo 6 para a chamada). Observe o HRESULT. Reescreva guardando só números e reobtendo o documento por `app.ActiveDocument`.
5. Com `apiq.py const "OfflineMode"`, anote os dois valores de `seApplicationGlobalOfflineMode`. Explique em duas frases qual usar com `Application.GetGlobalParameter` e por que o compilador não ajudaria em late binding.

---

**Não verificado neste capítulo** (detalhes ficam na resposta final do autor): o filtro de mensagens recomendado acima compilou mas não foi exercitado contra um SE ocupado; não executei nenhuma chamada ao Solid Edge ao escrever o capítulo; todo comportamento marcado "medido" vem das fontes citadas (SKILL.md, `references/*.md`, `docs/MEMORIA_SOLID_EDGE_COM.md`, `docs/GUIA_SOLID_EDGE_COM.md`) e não de execução nesta sessão; a direção `[in,out]` por parâmetro vem do `api.json` completo citado nas fontes, que não está instalado neste computador (aqui conferi pela reflexão dos interops de 2026).

## Capítulo 4 — Descobrindo a API sozinho

**Neste capítulo.** Você vai aprender a responder, sem adivinhar, três perguntas que aparecem em todo projeto: "esse membro existe?", "com quais parâmetros e em que direção?" e "que objeto é este, de verdade?". O método é um **laço de descoberta** repetível (índice → direção por parâmetro → objeto vivo → gravador da interface → sonda descartável → memória), com um exemplo trabalhado do início ao fim usando o `apiq.py` de verdade. Você também vai ver o que a instalação do SE já traz (typelibs, interops, tabelas de dados), como usar os interops em early binding no .NET 10 e como a ponte MCP do AutoEDM (`se_com_ler`, `se_com_chamar`, `se_inspecionar_selecao`) vira um laboratório ao vivo.

**Mapa local** — de onde vem cada tipo de resposta:

```mermaid
graph TD
    Q["Pergunta sobre a API"] --> IDX["apiq.py (índice)<br/>existe? aridade? enum?"]
    IDX --> DIR["Interop / api.json<br/>direção [in] [out] [opt]"]
    DIR --> LIVE["Objeto vivo<br/>IDispatch -> ITypeInfo"]
    LIVE --> REC["Gravador<br/>faça à mão e compare"]
    REC --> PROBE["Sonda descartável<br/>peça nova, medir"]
    PROBE --> MEM["Memória<br/>references/*.md, MEMORIA"]
    INST["Instalação do SE"] --> TLB["33 .tlb + 11 embutidas"]
    INST --> INTEROP["13 interop.SolidEdge*Lib.dll"]
    INST --> DATA["Preferences\\ (tabelas de DATA)"]
    TLB --> IDX
    INTEROP --> DIR
    DATA --> PROBE
    MCP["Ponte MCP do AutoEDM"] --> LIVE
    MCP --> REC
```

---

### 4.1 A regra: introspecção, nunca adivinhação

A documentação oficial do SDK pede login e o `SESDK.chm` costuma não estar instalado. Isso **não** torna a API indescobrível: o próprio SE traz as respostas na máquina. Adivinhar de memória tem dois custos concretos, ambos vistos neste repo:

- **Falha ruidosa, mas enganosa.** `HoleData.Diameter` deu `RuntimeBinderException` (`0x80131500`); o nome real é `HoleData.HoleDiameter`. Quem conclui "o SE não suporta" perde horas (⚠️ armadilha, ver Capítulo 3).
- **Falha silenciosa.** `Edge.Faces` não existe: a aresta só tem o **método** `GetFaces`. O código antigo do AutoEDM lia `e.Faces`, que falhava sempre dentro de um `catch`, e "nenhuma aresta aberta jamais foi achada" até a correção de 2026-09-21 (`../src/AutoEDM.Core/Electrode/SurfaceBlockBuilder.cs`, `EdgeFaceCount`). Uma consulta de 2 segundos teria evitado:

```text
$ python .claude/skills/solid-edge-com/scripts/apiq.py members Edge | grep -i face
Edge.GetFaces(2 params) -> void  [dispid 75]   OUT: tem [out]/[in,out]   (SolidEdgeGeometry)
```

Só existe `GetFaces`, e com `[out]`. Regra prática: **um membro que você "lembra" e que o índice não lista não existe.**

---

### 4.2 O laço de descoberta, em passos

![O laço de descoberta](livro-api-se/img/cap04-laco-descoberta.svg)

*Sete passos; quase sempre a resposta está nos passos 2 e 3. Os demais entram quando o anterior não respondeu.*

1. **Pergunta.** Escreva o nome que você lembra como *hipótese*. Anote também a unidade esperada (Capítulo 3).
2. **Índice (`apiq.py`).** Existe? Quantos parâmetros? Qual o valor do enum? (4.4)
3. **Dump / interop.** Direção por parâmetro (`[in]`, `[out]`, `[in,out]`, `[opt]`): é o que prevê erro de marshaling. (4.3, 4.6)
4. **Objeto vivo (espião).** Propriedades como `Face.Geometry` devolvem `IDispatch`: o índice não diz o tipo real, só o objeto vivo diz. (4.7, 4.8)
5. **Gravador da interface.** Antes de concluir "a API não consegue", faça a ação **à mão** no SE e compare o antes e o depois. (4.9)
6. **Sonda descartável.** Uma pergunta por rodada, numa peça nova, medindo o resultado. (4.10)
7. **Registrar na memória.** Fato + selo + data + versão + como foi confirmado. (4.11)

Duas regras de conduta valem para todos os passos (SKILL.md): **não destrutivo primeiro** (a primeira sonda só lê e escreve log) e **trabalhe só em documentos que você criou**.

---

### 4.3 O que a instalação já traz

![O inventário da instalação](livro-api-se/img/cap04-inventario.svg)

*Registro, pasta Program, interops e tabelas de DATA: tudo legível sem licença e sem o SE aberto.*

Números do inventário completo do SE 2026 (✅ medido, `references/inventory-and-binding.md`, build 226.00.08.004): **45 typelibs lidas** (1 falhou, `FEAAnalysisAdaptor.tlb`, `TYPE_E_CANTLOADLIBRARY`), 3 737 tipos, 2 147 interfaces/dispinterfaces, 193 coclasses, 1 371 enums com 12 049 valores, 51 918 membros, 76 348 parâmetros, dos quais 29 772 são `[out]`/`[in,out]` e 6 488 `[optional]`. São **33 `.tlb` soltos mais 11 typelibs embutidas** em `.dll`/`.exe`/`.ocx`/`.dcx`: uma varredura só de `*.tlb` perde `PropAuto.dll`, `SEScreenCapture.dll`, `autosketch.dll`, `basic.dcx` e `SECatiaV5Trans.exe` (que não tem `.tlb` nenhum). A versão da typelib é `1.0` em todas: **não** acompanha a versão do SE.

#### Achar a instalação pelo registro

A chave **mudou de lugar**: no SE 2026 é `HKLM\SOFTWARE\Siemens\Solid Edge\Version 226\CurrentVersion`; a antiga `Unigraphics Solutions` não existe mais. Código que só olha a antiga falha em silêncio.

```csharp
using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;

static string SolidEdgeProgramFolder()
{
    foreach (var vendor in new[] { "Siemens", "Unigraphics Solutions" })
    {
        using var se = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\{vendor}\Solid Edge");
        if (se is null) continue;
        foreach (var v in se.GetSubKeyNames()
                     .Where(n => n.StartsWith("Version", StringComparison.OrdinalIgnoreCase))
                     .OrderByDescending(n => n, StringComparer.OrdinalIgnoreCase))
        {
            using var cv = se.OpenSubKey($@"{v}\CurrentVersion");
            var p = cv?.GetValue("InstallPath") as string ?? cv?.GetValue("PathName") as string;
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p)) return p;
        }
    }
    return null;
}
```

Rodei este código (net8.0-windows, x64) na máquina de escrita deste capítulo e ele devolveu `C:\Program Files\Siemens\Solid Edge 2026\Program`. Valores úteis sob `CurrentVersion`, lidos no mesmo registro:

```text
InstallDir        : C:\Program Files\Siemens\Solid Edge 2026\
InstallPath       : C:\Program Files\Siemens\Solid Edge 2026\Program
PreferencesPath   : C:\Program Files\Siemens\Solid Edge 2026\Preferences
Version           : 226.00
Build             : 226.00.10.003 x64
InstalledLanguage : 1046          (pt-BR)
```

Repare no `Build`: esta máquina tem **226.00.10.003**, enquanto o índice embutido na skill foi gerado na **226.00.08.004**. Por isso o índice é "uma build": para outra, trate-o como pista e confirme no objeto vivo ou na reflexão do interop (4.6).

---

### 4.4 `apiq.py`: consultar o inventário em vez de carregá-lo

O dump completo tem ~45 MB de JSON; **nunca o leia inteiro**. O `apiq.py` (`../.claude/skills/solid-edge-com/scripts/apiq.py`, só biblioteca padrão do Python) consulta:

| Comando | Responde |
|---|---|
| `apiq.py type "^Face$"` | tipos cujo nome casa |
| `apiq.py members HoleData` | todos os membros de um tipo |
| `apiq.py find "^GetRange$"` | membros por nome, em qualquer tipo |
| `apiq.py sig "Face.GetRange"` | assinatura e flags por parâmetro |
| `apiq.py enum "FeatureStatus"` | enum com valores |
| `apiq.py const "^igQuery"` | constantes por nome |
| `apiq.py value 1216476310` | **busca reversa**: que constante é este número? |
| `apiq.py outparams "^Face$"` | membros com `[out]`/`[in,out]` |
| `apiq.py stats` | totais por typelib |

(`events` também existe, mas só com o `api.json`.) Rode a partir da raiz do repo. **Sem o `api.json`, o `apiq.py` usa o índice embutido e avisa na primeira linha**: ele informa existência, número de parâmetros, DISPID, retorno e a marca `OUT`, mas **não** o nome nem a direção de cada parâmetro. Para o detalhe por parâmetro: gere o `api.json` com o `ApiDump` (`scripts/ApiDump`, precisa de SE instalado, sem licença) e aponte com `--db` ou `APIQ_DB`; ou use a reflexão do interop (4.6), que dá direção em segundos. `value` é o que as pessoas esquecem e mais precisam: um número mágico de um log vira nome.

---

### 4.5 Exemplo trabalhado: "esta face é um cilindro? qual o raio?"

Tarefa: dada uma face selecionada pelo usuário, decidir se é um cilindro (um furo, um pino) e ler o raio. Abaixo, cada passo do laço com a **saída real** (resumida). Passos 1 a 3 e 6 eu rodei nesta máquina; os passos do objeto vivo (4) mostram o formato conforme o código da ponte, **sem executar o SE** (veja 4.8).

**Passo 1 — hipótese.** "A face tem `.Type`; se for cilindro, tem `.Radius`." Hipótese, não código.

**Passo 2 — índice: o que `Face` tem?**

```text
$ python .claude/skills/solid-edge-com/scripts/apiq.py members Face | grep -E "\.(Type|Geometry|Body|Edges|Area)\("
prop r Face.Body(0 params) -> IDispatch  [dispid 37]   (SolidEdgeGeometry)
prop r Face.Edges(0 params) -> IDispatch  [dispid 38]   (SolidEdgeGeometry)
prop r Face.Geometry(0 params) -> IDispatch  [dispid 39]   (SolidEdgeGeometry)
prop r Face.Type(0 params) -> GNTTypePropertyConstants  [dispid 48]   (SolidEdgeGeometry)
prop r Face.Area(0 params) -> double  [dispid 224]   (SolidEdgeGeometry)
```

Duas descobertas: `Face.Type` existe e devolve um enum (`GNTTypePropertyConstants`); e `Face.Geometry` devolve **`IDispatch`**, ou seja, o índice não diz que objeto vem de lá.

**Passo 2b — `Face` tem `Radius`?**

```text
$ python .claude/skills/solid-edge-com/scripts/apiq.py find "^Radius$"
prop rw ArcSegment.Radius(0 params) -> double  [dispid 7]   (SolidEdgeAssembly)
... (várias)
prop r Cylinder.Radius(0 params) -> double  [dispid 207]   (SolidEdgeGeometry)
prop r Circle.Radius(0 params) -> double  [dispid 350]   (SolidEdgeGeometry)
```

`Face.Radius` **não** está na lista; `Cylinder.Radius` está. Hipótese refutada: o raio mora no objeto de `Face.Geometry`, não na face.

**Passo 2c — o enum e o valor do cilindro.**

```text
$ python .claude/skills/solid-edge-com/scripts/apiq.py const "^igCylinder$"
  -114972029  igCylinder   GNTTypePropertyConstants   (SolidEdgeConstants+SolidEdgeGeometry)
$ python .claude/skills/solid-edge-com/scripts/apiq.py value -114972029
igCylinder   GNTTypePropertyConstants   (SolidEdgeConstants+SolidEdgeGeometry)
$ python .claude/skills/solid-edge-com/scripts/apiq.py value 167551075
igFace       GNTTypePropertyConstants   (SolidEdgeConstants+SolidEdgeGeometry)
```

O valor é **negativo** (`-114972029`): compare como `int` (Capítulo 3). E `167551075` é `igFace`, o que revela a pegadinha do SKILL.md: **`Face.Type` é topologia (sempre `igFace`), nunca forma**; a forma está em `Face.Geometry.Type`. Os membros do tipo `Cylinder`:

```text
$ python .claude/skills/solid-edge-com/scripts/apiq.py members Cylinder
Cylinder.GetBasePoint(1 params) -> void   OUT
Cylinder.GetCylinderData(3 params) -> void   OUT
prop r Cylinder.Type(0 params) -> GNTTypePropertyConstants
prop r Cylinder.Radius(0 params) -> double  [dispid 207]
```

**Passo 3 — direção por parâmetro (reflexão do interop, PowerShell 5.1).** O índice embutido diz só "`GetCylinderData`, 3 params, OUT". Para a direção:

```powershell
$p  = 'C:\Program Files\Siemens\Solid Edge 2026\Program\'
$g  = [Reflection.Assembly]::LoadFrom($p + 'interop.SolidEdgeGeometryLib.dll')
$m  = $g.GetType('SolidEdge.Geometry.Interop.Cylinder').GetMethod('GetCylinderData')
$m.GetParameters() | % { "{0,-12} {1,-16} in={2} out={3}" -f $_.Name, $_.ParameterType.Name, $_.IsIn, $_.IsOut }
```

```text
BasePoint    Array&           in=True out=True
AxisVector   Array&           in=True out=True
Radius       Double&          in=False out=True
```

Dois arrays `[in,out]` (precisam chegar alocados) e um `double` `[out]` puro. O mesmo para `Face.GetRange`: `Array&` com `in=True out=True`, nos dois parâmetros.

> **Fontes que discordam.** `../docs/api/SolidEdgeGeometry.md` lista `GetRange([out] MinRangePoint: Array, [out] MaxRangePoint: Array)`, com `[out]`. O interop da instalação (e o `api.json`, segundo `com-rules.md`) dizem `[in,out]`. O catálogo gerado perde o `[in]`. É o caso típico de "confira na camada de cima" (4.12): se você seguisse o catálogo e passasse `ref null`, teria `E_INVALIDARG`.

**Passo 4 — objeto vivo: que tipo é `Face.Geometry`?** Com a ponte MCP ligada e uma face cilíndrica selecionada (chamadas descritas em 4.8):

```json
{"caminho": "sel[1].Geometry", "profundidade": 0}
```

O formato da resposta, conforme `DescribeValue` em `../src/AutoEDM.Core/Mcp/SeToolRunner.Autonomy.cs`, é `caminho  =  objeto COM <Tipo>  →  guardado como $N`, seguido da lista de propriedades com valor e métodos. Esperado: `Cylinder` (o nome da interface na typelib, que é o que o espião mostra). **Esperado, não medido por mim aqui.** Depois:

```json
{"caminho": "sel[1].Geometry.Radius"}
{"caminho": "sel[1].Geometry.Type"}
```

`Radius` volta em **metros**; `Type` deve ser `-114972029`.

**Passo 6 — código final** (sai da pesquisa; falta só testar numa peça nova):

```csharp
const int igCylinder = -114972029;                        // apiq.py value -114972029
dynamic geo = face.Geometry;                              // IDispatch: tipo real só em runtime
if (Convert.ToInt32(geo.Type) == igCylinder)
{
    double raioMm = Convert.ToDouble(geo.Radius) * 1000.0; // COM devolve metros
    Console.WriteLine($"Cilindro Ø{2 * raioMm:0.###} mm");
}
```

**Passo 7 — memória.** Anote: "`Face.Geometry` devolve `IDispatch`; cilindro = `igCylinder` (`-114972029`); raio em `Geometry.Radius`, metros. Fonte: apiq + reflexão do interop 2026 (📘). Falta ✅ medido numa face real." Quando uma sonda confirmar, promova para ✅ com data e versão (este mesmo padrão aparece no repo: `FaceStyle.StyleName`, `HoleData.HoleDiameter`).

---

### 4.6 Interops da instalação e early binding no .NET 10

![Mapa das fontes de verdade](livro-api-se/img/cap04-mapa-fontes.svg)

*Da mais confiável (objeto vivo) à menos (catálogos e memória). O interop e a typelib respondem "existe/direção"; só o vivo e as notas medidas respondem "como se comporta".*

Os **13 `interop.SolidEdge*Lib.dll`** vêm com o SE (versão da build, assinados, metadados .NET Framework). Consequências (✅ medido, `inventory-and-binding.md`):

1. Não precisa de `tlbimp`, que muitas vezes nem existe na máquina.
2. **Não use o NuGet `Interop.SolidEdge` da comunidade**: ele fica atrás da build instalada (já houve add-in com pacote 219 contra SE 2026) e é a origem de uma divergência de direção de parâmetro.
3. Nos interops da instalação a **direção é preservada**: `Face.GetRange` é `ref Array` (In+Out), `Occurrence.GetTransform` é `out double`×6. Conferi por reflexão nesta máquina. Note que `SAFEARRAY(double)*` vira **`System.Array&`**, não `double[]&`: mesmo em early binding você passa uma variável `Array`, nunca literal.
4. Em 46 294 membros comparados typelib x interop: **0** divergências de aridade e 0 membros faltando.

Na dúvida de assinatura, esta função de PowerShell 5.1 (testada aqui) mostra qualquer método:

```powershell
function Show-Sig($asm, $type, $method) {
  foreach ($mi in $asm.GetType($type).GetMethods() | ? Name -eq $method) {
    $method + '(' + (($mi.GetParameters() | % { $_.ParameterType.ToString() + ' ' + $_.Name +
      ' [in=' + $_.IsIn + ' out=' + $_.IsOut + ']' }) -join ', ') + ') -> ' + $mi.ReturnType
  }
}
```

Exemplo real: `Show-Sig $part 'SolidEdge.Part.Interop.Models' 'AddFiniteExtrudedProtrusion'` mostra `NumberOfProfiles Int32`, `ProfileArray Array& [in=True out=False]`, `ProfilePlaneSide FeaturePropertyConstants`, `ExtrusionDistance Double`, quatro `Object` opcionais e retorno `SolidEdge.Part.Interop.Model` (o `[out] BaseFeature` virou retorno).

**Early binding no .NET 10 funciona** (✅ medido: um projeto `net10.0-windows` x64 compilou com 0 avisos e 0 erros e carregou os 5 assemblies; metadados .NET Framework carregam bem porque são interops puros). A armadilha é o carregamento: **referenciar compila, mas não carrega**, porque as DLLs estão em `Program Files`, fora do caminho de sondagem.

```xml
<Reference Include="interop.SolidEdgePartLib">
  <HintPath>C:\Program Files\Siemens\Solid Edge 2026\Program\interop.SolidEdgePartLib.dll</HintPath>
  <EmbedInteropTypes>false</EmbedInteropTypes>
  <Private>false</Private>
</Reference>
```

Sem mais nada: `FileNotFoundException: Could not load file or assembly 'interop.SolidEdgePartLib'`. **Não corrija com `Private=true`**: copiar congela uma build dentro do seu app. Resolva em tempo de execução a partir da instalação detectada (compila em .NET 8; verificado):

```csharp
using System.Runtime.Loader;

string seProgram = SolidEdgeProgramFolder();     // da seção 4.3
AssemblyLoadContext.Default.Resolving += (ctx, name) =>
{
    string candidate = Path.Combine(seProgram, name.Name + ".dll");
    return File.Exists(candidate) ? ctx.LoadFromAssemblyPath(candidate) : null;
};
```

(No .NET Framework 4.7.2 não existe `AssemblyLoadContext`; use `AppDomain.CurrentDomain.AssemblyResolve`.) Quando usar qual:

| | late (`dynamic`) | early (interops) |
|---|---|---|
| compila sem SE instalado | sim | não |
| sobrevive a outra versão do SE | sim | resolver em runtime |
| compilador pega enum do tipo errado | não | sim (o caso `ApplicationGlobalConstants`, Capítulo 3) |
| delegates de evento tipados | via reflexão | sim (230 delegates em `FrameworkLib`) |
| erro de digitação de membro | em runtime (`0x80131500`) | em compilação |

Padrão recomendado: **late binding para as chamadas, early binding só onde compra algo** (elementos de SAFEARRAY tipados, delegates de evento, enums que colidem). Namespaces: interop da instalação = `SolidEdge.Part.Interop.*`; NuGet = `SolidEdgePart.*` (o repo ainda tem código do segundo tipo, por exemplo `SolidEdgeGeometry.Face[0]` em `SurfaceBlockBuilder.cs`).

---

### 4.7 O espião de objeto vivo: o tipo real por `IDispatch`/`ITypeInfo`

Num objeto late-bound, `GetType().Name` devolve sempre `__ComObject`, que não informa nada. O tipo real vem do `ITypeInfo` do `IDispatch`: o mesmo que o Solid Edge Spy usa. Versão mínima, adaptada de `../src/AutoEDM.Core/Com/ComDiagnostics.cs` (`TypeNameOf`) e compilada aqui em .NET 8:

```csharp
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

[ComImport, Guid("00020400-0000-0000-C000-000000000046"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDispatchLite
{
    [PreserveSig] int GetTypeInfoCount(out uint pctinfo);
    [PreserveSig] int GetTypeInfo(uint iTInfo, int lcid, out ITypeInfo ppTInfo);
}

static string TypeNameOf(object com)
{
    if (com == null || !Marshal.IsComObject(com)) return null;
    ITypeInfo ti = null;
    try
    {
        var disp = com as IDispatchLite;
        if (disp == null) return null;
        if (disp.GetTypeInfoCount(out uint n) != 0 || n == 0) return null;
        if (disp.GetTypeInfo(0, 0, out ti) != 0 || ti == null) return null;
        ti.GetDocumentation(-1, out string name, out _, out _, out _);
        return string.IsNullOrEmpty(name) ? null : name;   // ex.: "Cylinder", "Face"
    }
    catch { return null; }
    finally { if (ti != null) Marshal.ReleaseComObject(ti); }
}
```

O `ComDiagnostics` do repo vai além e é a base do espião: `DumpObject(label, obj, maxDepth)` lista as **propriedades com valor** de cada getter sem argumento, **assinatura completa dos métodos** e **expande coleções** (mostra `Count` e os 5 primeiros itens); `LogSignatures(obj, "Método")` imprime parâmetros e direção do objeto vivo; e toda chamada **alimenta** o dump acumulado `SE_API_dump_<versão>.txt` em `%LOCALAPPDATA%\AutoEDM\logs` (cada objeto tocado harvesta a typelib; reexecutar nunca perde o já gravado). Esse dump é texto: **faça `grep`, nunca carregue inteiro**.

Um truque do espião: **selecione a última feature criada à mão** e despeje com profundidade 1. As referências `.Parent` encadeiam e o dump mostra `Name`/`Type` de cada feature irmã, ou seja, a receita completa em ordem de criação. O que **não** se deve fazer é recursar por `Application`/`Parent`/`Document`/`Documents`/`ActiveDocument`: são ~250 linhas de ruído por seleção.

---

### 4.8 A ponte MCP do AutoEDM como laboratório ao vivo

Quando o AutoEDM está carregado no SE e a ponte MCP está ligada, **a resposta ao vivo é uma chamada de ferramenta**, sem sonda, sem rebuild, sem o usuário clicar. É a primeira coisa a tentar antes de escrever uma sonda (`discovery.md`). Ela nasce em **somente-leitura**; só o botão "Liberar escrita" na faixa libera as ferramentas de escrita, e nenhum agente liga essa chave.

| Pergunta | Ferramenta | Escrita? |
|---|---|---|
| Esse membro existe no objeto VIVO e o que devolve? | `se_com_ler` com `caminho` | não |
| Quais os parâmetros reais deste método? | `se_com_ler` com `"assinaturas": ["GetTransform"]` | não |
| O que este objeto expõe? | `se_com_ler` com `"profundidade": 0..2` | não |
| O que o usuário selecionou, em detalhe? | `se_inspecionar_selecao` (`profundidade` 0 a 3, padrão 1) | não |
| Chamar e ver | `se_com_chamar` | **sim** |
| Selecionar para eu ver destacado | `se_selecionar` | não |
| Ver a tela | `se_captura` (JPG da janela ativa) | não |

**Sintaxe do caminho** (`../src/AutoEDM.Core/Mcp/ComPath.cs`): raiz + passos separados por ponto. **Raízes:** `app` (`Application`), `doc` (documento ativo), `sel` (`SelectSet`), `janela` (janela ativa), `docs` (`Documents`) e `$N` (objeto devolvido antes: cada pedido é independente, então o `$N` é como você encadeia). Índice com parênteses ou colchetes (`Item(1)` = `[1]`); texto entre aspas. Exemplos: `doc.Models.Item(1).Body.Faces(1).Count`, `docs[2].Name`, `sel[1].Geometry.Radius`.

**Em leitura, cada passo é uma leitura de propriedade** (`DISPATCH_PROPERTYGET`); a única chamada de método aceita é `Item`. Assim um caminho de leitura **não tem como** executar `Delete`, `Save` ou `Close` por engano. Se o passo é método, a mensagem de erro diz: use `se_com_chamar`.

Sequência típica de descoberta:

```json
{"caminho": "doc.Models.Item(1).Body.Faces(1).Count"}
{"caminho": "doc.Occurrences.Item(1)", "profundidade": 0}
{"caminho": "doc.Occurrences.Item(1)", "assinaturas": ["GetTransform"]}
```

A terceira devolve os parâmetros com `[out]`/`[in,out]` lidos do `ITypeInfo` do **objeto vivo**, a fonte que vence quando as outras divergem. Comprimentos vêm em **metros** e coleções começam em 1, como sempre.

**`se_com_chamar`** (exige escrita liberada): executa método ou define propriedade (`"definir": true`). **Nada é conferido**: confira a assinatura antes, lembre as unidades e que um `Add` que não levanta erro pode ter falhado (leia `Status` e meça). Argumentos em JSON (`BuildArgs`):

| Forma | Vira |
|---|---|
| `3`, `0.02`, `"texto"`, `true` | `int`, `double`, `string`, `bool` |
| `null` | `Type.Missing` (parâmetro opcional omitido) |
| `{"ref":"caminho"}` | o objeto COM daquele caminho |
| `{"doubles":[..]}`, `{"ints":[..]}`, `{"textos":[..]}` | array tipado |
| `{"out":"double"}` / `int` / `bool` / `texto` | saída **escalar tipada** |
| `{"out":"doubles","n":3}` / `{"out":"ints","n":2}` | `[in,out]` com array **alocado** |
| `{"out":"valor"}` | VARIANT/objeto de saída |

Por que as saídas são tipadas: uma saída escalar sem tipo, por referência num `double*`, dá `DISP_E_TYPEMISMATCH` (✅ medido em `Occurrence.GetTransform`, 2026-11-10); e a ponte usa `InvokeMember` com `ParameterModifier` nas posições by-ref, justamente para os `[out]` não voltarem zerados (Capítulo 3). Exemplo (ler o `GetTransform` de uma ocorrência):

```json
{"caminho": "doc.Occurrences.Item(1)", "membro": "GetTransform",
 "args": [{"out":"double"},{"out":"double"},{"out":"double"},
          {"out":"double"},{"out":"double"},{"out":"double"}]}
```

A resposta traz o retorno e uma linha `saída do argumento N: ...` para cada by-ref. (O formato vem do código; não executei esta chamada.)

**`se_inspecionar_selecao`** é o espião ligado ao clique do usuário: o usuário seleciona (ou você monta a seleção com `se_selecionar`), e a ferramenta devolve o tipo COM real, propriedades com valor, métodos e coleções de cada item. **Cada chamada engorda** o dump acumulado `SE_API_dump_<versão>.txt`. E `se_captura` mostra o que o SE está exibindo, para você conferir "fez mesmo o que penso?".

**Limites:** a ponte é do AutoEDM (precisa do add-in carregado); `se_com_ler` não vê o que está fora do caminho de objetos (por exemplo, não executa métodos); e o resultado de `se_com_chamar` vale no SE em que roda (SE 2023 vivo na validação do autor da ponte). Nunca experimente na peça do usuário: crie uma peça nova (`se_nova_peca`) ou trabalhe só em documentos seus.

---

### 4.9 O gravador: grave a ação da interface antes de concluir que a API não consegue

Quando você não acha o caminho de API para algo que a interface faz, **faça a ação à mão e observe**. O gravador tira um *snapshot* dos **nomes** dos itens de toda coleção sob `Constructions`, `Models.Item(1)` e `DesignEdgebarFeatures` (enumerando **genericamente**, via `GetMemberNames`, e guardando os membros com `.Count`: uma lista fixa perde a coleção onde a feature realmente cai), espera você trabalhar, tira outro e compara **por nome** (não por contagem: a costura de superfícies *consome* as de entrada, então a contagem cai; o nome pega adições e remoções). Registre a identidade do documento (`Name/Type/Models.Count`): diff vazio quase sempre significa que o `ActiveDocument` não era a peça editada.

Na ponte: `se_gravador_iniciar` (a foto) → você faz a operação no SE → `se_gravador_gravar` (devolve tipo e propriedades das features criadas à mão). Caso real (✅ medido, 2026-11-09): três rodadas de "vários `Holes2d` + `Holes.AddFinite`" cortaram **um** furo; o gravador, num Furo de 3 furos feito à mão, mostrou que ele cai em **`UserDefinedPatterns`** (não em `Holes`), com **um** `ProfileSet` de 3 perfis. Isso levou direto à receita `UserDefinedPatterns.AddByProfiles` (Capítulo 6). As duas linhas a ler primeiro: **a coleção onde a feature caiu** e o `Profiles.Count` do `ProfileSet` novo. (O índice confirma: `UserDefinedPatterns.AddByProfiles(3 params) -> UserDefinedPattern*`.)

> ⚠️ **Armadilha do gravador.** Nem toda ação visível cria uma feature na árvore: algumas aplicam geometria sem registro e o gravador diz "nada mudou" num sucesso. O indício é um item **existente** migrando de coleção, em vez de um nome novo aparecer.

---

### 4.10 A sonda descartável

Uma **sonda** é um programa pequeno que faz *uma* pergunta ao SE e registra a resposta. O repo tem várias em `../tools/*Probe`. Regras (SKILL.md, "Working loop"):

1. **Não destrutivo primeiro:** só lê, introspecciona e escreve log, até a API estar confirmada.
2. **Uma pergunta por rodada**; cada log responde uma incógnita.
3. **Logs numerados** (`App NNN.log`) para comparar rodadas.
4. **Carimbe a build carregada com o CAMINHO completo** e `File.GetLastWriteTime`: build velha e nova são idênticas até você ver de que pasta vieram.
5. **Isole o experimental do que funciona**: uma feature que falha no meio pode envenenar o proxy e quebrar o passo que antes funcionava.
6. **Quando uma ferramenta "não acha nada", faça-a despejar a estrutura** (ocorrências, corpos, número de faces) em vez de um `continue` silencioso.
7. **Trabalhe só em documentos que você criou**, numa pasta de rascunho. Anote `Documents.Count` antes; se o usuário tem algo aberto, diga e pare. Salve e restaure `Application.DisplayAlerts`.

**Sonda de fora do SE, sem rebuild** (como se achou o `Attach`/`GetFaces`/cor em minutos): Windows PowerShell **5.1** (`powershell.exe`, .NET Framework; o `pwsh` 7 não tem `GetActiveObject`) com `Add-Type -Path Probe.cs -ReferencedAssemblies Interop.SolidEdge.dll` compila um helper C# que faz `Marshal.GetActiveObject("SolidEdge.Application")` e chama tudo por `InvokeMember` + `ParameterModifier` (não `dynamic`, que não enxerga type info entre processos). Duas pegadinhas do PowerShell que parecem erro de COM: um `double[]` em `@($a)` é **achatado** em três argumentos ("number of parameters does not match"), então escreva `[object[]]$args = ,$a`; e um script block convertido em `Func[object]` devolve `PSObject`, então guarde o objeto COM num campo estático de uma classe do `Add-Type`. Com a ponte, o próprio pipe `AutoEDM.Bridge.v1` aceita uma linha JSON feita à mão.

Nunca teste uma escrita na peça do usuário. E uma regra que custou caro (✅ medido, SE 2023, 2026-10-19): **nunca `SaveCopyAs` + `Documents.Open` + `Close` numa peça em edição no contexto da montagem**: a cópia saiu sem geometria e a peça original perdeu o corpo na memória, com trabalho não salvo.

---

### 4.11 As tabelas de DATA: strings mágicas sem rodar o SE

A typelib dá a *forma* de uma chamada; nunca diz que **strings** um `[in] BSTR` aceita (`HoleData.Standard`/`SubType`/`Size`, `ThreadDataByDescription`, nomes de material e estilo). Elas vêm de arquivos sob `Preferences\` da instalação, legíveis sem licença e sem SE aberto, **no idioma da instalação**:

```powershell
$pr = 'C:\Program Files\Siemens\Solid Edge 2026\Preferences'
Get-ChildItem "$pr\Holes" | Select -First 8 Name      # ANSI Inch.xlsx, ANSI Metric.xlsx, DIN Metric.xlsx, ISO Metric.xlsx ...
Get-Content "$pr\HOLES.TXT" | ? { $_ -notmatch '^\s*\\\\' -and $_.Trim() } | Select -First 3
```

```text
BeginInch
0.021  ; 0.0175 ; 0.0154 ; #0000-160       ; MINEATURE_STD
0.034  ; 0.0293 ; 0.0279 ; #000-120        ; MINEATURE_STD
```

O `HOLES.TXT` é texto separado por `;`, com comentários iniciados por `\\`; o texto da coluna de rosca é literalmente a string que a API espera. Os `Holes\<Padrão>.xlsx` são o banco moderno: **o nome do arquivo é a string `Standard`**, as abas são os tipos de furo e as colunas `Sub Type`/`Size` são as outras duas strings. Um `.xlsx` é um zip: descompacte e leia `xl/worksheets/sheetN.xml` contra `xl/sharedStrings.xml`, sem Excel. Confira o caminho em runtime, não fixe: muitos são valores de `Application.GetGlobalParameter` (`seApplicationGlobalHoleSizeFile = 61`, `seApplicationGlobalHolesDatabaseFolder = 498`), e um site pode apontar para uma cópia customizada. Ler a tabela também diz o que o SE **não** faz: o `HOLES.TXT` não tem coluna de passo, então nada que exija passo (hélice de rosca física) sai dele. Outros: `Materials\`, `Gagetable.xls`, `SE-LimitsAndFitsTable*.txt`, `propseed.txt`.

---

### 4.12 Registrar na memória, e em quem confiar

O último passo é o que faz o laço valer: **registre o resultado** no arquivo certo (`references/*.md` da skill ou `docs/MEMORIA_SOLID_EDGE_COM.md`), com quatro hábitos:

- **Diga qual fonte confirmou.** Elas discordam; reflexão e typelib são verificação cruzada, o objeto vivo vence.
- **Diga quando algo NÃO foi reproduzido e em que condições.** O que valeu num molde de 45 relações e não num caso de teste de 1 relação é *condicional*, e a condição é a parte útil.
- **Mantenha os erros corrigidos, marcados como corrigidos.** Vários itens descrevem mecanismos perseguidos por dias e que estavam errados; o caminho errado merece um parágrafo, senão o próximo leitor o reconstrói.
- **Use os selos e a data e a versão:** ✅ medido (SE, versão, data), 📘 typelib (existe, N parâmetros), ⚠️ armadilha (sintoma → causa → correção). A memória do repo ainda usa também ❌ não funciona, 🟡 hipótese e ⛔ bloqueado.

A ordem de confiança é a do mapa do 4.6: **medido ao vivo** > **código que roda** > **typelib/interop (existência, aridade, direção)** > **catálogos amplos, não medidos** (`SolidEdge_API_COM_Referencia_Completa.md` e `..._Assinaturas_Enums_Fluxos.md` servem de mapa de nomes, mas toda assinatura tirada deles deve ser conferida no índice antes de entrar no código). O catálogo já listou `HoleDataCollection.Add` com 7 parâmetros quando o interop mostra 21: **o dump vence**. `../docs/PROJECT.md` e a seção in-place de `../docs/COM_INTEGRATION.md` estão desatualizados (a hipótese `Occurrence.Activate = true` foi refutada).

---

### Resumo

- **Nunca adivinhe um membro**: se o `apiq.py` não o lista, ele não existe. Variações de nome até "ir" gastam rodadas; `Edge.Faces` não existe, `Edge.GetFaces` sim.
- O **laço**: pergunta → índice → direção por parâmetro → objeto vivo → gravador → sonda descartável → memória. As respostas costumam estar nos passos 2 e 3.
- A instalação traz **33 `.tlb` + 11 embutidas**, **13 interops** e as **tabelas de DATA**: tudo legível sem licença. Ache a pasta pelo registro (`Siemens`, depois `Unigraphics Solutions`).
- O **índice embutido** do `apiq.py` é de uma build e não traz direção por parâmetro; use o `api.json` ou a **reflexão do interop** (`IsIn`/`IsOut`). Catálogos gerados (`docs/api`) podem perder o `[in]`.
- Propriedades `IDispatch` (`Face.Geometry`) só revelam o tipo no **objeto vivo**: `ITypeInfo` ou `se_com_ler`.
- A **ponte MCP** é o laboratório: `se_com_ler` (leitura, só propriedade e `Item`), `se_com_chamar` (escrita, saídas tipadas), `se_inspecionar_selecao`, `se_captura`.
- Quando a API "não faz" o que a interface faz, **grave a ação à mão** antes de concluir.
- **Early binding no .NET 10 funciona** (resolva os interops em runtime, sem `Private=true`); mantenha late binding para as chamadas.
- **Registre** cada achado com selo, data, versão e fonte, inclusive o que foi refutado.

### Exercícios

1. Sem abrir o SE, responda só com `apiq.py` e a reflexão do interop: quantos parâmetros tem `Occurrence.PutOrigin`, quais são `[out]` em `Edge.GetFaces`, e qual o valor de `igFeatureFailed`. Anote qual comando usou para cada.
2. Compare `docs/api/SolidEdgeGeometry.md` com a reflexão do interop para `Face.GetRange` e para `Cylinder.GetCylinderData`. Em que a direção diverge e por quê isso importaria numa chamada?
3. Rode o `SolidEdgeProgramFolder()` do 4.3 na sua máquina e compare o `Build` do registro com o do índice. O que muda no seu nível de confiança no índice?
4. Com o SE e a ponte ligados, numa peça nova, use `se_com_ler` para: contar as faces (`doc.Models.Item(1).Body.Faces(1).Count`), descobrir o tipo de `sel[1].Geometry` depois de selecionar uma face, e pedir `"assinaturas": ["GetRange"]` de uma face. Compare com o que o `apiq.py` disse.
5. Grave uma ação à mão (por exemplo, um furo): `se_gravador_iniciar`, faça o furo, `se_gravador_gravar`. Em qual coleção a feature caiu e quantos perfis tem o `ProfileSet` novo?

---

**Não verificado neste capítulo:** nenhuma chamada ao SE foi executada; as respostas dos passos 4 e 8 (tipo `Cylinder` de `Face.Geometry`, formato de saída da ponte, `GetTransform` por `se_com_chamar`) vêm do código-fonte e das notas, não de execução. O índice embutido do `apiq.py` é de outra build (08.004) que a desta máquina (10.003); a direção `[in,out]` foi conferida por reflexão nos interops 2026 da máquina, não por um `api.json`.

# Parte II — Peça

*Do documento vazio ao sólido: planos, esboço, recursos, furos, variáveis e o que esvazia o Ctrl+Z.*

## Capítulo 5 — O documento de peça e o esboço

**Neste capítulo** você vai criar, abrir e salvar uma peça (`.par`) pela API; entender de verdade a diferença entre modelagem **síncrona** e **ordenada** (é a fonte de metade dos erros do Cap. 6); achar os planos de referência **pela normal**, não pelo índice; desenhar um perfil (linhas, círculo, arco, centro de furo) em coordenadas locais (U, V) e convertê-las de e para o espaço 3D; e saber o que fazer com o esboço depois que ele virou geometria. No fim você terá um conjunto pequeno de funções auxiliares (`Se.Mm`, `Se.Call`, `Se.ReadPlane`, `Se.Frame`…) que o Cap. 6 reaproveita.

Mapa local — o pedaço da árvore de objetos que este capítulo cobre:

```mermaid
graph TD
    APP[Application] --> DOCS[Documents]
    DOCS --> PD[PartDocument<br/>ModelingMode 1 ou 2]
    PD --> RPS[RefPlanes] --> RP[RefPlane<br/>GetNormal / GetRootPoint]
    PD --> PSS[ProfileSets] --> PS[ProfileSet] --> PRS[Profiles] --> PR[Profile]
    PR --> L2[Lines2d]
    PR --> C2[Circles2d]
    PR --> A2[Arcs2d]
    PR --> H2[Holes2d]
    PR --> R2[Relations2d]
    PR --> DIM[Dimensions]
    PD --> MS[Models] --> M[Model]
    PD --> HDC[HoleDataCollection]
    PD --> VAR[Variables]
```

Convenções do livro que aparecem em todo código aqui: a API fala em **metros e radianos**; os helpers `Mm(x)` e `Deg(x)` fazem a conversão e **nenhum número de comprimento entra "solto"** numa chamada COM. Coleções começam em 1. Os selos de confiança são `✅ medido` (visto no SE ao vivo, com a fonte), `📘 typelib` (o membro existe e tem N parâmetros, mas o comportamento não foi medido) e `⚠️ armadilha` (erro real, com sintoma → causa → correção).

---

### 5.1 Criar, abrir e salvar uma peça

Uma peça é um `PartDocument`, filho de `Application.Documents`. Quem cria é o `Documents.Add`:

```csharp
dynamic app = /* Cap. 2: conexão ao SE aberto */;

dynamic doc = app.Documents.Add("SolidEdge.PartDocument");          // template padrão do SE
// com um template seu (ex.: o da empresa):
// dynamic doc = app.Documents.Add("SolidEdge.PartDocument", @"C:\Templates\Minha Peca.par");
```

- ✅ medido (SE 2023, `CHANGELOG.md` de 2026-11-10): `Documents.Add("SolidEdge.PartDocument")` devolve o documento já ativo. `Documents.Add` tem 2 parâmetros na typelib (📘): o ProgID e, opcional, o caminho de um template.
- ✅ medido: o template padrão do SE 2023 abre a peça em modelagem **síncrona**. Os templates da empresa do AutoEDM (`PanFlight Part.par`) também (medido pela sonda `tools/PartCopyProbe --templates`, ver `../src/AutoEDM.Core/Com/HouseTemplates.cs`).
- O caminho do template padrão vem de `app.GetDefaultTemplatePath(1)` (`1` = `igPartDocument`, ✅ `MEMORIA_SOLID_EDGE_COM.md` §2.5). O AutoEDM tenta primeiro o template da casa e, se o SE recusar o arquivo, cai no padrão — "o template nunca impede a criação" (`HouseTemplates.Add`).

Salvar e fechar:

```csharp
doc.SaveAs(@"C:\Temp\bloco.par");   // 1 argumento basta; a typelib tem 9, quase todos opcionais
doc.Close();                        // Close(false) descarta alterações
```

✅ `SaveAs(path)` seguido de `Close()` é o fluxo usado em `ElectrodeBuilder` (peça criada por código, salva, fechada e depois colocada numa montagem — Cap. 8). Abrir um arquivo existente:

```csharp
dynamic aberta = app.Documents.Open(@"C:\Temp\bloco.par");   // só o 1º parâmetro é obrigatório (✅ SeToolRunner.Autonomy)
app.DoIdle();                                                 // deixa o SE terminar de montar o documento
if (aberta == null) { /* ver abaixo */ }
```

⚠️ **armadilha — `Documents.Open` devolve `null` depois de um `File.Copy` de um documento aberto.** Sintoma: o `RuntimeBinder` reclama de "referência nula" ~250 ms depois do `Open`. Causa: a cópia de bytes leva o **ID interno** do original; se o original está aberto (por exemplo, como componente de uma montagem), o SE devolve `null` sem lançar. Correção: deixe o próprio SE gravar a cópia com `doc.SaveCopyAs(novoCaminho)`; **não** use `SaveAs` para isso (ele renomeia o documento dentro da montagem do usuário). Se o retorno vier `null`, procure o caminho em `app.Documents` — o documento costuma estar aberto mesmo assim (`errors.md`).

⚠️ **armadilha — diálogos modais travam a chamada.** `Save()` de um `OccurrenceDocument` (somente leitura) abre uma caixa modal e a chamada COM não retorna enquanto ninguém clicar OK. Em automação, ligue `app.DisplayAlerts = false` (✅ `variables.md`). Restaure o valor no fim (Cap. 2).

#### Os helpers do capítulo

Todo código deste capítulo e do próximo usa esta classe. Ela não é mágica: é só a regra "metros e radianos" e três padrões de COM que o Cap. 3 explicou, escritos uma vez.

```csharp
using System;
using System.Reflection;

public static class Se
{
    // ---- unidades: a API é em METROS e RADIANOS ----
    public static double Mm(double mm)  => mm / 1000.0;      // mm  -> m
    public static double ToMm(double m) => m * 1000.0;       // m   -> mm
    public static double Deg(double d)  => d * Math.PI / 180.0;

    // ---- chamada por IDispatch, sem depender do binder 'dynamic' ----
    public static object Call(object alvo, string metodo, params object[] args)
        => alvo.GetType().InvokeMember(metodo, BindingFlags.InvokeMethod, null, alvo, args);

    public static object Get(object alvo, string prop)
        => alvo.GetType().InvokeMember(prop, BindingFlags.GetProperty, null, alvo, null);

    // Método com UM parâmetro [in,out] double[3] (ex.: RefPlane.GetNormal / GetRootPoint).
    // Sem o ParameterModifier a chamada "dá certo" e devolve zeros (Cap. 3).
    public static double[] ReadVec3(object alvo, string metodo)
    {
        object[] args = { new double[3] };                    // já alocado: [in,out] não aceita null
        var mod = new ParameterModifier(1); mod[0] = true;
        alvo.GetType().InvokeMember(metodo, BindingFlags.InvokeMethod, null, alvo, args, new[] { mod }, null, null);
        var a = (Array)args[0];
        return new[] { Convert.ToDouble(a.GetValue(0)), Convert.ToDouble(a.GetValue(1)), Convert.ToDouble(a.GetValue(2)) };
    }

    // O Status de uma feature (igFeatureOK = 1216476310, igFeatureFailed = 1216476311).
    // Compare como long: cobre os enums positivos e os negativos (ver Cap. 3).
    public const long FeatureOk = 1216476310L, FeatureFailed = 1216476311L;
    public static long StatusOf(object feature) => Convert.ToInt64(((dynamic)feature).Status);
}
```

📘 O índice marca `Documents.Add` e `Documents.Open` como métodos da typelib `SolidEdgeFramework`; `PartDocument.SaveAs` como `SolidEdgePart` com 9 parâmetros.

---

### 5.2 Síncrono x ordenado

O Solid Edge tem **dois ambientes de modelagem** dentro do mesmo `.par`, e a API tem um conjunto de métodos para cada um. Quem ignora isso cria features "fantasma" que o usuário não consegue apagar.

![Síncrono x ordenado](livro-api-se/img/cap05-sincrono-ordenado.svg)

*Os dois ambientes, os métodos de cada um e as três armadilhas que nascem da divisão.*

`PartDocument.ModelingMode` (propriedade de leitura e escrita, enum `ModelingModeConstants`): `seModelingModeSynchronous = 1`, `seModelingModeOrdered = 2` (📘 typelib; valores conferidos no índice).

```csharp
int modo = (int)doc.ModelingMode;                // 1 = síncrono, 2 = ordenado
bool sincrona = modo == 1;
```

**Como pensar nos dois:**

- **Síncrono** é o padrão do template. A geometria é editada pelas faces; o esboço não é "pai" do sólido. Os métodos têm sufixo `Sync` quando existem (`Holes.AddSync`, `MirrorCopies.AddSync`, `RevolvedCutouts.AddFiniteSync`).
- **Ordenado** é a árvore de histórico clássica: cada recurso tem o esboço como filho; apagar o esboço mata o recurso. Métodos `AddFinite`, `AddThroughAll`, `Rounds.Add`, `Chamfers.AddEqualSetback`, `FaceOffsets.AddEx`.
- Uma peça síncrona **aceita** um bloco ordenado em cima do corpo síncrono — é o modelo normal do SE ("Ordenado" aninhado sob "Síncrono" no PathFinder).

**Quais métodos têm gêmeo `Sync`** (📘 typelib, consultado com `apiq.py find "Sync$"`):

| Família | Ordenado | Síncrono |
|---|---|---|
| `Model.Holes` | `AddFinite`, `AddFromTo`, `AddThroughNext`, `AddThroughAll` (+ gêmeos `…Ex`) | `AddSync` (6 params), `AddSyncEx` (7) |
| `RevolvedCutouts` / `RevolvedProtrusions` | `AddFinite`, `AddFiniteMulti` | `AddFiniteSync`, `AddFiniteMultiSync` |
| `Models` (revolução de base) | `AddFiniteRevolvedProtrusion` | `AddFiniteRevolvedProtrusionSync` |
| `MirrorCopies` | `Add` (3) | `AddSync` (4) |
| `Models` (extrusão de base) | `AddFiniteExtrudedProtrusion` | **não existe** |
| `ExtrudedCutouts` | `AddFinite`, `AddFiniteMulti`, `AddThroughAll`… | **não existe** (`api-signatures.md`) |

Duas consequências medidas que o livro quer que você guarde:

1. ✅ **Método ordenado numa peça síncrona cria a geometria**, mas a feature pode **não aparecer** no PathFinder (`GUIA_SOLID_EDGE_COM.md` §5). Quando existe `AddSync`, use-o. Para as extrusões, que não têm gêmeo, a ponte MCP do AutoEDM mediu seis `ExtrudedProtrusion` aparecendo na árvore de uma peça síncrona (`PROJECT_STATE.md`, SE 2026) — a extrusão de base "se converte" sozinha. O que se garante é: **confira o corpo**, não a árvore.
2. ✅ **Algumas features ordenadas são no-op silencioso numa peça síncrona.** `Models.AddThickenFeature` devolve um `Model` não nulo, `Models.Count` não muda, nenhuma exceção, nenhum `Status` de erro — simplesmente nada acontece (medido em 2026-07-15). Correção: para essa operação, em uma peça **sua**, `doc.ModelingMode = 2` antes; detecte sucesso por "novo corpo **ou** mais faces no corpo-alvo", não pelo retorno.

**Trocar o ambiente.** `doc.ModelingMode = 2` funciona (✅ `tools/UndoProbe`), mas:

- ⚠️ numa peça **nova**, crie o primeiro sólido em síncrono **antes** de pôr em ordenado. Sintoma: toda feature falha e `Model.Body` lê `E_FAIL`. Causa: a peça foi feita ordenada antes de qualquer sólido. Correção: sólido-base em síncrono, depois `doc.ModelingMode = 2; app.DoIdle();` (`errors.md`).
- ⚠️ trocar de ambiente **reconstrói o corpo**: toda `Face`/`Edge` lida antes vira proxy morto. Nunca troque no meio de uma operação.
- **A regra do AutoEDM** (Carlos, 2026-09-08): nenhum comando troca o `ModelingMode` da peça do usuário. Cada comando **declara** o ambiente de que precisa; se o documento está no outro, o botão fica cinza e o clique explica como trocar. O núcleo disso cabe em quinze linhas (de `../src/AutoEDM.Core/Com/ModelingEnvironment.cs`):

```csharp
public enum Ambiente { Qualquer = 0, Sincrono = 1, Ordenado = 2 }

public static Ambiente LerAmbiente(dynamic doc)
{
    if (doc == null) return Ambiente.Qualquer;
    try { int m = (int)doc.ModelingMode; return m == 2 ? Ambiente.Ordenado : m == 1 ? Ambiente.Sincrono : Ambiente.Qualquer; }
    catch { return Ambiente.Qualquer; }      // montagem e desenho não têm ModelingMode
}

public static bool Serve(Ambiente exigido, Ambiente atual) => exigido == Ambiente.Qualquer || exigido == atual;
```

**E o esboço?** É aqui que síncrono e ordenado se encontram. `PartDocument.ProfileSets.Add()` cria um esboço **ordenado**, mesmo numa peça síncrona. Se um recurso **síncrono** consumir esse esboço, ele sobra pendurado no nó "Ordenado" do PathFinder sem dono, e a interface do SE se recusa a apagá-lo (⚠️ medido — foi o que sujou a peça do Carlos em 2026-09-08). A seção 5.5 trata de quem apaga o quê.

---

### 5.3 Planos de referência

Todo esboço precisa de um plano. `PartDocument.RefPlanes` guarda os planos; uma peça nova traz três (os planos "base"), e você cria outros com `RefPlanes.AddParallelByDistance` e irmãos.

![Os 3 planos de referência](livro-api-se/img/cap05-planos-referencia.svg)

*A peça medida: `Item(1)` tem normal +Z, `Item(2)` +X, `Item(3)` −Y. Em outra versão ou template a ordem pode mudar.*

⚠️ **armadilha — o índice não é fixo.** Numa peça nova do SE 2023 (223.00.13.05) a sonda de 2026-11-10 leu, com `RefPlane.GetNormal`: `Item(1)` = (0, 0, +1) = **XY**; `Item(2)` = (+1, 0, 0) = **YZ**; `Item(3)` = (0, −1, 0) = **XZ** (✅ `MANUAL.md`, `CHANGELOG.md` da skill, `api-signatures.md`). Um registro anterior do projeto dizia "1 = XY, 2 = XZ" e deu erro de geometria; foi corrigido. Não decore: **leia a normal**.

⚠️ **armadilha — `GetNormalVector` não existe no `RefPlane`.** É método de `Plane` (geometria de face). Chamado num `RefPlane` dá `DISP_E_UNKNOWNNAME`. O `RefPlane` tem `GetNormal`, `GetRootPoint` e `GetReferenceDirection`, todos com um parâmetro `[in,out]` (📘 `apiq.py members RefPlane`).

```csharp
public sealed class Plano
{
    public double[] OrigemMm;   // ponto por onde o plano passa
    public double[] Normal;     // vetor unitário
    public string Eixo;         // "+Z", "−Y"… quando é (quase) canônica; "?" caso contrário
}

public static Plano LerPlano(object refPlane)
{
    double[] raiz = Se.ReadVec3(refPlane, "GetRootPoint");      // METROS
    double[] n    = Se.ReadVec3(refPlane, "GetNormal");
    double len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
    if (len < 1e-9) return null;
    for (int i = 0; i < 3; i++) n[i] /= len;

    string eixo = "?";
    string[] nomes = { "X", "Y", "Z" };
    for (int i = 0; i < 3; i++)
        if (Math.Abs(n[i]) > 0.9999) eixo = (n[i] > 0 ? "+" : "−") + nomes[i];

    return new Plano { OrigemMm = new[] { Se.ToMm(raiz[0]), Se.ToMm(raiz[1]), Se.ToMm(raiz[2]) }, Normal = n, Eixo = eixo };
}

// Quem precisa do "plano XY" procura pela normal, nunca pelo índice:
public static object AcharPlanoPorEixo(dynamic doc, string eixoCanonico /* "Z", "X" ou "Y" */)
{
    int n = (int)doc.RefPlanes.Count;
    for (int i = 1; i <= n; i++)
    {
        object p = doc.RefPlanes.Item(i);
        Plano pl = LerPlano(p);
        if (pl != null && pl.Eixo.EndsWith(eixoCanonico)) return p;
    }
    return null;
}
```

Os planos que a extrusão síncrona deixa ocultos também aparecem em `RefPlanes` (uma caixa deixou 3, ✅ `MANUAL.md`); por isso `AcharPlanoPorEixo` devolve o **primeiro** — que, nas peças novas medidas, é o plano base. Se precisar do plano **na origem**, confira `OrigemMm` também.

#### Planos paralelos

`RefPlanes.AddParallelByDistance(ParentPlane, Distance, NormalSide, [Pivot], [PivotOrigin], [Local])` (📘: 7 parâmetros na typelib; os três primeiros bastam) cria um plano deslocado:

- `Distance` é **sempre positivo**, em metros. A direção vem do `NormalSide`: `igLeft = 1` (contra a normal) ou `igRight = 2` (a favor) — ✅ `api-signatures.md`.
- Sem o 6º argumento o plano é **local** (o `Name` lê `null`), e some junto com o `ProfileSet` que o usa. Isso é bom para planos descartáveis.
- Plano criado na direção errada: troque `1` ↔ `2`. **Não** teste abrindo um esboço de sonda — ver o box do Ctrl+Z abaixo.
- **Esconda, não apague** um plano de construção que algum recurso ordenado usa: `plano.Visible = false`. Apagar pode invalidar o que vem depois (✅ `modeling-recipes.md`). E `Delete()` num plano feito pela API lança `E_INVALIDARG` em modo ordenado (medido).

```csharp
// Plano paralelo ao 'baseRefPlane', a 'distMm' ao longo da normal (distMm pode ser negativo).
public static object PlanoParalelo(dynamic doc, object baseRefPlane, double distMm)
{
    Plano b = LerPlano(baseRefPlane);   // só vale para plano base canônico (Eixo != "?")
    // no eixo canônico da normal base, o sinal do deslocamento decide o lado
    int eixoIdx = Array.IndexOf(new[] { "X", "Y", "Z" }, b.Eixo.Substring(b.Eixo.Length - 1));
    bool normalPositiva = b.Normal[eixoIdx] > 0;
    int lado = (distMm >= 0) == normalPositiva ? 2 /*igRight*/ : 1 /*igLeft*/;

    object novo = Se.Call(doc.RefPlanes, "AddParallelByDistance",
                          baseRefPlane, Se.Mm(Math.Abs(distMm)), lado);

    // prova pela geometria (GetRootPoint), sem esboço de sondagem
    Plano p = LerPlano(novo);
    double esperado = b.OrigemMm[eixoIdx] + distMm;
    if (Math.Abs(p.OrigemMm[eixoIdx] - esperado) > 0.01)
    {
        try { ((dynamic)novo).Visible = false; } catch { }
        throw new InvalidOperationException($"plano caiu em {p.OrigemMm[eixoIdx]:0.###} mm; esperado {esperado:0.###}");
    }
    return novo;
}
```

A regra `Sign(normal) == Sign(deslocamento) → igRight` é a usada pelo AutoEDM no multi-corpo (`api-signatures.md`); o código acima é uma versão sua, montada a partir dela. **Rode numa peça descartável** antes de confiar.

> ⚠️ **O Ctrl+Z que desaparece.** Para "descobrir onde o plano caiu", é tentador abrir `ProfileSets.Add()` → `Profiles.Add(plano)` → `ps.Delete()` e olhar as coordenadas. ✅ **Medido (SE 2023, 2026-10-29): apagar um esboço que nenhum recurso consumiu zera a pilha de desfazer da peça** — na hora ou na próxima criação de plano — e nenhum erro é lançado. O usuário perde todo o histórico de Ctrl+Z. Por isso `LerPlano` usa só `GetRootPoint`/`GetNormal`: não deixa rastro. Mais no Cap. 6, seção "Undo".

Outros construtores de plano que existem na typelib (📘, não medidos neste livro): `AddAngularByAngle`, `AddNormalToCurve` (6 params; o AutoEDM mediu e usa para furos que seguem um esboço 3D), `AddBy3Points`, `AddMidPlane`. Para descobrir a assinatura exata, `python .claude/skills/solid-edge-com/scripts/apiq.py sig RefPlanes.AddNormalToCurve`.

---

### 5.4 O esboço: `ProfileSet` → `Profile` → geometria 2D

A cadeia de objetos tem quatro degraus, e confundir um com outro é a causa de metade dos `E_FAIL`:

![Do esboço ao sólido](livro-api-se/img/cap05-esboco-ao-solido.svg)

*De `ProfileSets.Add()` ao `Models.AddFiniteExtrudedProtrusion`: cada seta é uma chamada COM.*

| Degrau | Objeto | Como se chega | O que é |
|---|---|---|---|
| 1 | `ProfileSet` | `doc.ProfileSets.Add()` (0 params) | O "esboço" que aparece no PathFinder. Tem `Name`, `Delete()`, `IsUnderDefined`. **Não tem `Visible`.** |
| 2 | `Profile` | `profileSet.Profiles.Add(plano)` | O contorno desenhado **num plano**. É o objeto que as features recebem. Tem `Visible`, `End`, `Lines2d`… |
| 3 | `Lines2d` / `Circles2d` / `Arcs2d` / `Holes2d` | propriedades do `Profile` | As coleções de geometria 2D. |
| 4 | `Line2d` etc. | retorno de `Add…` | Cada elemento; é o que as relações e cotas recebem. |

Regras medidas sobre `ProfileSet` e `Profile`:

- ✅ **Um `ProfileSet` aceita UM plano.** Um segundo `Profiles.Add` com plano **diferente** devolve `E_FAIL`. Vários perfis no **mesmo** plano funcionam (medido em 2026-11-09 com 3 perfis, cada `End(1) = 0`) — é como a interface faz um grupo de furos (Cap. 6).
- ✅ A geometria é em **metros**, nas coordenadas locais (U, V) do plano (próxima subseção).
- ✅ **`Profile.End(criterio)` devolve um inteiro** — 0 = válido. Registre-o. O critério é uma soma de `ProfileValidationType`: `igProfileClosed = 1`, `igProfileSingle = 4`, `igProfileNoSelfIntersect = 8`, `igProfileRefAxisRequired = 16`, `igProfileNoRefAxisIntersect = 32`, `igProfileAllowNested = 8192`, `igProfileAllowPointsAsProfiles = 524288` (📘 enum conferido no índice).

| Situação | Critério | Retorno medido |
|---|---|---|
| Contorno simples (retângulo, círculo) | `1` | `0` |
| Retângulo com círculo dentro, ou anel (contorno aninhado) | `1 \| 8192` = `8193` | `0` (com `1` sozinho: **−113**) |
| Anel de corte extrudado | `8201` (= `1\|8\|8192`) | `0` |
| Perfil de revolução | `61` (= `1\|4\|8\|16\|32`) | `0`, ou **−104** num perfil que cortou perfeitamente — trate como diagnóstico, não como portão |
| Linhas desenhadas "ponta a ponta" sem amarrar | — | **−103** (perfil não fecha) |

⚠️ **−103 num perfil que "parece fechado".** Duas causas medidas: (a) uma linha de comprimento zero (vértice calculado coincide com o fim de um arco) — descarte vértices a menos de 0,1 µm do anterior; (b) linhas que só **coincidem** nas pontas, sem relação. A correção de (b) é amarrar cada junta: `profile.Relations2d.AddKeypoint(linha_i, 1, linha_j, 0)` (`1` = `igLineEnd`, `0` = `igLineStart`; `KeypointIndexConstants`). Extrusões toleram perfil não amarrado; **revoluções de seção inclinada não** (Cap. 6).

#### Desenhar

```csharp
// Perfil na XY: retângulo centrado + círculo + arco por 3 pontos + centro de furo.
// Tudo em METROS, nas coordenadas locais (U, V) do plano.
dynamic ps   = doc.ProfileSets.Add();
dynamic prof = ps.Profiles.Add(planoXY);              // planoXY: ver AcharPlanoPorEixo("Z")

double hx = Se.Mm(40) / 2, hy = Se.Mm(25) / 2;
dynamic linhas = prof.Lines2d;
linhas.AddBy2Points(-hx, -hy,  hx, -hy);              // base
linhas.AddBy2Points( hx, -hy,  hx,  hy);              // direita
linhas.AddBy2Points( hx,  hy, -hx,  hy);              // topo
linhas.AddBy2Points(-hx,  hy, -hx, -hy);              // esquerda

prof.Circles2d.AddByCenterRadius(0.0, 0.0, Se.Mm(4)); // círculo Ø8 no centro
int rc = (int)prof.End(1 | 8192);                     // contorno com ilha: 8193
if (rc != 0) throw new InvalidOperationException($"Profile.End = {rc}");
```

Os membros de geometria (📘 índice; os comentários dizem o que o repo mediu):

- `Lines2d.AddBy2Points(x1, y1, x2, y2)` — 4 params (✅ usado em `BlankModeler`).
- `Circles2d.AddByCenterRadius(cx, cy, raio)` — 3 params (✅).
- `Arcs2d.AddByStartAlongEnd(xIni, yIni, xMeio, yMeio, xFim, yFim)` — 6 params; **três pontos sobre o arco** (✅ `BlankModeler.AddMeasurementBandRound`). Escolhido de propósito: `AddByCenterStartEnd` (também 6 params) deixa o arco maior/menor ambíguo. Não existe `AddByCenterStartEndAngle` (⚠️ foi tentado em 2026-07-17).
- `Holes2d.Add(x, y)` — 2 params; **só** para marcar centros de furo, ver Cap. 6. ⚠️ Um `Circles2d` onde deveria haver `Holes2d` faz a feature de furo criar **zero furos, sem erro**.

#### Coordenadas locais (U, V) — "onde está o (0, 0) deste esboço?"

O esboço mora no plano; seus números (U, V) são as coordenadas **dentro** do plano, com a origem no ponto-raiz do plano. Qual direção 3D é o U e qual é o V depende do plano — e é aqui que o erro de sinal e de eixo nasce.

![Coordenadas locais do perfil](livro-api-se/img/cap05-uv-perfil.svg)

*Olhando contra a normal (a normal aponta para você): U vai para a direita, V para cima, e normal = U × V.*

O que sabemos, com o nível de confiança de cada coisa:

- ✅ Plano 1 (normal +Z): U = X, V = Y. O `BlankModeler` desenha o retângulo `sizeX × sizeY` nele e o bloco sai com X e Y corretos; a faixa de medição com chanfro "X+ Y−" também.
- ✅ Plano 2 (normal +X, "YZ"): **U = Y, V = Z** — medido em 2026-11-14 no SE 2026 pela ponte MCP: um cilindro com centro (U = 8, V = 15) mm saiu com o eixo em Y = 8, Z = 15 (registro em `MEMORIA_SOLID_EDGE_COM.md`, tabela de capacidades).
- Plano 3 (normal −Y, "XZ"): U = X, V = Z é o que a regra normal = U × V implica (X × Z = −Y); **deduzido**, não medido.
- ⚠️ Um comentário no código do carrinho de brinquedo (`PrimitiveModel.ToyCar`) afirma "no plano XZ o eixo U é X e o V é Z" **e** usa o índice 2 como "plano XZ" — vale para o SE 2026 daquela rodada (índice 2 = XZ lá), mas **não** para o SE 2023 medido depois (índice 2 = YZ). A moral é a mesma: não amarre U/V a um índice.

A forma **robusta** é perguntar ao próprio perfil. `Profile.Convert2DCoordinate(u, v, [out] x, [out] y, [out] z)` dá o ponto 3D de um (u, v); três chamadas — (0,0), (1,0), (0,1) — dão a origem e os dois vetores unitários; o produto vetorial é a normal. E `Convert3DCoordinate(x, y, z, [out] u, [out] v)` faz o caminho inverso. Com isso você **desenha em coordenadas 3D reais** e nunca mais raciocina sobre qual eixo é qual:

```csharp
public sealed class Quadro   // o "referencial" do esboço, em mm
{
    public double[] Origem, U, V, Normal;   // U, V, Normal unitários

    // (u, v) em mm -> ponto 3D em mm
    public double[] Para3D(object perfil, double uMm, double vMm)
        => Convert2D(perfil, uMm, vMm);

    // ponto 3D (mm) -> (u, v) em mm
    public static void Para2D(object perfil, double[] p3dMm, out double uMm, out double vMm)
    {
        object[] a = { Se.Mm(p3dMm[0]), Se.Mm(p3dMm[1]), Se.Mm(p3dMm[2]), 0.0, 0.0 };
        var m = new ParameterModifier(5); m[3] = true; m[4] = true;           // [out] u, v
        perfil.GetType().InvokeMember("Convert3DCoordinate", BindingFlags.InvokeMethod, null, perfil, a, new[] { m }, null, null);
        uMm = Se.ToMm(Convert.ToDouble(a[3])); vMm = Se.ToMm(Convert.ToDouble(a[4]));
    }

    static double[] Convert2D(object perfil, double uMm, double vMm)
    {
        object[] a = { Se.Mm(uMm), Se.Mm(vMm), 0.0, 0.0, 0.0 };
        var m = new ParameterModifier(5); m[2] = true; m[3] = true; m[4] = true;   // [out] x, y, z
        perfil.GetType().InvokeMember("Convert2DCoordinate", BindingFlags.InvokeMethod, null, perfil, a, new[] { m }, null, null);
        return new[] { Se.ToMm(Convert.ToDouble(a[2])), Se.ToMm(Convert.ToDouble(a[3])), Se.ToMm(Convert.ToDouble(a[4])) };
    }

    public static Quadro Descobrir(object perfil)
    {
        double[] o  = Convert2D(perfil, 0, 0);
        double[] px = Convert2D(perfil, 1000, 0);     // 1 METRO no U (1000 mm), para ter precisão
        double[] py = Convert2D(perfil, 0, 1000);
        double[] u = Unit(Sub(px, o)), v = Unit(Sub(py, o));
        double[] n = Unit(Cross(u, v));
        return new Quadro { Origem = o, U = u, V = v, Normal = n };
    }

    static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
    static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
    static double[] Unit(double[] a) { double l = Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]); return new[] { a[0] / l, a[1] / l, a[2] / l }; }
}
```

✅ Os dois métodos são `[out]` puros (não `[in,out]`), por isso o `ParameterModifier` marca só as posições de saída. Isto é, por tipo, a mesma estrutura de `ProfilePlaneFrame` (`../src/AutoEDM.Core/Sealing/ProfilePlaneFrame.cs`), que roda em produção; o código acima é uma versão condensada.

Uma aplicação direta: **desenhar um cilindro com o eixo no ponto 3D (10, 5, 0) mm sem saber nada sobre U e V**:

```csharp
Quadro q = Quadro.Descobrir(prof);
Quadro.Para2D(prof, new[] { 10.0, 5.0, 0.0 }, out double u, out double v);   // (u, v) em mm
prof.Circles2d.AddByCenterRadius(Se.Mm(u), Se.Mm(v), Se.Mm(6));              // Ø12, em metros
```

#### Relações e cotas (o mínimo)

Para um perfil que **não deve se desmanchar** quando o usuário editar, é preciso amarrar. Na typelib os membros existem em `Profile.Relations2d` e `Profile.Dimensions` (ambos `IDispatch`; os métodos vêm de `SolidEdgeFrameworkSupport`):

| Chamada | Parâmetros | Para quê | Nível |
|---|---|---|---|
| `Relations2d.AddKeypoint(a, ia, b, ib)` | 5 na typelib; 4 usados | Amarra pontas (ex.: fim da linha i ao início da j) | ✅ `variables.md` |
| `Relations2d.AddHorizontal(linha)` / `AddVertical(linha)` | 2 na typelib; 1 usado | Lado horizontal/vertical | ✅ `MoldBasePlateModeler.CenteredRect` |
| `Relations2d.AddConcentric(a, b)` | 3 na typelib; 2 usados | Furo concêntrico a um círculo incluído | ✅ `EjectorReliefModeler` |
| `Relations2d.AddEqual(a, b)` | 3 | Diâmetros iguais | ✅ `variables.md` |
| `Dimensions.AddLength(linha)` | 1 | Cota de comprimento da própria linha (sem pontos de escolha) | ✅ `variables.md` |
| `Dimensions.AddCircularDiameter(circulo)` | 1 | Cota de diâmetro do círculo | ✅ `variables.md` |

⚠️ **`AddDistanceBetweenObjects` nasce errada.** Num teste de 2026-09-21 as duas cotas nasceram em 7,15 mm onde se esperava 5,017 e 8,717 — os pontos de escolha fizeram o SE medir outra coisa, e como eram cotas motrizes o solver entortou o desenho. Prefira cotas que medem o **próprio objeto** (`AddLength`, `AddCircularDiameter`). As cotas dirigidas por variáveis aparecem no Cap. 6, seção "Variáveis".

---

### 5.5 Quem apaga o esboço? O ciclo de vida

Esta é a decisão que mais dói errar, porque o erro só aparece na peça do usuário, sem mensagem. A regra do AutoEDM (✅ `modeling-recipes.md`) é:

| O recurso é… | O esboço é… | O que fazer |
|---|---|---|
| **Ordenado** | filho do recurso | **Deixar.** Apagar mata o recurso que você acabou de criar. Esconder: `profile.Visible = false`. |
| **Síncrono** | ordenado e **sem dono** | **Apagar** com `ProfileSet.Delete()` e **conferir**. É exatamente o caso em que o `Delete` pode se recusar. |
| **Revolução** (qualquer modo) | consumido pelo recurso | **Não apagar** — `Delete()` depois dá `RPC_E_DISCONNECTED`. Esconda `Profile` **e** o `RefAxis` que `SetAxisOfRevolution` devolveu. |

**Preferência de projeto:** quando uma operação puder escolher, prefira o primeiro caso — exija o ambiente ordenado para recortes e revoluções guiados por esboço e não há nada para limpar.

⚠️ **`ProfileSet.Delete()` pode não fazer nada e não lançar nada.** Um esboço travado simplesmente continua lá. Um `try { ps.Delete(); } catch { }` relata sucesso justamente no caso que importa. Conte antes e depois:

```csharp
// Apaga e CONFIRMA pela contagem da coleção (de SketchScope.DeleteVerified, AutoEDM).
public static bool ApagarEsboco(dynamic doc, object profileSet)
{
    int antes = (int)doc.ProfileSets.Count;
    try { ((dynamic)profileSet).Delete(); }
    catch (Exception e) { Console.WriteLine("Delete lançou: " + e.GetBaseException().Message); return false; }

    int depois = (int)doc.ProfileSets.Count;
    if (depois < antes) return true;

    Console.WriteLine($"Delete NÃO lançou, mas ProfileSets.Count continua {depois} — esboço preso no ambiente ordenado.");
    return false;
}
```

⚠️ **Depois de um `Holes.AddSync` o proxy da peça morre** (`RPC_E_DISCONNECTED` na chamada seguinte, mesmo com o furo criado). Os proxies de `ProfileSet` morrem junto, e o `Delete()` por eles não é confiável. A saída medida: **grave o `ps.Name` antes** do furo, releia `app.ActiveDocument` e apague o esboço **pelo nome** nesse documento fresco, conferindo a contagem (`BlankModeler.DeleteSketchesByName`). Isso é detalhe do Cap. 6.

⚠️ **Nunca apague o único objeto que referencia um plano recém-criado.** Um esboço de teste apagado leva o plano novo junto; a próxima `Profiles.Add(plano)` morre dentro do binder do `dynamic` com `RPC_E_DISCONNECTED` — e a pilha não aponta nenhum argumento, porque o binder monta restrição sobre **todos** os argumentos dinâmicos. Diagnóstico: tipe os locais (`Profile p = …` em vez de `var`) para o erro apontar a chamada certa (`errors.md`).

O AutoEDM resolve a disciplina com um objeto que **possui** tudo o que a operação cria só para se apoiar — `SketchScope` (`../src/AutoEDM.Core/Com/SketchScope.cs`): `AddProfileSet()` registra o esboço; no `Dispose` cada um é apagado e conferido, e o que sobrou vira **erro no log** com nome e ambiente; `Release(item)` tira do escopo o que virou propriedade de um recurso ordenado. A ideia (todo esboço de código nasce num escopo, e todo escopo é conferido no fim) vale também para o seu programa, mesmo sem copiar a classe.

---

### Resumo

- Peça = `PartDocument` (`Documents.Add("SolidEdge.PartDocument"[, template])`); `SaveAs(path)` + `Close()`; `app.DoIdle()` depois de `Open`; nunca `File.Copy` de documento aberto — use `SaveCopyAs`.
- `ModelingMode`: 1 síncrono, 2 ordenado. Cada feature tem a família de métodos do seu modo; `Models.AddFiniteExtrudedProtrusion` e `ExtrudedCutouts` não têm gêmeo `Sync`. Algumas features ordenadas são no-op silencioso numa peça síncrona.
- Não troque o ambiente da peça do usuário; declare o que sua operação exige. Em peça descartável: 1º sólido em síncrono, depois `ModelingMode = 2`.
- O índice dos `RefPlanes` não é fixo (SE 2023 medido: 1 = +Z, 2 = +X, 3 = −Y). Leia `GetNormal`/`GetRootPoint` (não `GetNormalVector`).
- `Distance` de `AddParallelByDistance` é sempre positiva; o lado é `1`/`2`. Confirme pela geometria, nunca abrindo um esboço de sonda (apagar esboço não consumido zera o Ctrl+Z).
- Cadeia: `ProfileSets.Add` → `Profiles.Add(plano)` → `Lines2d`/`Circles2d`/`Arcs2d`/`Holes2d` (metros, coordenadas U/V) → `End(critério)` (registre o retorno).
- U/V dependem do plano (plano 2 medido: U = Y, V = Z): descubra o quadro com `Convert2DCoordinate` e desenhe a partir de pontos 3D.
- Esboço de recurso ordenado fica (esconda o `Profile`); esboço de recurso síncrono se apaga **e se confere pela contagem**.

### Exercícios

1. Crie uma peça nova e imprima, para cada `RefPlanes.Item(i)`, a normal e o ponto-raiz com `LerPlano`. Compare com a tabela do capítulo. O mapeamento é o mesmo no seu SE? Abra o SE 2026, se tiver, e repita.
2. Leia `doc.ModelingMode` da peça nova. Troque para `2`, leia de novo e olhe o PathFinder. Depois tente criar a peça **já** em ordenado e veja o que o primeiro recurso faz (cuidado: faça numa peça descartável).
3. Desenhe um retângulo 40 × 25 mm no plano de normal +X (use `AcharPlanoPorEixo`) e confirme com `Quadro.Descobrir` qual direção 3D é o U e qual é o V. Isso bate com U = Y, V = Z?
4. Chame `ps.Delete()` num `ProfileSet` que **nenhum** recurso usou e consulte `doc.UndoTransactionCount()` antes e depois (método com 0 parâmetros). O que acontece com o Ctrl+Z na tela do SE?
5. Desenhe um retângulo externo e um círculo interno no mesmo perfil e chame `End(1)` e depois `End(8193)`. Que valores você lê (o capítulo diz −113 para o primeiro)? Depois troque o círculo por uma linha solta que não fecha e veja o retorno de `End`.

## Capítulo 6 — Recursos (features)

**Neste capítulo** você vai criar os recursos que de fato fazem sólido: protrusão (extrusão), recorte, revolução, furo (liso, com ponta de broca e chanfro, em **grupo**), arredondamento e chanfro, variáveis que dirigem a geometria, multi-corpo e escala. Em cada um você aprende o que a chamada devolve, **qual lado** (1/2/3) escolher, como saber se funcionou **medindo** o corpo — e, no fim, o que esvazia o Ctrl+Z do usuário. Pressupõe os helpers `Se.*`, `LerPlano`, `Quadro` e a regra de quem apaga o esboço do Cap. 5.

Mapa local:

```mermaid
graph TD
    PD[PartDocument] --> MS[Models] --> M[Model]
    MS -. "AddFiniteExtrudedProtrusion<br/>AddFiniteRevolvedProtrusion<br/>AddBody" .-> M
    M --> EP[ExtrudedProtrusions]
    M --> EC[ExtrudedCutouts]
    M --> RC[RevolvedCutouts]
    M --> HL[Holes] --> H[Hole]
    M --> UDP[UserDefinedPatterns]
    M --> RD[Rounds]
    M --> CH[Chamfers]
    M --> MC[MirrorCopies]
    M --> SB[ScaleBodyFeatures]
    M --> BD[Body] --> BV["Volume · Faces[query]"]
    PD --> HDC[HoleDataCollection] --> HD[HoleData]
    PD --> VAR[Variables]
    PD --> UN["Undo(n) · UndoTransactionCount()"]
```

---

### 6.1 Anatomia de uma chamada de feature

Quase toda feature segue a mesma coreografia — e quase todo erro do capítulo é um passo pulado:

1. **Plano** certo (lido pela normal — Cap. 5).
2. **Esboço**: `ProfileSets.Add()` → `Profiles.Add(plano)` → geometria → `End(critério)` conferido.
3. **Array TIPADO** de perfis: `SolidEdgePart.Profile[]`. ⚠️ `object[]` marshala como `SAFEARRAY(VARIANT)` e falha **antes** da chamada sair do seu processo — com `dynamic` o erro é `E_INVALIDARG`, não `DISP_E_TYPEMISMATCH`, e não diz nada sobre o SE conseguir ou não (✅ `com-rules.md`). Referencie o interop (`Interop.SolidEdge` do NuGet, namespace `SolidEdgePart`) só para o array; o resto continua late-bound.
4. **A chamada** — pela família de métodos do modo do documento (Cap. 5.2).
5. **Verificar**: `Status`, depois medir.
6. **Limpar** o esboço conforme quem é dono.

Helpers que o resto do capítulo usa:

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

public static class Rec
{
    // Passo 3: array tipado de perfis (SAFEARRAY(IDispatch)).
    public static SolidEdgePart.Profile[] Perfis(params object[] perfis)
    {
        var a = new SolidEdgePart.Profile[perfis.Length];
        for (int i = 0; i < perfis.Length; i++) a[i] = (SolidEdgePart.Profile)perfis[i];
        return a;
    }

    // Passo 5: o que o corpo tem AGORA. "Ilegível" é NaN/-1, nunca 0.
    public sealed class Medidas { public int Corpos = -1; public double VolumeMm3 = double.NaN; public int Faces = -1; }

    public static Medidas Medir(dynamic doc)
    {
        var m = new Medidas();
        try { m.Corpos = (int)doc.Models.Count; } catch { }
        try
        {
            dynamic corpo = doc.Models.Item(1).Body;
            m.VolumeMm3 = Convert.ToDouble(corpo.Volume) * 1e9;          // m³ -> mm³
            m.Faces = (int)corpo.Faces[1].Count;                         // 1 = igQueryAll
        }
        catch { /* corpo ilegível = DESCONHECIDO, não zero */ }
        return m;
    }

    // O Status de uma feature, como long (igFeatureOK = 1216476310).
    public static bool StatusOk(object feature) => Se.StatusOf(feature) == Se.FeatureOk;
}
```

![Verifique depois de criar](livro-api-se/img/cap06-verifique.svg)

*O fluxo de conferência: `Add` sem exceção não prova nada. O Status e a medida do corpo provam.*

**Por que medir e não confiar no Status.** O SE não lança exceção numa feature que falha — ele marca `.Status` (`igFeatureOK = 1216476310`, `igFeatureFailed = 1216476311`; compare como **`long`**, via `Convert.ToInt64` — ver Cap. 3). E mesmo `igFeatureOK` já escondeu coisa: um `HoleData` que voltou com outro tipo de furo, uma revolução que não criou corpo, uma protrusão que apontou para dentro do aço. Cada caso está na seção em que ele aparece.

⚠️ **Feature que falha fica na árvore.** O SE não faz rollback; o objeto devolvido traz `Status = igFeatureFailed` e **permanece** no PathFinder. Se você faz `retry` com outros argumentos, apague a falha entre as tentativas (`feature.Delete()`) ou o usuário herda uma trilha vermelha. Mas veja os dois avisos de "apagar" abaixo — apagar também tem custo.

⚠️ **Depois de um `Add`, o modelo regenera e o proxy da peça pode morrer.** Duas formas, ambas medidas (`errors.md`):

- `0x80010114` ("o objeto não existe") na chamada **seguinte** — mesmo com o `Add` bem-sucedido; frequentemente é uma operação benigna que *inicia* a próxima feature (`ProfileSets.Add()` do furo seguinte). Crie os dependentes (todos os `HoleData`) **antes** do primeiro `Add`; releia as coleções depois de cada `Add`; tente de novo uma vez após um respiro.
- `RPC_E_DISCONNECTED` (`0x80010108`) depois de `Holes.AddSync` — o documento inteiro morre. **O `Application` nunca desconecta**: releia `app.ActiveDocument` a cada furo (seção 6.5).

⚠️ **Apagar uma feature falhada pode desconectar o documento** (`RPC_E_DISCONNECTED`), e então toda tentativa restante falha igual. Ordene as tentativas com o formato que já se sabe bom **primeiro** e aborte a fila no primeiro desconecte. Apagar o plano em que a feature foi desenhada mata os proxies desse plano: crie outro, não reuse.

---

### 6.2 Protrusão: extrudar um esboço

`Models.AddFiniteExtrudedProtrusion(NumberOfProfiles, ProfileArray, ProfilePlaneSide, Distance, …)` — 8 parâmetros na typelib (📘), os 4 primeiros bastam (✅ `BlankModeler`). **Devolve o `Model`, não a feature** (✅ medido em 2026-10-23): dar nome ao retorno não nomeia nada; a feature é `model.ExtrudedProtrusions.Item(Count)`.

![Lado da extrusão](livro-api-se/img/cap06-extrusao-lado.svg)

*`ProfilePlaneSide`: 1 = `igLeft` (contra a normal), 2 = `igRight` (a favor), 3 = `igSymmetric`.*

- `1 = igLeft` extrude para **−normal**; `2 = igRight` para **+normal**; `3 = igSymmetric` para os dois lados (✅ `Log 35`, `modeling-recipes.md`).
- **Qual é a normal?** A do plano do esboço. No plano 1 de uma peça nova (+Z), `2` sobe e `1` desce — o AutoEDM usa `2` para "o bloco sobe da base". Se você usa um plano de normal −Y, o sinal inverte. Por isso a seção 6.2 usa o **lado** que dá o volume certo, e não uma suposição.
- **Simétrico em corte:** a distância informada é o **total** — 4,2 mm simétricos numa face deram 2,1 mm no material (✅ medido, `modeling-recipes.md`). Para protrusão simétrica, não encontrei medição; confirme o mesmo na sua máquina antes de assumir.

```csharp
// Caixa centrada no plano 'plano', lado 'lado', altura 'alturaMm'.
// Devolve o Model; o esboço só é apagado quando a peça é SÍNCRONA (Cap. 5.5).
public static object Caixa(dynamic doc, object plano, double largMm, double profMm, double alturaMm, int lado)
{
    // medidas ANTES — para saber o que a feature acrescentou
    Rec.Medidas antes = Rec.Medir(doc);

    dynamic ps   = doc.ProfileSets.Add();
    dynamic prof = ps.Profiles.Add(plano);
    string nomeEsboco = (string)ps.Name;                       // para achar o esboço depois (proxy pode morrer)

    double hx = Se.Mm(largMm) / 2, hy = Se.Mm(profMm) / 2;     // METROS
    dynamic l = prof.Lines2d;
    object l1 = l.AddBy2Points(-hx, -hy,  hx, -hy);
    object l2 = l.AddBy2Points( hx, -hy,  hx,  hy);
    object l3 = l.AddBy2Points( hx,  hy, -hx,  hy);
    object l4 = l.AddBy2Points(-hx,  hy, -hx, -hy);

    // amarra as 4 juntas: custa nada e evita "perfil não fecha" (-103) quando o SE move algo
    object rel = (object)prof.Relations2d;
    Se.Call(rel, "AddKeypoint", l1, 1, l2, 0);                // 1 = igLineEnd, 0 = igLineStart
    Se.Call(rel, "AddKeypoint", l2, 1, l3, 0);
    Se.Call(rel, "AddKeypoint", l3, 1, l4, 0);
    Se.Call(rel, "AddKeypoint", l4, 1, l1, 0);

    int end = (int)prof.End(1);                                // 0 = válido
    if (end != 0) throw new InvalidOperationException($"Profile.End(1) = {end}");

    object modelo = Se.Call(doc.Models, "AddFiniteExtrudedProtrusion",
                            1, Rec.Perfis(prof), lado, Se.Mm(alturaMm));

    Rec.Medidas depois = Rec.Medir(doc);
    double esperado = largMm * profMm * alturaMm;              // mm³ (peça sem outros corpos)
    double ganhou = depois.VolumeMm3 - (double.IsNaN(antes.VolumeMm3) ? 0 : antes.VolumeMm3);
    Console.WriteLine($"Protrusão lado {lado}: Models.Count {antes.Corpos}->{depois.Corpos}, +{ganhou:0.0} mm³ (esperado {esperado:0.0})");

    if (depois.Corpos <= antes.Corpos && Math.Abs(ganhou - esperado) > 0.5)
        throw new InvalidOperationException("a extrusão não criou material — lado errado, ou o perfil foi recusado em silêncio");

    // Síncrona: o esboço não é dono de nada — apague e CONFIRA.
    if ((int)doc.ModelingMode == 1) ApagarEsbocoPorNome(doc, nomeEsboco);
    else { try { prof.Visible = false; } catch { } }           // ordenado: o esboço é da feature; só esconda
    return modelo;
}

// Achar e apagar pelo nome, num documento já relido (Cap. 5.5).
public static void ApagarEsbocoPorNome(dynamic doc, string nome)
{
    for (int i = (int)doc.ProfileSets.Count; i >= 1; i--)
    {
        dynamic ps = doc.ProfileSets.Item(i);
        if ((string)ps.Name != nome) continue;
        int antes = (int)doc.ProfileSets.Count;
        ps.Delete();
        if ((int)doc.ProfileSets.Count >= antes)
            Console.WriteLine($"AVISO: {nome} não saiu — esboço preso no ambiente ordenado.");
        return;
    }
}
```

Este exemplo é uma versão sua montada a partir de `BlankModeler.CreateBox` e `MoldBasePlateModeler.CreateSlab` (medidos); **rode numa peça descartável** antes de levá-lo ao código de produção.

**Cilindro.** A mesma receita, com `profile.Circles2d.AddByCenterRadius(cx, cy, raioMetros)` no lugar das quatro linhas (✅ `BlankModeler.CreateCylinder`). Estendido a partir da face de **topo** de um bloco (plano `AddParallelByDistance` no Z do topo, lado 2), a protrusão **funde** com o bloco: é assim que o eixo de fixação sobe do suporte. As primitivas prontas (`Models.AddBoxByTwoPoints`, `AddCylinderByCenterAndRadius`) seguem frustrantes (`DISP_E_TYPEMISMATCH` recorrente); esboço + extrusão é o caminho confiável.

**Base levantada** (esboço num Z deslocado): `PlanoParalelo(doc, plano1, 15)` do Cap. 5.3 e o esboço nesse plano; o `(0, 0)` local do esboço fica **sobre** o plano. Esconda o plano depois (`Visible = false`).

⚠️ **Protrusão que não acrescenta material falha** (`igFeatureFailed`, descrição vazia) — refazer uma região que já está dentro do corpo é falha, não no-op. Não leia "falhou" como "lado errado". Numa protrusão **sobre** um corpo existente, apontada para o lado errado, ela cai dentro do aço e o **volume cresce zero**: é assim que o AutoEDM decide o lado — "volume acrescentado = L·W·H" (✅ `variables.md`: de baixo, RefPlane 1, o lado para fora foi `1`).

⚠️ **Raios tangentes, cortes coplanares.** Um preenchimento cujo arco termina **tangente** a faces existentes foi recusado (SE 2026, 10 de 16 paredes idênticas); o que funcionou foi tirar o vértice do ponto de tangência (chanfrar cada canto arco–linha em 0,05 mm). Um corte que termina exatamente numa parede coplanar também foi recusado; 0,01 mm além das duas faces entrou (✅ `errors.md`). São **variantes de nova tentativa**, não o padrão — sobrepassar entalha o material.

---

### 6.3 Recorte (corte extrudado)

`Model.ExtrudedCutouts` tem a mesma família: `AddFinite(Profile, ProfileSide, ProfilePlaneSide, Depth)`, `AddThroughAll`, `AddFromTo`, e as `…Multi(nProfiles, Profile[], …)` (📘 typelib). **Não existe `AddSync*`** — numa peça síncrona você chama o método ordenado e **confere o corpo**.

As formas medidas (✅ `variables.md`, SE 2023, volumes exatos):

- `ExtrudedCutouts.AddFiniteMulti(1, Profile[], lado, profundidadeMetros)` — **lado 1** cortou **para dentro** da placa quando o esboço estava num plano paralelo no topo (`AddParallelByDistance(Item(1), espessura, 2)`).
- `ExtrudedCutouts.AddThroughAllMulti(1, Profile[], 2)` — passante, numa placa extrudada para o lado 2.
- `AddFiniteMulti(1, Profile[], 3, d)` — simétrico: corta d/2 de cada lado do plano do esboço.
- Contorno com **ilha** (anel, retângulo com círculo): `End(1 | 8192)` (✅ `End = 0`; com `1` sozinho, **−113**). Para o anel de corte extrudado: `End(8201)`.

![Lado do recorte](livro-api-se/img/cap06-extrusao-lado.svg)

*Os mesmos 1/2/3 da protrusão; no recorte, "para dentro" depende de de que lado do plano o material está.*

**Decida o lado pelo volume que saiu**, não por dedução — e refaça o esboço a cada tentativa, porque apagar o recorte leva o esboço junto:

```csharp
// Corta um círculo de diâmetro 'diamMm' em (xMm, yMm) do plano 'plano', 'profMm' de fundo.
// Tenta os dois lados; devolve o lado que funcionou. A peça deve ser ORDENADA (recorte guiado por esboço).
public static int CortarFuro(dynamic doc, Func<dynamic> relerDoc, object plano, double xMm, double yMm, double diamMm, double profMm)
{
    double esperado = Math.PI * diamMm * diamMm / 4.0 * profMm;       // mm³ — material cilíndrico retirado
    foreach (int lado in new[] { 1, 2 })
    {
        double v0 = Rec.Medir(doc).VolumeMm3;

        dynamic ps   = doc.ProfileSets.Add();
        dynamic prof = ps.Profiles.Add(plano);
        prof.Circles2d.AddByCenterRadius(Se.Mm(xMm), Se.Mm(yMm), Se.Mm(diamMm) / 2);
        if ((int)prof.End(1) != 0) throw new InvalidOperationException("perfil do corte recusado");

        object cortes = (object)doc.Models.Item(1).ExtrudedCutouts;
        object corte  = Se.Call(cortes, "AddFiniteMulti", 1, Rec.Perfis(prof), lado, Se.Mm(profMm));

        double tirou = v0 - Rec.Medir(doc).VolumeMm3;
        bool ok = Rec.StatusOk(corte) && Math.Abs(tirou - esperado) <= Math.Max(1.0, esperado * 0.02);   // 2 %
        Console.WriteLine($"corte lado {lado}: tirou {tirou:0.0} mm³ (esperado {esperado:0.0}) {(ok ? "OK" : "LADO ERRADO")}");
        if (ok) { try { prof.Visible = false; } catch { } return lado; }   // ordenado: o esboço é do corte, fica

        // Falhou: apaga o RECORTE (leva o esboço junto). Pode desconectar o documento — releia.
        try { ((dynamic)corte).Delete(); } catch (Exception e) { Console.WriteLine("não apagou: " + e.GetBaseException().Message); }
        doc = relerDoc();                     // app.ActiveDocument
        // o plano pode ter morrido junto: se for o caso, a quem chama cabe criar outro
    }
    throw new InvalidOperationException("nenhum dos dois lados tirou o volume esperado");
}
```

⚠️ **Corte coaxial com outro já feito.** Um rebaixo de cabeça sobre um furo passante já cortado só tira a **coroa**: o volume esperado `n·π·D²/4·h` está grande demais, a conferência reprova um corte certo, e o `Delete()` da "falha" desconecta o documento. Subtraia a sobreposição coaxial (`n·π·min(D,d)²/4·faixa`) do esperado (✅ `errors.md`, porta-molde, 2026-10-23).

⚠️ **Nunca apague o esboço-pai de uma feature que existe na árvore.** Em peça editada **no contexto** de uma montagem, `Body.Faces` leu `E_FAIL` desde antes de qualquer escrita; o código via `−1 > −1` como "não aumentou", julgou o corte bom como falho e **apagou o esboço do corte** — que é o pai dele. O corte ficou na árvore com "o perfil não existe mais" e a peça passou a responder `E_FAIL` em quase tudo. Regras: `Body.Faces` ilegível é "desconhecido", não "zero"; na dúvida, vale o `Status`; deixe a feature para o usuário apagar (✅ `errors.md`).

---

### 6.4 Revolução

Uma revolução é um perfil que gira em torno de um **eixo**, e o eixo vem **do perfil**, não de uma coleção — `RefAxes` só tem `Item`/`Count`, **sem `Add`** (✅ `api-signatures.md`):

1. Desenhe uma linha **ao longo do eixo** no mesmo perfil (`Lines2d.AddBy2Points`). Pode ser um lado do contorno que está sobre o eixo (✅ medido).
2. `refAxis = profile.SetAxisOfRevolution(linha)` — devolve o `RefAxis`.
3. `profile.End(61)` — `61 = 1|4|8|16|32`; **registre o retorno**. `ProfileValidationType` só declara 0/−1, mas um `End(61)` real devolveu −104 num perfil que cortou perfeitamente: é diagnóstico, não portão.
4. `Models.AddFiniteRevolvedProtrusion(1, Profile[], refAxis, igRight=2, 2π)`.

```csharp
// Cilindro de raio rMm e altura hMm por REVOLUÇÃO: retângulo (0,0)-(r,h), eixo = o lado sobre u = 0.
// Peça síncrona SEM sólido ainda (exatamente a condição medida em tools/InterpolationProbe, SE 2023).
public static object Cilindro_Revolvido(dynamic doc, object plano, double rMm, double hMm)
{
    int antes = (int)doc.Models.Count;

    dynamic ps   = doc.ProfileSets.Add();
    dynamic prof = ps.Profiles.Add(plano);
    double r = Se.Mm(rMm), h = Se.Mm(hMm);                     // METROS
    dynamic l = prof.Lines2d;
    object base_ = l.AddBy2Points(0.0, 0.0,  r,   0.0);
    object lado  = l.AddBy2Points(r,   0.0,  r,   h);
    object topo  = l.AddBy2Points(r,   h,    0.0, h);
    object eixo  = l.AddBy2Points(0.0, h,    0.0, 0.0);        // o lado sobre o eixo = linha do eixo

    // Revolução de seção INCLINADA não perdoa perfil desamarrado (medido); amarre SEMPRE.
    object rel = (object)prof.Relations2d;
    Se.Call(rel, "AddKeypoint", base_, 1, lado, 0);
    Se.Call(rel, "AddKeypoint", lado,  1, topo, 0);
    Se.Call(rel, "AddKeypoint", topo,  1, eixo, 0);
    Se.Call(rel, "AddKeypoint", eixo,  1, base_, 0);

    object refAxis = prof.SetAxisOfRevolution(eixo);           // IDispatch -> RefAxis
    int end = (int)prof.End(61);
    Console.WriteLine($"Profile.End(61) = {end} (diagnóstico; 0 é o ideal)");

    // SEM "Sync": AddFiniteRevolvedProtrusionSync deu E_FAIL em toda variante (SE 2023); o método comum
    // criou o corpo exato e a peça continuou síncrona. É o mesmo caso da extrusão.
    object modelo = Se.Call(doc.Models, "AddFiniteRevolvedProtrusion",
                            1, Rec.Perfis(prof), refAxis, 2 /*igRight*/, 2.0 * Math.PI);

    int depois = (int)doc.Models.Count;                        // devolve Model, SEM Status: a prova é o corpo
    double vol = Rec.Medir(doc).VolumeMm3;
    double esperado = Math.PI * rMm * rMm * hMm;
    Console.WriteLine($"Models.Count {antes}->{depois}; volume {vol:0.00} mm³ (esperado {esperado:0.00})");
    if (depois <= antes) throw new InvalidOperationException("a revolução não criou corpo (Models.Count igual)");

    // A revolução CONSUMIU o esboço: Delete() agora dá RPC_E_DISCONNECTED. Esconda, não apague:
    try { prof.Visible = false; } catch { }
    try { ((dynamic)refAxis).Visible = false; } catch { }      // o RefAxis também desenha na tela
    return modelo;
}
```

Montado a partir de `ElectrodeBuilder.Interpolation.Revolve` (medido) com uma geometria mais simples; **não foi rodado como está** — rode numa peça descartável.

O que se mediu sobre revolução, resumido:

- ✅ **Seção inclinada.** Um cone cujo eixo é paralelo a um eixo do esboço revolve bem mesmo com `End = −103`. O **mesmo** cone girado 40° no esboço: `AddFiniteRevolvedProtrusion` retorna, não lança e **não cria corpo** (`Models.Count` igual), com `End(1)` e `End(61)` alike. Amarrado com `AddKeypoint` a cada junta: `End = 0` e volume exato (73,30 mm³). Extrusões toleram perfil desamarrado; revoluções inclinadas, não.
- ✅ **Corte revolvido** (ranhura anelar): `RevolvedCutouts.AddFiniteMulti(1, Profile[], refAxis, Type.Missing, Type.Missing)` — a forma **MULTI com o ângulo OMITIDO**. Passar 2π explícito devolve `E_FAIL`; o `AddFinite[Sync](profile, refAxis, ProfileSide, …)` de um perfil só falhou em toda forma. Em peça síncrona use `AddFiniteMultiSync`. Se for preciso, um *corpo* anular revolvido e uma booleana `Subtract` (`Model.BooleanFeatures.Add(1, Model[], seBooleanSubtract=2, Type.Missing)`) cumprem a mesma função.
- ✅ **Revolução parcial** (feature de correção): meio do arco no esboço + `ProfilePlaneSide = 3` (simétrico) + ângulo **total**: o sentido de rotação não tem como ficar errado (SE 2026, 2026-10-10). Chanfros de 48 arestas deixaram 48 traços de eixo na tela até esconder `Profile` **e** `RefAxis`.
- ⚠️ **`Profile.IncludeEdge` devolve o `[out] Geometry2d` vazio.** A chamada funciona e coloca a aresta no esboço, mas o `out` vem nulo (mesmo com `ParameterModifier`). Ache o que foi incluído por **diferença** das coleções 2D do perfil (`Lines2d`, `Circles2d`…, por identidade COM), nunca pelo `out`. E conte os elementos não-construção antes da feature: qualquer coisa a mais no esboço é um jeito de perder a feature (✅ `modeling-recipes.md`).

---

### 6.5 Furos

#### O objeto `HoleData`

Um furo no SE são **dois** objetos: o `HoleData` (como é o furo: Ø, ponta de broca, chanfro, rosca) e o `Hole` (onde está e quão fundo). O `HoleData` nasce de `PartDocument.HoleDataCollection.Add(…)` — **21 parâmetros** (📘), todos opcionais depois do `HoleType`.

![Anatomia do HoleData](livro-api-se/img/cap06-holedata.svg)

*O que cada propriedade controla — e as unidades, que **não** são todas metros.*

Regras medidas (todas ✅ `modeling-recipes.md`, `errors.md`):

- **`HoleType = igRegularHole (33)`**, sempre. A rosca é `TreatmentType = igTappedHole (37)`; `37` no `HoleType` é um valor legal de **outra** propriedade (o enum `FeaturePropertyConstants` é plano e compartilhado), o SE não reclama e **substitui**: devolveu `HoleType = 36`, `TreatmentType = 44` e os padrões salvos do diálogo — um furo Ø6,0 com rebaixo Ø6,9, impossível de roscar.
- **`IgnoreSavedDefaultValues = true`** (o 21º parâmetro de `Add`). Sem isso o SE **mistura** o último que o usuário digitou no diálogo de furo — foi de onde vieram o rebaixo fantasma e o `BottomAngle = 118` surpresa.
- **Unidades mistas.** Comprimentos em metros; `BottomAngle`, `CountersinkAngle` e os ângulos de chanfro em **graus**; só `ThreadTaperAngle` em radianos (`0.0436` = 2,5°). A regra "ângulo do SE é radiano" **não vale** aqui.
- **Leia as propriedades de volta** logo depois do `Add` e confira as que importam, e **meça o cilindro**.

```csharp
// HoleData liso, com ponta de broca e chanfro de entrada opcionais.
// Os índices são os do Add de 21 parâmetros: 0 HoleType, 1 HoleDiameter, 6 BottomAngle,
// 13 VBottomDimType, 20 IgnoreSavedDefaultValues.
public static object NovoHoleData(dynamic doc, double diamMm, double pontaGraus = 0,
                                   double chanfroMm = 0, double chanfroGraus = 45)
{
    object colecao = (object)doc.HoleDataCollection;
    var a = new object[21];
    for (int i = 0; i < a.Length; i++) a[i] = Type.Missing;
    a[0]  = 33;                              // igRegularHole
    a[1]  = Se.Mm(diamMm);                   // HoleDiameter, METROS
    if (pontaGraus > 0)
    {
        a[6]  = pontaGraus;                  // BottomAngle — ângulo TOTAL, em GRAUS (118 = broca helicoidal)
        a[13] = 145;                         // VBottomDimType = igVBottomDimToFlat: profundidade medida até o OMBRO
    }
    a[20] = true;                            // IgnoreSavedDefaultValues
    object hd = colecao.GetType().InvokeMember("Add", BindingFlags.InvokeMethod, null, colecao, a);

    // chanfro: SetStartChamfer(on, recuo em METROS, ângulo em GRAUS) — no HoleData ANTES do furo
    if (chanfroMm > 0) Se.Call(hd, "SetStartChamfer", 1, Se.Mm(chanfroMm), chanfroGraus);

    // leitura de volta
    dynamic d = hd;
    Console.WriteLine($"HoleData: tipo {(int)d.HoleType} Ø{Se.ToMm(Convert.ToDouble(d.HoleDiameter)):0.###} ponta {Convert.ToDouble(d.BottomAngle):0.#}°");
    return hd;
}
```

`ToFlat (145)` significa que a profundidade pedida vai **até o ombro** e o cone fica abaixo — como o ferramenteiro cota um furo cego; `ToV (146)` mede até a ponta. `GetStartChamfer(on, setback, angle)` tem os três `[out]` — por `InvokeMember` precisam de `ParameterModifier` (mesma armadilha do `Face.GetRange`).

#### Um furo

O centro vai em **`Profile.Holes2d.Add(x, y)`** — não em `Circles2d`: um círculo faz a feature criar **zero furos, sem erro**. E **um `Holes2d.Add` por perfil**: dois centros num perfil só dão **um** furo. A feature vem de `Model.Holes`:

| Modo | Método | Observação |
|---|---|---|
| Ordenado | `Holes.AddFinite(Profile, lado, profundidade, HoleData)` | 4 params; gêmeos `AddFromTo`, `AddThroughNext`, `AddThroughAll` |
| Síncrono | `Holes.AddSync(nPerfis, Profile[] TIPADO, lado, igFinite 13, profundidade, HoleData)` | 6 params; `igFinite = 13` é furo **cego** |
| Qualquer | `…Ex` — um parâmetro a mais no fim, `bPhysicalThread` | pede a hélice real **na criação** (não validado na SE 2023) |

```csharp
// Furo cego a partir do topo. Cada furo RELÊ o documento (o AddSync mata o proxy da peça).
public static object FuroCego(dynamic app, double zTopoMm, double xMm, double yMm, double diamMm, double profMm)
{
    dynamic doc = app.ActiveDocument;                       // RCW novo
    int modo = (int)doc.ModelingMode;

    object plano = PlanoParalelo(doc, doc.RefPlanes.Item(1), zTopoMm);   // plano no topo, Cap. 5.3
    object hd    = NovoHoleData(doc, diamMm);               // ANTES do primeiro Add

    dynamic ps   = doc.ProfileSets.Add();
    string nome  = (string)ps.Name;                         // para apagar pelo nome depois
    dynamic prof = ps.Profiles.Add(plano);
    prof.Holes2d.Add(Se.Mm(xMm), Se.Mm(yMm));               // METROS; UM centro por perfil
    int end = (int)prof.End(1);
    if (end != 0) throw new InvalidOperationException($"Profile.End = {end}");

    double fundo = Se.Mm(profMm);
    dynamic furos = doc.Models.Item(1).Holes;
    object furo = modo == 2
        ? furos.AddFinite(prof, 1, fundo, hd)                                         // ordenado
        : furos.AddSync(1, Rec.Perfis(prof), 1, 13, (object)fundo, hd);              // síncrono; side 1 = para dentro
    try { ((dynamic)plano).Visible = false; } catch { }

    // Síncrono: o furo NÃO depende do esboço; apague-o pelo nome, num documento relido.
    // Ordenado: o esboço é do furo; fica.
    if (modo != 2) ApagarEsbocoPorNome(app.ActiveDocument, nome);
    return furo;
}
```

Montado a partir de `BlankModeler.HoleAt` (medido, em produção); o lado `1` (**−normal**) é o que cava para dentro quando o plano está no topo e a normal aponta para fora.

**Confira o furo medindo cilindros.** `Body.Faces[10]` (`igQueryCylinder = 10`) lista as faces cilíndricas; leia o range de cada e compare centro e Ø com o pedido — dispensa inspeção visual:

```csharp
public static void ListarCilindros(dynamic doc)
{
    dynamic cils = doc.Models.Item(1).Body.Faces[10];       // igQueryCylinder
    for (int i = 1; i <= (int)cils.Count; i++)
    {
        object mn = new double[3], mx = new double[3];       // [in,out]: precisam chegar ALOCADOS
        cils.Item(i).GetRange(ref mn, ref mx);               // METROS; dynamic + ref NÃO precisa de ParameterModifier
        double[] a = (double[])mn, b = (double[])mx;
        Console.WriteLine($"cilindro {i}: centro ({Se.ToMm((a[0]+b[0])/2):0.00}, {Se.ToMm((a[1]+b[1])/2):0.00}) mm, " +
                          $"Ø≈{Se.ToMm(b[0]-a[0]):0.00} (eixo ∥ Z), Z {Se.ToMm(a[2]):0.0}..{Se.ToMm(b[2]):0.0}");
    }
}
```

O Ø por `(b[0]−a[0])` só vale para eixo paralelo a Z; para outros eixos, ver o Cap. 7.

#### Vários furos iguais, como a interface faz

![Grupo de furos](livro-api-se/img/cap06-grupo-furos.svg)

*Síncrono: N furos compartilhando UM `HoleData`. Ordenado: um `UserDefinedPattern` com um perfil por furo.*

**Síncrono** (✅ medido em 2026-11-09 e confirmado no botão "Criar Base"): o comando "vários furos" da interface **não** é padrão nem `FeatureGroup`. O gravador mostrou `Model.Holes` +N, `Model.HoleGeometries` +N, N `ProfileSet` de **um perfil** cada, `FeatureGroups` inalterado — e todos os furos apontando para o **mesmo** `HoleData`. **Compartilhar o `HoleData` é o grupo**: o PathFinder mostra agrupados, editar um edita todos, "Separar" dá um `HoleData` próprio a um deles.

```csharp
// N furos iguais num grupo: 1 HoleData, N ProfileSets de 1 perfil, UMA chamada AddSync.
public static object GrupoDeFurosSync(dynamic app, double zTopoMm, double[][] centrosMm, double diamMm, double profMm,
                                       double pontaGraus = 118, double chanfroMm = 0.4)
{
    dynamic doc = app.ActiveDocument;
    if ((int)doc.ModelingMode != 1) throw new InvalidOperationException("grupo por HoleData só foi provado em SÍNCRONO");

    object plano = PlanoParalelo(doc, doc.RefPlanes.Item(1), zTopoMm);
    object hd    = NovoHoleData(doc, diamMm, pontaGraus, chanfroMm);      // UM para o grupo todo

    var nomes = new List<string>();
    var perfis = new List<object>();
    foreach (double[] c in centrosMm)
    {
        dynamic ps = doc.ProfileSets.Add();
        nomes.Add((string)ps.Name);
        dynamic prof = ps.Profiles.Add(plano);
        prof.Holes2d.Add(Se.Mm(c[0]), Se.Mm(c[1]));
        prof.End(1);
        perfis.Add(prof);
    }

    // devolve UM Hole (o primeiro); Model.Holes cresce em N
    object furo = doc.Models.Item(1).Holes.AddSync(perfis.Count, Rec.Perfis(perfis.ToArray()), 1, 13,
                                                   (object)Se.Mm(profMm), hd);
    try { ((dynamic)plano).Visible = false; } catch { }

    // Os proxies morreram no AddSync: relê e apaga os ProfileSets TEMPORÁRIOS pelo nome.
    dynamic fresco = app.ActiveDocument;
    foreach (string n in nomes) ApagarEsbocoPorNome(fresco, n);
    return furo;
}
```

Ponta e chanfro no **mesmo** `HoleData` valem para o grupo todo (lidos de volta nos dois furos: `BottomAngle 118`, `GetStartChamfer` ligado 0,4 × 45°). Os mesmos perfis num único `ProfileSet` também cortam os dois. Chamadas `AddSync(1, …)` separadas, cada uma com seu `HoleData`, dão N furos **soltos**. O `AddSync` cria por dentro N `ProfileSet` de um perfil — um furo feito à mão deixa exatamente os mesmos; só apague os **seus**.

**Ordenado** (✅ medido em 2026-11-09 numa placa de molde real): o comando com N círculos é um `UserDefinedPattern` (`igUserDefinedPatternFeatureObject`), listado em `Model.UserDefinedPatterns` (não em `Model.Holes`), com N `HoleGeometries` e **um** `ProfileSet` de **N perfis**, um furo cada:

```csharp
// N furos num ÚNICO ProfileSet (um perfil por furo) + semente + UserDefinedPatterns.AddByProfiles.
public static object GrupoDeFurosOrdenado(dynamic doc, object plano, double[][] centrosMm, double diamMm, double profMm, int lado)
{
    object hd = NovoHoleData(doc, diamMm);
    dynamic ps = doc.ProfileSets.Add();                         // UM esboço
    var perfis = new List<object>();
    foreach (double[] c in centrosMm)
    {
        dynamic prof = ps.Profiles.Add(plano);                  // mesmo plano: permitido
        prof.Holes2d.Add(Se.Mm(c[0]), Se.Mm(c[1]));             // UM furo por perfil
        if ((int)prof.End(1) != 0) throw new InvalidOperationException("End != 0");
        perfis.Add(prof);
    }

    object semente = doc.Models.Item(1).Holes.AddFinite(perfis[0], lado, Se.Mm(profMm), hd);

    object colecao = (object)doc.Models.Item(1).UserDefinedPatterns;
    object padrao = colecao.GetType().InvokeMember("AddByProfiles", BindingFlags.InvokeMethod, null, colecao,
        new object[] { perfis.Count, Rec.Perfis(perfis.ToArray()), semente });   // o perfil da semente VAI no array

    dynamic p = padrao;
    Console.WriteLine($"padrão: Status OK? {Rec.StatusOk(padrao)}, NumberInputFeatures = {(int)p.NumberInputFeatures}");
    return padrao;                                              // 1 item na árvore; a semente foi absorvida
}
```

O que **não** funciona (tudo medido, `modeling-recipes.md`):

- N `Holes2d` num **mesmo perfil**: qualquer `End(…)` (0, 1, 8193, 524288) **colapsa** `Holes2d.Count` de 3 para 1 (corta um só furo); sem `End`, o furo nasce `igFeatureFailed` com 0 faces.
- Um set com N perfis e `Holes.AddFinite(perfil_1)` **sozinho**: só o primeiro é cortado.
- `AddByProfiles` só com as **outras** posições, cada uma num `ProfileSet` próprio: sem relações, o padrão nasce OK mas **vazio** (0 faces e o corpo lê `E_FAIL`); **com** `IncludeEdge` + `AddConcentric` nesses perfis ele **derrubou o Solid Edge** — crash nativo, sem exceção, o processo simplesmente fechou, trabalho não salvo perdido (peça MD-15428, 2026-11-09 10:22).
- `Hole.Faces(igQueryAll)` de um grupo lista só as faces de **um** furo: verifique um multi-furo **varrendo o corpo** (um cilindro do Ø certo centrado em cada furo).

⚠️ **Prove qualquer API de padrão ou feature nova numa peça descartável** (`app.Documents.Add`, fechar sem salvar). Um crash nativo não deixa log.

#### Rosca e furo com ponta, chanfro e rosca curta

O furo **roscado** é um `HoleData` com `TreatmentType = 37` — decodificado de um M6 feito à mão no diálogo (SPY, 2026-09-03). Duas construtoras: `Add` (21 params, sem chanfro) e **`AddEx` (37 params, guiada por padrão)** — a que serve para rosca; com ~27 `Type.Missing` à direita, chame por `InvokeMember` (o IDispatch coage). Os campos que importam, numerados como em `BlankModeler.NewTappedHoleData` (✅ rodando em produção):

```csharp
var args = new object[31];                                   // AddEx: 31 primeiros params bastam
for (int i = 0; i < args.Length; i++) args[i] = Type.Missing;
args[0]  = 33;                         // HoleType = igRegularHole        (NÃO 37)
args[1]  = "ISO Metric";               // Standard = nome do .xlsx em Preferences\Holes
args[2]  = "Standard Thread";          // SubType  (NUNCA o tamanho)
args[3]  = "M6";                       // Size
args[4]  = "Close (H12)";              // Fit
args[5]  = Se.Mm(6);                   // HoleDiameter = o NOMINAL
args[10] = 118.0;                      // BottomAngle, GRAUS
args[11] = 37;                         // TreatmentType = igTappedHole    ← liga a rosca
args[15] = 13;                         // ThreadDepthMethod = igFinite
args[16] = Se.Mm(6);                   // ThreadDepth (rosca MAIS CURTA que o furo)
args[17] = 145;                        // VBottomDimType = igVBottomDimToFlat
args[24] = true;                       // IgnoreSavedDefaultValues
args[25] = 0;                          // ThreadDiameterOption = seTapDrillDiameter
args[26] = Se.Mm(5);                   // ThreadTapDrillDiameter (o que a broca realmente fura)
args[28] = 1;                          // StartChamferOn
args[29] = Se.Mm(0.5);                 // recuo
args[30] = 45.0;                       // ângulo, GRAUS
object hd = colecao.GetType().InvokeMember("AddEx", BindingFlags.InvokeMethod, null, colecao, args);
// SEMPRE: TreatmentType == 37 ? (44 = furo liso, por mais que Size diga "M6")
```

Pontos que fecham o assunto sem que você precise repetir a pesquisa:

- Os textos (`Standard`, `SubType`, `Size`, `Fit`) vêm dos **arquivos da instalação** (`Preferences\Holes\<Padrão>.xlsx`, `HOLES.TXT`), não da typelib; seus caminhos estão em `Application.GetGlobalParameter` (`seApplicationGlobalHolesDatabaseFolder = 498`, `seApplicationGlobalHoleSizeFile = 61`).
- `HoleData.ThreadDataByDescription` é **propriedade de escrita** (sem `get`): `hd.ThreadDataByDescription = "M6"`, não `hd.ThreadDataByDescription("M6")` (que lança "erro ao chamar" em todo formato). Ela preenche a tabela *legada* e **não** liga o `TreatmentType`.
- `ThreadSetting = igRegularThread (164)` é só a anotação "Rosca"; nunca corta a hélice. O corte é `bPhysicalThread` nos `…Ex` ou `Hole.CreatePhysicalThread` (get/put). **Hélice física não foi validada na SE 2023**, e a oficina trabalha pela rosca cosmética + chamada — entregue o cosmético. O `[out] PhysicalThreadErrorCode` precisa de `ParameterModifier` (sem ele você lê `0`, um falso "sem erro").
- `Model.Threads.Add(…)` sobre as faces cilíndricas **falha de todo jeito** na SE 2023 (`E_FAIL`/fora de intervalo): não use.
- Uma rosca correta pode **parecer** lisa: a exibição é global (`seApplicationGlobalEnableThreadedDisplay = 30`) e leu `False` na máquina real; ligar muda o SE inteiro — decisão do usuário.
- ⚠️ Um `HoleData` roscado com defeito, ou uma feature que falha no meio, **envenena o proxy**: todo `AddSync` seguinte devolve `E_FAIL`. Isole rosca em **comando separado**, ou numa peça descartável, e mantenha um **furo Ø5 liso** de reserva em documento fresco para nunca perder o furo central.

---

### 6.6 Arredondamento e chanfro

O SE chama de **"Round"** o que a literatura chama de fillet (`Model.Rounds`); `Model.Chamfers` faz o chanfro. Ambos são ordenados e recebem **arestas**, não faces.

- `Rounds.Add(NumberOfEdgeSets, EdgeSetArray, RadiusArray, …)` — 7 parâmetros (📘), os 3 primeiros bastam. ✅ Aceito **uma aresta por conjunto**: `Add(edges.Count, object[] edges, double[] radii /*mesmo tamanho, METROS*/)`. Aqui `EdgeSetArray` é `VARIANT` — um `object[]` de proxies de `Edge` passa (ao contrário do `Profile[]`).
- `Chamfers.AddEqualSetback(NumberOfEdgeSets, EdgeSetArray, SetbackDistance)` — 3 parâmetros (✅ no O'ring do AutoEDM); variantes `AddUnequalSetback` (5), `AddSetbackAngle` (5).

```csharp
// Arredonda as arestas de uma face com o mesmo raio. As arestas vêm DA FACE, lidas AGORA.
public static object ArredondarArestasDaFace(dynamic doc, object face, double raioMm)
{
    dynamic arestas = ((dynamic)face).Edges;                  // Face.Edges (propriedade, 0 params)
    var lista = new List<object>();
    for (int i = 1; i <= (int)arestas.Count; i++) lista.Add(arestas.Item(i));

    double r = Se.Mm(raioMm);                                 // METROS
    var raios = new double[lista.Count];
    for (int i = 0; i < raios.Length; i++) raios[i] = r;

    Rec.Medidas antes = Rec.Medir(doc);
    object round = Se.Call(doc.Models.Item(1).Rounds, "Add", lista.Count, lista.ToArray(), raios);
    Console.WriteLine($"Round: Status OK? {Rec.StatusOk(round)}; faces {antes.Faces} -> {Rec.Medir(doc).Faces}");
    return round;
}
```

⚠️ **As arestas lidas antes de uma feature morrem com ela.** `Chamfers.AddEqualSetback` logo depois do `Round` deu `E_FAIL` com **toda** forma de array (N conjuntos, 1 conjunto, `object[]`, `Edge[]` tipado): as arestas tinham sido lidas **antes** do `Round`, que regenera o corpo. **Releia as arestas a partir das faces da própria feature** depois de cada feature nova (✅ `api-signatures.md`; `Face.ID` e `Edge.ID` sobrevivem a cortar+desfazer, então guarde IDs e reencontre percorrendo `Body.Faces[1]`).

⚠️ **Revoluções de acabamento**: 48 chanfros deixaram 48 traços de `RefAxis` na tela. Esconda `Profile` e `RefAxis` de cada um.

---

### 6.7 Espelho e padrões

- **`MirrorCopies`** (`Model.MirrorCopies`): 📘 existe na typelib com `Add` (3 params), `AddSync` (4) e `AddSyncEx` (6). **Não há uma única medição de espelho nas fontes deste livro**; não escrevo código que não posso conferir. Para descobrir a assinatura exata: `python .claude/skills/solid-edge-com/scripts/apiq.py members MirrorCopies`, depois **faça o espelho à mão no SE** com o gravador de ações da ponte MCP (`se_gravador_iniciar`/`se_gravador_gravar`, Cap. 4) para ver quais objetos mudam, e só então chame pela API numa peça descartável.
- **Padrão definido pelo usuário** (`Model.UserDefinedPatterns.AddByProfiles(N, Profile[], semente)`): ✅ medido, é o do grupo de furos ordenado da seção 6.5. A `AddByProfiles` tem 3 parâmetros; o perfil da semente **entra** no array.
- **Padrões retangulares e circulares de recurso**: ⚠️ não medidos aqui. (Existem `Profile.RectangularPatterns2d`/`CircularPatterns2d`, que são padrões de geometria **2D** dentro do esboço — outro assunto.)

---

### 6.8 Variáveis dirigindo a geometria

A tabela de variáveis (`Document.Variables`, em `PartDocument` e `AssemblyDocument`) permite que uma cota do esboço seja uma **fórmula**, e que editar a variável **regere o corpo na hora** — o `Recompute()` não mudou nada (✅ `variables.md`, SE 2023). É assim que o Porta-molde do AutoEDM troca de medida de série reescrevendo as variáveis das mesmas peças (25.35 → 35.40 → 20.20 → 25.35, volumes exatos em cada placa).

```csharp
dynamic vars = doc.Variables;
dynamic v = vars.Add("Comprimento", "296 mm", 1);        // UnitsType 1 = igUnitDistance
Console.WriteLine(Se.ToMm(Convert.ToDouble(v.Value)));   // 296 — Value está em METROS (0.296)
vars.Edit("Comprimento", "300 mm");                      // regere o corpo na hora
```

`Add(Name, Formula, [UnitsType])`; `UnitTypeConstants`: `igUnitDistance = 1`, `igUnitAngle = 2`, `igUnitScalar = 58` (📘). `Edit(Name, Formula)` funciona também para cotas, pelo nome de exibição **ou** de sistema. `Query(critério, NamedBy, VarType, Maiúsc)` lista: `Query("*", 2, 3, false)` = tudo (`NamedBy 2` = usuário e sistema; `VarType 3` = cotas e variáveis).

Armadilhas, **cada uma medida**:

- ⚠️ **`Add` sem `UnitsType` cria uma DISTÂNCIA.** `Add("Ra", "1.6")` → `Value 0.0016`, `UnitsType 1`. Para número puro, `igUnitScalar = 58`.
- ⚠️ **A `Formula` de uma constante lê VAZIA** (`Add("Comprimento", "296", 1)` → `Formula ''`, `Value 0.296`). Só expressões sobrevivem. **Leia `Value`, nunca interprete `Formula`.**
- ⚠️ **Fórmula com link entre documentos MATA a coleção**: `Add("F1", @"C:\…\Mestre.par!Comprimento")` → `RPC_E_CONNECTION_TERMINATED` (`0x80010006`) e toda chamada seguinte nesse `Variables` falha igual (o SE sobrevive). **Texto** como variável (`"\"A\""`) mata do mesmo jeito. Escreva as variáveis de cada documento você mesmo; texto vai em propriedade de arquivo.
- ⚠️ **Nomes de cotas são LOCALIZADOS; nomes de sistema não.** A profundidade da extrusão aparece como `Protrusão_Extrudada_1_Profundidade_Finita` no pt-BR; o `SystemName` é `ExtrudedProtrusion_1_FiniteDepth`. `Edit(nomeDeSistema, …)` funciona — use-o.
- A `CopyToClipboard`/"colar vínculo" **não está provada** (`CLIPBRD_E_CANT_OPEN` numa sessão bloqueada). Não projete em cima dela.

**Uma placa dirigida por variáveis** — o retângulo **centrado** do porta-molde, com as juntas amarradas, lados horizontais/verticais e cotas ligadas por fórmula (✅ medido: após editar as nove variáveis o volume bateu com o esperado, 4 826 960 mm³). O código é o de `MoldBasePlateModeler.CenteredRect`/`CreateSlab`, que roda em produção:

```csharp
public static void PlacaPorVariaveis(dynamic doc)
{
    dynamic vars = doc.Variables;
    vars.Add("Comprimento", "120 mm", 1);
    vars.Add("Largura",     "80 mm",  1);
    vars.Add("Espessura",   "20 mm",  1);

    // plano XY = o de normal +Z (Cap. 5.3); o esboço usa os planos 2 e 3 como eixos de referência
    object planoXY = AcharPlanoPorEixo(doc, "Z");
    dynamic ps = doc.ProfileSets.Add();
    dynamic prof = ps.Profiles.Add(planoXY);

    double hx = Se.Mm(120) / 2, hy = Se.Mm(80) / 2;            // METROS
    dynamic lines = prof.Lines2d;
    dynamic l1 = lines.AddBy2Points(-hx, -hy,  hx, -hy);
    dynamic l2 = lines.AddBy2Points( hx, -hy,  hx,  hy);
    dynamic l3 = lines.AddBy2Points( hx,  hy, -hx,  hy);
    dynamic l4 = lines.AddBy2Points(-hx,  hy, -hx, -hy);
    dynamic rel = prof.Relations2d;
    rel.AddKeypoint(l1, 1, l2, 0); rel.AddKeypoint(l2, 1, l3, 0); rel.AddKeypoint(l3, 1, l4, 0); rel.AddKeypoint(l4, 1, l1, 0);
    rel.AddHorizontal(l1); rel.AddHorizontal(l3); rel.AddVertical(l2); rel.AddVertical(l4);

    // Centrar: uma diagonal de construção cujo MEIO cai nos dois eixos projetados do esboço
    dynamic ax2 = prof.ProjectRefPlane(doc.RefPlanes.Item(2));
    dynamic ax3 = prof.ProjectRefPlane(doc.RefPlanes.Item(3));
    dynamic diag = lines.AddBy2Points(-hx, -hy, hx, hy);
    prof.ToggleConstruction(diag);
    rel.AddKeypoint(diag, 0, l1, 0); rel.AddKeypoint(diag, 1, l3, 0);
    rel.AddPointOn(diag, 2, ax2, -1); rel.AddPointOn(diag, 2, ax3, -1);   // 2 = igLineMiddle

    // Cotas motrizes: AddLength mede a PRÓPRIA linha (sem pontos de escolha) e a fórmula é o nome da variável
    dynamic dims = prof.Dimensions;
    dims.Constraint = true;
    dynamic dx = dims.AddLength(l1); dx.Constraint = true; dx.Formula = "Comprimento";
    dynamic dy = dims.AddLength(l2); dy.Constraint = true; dy.Formula = "Largura";

    if ((int)prof.End(1) != 0) throw new InvalidOperationException("perfil recusado");

    // Antes de extrudar: foto das COTAS atuais (por nome de sistema), para achar a que NASCER
    var antes = new HashSet<string>();
    dynamic lista0 = vars.Query("*", 2, 1, false);             // VarType 1 = só cotas
    for (int i = 1; i <= (int)lista0.Count; i++) antes.Add((string)lista0.Item(i).SystemName);

    Se.Call(doc.Models, "AddFiniteExtrudedProtrusion", 1, Rec.Perfis(prof), 2, Se.Mm(20));

    // Ligar a profundidade: a cota NOVA, ainda sem fórmula (diff da tabela, NÃO por valor)
    dynamic lista1 = vars.Query("*", 2, 1, false);
    for (int i = 1; i <= (int)lista1.Count; i++)
    {
        dynamic c = lista1.Item(i);
        string sys = (string)c.SystemName;
        if (antes.Contains(sys) || !string.IsNullOrEmpty((string)c.Formula)) continue;
        vars.Edit(sys, "Espessura");                           // a profundidade passa a obedecer à variável
    }
}
```

Esta função foi composta a partir de trechos `CenteredRect`/`CreateSlab`/`LinkNew` do `MoldBasePlateModeler.cs`; o conjunto montado assim **não foi executado** — rode numa peça **ordenada** descartável (as receitas de variáveis foram medidas em peça ordenada, SE 2023) e, depois, `vars.Edit("Espessura", "30 mm")` e veja o volume mudar na hora.

⚠️ **Ligue uma cota nova pelo diff da tabela, não pelo valor.** Procurar a cota por valor pega a errada assim que duas são iguais (placa de 46 mm de espessura com furos a 46 mm). Foto dos `SystemName` antes, `Edit` na que apareceu **com `Formula` vazia**.

Outras medidas da mesma família (resumo, ✅ `variables.md`): rebaixo central na face de cima = `RefPlanes.AddParallelByDistance(Item(1), espessura, 2)` (a distância do plano aparece na tabela e se liga a `Espessura` como qualquer cota; `Profiles.Add(face)` deu `InvalidCastException` nesse contexto) + `ExtrudedCutouts.AddFiniteMulti(1, Profile[], 1, prof)`; padrão de 4 furos simétricos = retângulo de construção, círculo em cada canto preso por `AddKeypoint(círculo, 0, linha, 0)`, `AddEqual` entre eles e **um** `AddCircularDiameter` com fórmula `DiamFuro`; centro de círculo no **meio** de uma linha = `AddKeypoint(círculo, 0, linha, 2)`. `RefPlane.Name = …` dá `E_FAIL` apesar de a typelib dizer `rw`: para achar o plano depois, guarde o número do seu `SystemName` (`RefPlane_7` → 7) numa variável escalar.

**Em montagem.** `Occurrence.OccurrenceDocument.Variables.Edit(…)` funciona **sem abrir a peça**: o `GetRangeBox` da ocorrência reflete a nova espessura na hora. Mas esse documento é **somente leitura**; `OccurrenceDocument.Save()` abre uma caixa modal e a chamada trava para sempre numa sessão bloqueada. `app.DisplayAlerts = false`; salve por `AssemblyDocument.Save()` (grava a peça editada junto) ou por `Documents.Open(path)`, que devolve **o mesmo objeto**, agora editável. Cuidado com `Dirty`: `View.Fit()` sozinho liga `Dirty`, e componentes carregados só pela montagem **não** estão em `Application.Documents` — um componente achado lá está numa janela do usuário; se estiver `Dirty`, recuse (salvar gravaria o trabalho não salvo dele). O Cap. 8 trata de montagens.

---

### 6.9 Multi-corpo e escala

**Vários sólidos na mesma peça, sem unir** (✅ medido em 2026-10-28, SE 2023, ordenado — corpos de gate/runner de molde):

- `Models.AddBody(igPartType = 1, nome)` e **depois** uma extrusão-base `Models.AddFiniteExtrudedProtrusion` → novo `Model` (`Models.Count` +1) e o corpo existente intacto (volume idêntico). `AddBody` sozinho não mostra nada; **sem ele a extrusão-base não cria nada** (nem corpo, nem união, nem erro). Reusar o nome de um corpo que ainda existe falha com `0x807B003F`.
- ⚠️ **`Model.Name` é compartilhado por todos os corpos** — todos leem "Design Model"; renomear o novo renomeou o corpo original. **Nunca identifique ou renomeie corpos por `Model.Name`.**
- ⚠️ **`Model.ExtrudedProtrusions` é a lista da PEÇA, não do corpo** — todo `Model` devolve os mesmos itens; o `Item(1)` do corpo novo é a extrusão mais antiga da peça. Para achar a feature nova, **faça o diff dos nomes** antes/depois do `Add`; identifique seus corpos pelo **`Name` da feature** (único, gravável). Apagar a extrusão apaga o corpo; colete os alvos antes (apagar encolhe `Models` no meio do laço: `DISP_E_BADINDEX`).
- Desenhe o perfil com `Convert3DCoordinate` a partir de coordenadas da peça e escolha o lado da extrusão pelo quadro do perfil (`Quadro`, Cap. 5.4): medido exato (gate 67,4 mm³, runner 377,0 mm³).
- `RefPlanes.AddParallelByDistance(…)` com 3 argumentos cria plano **local** (`Name` nulo): some junto com o `ProfileSet`. Um plano feito do lado errado e apagado pode ficar — acerte o `NormalSide` na primeira.

**Escala.** `Model.ScaleBodyFeatures.Add(NumberOfBodies, BodyArray, dXValue, dYValue, dZValue, [RefKeyPoint])` (📘 6 params, ✅ medido em 2026-10-28):

```csharp
var corpos = new SolidEdgeGeometry.Body[] { (SolidEdgeGeometry.Body)(object)doc.Models.Item(1).Body };
object colecao = (object)doc.Models.Item(1).ScaleBodyFeatures;
object[] args = { 1, corpos, 1.01, 1.01, 1.01, new DispatchWrapper(null) };   // fatores = multiplicadores puros
var porRef = new ParameterModifier(6); porRef[1] = true;                       // BodyArray vai POR REFERÊNCIA
object escala = colecao.GetType().InvokeMember("Add", BindingFlags.InvokeMethod, null, colecao,
                                                args, new[] { porRef }, CultureInfo.InvariantCulture, null);
```

- O `RefKeyPoint` opcional é `VT_DISPATCH`, não `VARIANT`. Omitido, vai um `VT_ERROR` que o SE não coage: `InvokeMember` → `DISP_E_TYPEMISMATCH`; `dynamic` → `E_INVALIDARG "Could not convert argument 0"` (o binder conta os argumentos **do fim**, e "o argumento 0" era o último, omitido). Passe `new DispatchWrapper(null)`.
- `BodyArray`: `Body[]` **tipado** (aqui, `SolidEdgeGeometry.Body[]` do NuGet; no interop da instalação, `SolidEdge.Geometry.Interop.Body[]`).
- O fator é um multiplicador puro (1,006 = +0,6 %), em torno da origem da peça quando o ponto-chave é nulo. Medido: 1,01 / 1,02 / 1,03 deram razões de range **exatas** (1,01000 / 1,02000 / 1,03000), `Status = igFeatureOK`; `Name` é gravável (aparece no PathFinder) e `Delete()` remove limpo. Útil para compensar contração de molde.
- O objeto **não** responde ao QI da dual `_IScaleBodyFeaturesAuto` (é só `TKIND_DISPATCH`): early binding pelo interop lança `TargetException`/`InvalidCast`. Fique em late binding.

⚠️ **Nota de procedência.** Os dois trechos desta seção vêm da skill `solid-edge-com` (`api-signatures.md`); não encontrei uma sonda correspondente em `src/` ou `tools/`. O comportamento foi medido; o snippet de `ScaleBodyFeatures` acima foi **copiado do exemplo da skill**, não rodado por mim.

---

### 6.10 Undo: o que esvazia o Ctrl+Z

Para o usuário, perder o Ctrl+Z é perder a confiança no add-in. A medição abaixo (✅ SE 2023, 223.00.13.05, peças descartáveis, `tools/UndoProbe`, 2026-10-29) diz o que mexe na pilha, lida por `PartDocument.UndoTransactionCount()` (método, 0 parâmetros).

![Pilha de desfazer](livro-api-se/img/cap06-undo.svg)

*Verde = seguro; vermelho = zera o histórico do usuário, sem erro.*

**O que a API não tem:** prévia dinâmica de feature (só `Mouse.DynamicsMode` rubber-banda linha, círculo ou retângulo). "Prévia" aqui = criar de verdade e voltar atrás.

```csharp
// Prévia de um conjunto de features: cria, deixa o usuário olhar, desfaz exatamente o que fez.
public static void PreviaEDesfazer(dynamic doc, Action criar)
{
    int u0 = (int)doc.UndoTransactionCount();
    criar();                                                // suas features
    int passos = (int)doc.UndoTransactionCount() - u0;
    Console.WriteLine($"gerou {passos} passo(s) de desfazer");

    if (passos <= 0)
    {
        // Peça editada NO CONTEXTO de uma montagem: a contagem lê 0 — não há o que desfazer.
        // Fallback: apagar as features novas (diff de DesignEdgebarFeatures), da mais nova para a mais antiga.
        Console.WriteLine("pilha vazia: apague as features novas pelo nome");
        return;
    }
    doc.Undo(passos);                                       // volta ao mesmo conjunto de features e ao mesmo volume
}
```

- ✅ `PartDocument.Undo(n)` com `n = UndoTransactionCount() depois − antes`: voltou à mesma lista de features e ao mesmo volume. Duas protrusões: 40–90 ms; um alojamento de O'ring (corte + round + chamfer, ordenado) = 7 passos, `Undo(7)` ≈ 50 ms, três ciclos seguidos. **`AssemblyDocument` não tem `Undo`** (só `UndoSteps`).
- ❌ **Apagar as features novas** (25–110 ms; ≈450 ms numa peça de 64 features) **adiciona** passos: um Ctrl+Z posterior traz a "prévia" de volta. Só como reserva.
- ❌ **Transações — não use.** `ISECommandEx.BeginUndoTransaction`…`EndUndoTransaction` (a segunda mora em `ISECommandEx2`, ausente do `Interop.SolidEdge 219`; declarada à mão funciona) deixou a pilha em **0** com qualquer variante, e as features ficaram sem como desfazer.
- ⚠️ **Toda `Face`/`Edge` lida antes de um corte ou desfazer morre depois** (`E_FAIL`). Releia o alvo a cada ciclo (10–15 ms numa peça leve; ≈740 ms com 64 features). **`Face.ID` e `Edge.ID` sobrevivem** a corte + desfazer: guarde IDs e reencontre percorrendo `Body.Faces[1]` (26–63 ms).
- ⚠️ **A armadilha do esboço de sonda** (a causa de o O'ring do AutoEDM zerar o Ctrl+Z a cada canal): `ps = ProfileSets.Add(); ps.Profiles.Add(RefPlanes.Item(1)); ps.Delete();` seguido de `RefPlanes.AddParallelByDistance(face, …)` leva a pilha de 6 → 6 → **0**. Cada chamada sozinha é inócua; juntas, **nem `PartDocument.Undo` nem o Ctrl+Z da interface** (`StartCommand(57643)`, `PartEditUndo`) voltam além dali. **Cura:** descubra onde o plano caiu por geometria (`RefPlane.GetRootPoint`/`GetNormal`, Cap. 5.3) e só abra esboço no plano aprovado; descarte planos não usados com `Visible = false`. O sinal de `GetNormal` pode diferir do quadro U×V do esboço: compare distâncias em valor absoluto, ou teste os dois lados.
- Planos de referência feitos pela API em modo ordenado **não** são passos de desfazer, `Delete()` neles lança `E_INVALIDARG` ("O valor não recai no intervalo esperado"), e **somem sozinhos** quando a feature seguinte é calculada (RefPlanes 9 → 5 depois de uma protrusão). Esconda o que sobrar.

---

### 6.11 Fechando: o checklist de toda feature

1. Plano **lido pela normal**, nunca pelo índice.
2. Perfil fechado, `End(critério)` registrado (`1`, `1|8192`, `61`…).
3. Array **tipado** (`SolidEdgePart.Profile[]`) e a família de métodos do **modo** da peça.
4. `Status` como `long` e, **em seguida**, medida: `Models.Count`, `Body.Volume`, nº de faces, cilindro Ø.
5. Lado certo **decidido pelo volume**, com esboço refeito a cada tentativa.
6. Esboço: ordenado fica (esconda), síncrono sai (conferido pela contagem), revolução não se apaga.
7. Proxies relidos depois de `AddSync` e de qualquer feature.
8. API nova: numa peça **descartável** primeiro.
9. `HoleData`: `HoleType 33`, `IgnoreSavedDefaultValues = true`, ângulos em graus, leitura de volta.

---

### Resumo

- Toda feature é: plano → esboço (`End` conferido) → array **tipado** → método do modo → **medir** → limpar o esboço conforme o dono.
- `Models.AddFiniteExtrudedProtrusion` e `AddFiniteRevolvedProtrusion` devolvem o **Model**, sem `Status`; as features de recorte, furo, round e chanfro devolvem a feature (compare `Status` como `long`).
- Lados: 1 = contra a normal, 2 = a favor, 3 = simétrico (no corte, a distância é o total). Decida o lado pelo **volume** que entrou ou saiu.
- Revolução: eixo vem do perfil (`SetAxisOfRevolution`); `End(61)` só como diagnóstico; amarre as juntas com `AddKeypoint`; use o método **sem** `Sync` para a protrusão; corte revolvido pela forma `Multi` com o ângulo omitido.
- Furo: `HoleType 33`, `IgnoreSavedDefaultValues = true`, centros em `Holes2d.Add`, um por perfil; ângulos do `HoleData` em graus; grupo síncrono = N furos com o mesmo `HoleData`; grupo ordenado = `UserDefinedPatterns.AddByProfiles`.
- Depois de `Holes.AddSync` o proxy da peça morre: releia `app.ActiveDocument` e apague esboços temporários pelo nome.
- Variáveis: `Add` sem `UnitsType` cria distância; leia `Value`, nunca `Formula`; link entre arquivos e texto matam a coleção.
- Undo: apagar esboço de sonda não consumido e transações **zeram** o Ctrl+Z; volte atrás com `Undo(n)`; descubra posições por geometria, não por esboço.

### Exercícios

1. Crie uma peça nova e, no plano de normal +Z, extrude um retângulo 30 × 20 mm por 10 mm com `lado = 2`. Leia `Body.Volume` (× 1e9). Repita com `lado = 1` numa peça nova. O que mudou nas coordenadas Z do corpo (`GetRange` do corpo)?
2. Sobre o bloco, abra um esboço num plano paralelo no topo e corte um círculo Ø6 por 4 mm. Use o laço de dois lados da seção 6.3. Em qual lado ele acertou? O volume retirado foi `π·3²·4`?
3. Faça um cilindro Ø20 × 30 por revolução (seção 6.4). Provoque o erro: desamarre as juntas, gire o perfil 40° e veja `Models.Count` — o corpo nasce? Depois amarre com `AddKeypoint` e repita.
4. Crie um grupo de 3 furos Ø4 × 7 em síncrono (seção 6.5) e confira no PathFinder que aparecem agrupados. Edite o diâmetro de um deles na interface: os outros acompanham? Depois use "Separar" e leia o que muda.
5. Num `HoleData` criado com `Add(37, …)` em vez de `Add(33, …)`, imprima `HoleType` e `TreatmentType` lidos de volta e compare com a seção 6.5. Em seguida meça o cilindro resultante.

# Parte III — Geometria e Montagem

*Ler o que foi modelado (faces, arestas, seleção, medidas) e posicionar peças numa montagem que governa.*

## Capítulo 7 — Geometria, topologia e seleção

**Neste capítulo** você vai aprender a entrar no corpo sólido de uma peça e ler o que ele tem: faces, arestas, vértices, a forma de cada face (plano, cilindro, cone...), caixas, áreas, normais, cor e estilo. Vai aprender também a ler o que o usuário selecionou (inclusive em montagem, onde o item vem embrulhado), a medir volume e massa, a ler a malha de triângulos de um corpo, e a lidar com a regra que mais derruba programas de CAD: **o objeto COM de uma face morre quando o modelo se regenera**. No fim você terá receitas completas para "listar os furos de um bloco", "descobrir a cor de cada face" e "pegar as faces que o usuário selecionou".

**Mapa local** — o pedaço da árvore de objetos que este capítulo cobre:

```mermaid
graph TD
  APP[Application] --> ASS[ActiveSelectSet]
  APP --> DOC[PartDocument]
  DOC --> SS[SelectSet]
  DOC --> FS[FaceStyles]
  DOC --> MS[Models]
  MS --> M[Model]
  M --> B[Body]
  M --> FT[Features]
  FT --> FEAT[feature.GetStyle / Faces]
  B --> FA[Faces q]
  B --> ED[Edges q]
  B --> SH[Shells]
  FA --> F[Face]
  F --> G[Geometry: Plane, Cylinder, Cone, Sphere, Torus, BSplineSurface]
  F --> ST[Style]
  F --> LP[Loops]
  LP --> L[Loop]
  L --> E[Edge]
  F --> E
  E --> EG[Geometry: Line, Circle, Ellipse, BSplineCurve]
  E --> V[Vertex]
  SS --> REF[Reference de montagem: Object / ImmediateParent]
```

---

### 7.1 Antes de tudo: dois helpers que o capítulo inteiro usa

Quase toda leitura de geometria devolve o resultado por **parâmetro de saída** (`[out]` ou `[in,out]`), não pelo retorno: `Face.GetRange`, `Vertex.GetPointData`, `Face.GetRGBAVals`... Isso é a armadilha nº 1 do Solid Edge em late binding (a teoria completa está no Capítulo 3; aqui só o necessário).

Dois fatos medidos:

- ✅ medido (SE 2023, `references/api-signatures.md`): com `Type.InvokeMember`, os argumentos de saída **só voltam preenchidos se você marcá-los como by-ref com um `ParameterModifier`**. Sem ele a chamada *não dá erro* e devolve zeros plausíveis (`0,0,0`). Os `[in,out]` precisam chegar **alocados** (`ref null` dá `E_INVALIDARG`).
- ✅ medido (SE 2026 + .NET 10, `references/com-rules.md`): com `dynamic` e `ref`/`out` o binder do C# faz o by-ref sozinho. É mais curto, mas só foi medido nessa combinação. O projeto AutoEDM (net472, SE 2023, dentro do processo do SE) usa `InvokeMember` + `ParameterModifier` na maior parte do código, e é o que este livro usa nas receitas: funciona nos dois mundos.

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

/// <summary>Helpers de COM do SE: unidades e parâmetros de saída.</summary>
public static class Se
{
    // A API inteira trabalha em METROS e RADIANOS. Converta só nas bordas.
    public static double Mm(double mm) => mm / 1000.0;       // entrada: mm -> m
    public static double ToMm(double m) => m * 1000.0;       // saída:   m -> mm
    public static double ToDeg(double rad) => rad * 180.0 / Math.PI;

    /// <summary>
    /// Chama um método COM com parâmetros de saída. Em 'args' vai um placeholder em cada
    /// posição; 'byRef' lista as posições que são [out]/[in,out]. Devolve o próprio 'args',
    /// já com os valores de volta nessas posições.
    /// </summary>
    public static object[] CallOut(object com, string method, object[] args, params int[] byRef)
    {
        var mod = new ParameterModifier(args.Length);
        foreach (int i in byRef) mod[i] = true;
        com.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, com, args,
            new[] { mod }, CultureInfo.InvariantCulture, null);
        return args;
    }

    /// <summary>SAFEARRAY(double) que volta como Array -> double[].</summary>
    public static double[] Doubles(object o)
    {
        if (o is double[] d) return d;
        if (o is Array a)
        {
            var r = new double[a.Length];
            int k = 0;
            foreach (object v in a) r[k++] = Convert.ToDouble(v, CultureInfo.InvariantCulture);
            return r;
        }
        return null;
    }

    /// <summary>
    /// Caixa envolvente (AABB) em mm de Face, Edge ou Body: método = "GetRange" ou
    /// "GetExactRange". Os dois cantos são [in,out] SAFEARRAY(double) de 3 posições, em METROS.
    /// </summary>
    public static bool TryRangeMm(object com, string method, out double[] minMm, out double[] maxMm)
    {
        minMm = maxMm = null;
        try
        {
            // new double[0] como placeholder é o que o AutoEDM usa há meses (FaceGeometry.cs):
            // com este runtime, double[3] pré-semeado já deu DISP_E_TYPEMISMATCH (Log 10/11).
            object[] args = { new double[0], new double[0] };
            Se.CallOut(com, method, args, 0, 1);
            double[] a = Doubles(args[0]), b = Doubles(args[1]);
            if (a == null || b == null || a.Length < 3 || b.Length < 3) return false;
            minMm = new[] { ToMm(a[0]), ToMm(a[1]), ToMm(a[2]) };
            maxMm = new[] { ToMm(b[0]), ToMm(b[1]), ToMm(b[2]) };
            return true;
        }
        catch (Exception) { return false; }
    }
}
```

Referência: [`FaceGeometry`](../src/AutoEDM.Core/Selection/FaceGeometry.cs) (`TryGetRangeMm`, `TryTwoPointOutMm`, `TryOneArrayOut`).

> Sobre o **placeholder** do `[in,out]`: o AutoEDM usa `new double[0]` em `GetRange` (e anota que `double[3]` pré-semeado deu `DISP_E_TYPEMISMATCH` em 2023), mas passa `new double[3]`/`new double[2]` em `GetCylinderData`, `GetParamRange` e `GetPointAtParam` com sucesso. As fontes não explicam a diferença. Se um placeholder der `DISP_E_TYPEMISMATCH`, troque pelo outro e registre qual funcionou na sua versão do SE.

⚠️ armadilha — sintoma: `GetRange` "funciona" e a face aparece na origem, com tamanho zero. Causa: `InvokeMember` sem `ParameterModifier`. Correção: `Se.CallOut` (ou `dynamic` com `ref`, ver `com-rules.md`). Se um getter "não popula", suspeite do `[out]` antes de qualquer outra coisa.

---

### 7.2 A topologia B-rep em um minuto

Um sólido do Solid Edge é um **B-rep** (*boundary representation*: o sólido é descrito pela sua fronteira). A fronteira tem uma hierarquia fixa:

![Topologia B-rep: Body, Shell, Face, Loop, Edge, Vertex](livro-api-se/img/cap07-topologia.svg)

*Uma caixa e a cadeia de objetos que a descreve. Em âmbar, uma face (a de cima); em vermelho, uma aresta e um vértice dela. O quadro "atalhos" mostra por onde você realmente chega a cada nível.*

| Nível | O que é | Como chegar | Selo |
|---|---|---|---|
| `Body` | o corpo inteiro (sólido, ou superfície) | `PartDocument.Models.Item(1).Body` | ✅ medido |
| `Shell` | uma casca fechada do corpo | `Body.Shells`, `Shell.Faces` | 📘 typelib |
| `Face` | um pedaço de superfície, com área | `Body.Faces[q]` (indexado!) | ✅ medido |
| `Loop` | um contorno fechado da face (o externo e um por furo) | `Face.Loops`; `Loop.IsOuterLoop`, `Loop.Edges` | 📘 typelib |
| `Edge` | a linha onde duas faces se encontram | `Body.Edges[q]`, `Face.Edges`, `Loop.Edges` | ✅ medido (`Face.Edges`) |
| `Vertex` | um ponto onde arestas se encontram | `Face.Vertices`, `Edge.StartVertex/EndVertex` | ✅ medido (`Face.Vertices`) |

Três coisas que o diagrama sozinho não mostra:

1. **`Body.Faces` é indexado por um enum, não é uma coleção "nua".** Escreva `body.Faces[1]` (1 = `igQueryAll`) e só então `.Count` e `.Item(k)`. `body.Faces.Count` lança erro ou vem vazio. A mesma regra vale para `Feature.Faces`. ✅ medido (SE 2023).
2. **`Edge` não tem propriedade `Faces`**: só o método `Edge.GetFaces(out n, out faces)` (ver 7.7). ✅ medido: "0 arestas abertas" ficou meses querendo dizer "não consegui ler".
3. **O objeto que você segura é um *proxy* temporário.** Veja a seção 7.9.

#### Entrando no corpo

```csharp
// app: dynamic, o SolidEdge.Application já conectado (Capítulo 2)
dynamic doc = app.ActiveDocument;                 // PartDocument: Type == 1
if ((int)doc.Models.Count == 0)                   // peça vazia ou sem sólido ainda
    throw new InvalidOperationException("A peça não tem corpo.");

dynamic model = doc.Models.Item(1);               // 1-based
dynamic body  = model.Body;                       // SolidEdgeGeometry.Body

dynamic faces = body.Faces[1];                    // igQueryAll = 1 (SE 2023)
int n = (int)faces.Count;
Console.WriteLine($"{n} faces");
```

⚠️ armadilha — sintoma: `Models.Item(1)` lança "índice" logo depois de uma protrusão "aceita". Causa: o SE aceitou o perfil mas nenhum sólido surgiu; `Models.Count` ficou em 0. Correção: sempre confira `Models.Count` antes de `Item(1)`. Em peça multicorpo, `Model.Name` é o mesmo para todos os corpos — não identifique corpos por ele (`references/api-signatures.md`).

---

### 7.3 Listando as faces de um corpo (primeira receita)

Antes de ler a forma, o mínimo: `ID`, `Area` e caixa. `Face.Area` vem em **m²** (a API é toda em metros): multiplique por `1e6` para mm².

```csharp
dynamic body = doc.Models.Item(1).Body;
dynamic faces = body.Faces[1];
int n = (int)faces.Count;

for (int i = 1; i <= n; i++)                      // coleções começam em 1
{
    dynamic f = faces.Item(i);
    int id = (int)f.ID;
    double areaMm2 = (double)f.Area * 1e6;        // m² -> mm²

    string box = "caixa ilegível";
    if (Se.TryRangeMm((object)f, "GetRange", out double[] lo, out double[] hi))
        box = $"X {lo[0]:0.###}..{hi[0]:0.###}  Y {lo[1]:0.###}..{hi[1]:0.###}  Z {lo[2]:0.###}..{hi[2]:0.###} mm";

    Console.WriteLine($"face {i,3}  ID {id,5}  {areaMm2,10:0.###} mm²  {box}");
}
```

**Confira o resultado:** num bloco liso você deve ver 6 faces; os lados opostos têm a mesma área; e a maior extensão em cada eixo bate com as dimensões que você modelou (em mm). Se todas as caixas saem `0..0`, volte à seção 7.1: faltou o `ParameterModifier`.

---

### 7.4 Qual é a forma da face? `Geometry` e os dois enums

Uma `Face` é topologia: diz *onde* e *quanto*, mas não *que superfície*. A superfície está em `Face.Geometry`, e o tipo dela em `Face.Geometry.Type`.

![Fluxo para descobrir o tipo de geometria de uma face](livro-api-se/img/cap07-tipo-geometria.svg)

*Siga a seta roxa: `face.Geometry.Type`. O ramo vermelho (`face.Type`) é a armadilha: sempre devolve `igFace`.*

⚠️ armadilha — sintoma: um teste `face.Type == igPlane` rejeita **todas** as faces e a mensagem de erro cita "tipo 167551075". Causa: 167551075 é `igFace`; `.Type` de um objeto topológico responde "sou uma face" (e `Edge.Type` responde sempre `igEdge`). Correção: `face.Geometry.Type` e `edge.Geometry.Type`. ✅ medido em campo (2026-09-04).

Existem **dois enums diferentes** em jogo, e confundi-los faz o teste não casar com nada, sem erro:

| Para quê | Enum | Valores |
|---|---|---|
| **Indexar** `Body.Faces[...]`, `Feature.Faces[...]`, `Edges[...]` | `FeatureTopologyQueryTypeConstants` | números pequenos: `igQueryAll=1`, `igQueryPlane=6`, `igQueryCone=7`, `igQueryTorus=8`, `igQuerySphere=9`, `igQueryCylinder=10` (também `igQueryRoundable=2`, `igQueryStraight=3`, `igQueryEllipse=4`, `igQuerySpline=5`) |
| **Ler** o `.Type` de qualquer objeto | `GNTTypePropertyConstants` | números "mágicos": topologia `igBody=167551091`, `igFace=167551075`, `igEdge=167551093`, `igVertex=167551101`; superfícies `igPlane=-1909484335`, `igCylinder=-114972029`, `igCone=-114972031`, `igSphere=-114972027`, `igTorus=-114972025`, `igBSplineSurface=1465959633`; curvas `igLine=167551109`, `igCircle=167551105`, `igEllipse=167551107`, `igBSplineCurve=167551103` |

Então `body.Faces[10]` devolve os cilindros, mas o `Geometry.Type` de um cilindro lê `-114972029`, nunca `10`. Os valores acima são os da SE 2023 (typelib `SolidEdgeGeometry`, conferidos em `docs/api/SolidEdgeGeometry.md`); em outra versão **releia o enum** em vez de copiar o número (o valor de `igCylinder` é negativo como `int32`, e `igFeatureOK` nem cabe em `int`).

```csharp
public enum Shape { Plane, Cylinder, Cone, Sphere, Torus, BSpline, Other }

// GNTTypePropertyConstants (SE 2023): números "mágicos", não índices de Faces[q]
const int igPlane = -1909484335, igCylinder = -114972029, igCone = -114972031,
          igSphere = -114972027, igTorus = -114972025, igBSplineSurface = 1465959633;

static Shape ShapeOf(object face)
{
    try
    {
        dynamic geo = ((dynamic)face).Geometry;   // Plane, Cylinder, Cone...
        switch ((int)geo.Type)
        {
            case igPlane:          return Shape.Plane;
            case igCylinder:       return Shape.Cylinder;
            case igCone:           return Shape.Cone;
            case igSphere:         return Shape.Sphere;
            case igTorus:          return Shape.Torus;
            case igBSplineSurface: return Shape.BSpline;
            default:               return Shape.Other;   // igMesh etc.
        }
    }
    catch (Exception) { return Shape.Other; }     // faces curvas às vezes recusam GetRange etc.
}
```

Para só *filtrar* por forma, não precisa nem ler o tipo: `body.Faces[6]` já devolve só os planos e `body.Faces[10]` só os cilindros.

#### Lendo os números da superfície

Quando você já tem o objeto de geometria, **pegue o número exato dele** em vez de deduzi-lo de uma caixa. Uma caixa envolvente mede a *corda* de um cilindro parcial e mente sobre o diâmetro; o raio nunca mente.

| Geometria | Propriedades (sem `[out]`) | Métodos (têm `[out]`) | Selo |
|---|---|---|---|
| `Plane` | — | `GetPlaneData(raiz, normal)`, `GetNormalVector(normal)`, `GetRootPoint` | ✅ em uso no AutoEDM |
| `Cylinder` | `Radius` | `GetCylinderData(base, eixo, raio)`, `GetAxisVector`, `GetBasePoint` | ✅ `Radius` medido |
| `Cone` | `Radius`, `HalfAngle`, `Expanding` | `GetConeData(base, eixo, raio, meioÂngulo, expandindo)` | 📘 (em uso no AutoEDM) |
| `Sphere` | `Radius` | `GetSphereData(centro, raio)`, `GetCenterPoint` | 📘 typelib |
| `Torus` | `MajorRadius`, `MinorRadius` | `GetTorusData(...)`, `GetCenterPoint`, `GetAxisVector` | ✅ medido |

**Prefira a propriedade ao método sempre que os dois dão o mesmo número.** `GetCylinderData` devolve o raio por um `[out]` *escalar*, justamente o tipo que o late binding não popula de forma confiável; uma propriedade não tem marshaling de saída para dar errado. Medido na SE 2023 (2026-09-11): 4 de 4 faces curvas de uma cavidade real lidas pelas propriedades, zero falhas.

**Receita: listar os cilindros (furos e pinos) de um corpo.**

```csharp
public sealed class CylinderInfo
{
    public int FaceId; public double DiameterMm; public double[] AxisPoint; public double[] AxisDir;
    public bool FullTurn;     // dá a volta inteira: furo ou pino, não um canto fresado
}

static List<CylinderInfo> ListCylinders(dynamic body)
{
    var result = new List<CylinderInfo>();
    dynamic cyls = body.Faces[10];                // igQueryCylinder: só os cilindros
    int n = (int)cyls.Count;
    for (int i = 1; i <= n; i++)
    {
        dynamic f = cyls.Item(i);
        dynamic geo = f.Geometry;
        var info = new CylinderInfo { FaceId = (int)f.ID };

        info.DiameterMm = 2.0 * Se.ToMm((double)geo.Radius);        // propriedade, não [out] escalar

        // base e eixo: 3 saídas, a 3ª (raio) a gente ignora e lê pela propriedade
        object[] a = { new double[3], new double[3], 0.0 };
        Se.CallOut((object)geo, "GetCylinderData", a, 0, 1, 2);
        double[] bp = Se.Doubles(a[0]), ax = Se.Doubles(a[1]);
        info.AxisPoint = new[] { Se.ToMm(bp[0]), Se.ToMm(bp[1]), Se.ToMm(bp[2]) };   // mm
        info.AxisDir = ax;                                           // vetor adimensional: NÃO converter

        // GetParamRange: parâmetros da superfície, NÃO comprimentos. Num cilindro, um dos
        // dois componentes é um ÂNGULO em radianos. NÃO passe por Se.ToMm.
        object[] p = { new double[2], new double[2] };
        Se.CallOut((object)f, "GetParamRange", p, 0, 1);
        double[] lo = Se.Doubles(p[0]), hi = Se.Doubles(p[1]);
        // qual componente é o ângulo não está documentado: teste os dois
        bool Wraps(int k) => Math.Abs((hi[k] - lo[k]) - 2.0 * Math.PI) < 1e-3;
        info.FullTurn = Wraps(0) || Wraps(1);

        result.Add(info);
    }
    return result;
}
```

Confira: um bloco com um furo passante Ø8 deve devolver 1 cilindro com `DiameterMm ≈ 8` e `FullTurn == true` (o furo dá a volta inteira). Esse `GetParamRange` é o que impede o erro clássico de chamar de "pino fundo demais para fresar" um furo comum. A origem desta lógica está em [`FaceGeometry.TryTwoArrayOut`](../src/AutoEDM.Core/Selection/FaceGeometry.cs) e no teste de revolução de [`TurnedProfileReader`](../src/AutoEDM.Core/Drawing/TurnedProfileReader.cs).

**Furo ou pino?** Pergunte à *face*, não à caixa do corpo. ✅ medido (SE 2023, 2026-09-21): no meio do `GetParamRange`, leia `Face.GetPointAtParam` e `Face.GetNormal` (`(1, {u,v}, saída)`, mesma forma by-ref), calcule o cosseno entre a normal e o vetor radial (do eixo ao ponto): **> 0 = a normal aponta para fora do eixo = pino; < 0 = furo** (a normal de um B-rep sólido sai do material). A regra "raio comparado ao alcance do corpo" chamou de furo um eixo Ø22 que tinha um flange maior abaixo.

**Arestas: círculo, elipse e a armadilha do raio de canto.** `Edge.Geometry.Type` de um arredondamento de canto de perfil pode vir `igEllipse` (167551107), não `igCircle`. `Ellipse` **não** tem `Radius`, e o `MinorMajorRatio` vem `0.9999`, não `1`. Um `switch` que só trata `igCircle` transforma todo raio em polilinha, sem erro. Meça de verdade: pegue extremidades **mais** pontos interiores (`GetPointAtParam` em ¼, ½, ¾ de `GetParamExtents`) e exija a mesma distância ao centro (`references/api-signatures.md`).

---

### 7.5 Caixas, áreas, pontos e normais

#### `GetRange` x `GetExactRange`

Os dois devolvem a caixa envolvente nos mesmos moldes (dois `[in,out]` de 3 doubles, em metros), mas **não são intercambiáveis**:

| | Quando usar | Por quê |
|---|---|---|
| `GetRange` | agrupar por proximidade, dimensionar bruto, folga | em aresta/superfície B-spline a caixa vem **inflada** (medido: ±0,005 mm por lado numa BlueSurf); erra só para o lado seguro |
| `GetExactRange` | decidir se algo é plano, horizontal, degenerado; qualquer comparação com tolerância fina | caixa justa; medido Δ = 0,00000 mm na mesma aresta em que `GetRange` deu 0,01 mm |

Em reta e arco os dois coincidem — por isso o erro só aparece no dia em que um perfil vira spline. ✅ medido (SE 2026, `references/api-signatures.md`).

```csharp
// uma aresta circular completa: a caixa é DEGENERADA ao longo da normal do círculo
if (Se.TryRangeMm((object)edge, "GetExactRange", out double[] lo, out double[] hi))
{
    double[] ext = { hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2] };
    // eixo = a direção de extensão ~0; centro = ponto médio; diâmetro = qualquer das outras duas
}
```

#### A rede de segurança do corpo

Um laço que soma a caixa de cada face e **pula as que falharam** pode ficar curto sem avisar: uma face curva (a calota de um nariz arredondado) lançou `DISP_E_UNKNOWNNAME` em `GetRange` **e** `GetExactRange` e nem tinha `Vertices`. A soma subestimou o topo em 0,2 mm. Correção: leia também a caixa do **corpo** (`Body.GetRange`/`GetExactRange`, mesma forma) e use-a só para **expandir**, nunca para encolher.

```csharp
static bool TryBodyBoxMm(object body, out double[] lo, out double[] hi)
    => Se.TryRangeMm(body, "GetExactRange", out lo, out hi)
    || Se.TryRangeMm(body, "GetRange", out lo, out hi);
```

#### Vértices como plano B

Se `GetRange` não popular, monte a caixa pelos vértices. `Vertex.GetPointData([in,out] Point)` — um vetor de 3 doubles em metros, **no sistema da peça**:

```csharp
dynamic verts = face.Vertices;                    // ✅ medido
int nv = (int)verts.Count;
for (int i = 1; i <= nv; i++)
{
    dynamic v = verts.Item(i);
    object p = new double[3];                     // [in,out]: tem que chegar ALOCADO
    v.GetPointData(ref p);                        // dynamic + ref (medido no SE 2026 / .NET 10)
    double[] pt = (double[])p;                    // ex.: { -0.03, -0.02, 0 } num bloco 60 x 40
}
```

Medido num bloco 60 × 40: `{-0.03,-0.02,0}` e `{0.03,-0.02,0}`, coerentes com as dimensões. Se o objeto **não for uma Face** (um corpo ou aresta que veio de uma seleção), `GetRange` lança `DISP_E_UNKNOWNNAME (0x80020006)` e `.Vertices` nem existe: proteja a leitura e pule.

#### Ponto e normal sobre a face

`Face.GetPointAtParam(NumParams, [out] Params, [out] Points)` e `Face.GetNormal(NumParams, [out] Params, [out] Normals)` trabalham em coordenadas de **superfície** `(u, v)`. O truque é pegar o meio do `GetParamRange`:

```csharp
// ponto e normal no MEIO da face (usado em produção em TurnedProfileReader.cs)
object[] pr = { new double[2], new double[2] };
Se.CallOut((object)face, "GetParamRange", pr, 0, 1);
double[] mn = Se.Doubles(pr[0]), mx = Se.Doubles(pr[1]);

double[] uv = { (mn[0] + mx[0]) / 2, (mn[1] + mx[1]) / 2 };
object[] pt = { 1, (double[])uv.Clone(), new double[3] };
Se.CallOut((object)face, "GetPointAtParam", pt, 1, 2);
double[] pointM = Se.Doubles(pt[2]);              // metros, sistema da peça

object[] nr = { 1, (double[])uv.Clone(), new double[3] };
Se.CallOut((object)face, "GetNormal", nr, 1, 2);
double[] normal = Se.Doubles(nr[2]);              // adimensional
```

Selo: ✅ em uso no AutoEDM, e ✅ medido o sentido da normal em face cilíndrica (sai do material num sólido). Em face plana, a normal de `Plane.GetNormalVector` é a da *superfície*; se a face estiver invertida em relação a ela (`Face.IsParamReversed`), a normal "para fora do material" pode ser a oposta. **Não verificado** neste livro: confirme com `Face.GetNormal` num bloco conhecido antes de apostar no sinal.

---

### 7.6 Navegando pela topologia: loops, arestas e vizinhas

A navegação "para baixo" (face → arestas) é fácil. A "para cima" (aresta → faces) tem uma pegadinha.

```csharp
// as arestas de uma face, contorno por contorno
dynamic loops = face.Loops;                       // 📘 typelib
int nl = (int)loops.Count;
for (int i = 1; i <= nl; i++)
{
    dynamic loop = loops.Item(i);
    bool outer = (bool)loop.IsOuterLoop;          // o contorno externo; os outros são furos/ilhas
    dynamic edges = loop.Edges;
    Console.WriteLine($"loop {i}: {(outer ? "externo" : "interno")}, {(int)edges.Count} aresta(s)");
}
```

`Face.Edges`/`Face.Vertices` também existem direto (usados em produção). `Loop.IsOuterLoop`, `Loop.Edges` e `Face.Loops` são 📘: existem na typelib, não foram exercitados em campo aqui.

#### De uma aresta às faces: `Edge.GetFaces`

`Edge` **não tem** `Faces`; só `GetFaces([out] NumFaces, [out] Faces)`, e o `[out] Faces` é um `SAFEARRAY(IDispatch)`. O placeholder tem que ser **um array tipado do interop** (`Face[]`), nunca `object[]` ou `null` (`DISP_E_TYPEMISMATCH`). ✅ medido (SE 2023, 2026-09-21).

```csharp
// Referencie o interop SÓ para o array tipado (o resto continua late-bound):
//   NuGet "Interop.SolidEdge" -> namespace SolidEdgeGeometry
static int FaceCountOfEdge(object edge)
{
    try
    {
        object[] args = { 0, new SolidEdgeGeometry.Face[0] };       // placeholder tipado
        Se.CallOut(edge, "GetFaces", args, 0, 1);
        // O contador é um [out] ESCALAR (não popula bem em late binding):
        // o tamanho do array é a fonte da verdade.
        var arr = args[1] as Array;
        return arr?.Length ?? Convert.ToInt32(args[0]);
    }
    catch (Exception) { return -1; }              // -1 = "não consegui ler", NUNCA "zero"
}
```

Uso clássico: numa **superfície** (não um sólido), aresta com 1 face é **aberta** (laminar); com 2, costurada. Devolver `-1` em vez de `0` na falha evita o bug de meses em que "0 arestas abertas" significava "não consegui ler".

---

### 7.7 Cor e estilo de face

O Solid Edge guarda a cor de uma face em **três lugares** (o comando "pintar" da interface, por padrão, pinta a *feature*, não a face). Para saber a cor de uma face você precisa tentar os três, nesta ordem:

| Prioridade | Onde | Como ler |
|---|---|---|
| 1 | Pintura **por face** | `face.Style` → `DiffuseRed/Green/Blue` (0..1). `face.Style` é **`null`** se a pintura não for um override da face |
| 2 | Pintura **por feature** (a mais comum!) | **não** aparece na face. `feature.GetStyle()` dá um `Style` com os mesmos `Diffuse*`; as faces da feature vêm de `feature.Faces[1]`; case por `Face.ID` |
| 3 | Cor **efetiva do corpo** | `Face.GetRGBAVals([out] R,G,B,A)`, 0..1 — é a cor-base do corpo, **não** a pintura da feature |

✅ medido (SE 2023, validado ponta a ponta). `Face.ID` casa entre `Body.Faces` e `Feature.Faces`, então a receita é: monte um mapa `Face.ID → cor` varrendo todas as features, depois consulte cada face do corpo.

```csharp
using System.Drawing;                             // Color (net472 / net8.0-windows)

static Color ToColor(double r, double g, double b)      // Diffuse vem em 0..1
    => Color.FromArgb((int)Math.Round(r * 255), (int)Math.Round(g * 255), (int)Math.Round(b * 255));

static bool TryStyleColor(object style, out Color c)
{
    c = default;
    if (style == null) return false;
    try
    {
        dynamic s = style;
        c = ToColor(Convert.ToDouble(s.DiffuseRed), Convert.ToDouble(s.DiffuseGreen),
                    Convert.ToDouble(s.DiffuseBlue));
        return true;
    }
    catch (Exception) { return false; }
}

// 2) mapa Face.ID -> cor das features
static Dictionary<int, Color> FeatureColorMap(dynamic partDoc)
{
    var map = new Dictionary<int, Color>();
    int nm = (int)partDoc.Models.Count;
    for (int m = 1; m <= nm; m++)
    {
        dynamic feats = partDoc.Models.Item(m).Features;
        int nf = (int)feats.Count;
        for (int i = 1; i <= nf; i++)
        {
            try
            {
                dynamic feat = feats.Item(i);
                if (!TryStyleColor((object)feat.GetStyle(), out Color c)) continue;
                dynamic ffaces = feat.Faces[1];            // indexado, como Body.Faces[1]
                int k = (int)ffaces.Count;
                for (int j = 1; j <= k; j++) map[(int)ffaces.Item(j).ID] = c;
            }
            catch (Exception) { /* feature sem estilo/faces: segue */ }
        }
    }
    return map;
}

// 3) cor efetiva do corpo: 4 saídas double, todas by-ref
static bool TryBodyColor(object face, out Color c)
{
    c = default;
    try
    {
        object[] a = { 0.0, 0.0, 0.0, 0.0 };
        Se.CallOut(face, "GetRGBAVals", a, 0, 1, 2, 3);
        c = ToColor((double)a[0], (double)a[1], (double)a[2]);
        return true;
    }
    catch (Exception) { return false; }
}

// a ordem de prioridade: por face -> por feature -> corpo
static bool TryFaceColor(dynamic face, Dictionary<int, Color> byFeature, out Color c, out string source)
{
    object style = null;
    try { style = face.Style; } catch (Exception) { }
    if (TryStyleColor(style, out c)) { source = "face.Style"; return true; }

    if (byFeature.TryGetValue((int)face.ID, out c)) { source = "feature.GetStyle"; return true; }

    if (TryBodyColor((object)face, out c)) { source = "GetRGBAVals"; return true; }
    source = null; return false;
}
```

Referência: [`FaceStyleColorReader`](../src/AutoEDM.Core/Selection/FaceStyleColorReader.cs) e [`FaceSelector.BuildFeatureColorMap`](../src/AutoEDM.Core/Selection/FaceSelector.cs). O AutoEDM só aplica a cor da feature sobre a do corpo quando a leitura direta falhou ou veio de `GetRGBAVals`.

**Confira:** pinte uma face à mão na interface (comando de pintura) e rode a receita: a `source` impressa diz em qual dos três lugares a cor estava. Pinte a *feature* inteira e veja `source == "feature.GetStyle"`.

⚠️ armadilha — sintoma: `GetRGBAVals` devolve sempre a cor do corpo, "ignorando" a pintura que você vê na tela. Causa: pintura por feature é camada de exibição e não aparece na face. Correção: o mapa de features acima. (`Occurrence.GetFaceStyle2` recebe um `bool`, não uma face: não serve aqui.)

#### Pintar uma face

```csharp
static dynamic EnsureStyle(dynamic doc, string name, double r, double g, double b)
{
    dynamic style;
    try { style = doc.FaceStyles.Item(name); }                 // inexistente => 0x80040B50
    catch (Exception) { style = doc.FaceStyles.Add(name, ""); } // (nome, pai)
    style.DiffuseRed = (float)r; style.DiffuseGreen = (float)g; style.DiffuseBlue = (float)b;   // float 0..1
    return style;
}

// UMA chamada por corpo: faces de corpos diferentes numa chamada só dão E_FAIL
static void Paint(dynamic body, dynamic style, params object[] faces)
{
    var typed = new SolidEdgeGeometry.Face[faces.Length];       // array TIPADO (SAFEARRAY(IDispatch))
    for (int i = 0; i < faces.Length; i++) typed[i] = (SolidEdgeGeometry.Face)faces[i];
    object[] args = { typed.Length, typed, (object)style };
    Se.CallOut((object)body, "SetFacesStyle", args, 1);
}
// confira: string back = (string)face.Style.StyleName;
```

Pontos medidos (SE 2023, 2026-09-21): o nome do estilo é `StyleName` (não existe `Name`: `RuntimeBinderException 0x80131500`); escrever direto em `face.Style.Diffuse*` quando `face.Style` é `null` **falha em silêncio**; o que *cria* o override é `Body.SetFacesStyle`. A cor sobrevive a um `FaceOffsets.AddEx` posterior. `Face.Style` volta `null` numa face virgem, antes de qualquer `put`.

#### A API fala a língua da instalação

Nomes de estilo de face são **traduzidos** (`localization.md`, SE 2026 pt-BR). `FaceStyles.Item("Blue")` dá `0x80040B50` sem dizer que o problema é o idioma; num SE em português o estilo é `"Azul"`. Os primeiros seis estilos de `PartDocument.FaceStyles` (60 no total) são `Preto, Preto (claro), Preto (fraco), Azul, Normal, Plano Ref`. O jeito robusto é escolher **pela cor**, que não se traduz:

```csharp
// FaceStyle.WireframeColorRed/Green/Blue são float 0..1 (propriedades, sem [out])
static dynamic StyleByColor(dynamic doc, float r, float g, float b, float tol = 0.2f)
{
    dynamic best = null; float bestD = float.MaxValue;
    int n = (int)doc.FaceStyles.Count;
    for (int i = 1; i <= n; i++)
    {
        dynamic s = doc.FaceStyles.Item(i);
        try
        {
            float d = Math.Abs(Convert.ToSingle(s.WireframeColorRed) - r)
                    + Math.Abs(Convert.ToSingle(s.WireframeColorGreen) - g)
                    + Math.Abs(Convert.ToSingle(s.WireframeColorBlue) - b);
            if (d < bestD && d <= tol * 3) { bestD = d; best = s; }
        }
        catch (Exception) { }
    }
    return best;
}
```

Valores OLE: algumas propriedades de cor do SE (não os `Diffuse*`) vêm como `OLE_COLOR` empacotado `0x00BBGGRR` (azul no byte alto, o contrário do ARGB do GDI+). O AutoEDM converte em [`OleColor`](../src/AutoEDM.Core/Selection/OleColor.cs): `r = v & 0xFF; g = (v >> 8) & 0xFF; b = (v >> 16) & 0xFF`.

---

### 7.8 O proxy da face morre (e como renascer)

![Ciclo de vida de um proxy de face](livro-api-se/img/cap07-proxy-morre.svg)

*Quatro tempos: ler, alterar o modelo, o proxy velho falha, reler pelo ID.*

O objeto `Face` que você segura é um **proxy COM** apontando para uma entidade interna do modelo. Quando o modelo se regenera (você adicionou uma feature, desfez, apagou, criou uma relação de montagem), o proxy fica **morto**: `GetRange`, `Vertices`, `CreateReference` passam a dar `E_FAIL`, e às vezes `RPC_E_DISCONNECTED`. Não é um erro de lógica seu; é o ciclo de vida do objeto. ✅ medido repetidas vezes.

Regras:

- **Guarde identidade, nunca o objeto**, entre duas operações que mudam o modelo: `Face.ID` e `Edge.ID`.
- `Face.ID` é estável **dentro da sessão** e sobrevive a um corte seguido de desfazer (mesmos IDs achados duas vezes seguidas). **Não** sobrevive a uma reconstrução: as mesmas duas faces R0,277 mm vieram com IDs 253/218 antes de uma edição e 636/550 depois. Para sobreviver a edições o caminho é `Face.GetReferenceKey` (📘 typelib; **não exercitado** aqui).
- **Reencontre** a face imediatamente antes de usá-la.

```csharp
/// <summary>Procura uma face pelo ID no corpo ATUAL. Null se sumiu.</summary>
static dynamic FindFaceById(dynamic body, int id)
{
    try { return body.GetFaceByFaceID(id); }       // 📘 em uso no AutoEDM (RelationInferrer), mais rápido
    catch (Exception) { /* cai para a varredura */ }

    dynamic faces = body.Faces[1];
    int n = (int)faces.Count;
    for (int i = 1; i <= n; i++)
    {
        dynamic f = faces.Item(i);
        if ((int)f.ID == id) return f;
    }
    return null;
}

// padrão de uso:
int holeFaceId = (int)holeFace.ID;                 // 1. guarde o NÚMERO
/* ... aqui você adiciona features, desfaz, etc. ... */
dynamic freshBody = app.ActiveDocument.Models.Item(1).Body;   // 2. pegue o corpo de novo
dynamic again = FindFaceById(freshBody, holeFaceId);          // 3. releia
if (again == null) { /* a face deixou de existir: decida o que fazer */ }
```

Dois reflexos de segurança que nasceram de dor:

- Depois de uma feature, **o documento** também pode estar desconectado (`RPC_E_DISCONNECTED`, `0x80010114`). O `Application` nunca desconecta: reobtenha o documento por `app.ActiveDocument` a cada operação em vez de guardá-lo (`references/errors.md`).
- Se `Body.Faces` der `E_FAIL` **antes** de você escrever qualquer coisa (visto numa peça editada no contexto da montagem), trate como "**desconhecido**", não como "zero faces". Código que concluiu "a feature falhou" por uma contagem `-1` apagou o perfil pai de um corte que estava certo.

Lembrete de desempenho: reler a face leva 10–15 ms numa peça leve e cerca de 740 ms com 64 features; releia por ID (`GetFaceByFaceID`) quando puder.

---

### 7.9 `SelectSet`: o que o usuário selecionou

O usuário clica numa face e você precisa dela. `SelectSet` é uma coleção (base 1) com `Count`, `Item(i)`, `Add`, `Remove`, `RemoveAll`. Existe em `PartDocument.SelectSet`, `AssemblyDocument.SelectSet` e `Application.ActiveSelectSet`.

O difícil é que **`Item(i)` devolve um `IDispatch` genérico**: pode ser uma face, uma aresta, um corpo, uma `Reference` (em montagem)... Você precisa descobrir o que veio e chegar ao objeto da peça.

![Da SelectSet à face da peça](livro-api-se/img/cap07-selectset.svg)

*Decida pelo tipo do item. Em montagem a face vem embrulhada num `Reference`: `.Object` é a face (coordenadas da peça) e `.ImmediateParent` é a ocorrência dona.*

Fatos:

- ✅ medido (SE 2023, log 101106, 2026-07-21): numa montagem, `SelectSet.Item(i)` de uma face de ocorrência devolve um objeto **embrulho** (`Reference`, da typelib `SolidEdgeFramework`), com `.Object` (a `Face` de verdade: `Area`, `Body`, `Edges`, `GetRange`, `Vertices`), `.ImmediateParent` (a `Occurrence` dona: `Name`, `OccurrenceDocument`, `PartFileName`, `GetTransform`), `.GetMatrix`, `.GetOccurrencesInPath`, `.Style` e `.Type`. Sem desembrulhar, **toda leitura de geometria falha** (`DISP_E_UNKNOWNNAME`) mesmo com `SelectSet.Count` correto.
- Numa peça aberta sozinha, o item já é a face crua.
- O `Type` de um `Reference` é `igReference = -768828720` (enum `ObjectType`, 📘 typelib); o de uma face é `igFace = 167551075` (`GNTTypePropertyConstants`). Como a leitura de `.Type` não foi medida em todos os caminhos, a receita abaixo decide **por comportamento** (tem `.Object`? lê `GetRange`?), como o AutoEDM, e usa o `.Type` só como apoio.
- Um item da seleção que **não é Face** (corpo, aresta, superfície) faz `GetRange` lançar `DISP_E_UNKNOWNNAME` e `.Vertices` não existir. Pule-o e conte.
- Ao montar um array tipado `Face[]` a partir da seleção, faça o *cast* **item a item e tolerante**: converter um `__ComObject` que não é Face lança `E_NOINTERFACE (0x80004002)`; ignore e registre quantos pulou.

```csharp
public sealed class PickedFace
{
    public object Face;          // a Face crua (coordenadas da PEÇA)
    public object Occurrence;    // a Occurrence dona; null se a face veio crua (peça aberta)
    public string OccurrenceName;
}

// leitura de propriedade sem parâmetros, sem lançar
static object Prop(object com, string name)
{
    if (com == null) return null;
    try { return com.GetType().InvokeMember(name, BindingFlags.GetProperty, null, com, null); }
    catch (Exception) { return null; }
}

static bool LooksLikeFace(object o)
{
    if (o == null) return false;
    if (Se.TryRangeMm(o, "GetRange", out _, out _)) return true;      // leu a caixa: é face
    if (Prop(o, "Object") != null) return false;                       // é o embrulho, não a face
    return Prop(o, "Area") != null && Prop(o, "Body") != null;         // face curva sem caixa
}

public static List<PickedFace> ReadSelectedFaces(dynamic doc, out int skipped)
{
    var result = new List<PickedFace>();
    skipped = 0;
    dynamic ss = doc.SelectSet;                    // peça ou montagem
    int n = (int)ss.Count;
    for (int i = 1; i <= n; i++)
    {
        object item = ss.Item(i);
        if (item == null) { skipped++; continue; }

        object face = item, owner = null;
        if (!LooksLikeFace(face))                  // em montagem: desembrulhe
        {
            owner = Prop(item, "ImmediateParent");
            face  = Prop(item, "Object");
        }
        if (!LooksLikeFace(face)) { skipped++; continue; }              // corpo, aresta...

        // a "dona" só vale se for mesmo uma ocorrência (tem OccurrenceDocument)
        if (owner != null && Prop(owner, "OccurrenceDocument") == null) owner = null;
        result.Add(new PickedFace
        {
            Face = face, Occurrence = owner,
            OccurrenceName = Prop(owner, "Name") as string
        });
    }
    return result;
}
```

**Confira:** selecione 3 faces numa peça, rode, e `result.Count == 3` com `skipped == 0`. Selecione um corpo inteiro: ele deve cair em `skipped`. Numa montagem, `OccurrenceName` vem como `arquivo.par:1` e `Face` responde `GetRange` (em coordenadas **da peça**; para levar à montagem, ver Capítulo 8).

Este é o desenho de `ElectrodeBuilder.ReadSelectedFaces`/`TryUnwrapFace` ([`ElectrodeBuilder.cs`](../src/AutoEDM.Core/Electrode/ElectrodeBuilder.cs)). Observação histórica: lá as propriedades são lidas por `InvokeMember` (não `dynamic`) porque, num dia de depuração, a leitura por `dynamic` ainda reportava "nenhuma face selecionada" enquanto o espião mostrava `.Object` como uma Face genuína; o motivo exato nunca foi isolado.

#### Montando uma seleção

```csharp
dynamic ss = doc.SelectSet;
ss.RemoveAll();                                    // limpa
ss.Add(face);                                      // marca a face na tela (Face crua, peça aberta)
// ... e para ler de volta: ss.Item(k).ID está no MESMO espaço de ids do Face.ID
```

✅ medido (SE 2026): `ActiveSelectSet.Add(face)` marca a face do resultado; os `Face.ID` lidos de volta da seleção estão no mesmo espaço de ids de `Body.Faces`. Marcar uma face de *ocorrência* na montagem passa por um `Reference` (`AssemblyDocument.CreateReference(occ, face)`, Capítulo 8): o AutoEDM usa esse `Reference` para realçar a face sob o cursor, mas a gravação de uma `Reference` dentro de `SelectSet.Add` **não foi medida aqui**.

---

### 7.10 Medir: volume, área e propriedades físicas

O mais barato: propriedades simples.

```csharp
dynamic body = doc.Models.Item(1).Body;
double volMm3 = (double)body.Volume * 1e9;        // Body.Volume vem em m³ -> mm³ (x1e9)
double areaMm2 = (double)face.Area * 1e6;         // Face.Area vem em m²  -> mm² (x1e6)
```

✅ medido: `Body.Volume` casou com `L·W·T − Σ πD²/4·T` com erro de 0,1 mm³ numa chapa de molde real. É o jeito de **conferir uma feature**: meça o volume antes e depois e compare com a conta (um furo de Ø8 passante numa chapa de 20 mm tira π·4²·20 ≈ 1005 mm³).

Massa, centro de gravidade e momentos exigem `Model.ComputePhysicalPropertiesWithSpecifiedDensity`. É um método com **13 parâmetros**, todos de saída (exceto densidade e precisão), e o marshaling é exigente: ✅ medido (SE 2023), os escalares têm de ser `double`/`int` tipados (um `object` dá "Could not convert argument 10") e os arrays têm de chegar **alocados e com o tamanho exato** (`object` dá "Could not convert argument 7").

```csharp
// massa em kg; densidade em kg/m³ (aço ~7850)
static void Physical(dynamic model, double densityKgM3, double accuracy)
{
    double volume = 0, area = 0, mass = 0, relAcc = 0;
    int status = 0;
    var cog = new double[3];                       // centro de gravidade (m)
    var cov = new double[3];                       // centro de volume (m)
    var globalMoments = new double[6];
    var principalMoments = new double[3];
    var principalAxes = new double[9];
    var radiiGyration = new double[3];

    model.ComputePhysicalPropertiesWithSpecifiedDensity(
        densityKgM3, accuracy,
        ref volume, ref area, ref mass,
        ref cog, ref cov, ref globalMoments, ref principalMoments, ref principalAxes,
        ref radiiGyration, ref relAcc, ref status);

    Console.WriteLine($"V = {volume * 1e9:0.##} mm3  A = {area * 1e6:0.##} mm2  m = {mass:0.####} kg");
    Console.WriteLine($"CG = ({Se.ToMm(cog[0]):0.##}, {Se.ToMm(cog[1]):0.##}, {Se.ToMm(cog[2]):0.##}) mm  status = {status}");
}
```

Confira: `mass ≈ volume(m³) × densidade`. O valor de `accuracy` aceito e o significado de `status` **não foram registrados** nas fontes: teste com um valor entre 0 e 1 e leia `relAcc` de volta. `Body.ComputePhysicalProperties` tem a mesma forma de 13 parâmetros (📘). A massa é gravada em kg e `part.Save()` a mantém.

---

### 7.11 Malha e facetas (só o essencial)

Para renderizar, exportar STL ou fazer engenharia reversa você precisa dos **triângulos** do corpo. `Body.GetFacetData` tesselar na hora (funciona num **sólido B-rep comum** e num corpo de facetas) e devolve:

```
Body.GetFacetData(Tolerance, [out] FacetCount, [out] Points,
                  [opt][out] Normals, [opt][out] TextureCoords,
                  [opt][out] StyleIDs, [opt][out] FaceIDs, [opt] bHonourPrefs)
```

Medido (SE 2026, peça B-rep de 20 faces): com `dynamic`, um `out object` falha com "Could not convert argument 0" (o último argumento, porque o SAFEARRAY tipado recusa um `VARIANT`). O que funciona é `InvokeMember` + `ParameterModifier` + placeholders **vazios e tipados**:

```csharp
// tolerância em METROS: 0.00005 = 0,05 mm (corda da malha)
object[] args = { 0.00005, 0, new double[0], new double[0], new double[0], new int[0], new int[0] };
//                tol      n  Points         Normals       TextureCoords   StyleIDs     FaceIDs
Se.CallOut((object)body, "GetFacetData", args, 1, 2, 3, 4, 5, 6);

double[] pts = Se.Doubles(args[2]);                // sopa de triângulos
int[] faceIds = args[6] as int[];                  // um por faceta
int facets = pts.Length / 9;                       // IGNORE args[1]: é [out] escalar, não popula bem
Console.WriteLine($"{facets} facetas");

// facetas -> pontos: 3 vértices x 3 doubles por faceta, SEM índice, vértices repetidos
for (int t = 0; t < facets; t++)
{
    double[] a = { pts[t * 9],     pts[t * 9 + 1], pts[t * 9 + 2] };   // metros, sistema da PEÇA
    double[] b = { pts[t * 9 + 3], pts[t * 9 + 4], pts[t * 9 + 5] };
    double[] c = { pts[t * 9 + 6], pts[t * 9 + 7], pts[t * 9 + 8] };
    // área do triângulo = 0.5 * |(b-a) x (c-a)|
}
```

O que sustenta isso:

- ✅ medido: 4.168 facetas → 37.512 doubles = 12.504 pontos, exatamente 3×; 20 mil facetas em 0,2 s.
- **Metros**, no sistema da peça. Para levar para a montagem, aplique a pose da ocorrência (Capítulo 8).
- Peça **`Normals` e `FaceIDs`** também: são de graça, e **`FaceIDs` são exatamente `Face.ID`** (conferido: nas 20 faces, a caixa de `GetRange` bateu com a dos triângulos que levam aquele id, erro < 0,5 mm). Num B-rep tesselado isso é a segmentação por face já entregue.
- Se as saídas opcionais falharem, caia para a forma só com `Points` e **registre qual rota rodou** — perder `FaceIDs` em silêncio pareceria um defeito do seu algoritmo de segmentação.
- `Body.Faces` é **inacessível num corpo de facetas** (malha importada): não há faces `igMesh` para enumerar. `Model.IsFacetBody` (📘) diz se é o caso. Para malha pura existem `MeshSurface.GetTriangleData/GetTrianglePoints/GetTriangleNormals` (📘 typelib); o Solid Edge **lê** malha e a reconstrói, mas **não** a entende (nenhum ajuste de plano/cilindro por COM). Detalhes e a engenharia reversa completa estão em `references/mesh-reverse.md`.

---

### 7.12 O que pode dar errado — tabela de bolso

| Sintoma | Causa provável | Correção |
|---|---|---|
| Todas as caixas `0,0,0` | `InvokeMember` sem `ParameterModifier` | `Se.CallOut` / `dynamic` com `ref` (7.1) |
| `body.Faces.Count` lança | `Faces` é indexado por enum | `body.Faces[1].Count` (7.2) |
| `face.Type == igPlane` nunca verdadeiro | `face.Type` é sempre `igFace` | `face.Geometry.Type` (7.4) |
| Filtro por tipo "casa nada" | índice de `Faces[q]` x `.Type` são enums diferentes | 7.4, tabela dos dois enums |
| `DISP_E_UNKNOWNNAME` em `GetRange` | o objeto não é uma `Face` (seleção) | desembrulhe `.Object`, pule não-faces (7.9) |
| `E_FAIL` ao reusar uma face | proxy morto após regeneração | guardar `Face.ID` e reler (7.8) |
| `DISP_E_TYPEMISMATCH` em `Edge.GetFaces` | placeholder `object[]` | `Face[0]` tipado (7.6) |
| Raio de canto vira polilinha | `igEllipse`, não `igCircle` | medir amostras no arco (7.4) |
| "Furo" comum chamado de pino fundo | só olhou diâmetro/profundidade | `GetParamRange` ≈ 2π (7.4) |
| `FaceStyles.Item("Blue")` → `0x80040B50` | nome de estilo traduzido | achar por cor (7.7) |

---

### Resumo

- O B-rep é `Body → Shell → Face → Loop → Edge → Vertex`; você entra por `PartDocument.Models.Item(1).Body` e chega às faces por `Body.Faces[1]` (indexado por enum, base 1).
- `Face.Type` é sempre `igFace`; a forma está em `Face.Geometry.Type`. Há **dois enums**: o índice de `Faces[q]` (números pequenos) e o `Type` (números "mágicos", alguns negativos).
- Todo número de geometria vem em metros/radianos/m²/m³: converta só nas bordas. Prefira **propriedades** (`Radius`, `Area`, `Volume`) a métodos com `[out]` escalar.
- Parâmetros `[out]`/`[in,out]` em `InvokeMember` exigem `ParameterModifier`; arrays de objetos COM exigem placeholders **tipados**.
- `GetRange` pode vir inflada em B-spline; `GetExactRange` é a justa. Some a caixa do corpo à das faces para não subestimar.
- A cor de uma face mora em três lugares (face, feature, corpo); nomes de estilo são traduzidos, então ache por cor.
- **O proxy de uma face morre** quando o modelo regenera: guarde `Face.ID`, releia antes de usar.
- `SelectSet.Item(i)` é genérico: em montagem a face vem embrulhada em `Reference` (`.Object` = face da peça, `.ImmediateParent` = ocorrência); nunca presuma o tipo.

### Exercícios

1. **Inventário de um bloco.** Modele (Capítulo 5/6) um bloco com um furo passante e um raio de canto. Rode a receita 7.3 e anote `Count`, as áreas e as caixas. Que faces têm a mesma área? A soma das 6 áreas planas mais a do furo bate com o que você calcula à mão?
2. **Tipos de face.** Para cada face do bloco, imprima `ShapeOf(face)` e compare com a contagem que `Body.Faces[6]` e `Body.Faces[10]` devolvem. Depois imprima `face.Type` e comprove que é sempre 167551075.
3. **Furo ou pino.** Com `ListCylinders`, ache o diâmetro e `FullTurn` do furo. Acrescente o teste do cosseno (normal x radial, 7.4) e confirme o sinal num furo e num pino que você modelar. Observe o que acontece com `FullTurn` num meio-cilindro (raio de canto).
4. **A face que morre.** Guarde o `ID` de uma face, adicione um arredondamento (Capítulo 6), tente `GetRange` no proxy velho (deve falhar) e depois reencontre a face com `FindFaceById`. Os IDs mudaram?
5. **Seleção.** Selecione 3 faces e 1 corpo na peça e rode `ReadSelectedFaces`; depois abra uma montagem, selecione uma face de uma ocorrência e compare o que `item.Object` e `item.ImmediateParent` respondem. Quais leituras de geometria só funcionam depois de desembrulhar?

## Capítulo 8 — Montagens

**Neste capítulo** você vai aprender a navegar numa montagem (`AssemblyDocument`, ocorrências e subconjuntos), inserir peças, **posicioná-las** com origem, ângulos ou a matriz 4×4 completa, levar coordenadas da peça para a montagem, criar **relações 3D que realmente governam** (e como saber que governam), reordenar a árvore no PathFinder, e entender o que é real e o que foi **refutado** sobre "editar a peça no contexto" e sobre a cópia entre peças (Inter-Part Copy). Termina com um truque que lê os vínculos de centenas de montagens sem abrir o Solid Edge: o Revision Manager.

Quase tudo aqui reaproveita o Capítulo 7: a seleção em montagem chega como `Reference`, as faces são lidas na peça e o proxy de face morre quando a montagem regenera.

**Mapa local:**

```mermaid
graph TD
  APP[Application] --> DOCS[Documents]
  DOCS --> ASM[AssemblyDocument]
  ASM --> OCCS[Occurrences]
  OCCS --> OCC[Occurrence]
  OCC --> OD[OccurrenceDocument]
  OD --> PART[PartDocument: Models, Body, Faces]
  OD --> SUBASM[AssemblyDocument de um subconjunto: tem .Occurrences]
  OCC --> XF[GetTransform / PutTransform / GetMatrix / PutMatrix / PutOrigin]
  OCC --> ST[Status]
  ASM --> R3[Relations3d]
  R3 --> RELS[Ground, Planar, Axial]
  ASM --> CR[CreateReference occ, entity]
  CR --> REF[Reference]
  ASM --> SS[SelectSet]
  SS --> REF
  OCCS --> RO[ReorderOccurrence]
```

---

### 8.1 O documento de montagem e as ocorrências

Uma **montagem** (`.asm`) não contém geometria: contém **ocorrências**. Uma `Occurrence` é "esta peça (ou subconjunto), neste lugar". A mesma peça pode ocorrer N vezes; cada ocorrência tem seu nome e sua posição. A geometria continua na peça: `Occurrence.OccurrenceDocument` é o `PartDocument` (ou `AssemblyDocument`, se for subconjunto) do arquivo referenciado.

Fatos medidos:

- ✅ O tipo do documento ativo é `Document.Type`: **3 = montagem** (`.asm`), 1 = peça. ProgID para criar: `"SolidEdge.AssemblyDocument"`.
- ✅ `AssemblyDocument.Occurrences` é base 1. O nome vem como `arquivo.par:1` (o `:1` é o número da instância) e **não é traduzido**: vem do nome do arquivo.
- ✅ `Occurrence.OccurrenceDocument` é a **peça** e **não** tem `.Occurrences` (tentar dá `RuntimeBinderException`: foi um bug real). Só o `OccurrenceDocument` de um **subconjunto** é uma montagem e tem `.Occurrences`.
- ✅ Componentes carregados só por uma montagem **não** estão em `Application.Documents`; `Documents.Open(caminho)` os acrescenta. Por isso, achar um componente em `app.Documents` antes de abri-lo significa que o **usuário** o abriu numa janela (e `Dirty` pode ser trabalho dele).
- Existem também `Occurrence.PartFileName`, `Occurrence.OccurrenceFileName` (usada pelo AutoEDM), `Occurrence.Subassembly` (bool, usada em produção para pular subconjuntos), `Occurrence.SubOccurrences` e `Occurrence.TopLevelDocument` (📘 typelib).

#### Receita: listar a árvore (com subconjuntos)

```csharp
using System;
using System.IO;

// asm: dynamic, um AssemblyDocument (app.ActiveDocument com Type == 3)
static void Walk(dynamic asm, string indent)
{
    dynamic occs = asm.Occurrences;
    int n = (int)occs.Count;
    for (int i = 1; i <= n; i++)                         // base 1
    {
        dynamic o = occs.Item(i);

        string name = "?";    try { name = (string)o.Name; } catch (Exception) { }
        string file = "";     try { file = Path.GetFileName((string)o.OccurrenceFileName); } catch (Exception) { }
        bool isSub = false;   try { isSub = (bool)o.Subassembly; } catch (Exception) { }
        int status = 0;       try { status = (int)o.Status; } catch (Exception) { }

        Console.WriteLine($"{indent}{i,3}. {name,-28} {file,-28} Status={status}{(isSub ? "  [SUBCONJUNTO]" : "")}");

        if (isSub)
        {
            // o documento de um subconjunto é uma AssemblyDocument: dele sai .Occurrences
            try { Walk(o.OccurrenceDocument, indent + "      "); }
            catch (Exception ex) { Console.WriteLine($"{indent}      (não consegui abrir: {ex.GetBaseException().Message})"); }
        }
    }
}

// uso
dynamic asm = app.ActiveDocument;
if ((int)asm.Type != 3) throw new InvalidOperationException("O documento ativo não é uma montagem.");
Walk(asm, "");
```

**Confira:** a contagem e os nomes batem com o PathFinder do Solid Edge, na mesma ordem (a ordem da coleção é a ordem do PathFinder, ver 8.7). Cada `Status` deve ser um dos valores de `OccurrenceStatusConstants`:

| valor | nome | significado |
|---|---|---|
| 1 | `seOccurrenceStatusWellDefined` | totalmente restrita |
| 2 | `seOccurrenceStatusFixed` | **aterrada** (fixa) |
| 4 | `seOccurrenceStatusUnderDefined` | livre em algum grau |
| 32776 | `seOccurrenceStatusOverDefined` | restrições demais, em conflito |
| 32784 | `seOccurrenceStatusNotConsistent` | |
| 32800 | `seOccurrenceStatusNotChanged` | |
| 32832 | `seOccurrenceStatusNonAlgebraic` | |
| 32896 | `seOccurrenceStatusUnknown` | |

(valores conferidos no índice da typelib e em `references/assembly-relations.md`.)

---

### 8.2 Inserindo uma peça: `AddByFilename` ATERRA

```csharp
dynamic asm = app.Documents.Add("SolidEdge.AssemblyDocument");
dynamic occ = asm.Occurrences.AddByFilename(@"C:\trabalho\bloco.par");   // o 2º parâmetro (UseSimplifiedPart) é opcional
Console.WriteLine($"Relations3d.Count = {(int)asm.Relations3d.Count}, Status = {(int)occ.Status}");
```

Resultado medido (SE 2026, duas vezes, e 18 inserções num caso real): a contagem de `Relations3d` vira **1** depois da primeira inserção e **2** depois da segunda. Cada uma é uma `GroundRelation3d` e a ocorrência passa a reportar `Status = 2` (Fixed). Esta é a **armadilha nº 1 das relações** (ver 8.6): quem foi inserido por `AddByFilename` já nasce preso no espaço.

Outras formas de inserir que existem na typelib (📘, só a contagem de parâmetros foi conferida): `Occurrences.AddWithTransform` (7 parâmetros) e `Occurrences.AddWithMatrix` (2). E uma que o AutoEDM usa: **`Occurrences.AddByTemplate(caminhoDaPeçaNova, templatePar)`** — o **1º argumento é o caminho do arquivo NOVO**, o 2º o template. ✅ medido (logs 21/22): cria uma peça nova *dentro* da montagem. ⚠️ armadilha: passar só o template como único argumento insere o próprio arquivo de template (somente leitura) como ocorrência. O template padrão de peça vem de `Application.GetDefaultTemplatePath(1)` (1 = `igPartDocument`).

---

### 8.3 Onde a peça está: `GetTransform`, `PutTransform`, `PutOrigin` e a matriz

![Pose de uma ocorrência: coordenadas da peça para as da montagem](livro-api-se/img/cap08-matriz.svg)

*A pose leva um ponto das coordenadas da peça (laranja) para as da montagem (verde). São 16 doubles, em metros; a translação pode estar em dois lugares diferentes do array, e a typelib não diz qual.*

O Solid Edge oferece **duas** formas de ler/escrever a posição de uma ocorrência. Entenda a diferença antes de escolher.

| | Tem | Não diz | Quando usar |
|---|---|---|---|
| `GetTransform(x,y,z, ax,ay,az)` / `PutTransform(...)` | origem (m) + 3 ângulos (rad) | **em que ordem** os ângulos se compõem (Rz·Ry·Rx? intrínseco?) | peça só girada em Z, ou só posicionada |
| `PutOrigin(x,y,z)` / `GetOrigin` | só a translação (m) | — | deslocar sem girar |
| `GetMatrix(m)` / `PutMatrix(m, Replace)` | **a pose completa já composta**, 16 doubles (m) | qual **arrumação** do array (ver abaixo) | qualquer caso com **inclinação em X/Y** |

#### Lendo a origem e os ângulos

Os 6 parâmetros de `GetTransform` são `[out]`: sem marcá-los by-ref você lê `0,0,0,0,0,0` e conclui "na origem, sem rotação" sem nenhum erro (isso causou um erro de ~23 mm numa posição de eletrodo até ser corrigido). **Ângulos em radianos** — ✅ medido: depois de uma relação planar, `angles 0, -0, 1.5707963267948966` (exatamente π/2).

```csharp
// Se.CallOut: o helper do Capítulo 7 (ParameterModifier by-ref nas posições [out])
static (double x, double y, double z, double ax, double ay, double az) GetPlacementM(object occ)
{
    object[] a = { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 };
    Se.CallOut(occ, "GetTransform", a, 0, 1, 2, 3, 4, 5);
    return (Convert.ToDouble(a[0]), Convert.ToDouble(a[1]), Convert.ToDouble(a[2]),
            Convert.ToDouble(a[3]), Convert.ToDouble(a[4]), Convert.ToDouble(a[5]));
}
```

(Com `dynamic` e `out double`, sem `ParameterModifier`, também funciona — medido no SE 2026/.NET 10: `occ.GetTransform(out double x, out double y, out double z, out double ax, out double ay, out double az)`.)

**Confira com um teste decisivo:** numa peça que está na origem, "0,0,0 certo" e "0,0,0 por falha" são indistinguíveis. Mova antes: `occ.PutOrigin(Se.Mm(50), Se.Mm(30), Se.Mm(10))` e releia; tem que voltar `0.05, 0.03, 0.01`.

#### Escrevendo

```csharp
// só translação (metros!). Funciona numa ocorrência ATERRADA: o aterramento impede o *solver*
// de mover a peça, não impede você.
occ.PutOrigin(Se.Mm(50), Se.Mm(30), Se.Mm(10));

// translação + rotação. Os ângulos em radianos; a rotação é em torno da origem da ocorrência
occ.PutTransform(Se.Mm(50), Se.Mm(30), Se.Mm(10), 0.0, 0.0, Math.PI / 2);
```

✅ medido: `PutOrigin(0.050, 0.030, 0.010)` numa peça aterrada devolve exatamente esses valores em `GetTransform`. `PutTransform` com os ângulos lidos por `GetTransform` faz rotação e translação sem edição no contexto.

⚠️ armadilha — sintoma: `Occurrence.Move(dx, dy, dz)` chamado do PowerShell 5.1 em late binding dá `E_FAIL`. Correção: `PutTransform`. Como a rotação é em torno da origem da ocorrência, para centrar uma peça: gire primeiro, releia `GetRangeBox` (📘, 2 parâmetros) e só então translade a origem pelo deslocamento do centro da caixa.

#### A pose completa: `GetMatrix` / `PutMatrix`

`GetTransform` entrega 3 ângulos sem dizer a ordem de composição. Errar a ordem **só aparece quando dois eixos giram ao mesmo tempo** — exatamente o caso da peça inclinada — e falha em silêncio (você obtém a transposta: a peça deitada para o outro lado). Caso real: uma cavidade a Y = −90° onde 3 de 5 eletrodos "pareciam certos" por coincidência aritmética (job MD-14972). `GetMatrix` entrega a rotação já composta, e `PutMatrix(m, true)` a escreve de volta sem converter para ângulos.

Regras ✅ medidas (SE 2023, `references/api-signatures.md`):

- O array é `[in,out]`: **pré-aloque `new double[16]`**, marque by-ref, e **aceite que um array novo possa voltar** no argumento (algumas chamadas substituem em vez de preencher). Ler 16 zeros como matriz válida é a armadilha.
- `PutMatrix(Matrix, Replace)`: use **`Replace: true`**. Com `false` a matriz seria *composta* com a posição atual e a rotação aplicada duas vezes.
- Unidades: metros.
- **O layout do array NÃO é documentado.** A translação pode estar nos índices **12, 13, 14** (vetor-linha, `p' = p·M`) ou **3, 7, 11** (vetor-coluna, `p' = M·p`); escolher errado transpõe a rotação. O AutoEDM **detecta em tempo de execução**, comparando os dois trios com a origem lida por `GetTransform` (caminho já validado). Em montagens reais, o layout encontrado foi o dos índices 12–14, e uma rotação de 90° escrita nesse layout pousou exata (desvio 0 mm na caixa).

```csharp
using System.Globalization;
using System.Reflection;

/// <summary>Pose de uma ocorrência: p_montagem = R · p_peça + t. Tudo em METROS.</summary>
public sealed class Pose
{
    public readonly double[] R = new double[9];    // linha*3 + coluna
    public readonly double[] T = new double[3];    // metros
    public bool TranslationLast;                   // layout em que o SE devolveu o array
    public string Evidence;

    public static Pose FromMatrix(double[] m, double[] knownOriginM)
    {
        double[] last = { m[12], m[13], m[14] }, col = { m[3], m[7], m[11] };
        var p = new Pose();
        if (knownOriginM != null)
        {
            double dLast = Dist(last, knownOriginM), dCol = Dist(col, knownOriginM);
            p.TranslationLast = dLast <= dCol;                         // empate => assume Last
            p.Evidence = p.TranslationLast
                ? $"translação em [12,13,14] bate com GetTransform (erro {dLast:0.000000} m contra {dCol:0.000000} m)"
                : $"translação em [3,7,11] bate com GetTransform (erro {dCol:0.000000} m contra {dLast:0.000000} m)";
        }
        else { p.TranslationLast = true; p.Evidence = "SEM gabarito: layout [12,13,14] ASSUMIDO"; }

        if (p.TranslationLast)      // vetor-linha: a rotação (p' = R·p) é a TRANSPOSTA do bloco 3x3
        {
            Array.Copy(new[] { m[0], m[4], m[8], m[1], m[5], m[9], m[2], m[6], m[10] }, p.R, 9);
            Array.Copy(last, p.T, 3);
        }
        else                        // vetor-coluna: o bloco 3x3 já está na nossa convenção
        {
            Array.Copy(new[] { m[0], m[1], m[2], m[4], m[5], m[6], m[8], m[9], m[10] }, p.R, 9);
            Array.Copy(col, p.T, 3);
        }
        return p;
    }

    /// <summary>De volta aos 16 doubles, NO MESMO layout em que foi lida.</summary>
    public double[] ToMatrix()
    {
        var m = new double[16]; m[15] = 1.0;
        if (TranslationLast)
        {
            m[0] = R[0]; m[4] = R[1]; m[8]  = R[2];
            m[1] = R[3]; m[5] = R[4]; m[9]  = R[5];
            m[2] = R[6]; m[6] = R[7]; m[10] = R[8];
            m[12] = T[0]; m[13] = T[1]; m[14] = T[2];
        }
        else
        {
            m[0] = R[0]; m[1] = R[1]; m[2]  = R[2];
            m[4] = R[3]; m[5] = R[4]; m[6]  = R[5];
            m[8] = R[6]; m[9] = R[7]; m[10] = R[8];
            m[3] = T[0]; m[7] = T[1]; m[11] = T[2];
        }
        return m;
    }

    /// <summary>Ponto da PEÇA -> MONTAGEM (metros).</summary>
    public double[] Apply(double x, double y, double z) => new[]
    {
        R[0]*x + R[1]*y + R[2]*z + T[0],
        R[3]*x + R[4]*y + R[5]*z + T[1],
        R[6]*x + R[7]*y + R[8]*z + T[2]
    };

    /// <summary>Ponto da MONTAGEM -> PEÇA (a rotação é ortonormal: a inversa é a transposta).</summary>
    public double[] ApplyInverse(double x, double y, double z)
    {
        double dx = x - T[0], dy = y - T[1], dz = z - T[2];
        return new[]
        {
            R[0]*dx + R[3]*dy + R[6]*dz,
            R[1]*dx + R[4]*dy + R[7]*dz,
            R[2]*dx + R[5]*dy + R[8]*dz
        };
    }

    static double Dist(double[] a, double[] b)
        => Math.Sqrt((a[0]-b[0])*(a[0]-b[0]) + (a[1]-b[1])*(a[1]-b[1]) + (a[2]-b[2])*(a[2]-b[2]));

    /// <summary>Lê a pose de uma ocorrência. Null (e motivo) se a leitura falhar.</summary>
    public static Pose TryRead(object occ, out string why)
    {
        why = null;
        try
        {
            // gabarito: a origem de GetTransform (validada)
            object[] t6 = { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 };
            Se.CallOut(occ, "GetTransform", t6, 0, 1, 2, 3, 4, 5);
            double[] origin = { Convert.ToDouble(t6[0]), Convert.ToDouble(t6[1]), Convert.ToDouble(t6[2]) };

            var buf = new double[16];                            // [in,out]: alocado
            object[] args = { buf };
            Se.CallOut(occ, "GetMatrix", args, 0);
            double[] read = (args[0] as double[]) ?? buf;        // pode voltar um array NOVO
            if (read.Length < 16) { why = $"vieram {read.Length} valores, esperados 16"; return null; }
            bool allZero = true;
            foreach (double v in read) if (Math.Abs(v) > 1e-12) { allZero = false; break; }
            if (allZero) { why = "matriz toda zero: leitura descartada"; return null; }

            return FromMatrix(read, origin);
        }
        catch (Exception ex) { why = ex.GetBaseException().Message; return null; }
    }

    /// <summary>Escreve a pose (Replace = true: SUBSTITUI, não compõe). PutMatrix só tem [in]: sem modificador.</summary>
    public static void Put(object occ, Pose pose)
    {
        object[] args = { pose.ToMatrix(), true };
        occ.GetType().InvokeMember("PutMatrix", BindingFlags.InvokeMethod, null, occ, args,
            null, CultureInfo.InvariantCulture, null);
    }
}
```

⚠️ **Limite da detecção.** Se a origem da ocorrência é (0,0,0), os dois trios de índices valem zero e o teste **empata** — o código assume o layout `[12,13,14]` e diz que assumiu. Para ocorrências na origem e **giradas**, isso é uma aposta: o que está medido é que `PutMatrix(m, true)` com uma rotação de 90° escrita nesse layout pousou exata numa montagem criada por código. **Teste você mesmo**: mova a peça para `(50, 30, 10)` mm com `PutOrigin`, leia `GetMatrix` e veja em quais índices aparecem `0.05, 0.03, 0.01`.

**Referência real:** [`OccurrenceTransform`](../src/AutoEDM.Core/Assembly/OccurrenceTransform.cs) (esta mesma lógica, mais composição e `SeenFrom`) e [`AssemblyContext.TryGetPose`](../src/AutoEDM.Core/Assembly/AssemblyContext.cs).

#### Levando uma caixa da peça para a montagem

`Face.GetRange` devolve a caixa **no espaço da peça**. Para comparar peças diferentes (ou achar onde a face está na montagem) leve os 8 cantos pela pose e refaça a caixa. É exata se a rotação for múltipla de 90°, e **conservadora (maior)** nos demais casos:

```csharp
static void BoxToAssemblyMm(Pose pose, double[] minMm, double[] maxMm,
                            out double[] outMin, out double[] outMax)
{
    outMin = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
    outMax = new[] { double.MinValue, double.MinValue, double.MinValue };
    for (int c = 0; c < 8; c++)                                   // 8 cantos
    {
        double x = Se.Mm((c & 1) == 0 ? minMm[0] : maxMm[0]);     // mm -> m
        double y = Se.Mm((c & 2) == 0 ? minMm[1] : maxMm[1]);
        double z = Se.Mm((c & 4) == 0 ? minMm[2] : maxMm[2]);
        double[] p = pose.Apply(x, y, z);                         // metros, montagem
        for (int k = 0; k < 3; k++)
        {
            outMin[k] = Math.Min(outMin[k], Se.ToMm(p[k]));
            outMax[k] = Math.Max(outMax[k], Se.ToMm(p[k]));
        }
    }
}
```

⚠️ armadilha (caso real, MD-15335): juntar caixas de faces de **peças diferentes** em coordenadas locais de cada uma e aplicar a pose só da primeira deslocou um eletrodo em 12 mm. E: **não some a coordenada Z local ao Z da montagem** (`occZ + baseZ`) quando a ocorrência pode estar inclinada: só vale enquanto os dois eixos Z são paralelos, e ainda assim pode devolver um número plausível por coincidência. Transforme o ponto pela matriz.

---

### 8.4 A seleção em montagem: `Reference` e `CreateReference`

Já vimos no Capítulo 7 (7.9) que uma face escolhida numa montagem chega como `Reference`: `.Object` é a **face da peça** (coordenadas da peça, `GetRange` funciona) e `.ImmediateParent` é a **`Occurrence` dona**. Dois detalhes que o Capítulo 7 não deu:

- ✅ `Reference.GetMatrix([in,out] double[16])` existe, mas **falhou** quando chamada do pywin32. Pelo caminho que funciona: pegue a ocorrência (`ImmediateParent`) e leia a pose dela (`Pose.TryRead`) ou o `GetTransform`.
- O sumário de uma medição de 2026-11-06 (pywin32) diz usar `.Parent` para a ocorrência e `.Object` para a face; o código C# do AutoEDM (log 101106) usa `.ImmediateParent`, e a nota diz que ele é "mais confiável que casar por nome de documento". As duas propriedades existem na typelib (`Reference.Parent`, dispid 5; `Reference.ImmediateParent`, dispid 7). Use `ImmediateParent` e confira com `Name`/`OccurrenceDocument`, como a receita 7.9 faz.

O caminho inverso, da face da peça para uma `Reference` em montagem, é **`AssemblyDocument.CreateReference(Occurrence, Entity)`**, que devolve um `Reference` (da typelib `SolidEdgeFramework`, não `SolidEdgeAssembly`). É a matéria-prima das relações 3D (8.5). Regras:

- A entidade tem que vir do documento **dessa** ocorrência **nesta sessão**.
- ✅ A face tem que estar **fresca** (ver 7.8): depois que a montagem regenera, `CreateReference(occ, faceVelha)` dá `E_FAIL`. Reler uma face leva 10–15 ms numa peça leve.

```csharp
// face FRESCA de uma ocorrência, por ID (FindFaceById: receita 7.8)
static dynamic FreshFace(dynamic occ, int faceId)
    => FindFaceById(occ.OccurrenceDocument.Models.Item(1).Body, faceId);

dynamic faceNow = FreshFace(occ, savedId);
dynamic reference = asm.CreateReference(occ, faceNow);     // use AGORA
```

---

### 8.5 Relações 3D que realmente governam

Uma **relação** diz "esta face encosta naquela", "este eixo coincide com aquele". Criar uma é fácil e **enganosamente silenciosa**: num caso de campo, uma montagem de porta-molde com 45 relações e 18 ocorrências reportou `Status = 1` em tudo e **não governava nada**. Isso acontece porque `Relation3dStatusConstants` só tem dois valores (`0 Unsolved`, `1 Solved`): `Solved` não distingue "resolvida e governando" de "resolvida e inerte".

![As 5 armadilhas das relações 3D](livro-api-se/img/cap08-armadilhas.svg)

*As cinco armadilhas, cada uma com sintoma, causa e correção. A faixa verde no pé resume as três verificações.*

#### Assinaturas (typelib, SE 2023/2026)

```
Relations3d.AddPlanar([in] Plane1, [in] Plane2, [in] NormalsAligned: bool,
                      [in] ConstrainingPoint1: SAFEARRAY(double)*, [in] ConstrainingPoint2) -> PlanarRelation3d
Relations3d.AddAxial([in] Axis1, [in] Axis2, [in] NormalsAligned) -> AxialRelation3d
Relations3d.AddGround([in] Occurrence) -> IDispatch
AssemblyDocument.CreateReference([in] Occurrence, [in] Entity) -> IDispatch (Reference)
```

`AddPlanar` tem **5 parâmetros e nenhum opcional**: não existe a forma sem os pontos. Em C# os dois pontos entram como `ref` — passe uma **variável**, nunca um literal. Há ainda `AddPoint`, `AddAngular`, `AddTangent`, `AddCenterPlane`, `AddRigidSet`, `AddAxialWithParallelOffset`... (📘, só a existência e o nº de parâmetros foram conferidos).

#### Armadilha 1 — `AddByFilename` aterra (✅ medido)

Uma relação entre duas ocorrências **ambas aterradas** volta com `DetailedStatus = 4` (`BetweenFixed`): "funcionou" e é **inerte**. Antes de relacionar, liberte o lado que deve mover. Mantenha uma peça aterrada como **datum**.

```csharp
// anda de TRÁS PARA FRENTE: Delete() reindexa a coleção
static bool RemoveGround(dynamic asm, string occurrenceName)
{
    for (int i = (int)asm.Relations3d.Count; i >= 1; i--)
    {
        dynamic r = asm.Relations3d.Item(i);
        string owner;
        try { owner = (string)r.Occurrence.Name; }     // há relações cuja Occurrence dá E_FAIL
        catch (Exception) { continue; }                // e Delete() no item errado é destrutivo
        if (owner != occurrenceName) continue;
        r.Delete();
        return true;
    }
    return false;
}

static void RestoreGround(dynamic asm, object occ) => asm.Relations3d.AddGround(occ);
```

O `try/catch` não é enfeite. Os nomes de ocorrência (`arquivo.par:1`) não são traduzidos.

#### Armadilha 2 — a flag `NormalsAligned` (⚠️ DISPUTADA)

Um campo de 45 relações disse que a flag **lê ao contrário**: contato face-a-face (normais externas opostas) = `true`; rente (coplanares, mesmo sentido) = `false`, e que com o valor "intuitivo" o solver virou uma placa e um pino-guia 180°. Uma linha antiga de `references/api-signatures.md` diz o oposto (`True = Align / False = Mate`). **As duas não podem estar certas.** O reteste de 2026-10-17 **não decidiu**: usou faces *perpendiculares* de um bloco, então o resultado de 90° estava geometricamente certo e não havia expectativa de "contato x rente" para comparar.

Para decidir você mesmo: teste com **duas faces paralelas** e resultado esperado conhecido, lendo `GetTransform` antes e depois. Até lá, trate a observação de campo como hipótese de trabalho e **verifique empiricamente**. Há um jeito de tornar a ambiguidade inofensiva, o **oráculo de posição preservada**: quando a montagem já está na posição certa (importada de outro CAD), uma relação correta é **aquela que resolve e não move nada**. Em vez de escolher a flag, meça:

```
fotografe a pose (GetMatrix) de toda ocorrência que PODE mover
para flag em [true, false]:
    antes = Relations3d.Count
    rel = AddPlanar(...)                  // pode lançar
    se rel == null: apague o que passou de 'antes' (armadilha 4); próxima flag
    se DetailedStatus == Solved e occ.Status != OverDefined e nada se moveu:
        FIQUE com ela e REGISTRE qual flag funcionou
    senão: rel.Delete(); apague o que passou de 'antes'
se as duas movem a peça: descarte a relação e devolva o aterramento
```

Três detalhes: **meça rotação, não só origem** (um giro de 180° de uma placa simétrica quase não mexe a origem e é exatamente o estrago de uma flag errada); só as ocorrências **desaterradas** podem mover (leia só elas a cada tentativa: cada leitura é uma ida e volta COM); e **releia as faces por `Face.ID`** antes de cada `CreateReference` (armadilha 5). Implementação real: [`RelationInferrer`](../src/AutoEDM.Core/Import/RelationInferrer.cs). A execução ao vivo desse oráculo está *pendente*; o que está confirmado é o método, não uma medição. E a flag é legível de volta: `PlanarRelation3d.NormalsAligned` é propriedade de leitura/escrita (📘).

#### Armadilha 3 — `ConstrainingPoint1/2` (⚠️ CORRIGIDA)

A alegação de campo era "passar `(0,0,0)` em todas as relações deixa as placas `OverDefined` (`Status = 32776`) e as relações `DetailedStatus = 5` (`Unsatisfied`)". Medido em 2026-10-17 com **uma** relação planar entre dois blocos: com `(0,0,0)` **e** com vértices reais, `DetailedStatus = 1` e `occ2.Status = 4` (UnderDefined), idênticos. A frase "(0,0,0) faz a relação falhar" **não vale em geral**. Isso não refuta o campo, o *condiciona*: sobre-definição é fenômeno do **conjunto**, aparece quando várias relações disputam os mesmos graus de liberdade, e é aí que um ponto sem sentido deixa o solver escolher a solução errada. Reproduzir exige um caso com várias relações, **ainda não feito**.

Prática: passe um **vértice real da face** (custa quase nada e remove uma variável); **não** o centro da caixa (pode cair dentro de um furo). Os pontos vêm de `Vertex.GetPointData` — em coordenadas da **peça** — e ✅ o AutoEDM os leva para a montagem com a pose da ocorrência antes de passá-los (isso **não** foi exercitado em teste independente; a verificação de movimento pega o caso de estar errado):

```csharp
// um vértice real da face, levado ao espaço da montagem (metros)
static object AnchorPointM(dynamic occ, dynamic face, Pose pose)
{
    dynamic v = face.Vertices.Item(1);
    object p = new double[3];                      // [in,out]: alocado (ref null => E_INVALIDARG)
    v.GetPointData(ref p);
    double[] pt = (double[])p;                     // PEÇA, metros
    return pose.Apply(pt[0], pt[1], pt[2]);        // MONTAGEM, metros (double[3] como object)
}
```

#### Armadilha 4 — uma chamada que falha pode deixar lixo (observação de campo)

`AddPlanar` com uma `RefPlane`/`AsmRefPlane` devolveu `E_INVALIDARG` e **ainda criou** uma `PlanarRelation3d` oculta cujo `Occurrence1` lia `E_FAIL`; duas delas super-restringiram uma placa em silêncio. Depois de **qualquer** chamada de relação que falhe, liste `Relations3d` e apague o que você não quis criar:

```csharp
// apaga tudo o que passou de 'countBefore' (varredura de órfãos)
static int DeleteAbove(dynamic asm, int countBefore)
{
    int removed = 0;
    for (int i = (int)asm.Relations3d.Count; i > countBefore; i--)
    {
        try { asm.Relations3d.Item(i).Delete(); removed++; }
        catch (Exception) { break; }
    }
    return removed;
}
```

#### Armadilha 5 — faces velhas (✅ a prática foi validada)

Depois que a montagem regenera (uma relação criada, fechar e reabrir), `CreateReference(occ, faceVelha)` dá `E_FAIL` e `face.Vertices` também. Releia a face **imediatamente antes** de cada relação (8.4). Num reteste, reler antes de cada tentativa funcionou todas as vezes; a falha da face velha em si não foi provocada de propósito, então o modo de falha continua de campo.

#### Receita completa: relação planar com as três verificações

```csharp
public sealed class RelOutcome
{
    public bool Ok; public string Why;
    public long Detailed;        // Relation3dDetailedStatusConstants
    public long OccStatus;       // OccurrenceStatusConstants
    public double MovedMm;       // quanto a peça móvel se deslocou/girou (equivalente em mm)
}

static RelOutcome AddPlanarChecked(dynamic asm,
    dynamic fixedOcc, int fixedFaceId, dynamic movingOcc, int movingFaceId, bool aligned)
{
    var r = new RelOutcome();
    int before = (int)asm.Relations3d.Count;                 // para varrer órfãos (armadilha 4)
    Pose poseBefore = Pose.TryRead((object)movingOcc, out _);

    try
    {
        // 1. faces FRESCAS (armadilha 5)
        dynamic f1 = FreshFace(fixedOcc, fixedFaceId);
        dynamic f2 = FreshFace(movingOcc, movingFaceId);
        if (f1 == null || f2 == null) { r.Why = "face não encontrada"; return r; }

        // 2. pontos: vértices reais, levados à montagem (armadilha 3)
        object pt1 = AnchorPointM(fixedOcc,  f1, Pose.TryRead((object)fixedOcc,  out _));
        object pt2 = AnchorPointM(movingOcc, f2, Pose.TryRead((object)movingOcc, out _));

        // 3. referências e a relação (5 parâmetros, sem opcionais; pontos por ref)
        dynamic ref1 = asm.CreateReference(fixedOcc, f1);
        dynamic ref2 = asm.CreateReference(movingOcc, f2);
        dynamic rel = asm.Relations3d.AddPlanar(ref1, ref2, aligned, ref pt1, ref pt2);

        // 4. as TRÊS verificações
        r.Detailed = Convert.ToInt64(rel.DetailedStatus);            // 1 = Solved; 4 = BetweenFixed
        r.OccStatus = Convert.ToInt64(movingOcc.Status);             // 32776 = OverDefined
        Pose poseAfter = Pose.TryRead((object)movingOcc, out _);
        if (poseBefore != null && poseAfter != null)
            r.MovedMm = WorstMoveMm(poseBefore, poseAfter);

        r.Ok = r.Detailed == 1 && r.OccStatus != 32776;
        if (!r.Ok) r.Why = $"DetailedStatus={r.Detailed}, Status da ocorrência={r.OccStatus}";
    }
    catch (Exception ex) { r.Why = ex.GetBaseException().Message; }

    if (!r.Ok) DeleteAbove(asm, before);                             // limpa o que a falha deixou
    return r;
}

// deslocamento da origem + a pior diferença de rotação, escalada por um braço de 100 mm
static double WorstMoveMm(Pose a, Pose b)
{
    double d = Math.Sqrt(Math.Pow(a.T[0]-b.T[0],2) + Math.Pow(a.T[1]-b.T[1],2) + Math.Pow(a.T[2]-b.T[2],2));
    double rot = 0;
    for (int i = 0; i < 9; i++) rot = Math.Max(rot, Math.Abs(a.R[i] - b.R[i]));
    return Math.Max(Se.ToMm(d), rot * 100.0);
}
```

Como ler o resultado: para **posicionar** uma peça nova, você *espera* `MovedMm > 0` e `Ok == true` — a peça se moveu **e** a relação resolveu (`GetTransform` é a única forma de ver que a relação *governa*; no teste medido, o solver moveu e girou a ocorrência para `origem (−0.05, 0.01, 0)` e ângulos `0, −0, π/2`). Para **inferir** relações numa montagem já posicionada, você *espera* `MovedMm ≈ 0`.

**Confira os três** (nenhum sozinho basta):

| verificação | de onde | valor bom |
|---|---|---|
| `rel.DetailedStatus` | `Relation3dDetailedStatusConstants` | `1` Solved. Os outros: `0` Unknown, `2` Suppressed, `3` BetweenSetMembers, **`4` BetweenFixed (inerte)**, `5` Unsatisfied (geometria/pontos errados), `6` MissingGeometry (a referência morreu) |
| `occ.Status` | `OccurrenceStatusConstants` | `1`/`4`; **`32776` OverDefined é ruim** |
| `GetTransform` / `GetMatrix` | antes e depois | mudou como esperado |

#### Outros fatos confirmados

- `AddAxial(cilindroRef1, cilindroRef2, true)` funcionou para pino-no-furo e bucha-no-furo, junto de **uma** planar (rente do topo da cabeça com a face da placa). *(campo, não re-testado)*
- Sinal de `PlanarRelation3d.Offset` (metros): coordenada da face 1 menos a da face 2 ao longo do eixo da face (face 1 em X −225 e face 2 em X −200 dá `Offset = −0.025`). O primeiro palpite (+0,025) moveu uma placa 50 mm para o lado errado. *(campo)*
- `UpdateAll()` e fechar/reabrir **não consertam** relações ruins: o status só muda quando a relação é recriada certa. *(campo)*
- Placas construídas centradas na origem com três planares cada (um contato e dois rentes) chegaram a `Status = 1` em todas as ocorrências quando pontos e flags estavam certos; a redundância rotacional de três planares é aceita pelo solver. *(campo)*
- Se você só quer **colocar** uma peça numa posição conhecida, **não** use relações: `PutOrigin`/`PutMatrix` (8.3) funcionam até em ocorrência aterrada.

---

### 8.6 A ordem no PathFinder: `ReorderOccurrence`

`Occurrences.Item(i)` lê na **ordem do PathFinder**; `Occurrences.ReorderOccurrence(OccurrenceToReorder, TargetOccurrence, AfterTarget)` move uma ocorrência de 1º nível. Só a ordem da árvore muda: posição, relações e arquivos ficam como estão. Submontagens não são abertas.

⚠️ armadilha ✅ medida (SE 2023, v223): **a flag do 3º argumento faz o contrário do nome.** Com A|B|C: `Reorder(C, A, true)` → **C|A|B** (antes); `Reorder(C, A, false)` → **A|C|B** (depois). Sem exceção em nenhum caso, e com a flag lida ao pé da letra o resultado sai quase invertido. Nomeie as constantes **depois da medição** e **sempre releia a ordem**.

```csharp
using System.Linq;

const bool Before = true;     // INVERTIDO em relação ao nome do parâmetro (AfterTarget)
const bool After  = false;

static List<string> NamesInOrder(dynamic asm)
{
    var list = new List<string>();
    dynamic c = asm.Occurrences;
    for (int i = 1; i <= (int)c.Count; i++) list.Add((string)c.Item(i).Name);
    return list;
}

/// <summary>Ordena o 1º nível pelo nome do ARQUIVO (e depois pelo da ocorrência). Devolve true se a árvore
/// lida de volta ficou na ordem pedida.</summary>
static bool SortOccurrences(dynamic asm, Comparison<string> byFileName)
{
    dynamic coll = asm.Occurrences;
    int n = (int)coll.Count;
    var occs = new List<object>(); var files = new List<string>(); var names = new List<string>();
    for (int i = 1; i <= n; i++)
    {
        dynamic o = coll.Item(i);
        occs.Add((object)o);
        names.Add((string)o.Name);
        string f = ""; try { f = System.IO.Path.GetFileName((string)o.OccurrenceFileName); } catch (Exception) { }
        files.Add(string.IsNullOrEmpty(f) ? names[i - 1] : f);
    }

    // ordem desejada (índices 0-based); OrderBy é estável: empate mantém a ordem atual
    List<int> order = Enumerable.Range(0, n)
        .OrderBy(k => files[k], Comparer<string>.Create(byFileName))
        .ThenBy(k => names[k], StringComparer.OrdinalIgnoreCase).ToList();
    var expected = order.Select(k => names[k]).ToList();

    // simula a lista enquanto move: só chama o SE onde a posição está errada
    var current = Enumerable.Range(0, n).ToList();
    for (int pos = 0; pos < n; pos++)
    {
        int want = order[pos];
        if (current[pos] == want) continue;
        if (pos == 0) coll.ReorderOccurrence(occs[want], occs[current[0]], Before);          // antes da 1ª atual
        else          coll.ReorderOccurrence(occs[want], occs[order[pos - 1]], After);       // logo DEPOIS da anterior já arrumada
        current.Remove(want); current.Insert(pos, want);
    }

    return NamesInOrder(asm).SequenceEqual(expected);                                         // CONFERE
}
```

Medido: 151 ocorrências embaralhadas foram ordenadas em 1,8 s. Para que `15335.99` venha antes de `15335.100` (ordem **natural**: trechos de dígitos comparam como número), passe um `Comparison<string>` natural; o AutoEDM tem um em [`PathFinderOrder.CompareNatural`](../src/AutoEDM.Core/Assembly/PathFinderOrder.cs) e a sonda `tools/PathFinderProbe`. Todo o fluxo está em [`PathFinderSorter`](../src/AutoEDM.Core/Assembly/PathFinderOrder.cs).

---

### 8.7 Editar uma peça "no contexto": o que é real e o que foi refutado

![Edição no contexto: refutado x o que funciona](livro-api-se/img/cap08-edicao-contexto.svg)

*À esquerda, a premissa refutada. À direita, quatro caminhos que funcionam. Na faixa de baixo, os cuidados que custaram trabalho perdido.*

**Edição no contexto** (*in-place*) é o modo do Solid Edge em que você abre uma peça **dentro** da montagem e modela com a geometria vizinha como referência (para copiar faces de outra peça, por exemplo). Muita tutorial e a documentação antiga deste projeto diziam que bastava `Occurrence.Activate = true`. **Isso é falso e não deve ser ensinado.**

**❌ Refutado (log 029, 2026-07-08; ~13 execuções):** `Occurrence.Activate` é uma propriedade booleana que só **carrega/ativa** a ocorrência (gestão de memória de montagens grandes). Com ela em `true`, durante a cópia, `AssemblyDocument.ModelingInAssembly` e `.InPlaceActivated` continuaram **`False`**. Os dois sinais são **só getters** — varredura exaustiva das typelibs e do dump vivo: **não existe verbo COM que ligue a edição in-place**. `AssemblyDocument.EditAssembly()` edita a *montagem*, não a peça (esta eliminação foi feita pelo nome, sem uma execução). O botão de produção do AutoEDM não usa mais `EditInPlaceScope` ([`EditInPlaceScope.cs`](../src/AutoEDM.Core/Assembly/EditInPlaceScope.cs) fica só como registro histórico).

**Os sinais certos para perguntar "estou em contexto?"**: `AssemblyDocument.ModelingInAssembly` e `AssemblyDocument.InPlaceActivated` (getters, `bool`); na peça, `PartDocument.InPlaceActivated`. Leia-os; nunca assuma. Observação de 2026-10-21: com uma peça realmente editada no contexto, `Application.ActiveDocument` **é a peça** (`Type == 1`, `PartDocument.InPlaceActivated == True`), e escanear `Application.Documents` atrás de uma montagem com `InPlaceActivated` **não** achou nenhuma. `PartDocument.GetInContextAssemblyNameForInterpartLinks` (out BSTR) deveria nomear a montagem; o resultado ainda não foi visto ao vivo.

**✅ O que funciona de verdade:**

- **A. Peça standalone, depois montagem.** `app.Documents.Add("SolidEdge.PartDocument")` → modela → `SaveAs(path)` → `Close()` → `asm.Occurrences.AddByFilename(path)` → `PutMatrix`/`PutOrigin`. Sem in-place, sem inter-part. Validado com 6 e 3 eletrodos (logs 35 e 045).
- **B. Mexer na peça sem entrar nela.** `occ.OccurrenceDocument.Variables.Edit(...)` funciona sem abrir a peça, e `GetRangeBox` da ocorrência reflete a nova espessura na hora. Esse documento é `ReadOnly`. `Documents.Open(caminho)` de um componente já carregado devolve **o mesmo objeto**, agora gravável; `Save()` + `Close()` é limpo. É o jeito seguro de gravar um componente editado. `AssemblyDocument.Save()` também grava a peça editada.
- **C. O usuário entra à mão** (comando da interface) e então o seu código opera sobre `Application.ActiveDocument` (a peça). O AutoEDM faz cortes e arredondamentos assim (o'ring, 2026-10-21/30).
- **D. Copiar faces entre peças sem entrar em contexto**: ver 8.8.

**⚠️ Cuidados medidos no modo C** (peça aberta em contexto):

- **O Undo não existe pela API**: `UndoTransactionCount()` leu 0 depois do corte; não há o que desfazer com `Undo(n)`. Se `passos <= 0`, caia para apagar as features novas **pelo nome** (diferença da lista antes/depois, a mais nova primeiro), e recuse se a lista mudou entretanto.
- **`Body.Faces` pode dar `E_FAIL` antes de qualquer escrita.** Trate como "desconhecido". Um código que julgou "a face contou −1, o corte falhou" apagou o perfil pai de um corte que estava certo; o resto da peça passou a responder `E_FAIL` quase em tudo (`Edge.GetFaces`, `GetRange`, `Geometry`) e `RPC_E_DISCONNECTED` em planos temporários. Esses erros posteriores são **cascata**, não causa. Nunca apague o esboço/perfil de uma feature que existe na árvore, mesmo que a *sua* checagem a tenha rejeitado.
- **Nunca `SaveCopyAs` + `Documents.Open` + `Close` ao redor de uma peça em edição no contexto**: apagou da memória o corpo da peça e o trabalho não salvo (2026-10-19). Não copie, abra nem feche documentos enquanto o usuário tem uma peça em in-place. Experimente só em documentos descartáveis que você mesmo criou.
- `OccurrenceDocument.SaveAs` de uma peça aberta dentro de uma montagem falha com `E_POINTER`.
- `OccurrenceDocument.Save()` abre uma **caixa modal** ("Não é possível salvar o arquivo...") porque o documento é `ReadOnly`, e a chamada COM bloqueia até alguém clicar (para sempre numa sessão bloqueada). Ponha `Application.DisplayAlerts = false` em volta da automação e grave por `AssemblyDocument.Save()` ou `Documents.Open(path)` + `Save()` + `Close()`.
- `Documents.Open` pode devolver `null` se você copiou o arquivo com `File.Copy` de um documento já aberto (o ID interno do documento vem junto e o SE o reconhece como o mesmo): use `PartDocument.SaveCopyAs` (nunca `SaveAs`, que renomeia **dentro da montagem do usuário**), chame `Application.DoIdle()` depois de abrir, e se vier `null`, procure o caminho em `Application.Documents`.

---

### 8.8 Inter-Part Copy: por que ficou bloqueado — e a rota que o contornou

**Inter-Part Copy** é copiar de forma associativa faces de uma peça (a cavidade) para outra (o eletrodo), dentro da montagem. O caso de uso do AutoEDM: levar as faces de queima da cavidade para cada peça-eletrodo.

**O que foi bloqueado.** Por ~13 execuções (06–08/jul/2026, logs 016–029), tudo que tentou a cópia **por COM com a peça em contexto** falhou:

| Tentativa | Resultado |
|---|---|
| `Constructions.CopySurfaces.Add(n, Face[] tipado)` com faces de **outra** peça | **`E_FAIL`** (com `object[]` dava `DISP_E_TYPEMISMATCH`: o tipo certo passou, a operação falhou) |
| a mesma, com 1 face só; com as opções globais Inter-Part ligadas (`253/254` = true, lidas de volta `True,True`) | `E_FAIL` do mesmo jeito |
| `InterpartConstructions.Add(occ / doc / body)` | `E_NOINTERFACE`; com `Face[]`: `DISP_E_TYPEMISMATCH`; com `Reference`: `E_UNEXPECTED` |
| `InterpartConstructions.Add2(eletrodo, ...)` | `E_FAIL` |
| `CreateReference(occ, face)` | **OK** (124 referências criadas) — mas nenhum consumidor as aceitou |

O que isso estabelece: `CopySurfaces.Add` funciona **intra-peça** (67 vezes, com o mesmo array tipado); logo, o `E_FAIL` não é de tipo, nem de marshaling, nem do nº de faces, nem da opção global — é exclusivamente do **cruzamento de peças**, porque você nunca está realmente em edição in-place (8.7). Sem verbo COM para entrar no contexto, o `CopySurfaces` age como cópia intra-peça. Funcionava "nas mãos do desenhista": com o Carlos em contexto à mão, `ActiveDocument` era a **peça** (`Type = 1`), e nas tentativas automáticas era a **montagem** (`Type = 3`).

**A rota que resolveu (2026-10-19, sem in-place).** `Constructions.CopyConstructions.Add(arquivo, ...)` **lê o ARQUIVO** da cavidade, então dispensa o in-place por construção (a coleção `CopyConstructions` existia desde o log 008 e nunca tinha sido chamada). Medido com uma cavidade numa montagem girada 30° em Z, inclinada 10° em X e deslocada:

- `CopyConstructions.Add(arquivo, 1,1,1, –, –, CoordinateSystem, true, false,false,false, –, –, CopyColors=true)`: ✅ status OK, em ordenado e em síncrono.
- As faces da cópia têm o **mesmo `Face.ID`** da peça de origem (5/5) — é assim que você casa a face escolhida com a da cópia.
- `CoordinateSystems.AddByMatrix(M)` (os mesmos 16 doubles em metros do `PutMatrix`) como 7º argumento: a cópia cai em **M·p** (erro 0,0000 mm contra `R·p + t`, mesmo com rotação). A matriz para o eletrodo é `M = E⁻¹·C` (C = pose da ocorrência dona das faces; E = a do eletrodo).
- `CopySurfaces.Add(n, Face[] tipado)` sobre as faces casadas por ID: ✅. A cor de origem chega nas faces em **ordenado**; em **síncrono** vem cinza padrão (129,135,140) e a face tem de ser **repintada** a partir do estilo da face de origem.
- Vínculo: `CopySurface.DropParents()` / `CopyConstruction.BreakLinks()` funcionam em ordenado; em síncrono dão `InvalidCastException` (não se aplicam). **Depois de extrair as superfícies, esconda (`Visible = false`) ou quebre o vínculo; nunca `Suppress` ou `Delete()` o pai** (arranca os filhos).
- Ressalva: a cópia lê o **arquivo**: alterações não salvas da cavidade **não entram**.

Implementação: [`BurnSurfaceCopier`](../src/AutoEDM.Core/Electrode/BurnSurfaceCopier.cs) e `OccurrenceTransform.SeenFrom` (a matriz de cada fonte é a pose da dona vista do eletrodo). Validado com duas ocorrências de poses diferentes, 24 vértices conferidos na montagem, erro 0,0000 mm. Detalhes e o que nunca foi tentado: [`docs/INTER-PART.md`](INTER-PART.md).

> **Conflito entre fontes.** `references/api-signatures.md` e a seção 7 do `GUIA_SOLID_EDGE_COM.md` ainda dizem "Inter-Part Copy via COM está efetivamente bloqueado: não gaste execuções". Isso vale para a cópia **associativa em contexto**. A seção 8 de `docs/INTER-PART.md` (2026-10-19) mostra que **copiar pelo arquivo** funciona. Tome o bloqueio como "sem in-place não há cópia em contexto" e a rota por arquivo como o caminho vigente.

---

### 8.9 Ler os vínculos de uma montagem **sem** abrir o Solid Edge: Revision Manager

Para saber quais peças/subconjuntos centenas de montagens referenciam (no caso real, qual porta-molde cada um de 253 moldes usa), abrir cada uma no SE é lento e arriscado. O **Revision Manager** (`RevisionManager.Application`, registrado com o SE e executado como processo próprio, `DesMgr.exe`) lê a tabela de vínculos de um arquivo.

✅ medido (SE 2023, PowerShell): 522 montagens de uma árvore de 253 pastas varridas em poucos minutos; 3 falhas eram arquivos realmente ausentes (`STG_E_FILENOTFOUND`). Os caminhos voltam como UNC (`\\servidor\pasta\...`) mesmo abertos por letra de unidade.

```powershell
$rm  = New-Object -ComObject RevisionManager.Application
$doc = $rm.Open($path)                                   # IRMgrApp.Open -> IDocAuto
$ls  = [System.__ComObject].InvokeMember("LinkedDocuments",
         [System.Reflection.BindingFlags]::GetProperty, $null, $doc, @(0))   # 0 = todos os vínculos
# $ls.Count e $ls.Item(i).FullName (também via InvokeMember)
```

⚠️ armadilha — sintoma: `Method 'System.__ComObject.Count' not found` em **todo** arquivo. Causa: `LinkedDocuments` é uma **propriedade parametrizada**, não um método; chamá-la como método (`InvokeMethod`, ou com o tipo `1`) devolve um objeto sem `Count`. Correção: `GetProperty` com o argumento `0` (o valor 0 vem da fonte medida; o enum do tipo de vínculo não foi achado no índice). Os colchetes `[...]` nos caminhos de rede eram uma pista falsa.

O mesmo em C# (tradução do que foi medido em PowerShell; **o C# em si não foi executado**):

```csharp
using System.Diagnostics;

static List<string> LinkedFiles(string path)
{
    var result = new List<string>();
    var before = new HashSet<int>(Process.GetProcessesByName("DesMgr").Select(p => p.Id));  // um DesMgr por instância
    object rm = null;
    try
    {
        rm = Activator.CreateInstance(Type.GetTypeFromProgID("RevisionManager.Application", true));
        object doc = rm.GetType().InvokeMember("Open", BindingFlags.InvokeMethod, null, rm, new object[] { path });
        object links = doc.GetType().InvokeMember("LinkedDocuments", BindingFlags.GetProperty, null, doc, new object[] { 0 });
        int n = Convert.ToInt32(links.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, links, null));
        for (int i = 1; i <= n; i++)                                                         // base 1
        {
            object item = links.GetType().InvokeMember("Item",
                BindingFlags.InvokeMethod | BindingFlags.GetProperty, null, links, new object[] { i });
            result.Add((string)item.GetType().InvokeMember("FullName", BindingFlags.GetProperty, null, item, null));
        }
    }
    finally
    {
        // encerre só os DesMgr.exe que VOCÊ iniciou
        foreach (var p in Process.GetProcessesByName("DesMgr"))
            if (!before.Contains(p.Id)) { try { p.Kill(); } catch (Exception) { } }
    }
    return result;
}
```

**Confira** num arquivo conhecido: a lista tem o mesmo conjunto que a janela "Vínculos" do SE mostra (e `Count` não explode).

---

### 8.10 O que pode dar errado — tabela de bolso

| Sintoma | Causa provável | Correção |
|---|---|---|
| `GetTransform` lê tudo zero | `[out]` sem by-ref (`InvokeMember` sem modificador) | `Se.CallOut`; teste movendo a peça antes (8.3) |
| Peça deitada para o lado errado, sem erro | ordem dos ângulos / layout do array errados | `GetMatrix` + detecção de layout (8.3) |
| `GetMatrix` devolve 16 zeros | array sem alocar / leitura falhou | `new double[16]`, releia o array devolvido |
| Relação "Solved" e a peça não obedece | as duas ocorrências aterradas (`DetailedStatus = 4`) | `RemoveGround` do lado móvel (8.5) |
| Placa girada 180° | `NormalsAligned` ao contrário (disputado) | oráculo de posição preservada (8.5) |
| `E_FAIL` em `CreateReference` | proxy de face velho | reler a face por ID antes (8.4) |
| Relações fantasma depois de uma falha | `AddPlanar` falho deixou órfã | `DeleteAbove(asm, countBefore)` |
| Ordem do PathFinder quase invertida | flag de `ReorderOccurrence` inversa ao nome | `Before = true`, `After = false` e releia |
| `CopySurfaces.Add` dá `E_FAIL` com faces de outra peça | não está em edição in-place | `CopyConstructions.Add(arquivo, ...)` (8.8) |
| Chamada COM não volta; caixa "Não é possível salvar" | `OccurrenceDocument.Save()` modal (ReadOnly) | `DisplayAlerts = false`; salve pela montagem (8.7) |

---

### Resumo

- Uma `Occurrence` é "esta peça, neste lugar"; a geometria fica na peça (`OccurrenceDocument`). O documento de um subconjunto é uma montagem e tem `.Occurrences`; o de uma peça não tem.
- **`Occurrences.AddByFilename` aterra** cada ocorrência (`GroundRelation3d`, `Status = 2`). Relação entre duas aterradas dá `DetailedStatus = 4`: parece certa e não governa.
- Para posição, prefira a **matriz** (`GetMatrix`/`PutMatrix(m, true)`) aos 3 ângulos; detecte o layout do array comparando a translação com `GetTransform`. Tudo em metros; ângulos em radianos.
- A face escolhida em montagem chega como `Reference` (`.Object` = face da peça, `.ImmediateParent` = ocorrência). Para criar relações use `CreateReference(occ, faceFRESCA)`.
- Verifique toda relação de **três** jeitos: `DetailedStatus`, `occ.Status` e a pose antes/depois. `Status = Solved` sozinho não prova nada.
- Depois de uma chamada de relação que falha, varra `Relations3d` e apague os órfãos. A flag `NormalsAligned` é **disputada**: use o oráculo de posição preservada ou teste com faces paralelas.
- `ReorderOccurrence` tem a flag **invertida** (`true` = antes). Sempre releia a ordem.
- **`Occurrence.Activate = true` não entra em edição in-place** (refutado). Não há verbo COM para isso. O que funciona: peça standalone + `AddByFilename`, editar via `OccurrenceDocument`, ou o usuário entrar à mão. A cópia de faces entre peças funciona **pelo arquivo** (`CopyConstructions`), não em contexto.
- O Revision Manager lê os vínculos sem abrir o SE; `LinkedDocuments` é uma propriedade parametrizada.

### Exercícios

1. **O aterramento.** Crie uma montagem vazia e insira dois blocos com `AddByFilename`. Imprima `Relations3d.Count` depois de cada inserção e o `Status` de cada ocorrência. Em seguida crie uma relação planar entre elas e leia `DetailedStatus`: qual valor você vê? Apague o ground de uma e repita.
2. **A origem não mente.** Posicione um bloco com `PutOrigin(50, 30, 10 mm)` e leia `GetTransform` e `GetMatrix`. Em quais índices do array aparecem `0.05, 0.03, 0.01`? Depois gire 90° em Z com `PutTransform` e releia: o layout continua o mesmo?
3. **Levando uma face para a montagem.** Pegue o `GetRange` de uma face de um bloco girado 30° em Z e leve a caixa para a montagem com `BoxToAssemblyMm`. Compare com o `GetRangeBox` da ocorrência. Por que a caixa de uma ocorrência girada fica maior que a da peça?
4. **Contato x rente.** Com dois blocos e **duas faces paralelas**, crie uma planar com `NormalsAligned = true` e outra vez com `false` (apagando a primeira). Leia `GetTransform` antes/depois e `PlanarRelation3d.Offset`. Que flag produziu contato (normais opostas) e qual produziu rente? Registre a versão do SE.
5. **A face que morre em montagem.** Guarde uma `Reference` e o `Face.ID` de uma face; crie uma relação (a montagem regenera); tente `CreateReference` com o proxy antigo (deve dar `E_FAIL`) e depois com `FreshFace`. Para fechar, ordene as ocorrências por nome de arquivo com `SortOccurrences` e confirme a ordem no PathFinder.

# Parte IV — Desenho, dados e integração

*Folhas, vistas, cotas, PDF, propriedades de arquivo, eventos e o add-in de ribbon.*

## Capítulo 9 — Desenho (Draft), propriedades e arquivos

**Neste capítulo** você aprende a criar um desenho 2D por código: abrir um `DraftDocument` sem cair na armadilha das 6 folhas, vincular uma peça, criar vistas com orientação e escala, prender cotas às arestas do modelo (e conferir que o número está certo, porque a API não reclama quando está errado), exportar PDF só da folha de trabalho, ler e gravar propriedades de arquivo sem tropeçar nos nomes traduzidos, e mover geometria entre formatos (STEP, Parasolid, DXF). O fio condutor é uma frase que se repete: **a API cria o objeto e não avisa se ele está errado; quem confere é você.**

Versões: as receitas de vista e cota foram medidas no SE 2023 (v223); folhas, propriedades e localização no SE 2026 (build 226.00.08.004), ambos pt-BR. Quando uma só versão foi medida, o texto diz qual.

```mermaid
graph TD
  APP[Application] --> DOCS[Documents]
  DOCS -->|Add| DD[DraftDocument]
  DD --> SHS[Sheets - 6 no documento novo]
  DD --> SEC[Sections - 3]
  SEC --> SC[Section.Type 0, 1, 3]
  SC --> SHS
  DD --> ML[ModelLinks]
  ML --> MLK[ModelLink - o .par ou .asm]
  DD --> PR[Properties - 7 conjuntos]
  SHS --> SH[Sheet]
  SH --> BG[Background - outra Sheet]
  SH --> DVS[DrawingViews]
  SH --> DIM[Dimensions]
  SH --> BAL[Balloons]
  DVS --> DV[DrawingView]
  DV --> DVL[DVLines2d / DVCircles2d]
  DVL --> REF[Reference]
  REF --> DIM
```

### 9.1 O DraftDocument novo tem SEIS folhas

Quem chega do Capítulo 5 espera que `Documents.Add("SolidEdge.DraftDocument")` devolva um documento com uma folha. Não devolve. ✅ medido (SE 2026, `references/draft-properties-events.md`):

```
Documents.Add("SolidEdge.DraftDocument")  ->  DraftDocument
doc.Sheets.Count                          ->  6
doc.Sheets.Item(1..6).Name                ->  Folha1, Folha-A4, Folha-A3, Folha-A2, Folha-A1, 2D Model
doc.Sheets.Item(1).DrawingViews.Count     ->  0
```

`DraftDocument.Sheets` mistura **folhas de trabalho**, **folhas de fundo** (os quatro formatos A4 a A1, com moldura e carimbo) e a **folha do modelo 2D**. Um laço "para cada folha do desenho" processaria seis folhas, quatro delas moldes de formato. A separação mora em outra coleção, `DraftDocument.Sections` (dispid 4199) ✅:

| # | `Section.Name` | `Section.Type` | `Sheets.Count` |
|---|---|---|---|
| 1 | `Section1` | **0** `igWorkingSection` | **1** |
| 2 | `Backgrounds` | **1** `igBackgroundSection` | **4** |
| 3 | `2D Model` | **3** `ig2dModelSection` | **1** |

1 + 4 + 1 = 6, e a conta fecha com `Sheets.Count`. Os valores de `SheetSectionTypeConstants` são `-1 Unknown, 0 Working, 1 Background, 2 DrawingView, 3 2dModel, 4 BlockView` (conferidos no índice).

![Anatomia de um DraftDocument novo](livro-api-se/img/cap09-anatomia-desenho.svg)

*Documento → Sections (3) → folhas (6). A folha de trabalho aponta para um fundo por `Sheet.Background`, e as vistas, cotas e balões moram na folha de trabalho.*

Outros fatos medidos nessa investigação ✅:

- `doc.Sheets.Add()` levou a contagem de 6 para **7**; a folha nova entra na seção de trabalho.
- `DraftDocument.ActiveSheet` existe (dispid 4198).
- `Sheet` tem `Index` (105), `Name` (106), `Background` (128, devolve **outra** `Sheet`) e `BackgroundVisible` (129). O fundo é **referenciado** pela folha de trabalho, não escolhido por nome.
- Os nomes das folhas são **traduzidos** ("Folha1"), exceto "2D Model", que ficou em inglês (ver 9.9).

📘 O índice também mostra `Sheet.Section` (dispid 125), `Sheet.SectionType` (130) e `Sections.WorkingSection` (113). Parecem atalhos para a mesma separação, mas **não foram medidos**; a receita abaixo usa só o que foi medido.

#### Receita 9.1 — listar folhas e seções, e iterar só as de trabalho

```csharp
using System;
using System.Collections.Generic;

static class DraftSheets
{
    /// <summary>Só as folhas onde se desenha (seção de trabalho, Type = 0).</summary>
    public static IEnumerable<dynamic> WorkingSheets(dynamic draftDoc)
    {
        for (int s = 1; s <= (int)draftDoc.Sections.Count; s++)      // coleções começam em 1
        {
            dynamic sec = draftDoc.Sections.Item(s);
            if (Convert.ToInt64(sec.Type) != 0) continue;            // 0 = igWorkingSection
            for (int i = 1; i <= (int)sec.Sheets.Count; i++)
                yield return sec.Sheets.Item(i);
        }
    }

    /// <summary>Cria um desenho vazio, imprime o que há nele e o descarta.</summary>
    public static void Dump(dynamic app)
    {
        dynamic draft = app.Documents.Add("SolidEdge.DraftDocument");
        try
        {
            int n = (int)draft.Sheets.Count;
            Console.WriteLine($"Sheets.Count = {n}");                // esperado: 6
            for (int i = 1; i <= n; i++)
                Console.WriteLine($"  {i}: {(string)draft.Sheets.Item(i).Name}");

            Console.WriteLine($"Sections.Count = {(int)draft.Sections.Count}");   // esperado: 3
            for (int s = 1; s <= (int)draft.Sections.Count; s++)
            {
                dynamic sec = draft.Sections.Item(s);
                Console.WriteLine($"  {(string)sec.Name}: Type={Convert.ToInt64(sec.Type)}, folhas={(int)sec.Sheets.Count}");
            }

            int working = 0;
            foreach (dynamic sh in WorkingSheets(draft)) { working++; Console.WriteLine($"trabalho: {(string)sh.Name}"); }
            Console.WriteLine($"folhas de trabalho = {working}");     // esperado: 1
        }
        finally { draft.Close(false); }                              // descarta o desenho de teste
    }
}
```

**Checagem.** Num SE 2026 pt-BR deve sair `Sheets.Count = 6`, `Sections.Count = 3`, seções `Section1/0/1`, `Backgrounds/1/4`, `2D Model/3/1` e uma única folha de trabalho, "Folha1". Se o seu SE for de outro idioma os nomes mudam, mas as contagens e os `Type` não.

**O que pode dar errado.**

- ⚠️ *Sintoma:* seu código "processa todas as folhas" e mexe em quatro formatos de fundo. *Causa:* iterou `Sheets` em vez de `Sections`. *Correção:* a receita acima.
- ⚠️ `Convert.ToInt64(sec.Type)` e não `(int)`: o valor vem como enum; a conversão por `Convert` funciona para qualquer tamanho de inteiro (ver Capítulo 3 sobre enums).
- Um desenho com template da casa (como o AutoEDM usa) pode vir com outra contagem de folhas. Ninguém mediu isso além do template PanFlight; **conte antes de supor**.

### 9.2 Uma vista de um modelo: vínculo, orientação e escala

Para ter uma vista você precisa de três coisas: o desenho, um **vínculo** (`ModelLink`) para o arquivo do modelo e a chamada de criação da vista. Medido no SE 2023 durante a construção do desenho cotado de peças torneadas (`src/AutoEDM.Core/Drawing/TurnedDrawingBuilder.cs`) ✅:

```
Documents.Add("SolidEdge.DraftDocument" [, caminhoDoTemplate])
draft.ModelLinks.Add(caminhoDoPar)
sheet.DrawingViews.AddPartView(link, orientacao, escala, x, y, sePartDesignedView = 0)
```

- `ModelLinks.Add` recebe o **caminho de um arquivo salvo**: peça não salva não tem arquivo para vincular. (O botão "Des. 2D" do AutoEDM recusa peça sem `FullName` e manda salvar.)
- O 2º argumento de `AddPartView` é um `ViewOrientationConstants` (conferido no índice): `1 igTopView`, `2 igRightView`, `3 igLeftView`, `4 igFrontView`, `5 igBottomView`, `6 igBackView`, `9 igTopFrontRightView` (isométrica), entre outros. O 6º é `PartDrawingViewTypeConstants` (`0 sePartDesignedView`, `1 sePartSimplifiedView`).
- O 3º é a **escala como fator**: 1:2 é `0.5`, 2:1 é `2.0`. Depois de criada, `view.ScaleFactor` devolve (e aceita) esse valor.
- `x, y` são a posição da vista **na folha, em metros**. O tamanho da folha vem de `sheet.SheetSetup.SheetWidth` / `SheetHeight` (metros). Não presuma A3 nem A4: leia.
- **Orientação arbitrária:** `view.SetViewOrientation(vx,vy,vz, lx,ly,lz)` e depois `view.Update()`. O primeiro trio é o vetor de visada; o segundo, o eixo X local da vista; "para cima" na vista é `viewVec × localX`. Isso permite deitar qualquer eixo da peça na horizontal ✅. Para uma chapa extrudada em +Z, `AddPartView(link, 4, …)` seguido de `SetViewOrientation(0,0,1, 1,0,0)` dá X à direita e Y para cima (vista de topo) ✅.
- **Orientar recentra a geometria.** Depois de `SetViewOrientation` + `Update()`, chame `view.SetOrigin(x, y)` de novo, ou a vista não fica onde você pediu ✅.
- **Vista projetada:** `views.AddByFold(vistaPai, dobra, x, y)`, com `FoldTypeConstants` `1 igFoldUp`, `2 igFoldDown`, `3 igFoldRight`, `4 igFoldLeft` (diagonais em 5 a 8). O AutoEDM usa `4` (esquerda) na peça torneada e `2` (para baixo) na vista da espessura das chapas ✅.
- **Escolher a escala:** o AutoEDM percorre uma lista (5, 2, 1, 1:2, 1:4…) e fica com a **maior** em que a vista cabe numa fração da folha (`TurnedDrawingOptions.Scales`, `MaxWidthFraction`).

![Do modelo à vista com cota](livro-api-se/img/cap09-modelo-para-vista.svg)

*Os seis passos da receita 9.2 e 9.3, com a checagem de cada um e o resultado esperado na folha.*

#### Receita 9.2 — vista de topo de uma chapa, na escala que cabe

```csharp
using System;
using System.Linq;

static class DraftViews
{
    static double Mm(double x) => x / 1000.0;

    /// <summary>
    /// Cria um desenho novo com a vista de topo de uma peça extrudada em +Z.
    /// partPath: caminho de um .par SALVO. extentMm: largura e altura do contorno (mm).
    /// </summary>
    public static dynamic CreateTopView(dynamic app, string partPath,
                                        double widthMm, double heightMm, out dynamic draft)
    {
        draft = app.Documents.Add("SolidEdge.DraftDocument");
        dynamic sheet = draft.ActiveSheet;
        Console.WriteLine($"folha ativa: {(string)sheet.Name}");

        double sheetW = (double)sheet.SheetSetup.SheetWidth;     // metros
        double sheetH = (double)sheet.SheetSetup.SheetHeight;

        dynamic link = draft.ModelLinks.Add(partPath);
        Console.WriteLine($"vinculado: {(string)link.FileName}");

        // Maior escala da lista em que o contorno ocupa no máximo 40% x 40% da folha.
        double[] scales = { 5, 2, 1, 0.5, 0.25, 0.2, 0.1 };
        double scale = scales.FirstOrDefault(s =>
            Mm(widthMm) * s <= 0.4 * sheetW && Mm(heightMm) * s <= 0.4 * sheetH);
        if (scale <= 0) scale = scales.Last();

        double x = 0.5 * sheetW, y = 0.5 * sheetH;              // centro da folha
        dynamic view = sheet.DrawingViews.AddPartView(link, 4 /*igFrontView*/, scale, x, y,
                                                      0 /*sePartDesignedView*/);

        // Vista de topo de uma peça extrudada em +Z: visada +Z, X local = X do modelo.
        view.SetViewOrientation(0.0, 0.0, 1.0, 1.0, 0.0, 0.0);
        view.Update();
        view.SetOrigin(x, y);                                    // a orientação recentrou a vista

        return view;
    }

    public static void Demo(dynamic app, string partPath, double widthMm, double heightMm)
    {
        dynamic draft;
        dynamic view = CreateTopView(app, partPath, widthMm, heightMm, out draft);

        // --- checagem
        dynamic sheet = draft.ActiveSheet;
        Console.WriteLine($"vistas na folha = {(int)sheet.DrawingViews.Count}");        // 1
        Console.WriteLine($"ScaleFactor     = {(double)view.ScaleFactor}");            // a escala pedida
        Console.WriteLine($"linhas 2D       = {(int)view.DVLines2d.Count}");           // > 0
    }
}
```

**Checagem.** `DrawingViews.Count == 1`, `ScaleFactor` igual ao pedido, e `DVLines2d.Count > 0` depois do `Update()` (cada aresta do contorno que aparece na vista vira uma `DVLine2d`). Se `DVLines2d.Count` vier 0, a vista ainda não se atualizou: chame `view.Update()` e leia de novo.

**O que pode dar errado.**

- ⚠️ *Sintoma:* a vista aparece no canto ou fora da folha. *Causa:* `SetViewOrientation` recentrou a geometria. *Correção:* `SetOrigin(x, y)` **depois** do `Update()`.
- ⚠️ *Sintoma:* `ModelLinks.Add` falha ou a vista sai vazia. *Causa:* caminho de peça não salva, ou arquivo errado. *Correção:* confira `link.FileName` (a receita imprime).
- A posição da vista é da **origem da vista** (o ponto de referência dela), não do canto do desenho. Para alinhar duas vistas pelos contornos use `view.Range(...)` (4 parâmetros `[out]`, 📘 não medido aqui; o AutoEDM o usa em `TurnedDrawingBuilder` para o balão).

### 9.3 Cotas presas a arestas do modelo

O desenho "de verdade" é o que tem cotas. Aqui mora a maior concentração de armadilhas do capítulo, medidas uma a uma na construção de um desenho cotado de peça torneada e de desenhos de compra de chapas cortadas a laser (SE 2023, `references/draft-properties-events.md`). O texto de abertura merece ser lido duas vezes:

> A API **não levanta erro** na maioria desses enganos. A cota é criada, presa a alguma coisa, e mostra um número errado.

Por isso toda cota nasce com **conferência** (item 4 da lista).

**As regras que valem para todas as cotas ✅:**

1. **Passe `dvElement.Reference`, nunca o elemento da vista.** Com o `DVLine2d` cru, o SE lê as coordenadas **locais** da vista como coordenadas da **folha**: a cota cai no canto inferior esquerdo da folha com um valor sem sentido. `((dynamic)dvLine).Reference` resolve. Os pontos de clique (onde a cota "pega") são em **metros da folha**.
2. **Os dois espaços de coordenadas.** `DVLine2d.GetStartPoint/GetEndPoint`, `DVArc2d.GetCenterPoint/.Radius` e `view.ModelToView` falam um único espaço: **local da vista, em metros do modelo, sem escala**. A posição na folha é `view.GetOrigin` + `ScaleFactor` × local. É por esse espaço que você acha a aresta 2D certa, geometricamente.
3. **Não use o salto tipado `DVLine2d.Reference` → aresta 3D**: com o interop 219 contra o SE 223 ele devolve `DISP_E_TYPEMISMATCH`. Case geometria 2D com a medida do 3D.
4. **Confira cada cota.** `Dimension.Value` vem em **metros** (radianos para ângulos). Compare com o valor do 3D, aplique a inversão conhecida (tabela abaixo) e apague com `Delete()` o que continuar errado.
5. **`TrackDistance` é medido a partir do ponto-chave k1, nos eixos ABSOLUTOS da folha** (+X/+Y), não "para fora". Para pôr uma cota abaixo do contorno: `TrackDistance = (yDaAresta − 0,008) − k1.y`. Releia o ponto k4 para confirmar onde a linha de cota caiu. Os pontos-chave vêm de `Dimension.GetKeyPoint(i, out x, out y, out z, out tipo, out handle)`.

| Cota | Chamada | Nasce errada → correção ✅ |
|---|---|---|
| Comprimento de uma aresta | `Dimensions.AddLength(ref)` | valor correto sem ponto de clique, mas **dentro do contorno** (`TrackDistance` ≈ 0,006): afaste |
| Ø de um círculo | `Dimensions.AddCircularDiameter(ref)` | valor correto |
| Distância aresta ↔ furo | `AddDistanceBetweenObjects(refAresta, ex,ey,0, false, refCirculo, cx,cy,0, true)` | `true` = ponto-chave do círculo (o centro). O valor vem da aresta **OPOSTA** paralela: pedindo da esquerda, veio `L − x`. Confira contra `x` **e** `L − x` |
| Entre duas linhas da vista | `AddDistanceBetweenObjects` | o **eixo** de medição sai da posição dos cliques: duas verticais com o mesmo y, duas horizontais com o mesmo x. Senão pode medir um valor constante errado (25 mm em 2 de 4 linhas). Plano B: linha ↔ **ponto final** da outra (`keyPoint = true`). Nunca ponto ↔ ponto (sai inclinada) |
| Ø simétrico (torneado) | `AddSymmetricalDiameter(linhaDeCentro, cx,cy,0,false, ref, px,py,0, kp)` | mede ao longo do eixo; inverta `MeasurementAxisDirection` |
| Raio | `AddRadius(arcRef)` | `DVArc2d` cru → `0x80040223`; use a `Reference` |
| Ângulo entre linhas | `AddAngleBetweenObjects(...)` | nasce suplementar (180,5° em vez de 0,5°): inverta `MeasureLineDirection` |
| Linha de centro | `sheet.CenterLines.Add(x1,y1,0, x2,y2,0)` | `AddBetweenTwoLines` → `E_FAIL`/`0x80040223`. Associativa: `CenterLines.AddByStartEnd(refAresta1,…, refAresta2,…)` |

Ao deletar um recurso no modelo, **as cotas dele somem** do desenho depois de `DrawingView.Update()` ✅ (nada fica pendurado para apagar).

#### Receita 9.3 — cotar a aresta inferior e o furo, conferindo contra o 3D

A receita parte da vista da 9.2. Os valores esperados (`expectedLengthMm`, `expectedHoleMm`) vêm do que você sabe do modelo (por exemplo, o que usou para extrudá-lo).

```csharp
using System;
using System.Globalization;
using System.Reflection;

static class DraftDimensions
{
    static double Mm(double x) => x / 1000.0;

    // Chama um método COM com parâmetros [out]/[in,out] marcando-os por ParameterModifier.
    // (O mesmo helper do núcleo: ../src/AutoEDM.Core/Drawing/TurnedDrawingBuilder.cs, "Call".)
    static object[] CallOut(object obj, string method, object[] args, params int[] outIdx)
    {
        var pm = new ParameterModifier(args.Length);
        foreach (int i in outIdx) pm[i] = true;
        obj.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, obj, args,
                                   new[] { pm }, CultureInfo.InvariantCulture, null);
        return args;
    }

    static double[] Point2d(object dvElement, string method)       // GetStartPoint / GetEndPoint
    {
        object[] r = CallOut(dvElement, method, new object[] { 0.0, 0.0 }, 0, 1);
        return new[] { (double)r[0], (double)r[1] };                // local da vista, metros
    }

    static double[] KeyPoint(object dim, int i)
    {
        object[] r = CallOut(dim, "GetKeyPoint", new object[] { i, 0.0, 0.0, 0.0, 0, 0 }, 1, 2, 3, 4, 5);
        return new[] { (double)r[1], (double)r[2], (double)r[3] };  // folha, metros
    }

    public static void DimensionPlate(dynamic draft, dynamic view,
                                      double expectedLengthMm, double expectedHoleMm)
    {
        dynamic sheet = draft.ActiveSheet;
        double scale = (double)view.ScaleFactor;
        object[] org = CallOut(view, "GetOrigin", new object[] { 0.0, 0.0 }, 0, 1);
        double ox = (double)org[0], oy = (double)org[1];            // origem da vista na folha

        // 1) aresta horizontal mais baixa (menor y local) -------------------------------
        dynamic lines = view.DVLines2d;
        object bottom = null; double bottomY = double.MaxValue;
        for (int i = 1; i <= (int)lines.Count; i++)
        {
            object l = lines.Item(i);
            double[] a = Point2d(l, "GetStartPoint"), b = Point2d(l, "GetEndPoint");
            if (Math.Abs(a[1] - b[1]) > 1e-9) continue;             // só horizontais
            if (a[1] < bottomY) { bottomY = a[1]; bottom = l; }
        }
        if (bottom == null) throw new InvalidOperationException("sem aresta horizontal na vista");

        // 2) cota de comprimento presa à Reference da aresta ----------------------------
        dynamic len = sheet.Dimensions.AddLength(((dynamic)bottom).Reference);
        double gotMm = (double)len.Value * 1000.0;                   // metros -> mm
        if (Math.Abs(gotMm - expectedLengthMm) > 0.02)
        {
            len.Delete();                                            // a API não reclamou: apague você
            throw new InvalidOperationException($"comprimento mediu {gotMm:0.###} mm, o 3D diz {expectedLengthMm:0.###}");
        }

        // 3) afasta a cota 8 mm para BAIXO do contorno ---------------------------------
        double edgeSheetY = oy + scale * bottomY;                    // folha = origem + escala x local
        double wantedY = edgeSheetY - Mm(8);
        double[] k1 = KeyPoint(len, 1);
        len.TrackDistance = wantedY - k1[1];                         // medido de k1, eixos absolutos
        double[] k4 = KeyPoint(len, 4);
        Console.WriteLine($"cota de comprimento: {gotMm:0.###} mm; linha de cota em y={k4[1]:0.0000} (queria {wantedY:0.0000})");

        // 4) Ø do furo: círculo cujo diâmetro (local, sem escala) bate com o esperado ----
        dynamic circles = view.DVCircles2d;
        for (int i = 1; i <= (int)circles.Count; i++)
        {
            dynamic c = circles.Item(i);
            if (Math.Abs((double)c.Radius * 2000.0 - expectedHoleMm) > 0.005) continue;
            dynamic dia = sheet.Dimensions.AddCircularDiameter((object)c.Reference);
            double diaMm = (double)dia.Value * 1000.0;
            if (Math.Abs(diaMm - expectedHoleMm) > 0.02) { dia.Delete(); throw new InvalidOperationException("Ø errado"); }
            Console.WriteLine($"Ø conferido: {diaMm:0.###} mm");
            return;
        }
        Console.WriteLine("nenhum círculo com esse diâmetro na vista");
    }
}
```

**Checagem.** Duas linhas no console: o comprimento medido igual ao esperado (tolerância de 0,02 mm, a mesma que o AutoEDM usa) e a linha de cota (`k4.y`) no `wantedY` pedido, uns 8 mm abaixo da aresta. Abra o desenho e olhe: a cota fica **fora** do contorno. Se `k4.y` não bate, a cota foi desenhada em outro eixo: apague e tente o próximo par de elementos.

**O que pode dar errado.**

- ⚠️ *Sintoma:* cota no canto inferior esquerdo da folha, com valor absurdo. *Causa:* passou o `DVLine2d` e não o `.Reference` (regra 1).
- ⚠️ *Sintoma:* `RuntimeBinderException` ao chamar `GetKeyPoint` ou `GetStartPoint` direto no `dynamic`. *Causa:* parâmetros `[out]`. *Correção:* `CallOut` (ou o padrão `dynamic` com `ref`/`out` do Capítulo 3).
- ⚠️ *Sintoma:* `Value` bate com `L − x` e não com `x`. *Causa:* a cota de distância mediu da aresta oposta. Valor geometricamente válido; confira os dois.
- O `TrackDistance` da receita assume a linha horizontal na parte de baixo do contorno e a folha com Y para cima. Em outras geometrias reaplique a regra 5.

**Estilo, tolerância e texto ✅ (SE 2023).** `dim.Style.Name = "PAN (mm)"` troca para um estilo nomeado do template; `dim.Style = objetoEstilo` falha (não converte). O estilo "ISO (mm)" arredonda ângulos para grau inteiro. `Dimension.DisplayType` é `DimDispTypeConstants`: `2 igDimDisplayTypeTolerance`, `9 igDimDisplayTypeClassPlusMinus`, `14 igDimDisplayTypeHoleShaftWithTol` (aparece "Ø27 g6 (-0,01/-0,02)"). `PrimaryUpperTolerance`/`PrimaryLowerTolerance` são **strings** na unidade de exibição, com a vírgula do idioma (`"-0,01"`). Com `DisplayType = 9` os números ficam gravados, mas o estilo PAN não os mostra. `SetTextOffsets(d, 0)` desliza o texto de um Ø ao longo da linha de cota.

### 9.4 Tolerâncias, GD&T, balões e carimbo

Cada item abaixo é uma receita **medida**, mas pequena. O código vem do AutoEDM; os valores de posição (milímetros de caixa, patamares) são do estilo da casa e você ajusta para o seu.

**GD&T (quadros de controle e datums) ✅ SE 2023.**

- A sintaxe do texto vem do arquivo da própria instalação, `Template\Reports\DraftFCF.txt`: células separadas por `|`, símbolos por código: `%CY` cilindricidade, `%FL` planeza, `%PP` perpendicularidade, `%PR` paralelismo, `%AN` angularidade, `%PO` posição, `%CO` concentricidade, `%SY` simetria, `%DI` Ø e (medido ao vivo) `%CR` batimento circular. `%VB` e `%PE` aparecem como **texto literal**, sem erro. O separador decimal dentro do quadro segue o idioma (`"0,01"`).
- A ordem que funciona: criar o quadro **preso ao alvo**, preencher o texto, e só então `AddVertex`:

```csharp
// target: uma Dimension (Ø = controla o eixo) ou a Reference de uma aresta; (x, y): onde a ponta cai
dynamic fcf = sheet.FeatureControlFrames.AddByTerminator(target, x, y, 0.0, false);
fcf.PrimaryFrame = "%PP|0,01|A";            // perpendicularidade 0,01 em relação ao datum A
fcf.AddVertex(boxX, boxY, 0.0);             // a caixa vai para o vértice e a chamada dobra até o alvo

dynamic df = sheet.DatumFrames.AddByTerminator(target, x, y, 0.0, false);
df.Datum = "A";                             // o símbolo do datum
```

  Com `Add(x, y)` + `SetTerminator` a caixa salta para cima da ponta da chamada e ignora a posição. A caixa fica **centrada** no vértice (cerca de 18 mm de largura com 2 células, 20 com 3, 6 de altura no estilo da casa). Num alvo que é cota de Ø, a ponta "gruda" na extremidade superior da linha de cota, qualquer ponto que você passe. Linha de quebra: `fcf.BreakLine = true`, `BreakLineDistance`, `BreakLineDirection` (false = caixa à direita da ponta). Um quadro de datum sobre uma cota não sai da linha de cota; deixe espaço ao lado.
- Verificação: depois de criar, leia os pontos-chave do quadro e compare com onde queria a caixa. O AutoEDM corrige com delete + recriação quando o erro passa de 0,3 mm (`AddVertex` é uma translação, uma correção basta).

**Balão com chamada ✅ SE 2023.** A ordem importa: texto e propriedades primeiro, **terminador por último**; com o terminador antes a chamada se perde (só 1 ponto-chave):

```csharp
dynamic balloon = sheet.Balloons.Add(textX, textY, 0.0);
balloon.Leader = true;
balloon.Callout = 1;
balloon.BalloonType = 0;                                  // igDimBalloonNone: só texto
balloon.BalloonText = "%{Nome do Arquivo|GP}\rMaterial: %{Material|GP}";   // \r entre linhas
balloon.SetTerminator(((dynamic)dvLine).Reference, px, py, 0.0, false);   // POR ÚLTIMO
```

O texto usa **campos de propriedade** (`%{Nome|G}`/`%{Nome|GP}`), e os nomes dentro das chaves, no exemplo do AutoEDM, estão em português (`Nome do Arquivo`, `Material`, `Área de superfície`, `Massa`, `Volume`, `Autor`, `Quantidade`, `Título`). Ver 9.9: é a mesma armadilha da tradução.

**Carimbo ("Erro: Sem referência").** Depois de vincular o modelo, os campos do carimbo ligados a propriedades só resolvem após `draft.UpdatePropertyTextCacheAndDisplay()` ✅ (o AutoEDM chama no fim de cada desenho). No template PanFlight, o campo PESO continua em "Erro: Sem referência" mesmo assim; **não resolvido**. O "SCALE: 1:2" do carimbo é **texto fixo do fundo** (`sheet.Background.TextBoxes`); trocar `TextBox.Text` zera `VerticalAlignment`/`Justification` e a fonte, então salve e reaplique (ver `SetScaleText` no mesmo arquivo).

**Arestas ocultas.** `drawingView.Defaults_ShowHiddenEdges = true` **antes** do `Update()`: as linhas ocultas viram `DVLine2d` e se cotam como as visíveis. Sem isso, o diâmetro interno de um furo não tem onde ser preso ✅.

**Lista de peças.** `draft.PartsLists.Add(vistaIso, "", 1, 1)` cria os balões automáticos na isométrica e a lista; as colunas usam texto de propriedade (`%{Autor|G}`, `%{Quantidade|G}`, `PropertyText = "%{Título|G}"`), com `Width`, `HeaderRowValue`, `Update()` e `SetOrigin` ✅ SE 2023 (conjunto soldado).

### 9.5 Chapa dobrada e conjunto soldado (resumo medido)

O AutoEDM gera o desenho de chapa dobrada completo (`src/AutoEDM.Core/Drawing/SheetMetalDrawingBuilder.cs`). O roteiro, tudo ✅ no SE 2023:

1. Uma `.psm` sem padrão plano: `FlatPatternModels.Add(Models.Item(1))` → `fpm.FlatPatterns.Add(aresta, face, vértice, 0)` (a maior face plana, a aresta reta mais longa dela e o `StartVertex` dessa aresta) → `fpm.Update()`. O corpo plano bateu com o DXF (30 × 192,43). Salve a peça. Chapa modelada como peça comum (`.par`) **não** planifica.
2. Vista planificada: `DrawingViews.AddSheetMetalView(link, 1, escala, x, y, 2)` (o último é `SheetMetalDrawingViewTypeConstants`, `2 seSheetMetalFlatView`); deite com `SetRotationAngle(Math.PI / 2)` + `Update()` + `SetOrigin`.
3. Na vista planificada, as linhas de dobra são `DVLine2d` com **`EdgeType = 6`** e `BendAngle` (±π/2, o sinal diz se é para cima ou para baixo) e `BendRadius`; as de contorno têm `EdgeType = 1`.
4. Tabela de dobras: `draft.DraftBendTables.Add(vistaPlana, "", 1, 1)`. Cabeçalhos das colunas vêm em inglês (`Columns.Item(i).Header`): ponha `HeaderRowValue` em português ou `Show = false`, depois `Update()` e `SetOrigin(x, y)` (canto superior esquerdo).
5. Vista dobrada principal: a das orientações padrão (4, 1 ou 2) que tiver **mais** `DVArcs2d` (as dobras vistas de ponta).
6. `RetrieveDimensions()` numa chapa síncrona trouxe **0 cotas**; cote você.

**Atenção às cotas entre linhas de uma planificada** (regras da tabela da 9.3): linhas horizontais que **não** se sobrepõem em X não se cotam na vertical (alternar `MeasurementAxis` não mudou nada); cote a altura na vista lateral. Releia `DVLines2d` depois de criar outras vistas e anotações (`view.Update()` + `app.DoIdle()`): logo após `AddAssemblyView` faltavam linhas de contorno longas.

**Conjunto soldado ✅.** Juntas saem das caixas das ocorrências (`Occurrence.Range`, coordenadas da montagem): duas caixas que se tocam (sobreposição ≈ 0 em um eixo e ≥ 5 mm em outro) são uma junta ao longo da maior sobreposição; `view.ModelToView` + `ViewToSheet` projetam certo em vistas de montagem. **Símbolo de solda** (copiado de símbolos feitos à mão):

```csharp
sheet.WeldSymbols.Style = estiloIsoMm;      // o DimensionStyle "ISO (mm)", ANTES de criar
dynamic w = sheet.WeldSymbols.AddByTerminator(((dynamic)dvLine).Reference, xSheet, ySheet, 0.0, false);
w.BottomType = 22;                          // igDimWeldBottomFillet, lado da seta
w.BottomNote1 = "2";                        // tamanho
w.AddVertex(kneeX, kneeY, 0.0);
w.BreakLine = true; w.BreakLineDistance = 0.0045;   // BreakLineDirection = true põe o corpo à esquerda
```

Sem o estilo ISO o corpo do símbolo fica **preso na origem da folha** e nada o move (`SetFreeSpacePoint`, `SetKeyPoint`, `SetVertex`, `Move`). `WeldSymbols.Add(x, y, z)` dá `E_FAIL`; `AddByTerminator(null, …)` dá `TYPEMISMATCH`. `k4 = (0,0)` e `GetFreeSpacePoint = (0,0)` são normais (os símbolos feitos à mão também têm).

### 9.6 Exportar PDF da folha ativa

`SaveCopyAs("x.pdf")` exporta a **janela ativa**; num desenho **sem nome** (nunca salvo), `SaveAs("x.pdf")` exporta e o documento continua sem nome ✅. O problema é o conteúdo: por padrão o PDF inclui também as **folhas de fundo**. Medido no SE 2023: um desenho de uma folha saiu com **5 páginas**. A opção que controla isso é um parâmetro global da aplicação, `seApplicationGlobalDraftSaveAsPDFSheetOptions = 172` (valores `DraftSaveAsPDFSheetOptionsConstants`: `0` só a folha ativa, `1` todas, `2` as selecionadas). A receita liga `0` em volta da exportação e **restaura o valor do usuário**:

```csharp
using System;
using System.Globalization;
using System.IO;
using System.Reflection;

static class DraftPdf
{
    const int PdfSheetOptions = 172;      // seApplicationGlobalDraftSaveAsPDFSheetOptions
    const int ActiveSheetOnly = 0;        // seDraftSaveAsPDFSheetOptionsConstantsActiveSheet

    static object GetGlobal(object app, int id)
    {
        object[] args = { id, 0 };
        var pm = new ParameterModifier(2); pm[1] = true;             // Value é [in,out]
        app.GetType().InvokeMember("GetGlobalParameter", BindingFlags.InvokeMethod, null, app, args,
                                   new[] { pm }, CultureInfo.InvariantCulture, null);
        return args[1];
    }

    static void SetGlobal(object app, int id, object value) =>
        app.GetType().InvokeMember("SetGlobalParameter", BindingFlags.InvokeMethod, null, app,
                                   new object[] { id, value });

    /// <summary>Exporta SÓ a folha de trabalho ativa do desenho para PDF.</summary>
    public static void ExportActiveSheet(dynamic app, dynamic draft, string pdfPath)
    {
        if (File.Exists(pdfPath)) File.Delete(pdfPath);
        object previous = GetGlobal((object)app, PdfSheetOptions);   // o valor do usuário
        try
        {
            SetGlobal((object)app, PdfSheetOptions, ActiveSheetOnly);
            draft.Activate();                                         // SaveCopyAs exporta a janela ATIVA
            draft.SaveCopyAs(pdfPath);
        }
        finally
        {
            try { SetGlobal((object)app, PdfSheetOptions, previous); } catch { }
        }

        var fi = new FileInfo(pdfPath);
        if (!fi.Exists || fi.Length == 0) throw new IOException("PDF não foi gerado: " + pdfPath);
        Console.WriteLine($"PDF gerado: {pdfPath} ({fi.Length} bytes)");
    }
}
```

**Checagem.** O arquivo existe e não está vazio; **abra o PDF: uma página**, a da folha de trabalho, e não cinco. Esse último teste é visual: a contagem de páginas não foi automatizada aqui.

**O que pode dar errado.**

- ⚠️ *Sintoma:* PDF com 5 páginas. *Causa:* `SeApplicationGlobalDraftSaveAsPDFSheetOptions` no valor padrão. *Correção:* a receita.
- ⚠️ *Sintoma:* o PDF sai do documento errado ou vazio. *Causa:* `SaveCopyAs` usa a janela ativa. *Correção:* `draft.Activate()` antes.
- ⚠️ `GetGlobalParameter` lê/escreve o parâmetro errado, sem erro, se você usar a numeração de outro typelib: `ApplicationGlobalConstants` existe em quatro typelibs com **duas numerações diferentes** (`framewrk`/`constant` com 497 membros, `DesMgr`/`RevMgr` com 24). Use a numeração de `Application` (172 é a daqui). Detalhe em `../.claude/skills/solid-edge-com/references/errors.md`.
- 📘 Os outros parâmetros de PDF (`168` tudo preto, `171` DPI, `173` intervalo de folhas, `174` tamanho individual) existem no índice, mas não foram exercitados.

### 9.7 Propriedades de arquivo

```
Document.Properties -> PropertySets     Count = 7
  SummaryInformation · ExtendedSummaryInformation · DocumentSummaryInformation
  Custom · ProjectInformation · VersionHistory · MechanicalModeling
```

✅ (SE 2026). O conjunto `SummaryInformation` tem 17 membros. `PropertySets.Item(nome)` devolve `Properties`; `Properties.Item(índice ou nome)` devolve `Property` (com `Name`, `Value`, `Type`); `Properties.Add(nome, valor)` cria; `Properties.Save()` grava. Sobre quem é quem:

- **Os nomes dos CONJUNTOS são invariantes, em inglês.** Funcionam em qualquer instalação.
- **Os nomes das propriedades DENTRO dos conjuntos são traduzidos.** Num SE pt-BR, `...Item("SummaryInformation").Item("Title")` dá `DISP_E_BADINDEX (0x8002000B)`, "Índice inválido", porque a propriedade se chama `"Título"`.
- Para o **seu** dado, use o conjunto `Custom`, onde **você** escolhe o nome e a tradução não alcança.

Os 17 membros de `SummaryInformation` num SE 2026 pt-BR, em ordem: 1 Título, 2 Assunto, 3 Autor, 4 Palavras-chave, 5 Comentários, 6 Modelo, 7 Último Autor, 8 Número da Revisão, 9 Tempo total de edição, 10 Data da Última Impressão, 11 Data de Criação, 12 Data da última gravação, 13 Número de páginas, 14 Número de palavras, 15 Número de caracteres, 16 Nome do aplicativo, 17 Segurança. Repare na caixa irregular ("Número da **R**evisão", "Data da **ú**ltima gravação"): normalizar maiúsculas **não** salva um nome fixo no código.

![A API fala a língua da instalação](livro-api-se/img/cap09-nomes-traduzidos.svg)

*O que traduz e o que não traduz, medido num SE 2026 pt-BR. Em verde, o que funciona em qualquer idioma; em vermelho, o que quebra; em âmbar, a exceção que não segue a regra.*

#### Receita 9.7 — ler e gravar propriedades sem depender do idioma

```csharp
using System;

static class FileProps
{
    /// <summary>Índice (base 1) da primeira propriedade cujo nome bate com algum apelido; -1 se nenhuma.</summary>
    public static int IndexOf(dynamic propertySet, params string[] aliases)
    {
        for (int i = 1; i <= (int)propertySet.Count; i++)
        {
            string name;
            try { name = (string)propertySet.Item(i).Name; } catch { continue; }
            foreach (string a in aliases)
                if (name.Equals(a, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    /// <summary>Grava o Título do documento, em pt-BR ou inglês, e devolve o valor lido de volta.</summary>
    public static string SetTitle(dynamic doc, string title)
    {
        dynamic summary = doc.Properties.Item("SummaryInformation");   // nome do CONJUNTO: invariante
        int idx = IndexOf(summary, "Title", "Título");
        if (idx < 0) throw new InvalidOperationException("propriedade Título não encontrada: acrescente o apelido do seu idioma");
        summary.Item(idx).Value = title;
        doc.Properties.Save();                                           // Properties.Save() grava o conjunto
        return (string)summary.Item(idx).Value;
    }

    /// <summary>Dado seu: no conjunto Custom o nome é seu e a tradução não o alcança.</summary>
    public static void SetCustom(dynamic doc, string name, string value)
    {
        dynamic custom = doc.Properties.Item("Custom");
        int idx = IndexOf(custom, name);
        if (idx > 0) custom.Item(idx).Value = value;
        else custom.Add(name, value);                                    // devolve PropertyEx
        doc.Properties.Save();
    }

    public static string GetCustom(dynamic doc, string name)
    {
        dynamic custom = doc.Properties.Item("Custom");
        int idx = IndexOf(custom, name);
        return idx > 0 ? Convert.ToString(custom.Item(idx).Value) : null;
    }
}
```

**Checagem.** `SetTitle(doc, "Teste")` devolve `"Teste"`. `SetCustom(doc, "ReconTag", "v1")` seguido de `GetCustom(doc, "ReconTag")` devolve `"v1"`. Feche e reabra o arquivo: o valor persiste (a gravação do **documento** é separada: `doc.Save()`).

Notas:

- Gravar **por índice** funciona (`si.Item(1).Value = "…"` confirmado), mas **não** foi verificado se o índice 1 é "Title" numa instalação em inglês: só existe uma instalação, em um idioma, na máquina medida. Prefira o scan por apelido.
- `Property.Value` aceita texto. Para o material, gravar `Properties("MechanicalModeling").Item("Material").Value` como texto funciona (`Properties.Save()` + `doc.Save()`), mas a **densidade continua a do material antigo**. `Application.ApplyMaterial(doc, nome)` falha com "valor fora do intervalo" se o nome não existe na biblioteca **ativa** ✅ (SE 2023).
- No carimbo do PanFlight, TITULO = `Título` da peça; Nº Des. = `ProjectInformation.Document Number` da peça; REV = `Revision`; DESENHO = item 3 (`Autor`) do `SummaryInformation` do **próprio desenho**, que por padrão é o login do Windows: ponha um valor ✅.

### 9.8 Importar, exportar e a "vista salva" (miniatura)

**Importar x_t/STEP.** `Documents.Open("x.x_t")` **não traduz** arquivo estrangeiro: falha com `0x800300FC` (`STG_E_INVALIDNAME`). Use `Documents.OpenWithTemplate(arquivo, template)` com um template de peça instalado, por exemplo `...\Solid Edge 2023\Template\ISO Metric\iso metric part.par`. Abriu um x_t do SOLIDWORKS 2025 (Parasolid 36.1) em 3 s, com vários corpos (`Models.Count = 7`). Outro x_t da mesma versão falhou todas as vezes com `msxml3.dll "Nome de propriedade inválido"`, com os dois valores do parâmetro opcional `RecognizeFeaturesIfPartTemplate`; o plano B foi abrir o `.par` original ✅ (SE 2023, medido a partir de Python/pywin32; ver o aviso de verificação no fim).

```csharp
// app: dynamic (Application). Os caminhos são exemplos.
dynamic doc = app.Documents.OpenWithTemplate(
    @"C:\import\peca.x_t",
    @"C:\Program Files\Siemens\Solid Edge 2023\Template\ISO Metric\iso metric part.par");
Console.WriteLine($"corpos: {(int)doc.Models.Count}");                  // conferir: > 0
doc.SaveAs(@"C:\export\peca.stp");                                       // exporta STEP: grava uma CÓPIA
Console.WriteLine($"documento continua: {(string)doc.FullName}");        // segue sendo o original
doc.Close(false);
```

**Exportar.** `doc.SaveAs("x.stp")` num `.par` exporta uma **cópia**: o `FullName` do documento continua o `.par`; depois, `Close(false)`. ⚠️ `OccurrenceDocument.SaveAs` de uma peça que está **aberta dentro de uma montagem** falha com `E_POINTER`; e **não** abra essa peça sozinha para exportar: fechá-la pode descartar edições feitas no contexto da montagem.

**DXF de contorno, sem chapa.** De uma `.par` comum: `Models.SaveAsFlatDXFEx(caminho, faceDoTopo, arestaAoLongoDeX, vérticeNaOrigem, false)`. Escolha a face com `GetRange` de z mínimo = z máximo = espessura, a aresta dessa face sobre y = 0 e o vértice dela em (0,0). Saída: mm, 1:1, `LINE` na camada `OUTER_LOOP`, furos como `CIRCLE` em `INTERIOR_LOOPS`: limpo para CAM de corte a laser ✅ (SE 2023). ⚠️ Só funciona no documento **ativo**: numa peça aberta mas não ativa grava um DXF **válido e vazio**, sem exceção. Chame `partDoc.Activate()` antes e verifique se o arquivo tem entidades. Exportar uma **folha de desenho** para DXF não foi medido.

**Padronizar a vista salva (miniatura do arquivo) ✅ SE 2023, pt-BR.** Para regravar a miniatura de peças de biblioteca (≈ 1,3–2 s por arquivo, incluindo abrir, salvar e fechar):

```csharp
static void StandardizeThumbnail(dynamic app, string partPath)
{
    dynamic doc = app.Documents.Open(partPath);              // 1 argumento basta, os outros 5 são [opt]
    try
    {
        dynamic view = app.ActiveWindow.View;
        doc.CoordinateSystems.Visible = false;                // é ISTO o "triedro" que aparece na miniatura
        for (int i = 1; i <= (int)doc.RefPlanes.Count; i++)   // peça; na montagem use AsmRefPlanes
            doc.RefPlanes.Item(i).Visible = false;
        try { doc.PMI.Show = false; doc.PMI.ShowDimensions = false; doc.PMI.ShowAnnotations = false; } catch { }
        view.RenderModeType = 11;                             // seRenderModeSmoothBoundary (o padrão lido era 10)
        view.ApplyNamedView("Iso");                           // ver o aviso abaixo
        view.Fit();
        view.Update();
        doc.Save();                                           // o Save regrava a miniatura
    }
    finally { doc.Close(false); }
}
```

- ⚠️ `ApplyNamedView` aceita os nomes em **inglês** mesmo num SE em português: `"Iso"`, `"iso"`, `"Dimetric"`, `"Trimetric"` funcionam; `"Isométrica"`, `"Isometric"`, `"Dimétrica"`, `"Trimétrica"` dão `E_INVALIDARG`. É a **exceção** à regra geral de nomes traduzidos.
- Na montagem, `doc.RefPlanes` não existe (`RuntimeBinder` `0x80131500`): use `AsmRefPlanes`; e `PMI` dá `0x80004003`.
- **Checagem:** a miniatura foi conferida pela interface `IShellItemImageFactory` do Windows; sem escrever código, basta abrir a pasta no Explorer em "ícones grandes" e ver a miniatura nova.
- ⚠️ `View.Fit()` sozinho já marca o documento como alterado (`Dirty = true`); não confie em `Dirty` como "tem trabalho não salvo". E `View.SaveAsImage("x.png", …)` **não grava** o `.png` no SE 2023, sem erro: use `.jpg` ou `.bmp` e confira que o arquivo existe.

### 9.9 A API fala a língua da instalação

Resumindo o que as seções anteriores já mostraram e o que mais foi medido. **Vários `BSTR` que a API aceita como CHAVE DE BUSCA voltam no idioma da instalação.** Código copiado de exemplos em inglês funciona numa instalação em inglês e falha numa traduzida, com um erro que nunca cita idioma (`DISP_E_BADINDEX`, `0x80040B50`…).

| Tipo de nome | Traduzido? | Evidência |
|---|---|---|
| ProgID (`SolidEdge.PartDocument`) | não | funcionou |
| nome de **conjunto** de propriedades (`SummaryInformation`, `Custom`) | **não** | funcionou |
| nome de propriedade dentro do conjunto | **sim** | "Título" |
| nome de estilo de face | **sim** | "Azul" |
| nome de folha de desenho | **sim**, em parte | "Folha1", mas "2D Model" ficou em inglês |
| nome de ocorrência (`arquivo.par:1`) | não, vem do nome do arquivo | `probe-holes-125705.par:1` |
| planilhas e cabeçalhos dos arquivos de dados do SE | **sim** | "Rosqueado" |
| nomes de vista para `ApplyNamedView` | não (exceção) | `"Iso"` funciona, `"Isométrica"` não |

**Estilo de face (cor) é a segunda vítima clássica:** `doc.FaceStyles.Item("Blue")` dá `0x80040B50`, e `Item("Azul")` funciona. `FaceStyle` não tem `.Name`: é **`.StyleName`** (`.Name` dá `RuntimeBinderException`). E `Face.Style` devolve `null` antes de você atribuir um estilo. A saída independente de idioma é escolher **por cor**, que é número e não se traduz (`WireframeColorRed/Green/Blue`):

```csharp
static dynamic StyleByColor(dynamic doc, float r, float g, float b, float tol = 0.2f)
{
    dynamic best = null; float bestD = float.MaxValue;
    for (int i = 1; i <= (int)doc.FaceStyles.Count; i++)
    {
        dynamic s = doc.FaceStyles.Item(i);
        try
        {
            float sr = Convert.ToSingle(s.WireframeColorRed),
                  sg = Convert.ToSingle(s.WireframeColorGreen),
                  sb = Convert.ToSingle(s.WireframeColorBlue);
            float d = Math.Abs(sr - r) + Math.Abs(sg - g) + Math.Abs(sb - b);
            if (d < bestD && d <= tol * 3) { bestD = d; best = s; }
        }
        catch { }
    }
    return best;     // null se nada ficou perto
}
```

**Regra de bolso:** nunca procure um nome em inglês sem plano B. Enumere e compare com uma lista de apelidos, use índice, valor numérico ou cor, ou guarde seu dado no conjunto `Custom`. E ao **devolver** uma string que a API te deu (uma linha da base de furos, por exemplo), devolva a string **crua**: é ela que o `AddEx` compara.

**Não verificado:** se os índices de `SummaryInformation` e a ordem dos 60 `FaceStyles` são os mesmos numa instalação em inglês; se alguma API devolve o nome **invariante** ao lado do traduzido (procurou-se por membros com "Internal", "Invariant" ou "Key" nas coleções e nada apareceu).

### Resumo

- Um `DraftDocument` novo tem **6** folhas: 1 de trabalho, 4 de fundo (A4 a A1) e a "2D Model". Itere `Sections` e fique com `Type == 0`.
- Vista de modelo: `ModelLinks.Add(caminho salvo)` + `DrawingViews.AddPartView(link, orientação, escala, x, y, 0)`; orientação livre com `SetViewOrientation` + `Update()` + `SetOrigin`.
- Cota presa à aresta: passe `dvElement.Reference`, nunca o elemento; `DVLine2d` fala o espaço local da vista (metros, sem escala), a folha é `origem + escala × local`.
- A API não avisa de cota errada: confira `Value` (metros) contra o 3D e apague com `Delete()` o que não bater.
- `TrackDistance` é medido de k1, em eixos absolutos da folha; releia k4 para saber onde a linha de cota caiu.
- PDF só da folha de trabalho: `SetGlobalParameter(172, 0)` em volta de `SaveCopyAs`, restaurando o valor do usuário.
- Nomes de propriedades, estilos e folhas são **traduzidos**; nomes de conjunto e ProgID não. Use apelidos, índice, cor ou o conjunto `Custom`.
- `Documents.Open` não traduz x_t: use `OpenWithTemplate`; `SaveAs("x.stp")` exporta uma cópia; `SaveAsFlatDXFEx` só no documento ativo.

### Exercícios

1. Rode a receita 9.1 no seu SE. Anote a contagem de folhas e de seções e os nomes. Sua instalação tem os mesmos nomes de folha do texto? Chame `draft.Sheets.Add()` e veja em qual seção a folha nova caiu.
2. Com uma peça salva, rode a 9.2 duas vezes: uma com `SetOrigin` depois do `Update()` e outra sem. Compare onde a vista aparece e leia `GetOrigin`.
3. Rode a 9.3 numa chapa com furo. Depois, de propósito, passe o `DVLine2d` cru (sem `.Reference`) para `AddLength` num desenho de teste e observe onde a cota nasce e que valor ela mostra.
4. Exporte PDF com e sem o `SetGlobalParameter(172, 0)` e conte as páginas nos dois arquivos. Confira que o valor do usuário foi restaurado com `GetGlobalParameter`.
5. Escreva um programa que lista as propriedades de `SummaryInformation` do seu documento por índice e nome, e grava o Título pelo apelido. Em seguida, tente `Item("Title")` direto e leia o HRESULT que volta.

### Não verificado neste capítulo

- Criação de vista por `AddPartView` com `ActiveSheet` num desenho **sem template** (a medição do AutoEDM usa o template da casa); a receita 9.2 imprime o nome da folha ativa para você conferir.
- `Sheet.Section`/`Sheet.SectionType`/`Sections.WorkingSection`: existem no índice, não foram exercitados.
- `OpenWithTemplate` chamado de C# com o 3º parâmetro opcional omitido (as medições vieram do pywin32); o typelib o declara `[opt] VARIANT`.
- O funcionamento do GD&T e dos balões em SE 2026 (todas as medições são do SE 2023).
- DXF/PDF de **desenho** a partir do código (só PDF foi medido); STEP de montagem.

## Capítulo 10 — Eventos e add-ins de ribbon

**Neste capítulo** você sai do programa externo e passa a rodar **dentro** do Solid Edge: um add-in COM que desenha uma aba na ribbon, recebe o clique e chama a sua lógica. Você vai entender o contrato cru (as duas interfaces que todo mundo confunde e as chaves de registro), o ciclo de vida (`OnConnection`, `OnConnectToEnvironment`, `OnCreateRibbon`, `OnDisconnection`), por que esquecer de subir o `GuiVersion` deixa a ribbon velha, por que o SE carrega a DLL de `%LOCALAPPDATA%\AutoEDM\addin` e **não** do `bin`, como manter o handler do botão fino, como deixar o botão cinza quando o documento não serve, e como receber eventos (`ISEApplicationEvents`), que só chegam se duas condições forem cumpridas.

Referências medidas: contrato cru no SE 2026 (build 226.00.08.004, 2026-10-17); deploy, ribbon e botão cinza no SE 2023/2026 durante o desenvolvimento do AutoEDM (`src/AutoEDM.AddIn/`). O código do AutoEDM é o exemplo real; os blocos abaixo o resumem.

```mermaid
graph TD
  SE[Solid Edge - Edge.exe] -->|1 le o registro| REG[HKCU Classes CLSID guid]
  REG -->|CodeBase| DLL[AutoEDM.AddIn.dll na pasta de deploy]
  SE -->|2 QueryInterface| ISA[ISolidEdgeAddIn - VOCE implementa]
  ISA --> OC[OnConnection app, modo, AddInInstance]
  OC --> AI[ISEAddIn - o SE entrega a voce]
  AI --> GV[GuiVersion / Description / SetAddInInfo]
  ISA --> OR[OnCreateRibbon / OnConnectToEnvironment]
  OR --> RB[Ribbon + Ribbon.xml]
  RB -->|clique| OCC[OnControlClick CommandId]
  SE --> AE[Application.ApplicationEvents]
  AE --> EV[ISEApplicationEvents - 16 eventos]
```

### 10.1 Por que um add-in, e o que muda

Um programa externo (Capítulos 2 a 9) conecta ao SE pelo ROT, vive em outro processo e fala com ele por COM entre processos. Um **add-in** é uma DLL COM que o SE carrega **no próprio processo** (`Edge.exe`, o executável do Solid Edge; `msedge.exe` é o navegador, não confunda). Consequências ✅:

- Você recebe o `Application` direto em `OnConnection`: **sem ROT, sem `GetActiveObject`**. Não libere o `Application` do SE na saída: ele não é seu.
- Suas chamadas COM rodam na **thread STA do próprio SE**, sem atravessar apartamento. O `RPC_E_CALL_REJECTED` de programas externos some quase por completo (ver Capítulo 3).
- Você ganha a ribbon, os eventos "de graça" (o SE já bombeia mensagens) e um ciclo de vida preso ao do SE.
- Em troca, **um erro seu derruba o SE** e o código fica travado dentro do `Edge.exe` enquanto ele estiver aberto (10.5).

A lógica de verdade fica num **núcleo** reaproveitável (no AutoEDM, `AutoEDM.Core`); o add-in é só mais um front-end dele, ao lado da GUI de depuração e da ponte MCP.

### 10.2 O contrato COM cru (medido em 2026-10-17, SE 2026)

O pacote NuGet `SolidEdge.Community.AddIn` esconde o encanamento. Antes de usá-lo, entenda o encanamento, porque é ele que você depura quando o add-in não carrega. São **duas interfaces, e todo mundo as confunde**:

| interface | IID | papel |
|---|---|---|
| **`ISolidEdgeAddIn`** | `{d3f30ae5-2582-11d2-baf9-080036230602}` | **você IMPLEMENTA** |
| `ISEAddIn` | `{a50d497b-288a-11d2-b586-080036e8b802}` | **o SE ENTREGA a você** (você chama) |

`ISolidEdgeAddIn` tem exatamente três métodos (conferidos no índice):

```
OnConnection([in] IDispatch Application, [in] SeConnectMode ConnectMode, [in] AddIn* AddInInstance)
                                                                                 dispid 1610678272
OnConnectToEnvironment([in] BSTR EnvCatID, [in] IDispatch pEnvironmentDispatch,
                       [in] VARIANT_BOOL bFirstTime)                              dispid 1610678273
OnDisconnection([in] SeDisconnectMode DisconnectMode)                            dispid 1610678274
```

`SeConnectMode`: `1 seConnectAtStartup`, `2 seConnectByUser`, `3 seConnectExternally`. `SeDisconnectMode`: `1 seDisconnectAtShutdown`, `2 seDisconnectByUser`, `3 seDisconnectExternally`.

⚠️ **Errar a interface falha em silêncio:** o SE faz `QueryInterface` por `ISolidEdgeAddIn`, não acha, e desiste sem mensagem. Você só descobre pelo log vazio.

`ISEAddIn` é o objeto que chega como `AddInInstance`, e é o que você **configura**:

```
GuiVersion          int, get/put   dispid 5
Description         BSTR, get/put  dispid 3
Connect             bool, get/put  dispid 2
SetAddInInfo(InstanceHandle, EnvironmentCatID, CategoryName, IDColorBitmapMedium, IDColorBitmapLarge,
             IDMonochromeBitmapMedium, IDMonochromeBitmapLarge, NumberOfCommands,
             CommandNames[], CommandIDs[] (in,out))            dispid 9
AddCommand(EnvironmentCatID, CommandName, CommandID) -> int    dispid 10
AddCommandBarButton(EnvironmentCatID, CommandBarName, CommandID) -> CommandBarButton   dispid 11
```

`ISEAddInEx.SetAddInInfoEx` (dispid 12) troca o `InstanceHandle` (um HINSTANCE nativo, que um assembly gerenciado não tem) por `ResourceFilename`: é a forma amigável ao .NET. ⚠️ `SetAddInInfo` recebe `CommandIDs` como `[in,out] SAFEARRAY(int)*`: entra com os seus IDs e volta com os que o **SE atribuiu**. Por `Type.InvokeMember` é preciso marcar as posições no `ParameterModifier`, senão os IDs de volta se perdem em silêncio (Capítulo 3). Em `ISEAddInEvents.OnCommandUpdateUI` (dispid 1610678274), `CommandFlags` e `BitmapID` são `[in,out]`: em C# são **`ref`**, não `out`, ou o que o SE mandou é descartado. O framework da comunidade já cuida disso tudo.

#### Chaves do registro, lidas de dois add-ins reais ✅

```
HKCR (ou HKCU\SOFTWARE\Classes)\CLSID\{SEU-GUID}
  (default)             = nome do add-in
  \InprocServer32
      (default)         = a DLL hospedeira (mscoree.dll no .NET Framework; ver 10.10)
      ThreadingModel    = Both
  \ProgId               (default) = Seu.ProgId
  \Implemented Categories\{26B1D2D1-2B03-11d2-B589-080036E8B802}   <- CATID de add-in do SE
  \Environment Categories\{BAD41B8D-18FF-42c9-9611-8A00E6921AE8}   <- em que ambientes
  \Summary
      409               = um texto de exibição

HKCU\SOFTWARE\Siemens\Solid Edge\Version 226\AddIns\{SEU-GUID}
  (default)             = o nome que aparece no gerenciador de Add-Ins
  AutoConnect           = 1   (DWORD)
  Cookie                = DWORD
```

Fatos medidos que não são óbvios:

- `{26B1D2D1-...}` **não** está em `HKCR\Component Categories`. Ninguém o descreve; o SE só procura a chave. Uma categoria formalmente não declarada é normal aqui.
- `{62C8FE65-...}` é ".NET Category", artefato do `regasm`; **não** é exigência do SE.
- **`Cookie` não é aleatório: é o primeiro DWORD do seu próprio CLSID** (verificado em três add-ins: `7A3C1E44` dá 2 050 760 260, `F9195FE9` dá 4 179 189 737, `B8F2B1E6` dá 3 102 912 998). O SE escreve, mas é derivado. **Ver o `Cookie` certo prova só que o SE LEU o seu registro, não que carregou o add-in.**
- A chave `AddIns` existe **só no HKCU**, nunca no HKLM. Add-ins são por usuário, então o registro inteiro dispensa elevação.
- **`Summary\409` não é o que o gerenciador mostra.** Mesmo com `Summary\409 = "SE-API-Recon Probe"`, o SE gravou `"Sem Titulo"` no `(default)` de `AddIns`. A evidência aponta para **`ISEAddIn.Description`**, escrita pelo próprio add-in no `OnConnection`: um add-in que nunca conecta aparece como "sem título". Defina `Description` no `OnConnection`.

### 10.3 O ciclo de vida

![Ciclo de vida de um add-in de ribbon](livro-api-se/img/cap10-ciclo-addin.svg)

*Instalação (copia e registra), carga dentro do SE (preguiçosa), clique e fechamento. Cada caixa tem um ponto de log para você saber onde o fluxo parou.*

Na ordem, no AutoEDM (`src/AutoEDM.AddIn/ElectrodeAddIn.cs`) ✅:

1. **Construtor.** Registre uma linha de log aqui também: separa "o SE nunca instanciou a classe" de "instanciou mas nunca chamou `OnConnection`". Sem isso, um log vazio é ambíguo.
2. **`OnConnection(application, ConnectMode, AddInInstance)`.** Primeira coisa: chame `base.OnConnection(...)`. Depois, `AddInEx.GuiVersion = N`, guarde o `Application`, abra o log, **carimbe o build carregado** (10.5) e suba o que for preciso. No AutoEDM é também aqui que se religa a ponte MCP, se o config pedir.
3. **`OnConnectToEnvironment(environment, firstTime)`.** Chamado quando um ambiente do SE ativa. O AutoEDM deixa vazio; a ribbon é criada por `OnCreateRibbon`.
4. **`OnCreateRibbon(controller, environmentCategory, firstTime)`.** `controller.Add<MinhaRibbon>(environmentCategory, firstTime)`: o framework instancia a sua classe `Ribbon` por categoria de ambiente.
5. **`OnDisconnection(modo)`.** Desligue o que subiu (a ponte), feche o log, zere as referências (`App = null`). Faça isso **antes** do log fechar, para o encerramento ainda ser registrado.

⚠️ **O add-in é carregado de forma PREGUIÇOSA.** Medido num SE 2026 recém-iniciado, sem documento aberto: **nenhuma DLL de add-in gerenciado estava na lista de módulos do `Edge.exe`**, nem de terceiros, nem da Siemens; só `mscoree.dll` e `mscoreei.dll`. Ao criar um documento, o add-in conectou e escreveu o log. Remedido no SE 2023 (223.00.13.05): 90 s sem log, embora `Application.AddIns` já listasse o add-in com `Connect = True` (isso é o `AutoConnect` do registro, **não** "carregado"); `Documents.Open` de uma montagem disparou o `OnConnection` na hora. Duas consequências:

- **Log vazio logo após abrir o SE não prova defeito.** Abra um documento antes de concluir.
- Tudo que o add-in sobe sozinho no `OnConnection` (um pipe, um servidor, um timer) **não existe** até o primeiro documento abrir. Um script que reinicia o SE e espera esse serviço responder precisa abrir um documento primeiro.

#### Receita 10.3 — um add-in mínimo, completo (pacote `SolidEdge.Community.AddIn`)

Três arquivos e um `.csproj`. O padrão é o do AutoEDM (`SolidEdge.Community.AddIn` 219.0.0, que traz `Interop.SolidEdge` e compila sem o SE instalado).

**`HelloAddIn.csproj`**

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <TargetFramework>net472</TargetFramework>
    <RootNamespace>Livro.HelloAddIn</RootNamespace>
    <AssemblyName>Livro.HelloAddIn</AssemblyName>
    <PlatformTarget>x64</PlatformTarget>     <!-- SE 2023/2026 são x64: o add-in in-process também -->
    <Platforms>x64;AnyCPU</Platforms>
    <ComVisible>false</ComVisible>           <!-- ComVisible por tipo, via atributo na classe -->
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="Microsoft.CSharp" /> <!-- dynamic -->
    <Reference Include="System.Windows.Forms" />
    <PackageReference Include="SolidEdge.Community.AddIn" Version="219.0.0" />
  </ItemGroup>
  <ItemGroup>
    <EmbeddedResource Include="Ribbon.xml" /> <!-- vira o recurso "Livro.HelloAddIn.Ribbon.xml" -->
  </ItemGroup>
</Project>
```

**`Ribbon.xml`** (o `id` de cada botão é o `CommandId` que chega no clique)

```xml
<?xml version="1.0" encoding="utf-8" ?>
<ribbon xmlns="http://github.com/SolidEdgeCommunity/SolidEdge/Ribbon">
  <tab name="Livro">
    <group name="Olá">
      <button id="1" size="large" label="Olá, SE"
              screentip="Mostra o documento ativo"
              supertip="Mostra o nome e o tipo do documento ativo. Funciona em qualquer ambiente."
              showLabel="true" />
    </group>
  </tab>
</ribbon>
```

**`HelloAddIn.cs`**

```csharp
using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SolidEdgeCommunity.AddIn;

namespace Livro.HelloAddIn
{
    [ComVisible(true)]
    [Guid("0C1B7E57-6A52-4D0B-9E55-3F2D7B6A1C01")]     // gere o SEU: Guid.NewGuid()
    [ProgId("Livro.HelloAddIn")]
    public class HelloAddIn : SolidEdgeCommunity.AddIn.SolidEdgeAddIn
    {
        public static HelloAddIn Current { get; private set; }
        public SolidEdgeFramework.Application App { get; private set; }

        static readonly string LogFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Livro", "hello.log");

        public HelloAddIn() { Log("ctor: o SE instanciou a classe"); }   // separa "nunca instanciou" de "nunca conectou"

        public override void OnConnection(SolidEdgeFramework.Application application,
            SolidEdgeFramework.SeConnectMode ConnectMode, SolidEdgeFramework.AddIn AddInInstance)
        {
            base.OnConnection(application, ConnectMode, AddInInstance);
            AddInEx.GuiVersion = 1;            // SOBE sempre que o layout da ribbon mudar (10.4)
            try { AddInInstance.Description = "Livro: Olá, SE"; } catch { }   // o que o gerenciador mostra

            Current = this;
            App = application;
            // Carimbo: caminho COMPLETO + data da DLL que de fato carregou (10.5).
            var asm = typeof(HelloAddIn).Assembly;
            Log($"OnConnection modo={ConnectMode} | {asm.Location} @ {File.GetLastWriteTime(asm.Location):yyyy-MM-dd HH:mm:ss}"
                + $" | SE {(string)((dynamic)application).Version}");
        }

        public override void OnConnectToEnvironment(SolidEdgeFramework.Environment environment, bool firstTime) { }

        public override void OnCreateRibbon(RibbonController controller, Guid environmentCategory, bool firstTime)
            => controller.Add<HelloRibbon>(environmentCategory, firstTime);

        public override void OnDisconnection(SolidEdgeFramework.SeDisconnectMode DisconnectMode)
        {
            Log($"OnDisconnection modo={DisconnectMode}");
            App = null;                         // NÃO libere o Application: não é seu
            Current = null;
        }

        internal static void Log(string line)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
                File.AppendAllText(LogFile, DateTime.Now.ToString("HH:mm:ss.fff ", CultureInfo.InvariantCulture) + line + Environment.NewLine);
            }
            catch { /* log é conforto, nunca motivo de erro dentro do SE */ }
        }

        // regasm chama estes (com /codebase); o registrador HKCU de 10.5 escreve as mesmas chaves à mão.
        [ComRegisterFunction]
        public static void OnRegister(Type t)
        {
            var settings = new RegistrationSettings(t) { Enabled = true };
            settings.Environments.Add(SolidEdgeSDK.EnvironmentCategories.AllDocumentEnvrionments);   // "Envrionments": assim mesmo no pacote
            settings.Titles.Add(CultureInfo.GetCultureInfo(1046), "Livro — Olá, SE");
            settings.Summaries.Add(CultureInfo.GetCultureInfo(1046), "Exemplo do livro.");
            Register(settings);
        }

        [ComUnregisterFunction]
        public static void OnUnregister(Type t) => Unregister(t);
    }

    public class HelloRibbon : Ribbon
    {
        const int CmdOla = 1;                       // = id do botão no Ribbon.xml

        public HelloRibbon()
        {
            LoadXml(System.Reflection.Assembly.GetExecutingAssembly(), "Livro.HelloAddIn.Ribbon.xml");
        }

        public override void OnControlClick(RibbonControl control)
        {
            switch (control.CommandId)
            {
                case CmdOla: Ola(); break;
            }
        }

        // Handler FINO: lê o contexto, chama o núcleo, nunca deixa exceção subir ao SE.
        static void Ola()
        {
            try
            {
                dynamic app = HelloAddIn.Current?.App;
                dynamic doc = app?.ActiveDocument;
                if (doc == null) { MessageBox.Show("Nenhum documento ativo.", "Livro"); return; }
                string msg = $"{(string)doc.Name}  (Type = {(int)doc.Type})";
                HelloAddIn.Log("clique: " + msg);
                MessageBox.Show(msg, "Livro — Olá, SE");
            }
            catch (Exception ex)
            {
                HelloAddIn.Log("ERRO: " + ex);
                MessageBox.Show("Não foi possível executar.\n\n" + ex.GetBaseException().Message, "Livro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
```

**Checagem, em ordem.** (1) `dotnet build -c Release -p:Platform=x64` compila. (2) Registre e copie as DLLs (10.5). (3) Abra o SE **e um documento**; o log tem de ter `ctor`, depois `OnConnection ...` com o caminho da pasta de deploy. (4) Há uma aba "Livro" com o botão "Olá, SE"; o clique mostra o nome do documento e escreve `clique: ...` no log. Se a aba não aparece mas `OnConnection` está no log: veja 10.4. Se nem o `ctor` aparece: o SE não instanciou (registro, `CodeBase`, x64, ou SE ainda sem documento).

### 10.4 O `GuiVersion`: esquecer de subir = ribbon velha

O SE **guarda em cache o layout da ribbon por add-in**. Ele só reconstrói quando o `GuiVersion` (`ISEAddIn.GuiVersion`, `AddInEx.GuiVersion` no framework) muda. Regra do AutoEDM: **incremente sempre que mudar a ribbon**; hoje está em **31** (`ElectrodeAddIn.cs`).

⚠️ Sintoma medido (AutoEDM, 2026-11-09), de algo que nem parece relacionado: um botão **NOVO** aparece **sem rótulo** e com o ícone genérico, ou no grupo errado, ou não aparece. O SE manteve o layout em cache e só encaixou o id novo. Outro caso: `supertip`/`screentip` vivem no **mesmo XML em cache**, então uma mudança só de texto também exige a subida.

Outras armadilhas ✅ que moram aqui:

- Um botão cujo `imageId` não existe no recurso Win32 `.res` mostra só o rótulo, **sem erro**.
- **IDs duplicados ao fundir branches (2026-10-10).** Os ids de comando são inteiros declarados **duas vezes**: nas constantes C# e no `Ribbon.xml`. Duas branches que pegaram "o próximo id livre" (ambas 26) geram conflito **no C#, mas não no XML**: o git junta as duas linhas `<button id="26">` em silêncio e um botão para de responder. A cada merge, liste os ids do XML (`grep 'button id='`) e renumere antes de compilar; e suba o `GuiVersion` acima do **maior** das duas branches. Os ids 6, 8, 9, 13, 15 e 24 do AutoEDM estão **aposentados** (viraram ferramentas MCP): não os reuse sem pensar.
- **Ícones** vêm de recursos Win32 `RT_BITMAP` **embutidos na DLL**: o SE chama `AddIn.SetAddInInfo(hInstance, …)` e o `imageId` do XML é o ID do bitmap. `RibbonControl` **não** tem propriedade de imagem .NET. Embuta com `<Win32Resource>icons.res</Win32Resource>` no `.csproj` (substitui o recurso de versão padrão). Sem `rc.exe`, o AutoEDM monta o `.res` à mão (`tools/make_ribbon_res.ps1`: um `RESOURCEHEADER` nulo e, por bitmap, um header com tipo ordinal `2` = `RT_BITMAP`, nome ordinal = `imageId` e o **DIB**, ou seja, um BMP do `System.Drawing` sem os 14 bytes do `BITMAPFILEHEADER`, alinhado em DWORD). Dá para conferir sem o SE: o compilador C# **rejeita um `.res` malformado** na compilação, e `FindResource(hMod, id, RT_BITMAP)` confirma que os bitmaps estão lá. Quem decide o render final (tamanho, transparência) é o SE.

### 10.5 A pasta de deploy: o SE não lê o `bin`

![Armadilha da pasta de deploy](livro-api-se/img/cap10-pasta-deploy.svg)

*O `dotnet build` grava em `bin\...`; o registro aponta para `%LOCALAPPDATA%\AutoEDM\addin`. Sem o passo do meio, o SE segue rodando a DLL antiga.*

**O SE carrega da pasta de DEPLOY, não de `bin\Debug`; um `dotnet build` sozinho não muda NADA do que o SE vê.** O registrador copia as DLLs para uma pasta estável (`%LOCALAPPDATA%\<app>\addin\`) e aponta o `CodeBase` do HKCU (`CLSID\...\InprocServer32\CodeBase`) para lá. Assim o SE trava a cópia **do deploy**, e você pode recompilar com o SE aberto. Para **atualizar**, o ritual é:

1. **Feche o SE por completo** (o processo `Edge.exe`, não só o documento).
2. Compile.
3. Rode o deploy (ele recopia as DLLs novas).
4. Reabra o SE (e um documento, por causa da carga preguiçosa).

Pular o passo 3 significa que o SE roda o assembly **antigo**, e isso se disfarça de "minha correção não fez nada". Já consumiu várias rodadas de teste no AutoEDM, inclusive uma (2026-09-04) em que o log lido era o da DLL anterior. Faça o ritual **até para uma mudança só de código** (o `GuiVersion` é outro assunto: só quando muda o layout).

**Carimbe o build no log, com o CAMINHO.** Logar só `AutoEDM.AddIn.dll @ 2026-09-04 12:08:44` não distingue um build novo de um velho a quem lê o log, porque é preciso já saber de que pasta ele veio. Registre `assembly.Location` **completo** e a data de escrita, para que "este log é do binário velho" salte aos olhos. O AutoEDM faz isso no `OnConnection` para a DLL do add-in e a do núcleo, mais a versão informacional (`AssemblyVersion` fica fixa em 1.0.0.0 por causa do registro COM; a versão do pacote vai em `InformationalVersion`):

```csharp
static string One(System.Reflection.Assembly a)
{
    try { return $"{a.Location} @ {System.IO.File.GetLastWriteTime(a.Location):yyyy-MM-dd HH:mm:ss}"; }
    catch { return a?.GetName()?.Name ?? "?"; }
}
// no OnConnection:  Log.Info("Build carregado: " + One(typeof(ElectrodeAddIn).Assembly) + " | " + One(typeof(MeuNucleo).Assembly));
```

**Um comando para o laço.** `tools/deploy-dev.ps1` faz: (1) **recusa rodar** se `Get-Process Edge` achar o SE aberto, (2) compila, (3) copia só as DLLs do próprio app, (4) imprime as datas. Vira um ritual de quatro passos, fácil de fazer pela metade, num comando que não tem meia-volta. Só os assemblies do app precisam ser copiados; as dependências (Interop, Community, `System.*`) não mudam. Núcleo do script:

```powershell
# deploy-dev.ps1 (resumo; o real: tools\deploy-dev.ps1)
$se = @(Get-Process -Name 'Edge' -ErrorAction SilentlyContinue)           # Edge.exe = Solid Edge
if ($se.Count -gt 0) { throw "Feche o Solid Edge antes (PID $($se.Id -join ', '))." }
dotnet build $proj -c Debug --nologo -v m
if ($LASTEXITCODE -ne 0) { throw "A compilação falhou — nada foi copiado." }
$out = Join-Path $repo 'src\AutoEDM.AddIn\bin\Debug\net472'
foreach ($f in 'AutoEDM.AddIn.dll','AutoEDM.Core.dll','AutoEDM.AddIn.pdb','AutoEDM.Core.pdb') {
    $src = Join-Path $out $f
    if (Test-Path $src) { Copy-Item $src (Join-Path $Target $f) -Force }
}
Get-ChildItem $Target -Filter 'AutoEDM.*.dll' | Select-Object Name, LastWriteTime | Format-Table
```

⚠️ Num PC sem PowerShell 7, o `pwsh` pode nem existir: use `powershell -ExecutionPolicy Bypass -File tools\deploy-dev.ps1`. Se salvar scripts `.ps1` com acentos, grave em **UTF-8 com BOM** (o Windows PowerShell 5.1 lê script sem BOM como ANSI e quebra caminhos com "ç/õ").

**Registro sem administrador.** COM e o SE leem `HKCU\Software\Classes` **antes** do `HKLM`, então uma ferramenta pequena escreve as mesmas chaves do `regasm` sem elevação (o `regasm` não tem modo HKCU: escreva à mão). O `AutoEDM.Register` (`src/AutoEDM.Register/Program.cs`) faz: copia **tudo menos `.pdb`** do diretório de build para o deploy (inclusive o `Register.exe`, para poder desinstalar dali), **recusa-se** a dizer "instalado" se a DLL principal não pôde ser sobrescrita (o pior desfecho seria "sucesso" e o SE rodando a versão velha), e grava:

```csharp
// resumo do Register.exe (net472) — t = typeof(MeuAddIn); deployedDll = %LOCALAPPDATA%\<app>\addin\<dll>
using (RegistryKey classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes"))
using (RegistryKey k = classes.CreateSubKey(@"CLSID\" + t.GUID.ToString("B").ToUpperInvariant()))
{
    k.SetValue(null, "Meu add-in");
    using (RegistryKey ip = k.CreateSubKey("InprocServer32"))
    {
        ip.SetValue(null, "mscoree.dll");                     // o shim do .NET Framework (CLR 4)
        ip.SetValue("ThreadingModel", "Both");
        ip.SetValue("Class", t.FullName);
        ip.SetValue("Assembly", t.Assembly.FullName);
        ip.SetValue("RuntimeVersion", typeof(object).Assembly.ImageRuntimeVersion);   // v4.0.30319
        ip.SetValue("CodeBase", "file:///" + deployedDll.Replace('\\', '/'));          // ONDE o SE carrega
    }
    using (RegistryKey pk = k.CreateSubKey("ProgId")) pk.SetValue(null, t.FullName);
    k.SetValue("AutoConnect", 1, RegistryValueKind.DWord);
    k.CreateSubKey(@"Implemented Categories\" + new Guid(SolidEdgeSDK.CATID.SolidEdgeAddIn).ToString("B").ToUpperInvariant()).Dispose();
    k.CreateSubKey(@"Environment Categories\" + SolidEdgeSDK.EnvironmentCategories.AllDocumentEnvrionments.ToString("B").ToUpperInvariant()).Dispose();
}
```

(O AutoEDM grava ainda uma subchave de versão espelhando `Class`/`Assembly`/`RuntimeVersion`/`CodeBase`, e a `ProgId\CLSID`; veja o arquivo.) Para remover: `Registry.CurrentUser...DeleteSubKeyTree` das chaves `CLSID\{guid}` e `ProgId`. **Checagem:** `reg query "HKCU\Software\Classes\CLSID\{SEU-GUID}\InprocServer32" /v CodeBase` mostra o caminho do **deploy**, e esse arquivo existe e tem a data do seu build.

### 10.6 O handler fino: casca sobre o núcleo

A regra do AutoEDM, repetida no `CLAUDE.md` do projeto: **handler de botão é casca fina**: lê UI e seleção e chama o núcleo. A razão é prática: a mesma lógica é chamada pelo botão, pela ponte MCP e pelos testes, e dentro do `OnControlClick` você não consegue testá-la sem o SE. O esqueleto real:

```csharp
// ElectrodeRibbon.cs (resumo)
public override void OnControlClick(RibbonControl control)
{
    // Rede de segurança: o botão já devia estar cinza no ambiente errado, mas o estado pode estar
    // uma batida atrasado. O clique confere de novo e EXPLICA em vez de estragar a peça.
    if (!AllowedHere(control.CommandId, explain: true)) return;

    switch (control.CommandId)
    {
        case CmdCriarEletrodos: CriarEletrodos(); break;
        case CmdDesenho2D:      Desenho2D();      break;
        // ...
    }
}

// O wrapper comum: confere o pré-requisito, conecta, loga início/fim e engole QUALQUER exceção
// em Fail() — nenhuma exceção sobe para o Solid Edge por esquecimento de try/catch.
private void Run(int commandId, Action<SolidEdgeConnector, dynamic, ElectrodeParams> body)
{
    CommandSpec spec = Specs[commandId];
    if (!AllowedHere(commandId, explain: true)) return;
    dynamic app = ElectrodeAddIn.Current?.App;
    dynamic doc = null;
    try { doc = app?.ActiveDocument; } catch { }
    if (app == null || doc == null) { MessageBox.Show("Nenhum documento ativo.", "AutoEDM"); return; }
    try
    {
        Log.Info($"===== {spec.Title} (add-in) =====");
        body(SolidEdgeConnector.Attach(app), doc, LoadParams());
        Log.Info($"===== FIM ({spec.Title}) =====");
    }
    catch (Exception ex) { Fail(spec.Title.ToLowerInvariant(), ex); }   // mostra o caminho do log ao usuário
}
```

Exemplo de botão que é só casca: o "Des. 2D" abre a janela de escolha (Torno × Chaparia), confere se a peça foi salva, e entrega a `AutoEDM.Drawing.TurnedDrawingBuilder.Create(app, doc, profile, plan, options)` ou a `SheetMetalDrawingBuilder.Create(app, doc)`, do Capítulo 9. O builder devolve um resultado (`Summary`, `Failed`), e o botão só o exibe. Esse é o ponto: **a lógica de desenho não sabe que existe uma ribbon.**

Mais três regras que o AutoEDM aprendeu ✅:

- **Caixas de diálogo na carga são ruins.** Subir algo no `OnConnection` (a ponte MCP, no `McpAutoStart`) é **sem diálogo**: um `MessageBox` ali seria uma janela a cada abertura do SE.
- **Nunca troque o ambiente nas costas do usuário.** A troca síncrono ↔ ordenado reconstrói o corpo e mata as faces que você já leu. O comando **declara** o ambiente que exige; no ambiente errado o botão fica cinza (10.7).
- **Para trazer trabalho de outra thread para a do SE**, use um controle oculto como trampolim. O laço do pipe da ponte MCP roda numa thread de fundo; tocar COM de lá atravessa apartamento (é a receita do `RPC_E_CALL_REJECTED` intermitente). O `McpBridgeHost` cria um `Control` **na thread do SE** (e força o `.Handle` na hora, senão o `BeginInvoke` depois levanta `InvalidOperationException`) e despacha cada pedido com `BeginInvoke`, com teto de espera de 5 minutos para o agente receber "o SE está ocupado" em vez de ficar pendurado. Funciona porque o SE bombeia mensagens.

### 10.7 Botão cinza quando o documento não serve

Todo comando tem pré-requisitos: tipo de documento e, numa peça, **em qual ambiente de modelagem** (`ModelingMode`: 1 síncrono, 2 ordenado) as features moram. Imponha-os na **ribbon**, não só dentro do comando: um botão cinza diz "aqui não" **antes** de você se comprometer; um diálogo depois do clique só pede desculpas. Mantenha **os dois** (o estado pode estar uma batida velho).

- **Uma tabela só, indexada por `CommandId`** (título + tipo de documento + `ModelingMode`), lida tanto pelo clique quanto pela lógica de habilitar. Espalhar a checagem pelos comandos é como um deles acaba "ajudando" ao trocar o ambiente em vez de recusar. No AutoEDM é o `Specs` (`ElectrodeRibbon.cs`, perto do fim): "Criar Base" exige peça **síncrona**; "Aplicar GAP", "Refrigeração", "Alojamento de O'ring" exigem peça **ordenada**; "Criar eletrodos" exige montagem em qualquer ambiente.
- **`RibbonControl.Enabled` é uma auto-propriedade comum.** O SE pergunta o estado do comando ao add-in por `ISEAddInEventsEx.OnCommandUpdateUI` enquanto a aba está visível, e o framework responde com o que `Enabled` valer **naquele instante**. A classe base implementa a interface de forma explícita: **não há callback seu para ligar**. Então mantenha o valor fresco: um `System.Windows.Forms.Timer` (~750 ms) que percorre `Ribbon.Controls`, reavalia cada comando e atribui `Enabled`. Dentro do SE esse timer roda na thread STA do próprio SE: a leitura COM não precisa de marshaling.
- O tique tem de ser **barato, protegido contra reentrada e engolir tudo**: ler `ActiveDocument.Type` e `.ModelingMode` basta; um tique não pode empilhar sobre um lento; uma exceção nunca pode aparecer dentro do SE. No pior caso o botão fica clicável, e a checagem do clique cobre.
- Diga o requisito no **supertip** ("exige modelagem ORDENADA") para o botão cinza se explicar no hover.

#### Receita 10.7 — botão que só liga na peça ordenada

Acrescente à `HelloRibbon` da 10.3 (e um segundo botão `id="2"` no XML, com `GuiVersion = 2`):

```csharp
public class HelloRibbon : Ribbon
{
    const int CmdOla = 1;
    const int CmdSoOrdenada = 2;            // só faz sentido em PEÇA em modelagem ORDENADA

    // id do comando -> (tipo de documento exigido, modelagem exigida; 0 = qualquer)
    static readonly System.Collections.Generic.Dictionary<int, int[]> Requisitos =
        new System.Collections.Generic.Dictionary<int, int[]>
        {
            { CmdSoOrdenada, new[] { 1 /*igPartDocument*/, 2 /*ordenado*/ } },
        };

    readonly Timer _relogio;
    bool _atualizando;

    public HelloRibbon()
    {
        LoadXml(System.Reflection.Assembly.GetExecutingAssembly(), "Livro.HelloAddIn.Ribbon.xml");
        _relogio = new Timer { Interval = 750 };                  // System.Windows.Forms.Timer
        _relogio.Tick += (s, e) => AtualizarEstados();
        _relogio.Start();
    }

    static bool Permitido(int commandId)
    {
        int[] req;
        if (!Requisitos.TryGetValue(commandId, out req)) return true;       // sem pré-requisito
        dynamic app = HelloAddIn.Current?.App;
        dynamic doc = null;
        try { doc = app?.ActiveDocument; } catch { }
        if (doc == null) return false;
        int tipo = -1; try { tipo = (int)doc.Type; } catch { }
        if (tipo != req[0]) return false;
        if (req[1] == 0) return true;
        int modo = 0; try { modo = (int)doc.ModelingMode; } catch { }       // 1 síncrono, 2 ordenado
        return modo == req[1];
    }

    void AtualizarEstados()
    {
        if (_atualizando) return;               // um tique lento não empilha o próximo
        _atualizando = true;
        try
        {
            foreach (RibbonControl c in Controls)
            {
                bool ok = Permitido(c.CommandId);
                if (c.Enabled != ok) c.Enabled = ok;
            }
        }
        catch { /* estado de botão é conforto, nunca motivo de erro dentro do SE */ }
        finally { _atualizando = false; }
    }

    public override void OnControlClick(RibbonControl control)
    {
        if (!Permitido(control.CommandId))      // rede de segurança: o estado pode estar uma batida velho
        {
            MessageBox.Show("Este comando exige uma PEÇA em modelagem ORDENADA.", "Livro");
            return;
        }
        switch (control.CommandId)
        {
            case CmdOla: /* ... como na 10.3 ... */ break;
            case CmdSoOrdenada: MessageBox.Show("Peça ordenada: pode continuar.", "Livro"); break;
        }
    }
}
```

**Checagem.** Abra uma peça **síncrona**: o botão 2 fica cinza em até ~1 s. Passe a peça para **ordenado** (Ferramentas, no SE): o botão acende sozinho, sem fechar nada. Abra uma montagem: cinza de novo. Se o botão **nunca** acende ou apaga, o relógio não está rodando na thread do SE (você construiu a ribbon em outra thread?) ou o `Controls` está vazio no construtor (o `LoadXml` vem antes do `Timer`).

⚠️ A leitura é de **estado de documento**, que é o que muda por clique; a exceção engolida no tique significa que um erro de leitura vira "botão como estava", sem aviso. Se o botão parece travado, logue a exceção uma vez em vez de engoli-la sempre.

### 10.8 Diálogos que deixam o usuário clicar no SE; pegar ARESTA

Um `ShowDialog()` **modal** congela o SE: com ele aberto, nada do modelo pode ser clicado. Serve para um diálogo de parâmetros; é fatal para um fluxo "escolha uma face, depois uma aresta". Para esses, mostre o formulário **modeless** com `Show()` ✅:

- Ele roda na thread STA do SE, e o SE continua bombeando mensagens; as chamadas COM dos handlers do formulário estão no apartamento certo, como nos diálogos modais.
- **Guarde a instância num campo estático.** Um `Form` modeless que sai de escopo é coletado e **some da tela sem erro algum**. Zere o campo em `FormClosed`; num segundo clique no botão, traga o existente para a frente (`BringToFront()`/`Activate()`) em vez de abrir outro.
- `TopMost = true` e `ShowInTaskbar = false` fazem o formulário se comportar como paleta de ferramentas, e não sumir atrás da janela do SE ao clicar no modelo.
- Leia as escolhas de `Document.SelectSet` num clique de botão; lembre que o item do `SelectSet` pode não ser a `Face`/`Edge` crua: tente `.Object` (Capítulo 7).
- O comando da ribbon retorna logo após o `Show()`: um log "FIM" imediatamente depois é mentira. Registre o fim no `FormClosed`.

**O `SelectSet` NUNCA entrega uma `Edge` no ambiente de peça.** O que é "localizável" é decidido pelo **comando ativo**; com a ferramenta Selecionar do SE ativa, só entram faces, features e planos. O padrão "selecione antes, depois aperte o botão" funciona para face e **nunca** para aresta. A saída é rodar **seu próprio comando** com filtro de localização, exatamente como os recursos do SE fazem (`src/AutoEDM.AddIn/UI/SePicker.cs`) ✅:

```csharp
_cmd = app.CreateCommand((int)seCmdFlag.seNoDeactivate);          // = 2: sobrevive à troca de foco
_cmd.Start();
((SolidEdgeFramework.DISECommandEvents_Event)_cmd).Terminate += onTerminate;   // Esc / outro comando
_mouse = _cmd.Mouse;
_mouse.WindowTypes = 1;                                           // janelas de modelo (sem enum no interop)
_mouse.LocateMode = (int)seLocateModes.seLocateQuickPick;         // = 2
_mouse.ClearLocateFilter();
_mouse.AddToLocateFilter((int)seLocateFilterConstants.seLocateEdge);   // = 31; face = 32
((SolidEdgeFramework.DISEMouseEvents_Event)_mouse).MouseClick += onClick;
// void onClick(short btn, short shift, double x, double y, double z, object window, int keyPointType, object graphic)
//   `graphic` É o objeto COM localizado (Face/Edge): passe direto para os leitores de geometria.
// Terminar a etapa: desassine, ClearLocateFilter(), _cmd.Done = true, solte os RCWs.
```

- As interfaces `_Event` carregam `[ComEventInterface]`, então basta **converter o RCW e usar `+=`**: sem `IConnectionPoint.Advise` manual. **Guarde o delegate num campo**: é com ele que você desassina.
- **Nunca derrube o comando dentro do próprio `MouseClick`.** Saia primeiro (`Control.BeginInvoke`) e só então pare.
- Dentro de um comando do add-in, só `seLocateQuickPick` (2) funciona bem: `seSmartLocate` (0) dispara `MouseClick` com `graphic == null`; `seLocateSimple` (1) nem dispara (o clique cai no Selecionar nativo, que pega a ocorrência inteira). O QuickPick **não conhece profundidade**: o pré-realce acende a peça de TRÁS. Para "a face que o usuário vê", o AutoEDM decide sozinho com o raio da câmera (`Window.View.GetCamera` + `Body.FacesByRay`).
- ⚠️ O `(x, y, z)` do `MouseClick` **não é um ponto sob o cursor**. O ponto sob o cursor sai do **pixel**: `Cursor.Position` → `ScreenToClient(Window.DrawHwnd)` (a janela de DESENHO, não `hWnd`) → `View.TransformDCToModel(x, y, [out] X, Y, Z)` em metros.
- Realce o que foi escolhido com `Document.HighlightSets.Add()` → `AddItem` / `Color` (COLORREF `r | g<<8 | b<<16`) / `Draw`, e fale com o usuário por `Application.StatusBar`.

### 10.9 Eventos: o que chega e as duas condições

Um evento é o SE chamando **você**. Dois fatos da API e uma regra que dá a dor de cabeça. Medido no SE 2026 ✅ (`references/draft-properties-events.md`):

- `Application.ApplicationEvents` (dispid 75). O objeto vivo se declara do tipo **`Application`**: a co-classe `Application` implementa as interfaces de evento; não existe outro objeto "ApplicationEvents" para procurar.
- A interface de origem é `ISEApplicationEvents` e, nos interops, o par **`ISEApplicationEvents_Event`** (com os `event`) + um **delegate** por evento. O `interop.SolidEdgeFrameworkLib.dll` que acompanha o SE traz **230** delegates de evento (espaço de nomes `SolidEdge.Framework.Interop`); o pacote `Interop.SolidEdge` 219 traz o mesmo nome em `SolidEdgeFramework` (conferido por reflexão no `Interop.SolidEdge.dll` 219: `ISEApplicationEvents_Event` tem o `event AfterNewDocumentOpen` do tipo `ISEApplicationEvents_AfterNewDocumentOpenEventHandler(object theDocument)`).

![Eventos: duas condições](livro-api-se/img/cap10-eventos.svg)

*A cadeia do evento e as duas condições. Faltando qualquer uma, o evento "não dispara" e nada avisa.*

#### Os 16 eventos de `ISEApplicationEvents`

| dispid | evento | parâmetros |
|---|---|---|
| 1610678272 | `AfterActiveDocumentChange` | `theDocument` |
| 1610678273 | `AfterCommandRun` | `int theCommandID` |
| 1610678274 | `AfterDocumentOpen` | `theDocument` |
| 1610678275 | `AfterDocumentPrint` | `theDocument, int hDC, double* ModelToDC, int* Rect` |
| 1610678276 | `AfterDocumentSave` | `theDocument` |
| 1610678277 | `AfterEnvironmentActivate` | `theEnvironment` |
| **1610678278** | **`AfterNewDocumentOpen`** (testado) | `theDocument` |
| 1610678279 | `AfterNewWindow` | `theWindow` |
| 1610678280 | `AfterWindowActivate` | `theWindow` |
| 1610678281 | `BeforeCommandRun` | `int theCommandID` |
| 1610678282 | `BeforeDocumentClose` | `theDocument` |
| 1610678283 | `BeforeDocumentPrint` | `theDocument, int hDC, double* ModelToDC, int* Rect` |
| 1610678284 | `BeforeEnvironmentDeactivate` | `theEnvironment` |
| 1610678285 | `BeforeWindowDeactivate` | `theWindow` |
| 1610678286 | `BeforeQuit` | (nenhum) |
| 1610678287 | `BeforeDocumentSave` | `theDocument` |

⚠️ `AfterDocumentPrint`/`BeforeDocumentPrint` trazem **ponteiros crus** (`double* ModelToDC`, `int* Rect`), não SAFEARRAY: são os únicos membros da interface com ponteiros e pedem cuidado próprio de marshaling. **Não testado.** Os outros 15 eventos e as outras 44 co-classes de evento (`DocumentEvents`, `FileUIEvents`, `BeforeFileSaveAsEvents`, `Command`, `Mouse`, `AddInEvents`, `ViewEvents`, `ModelRecomputeEvents`, `AssemblyRecomputeEvents`, `SketchRecomputeEvents`, `DrawingViewEvents`…) vêm só do typelib: 📘.

#### Condição 1 — assinar com o delegate tipado do interop

É o caminho prático em C#, em vez de escrever um sink COM à mão. Dá para assinar **sem referência de compilação**, por reflexão:

```csharp
object src   = app.ApplicationEvents;
Type iface   = ResolveInteropType("ISEApplicationEvents_Event");
EventInfo ev = iface.GetEvent("AfterNewDocumentOpen");
Delegate  h  = Delegate.CreateDelegate(ev.EventHandlerType, typeof(MeuHandler), nameof(MeuHandler.OnNewDoc));

ev.AddEventHandler(src, h);
try { /* ... */ }
finally { ev.RemoveEventHandler(src, h); }   // SEMPRE remova
```

A assinatura do handler tem de bater com o delegate: aqui, `void OnNewDoc(object theDocument)`. **Sempre remova**: um handler esquecido num objeto COM de nível de aplicação mantém uma referência viva.

#### Condição 2 — alguém precisa BOMBEAR mensagens

Um callback COM destinado a uma **STA** chega como **mensagem de janela**. Num console `[STAThread]` sem laço de mensagens, ele fica na fila e **nunca roda**: sem erro, sem aviso, com a cara exata de "o evento não dispara". Medido: `Documents.Add` + 3 s bombeando = **1 evento entregue**, com o documento no handler (tipo vivo `PartDocument`) ✅.

**Dentro de um add-in isso é de graça:** o SE já bombeia o próprio laço. Num `.exe` externo é por sua conta. Em WinForms/WPF o laço de UI resolve.

#### Receita 10.9 — um programa externo que recebe `AfterNewDocumentOpen`

```csharp
using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

static class EventosExe
{
    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct MSG { public IntPtr hwnd; public uint message; public UIntPtr wParam; public IntPtr lParam; public uint time; public POINT pt; }

    [DllImport("user32.dll")] static extern bool PeekMessageW(out MSG m, IntPtr h, uint min, uint max, uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG m);

    static int _recebidos;

    // Mesma assinatura do delegate: void (object theDocument).
    public static void OnNewDoc(object theDocument)
    {
        Interlocked.Increment(ref _recebidos);
        try { Console.WriteLine("AfterNewDocumentOpen: " + (string)((dynamic)theDocument).Name); }
        catch { Console.WriteLine("AfterNewDocumentOpen (documento sem Name legível)"); }
    }

    // Procura o tipo do interop pelo NOME SIMPLES nos assemblies carregados: funciona com o interop
    // que acompanha o SE (SolidEdge.Framework.Interop.*) e com o pacote Interop.SolidEdge (SolidEdgeFramework.*).
    static Type ResolveInteropType(string simpleName)
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;
            try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            var hit = types.FirstOrDefault(t => t.Name == simpleName);
            if (hit != null) return hit;
        }
        throw new InvalidOperationException(simpleName + " não está em nenhum assembly carregado: referencie um interop do SE e use um tipo dele antes.");
    }

    static void Pump(TimeSpan d)
    {
        var ate = DateTime.UtcNow + d;
        while (DateTime.UtcNow < ate)
        {
            MSG m;
            while (PeekMessageW(out m, IntPtr.Zero, 0, 0, 1 /*PM_REMOVE*/)) { TranslateMessage(ref m); DispatchMessageW(ref m); }
            Thread.Sleep(10);
        }
    }

    [STAThread]
    static int Main()
    {
        // .NET Framework: GetActiveObject existe. Em .NET 8 veja o Capítulo 2 (ele não existe lá).
        // Registre também o message filter do Capítulo 3, ou o SE rejeita chamadas enquanto ocupado.
        dynamic app = Marshal.GetActiveObject("SolidEdge.Application");

        object src   = app.ApplicationEvents;
        Type   iface = ResolveInteropType("ISEApplicationEvents_Event");
        EventInfo ev = iface.GetEvent("AfterNewDocumentOpen");
        Delegate  h  = Delegate.CreateDelegate(ev.EventHandlerType, typeof(EventosExe).GetMethod(nameof(OnNewDoc)));

        ev.AddEventHandler(src, h);
        try
        {
            dynamic doc = app.Documents.Add("SolidEdge.PartDocument");   // dispara o evento
            Pump(TimeSpan.FromSeconds(3));                                // CONDIÇÃO 2: sem isto, nada chega
            Console.WriteLine($"eventos recebidos: {_recebidos}");        // esperado: 1
            doc.Close(false);
        }
        finally { ev.RemoveEventHandler(src, h); }                        // SEMPRE
        return _recebidos == 1 ? 0 : 1;
    }
}
```

**Checagem.** `eventos recebidos: 1` e o código de saída 0. Teste o contrário **de propósito**: comente a linha `Pump(...)` e rode: o contador sai **0** e **nenhum erro aparece**. Esse é o sintoma que você vai reconhecer na vida real.

**O que pode dar errado.**

- ⚠️ *Sintoma:* evento nunca chega, sem erro. *Causa:* sem bombeamento de mensagens (ou thread MTA). *Correção:* `[STAThread]` + `Pump`, ou o laço de UI do WinForms/WPF.
- ⚠️ *Sintoma:* `ResolveInteropType` não acha o tipo. *Causa:* o assembly do interop nem foi carregado (nada o referencia ainda). *Correção:* referencie o interop e toque num tipo dele (`typeof(SolidEdgeFramework.Application)`) antes.
- ⚠️ *Sintoma:* o handler roda mas a referência ao documento morre depois. *Causa:* proxies COM morrem após uma operação (Capítulo 3). *Correção:* no handler, leia o que precisa **na hora** e guarde só identidade (nome, caminho), nunca o proxy.
- 📘 O mesmo padrão deveria servir para `DocumentEvents`, `DrawingViewEvents` etc., mas **só `AfterNewDocumentOpen` foi medido**.

#### Eventos dentro do add-in

Dentro do add-in a condição 2 está cumprida. A 1 continua: assine o delegate e guarde-o **num campo** (é com ele que você desassina; um delegate coletado deixa o sink pendurado no ponto de conexão). O padrão de `+=` direto sobre o RCW, sem `IConnectionPoint.Advise` manual, está medido **no add-in** para os eventos de comando e de mouse (`DISECommandEvents_Event.Terminate`, `DISEMouseEvents_Event.MouseClick`: é como o `SePicker` da 10.8 funciona há meses). Para `ISEApplicationEvents_Event` dentro do add-in o padrão é o mesmo, mas **não foi medido aqui**:

```csharp
// no OnConnection (📘 não medido dentro do add-in); campo para o delegate:
SolidEdgeFramework.ISEApplicationEvents_Event _appEvents;
SolidEdgeFramework.ISEApplicationEvents_AfterNewDocumentOpenEventHandler _onNewDoc;

try
{
    _appEvents = (SolidEdgeFramework.ISEApplicationEvents_Event)application.ApplicationEvents;
    _onNewDoc = doc => Log("novo documento: " + (string)((dynamic)doc).Name);
    _appEvents.AfterNewDocumentOpen += _onNewDoc;
}
catch (Exception ex) { Log("não assinou: " + ex.GetBaseException().Message); }

// no OnDisconnection: desassine.
try { if (_appEvents != null && _onNewDoc != null) _appEvents.AfterNewDocumentOpen -= _onNewDoc; } catch { }
```

Os eventos de **comando da ribbon** não são `ISEApplicationEvents`: o clique chega por `ISEAddInEvents.OnCommand(CommandID)` (que o framework traduz para `OnControlClick`) e o estado do botão por `OnCommandUpdateUI`. Ver 10.7.

### 10.10 Add-in em .NET 10 pelo comhost (o que se sabe)

O `InprocServer32 = mscoree.dll` pertence ao CLR 4 e **não carrega** um assembly .NET 10. O equivalente moderno é o **COM host** do SDK: `<EnableComHosting>true</EnableComHosting>` produz `MeuAddIn.comhost.dll`, e o `InprocServer32` aponta **para o comhost**, sem `Class`/`Assembly`/`RuntimeVersion` (o comhost resolve tudo pelo `.runtimeconfig.json`). **Os quatro arquivos têm de ficar juntos:** `MeuAddIn.comhost.dll`, `MeuAddIn.dll`, `MeuAddIn.runtimeconfig.json` e `MeuAddIn.deps.json`; entregar só o comhost faz a ativação falhar.

Medido ✅: um add-in `net10.0-windows` x64 construído assim **ativa corretamente**: `CoCreateInstance` funcionou, `QueryInterface(ISolidEdgeAddIn)` devolveu `S_OK`, o construtor gerenciado rodou, e o .NET 10.0.9 foi carregado **lado a lado** com o .NET Framework 4 no mesmo processo. O objeto COM em si está certo.

**Não resolvido ⚠️:** nessa máquina o SE **leu** o registro (escreveu o `Cookie`) mas depois **removeu o valor `AutoConnect`** e nunca instanciou a classe. Não se determinou se é o SE exigindo aprovação explícita de um add-in novo no gerenciador, ou uma recusa específica do comhost. Se o seu add-in .NET 10 nunca recebe `OnConnection`: (1) abra o gerenciador de Add-Ins e veja se está listado e **desmarcado**; (2) confirme se `AutoConnect=1` sobreviveu a um reinício (se o SE apagou, ele desabilitou o add-in); (3) prove o lado COM sozinho: um processo à parte faz `CoCreateInstance` do CLSID e `QueryInterface` por `{d3f30ae5-2582-11d2-baf9-080036230602}`; se funciona, o problema é a carga do SE, não a sua classe.

**Por isso o AutoEDM continua em `net472`** com o `SolidEdge.Community.AddIn` (e o `LangVersion` 7.3 do projeto do add-in); o núcleo, que não depende do SE hospedando, é que compila também para `net8.0-windows` (testes e servidor MCP).

⚠️ **E um aviso de hospedagem**: sendo carregado pelo `Edge.exe`, **o `.config` que vale é o do SE, não o seu**. Dependências que pedem `bindingRedirect` (o `System.Text.Json` do AutoEDM, por exemplo, que quebrava o construtor estático com um `TypeInitializationException`) precisam de um gancho `AppDomain.AssemblyResolve` instalado como **primeira linha** do `OnConnection` (`AssemblyRedirect.Install()`), que resolve por nome simples, como um `bindingRedirect` faria. No AutoEDM, a regra derivada foi: não coloque configuração do add-in em JSON.

### Resumo

- Um add-in COM roda dentro do `Edge.exe`: você recebe o `Application` em `OnConnection`, sem ROT, na thread STA do SE.
- **Você implementa `ISolidEdgeAddIn`** (3 métodos); o SE **entrega `ISEAddIn`** (`GuiVersion`, `Description`, `SetAddInInfo`). Confundir as duas falha em silêncio.
- O registro é por usuário, **sem admin**, em `HKCU\Software\Classes\CLSID\{guid}`; o `Cookie` correto só prova que o SE leu o registro, não que carregou o add-in. A carga é **preguiçosa**: abra um documento antes de concluir que "não carregou".
- **`GuiVersion`: suba sempre que mudar a ribbon** (inclusive só o texto do supertip); esquecer deixa o botão novo sem rótulo ou no lugar errado.
- **O SE carrega da pasta de deploy, não do `bin`:** feche o SE, compile, rode o deploy, reabra. Carimbe no log o **caminho completo** e a data da DLL carregada.
- O handler do botão é casca fina sobre o núcleo, num wrapper que confere pré-requisito, loga e engole qualquer exceção. O núcleo não sabe que existe ribbon.
- Botão cinza: uma tabela de pré-requisitos por `CommandId` + um `Timer` de ~750 ms que atribui `RibbonControl.Enabled` (não há callback seu); o clique ainda confere.
- Eventos só chegam com **(1)** o delegate tipado assinado (e removido) e **(2)** um bombeador de mensagens: grátis no add-in, seu no `.exe`. Sem a 2, o evento "não dispara" e nada avisa.

### Exercícios

1. Monte o add-in mínimo da 10.3, registre-o e abra o SE **sem** documento. Espere um minuto e olhe o log; depois abra um documento e olhe de novo. Anote em que linha o `OnConnection` aparece e o que o caminho do carimbo diz.
2. Mude o `label` do botão no XML **sem** subir o `GuiVersion`, refaça o ritual de deploy e abra o SE: o rótulo mudou? Suba o `GuiVersion` e repita. Anote a diferença.
3. Recompile **sem** rodar o deploy e compare a data da DLL no log com a data de `bin\...`. Em seguida, rode o deploy com o SE aberto e leia a mensagem de recusa.
4. Implemente a 10.7 e teste com uma peça síncrona, uma ordenada e uma montagem. Observe quanto o botão demora para acender depois de você trocar o ambiente.
5. Rode a 10.9 como está e depois sem a linha `Pump(...)`. Compare o contador. Depois acrescente `AfterDocumentSave` e descubra, salvando um arquivo, que parâmetro o handler recebe.

### Não verificado neste capítulo

- Assinatura de `ISEApplicationEvents_Event` **dentro de um add-in** (as duas condições foram medidas num `.exe`); só `AfterNewDocumentOpen` foi medido ao vivo, os outros 15 eventos e as 44 co-classes de evento são typelib.
- Os eventos com ponteiros crus (`AfterDocumentPrint`, `BeforeDocumentPrint`).
- A receita 10.3 como um todo é um resumo do padrão do AutoEDM (que roda há meses), mas **não foi compilada separadamente** para o livro; o `AddInInstance.Description = ...` no `OnConnection` vem da evidência do registro (a propriedade é `ISEAddIn.Description`, dispid 3), sem teste isolado de que o gerenciador o exiba.
- Por que o SE removeu `AutoConnect` no add-in .NET 10 via comhost (ver 10.10).
- Ordem/disparo exato de `OnConnectToEnvironment` e se `OnCreateRibbon` é chamado uma vez por categoria de ambiente: o texto descreve o que o AutoEDM faz, não uma medição da ordem.

# Parte V — Prática

*Depurar sem adivinhar, e um projeto completo construído em etapas.*

## Capítulo 11 — Erros e depuração

**Neste capítulo** você aprende a ler um erro do Solid Edge (SE) pela camada onde ele nasceu, a consultar uma tabela mestra de HRESULT, sintoma, causa e correção (só casos que já aconteceram de verdade), a reconhecer a falha mais traiçoeira de todas (a que não lança nada), a evitar a instância errada do SE, os travamentos ao conectar e as chamadas que derrubam o SE, e a montar uma sonda descartável com um log que de fato ajuda.

**Mapa local.** O erro nasce em uma de quatro camadas; os objetos abaixo são os pontos onde você pode olhar o resultado.

```mermaid
flowchart TD
    C["Seu C# (compilador e binder dynamic)"] --> M["Marshaling COM (VARIANT, SAFEARRAY)"]
    M --> R["Transporte RPC (proxy, filtro OLE)"]
    R --> S["Solid Edge"]
    S --> A["Application"]
    A --> D["Documents"]
    D --> P["PartDocument"]
    P --> Mo["Models"]
    Mo --> F["feature.Status (não lança: leia)"]
    Mo --> B["Model.Body (meça o resultado)"]
```

Regra de ouro deste capítulo: **a mensagem de erro quase nunca diz o que o SE não consegue fazer.** Muitas vezes a chamada nem saiu do seu processo. Antes de escrever "o SE não suporta X" num comentário, descubra em qual camada a falha aconteceu.

### 11.1 As quatro camadas

| Camada | Onde acontece | Erros típicos | A chamada chegou ao SE? |
|---|---|---|---|
| 1. Compilador e binder `dynamic` | seu processo | `CS8183`, `RuntimeBinderException` (HRESULT `0x80131500`), `E_INVALIDARG` com "Could not convert argument N" | **Não** |
| 2. Marshaling COM | fronteira do processo | `DISP_E_TYPEMISMATCH`, `DISP_E_PARAMNOTOPTIONAL`, `E_NOINTERFACE`, `DISP_E_BADINDEX` | Chegou, mal formada |
| 3. Transporte RPC | proxy e filtro OLE | `RPC_E_CALL_REJECTED`, `RPC_E_DISCONNECTED`, `0x80010114`, travamento | Depende |
| 4. O próprio SE | motor do CAD | `E_FAIL`, `.Status = igFeatureFailed`, modais, queda do processo | Sim, e ele recusou |

Dois exemplos que ensinam a distinção (✅ medido, `references/errors.md`):

- `E_INVALIDARG` ao passar `object[]` onde o typelib quer `SAFEARRAY(IDispatch)`: o binder do C# falha **antes** da chamada sair. Procurar `DISP_E_TYPEMISMATCH` no log não acha nada, e o erro **não diz nada** sobre o SE saber ou não fazer a operação.
- `0x80131500` ("`System.__ComObject` não contém definição para X"): é o binder, não o SE. Em três falhas seguidas numa sessão, as três eram **nome errado** (`HoleData.Diameter` em vez de `HoleDiameter`; `FaceStyle.Name` em vez de `StyleName`; `IgnoreSavedDefaultValues` é um *parâmetro*, não propriedade).

### 11.2 Tabela mestra

Fontes: `../.claude/skills/solid-edge-com/references/errors.md` (cada linha foi observada em campo), `com-rules.md` e `connecting.md`. As versões estão ditas quando a medição foi numa só.

#### 11.2.1 Falhas com erro ou exceção

| HRESULT ou mensagem | Sintoma | Causa | Correção |
|---|---|---|---|
| `0x80131500` (RuntimeBinder) | "`System.__ComObject` não contém definição para X" | O membro **não existe** nesse objeto (nome errado). É o equivalente de `DISP_E_MEMBERNOTFOUND` em late binding | `python scripts/apiq.py members <Tipo>`; não conclua "o SE não faz isso" |
| RuntimeBinder em membro que existe | Mesmo erro, o membro está no índice | Situacional (runtime antigo, ou objeto atravessando outra fronteira). **Não reproduziu** em .NET 10 / SE 2026 com ~250 chamadas `dynamic` de um exe externo | Prefira `dynamic`; use `InvokeMember` só no objeto específico que recusa (e então marque cada `[out]`/`[in,out]` num `ParameterModifier`) |
| RuntimeBinder: `'ToList'` / `'Add'` com argumentos inválidos | LINQ ou genérico recebendo resultado `dynamic` | `Tuple.Create(doc, flag)` com `doc` dynamic cria `Tuple<__ComObject,bool>`, não `Tuple<object,bool>` | Tipe antes: `Tuple.Create((object)doc, flag)`; atribua a variável tipada antes do LINQ |
| `'ValueTuple<...>' não contém 'created'` (só em execução) | Compila, falha rodando | Método que devolve tupla **nomeada**, chamado com argumento `dynamic`: a chamada inteira é late-bound e os nomes dos elementos não existem (só `Item1...`) | Devolva uma classe concreta, ou use `out` |
| `CS8183` | Erro de compilação em `Metodo(dynObj, ..., out _)` | Com argumentos `dynamic` a chamada é late-bound e o descarte `_` não tem tipo | `T ignora; Metodo(..., out ignora);` |
| `E_INVALIDARG 0x80070057` "Could not convert argument N" | A chamada nem sai | `object[]` onde o typelib quer `SAFEARRAY(IDispatch)`; ou `ref null` num `[in,out]` | Array **tipado** (`Array.CreateInstance(tipoInterop, n)`); alocar o array antes (`ref object a = new double[3]`) |
| `DISP_E_TYPEMISMATCH 0x80020005` | Recusa com array de objetos COM | `object[]` vira `SAFEARRAY(VARIANT)` (também em placeholders `[out]`, como `Edge.GetFaces` e `ExtrudedCutout.GetProfiles`: use `new Face[0]` / `new Profile[0]`) | Array tipado do interop. **Reincidiu em 2026-09-21** porque o código copiou uma chamada vizinha que ainda usava `object[0]` |
| `DISP_E_TYPEMISMATCH` com `null` | `null` num parâmetro de tipo `IDispatch` (não VARIANT) via `InvokeMember` | O `null` vira `VT_EMPTY`, e o parâmetro rejeita | `new DispatchWrapper(null)` |
| `DISP_E_PARAMNOTOPTIONAL 0x8002000F` | "Parâmetro não opcional" | Parâmetro sem `[opt]` no dump é obrigatório (ex.: `fpcSide` de `Model.Attach`) | Releia a assinatura; passe um valor real. `Type.Missing` só onde há `[opt]` |
| `DISP_E_BADINDEX 0x8002000B` em `Properties.Item("Title")` | Índice inválido | O nome da propriedade é **traduzido** (`"Título"` num SE pt-BR) | Enumere `Item(i).Name` e compare com lista de apelidos; ver `localization.md` |
| `0x80040B50` em `FaceStyles.Item("Blue")` | "Não encontrado" do próprio SE | Mesmo motivo (`"Azul"`) | Escolha o estilo pela **cor** (`WireframeColorRed/Green/Blue`) |
| `E_NOINTERFACE 0x80004002` num `Attach` ou booleana | Recusa | O método quer o `Body` da superfície, não a face ou a superfície | `Attach(1, new Body[] { surf.Faces[1].Item(1).Body }, true, 2)` |
| `E_NOINTERFACE` lendo coleção por `dynamic` | A coleção existe (a sonda ao vivo prova) | O acesso `dynamic` resolveu pela interface da PIA, mais antiga | `Type.InvokeMember(nome, BindingFlags.GetProperty, null, dono, null)` |
| `InvalidCastException` em `Profiles.Add(face)` | Peça ordenada | A face veio de `Body.Faces[igQueryPlane]`; este contexto quer um plano | `RefPlanes.AddParallelByDistance(RefPlanes.Item(1), d, lado, ...)` |
| `E_FAIL 0x80004005` em operação in-place | Falha numa chamada de contexto | Você **não** está em edição no contexto | Confira `AssemblyDocument.ModelingInAssembly`; se `false`, use um contorno sem in-place |
| `E_FAIL` em `Profiles.Add` (2º plano) | Num `ProfileSet` | Um `ProfileSet` aceita **um** plano; vários perfis só no **mesmo** plano | Um `ProfileSet` por plano; apague cada sonda depois de usar |
| `E_FAIL` em `Body.Faces` numa peça em edição no contexto | Antes de qualquer escrita (SE 2023) | Causa desconhecida | Trate "ilegível" como **desconhecido, não como zero**; julgue pelo `Status` da feature |
| `E_INVALID_MODELING_MODE`, `CO_E_NOT_SUPPORTED 0x80004021` | Método do modo errado | Método ordenado em peça síncrona (ou o contrário) | Leia `ModelingMode` (1 síncrono, 2 ordenado); use `AddSync*` ou `AddFinite*` |
| `0x80010114` ("objeto não existe") | Na chamada **logo depois** de um `Add` que **deu certo** | A regeneração desconecta por instantes o proxy do documento e as coleções filhas | Crie os dependentes antes; **releia as coleções** após cada `Add`; tente de novo uma vez após uma pausa curta, incluindo a 1ª chamada da próxima operação (`ProfileSets.Add()`) |
| `RPC_E_DISCONNECTED 0x80010108` após `Holes.AddSync` | Mesmo com o furo criado | `AddSync` desconecta **de vez** o proxy do documento; `AddFiniteExtrudedProtrusion` não faz isso | Releia `app.ActiveDocument` a cada operação; o `Application` nunca desconecta |
| `CO_E_OBJNOTCONNECTED 0x800401FD` / `RPC_E_DISCONNECTED` num plano | Logo após `Delete()` de uma feature desenhada nele | Apagar a feature mata todo proxy do plano (medido 2026-11-09) | Não reuse o plano; recrie (e releia as faces também) |
| `RPC_E_DISCONNECTED` **dentro do binder** (`WeakReference.Create`, `BindingRestrictions`) | Sem chamada sua na pilha | Um **argumento** da chamada dynamic é um proxy morto; o binder cria restrição sobre todos os argumentos | Nunca apague o único consumidor de um plano ou esboço novo; tipe os locais para o binder nomear o membro |
| `RPC_E_CALL_REJECTED 0x80010001` / `RETRYLATER 0x8001010A` | SE ocupado ou com modal | Sem filtro OLE (ou filtro que só trata um dos dois motivos) | Filtro nos **dois** motivos, com limite de tempo (seção 11.4) |
| `RPC_E_CONNECTION_TERMINATED 0x80010006` em `Variables.Add` | E em toda chamada seguinte naquela coleção | Fórmula com vínculo entre arquivos (`C:\...\Mestre.par!Var`) ou texto literal. O SE sobrevive; o objeto não | Não digite fórmulas com link; escreva as variáveis de cada documento |
| `MK_E_UNAVAILABLE 0x800401E3` em `GetActiveObject` | "Operação indisponível" | Nada no ROT: **o SE não está aberto** | Não é erro: avise o usuário. **Não** caia para `CreateInstance` |
| `TYPE_E_CANTLOADLIBRARY 0x80029C4A` | Ao carregar um typelib | Dependência não resolvida (visto em `FEAAnalysisAdaptor.tlb`) | Pule e registre; 32 de 33 `.tlb` carregam |
| `CLIPBRD_E_CANT_OPEN 0x800401D0` | `Variables.CopyToClipboard` | Chamador externo com a sessão do Windows bloqueada | Não dependa da área de transferência |
| `0x80040223` em cotas de desenho | `AddRadius`, `AddBetweenTwoLines` | Passou o elemento cru (`DVArc2d`) | Passe `dvElemento.Reference` (SE 2023, ver Cap. 9) |

#### 11.2.2 Falhas SEM erro (as mais caras)

| Sintoma | Causa | Como pegar |
|---|---|---|
| `Add` volta sem lançar e a geometria está errada ou ausente | O SE marca `.Status` em vez de lançar. O recurso falho **fica** na árvore | `Convert.ToInt64(f.Status) == 1216476310L`; depois **meça** (volume, raio). Apague com `Delete()` o que falhou antes de tentar de novo |
| Furo com Ø, tipo ou escareado que você não pediu | Valor de enum legal em *outra* propriedade, e o SE funde os padrões salvos do diálogo do usuário | Releia cada propriedade; `IgnoreSavedDefaultValues = true`; meça o cilindro |
| `[out]`/`[in,out]` voltam zeros plausíveis (`GetRange`, `GetTransform`) | `Type.InvokeMember` **sem** `ParameterModifier` | `dynamic` com `ref`/`out` (não precisa de modificador) |
| `ProfileSet.Delete()` não lança e o esboço continua | Esboço travado | Confira pela contagem (`ProfileSets.Count`) antes e depois |
| `Documents.Open` devolve `null` depois de `File.Copy` de documento aberto | A cópia byte a byte leva o ID interno do original | `SaveCopyAs` (nunca `SaveAs`); `DoIdle()` e varrer `Documents` pelo caminho |
| Ctrl+Z não faz nada depois do seu comando | `ProfileSet.Delete()` de esboço que nenhuma feature consumiu, ou `BeginUndoTransaction`, esvaziam a pilha (`UndoTransactionCount()` = 0) | Localize planos com `GetRootPoint`/`GetNormal`; esconda (`Visible = false`) o que sobra; sem transações |
| `GetGlobalParameter` lê ou escreve o parâmetro errado | `ApplicationGlobalConstants` tem duas numerações (497 membros em `framewrk`/`constant`, 24 em `DesMgr`/`RevMgr`; `OfflineMode` = 25 ou 5) | Numeração do `framewrk.tlb`; com early binding o compilador pega |
| Comparação de enum nunca casa | `igCylinder` é negativo como `int32` (`uint` lança ou nunca casa) | `apiq.py value <n>` e compare como `long` (`Convert.ToInt64`) |
| `View.SaveAsImage("x.png",...)` sem arquivo | No SE 2023 (223.00.13.05) o `.png` é ignorado em silêncio | Use `.jpg` ou `.bmp` e confira o arquivo (2026-11-10) |
| `Dirty = true` sem você ter modelado | `View.Fit()` sozinho suja o documento (SE 2023, montagem) | Não use `Dirty` como "tem trabalho não salvo" |
| Cota nasce com valor errado, sem erro | Elemento cru em vez de `.Reference` (e vários "nasce errada" do Cap. 9) | Leia `Value` e compare com o modelo |
| Exportação "funciona" e o arquivo está vazio | `SaveAsFlatDXFEx` age no documento **ativo** | `Activate()` antes; leia o arquivo de volta |
| Handler de evento nunca chamado | Console `[STAThread]` sem bomba de mensagens | Bombeie mensagens (grátis dentro de add-in) |

### 11.3 "Chamou a instância errada do SE"

Esta é a falha mais perigosa porque **parece sucesso** (✅ medido, SE 2026, `connecting.md`). Quando o `GetActiveObject` travou, usou-se `Activator.CreateInstance("SolidEdge.Application")` como plano B, na suposição de que o SE é de instância única. Medido: surgiu um segundo `Edge.exe`, `Application.Visible` era `False` e o título da janela, vazio. **61 chamadas de teste** rodaram em uma sessão que ninguém via, enquanto o SE do usuário não mexeu um pixel. A instância fantasma ainda sobreviveu ao programa.

Defesa em três linhas (a mesma do Cap. 12, etapa 1):

```csharp
HashSet<int> antes = new HashSet<int>(Process.GetProcessesByName("Edge").Select(p => p.Id));
object o = Ole.ObterAtivo("SolidEdge.Application");   // só GetActiveObject; nunca CreateInstance
int[] novos = Process.GetProcessesByName("Edge").Select(p => p.Id).Except(antes).ToArray();
if (novos.Length > 0 || !(bool)((dynamic)o).Visible) throw new InvalidOperationException("instância errada");
```

Iniciar o SE de propósito é legítimo, **desde que** você faça `app.Visible = true` (sem isso roda sem janela e "nada acontece").

⚠️ Observação sobre o repositório: `SolidEdgeConnector.Connect` (`../src/AutoEDM.Core/Com/SolidEdgeConnector.cs`) cai para `Activator.CreateInstance` quando não acha o SE aberto e `startIfNotRunning` é verdadeiro, e depois força `Visible = true`. É a "inicialização deliberada" descrita acima; as sondas do repo chamam com `startIfNotRunning: false`.

### 11.4 Travamento ao conectar

**`GetActiveObject` pode travar sem erro algum.** Medido: ~28 s em três execuções seguidas, depois 5 ms nas seguintes. Durante a espera o filtro OLE registrou **0 chamadas, 0 retentativas, 0 desistências**: o filtro só é consultado quando o servidor *rejeita*, e travar não é rejeitar. Mover a chamada para thread MTA não ajudou. A causa não foi estabelecida; a defesa é.

| Chamada | Tempo medido |
|---|---|
| `CLSIDFromProgID` | 1 a 2 ms |
| `GetActiveObject` normal | 5 ms |
| `GetActiveObject` travado | ~28 000 ms |
| `Documents.Add(...)` | 400 a 3 800 ms (**normal**) |
| 1ª leitura de `Application.Name` | ~85 ms |
| a maioria das leituras | 0 a 20 ms |
| `SaveAs` | 120 a 900 ms |

Use um timeout generoso (90 s: 28 s foi real). O Cap. 12 usa um vigia: o trabalho roda numa thread STA própria e a thread principal espera um sinal de "conectou"; sem ele em 90 s, encerra o processo.

**Outra causa de "nunca volta": um modal.** `Save()` numa `Occurrence.OccurrenceDocument` (que é `ReadOnly`) abre a caixa "Não é possível salvar o arquivo..." que bloqueia a chamada para sempre numa sessão trancada. Defesa: `Application.DisplayAlerts = false` durante a automação (e restaure no fim); salve a peça editada pela `AssemblyDocument.Save()` ou por `Documents.Open(path)`.

**O filtro OLE** é obrigatório (STA, registrado na mesma thread que fala com o SE) e deve tratar os dois motivos de rejeição, `SERVERCALL_RETRYLATER` e `SERVERCALL_REJECTED`, com limite de tempo. Honestidade da fonte: em seis execuções medidas o filtro registrou e revogou certo, mas os contadores ficaram em zero (o SE estava ocioso). O caminho de re-tentativa **nunca foi exercitado**; mantenha o filtro, mas "funcionou" não prova que a lógica de retry está certa.

### 11.5 O que derruba o SE (e o que só mata proxies)

Do mais grave para o menos grave:

| Nível | O que acontece | Caso medido |
|---|---|---|
| Queda nativa do processo | O SE **fecha sozinho**, sem exceção e sem linha de log depois da chamada; trabalho não salvo perdido | `UserDefinedPatterns.AddByProfiles` com cada perfil em seu `ProfileSet`, o perfil da semente fora do array, e cada `Hole2d` amarrado com `IncludeEdge` + `AddConcentric` (AutoEDM, 2026-11-09, trabalho perdido) |
| Perda silenciosa de trabalho | O documento original perde o corpo na memória | `SaveCopyAs` + `Documents.Open` + `Close(false)` numa peça em **edição no contexto** (SE 2023, 2026-10-19). A cópia veio sem geometria e o original, também; nenhuma escrita foi feita no original |
| Cadeia de erros a partir de uma decisão sua | Peça responde `E_FAIL` quase em tudo | Em peça em contexto, sua checagem leu `Body.Faces` como `-1`, julgou o corte bom como falho e **apagou o perfil, que é o pai do corte**. O resto (`Edge.GetFaces`, `GetRange`, `RPC_E_DISCONNECTED`) é cascata; leia o log até o **primeiro** `-1` |
| Proxy morto | Chamadas seguintes lançam `RPC_E_DISCONNECTED` ou `0x80010114` | `Holes.AddSync`; apagar a feature de um plano; apagar o único consumidor de um esboço |
| Objeto morto, SE vivo | Uma coleção inteira morre | `Variables.Add` com fórmula de link |
| Pilha de desfazer esvaziada | Perda do histórico do usuário | `ProfileSet.Delete()` de sonda sem feature |
| Modal | A chamada não volta | `Save()` num documento `ReadOnly` |

Regras que saem daí:

1. **Prove qualquer API de padrão ou recurso novo numa peça DESCARTÁVEL** (`app.Documents.Add`, feche sem salvar). Nunca no modelo do usuário.
2. Nunca copie, abra ou feche documentos enquanto o usuário tem uma peça em edição no contexto. Se precisar testar na geometria real, **peça autorização**, e teste no próprio documento.
3. **Isole o experimental do que já funciona.** Uma feature que falha no meio (rosca, espessar) pode envenenar o proxy e fazer todo `Holes.AddSync` seguinte dar `E_FAIL`. Num add-in, ponha a operação arriscada em comando próprio (botão próprio).
4. Uma tentativa que falha deixa feature vermelha na árvore: entre tentativas, `Delete()` as que voltaram com `Status` falho. (Exceção da regra: nunca apague o esboço de uma feature que **existe** na árvore, mesmo que sua checagem a tenha rejeitado.)
5. Valores de enum e comportamento variam entre SE 2023 e 2026: diga a versão ao registrar.

### 11.6 Fluxograma de diagnóstico

![Fluxograma de diagnóstico a partir do erro](livro-api-se/img/cap11-diagnostico.svg)

*Siga as perguntas de cima para baixo: a primeira que responder "sim" aponta a camada e a seção do capítulo.*

Dois hábitos aceleram o fluxograma:

- **Leia o log até o primeiro erro.** O que vem depois costuma ser cascata, não causa.
- **Nomeie cada elo.** `doc.Models.Item(1).FaceOffsets` numa linha só sempre reporta o mesmo "referência nula", seja qual for o elo nulo. Divida em linhas e registre o nome de cada elo: isso troca três rodadas de teste por uma. Do repositório (`Documents.Open` depois de `File.Copy`): a falha chegou ~250 ms após a cópia, rápido demais para o SE ter aberto qualquer coisa. **O tempo também é pista.**

### 11.7 Sonda descartável e um log útil

Uma **sonda** é um programa pequeno, fora do produto, que faz **uma pergunta** ao SE e grava a resposta. No repositório são as pastas `tools/*Probe` (`DrawingProbe`, `PathFinderProbe`, `UndoProbe`, `PartCopyProbe`...), fora do `AutoEDM.sln` de propósito: são ferramenta de diagnóstico, e o empacotamento não deve levá-las. A de `tools/DrawingProbe` diz o porquê: o botão só pode ser clicado por um humano dentro do SE e trocar o add-in exige fechar o CAD; um console externo exercita a leitura COM de verdade, com o SE aberto, sem reinstalar nada. Por padrão ela só **lê**.

![Anatomia de uma sonda: isolar, medir, registrar](livro-api-se/img/cap11-sonda.svg)

*As três fases de uma sonda e o laço em que o log de uma gera a pergunta da próxima.*

As regras vêm do "laço de trabalho" da skill (`SKILL.md`):

1. **Primeiro só leitura.** Uma sonda nova lê, introspecta e escreve log; nada de geometria nem de salvar até a API estar confirmada.
2. **Uma pergunta por execução.**
3. **Logs numerados** (`sonda-001.log`, `002`...), comparáveis.
4. **Carimbe o build com o caminho completo** e a data de gravação: o nome do arquivo não basta, um build velho e um novo parecem iguais até você ver de que pasta vieram.
5. **Isole o arriscado** do que já funciona.
6. **Quando uma ferramenta "não acha nada", mande-a despejar a estrutura** (ocorrências, corpos, contagem de faces). Um `continue` mudo numa leitura que falhou esconde a causa.
7. **Só documentos seus, em pasta de rascunho.** Anote `Documents.Count` antes; se o usuário tem trabalho aberto, diga e pare. Salve e restaure `DisplayAlerts`.
8. Quando a rodada confirma ou refuta algo, registre na receita **com data e como foi confirmado**, e diga o que **não** reproduziu e em que condições.

Esqueleto compilável (compilado como `net10.0-windows`, `x64`; não executado contra o SE). Cada passo é uma chamada COM e devolve `object`: **nunca deixe um `dynamic` entrar num genérico** (a armadilha do `Tuple.Create` da tabela).

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace LivroSE
{
    internal sealed class Sonda : IDisposable
    {
        private readonly dynamic _app;
        private readonly StreamWriter _log;
        private readonly HashSet<string> _abertosAntes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly bool _alertasAntes;

        public string Pasta { get; }

        public static Sonda Abrir(string pergunta, dynamic app)
        {
            string pasta = Path.Combine(Path.GetTempPath(), "LivroSE", "sondas");
            Directory.CreateDirectory(pasta);
            return new Sonda(pergunta, app, pasta);
        }

        private Sonda(string pergunta, dynamic app, string pasta)
        {
            _app = app;
            Pasta = pasta;
            int n = Directory.GetFiles(pasta, "sonda-*.log").Length + 1;               // log NUMERADO
            _log = new StreamWriter(Path.Combine(pasta, $"sonda-{n:000}.log"), false, new UTF8Encoding(false)) { AutoFlush = true };

            string exe = Assembly.GetExecutingAssembly().Location;                    // build CARIMBADO, caminho inteiro
            Escrever("INFO ", $"build: {exe} ({File.GetLastWriteTime(exe):yyyy-MM-dd HH:mm:ss})");
            Escrever("INFO ", "pergunta: " + pergunta);

            int abertos = (int)app.Documents.Count;                                   // o que já era do usuário
            for (int i = 1; i <= abertos; i++) _abertosAntes.Add((string)app.Documents.Item(i).FullName);
            Escrever("INFO ", $"Documents.Count no início = {abertos}");
            _alertasAntes = (bool)app.DisplayAlerts;
            app.DisplayAlerts = false;                                                // um modal prenderia a sonda
        }

        /// <summary>Um passo = uma chamada COM.</summary>
        public object Passo(string nome, Func<object> chamada)
        {
            try
            {
                object r = chamada();
                Escrever("OK   ", $"{nome} -> {Resumo(r)}");
                return r;
            }
            catch (Exception e)
            {
                Escrever("ERRO ", $"{nome} -> {Descrever(e)}");
                throw;                                                                 // a sonda para no 1º erro
            }
        }

        /// <summary>Valor lido ao lado do esperado: é isto que prova (ou refuta) uma receita.</summary>
        public void Mede(string nome, double lido, double esperado, double tolerancia)
        {
            bool ok = Math.Abs(lido - esperado) <= tolerancia;
            Escrever(ok ? "OK   " : "FALHA", $"{nome}: lido {lido:0.#####}, esperado {esperado:0.#####} (tol {tolerancia})");
        }

        public void Anota(string texto) => Escrever("INFO ", texto);

        public void Dispose()
        {
            for (int i = (int)_app.Documents.Count; i >= 1; i--)                       // só o que a sonda abriu
            {
                dynamic d = _app.Documents.Item(i);
                string nome = (string)d.FullName;
                if (_abertosAntes.Contains(nome)) continue;
                try { d.Close(false); Escrever("INFO ", "fechado: " + nome); }
                catch (Exception e) { Escrever("ERRO ", $"não fechei {nome}: {Descrever(e)}"); }
            }
            try { _app.DisplayAlerts = _alertasAntes; } catch { }
            Escrever("INFO ", $"Documents.Count no fim = {(int)_app.Documents.Count} (início: {_abertosAntes.Count})");
            _log.Dispose();
        }

        private static string Resumo(object r) => r == null ? "null" : Marshal.IsComObject(r) ? "objeto COM" : r.ToString();

        private static string Descrever(Exception e)
        {
            Exception b = e.GetBaseException();                                        // a causa, não o invólucro do binder
            int hr = b is COMException c ? c.ErrorCode : b.HResult;
            return $"{b.GetType().Name} 0x{unchecked((uint)hr):X8}: {b.Message}";
        }

        private void Escrever(string nivel, string m)
        {
            string linha = $"{DateTime.Now:HH:mm:ss.fff} [{nivel}] {m}";
            Console.WriteLine(linha);
            _log.WriteLine(linha);
        }
    }
}
```

Uso: um passo por linha, cadeia quebrada, medida ao lado do esperado.

```csharp
using (Sonda s = Sonda.Abrir("uma peça nova nasce sem corpo?", app))
{
    object doc = s.Passo("Documents.Add(PartDocument)", () => (object)app.Documents.Add("SolidEdge.PartDocument"));
    object modelos = s.Passo("doc.Models", () => (object)((dynamic)doc).Models);
    int quantos = (int)s.Passo("Models.Count", () => (object)((dynamic)modelos).Count);
    s.Mede("Models.Count numa peça nova", quantos, 0, 0);
}
```

**O que um log útil contém** (cada linha responde uma pergunta que você faria depois):

| Item | Por quê |
|---|---|
| Caminho completo e data do binário na 1ª linha | Acaba com "será que é o meu código novo?" |
| Hora com milissegundos | Distingue lento de travado (tabela da seção 11.4) |
| Nome do passo, `OK` ou `ERRO` | Localiza o elo exato |
| HRESULT em hex e a mensagem da causa-base (`GetBaseException`) | A exceção do binder embrulha a COM; o hex é o que a tabela da 11.2 indexa |
| `Status` como número (long) e o valor medido ao lado do esperado | "Status OK" não prova geometria |
| `Documents.Count` no início e no fim | Prova que você não deixou nada aberto nem fechou o que não era seu |

No AutoEDM, com a ponte MCP ligada, parte desse ciclo não precisa de sonda: a ferramenta `se_com_ler` anda por um caminho no objeto vivo e devolve valores, tipo COM real e assinaturas, e `se_captura` mostra a tela (ver Capítulo 4).

### Resumo

- A mensagem de erro raramente diz o que o SE não faz. Primeiro descubra a **camada**: binder, marshaling, transporte ou SE.
- `0x80131500` é quase sempre **nome errado**; `E_INVALIDARG` "Could not convert" é **array não tipado** (ou `ref null`). Nenhum dos dois prova limitação do SE.
- O pior erro é o que **não lança**: confira `Status` como `long` e **meça** a geometria.
- Depois de um `Add`, releia o documento a partir de `app`: os proxies morrem (`0x80010114`, `RPC_E_DISCONNECTED`).
- Conecte só por `GetActiveObject`, compare PIDs de `Edge.exe` e confira `Visible`; `CreateInstance` abre um SE fantasma.
- O filtro OLE não protege de travamento. Dê ao connect um timeout, e `DisplayAlerts = false` contra modais.
- O SE pode cair (padrão com `AddByProfiles` errado) e pode perder trabalho (cópia + abrir peça em edição no contexto). Teste só em peça descartável criada por você.
- Uma sonda isola, mede e registra: log numerado, build carimbado, HRESULT em hex, uma pergunta por rodada.

### Exercícios

1. Escreva, de propósito, `part.RefPlanes.Item(1).GetNormalVector(...)` em vez de `GetNormal`. Qual é a exceção, qual o HRESULT, e qual comando do `apiq.py` revela o nome certo? (`Plane.GetNormalVector` existe, mas em outro tipo.)
2. Chame `Models.AddFiniteExtrudedProtrusion` com `new object[] { perfil }` e depois com um array tipado. Compare as mensagens: em qual camada cada uma nasce? A primeira chegou ao SE?
3. Use a sonda do capítulo para medir quanto tempo `Documents.Add("SolidEdge.PartDocument")` leva. Está dentro de 400 a 3 800 ms? O que isso diz sobre usar 90 s de timeout só para o connect?
4. Numa peça descartável, provoque uma feature falha (por exemplo, um perfil sem material novo) e leia `Status` como `long`. Compare com `Models.Count`. Ela fica na árvore do PathFinder?
5. Rode a sonda duas vezes e compare `sonda-001.log` com `sonda-002.log`. A primeira linha prova de que pasta saiu o binário? O `Documents.Count` final bateu com o inicial?

## Capítulo 12 — Projeto guiado do zero

**Neste capítulo** você constrói, em etapas numeradas, **um único programa console C#** que conecta ao Solid Edge (SE), cria uma peça (um bloco 80 x 50 x 20 mm com um furo Ø10 passante), relê o corpo e confere volume, faces e medidas, salva, coloca a peça numa montagem, gera um desenho com uma vista, exporta PDF e fecha sem tocar no trabalho do usuário. Cada etapa traz o porquê, o código, a checagem e o que pode dar errado. No fim, a ponte para o Capítulo 10: como isto vira um botão de add-in.

**Mapa local.** O caminho de objetos que o programa percorre, na ordem das etapas.

```mermaid
flowchart TD
    App["Application"] --> Docs["Documents"]
    Docs -->|"Add PartDocument"| Part["PartDocument"]
    Part --> RP["RefPlanes.Item(1)"]
    Part --> PS["ProfileSets > Profiles > Lines2d, Circles2d"]
    Part --> Mods["Models > Item(1) > Body > Faces, Volume"]
    Docs -->|"Add AssemblyDocument"| Asm["AssemblyDocument"]
    Asm --> Occ["Occurrences.AddByFilename > Occurrence"]
    Docs -->|"Add DraftDocument"| Dft["DraftDocument"]
    Dft --> Sec["Sections > Sheets > DrawingViews.AddPartView"]
```

![Pipeline do projeto guiado](livro-api-se/img/cap12-pipeline.svg)

*As oito etapas, o que cada uma chama e o que confere. O retorno de seta indica que a etapa 5 em diante trabalha com o arquivo salvo.*

### 12.0 Regras do jogo e o que está (e o que não está) medido

- **Só usamos receitas medidas.** Para o furo, a receita medida que serve é a da *chapa com furo* (`modeling-recipes.md`, "Plate blank with a hole", SE 2023 v223, 2026-10-29): retângulo com os cantos amarrados e um círculo interno **no mesmo perfil**, `End(1 | 8192)` devolve 0, e **uma** `AddFiniteExtrudedProtrusion` faz a placa já furada; o volume bateu com `L·W·T - ΣπD²/4·T` a 0,1 mm³. Um furo que atravessa toda a espessura do bloco **é** o círculo na mesma extrusão. (A feature `Holes` com `HoleData` tem receitas próprias, no Capítulo 6; não precisamos dela aqui.)
- **Unidades:** metros e radianos. Os helpers `Mm`, `Mm3` e `Deg` fazem a conversão; nenhum número solto vai para o COM.
- **Desenho (etapa 7):** `ModelLinks.Add`, `AddPartView` e a orientação de topo foram medidos com o template PanFlight; o PDF por `SaveCopyAs` também. A **combinação com o template padrão do SE** (que este programa usa) **não** foi medida. O programa avisa no log e você confere a olho. O programa tem `--ate N`: rode até a etapa 6 se preferir parar antes do passo parcial.
- **Segurança:** o programa só toca em documentos **que ele cria**, numa pasta de rascunho em `%TEMP%\LivroSE\<data-hora>`. Se já há documentos abertos, ele para, a menos que você passe `--aceito-docs-abertos`.
- **Estado do código:** o programa foi **compilado** como `net10.0-windows` x64 (0 avisos, 0 erros). **Não foi executado contra o SE** na redação deste livro. A primeira execução é sua: use `--ate N` para validar etapa por etapa.

### 12.1 Montando o projeto

`LivroSE.csproj` (x64 é obrigatório: um build de 32 bits não conecta ao SE):

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <PlatformTarget>x64</PlatformTarget>
    <LangVersion>latest</LangVersion>
    <Nullable>disable</Nullable>
  </PropertyGroup>
</Project>
```

Para .NET Framework 4.7.2, troque o `TargetFramework` por `net472` e acrescente `<ItemGroup><Reference Include="Microsoft.CSharp" /></ItemGroup>` (necessário ao `dynamic`). Não há referência a nenhum interop do SE: o único trecho que precisa dos tipos do SE (o array tipado de `Profile`, na etapa 3) carrega o `interop.SolidEdgePartLib.dll` **em tempo de execução**, da pasta de instalação.

O arquivo `Program.cs` é montado em partes. A **parte base** traz os `using`, o tipo `Ctx` (o que as etapas compartilham), os helpers `H` (constantes de enum, conversões, `Descrever`, o array tipado) e o `Log`.

```csharp
// ==== BASE: usings, constantes e helpers ====
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace LivroSE
{
    /// <summary>Erro esperado de uma etapa: a mensagem já diz o que fazer.</summary>
    internal sealed class EtapaException : Exception
    {
        public EtapaException(string mensagem) : base(mensagem) { }
    }

    /// <summary>Tudo que as etapas compartilham.</summary>
    internal sealed class Ctx
    {
        public dynamic App;
        public string Pasta;               // pasta de rascunho DESTA execução
        public string NomePeca;            // Name da peça enquanto ainda não foi salva
        public string PecaPath, MontagemPath, DesenhoPath, PdfPath;
        public bool? AlertasOriginais;      // null = ainda não mexemos em DisplayAlerts
        public bool AceitaDocsAbertos;
        public object DocOriginal;         // documento que estava ativo antes de nós
        public HashSet<string> AbertosNoInicio = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    internal static class H
    {
        // Constantes de enum (valores conferidos com apiq.py; ver Apêndice C).
        public const int IgRight = 2;                    // FeaturePropertyConstants
        public const long IgFeatureOK = 1216476310L;     // FeatureStatusConstants: compare como long
        public const int IgProfileClosed = 1;            // ProfileValidationType
        public const int IgProfileAllowNested = 8192;    // ProfileValidationType
        public const int IgQueryAll = 1, IgQueryPlane = 6, IgQueryCylinder = 10; // FeatureTopologyQueryTypeConstants
        public const int IgFrontView = 4;                // ViewOrientationConstants
        public const int SePartDesignedView = 0;         // PartDrawingViewTypeConstants
        public const int SeGlobalPdfSheetOptions = 172;  // ApplicationGlobalConstants (numeração do framewrk.tlb)

        public static double Mm(double mm) => mm / 1000.0;          // mm -> m (COM trabalha em metros)
        public static double Mm3(double m3) => m3 * 1e9;            // m3 -> mm3 (1000 ao cubo)
        public static double Deg(double graus) => graus * Math.PI / 180.0; // graus -> rad (não usado aqui)

        /// <summary>Hex do HRESULT mais a mensagem da causa real (não a do invólucro do binder).</summary>
        public static string Descrever(Exception e)
        {
            Exception b = e.GetBaseException();
            int hr = b is COMException c ? c.ErrorCode : b.HResult;
            return $"{b.GetType().Name} 0x{unchecked((uint)hr):X8}: {b.Message}";
        }

        public static HashSet<int> PidsEdge() =>
            new HashSet<int>(Process.GetProcessesByName("Edge").Select(p => p.Id));

        /// <summary>Documento aberto pelo Name (ou null). Reler assim, depois de um Add, evita proxy morto.</summary>
        public static dynamic AchaDoc(dynamic app, string nome)
        {
            int n = (int)app.Documents.Count;
            for (int i = 1; i <= n; i++)
            {
                dynamic d = app.Documents.Item(i);
                if (string.Equals((string)d.Name, nome, StringComparison.OrdinalIgnoreCase)) return d;
            }
            return null;
        }

        /// <summary>Documento aberto pelo caminho completo (ou null).</summary>
        public static dynamic AchaDocPorCaminho(dynamic app, string caminho)
        {
            int n = (int)app.Documents.Count;
            for (int i = 1; i <= n; i++)
            {
                dynamic d = app.Documents.Item(i);
                if (string.Equals((string)d.FullName, caminho, StringComparison.OrdinalIgnoreCase)) return d;
            }
            return null;
        }

        /// <summary>Compara uma medida lida com a esperada e registra as duas, lado a lado.</summary>
        public static bool Confere(string nome, double lido, double esperado, double tolerancia, string unidade)
        {
            bool ok = Math.Abs(lido - esperado) <= tolerancia;
            Log.Info($"  {(ok ? "OK  " : "FALHA")} {nome}: lido {lido:0.####} {unidade}, esperado {esperado:0.####} (tol {tolerancia} {unidade})");
            return ok;
        }

        // ---- SAFEARRAY(IDispatch) tipado, sem referência em tempo de compilação (Cap. 3) ----
        public static string PastaProgramaSE()
        {
            foreach (string fabricante in new[] { "Siemens", "Unigraphics Solutions" })
            {
                using (RegistryKey se = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\{fabricante}\Solid Edge"))
                {
                    if (se == null) continue;
                    foreach (string v in se.GetSubKeyNames()
                                           .Where(n => n.StartsWith("Version", StringComparison.OrdinalIgnoreCase))
                                           .OrderByDescending(n => n, StringComparer.OrdinalIgnoreCase))
                    {
                        using (RegistryKey cv = se.OpenSubKey($@"{v}\CurrentVersion"))
                        {
                            string p = cv?.GetValue("InstallPath") as string ?? cv?.GetValue("PathName") as string;
                            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p)) return p;
                        }
                    }
                }
            }
            return null;
        }

        /// <summary>Array do tipo-interface do interop que acompanha a instalação (ex.: Profile).</summary>
        public static Array ArrayTipado(string dllInterop, string tipoCompleto, params object[] itens)
        {
            string pasta = PastaProgramaSE() ?? throw new EtapaException("Não achei a pasta Program do Solid Edge no registro.");
            Assembly asm = Assembly.LoadFrom(Path.Combine(pasta, dllInterop));
            Type t = asm.GetType(tipoCompleto, throwOnError: true);
            Array arr = Array.CreateInstance(t, itens.Length);
            for (int i = 0; i < itens.Length; i++) arr.SetValue(itens[i], i);
            return arr;
        }
    }

    /// <summary>Log em console e em arquivo numerado; a 1ª linha identifica o binário.</summary>
    internal static class Log
    {
        private static StreamWriter _w;

        public static void Abrir(string pastaLogs)
        {
            Directory.CreateDirectory(pastaLogs);
            int n = Directory.GetFiles(pastaLogs, "etapas-*.log").Length + 1;
            string arq = Path.Combine(pastaLogs, $"etapas-{n:000}.log");
            _w = new StreamWriter(arq, false, new UTF8Encoding(false)) { AutoFlush = true };
            string exe = Assembly.GetExecutingAssembly().Location;
            Info($"build: {exe} (gravado em {File.GetLastWriteTime(exe):yyyy-MM-dd HH:mm:ss})");
            Info($"log: {arq}");
        }

        public static void Info(string m) => Escrever("INFO ", m);
        public static void Aviso(string m) => Escrever("AVISO", m);
        public static void Erro(string m) => Escrever("ERRO ", m);

        private static void Escrever(string nivel, string m)
        {
            string linha = $"{DateTime.Now:HH:mm:ss.fff} [{nivel}] {m}";
            Console.WriteLine(linha);
            _w?.WriteLine(linha);
        }
    }
```

### 12.2 Etapa 1 — Conectar

**Por quê.** Tudo depende de estar falando com **a sessão que o usuário vê**. As armadilhas aqui são três: `Marshal.GetActiveObject` não existe no .NET moderno (P/Invoke das duas chamadas OLE), `GetActiveObject` pode travar ~28 s sem retentativa, e `Activator.CreateInstance` abre um SE invisível (Capítulo 11).

Parte A (arquivo `Program.cs`): as chamadas OLE e o filtro de mensagens.

```csharp
    // ==== ETAPA 1 (parte A): ROT e filtro OLE ====
    internal static class Ole
    {
        [DllImport("ole32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void CLSIDFromProgID(string lpszProgID, out Guid lpclsid);

        [DllImport("oleaut32.dll", PreserveSig = false)]
        private static extern void GetActiveObject(ref Guid rclsid, IntPtr pvReserved,
            [MarshalAs(UnmanagedType.IUnknown)] out object ppunk);

        /// <summary>Anexa à instância JÁ aberta. Lança COMException 0x800401E3 se o SE não estiver aberto.</summary>
        public static object ObterAtivo(string progId)
        {
            CLSIDFromProgID(progId, out Guid clsid);
            GetActiveObject(ref clsid, IntPtr.Zero, out object o);
            return o;
        }

        // ---- filtro de mensagens OLE: re-tenta quando o SE está ocupado ou com um modal aberto ----
        [ComImport, Guid("00000016-0000-0000-C000-000000000046"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IOleMessageFilter
        {
            [PreserveSig] int HandleInComingCall(int dwCallType, IntPtr hTaskCaller, int dwTickCount, IntPtr lpInterfaceInfo);
            [PreserveSig] int RetryRejectedCall(IntPtr hTaskCallee, int dwTickCount, int dwRejectType);
            [PreserveSig] int MessagePending(IntPtr hTaskCallee, int dwTickCount, int dwPendingType);
        }

        private sealed class Filtro : IOleMessageFilter
        {
            private const int ServerCallRejected = 1, ServerCallRetryLater = 2;   // SERVERCALL_*
            private const int LimiteMs = 30000;                                    // desiste: um modal não pode prender para sempre

            public int HandleInComingCall(int t, IntPtr h, int tick, IntPtr info) => 0;   // SERVERCALL_ISHANDLED

            public int RetryRejectedCall(IntPtr h, int tick, int tipo)
            {
                if (tipo != ServerCallRejected && tipo != ServerCallRetryLater) return -1;
                if (tick >= LimiteMs) return -1;
                return 150;                                                        // tenta de novo em 150 ms
            }

            public int MessagePending(IntPtr h, int tick, int tipo) => 2;          // PENDINGMSG_WAITDEFPROCESS
        }

        [DllImport("ole32.dll")]
        private static extern int CoRegisterMessageFilter(IOleMessageFilter novo, out IOleMessageFilter antigo);

        private static Filtro _filtro;   // campo estático: o coletor não pode levar o filtro embora

        /// <summary>Chame NA MESMA thread STA que fala com o SE.</summary>
        public static void RegistrarFiltro()
        {
            _filtro = new Filtro();
            int hr = CoRegisterMessageFilter(_filtro, out _);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
        }

        public static void RevogarFiltro() => CoRegisterMessageFilter(null, out _);
    }
```

Parte B: o roteiro (`Main`). O trabalho roda numa thread STA própria; a principal só vigia a conexão (90 s). O `finally` sempre chama a etapa 8.

```csharp
        // ==== MAIN: o roteiro ====
        private static readonly ManualResetEventSlim Conectou = new ManualResetEventSlim(false);

        private static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            int ate = 8;                                   // --ate N: roda só até a etapa N
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "--ate") ate = int.Parse(args[i + 1]);
            bool aceitaDocs = args.Contains("--aceito-docs-abertos");

            int saida = 99;
            // O trabalho todo roda numa thread STA própria; a thread principal só vigia a conexão.
            var worker = new Thread(() => saida = Executar(ate, aceitaDocs)) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();

            if (!Conectou.Wait(TimeSpan.FromSeconds(90)))
            {
                Console.WriteLine("ERRO: a conexão com o Solid Edge não respondeu em 90 s (GetActiveObject travado?).");
                Environment.Exit(3);                       // mata a thread presa junto
            }
            worker.Join();
            return saida;
        }

        private static int Executar(int ate, bool aceitaDocs)
        {
            var ctx = new Ctx
            {
                AceitaDocsAbertos = aceitaDocs,
                Pasta = Path.Combine(Path.GetTempPath(), "LivroSE", DateTime.Now.ToString("yyyyMMdd-HHmmss")),
            };
            try
            {
                Log.Abrir(Path.Combine(Path.GetDirectoryName(ctx.Pasta), "logs"));
                Directory.CreateDirectory(ctx.Pasta);
                Ole.RegistrarFiltro();

                Etapas.Conectar(ctx);
                Conectou.Set();                                       // o vigia pode relaxar
                if (ate >= 2) Etapas.NovaPeca(ctx);
                if (ate >= 3) Etapas.BlocoComFuro(ctx);
                if (ate >= 4) Etapas.ReleiaECheque(ctx);
                if (ate >= 5) Etapas.Salvar(ctx);
                if (ate >= 6) Etapas.Montagem(ctx);
                if (ate >= 7) Etapas.DesenhoEPdf(ctx);
                Log.Info("TUDO CERTO até a etapa " + ate + ".");
                return 0;
            }
            catch (EtapaException e) { Log.Erro(e.Message); return 2; }
            catch (Exception e) { Log.Erro(H.Descrever(e)); return 1; }
            finally
            {
                Conectou.Set();                                       // nunca deixe o vigia esperando à toa
                try { Etapas.Fechar(ctx); } catch (Exception e) { Log.Erro("limpeza: " + H.Descrever(e)); }
                try { Ole.RevogarFiltro(); } catch { }
            }
        }
    }
```

A etapa em si:

```csharp
        // ==== ETAPA 1: conectar ====
        public static void Conectar(Ctx ctx)
        {
            HashSet<int> antes = H.PidsEdge();
            if (antes.Count == 0) throw new EtapaException("Nenhum Edge.exe em execução: abra o Solid Edge primeiro.");

            object o;
            try { o = Ole.ObterAtivo("SolidEdge.Application"); }
            catch (COMException e) when (unchecked((uint)e.ErrorCode) == 0x800401E3)   // MK_E_UNAVAILABLE
            {
                throw new EtapaException("O Solid Edge não está registrado como ativo (ROT vazio). Abra-o e rode de novo; " +
                                         "este programa NÃO inicia um SE por conta própria.");
            }

            // Se apareceu um PID novo, o que veio NÃO é a sessão do usuário.
            int[] novos = H.PidsEdge().Except(antes).ToArray();
            if (novos.Length > 0)
                throw new EtapaException($"Conectei a uma instância NOVA (PID {string.Join(",", novos)}), não à sessão do usuário.");

            dynamic app = o;
            ctx.App = app;
            string versao = (string)app.Version, nome = (string)app.Name;
            bool visivel = (bool)app.Visible;
            Log.Info($"conectado: {nome}, versão {versao}, Visible = {visivel}");
            if (!visivel) throw new EtapaException("Application.Visible = False: instância invisível, não é a do usuário.");

            // Estado do usuário: anote antes de mexer.
            int n = (int)app.Documents.Count;
            for (int i = 1; i <= n; i++) ctx.AbertosNoInicio.Add((string)app.Documents.Item(i).FullName);
            Log.Info($"documentos já abertos: {n}" + (n > 0 ? " -> " + string.Join(" | ", ctx.AbertosNoInicio) : ""));
            if (n > 0 && !ctx.AceitaDocsAbertos)
                throw new EtapaException("Há documentos abertos. Rode com --aceito-docs-abertos se quiser mesmo assim " +
                                         "(o programa só toca no que ele mesmo cria).");
            try { ctx.DocOriginal = app.ActiveDocument; } catch { ctx.DocOriginal = null; }

            ctx.AlertasOriginais = (bool)app.DisplayAlerts;
            app.DisplayAlerts = false;              // um modal prenderia a chamada; restaurado na etapa 8
        }
```

**Checagem.** O log mostra o nome, a versão e `Visible = True`; nenhum PID novo de `Edge.exe` surgiu; o número de documentos abertos foi anotado.

**O que pode dar errado.**

- `MK_E_UNAVAILABLE 0x800401E3`: o SE não está aberto. O programa avisa e **não** cria um (mensagem da etapa).
- Travou no connect: o vigia encerra em 90 s e mostra a mensagem. Há um modal aberto no SE? Feche-o.
- `RPC_E_CALL_REJECTED`: SE ocupado. O filtro (150 ms por tentativa, limite de 30 s) cobre `SERVERCALL_RETRYLATER` e `SERVERCALL_REJECTED`.
- Adaptação nossa, **não medida como escrita**: a fonte manda dar ao connect "sua própria thread e timeout"; aqui a thread do connect é a STA de trabalho e o vigia está na principal, para não atravessar apartamentos com o objeto COM.

**Rode agora:** `dotnet run -c Release -- --ate 1`. Deve imprimir a versão e fechar sem ter criado nada.

### 12.3 Etapa 2 — Nova peça

**Por quê.** Trabalhamos num documento **nosso**. Uma peça nova nasce **síncrona** (`ModelingMode == 1`); aqui, e só aqui, permitimos corrigir o modo se o template vier diferente, porque o documento é nosso e está vazio. (No documento do usuário, jamais.)

Adicione a linha `if (ate >= 2) Etapas.NovaPeca(ctx);` ao roteiro (já está no `Main` acima) e o método:

```csharp
        // ==== ETAPA 2: nova peça ====
        public static void NovaPeca(Ctx ctx)
        {
            dynamic app = ctx.App;
            dynamic peca = app.Documents.Add("SolidEdge.PartDocument");
            ctx.NomePeca = (string)peca.Name;
            int modo = (int)peca.ModelingMode;                        // 1 = síncrono, 2 = ordenado
            Log.Info($"peça nova '{ctx.NomePeca}', ModelingMode = {modo}");
            if (modo != 1)
            {
                // Permitido só porque o documento é NOSSO e ainda não tem nada modelado.
                Log.Aviso("o template abriu fora do modo síncrono; ajustando antes de qualquer recurso");
                peca.ModelingMode = 1;
                if ((int)peca.ModelingMode != 1) throw new EtapaException("Não consegui colocar a peça em modo síncrono.");
            }
        }
```

**Checagem.** O log mostra o nome do documento e `ModelingMode = 1`.

**O que pode dar errado.** `Documents.Add` leva de 400 a 3 800 ms: **normal**. Se o template do usuário abrir em ordenado, o aviso aparece e o modo é ajustado antes de qualquer recurso (criar o sólido base em síncrono, depois mudar, é a ordem das sondas do repositório: uma peça ordenada antes da 1ª feature faz toda feature falhar e `Body` ler `E_FAIL`).

### 12.4 Etapa 3 — Bloco 80 x 50 x 20 com furo Ø10 passante

**Por quê, em cinco passos.**

1. **Plano.** `RefPlanes.Item(1)` é o plano XY numa peça nova (normal +Z, medido no SE 2023). Em vez de presumir, lemos a normal com `GetNormal` (um `[in,out]` `double[3]` que precisa **chegar alocado**; com `dynamic`, `ref object`). Se não for +Z, paramos: o lado da extrusão estaria errado (Capítulo 5).
2. **Esboço.** `ProfileSets.Add()` cria um esboço **ordenado** mesmo na peça síncrona. Desenhamos o retângulo centrado na origem com quatro `Lines2d.AddBy2Points`, amarramos cada canto com `Relations2d.AddKeypoint(linha_k, 1, linha_k+1, 0)` (índice 1 = fim da linha, 0 = início) e **no mesmo perfil** o círculo com `Circles2d.AddByCenterRadius(0, 0, raio)`.
3. **Fechar.** `Profile.End(1 | 8192)`: 1 = `igProfileClosed`, 8192 = `igProfileAllowNested`. **Sem o 8192, um círculo dentro do retângulo devolve -113.** O resultado precisa ser 0.
4. **Extrudar.** `AddFiniteExtrudedProtrusion(1, Profile[] tipado, igRight, altura)`. O array **precisa ser tipado** (`SAFEARRAY(IDispatch)`); `object[]` dá `E_INVALIDARG`. Como o plano aponta para +Z, `igRight` (2) sobe de Z = 0 a Z = +20 mm. Chamamos por `InvokeMember`, como o `BlankModeler` do repositório.
5. **Conferir e limpar.** Depois do `Add`, releia o documento. Confira `Models.Count >= 1` (um perfil aceito sem sólido deixa `Count` em 0) e `Status` como **long**. Por fim, apague o esboço feito por código (numa peça síncrona o sólido não depende dele) **e confirme pela contagem**: `ProfileSet.Delete()` pode não lançar e não apagar.

```csharp
        // ==== ETAPA 3: bloco 80 x 50 x 20 com furo passante de 10 ====
        private const double Largura = 80, Profundidade = 50, Altura = 20, DiametroFuro = 10;   // mm

        public static void BlocoComFuro(Ctx ctx)
        {
            dynamic app = ctx.App;
            dynamic peca = H.AchaDoc(app, ctx.NomePeca);

            // 3.1 O plano do esboço: leia a normal, não presuma. O índice 1 é o XY numa peça nova (normal +Z).
            dynamic plano = peca.RefPlanes.Item(1);
            object normal = new double[3];                             // [in,out]: tem de chegar ALOCADO
            plano.GetNormal(ref normal);
            double[] nv = (double[])normal;
            Log.Info($"RefPlanes.Item(1): normal = ({nv[0]:0.###}, {nv[1]:0.###}, {nv[2]:0.###})");
            if (nv[2] < 0.999) throw new EtapaException("O plano 1 não aponta para +Z; ajuste o lado da extrusão (Cap. 5).");

            // 3.2 O esboço: retângulo centrado (cantos amarrados) + círculo, tudo no MESMO perfil.
            dynamic ps = peca.ProfileSets.Add();                       // esboço ORDENADO, mesmo em peça síncrona
            dynamic perfil = ps.Profiles.Add(plano);
            double hx = H.Mm(Largura) / 2, hy = H.Mm(Profundidade) / 2;
            dynamic linhas = perfil.Lines2d;
            var l = new dynamic[4];
            l[0] = linhas.AddBy2Points(-hx, -hy, hx, -hy);
            l[1] = linhas.AddBy2Points(hx, -hy, hx, hy);
            l[2] = linhas.AddBy2Points(hx, hy, -hx, hy);
            l[3] = linhas.AddBy2Points(-hx, hy, -hx, -hy);
            dynamic rel = perfil.Relations2d;
            for (int k = 0; k < 4; k++) rel.AddKeypoint(l[k], 1, l[(k + 1) % 4], 0);   // fim da linha k = início da k+1
            perfil.Circles2d.AddByCenterRadius(0.0, 0.0, H.Mm(DiametroFuro) / 2);
            int fim = Convert.ToInt32(perfil.End(H.IgProfileClosed | H.IgProfileAllowNested));
            Log.Info($"Profile.End(1|8192) = {fim}");
            if (fim != 0) throw new EtapaException($"Perfil recusado (End = {fim}); sem o 8192 um círculo dentro do retângulo dá -113.");

            // 3.3 A extrusão. O array de perfis TEM de ser tipado (SAFEARRAY(IDispatch)).
            Array perfis = H.ArrayTipado("interop.SolidEdgePartLib.dll", "SolidEdge.Part.Interop.Profile", (object)perfil);
            object modelos = peca.Models;
            modelos.GetType().InvokeMember("AddFiniteExtrudedProtrusion", BindingFlags.InvokeMethod, null, modelos,
                new object[] { 1, perfis, H.IgRight, H.Mm(Altura) });

            // 3.4 Depois do Add: releia o documento (o proxy pode ter morrido) e confira Status.
            peca = H.AchaDoc(app, ctx.NomePeca);
            int nModelos = (int)peca.Models.Count;
            if (nModelos < 1) throw new EtapaException("Perfil aceito, mas Models.Count = 0: nenhum sólido nasceu.");
            dynamic protrusoes = peca.Models.Item(1).ExtrudedProtrusions;
            int np = (int)protrusoes.Count;
            long status = Convert.ToInt64(protrusoes.Item(np).Status);
            Log.Info($"Models.Count = {nModelos}, ExtrudedProtrusions.Count = {np}, Status = {status} (OK = {H.IgFeatureOK})");
            if (status != H.IgFeatureOK)
                throw new EtapaException($"A extrusão falhou (Status = {status}). Descarte a peça de teste e releia o Cap. 11.");

            // 3.5 O esboço feito por código fica preso na árvore: apague e CONFIRME pela contagem.
            int antes = (int)peca.ProfileSets.Count;
            try { ps.Delete(); } catch (Exception e) { Log.Aviso("ProfileSet.Delete falhou: " + H.Descrever(e)); }
            peca = H.AchaDoc(app, ctx.NomePeca);
            int depois = (int)peca.ProfileSets.Count;
            if (depois >= antes) Log.Aviso($"o esboço NÃO saiu (ProfileSets.Count {antes} -> {depois}); o usuário não conseguiria apagá-lo.");
            else Log.Info($"esboço apagado (ProfileSets.Count {antes} -> {depois})");
        }
```

**Checagem.** No log: `Profile.End(1|8192) = 0`, `Models.Count = 1`, `Status = 1216476310`, e `ProfileSets.Count` caindo. Na tela, o bloco aparece com o furo.

**O que pode dar errado.**

- `End = -113`: faltou o `8192` (círculo aninhado).
- `End = -103` com um perfil que parece bom: segmento de comprimento zero (vértices coincidentes); aqui os cantos são exatos, mas num perfil calculado elimine vértices a menos de 0,1 µm.
- `E_INVALIDARG` "Could not convert argument": array não tipado. Se, ao preencher o array, vier `InvalidCastException`, o interop carregado não casa com o SE aberto (confira a pasta lida do registro).
- `Models.Count = 0` depois de um `End = 0`: perfil aceito sem sólido.
- `Status` diferente de OK: o recurso **fica na árvore**. O programa lança e a etapa 8 fecha a peça descartável (não a use mais).
- `0x80010114` logo depois do `Add`: proxy desconectado; é por isso que relemos `AchaDoc` em vez de reusar `peca`. Recursos `Protrusion` por extrusão **não** desconectam de forma permanente (só `Holes.AddSync`), mas a releitura é barata.

**Rode:** `dotnet run -c Release -- --ate 3`. Olhe a peça no SE antes de fechar (a etapa 8 fecha logo; passe o ponto de parada para depois se quiser olhar: comente a chamada de `Fechar` na primeira execução).

### 12.5 Etapa 4 — Reler o corpo e conferir

**Por quê.** "Não deu erro" não é prova. Lemos de volta do **corpo** (`Models.Item(1).Body`) o que pedimos:

- **Volume.** `Body.Volume` vem em m³; `Mm3` multiplica por 10^9. Esperado: 80 · 50 · 20 - π · 10² / 4 · 20 = **78 429,2 mm³**.
- **Faces.** `Body.Faces` é **indexada** pelo tipo de consulta (`igQueryAll = 1`, `igQueryPlane = 6`, `igQueryCylinder = 10`), não uma coleção nua. Por geometria esperam-se 7 faces (6 planas e 1 cilíndrica). **Contagem de faces não foi medida nas fontes**: o programa só **avisa** se divergir.
- **Raio e extensão do furo.** `Face.Geometry.Radius` é uma propriedade (sem marshaling de `[out]`): 0,005 m. `GetRange` da face cilíndrica dá a extensão em Z: 0,020 m prova que o furo **atravessa**.
- **Caixa do corpo.** `Body.GetRange(ref min, ref max)`, `[in,out]` com arrays alocados.

![O que se espera ler de volta](livro-api-se/img/cap12-checagens.svg)

*Vista de topo e frontal do bloco e a tabela de valores que a etapa 4 confere.*

```csharp
        // ==== ETAPA 4: reler o corpo e conferir ====
        public static void ReleiaECheque(Ctx ctx)
        {
            dynamic peca = H.AchaDoc(ctx.App, ctx.NomePeca);
            dynamic corpo = peca.Models.Item(1).Body;
            var falhas = new List<string>();

            // Volume: m3 -> mm3. Esperado: caixa menos o cilindro do furo.
            double volume = H.Mm3(Convert.ToDouble(corpo.Volume));
            double esperado = Largura * Profundidade * Altura - Math.PI * DiametroFuro * DiametroFuro / 4 * Altura;
            if (!H.Confere("volume", volume, esperado, 0.1, "mm3")) falhas.Add("volume");

            // Contagem de faces por tipo (Body.Faces é INDEXADO pelo tipo de consulta).
            int todas = (int)corpo.Faces[H.IgQueryAll].Count;
            int planas = (int)corpo.Faces[H.IgQueryPlane].Count;
            int cilindros = (int)corpo.Faces[H.IgQueryCylinder].Count;
            Log.Info($"  faces: todas = {todas} (esperado 7), planas = {planas} (esperado 6), cilindricas = {cilindros} (esperado 1)");
            if (todas != 7 || planas != 6 || cilindros != 1)
                Log.Aviso("contagem diferente da prevista pela geometria: investigue antes de concluir que algo está errado");
            if (cilindros < 1) throw new EtapaException("Nenhuma face cilíndrica: o furo não existe no corpo.");

            // O cilindro: raio exato (propriedade, sem marshaling) e extensão em Z (atravessa?).
            dynamic cil = corpo.Faces[H.IgQueryCylinder].Item(1);
            double raio = Convert.ToDouble(cil.Geometry.Radius);
            if (!H.Confere("raio do furo", raio, H.Mm(DiametroFuro) / 2, 1e-6, "m")) falhas.Add("raio");
            object cmin = new double[3], cmax = new double[3];          // [in,out]: alocados
            cil.GetRange(ref cmin, ref cmax);
            double extZ = ((double[])cmax)[2] - ((double[])cmin)[2];
            if (!H.Confere("extensão Z do furo", extZ, H.Mm(Altura), 1e-5, "m")) falhas.Add("furo nao atravessa");

            // Caixa do corpo inteiro.
            object bmin = new double[3], bmax = new double[3];
            corpo.GetRange(ref bmin, ref bmax);
            double[] lo = (double[])bmin, hi = (double[])bmax;
            if (!H.Confere("comprimento X", hi[0] - lo[0], H.Mm(Largura), 1e-5, "m")) falhas.Add("X");
            if (!H.Confere("comprimento Y", hi[1] - lo[1], H.Mm(Profundidade), 1e-5, "m")) falhas.Add("Y");
            if (!H.Confere("altura Z", hi[2] - lo[2], H.Mm(Altura), 1e-5, "m")) falhas.Add("Z");

            if (falhas.Count > 0)
                throw new EtapaException("Conferência reprovada: " + string.Join(", ", falhas) + ". Não salvo nada.");
            Log.Info("corpo conferido.");
        }
```

**Checagem.** Seis linhas `OK` (volume, raio, extensão Z, X, Y, Z) e a linha de faces. Qualquer `FALHA` interrompe antes de salvar.

**O que pode dar errado.**

- `.Type` de uma face é topologia, nunca forma: o tipo de superfície está em `Face.Geometry.Type` (e os valores de enum comparam em tipos diferentes; Apêndice C).
- `InvokeMember` sem `ParameterModifier` devolveria zeros plausíveis no `GetRange`; por isso aqui só usamos `dynamic` com `ref`.
- `GetRange` é uma caixa "inflada" em arestas B-spline; aqui só há planos e um cilindro, e a tolerância de 0,01 mm cobre. (Para tolerância fina em outras geometrias use `GetExactRange`.)
- O comportamento de `GetNormal` e `Body.GetRange` via `dynamic` com `ref object` segue o padrão **medido** de `Face.GetRange`; para esses dois métodos específicos a execução é sua para confirmar.

### 12.6 Etapa 5 — Salvar

**Por quê.** A montagem e o desenho leem a peça **do disco**. A receita medida é `SaveAs`, `Close`, `AddByFilename`. `DisplayAlerts = false` (etapa 1) evita o modal de sobrescrita. Usamos uma pasta nova a cada execução, então nunca há o que sobrescrever.

```csharp
        // ==== ETAPA 5: salvar ====
        public static void Salvar(Ctx ctx)
        {
            ctx.PecaPath = Path.Combine(ctx.Pasta, "bloco.par");
            dynamic peca = H.AchaDoc(ctx.App, ctx.NomePeca);
            peca.SaveAs(ctx.PecaPath);
            var info = new FileInfo(ctx.PecaPath);
            Log.Info($"SaveAs -> {info.FullName} ({(info.Exists ? info.Length : 0)} bytes)");
            if (!info.Exists || info.Length == 0) throw new EtapaException("O arquivo da peça não apareceu (ou está vazio).");

            // A montagem lê do disco: feche a peça aqui (receita medida: SaveAs, Close, AddByFilename).
            dynamic salva = H.AchaDocPorCaminho(ctx.App, ctx.PecaPath);
            if (salva != null) salva.Close(false);
        }
```

**Checagem.** O arquivo existe e tem tamanho maior que zero (log: bytes).

**O que pode dar errado.** `SaveAs` em pasta sem permissão; o documento já fechado (releia por caminho); `Save()` numa `Occurrence.OccurrenceDocument` bloqueia com modal (não é o caso aqui, mas é a armadilha típica da próxima etapa se você tentar salvar a peça "pela ocorrência").

### 12.7 Etapa 6 — Nova montagem e inserir a peça (lembre: AddByFilename ATERRA)

**Por quê.** `Occurrences.AddByFilename` coloca a peça **e a aterra**: cria uma `GroundRelation3d` (medido: `Relations3d.Count` 0 → 1 → 2 a cada inserção; `Occurrence.Status = 2`, `seOccurrenceStatusFixed`). Consequência: uma relação entre duas ocorrências **ambas** aterradas volta com `DetailedStatus = 4` (`BetweenFixed`) e é **inerte**. Ground não impede `PutOrigin` (ele só impede o *solver* de mover a peça): movemos a ocorrência para (100, 60, 0) mm e relemos com `GetTransform` (`out double` com `dynamic`, sem modificador; medido exato).

```csharp
        // ==== ETAPA 6: montagem ====
        public static void Montagem(Ctx ctx)
        {
            dynamic app = ctx.App;
            dynamic asm = app.Documents.Add("SolidEdge.AssemblyDocument");
            int relAntes = (int)asm.Relations3d.Count;
            dynamic occ = asm.Occurrences.AddByFilename(ctx.PecaPath);
            int relDepois = (int)asm.Relations3d.Count;
            int status = Convert.ToInt32(occ.Status);
            Log.Info($"ocorrência '{(string)occ.Name}': Relations3d.Count {relAntes} -> {relDepois}, Status = {status}");
            if (relDepois != relAntes + 1)
                Log.Aviso("AddByFilename não criou a relação de ground esperada (medido: +1 por inserção).");
            else
                Log.Info("AddByFilename ATERROU a ocorrência (GroundRelation3d). Ela é inerte para relações com outra aterrada.");

            // Ground não impede PutOrigin: ele só impede o SOLVER de mover a peça.
            occ.PutOrigin(H.Mm(100), H.Mm(60), 0.0);
            double x, y, z, ax, ay, az;
            occ.GetTransform(out x, out y, out z, out ax, out ay, out az);
            Log.Info($"GetTransform: origem = ({x * 1000:0.###}, {y * 1000:0.###}, {z * 1000:0.###}) mm, ângulos = ({ax:0.###}, {ay:0.###}, {az:0.###}) rad");
            if (!H.Confere("origem X", x, H.Mm(100), 1e-9, "m") || !H.Confere("origem Y", y, H.Mm(60), 1e-9, "m"))
                throw new EtapaException("A ocorrência não ficou onde mandei (ou GetTransform voltou zeros).");

            ctx.MontagemPath = Path.Combine(ctx.Pasta, "montagem.asm");
            asm.SaveAs(ctx.MontagemPath);
            Log.Info($"montagem salva: {ctx.MontagemPath} ({new FileInfo(ctx.MontagemPath).Length} bytes)");
        }
```

**Checagem.** `Relations3d.Count` 0 → 1, `Status = 2`, e a origem relida bate com 0,100 e 0,060 m.

**O que pode dar errado.**

- `GetTransform` com `InvokeMember` sem modificador voltaria zeros, e numa peça na origem um zero correto e um zero de falha são indistinguíveis. Por isso **movemos antes** de ler.
- Para relações que realmente governam, é preciso remover o ground do lado que deve se mover (Capítulo 8).
- Esta etapa **não** usa edição no contexto (`ModelingInAssembly`); a peça foi modelada em documento próprio, a rota validada.

### 12.8 Etapa 7 — Desenho com uma vista e PDF

**Por quê.** Um `DraftDocument` novo tem **seis folhas** (uma de trabalho, quatro de fundo, uma "2D Model"); só a seção de tipo 0 (`igWorkingSection`) tem folhas de desenho. A vista vem de `ModelLinks.Add(caminhoDaPeça)` e `DrawingViews.AddPartView(link, igFrontView, escala, x, y, sePartDesignedView)`. Para olhar **de cima** uma peça extrudada em +Z, medido: `SetViewOrientation(0,0,1, 1,0,0)` (X à direita, Y para cima), `Update()` e `SetOrigin` (a nova orientação recentra a geometria). As coordenadas da folha são em **metros**; lemos o tamanho de `SheetSetup.SheetWidth/Height` em vez de presumi-lo.

O PDF: `SaveAs(.dft)` e depois `Activate(); SaveCopyAs(pdf)` (medido). `SaveCopyAs` imprime **também as folhas de fundo** (5 páginas); a opção `Application.SetGlobalParameter(172, 0)` (`seApplicationGlobalDraftSaveAsPDFSheetOptions` = `ActiveSheet`) restringe à folha de trabalho, e restauramos o valor do usuário no `finally`.

```csharp
        // ==== ETAPA 7: desenho com uma vista e PDF ====
        private static dynamic FolhaDeTrabalho(dynamic desenho)
        {
            // Um desenho novo tem 6 folhas; só as de uma seção de trabalho (Type = 0) são folhas de desenho.
            int ns = (int)desenho.Sections.Count;
            for (int s = 1; s <= ns; s++)
            {
                dynamic sec = desenho.Sections.Item(s);
                if (Convert.ToInt64(sec.Type) != 0) continue;           // igWorkingSection
                return sec.Sheets.Item(1);
            }
            throw new EtapaException("Não achei a seção de trabalho do desenho.");
        }

        public static void DesenhoEPdf(Ctx ctx)
        {
            dynamic app = ctx.App;
            Log.Aviso("etapa 7: AddPartView e o PDF foram medidos com o template PanFlight; com o template padrão " +
                      "do SE esta combinação não foi medida. Confira o resultado a olho.");

            dynamic desenho = app.Documents.Add("SolidEdge.DraftDocument");
            dynamic folha = FolhaDeTrabalho(desenho);
            double w = (double)folha.SheetSetup.SheetWidth, h = (double)folha.SheetSetup.SheetHeight;
            Log.Info($"folha de trabalho '{(string)folha.Name}': {w * 1000:0} x {h * 1000:0} mm");

            dynamic vinculo = desenho.ModelLinks.Add(ctx.PecaPath);
            dynamic vista = folha.DrawingViews.AddPartView(vinculo, H.IgFrontView, 1.0, w / 2, h / 2, H.SePartDesignedView);
            vista.SetViewOrientation(0.0, 0.0, 1.0, 1.0, 0.0, 0.0);   // olha de cima (+Z): X para a direita, Y para cima
            vista.Update();
            vista.SetOrigin(w / 2, h / 2);                            // a nova orientação recentra a geometria
            int nVistas = (int)folha.DrawingViews.Count;
            Log.Info($"DrawingViews.Count = {nVistas}, ScaleFactor = {Convert.ToDouble(vista.ScaleFactor)}");
            if (nVistas != 1) throw new EtapaException("A vista não foi criada.");

            ctx.DesenhoPath = Path.Combine(ctx.Pasta, "bloco.dft");
            desenho.SaveAs(ctx.DesenhoPath);

            // PDF só da folha ativa (senão sai também o fundo: 5 páginas). Lembre e restaure a opção do usuário.
            ctx.PdfPath = Path.Combine(ctx.Pasta, "bloco.pdf");
            object antigo = 0;
            app.GetGlobalParameter(H.SeGlobalPdfSheetOptions, ref antigo);   // [in,out]: VARIANT alocado
            app.SetGlobalParameter(H.SeGlobalPdfSheetOptions, 0);            // 0 = só a folha ativa
            try
            {
                desenho.Activate();
                desenho.SaveCopyAs(ctx.PdfPath);
            }
            finally { app.SetGlobalParameter(H.SeGlobalPdfSheetOptions, antigo); }

            var pdf = new FileInfo(ctx.PdfPath);
            Log.Info($"PDF -> {pdf.FullName} ({(pdf.Exists ? pdf.Length : 0)} bytes). Abra e confira: 1 página, vista de topo.");
            if (!pdf.Exists || pdf.Length == 0) throw new EtapaException("O PDF não apareceu (ou está vazio).");
        }
```

**Checagem.** `DrawingViews.Count = 1`; o PDF existe e tem bytes. **Abra o PDF**: uma página, a vista de topo do bloco com o círculo.

**O que pode dar errado.**

- **Não medido:** `AddPartView` + PDF **com o template padrão do SE** (esta rotina) em vez do PanFlight; e o trecho C# de `GetGlobalParameter(172, ref antigo)`/`SetGlobalParameter` (a medição da fonte foi num script, não neste C#). Se algo vier errado, pare aqui e meça com uma sonda (Capítulo 11).
- O tamanho de folha do template padrão é desconhecido; por isso a vista fica no centro e a escala é 1:1. Um bloco de 80 mm cabe numa A4 e numa A3.
- Sem `Update()`/`SetOrigin` depois da orientação, a vista fica fora do centro.
- `Sheets.Item(1)` **não** é a folha de trabalho: é isso que o laço por `Sections` resolve.
- Cotas: não criamos nenhuma. Se criar, passe `.Reference` do elemento, nunca o elemento cru (Capítulo 9).

### 12.9 Etapa 8 — Fechar sem perder trabalho do usuário

**Por quê.** O programa nunca fecha um documento do usuário: fechamos, do último ao primeiro, **só o que não existia quando começamos**, com `Close(false)` (tudo o que criamos já está salvo no disco de rascunho). Restauramos `DisplayAlerts` (só se o alteramos) e reativamos o documento que estava ativo. A etapa roda num `finally`, então **também limpa depois de um erro**.

```csharp
        // ==== ETAPA 8: fechar sem perder trabalho do usuário ====
        public static void Fechar(Ctx ctx)
        {
            if (ctx.App == null) return;                              // nem chegou a conectar
            dynamic app = ctx.App;
            // Fecha, do último para o primeiro, SÓ o que não existia quando começamos.
            for (int i = (int)app.Documents.Count; i >= 1; i--)
            {
                dynamic d = app.Documents.Item(i);
                string nome = (string)d.FullName;
                if (ctx.AbertosNoInicio.Contains(nome)) continue;     // do usuário: intocável
                try { d.Close(false); Log.Info("fechado: " + nome); }
                catch (Exception e) { Log.Erro($"não consegui fechar {nome}: {H.Descrever(e)}"); }
            }
            try { if (ctx.AlertasOriginais.HasValue) app.DisplayAlerts = ctx.AlertasOriginais.Value; } catch { }
            try { if (ctx.DocOriginal != null) ((dynamic)ctx.DocOriginal).Activate(); } catch { }
            Log.Info($"Documents.Count agora = {(int)app.Documents.Count} (no início: {ctx.AbertosNoInicio.Count})");
        }
```

**Checagem.** `Documents.Count` final igual ao inicial.

**O que pode dar errado.**

- Num erro no meio, a peça meio-feita é fechada **sem salvar**: é descartável por construção. Se quiser examiná-la, comente a chamada de `Fechar` e feche à mão.
- Nunca chame `Close` numa peça que o usuário esteja editando no contexto de uma montagem, nem faça `SaveCopyAs` + `Open` sobre ela (Capítulo 11).
- Não use `Dirty` para decidir se há trabalho a salvar: `View.Fit()` sozinho o liga. Aqui evitamos o problema salvando tudo e nunca chamando `Fit`.

### 12.10 Rodando tudo

```text
dotnet build -c Release
dotnet run -c Release -- --ate 1        # só conecta
dotnet run -c Release -- --ate 4        # até conferir o corpo
dotnet run -c Release                    # as oito etapas
```

Saídas: `0` tudo certo, `1` exceção inesperada, `2` erro esperado de etapa, `3` connect travado. O log fica em `%TEMP%\LivroSE\logs\etapas-NNN.log`; a primeira linha traz o caminho do binário.

### 12.11 Como isto vira um botão de add-in (ponte para o Capítulo 10)

O programa tem a forma certa para virar botão, porque cada etapa já é um método que recebe o contexto. O que muda:

| No console | No add-in |
|---|---|
| Etapa 1 inteira (ROT, filtro OLE, vigia, PIDs) | **Some.** O add-in recebe o `Application` pronto no `OnConnection`; use `SolidEdgeConnector.Attach(app)` (`../src/AutoEDM.Core/Com/SolidEdgeConnector.cs`), que não registra filtro e **não libera** o `Application` (ele pertence ao SE) |
| `[STAThread]` e thread própria | O clique já roda na thread STA do SE |
| Cria documentos próprios e os fecha | O botão trabalha no **documento ativo** do usuário (ou num que você cria). Aí valem as regras de ambiente: **não troque o `ModelingMode`** do documento do usuário; declare o ambiente exigido |
| Erro vira código de saída | Handler de botão é "casca fina": lê UI/seleção, chama o Core e termina numa mensagem ao usuário |

Passos:

1. Mova as etapas 3, 4 (e, se quiser, 5 a 7) para uma biblioteca (`Core`) que receba `dynamic app`, sem `Console` nem `Environment.Exit`. O `Log` passa a escrever num arquivo (o do AutoEDM é `%LOCALAPPDATA%\AutoEDM\logs`).
2. Declare no botão o que ele exige: tipo de documento e ambiente (`ModelingEnv.Synchronous`/`Ordered`), numa tabela única (`CommandSpec` em `../src/AutoEDM.AddIn/ElectrodeRibbon.cs`). O botão fica **cinza** quando o documento não serve; o clique ainda confere (`ModelingEnvironment.Require` em `../src/AutoEDM.Core/Com/ModelingEnvironment.cs`).
3. Botão novo: `<button id="..."/>` no `Ribbon.xml` (o `id` é o `CommandId`), tratamento em `OnControlClick`, e **suba o `GuiVersion`** (senão o SE mostra o botão sem rótulo, com ícone genérico, por causa do cache da faixa).
4. Todo esboço criado por código vive num escopo conferido (`SketchScope` em `../src/AutoEDM.Core/Com/SketchScope.cs`): apaga, **confirma pela contagem** e loga o que sobrou, em vez de `try { } catch { }` mudo.
5. Deploy: o SE carrega a pasta de **deploy**, não o `bin\Debug`. Feche o SE, recompile, rode o script de deploy, reabra. Carimbe no log o caminho completo do binário carregado.
6. A mensagem de erro do console vira `MessageBox` no handler, **nunca** dentro de uma ferramenta chamada pela ponte MCP (um `MessageBox` travaria o SE).

Os detalhes de registro, ribbon e diálogos estão no Capítulo 10.

### Resumo

- Um programa de automação é uma fila de etapas, cada uma com **uma chamada, uma checagem e uma saída limpa**.
- Conecte só por `GetActiveObject`, com vigia de tempo, filtro OLE e verificação de PID e `Visible`.
- Um furo passante cabe no **mesmo perfil** do contorno: `End(1 | 8192)` e uma única extrusão (receita medida).
- Depois de `Add`, releia o documento, confira `Status` como `long` e **meça** volume, raio e caixa.
- Um array de objetos COM é sempre **tipado** (`SAFEARRAY(IDispatch)`).
- `AddByFilename` aterra a ocorrência; `PutOrigin` ainda funciona, o solver é que não move.
- Num desenho novo, trabalhe na seção de tipo 0; o PDF só da folha ativa pede a opção global 172, restaurada depois.
- Feche só o que você criou e deixe o resto como estava; como botão, a etapa 1 some e entram `CommandSpec`, ambiente e escopo de esboço.

### Exercícios

1. Rode `--ate 3` e abra o PathFinder da peça: o que aparece como esboço? O que o log disse sobre `ProfileSets.Count`?
2. Mude `DiametroFuro` para 80 e rode `--ate 4`. O que a etapa 3 devolve (pense: o círculo toca a borda)? Qual verificação pega o problema?
3. Mude a altura para 30 mm **sem** mudar o esperado do volume. Qual linha da etapa 4 falha, e quais continuam `OK`?
4. Na etapa 6, insira a mesma peça duas vezes. Quanto vale `Relations3d.Count` ao final? O que isso diz sobre relacionar as duas ocorrências?
5. Na etapa 7, remova a opção global 172. Quantas páginas tem o PDF? Compare com a documentação da seção 12.8 e anote a versão do SE.

# Apêndices

## Apêndice A — Glossário português e inglês

Os nomes da API ficam em inglês (são identificadores). Este glossário liga a linguagem do projetista de moldes e do CAD ao termo inglês que você vai encontrar na API, nos catálogos e nas mensagens. A coluna de português é a convenção da oficina; **não** garante ser o rótulo exato da interface do SE.

### A.1 Moldes de injeção

| Português | Inglês | Observação |
|---|---|---|
| Molde de injeção | injection mold | |
| Cavidade | cavity | A parte do molde que forma o lado externo da peça |
| Macho | core | Forma o lado interno da peça |
| Linha de partição | parting line | Onde as duas metades do molde se encontram |
| Ângulo de saída | draft angle | Inclinação das paredes para a peça sair do molde |
| Ponto de injeção | gate | Entrada do plástico na cavidade |
| Canal de alimentação | runner | Leva o plástico do canal principal aos pontos de injeção |
| Ejetor, extrator | ejector pin | Empurra a peça para fora; "extrator" é o termo de oficina |
| Placa extratora | stripper plate | |
| Porta-molde | mold base | O conjunto de placas padronizado |
| Placa | plate | |
| Bucha-guia, coluna-guia | guide bushing, guide pillar | |
| Refrigeração | cooling (cooling channels) | Canais de refrigeração: cooling channels |
| Rebarba | flash | |
| Moldflow | Moldflow | Simulação de injeção (nome próprio) |
| Rugosidade (Ra) | surface roughness (Ra) | |

### A.2 Eletroerosão

| Português | Inglês | Observação |
|---|---|---|
| Eletrodo de EDM | EDM electrode | Ferramenta (cobre ou grafite) que queima a cavidade |
| Eletroerosão por penetração | sinker EDM, die-sinking EDM | |
| GAP | spark gap (overburn) | Folga de faísca, aplicada por offset na superfície do eletrodo |
| WEDM | wire EDM | Eletroerosão a fio; o AutoEDM exporta perfis para ela |
| Bloco (blank) do eletrodo | electrode blank | |
| Superfície de queima | burn surface | |
| Holder | electrode holder | |

### A.3 CAD e Solid Edge

| Português | Inglês (API ou interface) | Observação |
|---|---|---|
| Peça | part (`PartDocument`) | |
| Montagem | assembly (`AssemblyDocument`) | |
| Desenho | draft (`DraftDocument`) | Fonte: o documento de desenho |
| Ocorrência | occurrence (`Occurrence`) | Uma instância de peça numa montagem |
| Modelagem síncrona e ordenada | synchronous and ordered (`ModelingMode` 1 e 2) | |
| PathFinder | PathFinder | Árvore de recursos do SE |
| Esboço | sketch (`ProfileSet`, `Profile`) | Um `ProfileSet` contém `Profile`s |
| Plano de referência | reference plane (`RefPlane`) | |
| Protrusão por extrusão | extruded protrusion (`ExtrudedProtrusion`) | |
| Corte por extrusão | extruded cutout (`ExtrudedCutout`) | |
| Furo | hole (`Hole`, `HoleData`) | |
| Arredondamento, chanfro | round, chamfer | |
| Face, aresta, vértice | face, edge, vertex | Topologia |
| Corpo | body (`Body`) | |
| Relação (de montagem) | relation (`Relations3d`) | |
| Aterrar (ground) | ground (`GroundRelation3d`) | `AddByFilename` aterra a ocorrência |
| Folha | sheet (`Sheet`) | |
| Vista de desenho | drawing view (`DrawingView`) | |
| Cota | dimension (`Dimension`) | |
| Tolerância | tolerance | |
| Balão | balloon | |
| Lista de peças | parts list | |
| Carimbo, legenda | title block | |
| Propriedades do arquivo | file properties (`Properties`, `PropertySets`) | Nomes de propriedade são **traduzidos** (Cap. 9) |
| Estilo de face | face style (`FaceStyle`) | Nome traduzido; ex.: "Azul" |
| Ponte (MCP) | MCP bridge | Cap. 4 |
| Sonda | probe | Cap. 11 |
| Proxy morto | dead proxy | Objeto COM desconectado depois de uma operação |
| Ligação tardia, ligação antecipada | late binding, early binding | `dynamic` x interops |

---

## Apêndice B — Folha de cola: caminhos de objeto

Todo membro desta lista foi conferido contra o índice (`python .claude/skills/solid-edge-com/scripts/apiq.py members <Tipo>` ou `sig <Tipo>.<Membro>`). Lembre: **metros e radianos; coleções começam em 1**; `Body.Faces[...]` é **indexado** pelo tipo de consulta. Notação C# com `dynamic`.

```mermaid
flowchart LR
    App["Application"] --> Docs["Documents"]
    App --> ADoc["ActiveDocument"]
    Docs --> Part["PartDocument"]
    Docs --> Asm["AssemblyDocument"]
    Docs --> Dft["DraftDocument"]
    Part --> Models --> Model --> Body --> Faces --> Face --> Geometry
    Asm --> Occurrences --> Occurrence
    Dft --> Sections --> Sheets --> DrawingViews
```

### B.1 Aplicação e documentos

| Quero | Caminho |
|---|---|
| Versão, nome | `app.Version`, `app.Name` |
| Janela visível? | `app.Visible` (leitura e escrita) |
| Evitar modais | `app.DisplayAlerts` (leitura e escrita; restaure) |
| Documentos abertos | `app.Documents.Count`, `app.Documents.Item(i)` |
| Documento ativo | `app.ActiveDocument`; tipo em `app.ActiveDocumentType` |
| Novo documento | `app.Documents.Add("SolidEdge.PartDocument" \| "SolidEdge.AssemblyDocument" \| "SolidEdge.DraftDocument")` |
| Abrir | `app.Documents.Open(caminho)` |
| Deixar o SE processar o ocioso | `app.DoIdle()` |
| Parâmetros globais | `app.GetGlobalParameter(n, ref v)`, `app.SetGlobalParameter(n, v)` (numeração do `framewrk.tlb`) |
| Janelas | `app.Windows`; `Window.View` |

### B.2 Qualquer documento

| Quero | Caminho |
|---|---|
| Nome, pasta, caminho completo | `doc.Name`, `doc.Path`, `doc.FullName` |
| Tipo | `doc.Type` (`DocumentTypeConstants`) |
| Seleção do usuário | `doc.SelectSet` (`Count`, `Item(i)`, `Add`, `RemoveAll`) |
| Propriedades de arquivo | `doc.Properties.Item("Custom").Add(nome, valor)`; `PropertySets` por nome invariante |
| Sujo? | `doc.Dirty` (não confie como "há trabalho") |
| Ativar, salvar, fechar | `doc.Activate()`, `doc.Save()`, `doc.SaveAs(caminho)`, `doc.SaveCopyAs(caminho)`, `doc.Close(false)` |

### B.3 Peça

| Quero | Caminho |
|---|---|
| Ambiente de modelagem | `part.ModelingMode` (1 síncrono, 2 ordenado) |
| Planos de referência | `part.RefPlanes.Item(i)`; `GetNormal(ref n)`, `GetRootPoint(ref p)`; `AddParallelByDistance(...)` |
| Esboços | `part.ProfileSets.Add()`, `.Count`, `.Item(i)`; `ProfileSet.Profiles.Add(plano)`, `ProfileSet.Delete()` |
| Elementos do perfil | `perfil.Lines2d.AddBy2Points(x1,y1,x2,y2)`, `perfil.Circles2d.AddByCenterRadius(x,y,r)`, `perfil.Arcs2d`, `perfil.Holes2d`, `perfil.Relations2d.AddKeypoint(a,ka,b,kb)`, `perfil.End(valid)`, `perfil.Visible` |
| Sólidos | `part.Models.Count`, `part.Models.Item(1)`; `Models.AddFiniteExtrudedProtrusion(n, Profile[], lado, dist)` |
| Features do modelo | `model.ExtrudedProtrusions.Item(i)` (`Status`, `Name`, `Depth`, `Delete()`), `model.ExtrudedCutouts`, `model.Holes`, `model.Features` |
| Furos | `part.HoleDataCollection.Add(...)` (Cap. 6) |
| Variáveis | `part.Variables` |
| Estilos de face | `part.FaceStyles` (nomes traduzidos) |
| Desfazer | `part.UndoTransactionCount()`, `part.Undo(n)` |

### B.4 Geometria e topologia

| Quero | Caminho |
|---|---|
| Corpo | `part.Models.Item(1).Body` |
| Volume (m³) | `body.Volume` |
| Caixa do corpo | `body.GetRange(ref min, ref max)` (arrays `double[3]` alocados) |
| Faces | `body.Faces[1]` (todas), `.Count`, `.Item(k)`; `[6]` planas, `[10]` cilíndricas |
| Arestas | `body.Edges[q]` |
| Da face: forma | `face.Geometry` (e `face.Geometry.Type`; `face.Type` é só topologia) |
| Da face: números | `face.Area`, `face.ID`, `face.GetRange(ref min, ref max)`, `face.GetExactRange(...)`, `face.Edges`, `face.Vertices`, `face.Loops`, `face.Style` |
| Cilindro | `cil.Radius`, `cil.GetCylinderData(...)` |
| Círculo (aresta) | `circ.Radius`, `circ.GetCircleData(...)` |
| Plano (face) | `plano.GetNormalVector(...)`, `plano.GetRootPoint(...)` |
| Aresta | `aresta.Geometry`, `aresta.GetEndPoints(...)`, `aresta.GetFaces(...)`, `aresta.StartVertex` |
| Vértice | `vertice.GetPointData(ref p)` |

### B.5 Montagem

| Quero | Caminho |
|---|---|
| Inserir peça (aterra!) | `asm.Occurrences.AddByFilename(caminho)` |
| Ocorrências | `asm.Occurrences.Count`, `.Item(i)` |
| Da ocorrência | `occ.Name`, `occ.Status`, `occ.OccurrenceFileName`, `occ.OccurrenceDocument`, `occ.Visible` |
| Posicionar e ler | `occ.PutOrigin(x,y,z)`, `occ.GetTransform(out x,y,z,ax,ay,az)`, `occ.GetRangeBox(...)` |
| Remover | `occ.Delete()` |
| Relações | `asm.Relations3d.Count` (`AddPlanar`, `AddAxial`, `AddGround`) |
| Edição no contexto? | `asm.ModelingInAssembly` |

### B.6 Desenho

| Quero | Caminho |
|---|---|
| Seções e folhas de trabalho | `draft.Sections.Item(s).Type == 0` → `sec.Sheets.Item(i)` |
| Folha ativa | `draft.ActiveSheet` |
| Tamanho da folha | `folha.SheetSetup.SheetWidth`, `.SheetHeight` |
| Vincular modelo | `draft.ModelLinks.Add(caminho)` |
| Criar vista | `folha.DrawingViews.AddPartView(link, orient, escala, x, y, 0)`, `AddByFold(vistaBase, dobra, x, y)` |
| Mexer na vista | `vista.SetViewOrientation(vx,vy,vz, lx,ly,lz)`, `vista.Update()`, `vista.SetOrigin(x,y)`, `vista.GetOrigin(...)`, `vista.ScaleFactor`, `vista.ModelToView(...)`, `vista.DVLines2d`, `vista.Delete()` |
| Cotas | `folha.Dimensions` (passe `.Reference` do elemento da vista) |
| Exportar PDF | `draft.Activate(); draft.SaveCopyAs(pdf)` (+ opção global 172) |

---

## Apêndice C — Enums mais usados, com valores conferidos

Valores lidos com `python .claude/skills/solid-edge-com/scripts/apiq.py enum <nome>` (índice de uma build, SE 2026; **valores variam entre versões**: ao mudar de versão, reconfira). Pesquisa reversa de um número que apareceu num log: `apiq.py value <n>`.

**Tipo inteiro para comparar** (a pegadinha): os `igCylinder`, `igPlane` etc. são **negativos** como `int32`, então `uint` lança ou nunca casa. Nenhum valor passa de `int.MaxValue` (nem `igFeatureOK`); compare tudo como `long` (`Convert.ToInt64`).

### C.1 Status de recurso, `FeatureStatusConstants` (compare como **long**)

| Valor | Nome |
|---|---|
| 1216476310 | igFeatureOK |
| 1216476311 | igFeatureFailed |
| 1216476312 | igFeatureWarned |
| 1216476313 | igFeatureSuppressed |
| 1216476314 | igFeatureRolledBack |

### C.2 Consulta de topologia (para **indexar** `Faces[...]`, `Edges[...]`), `FeatureTopologyQueryTypeConstants`

| Valor | Nome | | Valor | Nome |
|---|---|---|---|---|
| 1 | igQueryAll | | 6 | igQueryPlane |
| 2 | igQueryRoundable | | 7 | igQueryCone |
| 3 | igQueryStraight | | 8 | igQueryTorus |
| 4 | igQueryEllipse | | 9 | igQuerySphere |
| 5 | igQuerySpline | | 10 | igQueryCylinder |

### C.3 Tipo lido de um objeto, `GNTTypePropertyConstants` (**não** é o enum que indexa)

| Valor | Nome | | Valor | Nome |
|---|---|---|---|---|
| 167551091 | igBody | | -1909484335 | igPlane |
| 167551075 | igFace | | -114972029 | igCylinder |
| 167551093 | igEdge | | -114972031 | igCone |
| 167551101 | igVertex | | -114972027 | igSphere |
| 167551109 | igLine | | -114972025 | igTorus |
| 167551105 | igCircle | | 1465959633 | igBSplineSurface |
| 167551107 | igEllipse | | 167551103 | igBSplineCurve |

### C.4 Modelagem e perfis

| Enum | Valores |
|---|---|
| `ModelingModeConstants` | 1 seModelingModeSynchronous, 2 seModelingModeOrdered |
| `ProfileValidationType` | 1 igProfileClosed, 4 igProfileSingle, 8 igProfileNoSelfIntersect, 16 igProfileRefAxisRequired, 32 igProfileNoRefAxisIntersect, 8192 igProfileAllowNested, 524288 igProfileAllowPointsAsProfiles (combine com `|`: `1 \| 8192` = 8193) |
| `FeaturePropertyConstants` (lado e extensão) | 1 igLeft, 2 igRight, 3 igSymmetric, 4 igInside, 5 igOutside, 13 igFinite, 16 igThroughAll, 172 igNonSymmetric |
| `FeaturePropertyConstants` (furos) | 33 igRegularHole, 34 igCounterboreHole, 35 igCountersinkHole, 36 igCounterdrillHole, 37 igTappedHole (é de `TreatmentType`, **não** de `HoleType`), 38 igTaperedHole, 44 igNone, 145 igVBottomDimToFlat, 146 igVBottomDimToV, 164 igRegularThread, 165 igStraightPipeThread, 166 igTaperedPipeThread |
| `PhysicalThreadErrorCode` | 0 NoError, 1 Unknown, 2 ProfileCreation, 3 HelixCreation, 4 BooleanOperation, 5 InvalidThreadType, 6 InvalidPitchValue, 7 DisabledByAdmin |
| `KeypointIndexConstants` (para `AddKeypoint`) | linha: 0 igLineStart, 1 igLineEnd, 2 igLineMiddle; arco: 0 igArcCenter, 1 igArcStart, 2 igArcEnd, 3 igArcMiddle; círculo: 0 igCircleCenter |
| `UnitTypeConstants` (variáveis) | 1 igUnitDistance, 58 igUnitScalar |

⚠️ `FeaturePropertyConstants` é **um enum só para dezenas de propriedades**: o SE não reclama quando você passa um valor legal em *outra* propriedade; ele substitui. Releia o que gravou.

### C.5 Documento e montagem

| Enum | Valores |
|---|---|
| `DocumentTypeConstants` | 1 igPartDocument, 2 igDraftDocument, 3 igAssemblyDocument, 4 igSheetMetalDocument, 5 igUnknownDocument, 6 igWeldmentDocument, 7 igWeldmentAssemblyDocument, 8 igSyncPartDocument, 9 igSyncSheetMetalDocument, 10 igSyncAssemblyDocument, 11 igAssemblyViewerDocument, 12 igPartViewerDocument, 13 igDraftViewerDocument |
| `OccurrenceStatusConstants` | 1 WellDefined, 2 Fixed, 4 UnderDefined, 32776 OverDefined, 32784 NotConsistent, 32800 NotChanged, 32832 NonAlgebraic, 32896 Unknown |
| `DocumentStatus` | 0 igStatusAvailable, 1 igStatusInWork, 2 igStatusInReview, 3 igStatusReleased, 4 igStatusBaselined, 5 igStatusObsolete (e 6 igStatusUnknown no `constant.tlb`) |

### C.6 Desenho

| Enum | Valores |
|---|---|
| `ViewOrientationConstants` | 1 igTopView, 2 igRightView, 3 igLeftView, 4 igFrontView, 5 igBottomView, 6 igBackView, 7 igTopBackLeftView, 8 igTopFrontLeftView, **9 igTopFrontRightView** (a isométrica do repositório), 10 igTopBackRightView, 11 a 14 as quatro inferiores, 15 a 30 as dimétricas e trimétricas |
| `FoldTypeConstants` (`AddByFold`) | 1 igFoldUp, 2 igFoldDown, 3 igFoldRight, 4 igFoldLeft |
| `PartDrawingViewTypeConstants` | 0 sePartDesignedView |
| `SheetSectionTypeConstants` | -1 Unknown, 0 igWorkingSection, 1 igBackgroundSection, 2 igDrawingViewSection, 3 ig2dModelSection, 4 igBlockViewSection |
| `DraftSaveAsPDFSheetOptionsConstants` | 0 ActiveSheet, 1 AllSheets, 2 SelectedSheets |

### C.7 `ApplicationGlobalConstants` (use a numeração do `framewrk.tlb` / `constant.tlb`)

| Valor | Nome |
|---|---|
| 20 | seApplicationGlobalCheckInOnClose |
| 25 | seApplicationGlobalOfflineMode |
| 30 | seApplicationGlobalEnableThreadedDisplay |
| 61 | seApplicationGlobalHoleSizeFile |
| 168 a 174 | DraftSaveAsPDF: 168 SaveAllColorsBlack, 169 IncludeGridDisplay, 170 TransparentDVBackgrounds, 171 PrintQualityDPI, **172 SheetOptions**, 173 SheetsRange, 174 UseIndividualSheetSizes |
| 406 | seApplicationGlobalThreadDisplayMode |
| 470 | seApplicationGlobalDraftSaveAsPDFAutoRotateSheetsForTextReadability |
| 498 | seApplicationGlobalHolesDatabaseFolder |

⚠️ O mesmo nome existe em `DesMgr.tlb` / `RevMgr.tlb` com **outra numeração** (`CheckInOnClose` = 0, `OfflineMode` = 5). Usar a errada lê ou grava o parâmetro errado, **sem erro**.

---

## Apêndice D — Onde aprender mais: ordem de leitura do repositório

Os caminhos são relativos à pasta `docs/`. Leia só o que a tarefa pedir; a ordem abaixo vai do mais confiável (medido ao vivo) ao mais amplo.

| # | Arquivo | Para quê |
|---|---|---|
| 1 | `../.claude/skills/solid-edge-com/SKILL.md` | As regras de ouro e o laço de descoberta; o índice de todo o resto |
| 2 | `../.claude/skills/solid-edge-com/references/errors.md` | A tabela de erros de campo (base do Capítulo 11) |
| 3 | `../.claude/skills/solid-edge-com/references/com-rules.md` | Marshaling, `[out]`, `SAFEARRAY`, enums, com evidência |
| 4 | `../.claude/skills/solid-edge-com/references/connecting.md` | Conexão, filtro OLE, travamentos, instância errada |
| 5 | `../.claude/skills/solid-edge-com/references/modeling-recipes.md` | Receitas medidas de modelagem (blocos, furos, padrões, ranhuras, revoluções) |
| 6 | `../.claude/skills/solid-edge-com/references/api-signatures.md` | Assinaturas e enums confirmados; desfazer; edição no contexto |
| 7 | `../.claude/skills/solid-edge-com/references/assembly-relations.md` | Relações que governam de verdade; o aterramento |
| 8 | `../.claude/skills/solid-edge-com/references/draft-properties-events.md` | Folhas, vistas, cotas, GD&T, PDF, eventos |
| 9 | `../.claude/skills/solid-edge-com/references/localization.md` | Nomes traduzidos |
| 10 | `../.claude/skills/solid-edge-com/references/addin-ribbon.md` | Add-in de ribbon, registro, deploy, `comhost` |
| 11 | `../.claude/skills/solid-edge-com/references/variables.md` | Variáveis e cotas dirigindo geometria |
| 12 | `../.claude/skills/solid-edge-com/references/discovery.md` e `inventory-and-binding.md` | Dump do typelib, espião, interops, `apiq.py` |
| 13 | `../.claude/skills/solid-edge-com/references/mesh-reverse.md`, `edm-electrode.md` | Malha para sólido; fluxo do eletrodo |
| 14 | `MEMORIA_SOLID_EDGE_COM.md` e `GUIA_SOLID_EDGE_COM.md` | Memória histórica (**seções 5 e 6 / 9 em parte superadas**; ver nota abaixo) |
| 15 | `MANUAL.md`, `INTER-PART.md`, `PLANO_MOLDE.md`, `PLANO_TESTE_SE.md` | Como cada funcionalidade funciona; o beco do Inter-Part; porta-molde; validações pendentes |
| 16 | `api/` (`README.md`, `SolidEdgePart.md`, `constants.md`...) | Referência gerada do dump |
| 17 | `../src/AutoEDM.Core/Com/` (`ComInterop.cs`, `OleMessageFilter.cs`, `SolidEdgeConnector.cs`, `ModelingEnvironment.cs`, `SketchScope.cs`, `ComDiagnostics.cs`) | Código que roda: a infraestrutura COM |
| 18 | `../src/AutoEDM.Core/Model/Units.cs` e `Electrode/BlankModeler.cs` | Conversão de unidades; o bloco por esboço e extrusão |
| 19 | `../src/AutoEDM.AddIn/` (`ElectrodeAddIn.cs`, `ElectrodeRibbon.cs`, `Ribbon.xml`) | O add-in de verdade |
| 20 | `../tools/*Probe/Program.cs` | O padrão "sonda descartável" (`DrawingProbe`, `PathFinderProbe`, `UndoProbe`) |

**Não confie sem conferir:**

- `PROJECT.md` (roadmap de julho de 2026) e a seção de edição no contexto de `COM_INTEGRATION.md` (`Occurrence.Activate = true` foi **refutado**).
- `SolidEdge_API_COM_Referencia_Completa.md` e `SolidEdge_API_COM_Assinaturas_Enums_Fluxos.md`: catálogos amplos **não medidos**; use como mapa de nomes e confira cada assinatura no `apiq.py`.
- `MEMORIA_SOLID_EDGE_COM.md` §5 e `GUIA_SOLID_EDGE_COM.md` §9 dizem que `[out]` volta vazio no late binding sem `ParameterModifier`. A medição posterior (`com-rules.md`) mostra que isso vale **só** para `Type.InvokeMember`; com `dynamic` e `ref`/`out` funciona sem modificador. Vale a fonte mais nova.

**Um caminho de estudo curto:** SKILL.md, depois `errors.md`, depois um `*Probe` rodando contra uma peça descartável, depois `modeling-recipes.md`; só então o código de `src/`. Sempre que um comportamento for confirmado ou refutado ao vivo, registre na receita com a data e o modo de confirmação.

---

## Sobre este livro: de onde ele veio e como mantê-lo

**De onde veio.** Cada capítulo foi escrito a partir de três fontes, nesta ordem de confiança:
o que o projeto **mediu no Solid Edge ao vivo** (`../.claude/skills/solid-edge-com/references/`,
`MEMORIA_SOLID_EDGE_COM.md`, `GUIA_SOLID_EDGE_COM.md`, `INTER-PART.md`, `MANUAL.md`), o **código que
roda** em `../src/AutoEDM.Core` e o **índice da type library** consultado com `apiq.py`. Os nomes de
membros citados foram conferidos contra esse índice. Os programas completos dos Capítulos 2 e 12 e os
trechos do Capítulo 3 **compilam** (net472, net8.0-windows e net10.0-windows), mas foram **montados a
partir de receitas medidas** e não rodaram inteiros contra um SE: rode-os primeiro numa peça descartável.

**O que ficou em aberto.** Os capítulos que tinham dúvida terminam com uma seção "Não verificado"
(Capítulos 9 e 10), e o texto marca com 📘 tudo o que só a typelib garante. Os pontos em aberto mais
importantes para quem for medir:

- `PlanarRelation3d.NormalsAligned`: as fontes se contradizem e o reteste não decidiu (Cap. 8).
- Eventos de aplicação **dentro** de um add-in: as duas condições foram medidas num `.exe` (Cap. 10).
- Add-in em .NET 10 pelo comhost: o objeto COM ativa, mas o SE nunca instanciou a classe (Cap. 10).
- O message filter do repo (`../src/AutoEDM.Core/Com/OleMessageFilter.cs`) repete só em
  `SERVERCALL_RETRYLATER`; a skill recomenda tratar também `SERVERCALL_REJECTED`, e esse caminho
  nunca foi exercitado contra um SE ocupado (Caps. 2, 3 e 11).
- O placeholder dos parâmetros `[in,out]`: `GetRange` funciona com `double[0]` e outros métodos com
  `double[3]`; ninguém mediu por quê (Cap. 7).
- Desenho a partir do template padrão do SE (as medições usaram o template da casa) (Caps. 9 e 12).

**Como manter.** Quando uma medição nova contradisser este livro, a medição vence: registre-a
primeiro na memória do projeto (`MEMORIA_SOLID_EDGE_COM.md` ou o `references/` da skill) e depois
corrija o capítulo, trocando o selo. As ilustrações são SVG escritos à mão em
`livro-api-se/img/` (paleta e estilo fixos, descritos na abertura): edite o SVG, não uma exportação.
