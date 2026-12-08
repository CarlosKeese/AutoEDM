using System;
using System.Globalization;
using System.Text;

namespace AutoEDM.Assembly
{
    /// <summary>
    /// Como os 16 doubles de <c>Occurrence.GetMatrix</c> estão arrumados. O Solid Edge não
    /// documenta isso no dump da typelib (a assinatura só diz <c>SAFEARRAY(double)</c>), e
    /// chutar errado troca a rotação pela transposta — que em cavidade INCLINADA dá um eletrodo
    /// deitado para o lado errado, sem erro nenhum aparecer. Por isso o layout é DETECTADO ao
    /// vivo (ver <see cref="OccurrenceTransform.FromMatrix"/>), não assumido.
    /// </summary>
    public enum MatrixLayout
    {
        /// <summary>Translação nos índices 12,13,14 (vetor-linha: <c>p' = p · M</c>).</summary>
        TranslationLast = 0,

        /// <summary>Translação nos índices 3,7,11 (vetor-coluna: <c>p' = M · p</c>).</summary>
        TranslationColumn = 1
    }

    /// <summary>
    /// A pose completa de uma ocorrência na montagem — rotação 3D de verdade, não só o ângulo
    /// em Z.
    ///
    /// POR QUE ISTO EXISTE. "Criar eletrodos" posicionava o eletrodo somando <c>occZmm +
    /// baseZmm</c> e girando só em Z. Com a cavidade INCLINADA (job real MD-14972, rotação
    /// Y = −90°) isso é matematicamente errado: o eixo Z local da cavidade não é paralelo ao Z
    /// da montagem, então somar as coordenadas de Z soma grandezas de eixos diferentes. Pior
    /// que errar feio, ele às vezes ACERTA por coincidência de magnitude — foi o que aconteceu
    /// em 3 dos 5 eletrodos daquele job, escondendo o problema.
    ///
    /// POR QUE MATRIZ E NÃO OS TRÊS ÂNGULOS. <c>Occurrence.GetTransform</c> devolve origem + 3
    /// ângulos, mas NÃO diz em que ordem eles se compõem (Rz·Ry·Rx? Rx·Ry·Rz? intrínseco ou
    /// extrínseco?). Errar a ordem só aparece quando dois eixos giram ao mesmo tempo — ou seja,
    /// exatamente no caso que viemos consertar. <c>GetMatrix</c> entrega a rotação já composta:
    /// não há convenção para adivinhar. Passar o resultado de volta por <c>PutMatrix</c> fecha
    /// o ciclo sem nunca converter para ângulo.
    ///
    /// Convenção interna, única e explícita: <c>p_montagem = R · p_local + t</c>, com R guardado
    /// linha-a-linha e tudo em METROS (a unidade da API COM do Solid Edge).
    /// </summary>
    public sealed class OccurrenceTransform
    {
        private readonly double[] _r;   // 9 valores, _r[linha*3 + coluna]
        private readonly double[] _t;   // 3 valores, metros

        /// <summary>Layout em que a matriz foi lida — e em que ela tem de ser escrita de volta.</summary>
        public MatrixLayout Layout { get; }

        /// <summary>Como o layout foi decidido: batendo com a origem conhecida, ou assumido.</summary>
        public string LayoutEvidence { get; }

        private OccurrenceTransform(double[] r, double[] t, MatrixLayout layout, string evidence)
        {
            _r = r; _t = t; Layout = layout; LayoutEvidence = evidence;
        }

        /// <summary>Translação (metros).</summary>
        public double TxM => _t[0];
        public double TyM => _t[1];
        public double TzM => _t[2];

        /// <summary>
        /// Um elemento da rotação. Só para teste e log — o resto do código não precisa saber
        /// como a rotação está guardada.
        /// </summary>
        public double R(int row, int col) => _r[row * 3 + col];

        /// <summary>
        /// A ocorrência está INCLINADA? Isto é: o eixo Z local ainda é paralelo ao Z da
        /// montagem? Se for, a conta antiga (somar Z, girar em Z) valia; se não, não valia.
        /// A terceira COLUNA de R é a imagem do eixo Z local no espaço da montagem.
        /// </summary>
        public bool IsTilted(double toleranceDeg = 0.5)
        {
            double zx = R(0, 2), zy = R(1, 2), zz = R(2, 2);
            double norm = Math.Sqrt(zx * zx + zy * zy + zz * zz);
            if (norm <= 1e-9) return true;                       // matriz degenerada: trate como suspeita

            // Cosseno COM SINAL, de propósito: o eixo de queima tem direção, não é só uma reta.
            // Uma ocorrência virada de cabeça para baixo tem o Z local antiparalelo ao da
            // montagem — o eletrodo desceria ao contrário — e isso é tão "inclinado" quanto
            // estar deitada. Usar |cos| aqui trataria 180° como se fosse 0°.
            double cos = zz / norm;
            if (cos > 1.0) cos = 1.0; else if (cos < -1.0) cos = -1.0;
            return Math.Acos(cos) > toleranceDeg * Math.PI / 180.0;
        }

