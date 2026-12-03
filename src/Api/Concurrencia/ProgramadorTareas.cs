using System;
using System.Threading;
using Nucleo;

namespace Api.Concurrencia;
public sealed class TareaPeriodica
{
    public TareaPeriodica(string nombre, string descripcion, int hora, int minuto, TimeSpan? intervalo = null)
    {
        Nombre = nombre ?? throw new ArgumentNullException(nameof(nombre));
        Descripcion = descripcion ?? string.Empty;
        Hora = hora;
        Minuto = minuto;
        Intervalo = intervalo;
    }
    public string Nombre { get; }
    public string Descripcion { get; }
    public int Hora { get; }
    public int Minuto { get; }
    public TimeSpan? Intervalo { get; }
    public bool EsPeriodica => Intervalo.HasValue;
    public override string ToString() => $"{Nombre} ({Descripcion})";
}
public sealed class ProgramadorTareas : IDisposable
{
    private const long TiempoInfinito = Timeout.Infinite;
    private const int PeriodoMaximoMilisegundos = 2_000_000_000; 

    private readonly object _candado = new object();
    private readonly Func<IReloj> _obtenerReloj;
    private readonly Action<TareaPeriodica> _ejecutar;
    private readonly Action<string, string?>? _registro;

    private Timer?[] _temporizadores = Array.Empty<Timer?>();
    private TareaPeriodica[] _tareas = Array.Empty<TareaPeriodica>();
    private DateTime[] _proximosDisparos = Array.Empty<DateTime>();
    private bool _activo;
    private bool _desechado;
    public ProgramadorTareas(Func<IReloj> obtenerReloj, Action<TareaPeriodica> ejecutar, Action<string, string?>? registro = null)
    {
        _obtenerReloj = obtenerReloj ?? throw new ArgumentNullException(nameof(obtenerReloj));
        _ejecutar = ejecutar ?? throw new ArgumentNullException(nameof(ejecutar));
        _registro = registro;
    }
    private IReloj Reloj => _obtenerReloj();
    public bool Activo => _activo;

    public void Iniciar(params TareaPeriodica[] tareas)
    {
        if (tareas is null || tareas.Length == 0)
        {
            return;
        }

        lock (_candado)
        {
            if (_desechado)
            {
                throw new ObjectDisposedException(nameof(ProgramadorTareas));
            }

            if (_activo)
            {
                throw new InvalidOperationException("El programador ya está activo.");
            }

            _tareas = new TareaPeriodica[tareas.Length];
            _temporizadores = new Timer?[tareas.Length];
            _proximosDisparos = new DateTime[tareas.Length];

            for (int i = 0; i < tareas.Length; i++)
            {
                _tareas[i] = tareas[i];
                _temporizadores[i] = null;
            }

            for (int i = 0; i < _tareas.Length; i++)
            {
                ProgramarIndice(i);
            }

            _activo = true;
        }

        _registro?.Invoke("INFO", $"ProgramadorTareas activo con {_tareas.Length} tarea(s).");
    }
    public void Detener()
    {
        lock (_candado)
        {
            _activo = false;

            for (int i = 0; i < _temporizadores.Length; i++)
            {
                Timer? temporizador = _temporizadores[i];
                if (temporizador is not null)
                {
                    temporizador.Dispose();
                    _temporizadores[i] = null;
                }
            }
        }

        _registro?.Invoke("INFO", "ProgramadorTareas detenido.");
    }
    public string DescribirProximoDisparo()
    {
        lock (_candado)
        {
            if (_tareas.Length == 0)
            {
                return "sin tareas programadas";
            }

            string[] partes = new string[_tareas.Length];
            for (int i = 0; i < _tareas.Length; i++)
            {
                DateTime local = TimeZoneInfo.ConvertTimeFromUtc(_proximosDisparos[i], Reloj.ZonaHoraria);
                partes[i] = _tareas[i].Nombre + "=" + local.ToString("yyyy-MM-dd HH:mm:ss");
            }

            return string.Join(" | ", partes);
        }
    }

    private void ReprogramarDiaria(int indice)
    {
        lock (_candado)
        {
            if (!_activo || _temporizadores[indice] is null)
            {
                return;
            }

            DateTime siguienteUtc = FormatoUtc.SiguienteOcurrenciaUtc(
                Reloj.AhoraUtc,
                Reloj.ZonaHoraria,
                _tareas[indice].Hora,
                _tareas[indice].Minuto);

            _proximosDisparos[indice] = siguienteUtc;
            _temporizadores[indice]!.Change(CalcularMilisegundos(siguienteUtc), TiempoInfinito);
        }
    }
    private void ProgramarIndice(int indice)
    {
        TareaPeriodica tarea = _tareas[indice];
        long milisegundos;
        long periodo = TiempoInfinito;

        if (tarea.EsPeriodica)
        {
            long intervalo = (long)tarea.Intervalo!.Value.TotalMilliseconds;
            if (intervalo < 1)
            {
                intervalo = 1;
            }

            milisegundos = intervalo;
            periodo = intervalo;
            _proximosDisparos[indice] = Reloj.AhoraUtc.AddMilliseconds(intervalo);
        }
        else
        {
            DateTime proximo = FormatoUtc.SiguienteOcurrenciaUtc(
                Reloj.AhoraUtc, Reloj.ZonaHoraria, tarea.Hora, tarea.Minuto);
            _proximosDisparos[indice] = proximo;
            milisegundos = CalcularMilisegundos(proximo);
        }

        int capturado = indice;
        TimerCallback callback = _ => CallbackSeguro(capturado);

        Timer? existente = _temporizadores[indice];
        if (existente is null)
        {
            _temporizadores[indice] = new Timer(callback, null, milisegundos, periodo);
        }
        else
        {
            existente.Change(milisegundos, periodo);
        }

        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(_proximosDisparos[indice], Reloj.ZonaHoraria);
        _registro?.Invoke("INFO", $"Tarea '{tarea.Nombre}' programada para {local:yyyy-MM-dd HH:mm:ss} (hora local).");
    }
    private void CallbackSeguro(int indice)
    {
        TareaPeriodica tarea;
        lock (_candado)
        {
            if (!_activo || _desechado || indice < 0 || indice >= _tareas.Length)
            {
                return;
            }

            tarea = _tareas[indice];
        }

        try
        {
            _ejecutar(tarea);
        }
        catch (Exception ex)
        {
            _registro?.Invoke("ERROR", $"La tarea '{tarea.Nombre}' falló: {ex.Message}");
        }
        finally
        {
            if (!tarea.EsPeriodica)
            {
                ReprogramarDiaria(indice);
            }
        }
    }
    private long CalcularMilisegundos(DateTime objetivoUtc)
    {
        double diferencia = (objetivoUtc - Reloj.AhoraUtc).TotalMilliseconds;
        if (diferencia < 0)
        {
            diferencia = 0;
        }

        if (diferencia > PeriodoMaximoMilisegundos)
        {
            return PeriodoMaximoMilisegundos;
        }

        return (long)diferencia;
    }

    public void Dispose()
    {
        Detener();
        lock (_candado)
        {
            _desechado = true;
        }
    }
}