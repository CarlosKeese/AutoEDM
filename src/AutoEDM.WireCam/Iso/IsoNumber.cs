using System;
using System.Globalization;

namespace AutoEDM.WireCam.Iso
{
    /// <summary>Números do ISO: "X-0.4714", "Y2.", "C096". Sempre ponto decimal, nunca a cultura da máquina.</summary>
    public static class IsoNumber
    {
        /// <summary>
        /// Coordenada com até <paramref name="decimals"/> casas, sem zeros à direita; inteiro sai com ponto
        /// ("2.", "0.") e zero negativo vira "0." (o controle não precisa ver "-0.").
        /// </summary>
        public static string FormatDecimal(double value, int decimals)
        {
            double r = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            if (r == 0) r = 0; // -0.0 == 0: troca pelo zero positivo
            string s = r.ToString("0." + new string('#', Math.Max(decimals, 1)), CultureInfo.InvariantCulture);
            if (decimals == 0)
                s = r.ToString("0", CultureInfo.InvariantCulture);
            return s.IndexOf('.') < 0 ? s + "." : s;
        }

        /// <summary>Endereço inteiro com zeros à esquerda: 1 com 4 dígitos → "0001".</summary>
        public static string FormatInteger(int value, int digits)
        {
            if (value < 0)
                return "-" + (-value).ToString(new string('0', Math.Max(digits, 1)), CultureInfo.InvariantCulture);
            return value.ToString(new string('0', Math.Max(digits, 1)), CultureInfo.InvariantCulture);
        }

        public static bool TryParse(string text, out double value)
        {
            return double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value);
        }
    }
}