        /// <summary>Leva um ponto do espaço LOCAL da ocorrência para o da montagem (metros).</summary>
        public void TransformPointM(double xM, double yM, double zM,
            out double outXM, out double outYM, out double outZM)
        {
            outXM = _r[0] * xM + _r[1] * yM + _r[2] * zM + _t[0];
            outYM = _r[3] * xM + _r[4] * yM + _r[5] * zM + _t[1];
            outZM = _r[6] * xM + _r[7] * yM + _r[8] * zM + _t[2];
        }

        /// <summary>
        /// O caminho de volta: ponto da MONTAGEM → espaço LOCAL da ocorrência (metros). A parte
        /// de rotação é ortonormal, então a inversa é a transposta: <c>p = Rᵀ·(q − t)</c>.
        /// </summary>
        public void InverseTransformPointM(double xM, double yM, double zM,
            out double outXM, out double outYM, out double outZM)
        {
            InverseRotate(xM - _t[0], yM - _t[1], zM - _t[2], out outXM, out outYM, out outZM);
        }

        /// <summary>Direção da MONTAGEM → LOCAL (só rotação, sem translação — é um vetor, não um ponto).</summary>
        public void InverseRotate(double x, double y, double z, out double outX, out double outY, out double outZ)
        {
            outX = _r[0] * x + _r[3] * y + _r[6] * z;
            outY = _r[1] * x + _r[4] * y + _r[7] * z;
            outZ = _r[2] * x + _r[5] * y + _r[8] * z;
        }

        /// <summary>
        /// Caixa (mm) no espaço LOCAL de <paramref name="from"/> → caixa (mm) no espaço LOCAL de
        /// <paramref name="to"/>, passando pela montagem. Os 8 cantos são levados e a caixa é
        /// refeita: exata quando as duas ocorrências têm a mesma orientação (o caso normal dos
        /// postiços de um molde), conservadora (maior) quando não têm.
        ///
        /// Existe porque o "Criar eletrodo (manual)" juntava caixas de faces de PEÇAS DIFERENTES
        /// em coordenadas locais de cada uma e aplicava a pose só da 1ª — com dois postiços
        /// lado a lado o eletrodo saiu 12 mm deslocado (Carlos, 2026-09-24, MD-15335).
        /// </summary>
        public static void MapBoxMm(OccurrenceTransform from, OccurrenceTransform to,
            double[] minMm, double[] maxMm, out double[] outMinMm, out double[] outMaxMm)
        {
            outMinMm = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
            outMaxMm = new[] { double.MinValue, double.MinValue, double.MinValue };
            for (int c = 0; c < 8; c++)
            {
                double x = ((c & 1) == 0 ? minMm[0] : maxMm[0]) / 1000.0;
                double y = ((c & 2) == 0 ? minMm[1] : maxMm[1]) / 1000.0;
                double z = ((c & 4) == 0 ? minMm[2] : maxMm[2]) / 1000.0;
                from.TransformPointM(x, y, z, out double ax, out double ay, out double az);
                to.InverseTransformPointM(ax, ay, az, out double lx, out double ly, out double lz);
                double[] p = { lx * 1000.0, ly * 1000.0, lz * 1000.0 };
                for (int k = 0; k < 3; k++)
                {
                    outMinMm[k] = Math.Min(outMinMm[k], p[k]);
                    outMaxMm[k] = Math.Max(outMaxMm[k], p[k]);
                }
            }
        }

        /// <summary>
        /// A MESMA orientação, numa posição nova (metros). É esta a pose que o eletrodo recebe:
        /// herda a inclinação da cavidade — para que o eixo de queima dele seja o eixo de queima
        /// dela — mas fica na superfície de queima, não na origem da cavidade.
        /// </summary>
        public OccurrenceTransform WithTranslationM(double xM, double yM, double zM) =>
            new OccurrenceTransform((double[])_r.Clone(), new[] { xM, yM, zM }, Layout, LayoutEvidence);

