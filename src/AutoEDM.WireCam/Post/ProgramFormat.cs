using System;
using System.Collections.Generic;

namespace AutoEDM.WireCam.Post
{
    /// <summary>
    /// Estrutura do programa que a máquina espera, em volta das passadas: registradores, cabeçalho, prólogo, códigos
    /// especiais da 1ª passada e epílogo. Tudo lido da amostra do Pitágoras; o que cada código FAZ ainda é hipótese
    /// (docs/PLANO_WEDM_CAM.md, seção 2), mas a sequência é a que a máquina já aceita.
    ///
    /// Marcadores aceitos nos textos: {Title}, {SourcePath}, {Created}, {MainPlaneHeight}, {PartHeight}, {Operation},
    /// {StartX}, {StartY} (furo de partida da figura, 4 casas), {StartX1}, {StartY1} (1 casa, para o comentário do furo) e
    /// {G40} ("G40 " só na 1ª figura, como o Pitágoras faz no G00 até o 1º furo) e {Figure} (número da figura, 4 dígitos).
    ///
    /// Programa com várias figuras (amostra 15335.203, 30 furos, 2026-11-28): prólogo; para cada figura
    /// <see cref="FigureTravel"/> (furo fora da origem) ou <see cref="FigureAtOrigin"/> (furo na origem, amostra 15335.109),
    /// [<see cref="TaperOn"/>], as passadas, [<see cref="TaperOff"/>]; epílogo. Figura de dois planos (cônica) usa os
    /// códigos de cônico e o cabeçalho ganha <see cref="HeaderTaper"/>; figura reta (2D) sai num plano só (amostra 15335.201).
    /// </summary>
    public sealed class ProgramFormat
    {
        /// <summary>Registradores zerados no topo do arquivo (H000..H{n-1}); a máquina preenche os offsets.</summary>
        public int Registers { get; set; } = 7;
        public string RegisterAddress { get; set; } = "H";

        /// <summary>Comentários do cabeçalho (sem parênteses). Linha com {SourcePath} some quando não há caminho.</summary>
        public List<string> Header { get; set; } = new List<string>();

        /// <summary>Linhas do cabeçalho que só existem quando o programa tem figura de dois planos (alturas dos planos).</summary>
        public List<string> HeaderTaper { get; set; } = new List<string>();

        /// <summary>Depois do cabeçalho e antes da 1ª figura.</summary>
        public List<ProgramLine> Prologue { get; set; } = new List<ProgramLine>();

        /// <summary>Abertura da figura cujo furo de partida NÃO está na origem: corta o fio, vai ao furo, passa o fio, refaz o G92.</summary>
        public List<ProgramLine> FigureTravel { get; set; } = new List<ProgramLine>();

        /// <summary>Abertura da figura com o furo na origem do programa (sem deslocamento).</summary>
        public List<ProgramLine> FigureAtOrigin { get; set; } = new List<ProgramLine>();

        /// <summary>Abertura de um perfil aberto: igual à do furo, mas com "( USINAGEM {Figure} )" (amostras 15335.211).</summary>
        public List<ProgramLine> FigureTravelOpen { get; set; } = new List<ProgramLine>();

        /// <summary>Liga e desliga o modo de dois planos em volta das passadas de uma figura cônica (G61/G60 na amostra).</summary>
        public string TaperOn { get; set; }
        public string TaperOff { get; set; }

        /// <summary>Regime da entrada na 1ª passada (C096 na amostra); a passada troca para o próprio regime no contorno. Vazio = não usa.</summary>
        public string FirstPassEntry { get; set; }

        /// <summary>Código depois da saída da 1ª passada, antes do G40 (C097 na amostra). Vazio = não usa.</summary>
        public string FirstPassExit { get; set; }

        /// <summary>Parada antes da ponte (M00).</summary>
        public string Stop { get; set; } = "M00";

        public List<ProgramLine> Epilogue { get; set; } = new List<ProgramLine>();

        public string DateFormat { get; set; } = "dd/MM/yyyy HH:mm:ss";
        public string HeightFormat { get; set; } = "0.000";
        public string OperationFormat { get; set; } = "0000";
    }

    /// <summary>Uma linha fixa do programa: um bloco numerado ("G21 G90", "( USINAGEM {Operation} )") ou um comentário solto.</summary>
    public sealed class ProgramLine
    {
        /// <summary>Palavras do bloco (recebe número N). Pode terminar num comentário entre parênteses.</summary>
        public string Block { get; set; }

        /// <summary>Linha só de comentário, sem número (texto sem os parênteses).</summary>
        public string Comment { get; set; }

        public override string ToString()
        {
            return Block != null ? "Block: " + Block : "Comment: " + Comment;
        }
    }

    /// <summary>Dados de cabeçalho de um programa.</summary>
    public sealed class WireJob
    {
        public string Title { get; set; }
        public string SourcePath { get; set; }
        public DateTime Created { get; set; } = DateTime.Now;
        /// <summary>Altura do plano principal (base) e da peça, em mm: no ISO só vão em comentário; a máquina usa a própria configuração.</summary>
        public double MainPlaneHeight { get; set; }
        public double PartHeight { get; set; }
        public int Operation { get; set; } = 1;
    }
}
