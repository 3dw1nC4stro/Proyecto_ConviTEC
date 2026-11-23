using System; 
using System.Globalization;

namespace Nucleo; 
public static class FormatoUtc
{
    private const string Patron = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    public static string ATexto(DateTime valor)
    {
        DateTime utc = valor.Kind switch
        {
            DateTimeKind.Utc => valor, 
            DateTimeKind.Local => valor.ToUniversalTime(),
            _ => DateTime.SpecifyKind(valor, DateTimeKind.Utc)
        };
        return utc.ToString(Patron, CultureInfo.InvariantCulture);
    }

    public static bool IntentarLeer(string? texto, out DateTime valorUtc)
    {
        valorUtc = default;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false; 
        }

        if (!DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime leido))
        {
            return false;
        }

        valorUtc = leido.Kind switch
        {
            DateTimeKind.Utc => leido,
            DateTimeKind.Local => leido.ToUniversalTime(),
            _ => DateTime.SpecifyKind(leido, DateTimeKind.Utc)
        };
        return true; 
    }

    public static DateTime SiguienteOcurrenciaUtc(DateTime ahoraUtc, TimeZoneInfo zona, int hora, int minuto)
    {
        DateTime ahoraLocal = TimeZoneInfo.ConvertTimeFromUtc(ahoraUtc, zona);
        DateTime objetivoLocal = new DateTime(ahoraLocal.Year, ahoraLocal.Month, ahoraLocal.Day, hora, minuto, 0, DateTimeKind.Unspecified);

        if (objetivoLocal <= ahoraLocal)
        {
            objetivoLocal = objetivoLocal.AddDays(1);
        }
        return TimeZoneInfo.ConvertTimeToUtc(objetivoLocal, zona);
    }
}