        /// <summary>
        /// Esta pose aplicada DEPOIS de um movimento rígido interno: o resultado leva um ponto
        /// pelo movimento de dentro e só então pela pose desta ocorrência.
        ///
        /// POR QUE ISTO EXISTE. É a conta que preserva a posição ao trocar uma peça repetida por
        /// uma cópia da peça-mestra (ver <see cref="AutoEDM.Import.AssemblyUnifier"/>). Chamando
        /// P a pose da ocorrência duplicada e T o encaixe que leva a geometria da MESTRA sobre a
        /// geometria da DUPLICADA (ambas em coordenadas locais da própria peça), a ocorrência
        /// nova — que aponta para o arquivo da mestra — tem de receber <c>P · T</c>: um ponto p
        /// da mestra vai para T(p) no espaço da duplicada, e de lá para P(T(p)) na montagem,
        /// que é exatamente onde a geometria duplicada estava.
        ///
        /// Os dois casos reais de importação caem na MESMA conta, e é por isso que ela é feita
        /// assim em vez de por casos: quando o tradutor põe cada peça na origem e carrega a
        /// posição na ocorrência, T é quase a identidade e P faz o trabalho; quando ele assa a
        /// posição dentro da geometria e deixa toda ocorrência na identidade, P é a identidade e
        /// T faz o trabalho. Não há ramo a escolher — e portanto não há ramo a errar.
        /// </summary>
        /// <param name="innerR">Rotação do movimento interno, linha-a-linha (convenção de
        /// <see cref="RigidFit"/>, a mesma desta classe).</param>
        /// <param name="innerTM">Translação do movimento interno, em METROS.</param>
        public OccurrenceTransform ComposedWith(double[] innerR, double[] innerTM)
        {
            if (innerR == null || innerR.Length != 9) throw new ArgumentException("rotação interna precisa de 9 valores.", nameof(innerR));
            if (innerTM == null || innerTM.Length != 3) throw new ArgumentException("translação interna precisa de 3 valores.", nameof(innerTM));

            // R = R_externa · R_interna
            var r = new double[9];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    double s = 0;
                    for (int k = 0; k < 3; k++) s += _r[i * 3 + k] * innerR[k * 3 + j];
                    r[i * 3 + j] = s;
                }

            // t = R_externa · t_interna + t_externa
            var t = new double[3];
            for (int i = 0; i < 3; i++)
                t[i] = _r[i * 3] * innerTM[0] + _r[i * 3 + 1] * innerTM[1] + _r[i * 3 + 2] * innerTM[2] + _t[i];

            return new OccurrenceTransform(r, t, Layout, LayoutEvidence);
        }

