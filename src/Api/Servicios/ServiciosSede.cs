using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Api.Configuracion;
using Api.Mensajeria;
using Nucleo;
using Persistencia;

namespace Api.Concurrencia;
public sealed class ServiciosSede : IAsyncDisposable
{
    private readonly ConfiguracionSede _configuracion;
    private readonly IMapaTiposJson _mapaTipos;
    private readonly ISerializadorJson _serializador;
    private readonly Action<string, string?> _registro;
    private readonly object? _candadoSede;
    private GestorMensajes? _mensajes;
    private bool _desechado;
    public ServiciosSede(
        ConfiguracionSede configuracion,
        IMapaTiposJson mapaTipos,
        ISerializadorJson serializador,
        Action<string, string?> registro,
        object? candadoSede = null)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _mapaTipos = mapaTipos ?? throw new ArgumentNullException(nameof(mapaTipos));
        _serializador = serializador ?? throw new ArgumentNullException(nameof(serializador));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _candadoSede = candadoSede;
        Manejadores = new ManejadoresSede(registro);
    }
    public Action? CargarRepositoriosDelegado { get; set; }
    public Action? ConstruirEstructurasDelegado { get; set; }
    public Func<SolicitudSincronizacion, SolicitudSincronizacion>? PrepararSincronizacionDelegado { get; set; }
    public ManejadoresSede Manejadores { get; }

    /// <summary>Permite usar otro transporte (por ejemplo MensajeroEnMemoria en pruebas). Si es null se usa RabbitMQ.</summary>
    public Func<IMensajero>? CrearMensajero { get; set; }
    public GestorMensajes? Mensajes => _mensajes;
    public bool MensajeriaConectada => _mensajes is not null && _mensajes.Conectado;
    public RegistroDeduplicacion? Deduplicacion => _mensajes?.Deduplicacion;
    internal void CargarRepositorios()
    {
        _registro("INFO", $"[{_configuracion.Codigo}] Cargando repositorios desde '{_configuracion.RutaDirectorioDatos}'.");
        CargarRepositoriosDelegado?.Invoke();
    }
    internal void ConstruirEstructuras()
    {
        _registro("INFO", $"[{_configuracion.Codigo}] Construyendo estructuras en memoria.");
        ConstruirEstructurasDelegado?.Invoke();
    }
    internal async Task ConectarMensajeriaAsync(IReloj reloj, IRegistroProcesados? registroProcesados)
    {
        _registro("INFO", string.Format(
            "[{0}] Conectando a RabbitMQ en {1}.", _configuracion.Codigo, _configuracion.Rabbit.ToString()));

        RegistroDeduplicacion deduplicacion = new RegistroDeduplicacion(registroProcesados, _registro);
        RegistroManejadores tabla = Manejadores.ConstruirRegistro();

        GestorMensajes gestor = new GestorMensajes(
            _configuracion.Codigo,
            CrearMensajero?.Invoke() ?? CrearMensajeroRabbit(),
            new SerializadorMensajes(),
            deduplicacion,
            tabla,
            reloj,
            _registro,
            _candadoSede)
        {
            TimeoutReserva = TimeSpan.FromSeconds(_configuracion.TimeoutReservaSegundos)
        };

        _mensajes = gestor;
        await gestor.ConectarAsync().ConfigureAwait(false);

        if (gestor.Conectado)
        {
            _registro("INFO", $"[{_configuracion.Codigo}] Conexión de mensajería establecida.");
        }
    }
    // Método aparte: así RabbitMQ.Client solo se carga si de verdad se usa RabbitMQ.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private IMensajero CrearMensajeroRabbit() => new MensajeroRabbit(_configuracion, _registro);

    internal async Task PublicarSolicitudSincronizacionAsync()
    {
        _registro("INFO", $"[{_configuracion.Codigo}] Publicando SolicitudSincronizacion a las sedes conocidas.");

        if (_mensajes is null)
        {
            _registro("ADVERTENCIA", $"[{_configuracion.Codigo}] Publicación de sincronización omitida (mensajería no construida).");
            return;
        }

        SolicitudSincronizacion solicitud = new SolicitudSincronizacion
        {
            SedeSolicitante = _configuracion.Codigo,
            SedeDestino = string.Empty,
            IdMensaje = _mensajes.NuevoIdMensaje()
        };

        if (PrepararSincronizacionDelegado is not null)
        {
            solicitud = PrepararSincronizacionDelegado(solicitud);
        }

        await _mensajes.PublicarAsync(solicitud).ConfigureAwait(false);
    }
    internal void DetenerMensajeria()
    {
        GestorMensajes? gestor = _mensajes;
        if (gestor is null)
        {
            return;
        }

        try
        {
            gestor.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _registro("INFO", $"[{_configuracion.Codigo}] Mensajería cerrada; la conexión con el broker se liberó.");
        }
        catch (Exception ex)
        {
            _registro("ADVERTENCIA", $"[{_configuracion.Codigo}] Error al cerrar la mensajería: {ex.Message}");
        }
    }
    public async ValueTask DisposeAsync()
    {
        if (_desechado)
        {
            return;
        }

        _desechado = true;

        if (_mensajes is not null)
        {
            try
            {
                await _mensajes.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _registro("ERROR", $"[{_configuracion.Codigo}] Error al cerrar la mensajería: {ex.Message}");
            }
        }

        _mensajes = null;
    }
}
