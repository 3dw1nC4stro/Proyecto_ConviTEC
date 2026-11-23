using System; 

namespace Nucleo;
public interface IReloj
{
    DateTime AhoraUtc{get;}
    TimeZoneInfo ZonaHoraria{get;}
    DateTime AhoraLocal{get;}
}

public sealed class RelojSistema: IReloj
{
    private readonly TimeZoneInfo _zonaHoraria;
    public RelojSistema(TimeZoneInfo? zonaHoraria = null)
    {
        _zonaHoraria = zonaHoraria ?? ZonaCostaRica.Obtener();
    }

    public DateTime AhoraUtc => DateTime.UtcNow;
    public TimeZoneInfo ZonaHoraria => _zonaHoraria;
    public DateTime AhoraLocal => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _zonaHoraria);
}

public sealed class RelojSimulado: IReloj
{
    private readonly object _candado = new object();
    private readonly TimeZoneInfo _zonaHoraria;
    private DateTime _ahoraUtc;

    public RelojSimulado(DateTime? momentoInicialUtc = null, TimeZoneInfo? zonaHoraria = null)
    {
        _zonaHoraria = zonaHoraria ?? ZonaCostaRica.Obtener();
        _ahoraUtc = momentoInicialUtc.HasValue
            ? NormalizarUtc(momentoInicialUtc.Value)
            : DateTime.UtcNow;
    }

    public DateTime AhoraUtc
    {
        get
        {
            lock (_candado)
            {
                return _ahoraUtc;
            }
        }
    }

    public TimeZoneInfo ZonaHoraria => _zonaHoraria; 
    public DateTime AhoraLocal => TimeZoneInfo.ConvertTimeFromUtc(AhoraUtc, _zonaHoraria);
    public void Avanzar(TimeSpan intervalo)
    {
        if (intervalo < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(intervalo), "El tiempo simulado no puede retroceder.");
        }
        
        lock (_candado)
        {
            _ahoraUtc = _ahoraUtc.Add(intervalo);
        }
    }

    public void Fijar(DateTime momentoUtc)
    {
        lock (_candado)
        {
            _ahoraUtc = NormalizarUtc(momentoUtc);
        }
    }

    public void FijarHoraLocal(DateTime horaLocal)
    {
        DateTime especificada = DateTime.SpecifyKind(horaLocal, DateTimeKind.Unspecified);
        DateTime utc = TimeZoneInfo.ConvertTimeToUtc(especificada, _zonaHoraria);
        Fijar(utc);
    }

    private static DateTime NormalizarUtc(DateTime valor)
    {
        return valor.Kind switch
        {
            DateTimeKind.Utc => valor,
            DateTimeKind.Local => valor.ToUniversalTime(),
            _ => DateTime.SpecifyKind(valor, DateTimeKind.Utc)
        };
    }
}

public static class ZonaCostaRica
{
    private static readonly TimeSpan Desfase = new TimeSpan(-6, 0, 0);
    private const string IdentificadorIana = "America/Costa_Rica";
    private const string IdentificadorWindows = "Central America Standard Time";

    public static TimeZoneInfo Obtener()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(IdentificadorIana);
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(IdentificadorWindows);
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.CreateCustomTimeZone("CR", Desfase, "Hora de Costa Rica", "Hora de Costa Rica");
            }
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("CR", Desfase, "Hora de Costa Rica", "Hora de Costa Rica");
        }
    }
}