        /// <summary>
        /// Esta pose vista do espaço LOCAL de <paramref name="viewer"/>: leva um ponto local desta
        /// ocorrência para o local da outra, passando pela montagem (<c>viewer⁻¹ · this</c>).
        /// É a matriz que posiciona dentro da peça do ELETRODO a cópia do corpo da cavidade
        /// (<c>CoordinateSystems.AddByMatrix</c> põe a cópia em M·p — medido em 2026-10-19).
        /// O layout é o desta pose, o mesmo que a SE devolveu no GetMatrix.
        /// </summary>
        public OccurrenceTransform SeenFrom(OccurrenceTransform viewer)
        {
            if (viewer == null) throw new ArgumentNullException(nameof(viewer));
            // R = Rvᵀ · R ;  t = Rvᵀ · (t − tv)
            var r = new double[9];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    double s = 0;
                    for (int k = 0; k < 3; k++) s += viewer._r[k * 3 + i] * _r[k * 3 + j];
                    r[i * 3 + j] = s;
                }
            viewer.InverseRotate(_t[0] - viewer._t[0], _t[1] - viewer._t[1], _t[2] - viewer._t[2],
                out double tx, out double ty, out double tz);
            return new OccurrenceTransform(r, new[] { tx, ty, tz }, Layout, LayoutEvidence);
        }

        /// <summary>
        /// A pose IDENTIDADE, no layout pedido. Serve de pose da ocorrência quando a montagem
        /// importada deixou todas na identidade e a posição está assada na geometria.
        /// </summary>
        public static OccurrenceTransform Identity(MatrixLayout layout = MatrixLayout.TranslationLast) =>
            new OccurrenceTransform(
                new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 },
                new double[] { 0, 0, 0 },
                layout,
                "identidade construída, não lida do Solid Edge");

        /// <summary>
        /// Pose montada a partir da rotação (linha-a-linha, <c>p' = R · p</c>) e da translação em metros,
        /// para escrever no layout já detectado da montagem.
        /// </summary>
        public static OccurrenceTransform FromRotation(double[] r, double[] tM, MatrixLayout layout) =>
            new OccurrenceTransform((double[])r.Clone(), (double[])tM.Clone(), layout, "pose construída pelo AutoEDM");

        /// <summary>
        /// Interpreta os 16 doubles do <c>GetMatrix</c>.
        ///
        /// <paramref name="knownOriginM"/> é a origem lida por <c>GetTransform</c> — que já é
        /// caminho validado no projeto. Ela serve de GABARITO: das duas arrumações possíveis,
        /// vale a que põe a translação onde a origem realmente está. Sem gabarito (null), assume
        /// <see cref="MatrixLayout.TranslationLast"/> e DIZ que assumiu, para o log não fingir
        /// certeza que não tem.
        /// </summary>
        public static OccurrenceTransform FromMatrix(double[] m, double[] knownOriginM = null)
        {
            if (m == null || m.Length < 16)
                throw new ArgumentException("A matriz da ocorrência precisa de 16 valores.", nameof(m));

            var last = new[] { m[12], m[13], m[14] };
            var column = new[] { m[3], m[7], m[11] };

            MatrixLayout layout;
            string evidence;
            if (knownOriginM != null && knownOriginM.Length >= 3)
            {
                double dLast = Distance(last, knownOriginM);
                double dColumn = Distance(column, knownOriginM);
                if (dLast <= dColumn)
                {
                    layout = MatrixLayout.TranslationLast;
                    evidence = $"translação em [12,13,14] bate com a origem do GetTransform (erro {dLast:0.000000} m contra {dColumn:0.000000} m da outra arrumação)";
                }
                else
                {
                    layout = MatrixLayout.TranslationColumn;
                    evidence = $"translação em [3,7,11] bate com a origem do GetTransform (erro {dColumn:0.000000} m contra {dLast:0.000000} m da outra arrumação)";
                }
            }
            else
            {
                layout = MatrixLayout.TranslationLast;
                evidence = "SEM gabarito de origem — arrumação [12,13,14] ASSUMIDA, não confirmada";
            }

            double[] r;
            double[] t;
            if (layout == MatrixLayout.TranslationLast)
            {
                // Vetor-linha (p' = p · M): a linha i de M é a imagem do eixo i local, então a
                // rotação na nossa convenção (p' = R · p) é a TRANSPOSTA do bloco 3x3.
                r = new[] { m[0], m[4], m[8],
                            m[1], m[5], m[9],
                            m[2], m[6], m[10] };
                t = last;
            }
            else
            {
                // Vetor-coluna (p' = M · p): o bloco 3x3 já está na nossa convenção.
                r = new[] { m[0], m[1], m[2],
                            m[4], m[5], m[6],
                            m[8], m[9], m[10] };
                t = column;
            }
            return new OccurrenceTransform(r, t, layout, evidence);
        }

        /// <summary>
        /// De volta aos 16 doubles, NO MESMO layout em que foi lida — escrever na arrumação
        /// errada seria transpor a rotação silenciosamente.
        /// </summary>
        public double[] ToMatrix()
        {
            var m = new double[16];
            if (Layout == MatrixLayout.TranslationLast)
            {
                m[0] = _r[0]; m[4] = _r[1]; m[8] = _r[2];
                m[1] = _r[3]; m[5] = _r[4]; m[9] = _r[5];
                m[2] = _r[6]; m[6] = _r[7]; m[10] = _r[8];
                m[12] = _t[0]; m[13] = _t[1]; m[14] = _t[2];
                m[15] = 1.0;
            }
            else
            {
                m[0] = _r[0]; m[1] = _r[1]; m[2] = _r[2];
                m[4] = _r[3]; m[5] = _r[4]; m[6] = _r[5];
                m[8] = _r[6]; m[9] = _r[7]; m[10] = _r[8];
                m[3] = _t[0]; m[7] = _t[1]; m[11] = _t[2];
                m[15] = 1.0;
            }
            return m;
        }

        /// <summary>Uma linha de log legível — o eixo Z local visto da montagem é o que importa
        /// para EDM (é a direção em que o eletrodo desce).</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "origem ({0:0.0}, {1:0.0}, {2:0.0}) mm; eixo Z local -> ({3:0.000}, {4:0.000}, {5:0.000})",
                _t[0] * 1000.0, _t[1] * 1000.0, _t[2] * 1000.0, R(0, 2), R(1, 2), R(2, 2));
            return sb.ToString();
        }

        private static double Distance(double[] a, double[] b)
        {
            double dx = a[0] - b[0], dy = a[1] - b[1], dz = a[2] - b[2];
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}
