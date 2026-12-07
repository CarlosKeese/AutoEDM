namespace AutoEDM.Selection
{
    /// <summary>
    /// Uma face escolhida na MONTAGEM, já desembrulhada: a <see cref="Face"/> crua (coordenadas
    /// da PEÇA) e, quando a seleção veio embrulhada, a <see cref="Occurrence"/> dona — é ela
    /// que leva a face para as coordenadas da montagem sem adivinhar por nome de documento
    /// (cavidade repetida usa o mesmo .par em várias ocorrências).
    /// </summary>
    public sealed class PickedFace
    {
        public object Face { get; }
        public object Occurrence { get; }
        public string OccurrenceName { get; }

        public PickedFace(object face, object occurrence, string occurrenceName)
        {
            Face = face;
            Occurrence = occurrence;
            OccurrenceName = occurrenceName;
        }
    }
}
