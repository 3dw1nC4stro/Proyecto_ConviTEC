using System;
using System.Threading;
using System.Threading.Tasks;
using Api.Configuracion;
using Api.Concurrencia;
using Api.Mensajeria;
using Nucleo;
using Persistencia;
using Microsoft.Extensions.Logging;

namespace Api.Sede;
public enum EstadoSede
{
    Iniciando = 0,
    Lista = 1,
    Detenida = 2,
    ConErrores = 3
}

public sealed class SedeConviTEC : IAsyncDisposable
{
    private readonly ConfiguracionSede _configuracion;
    private readonly ILogger<SedeConviTEC> _registro;
    private readonly object _candado = new object();
    private readonly ProgramadorTareas _programador;
    private readonly RepositorioDocumentoJson<EstadoOperacionSede> _repositorioEstado;
    private readonly ServiciosSede _servicios;
    private readonly FabricaMensajes _fabrica;
    private IRegistroProcesados? _registroProcesados;

    private IReloj _reloj;
    private volatile EstadoSede _estado = EstadoSede.Iniciando;
    private bool _iniciada;
    private int _disparosProcesados;
    private int _mensajesProcesados;
    private int _peticionesProcesadas;

    public SedeConviTEC(ConfiguracionSede configuracion, ILogger<SedeConviTEC> registro)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _reloj = new RelojSistema();

        MapaTipos = new MapaTiposJson();
        Serializador = new SerializadorJson(MapaTipos);

        _repositorioEstado = new RepositorioDocumentoJson<EstadoOperacionSede>(
            configuracion.RutaDatos("estado.json"),
            Serializador,
            nombre: "estado",
            registro: Registrar);

        _servicios = new ServiciosSede(configuracion, MapaTipos, Serializador, Registrar);
        _fabrica = new FabricaMensajes(configuracion.Codigo, new RelojDeSede(this));
        _programador = new ProgramadorTareas(() => _reloj, EjecutarTareaProgramada, Registrar);
    }
    public string Codigo => _configuracion.Codigo;
    public ConfiguracionSede Configuracion => _configuracion;
    public object Candado => _candado;
    public IReloj Reloj => _reloj;
    public IRegistroProcesados? RegistroProcesados => _registroProcesados;
    public ServiciosSede Servicios => _servicios;
    public FabricaMensajes Fabrica => _fabrica;
    public MapaTiposJson MapaTipos { get; }
    public ISerializadorJson Serializador { get; }
    public EstadoSede Estado => _estado;

    public void UsarReloj(IReloj reloj)
    {
        if (reloj is null)
        {
            throw new ArgumentNullException(nameof(reloj));
        }

        lock (_candado)
        {
            if (_iniciada)
            {
                throw new InvalidOperationException("El reloj solo puede sustituirse antes de iniciar la sede.");
            }

            _reloj = reloj;
        }
    }
    public void UsarRepositorioSede(IRegistroProcesados registroProcesados)
    {
        lock (_candado)
        {
            if (_iniciada)
            {
                throw new InvalidOperationException("El repositorio de la sede solo puede conectarse antes de iniciar la sede.");
            }

            _registroProcesados = registroProcesados;
        }
    }

    public void CargarRepositorios()
    {
        lock (_candado)
        {
            try
            {
                _servicios.CargarRepositorios();
            }
            catch (ArchivoCorruptoException ex)
            {
                _registro.LogWarning(
                    "Archivo corrupto en la sede {Codigo}: {Mensaje} Se continúa con una colección vacía.",
                    Codigo, ex.Message);
            }
        }
    }

    public async Task IniciarAsync()
    {
        lock (_candado)
        {
            if (_iniciada)
            {
                return;
            }
        }
        _servicios.ConstruirEstructuras();
        await _servicios.ConectarMensajeriaAsync(_reloj, _registroProcesados).ConfigureAwait(false);
        await _servicios.PublicarSolicitudSincronizacionAsync().ConfigureAwait(false);
        _programador.Iniciar(
            new TareaPeriodica("SalidaManana", "Salida de entregas 11:00 a.m.", _configuracion.HoraSalidaManana, _configuracion.MinutoSalida),
            new TareaPeriodica("SalidaTarde", "Salida de entregas 3:00 p.m.", _configuracion.HoraSalidaTarde, _configuracion.MinutoSalida),
            new TareaPeriodica("DepuracionDeduplicacion", "Depuración de idMensaje procesados", 2, 30),
            new TareaPeriodica("LatidoSede", "Latido y verificación de conexión", 0, 0, TimeSpan.FromMinutes(1)),
            new TareaPeriodica("VigilanciaReservas", "Cierre de reservas vencidas (timeout)", 0, 0, TimeSpan.FromSeconds(1)));

        lock (_candado)
        {
            _iniciada = true;
            _estado = EstadoSede.Lista;
            GuardarEstado();
        }

        _registro.LogInformation(
            "Sede {Codigo} lista. Cola={Cola} | Enrutamiento={Clave} | Sedes conocidas={Sedes} | Reloj={Reloj}",
            Codigo, _configuracion.NombreCola, _configuracion.ClaveEnrutamientoSede,
            _configuracion.SedesConocidas.Length, _reloj.GetType().Name);
    }

    public void Detener()
    {
        _programador.Detener();
        _servicios.DetenerMensajeria();

        lock (_candado)
        {
            if (_estado == EstadoSede.Detenida)
            {
                return;
            }

            _estado = EstadoSede.Detenida;
            try
            {
                GuardarEstado();
            }
            catch (ErrorPersistenciaException ex)
            {
                _registro.LogWarning("No se pudo guardar el estado de cierre: {Mensaje}", ex.Message);
            }
        }

        _registro.LogInformation("Sede {Codigo} detenida.", Codigo);
    }

    public async ValueTask DisposeAsync()
    {
        _programador.Dispose();
        _servicios.DetenerMensajeria();
        await _servicios.DisposeAsync().ConfigureAwait(false);
    }
    public TResult EjecutarBloqueante<TResult>(Func<TResult> operacion, string origen = "HTTP")
    {
        if (operacion is null)
        {
            throw new ArgumentNullException(nameof(operacion));
        }

        lock (_candado)
        {
            Interlocked.Increment(ref _peticionesProcesadas);
            try
            {
                return operacion();
            }
            catch (Exception ex)
            {
                _registro.LogError(ex, "Error procesando operación de {Origen} en la sede {Codigo}.", origen, Codigo);
                throw;
            }
        }
    }

    public bool ProcesarMensajeEntrante(string tipo, string? sedeOrigen, string? idMensaje, Func<bool> despacho)
    {
        lock (_candado)
        {
            Interlocked.Increment(ref _mensajesProcesados);
            _registro.LogInformation(
                "Mensaje entrante {Tipo} de {Origen} (id={Id}) en la sede {Codigo}.",
                tipo, sedeOrigen ?? "desconocido", idMensaje ?? "sin id", Codigo);
            return despacho();
        }
    }
    private void EjecutarTareaProgramada(TareaPeriodica tarea)
    {
        lock (_candado)
        {
            Interlocked.Increment(ref _disparosProcesados);

            switch (tarea.Nombre)
            {
                case "SalidaManana":
                case "SalidaTarde":
                    _registro.LogInformation(
                        "Sede {Codigo}: {Descripcion} ejecutada a las {Hora}.",
                        Codigo, tarea.Descripcion, _reloj.AhoraLocal.ToString("HH:mm:ss"));
                    break;

                case "DepuracionDeduplicacion":
                    DepurarDeduplicacion();
                    break;

                case "VigilanciaReservas":
                    RevisarReservasVencidas();
                    break;

                default:
                    _registro.LogDebug("Sede {Codigo}: tarea {Tarea}.", Codigo, tarea.Nombre);
                    break;
            }

            GuardarEstado();
        }
    }
    public string[] ValidarRutas()
    {
        string[] avisos = new string[3];
        int cantidad = 0;

        if (!System.IO.File.Exists(_configuracion.RutaArchivoRutas))
        {
            avisos[cantidad] = "No se encontró el archivo de rutas '" + _configuracion.RutaArchivoRutas +
                               "'. La sincronización de rutas quedará pendiente.";
            cantidad++;
        }

        if (string.IsNullOrWhiteSpace(_configuracion.RutaDirectorioDatos))
        {
            avisos[cantidad] = "La configuración no define el directorio de datos.";
            cantidad++;
        }

        string[] resultado = new string[cantidad];
        Array.Copy(avisos, resultado, cantidad);
        return resultado;
    }

    public EstadoSedeResumen ObtenerResumen()
    {
        lock (_candado)
        {
            return new EstadoSedeResumen
            {
                Codigo = Codigo,
                Nombre = _configuracion.Nombre,
                VerticeGrafo = _configuracion.VerticeGrafo,
                Estado = _estado.ToString(),
                Reloj = _reloj.GetType().Name,
                HoraLocal = _reloj.AhoraLocal.ToString("yyyy-MM-dd HH:mm:ss"),
                HoraUtc = FormatoUtc.ATexto(_reloj.AhoraUtc),
                Cola = _configuracion.NombreCola,
                Enrutamiento = _configuracion.ClaveEnrutamientoSede,
                SedesConocidas = _configuracion.SedesConocidas.Length,
                MensajesProcesados = Volatile.Read(ref _mensajesProcesados),
                PeticionesProcesadas = Volatile.Read(ref _peticionesProcesadas),
                DisparosProcesados = Volatile.Read(ref _disparosProcesados),
                ProximoDisparo = _programador.DescribirProximoDisparo(),
                Mensajeria = _servicios.Mensajes?.ObtenerResumen()
            };
        }
    }
    private void RevisarReservasVencidas()
    {
        GestorMensajes? gestor = _servicios.Mensajes;
        if (gestor is null)
        {
            return;
        }

        ReservaPendiente[] vencidas = gestor.RevisarVencidas();
        if (vencidas.Length == 0)
        {
            return;
        }

        _registro.LogWarning(
            "Sede {Codigo}: {Cantidad} reserva(s) vencieron sin respuesta (plazo {Plazo}s).",
            Codigo, vencidas.Length, _configuracion.TimeoutReservaSegundos);

        for (int i = 0; i < vencidas.Length; i++)
        {
            _registro.LogWarning(
                "Reserva vencida {Reserva} del pedido {Pedido} en la sede proveedora {Proveedora} ({Cantidad} u.).",
                vencidas[i].IdReserva, vencidas[i].IdPedido, vencidas[i].SedeProveedora, vencidas[i].Cantidad);
        }
    }

    private void DepurarDeduplicacion()
    {
        RegistroDeduplicacion? deduplicacion = _servicios.Deduplicacion;
        if (deduplicacion is null)
        {
            return;
        }

        int eliminados = deduplicacion.Depurar(RegistroDeduplicacion.CapacidadPorDefecto / 2);
        _registro.LogDebug(
            "Sede {Codigo}: depuración de mensajes procesados, {Eliminados} descartado(s), quedan {Restantes}.",
            Codigo, eliminados, deduplicacion.Cantidad);
    }

    private void GuardarEstado()
    {
        try
        {
            _repositorioEstado.GuardarElemento(new EstadoOperacionSede
            {
                Sede = Codigo,
                Estado = _estado.ToString(),
                ActualizadoUtc = _reloj.AhoraUtc,
                MensajesProcesados = _mensajesProcesados,
                PeticionesProcesadas = _peticionesProcesadas,
                DisparosProcesados = _disparosProcesados
            });
        }
        catch (ErrorPersistenciaException ex)
        {
            Registrar("ERROR", "No se pudo persistir el estado: " + ex.Message);
        }
    }
    private void Registrar(string nivel, string? mensaje)
    {
        switch (nivel)
        {
            case "ERROR":
                _registro.LogError("{Mensaje}", mensaje ?? string.Empty);
                break;
            case "ADVERTENCIA":
                _registro.LogWarning("{Mensaje}", mensaje ?? string.Empty);
                break;
            default:
                _registro.LogInformation("{Mensaje}", mensaje ?? string.Empty);
                break;
        }
    }
}
/// <summary>
/// Vista de <see cref="IReloj"/> que siempre devuelve el reloj vigente de la sede. La fábrica de mensajes
/// se construye una sola vez, pero la sede puede cambiar de reloj antes de arrancar
/// (<see cref="SedeConviTEC.UsarReloj"/>): con este puente los mensajes usan siempre el reloj actual.
/// </summary>
internal sealed class RelojDeSede : IReloj
{
    private readonly SedeConviTEC _sede;

    public RelojDeSede(SedeConviTEC sede)
    {
        _sede = sede ?? throw new ArgumentNullException(nameof(sede));
    }

    public DateTime AhoraUtc => _sede.Reloj.AhoraUtc;

    public TimeZoneInfo ZonaHoraria => _sede.Reloj.ZonaHoraria;

    public DateTime AhoraLocal => _sede.Reloj.AhoraLocal;
}

public sealed class EstadoOperacionSede : IIdentificablePersistido
{
    public string Sede { get; set; } = string.Empty;
    public string Estado { get; set; } = string.Empty;
    public DateTime ActualizadoUtc { get; set; }
    public int MensajesProcesados { get; set; }
    public int PeticionesProcesadas { get; set; }
    public int DisparosProcesados { get; set; }

    public string ClavePersistida => Sede;
}

public sealed class EstadoSedeResumen
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string VerticeGrafo { get; set; } = string.Empty;
    public string Estado { get; set; } = string.Empty;
    public string Reloj { get; set; } = string.Empty;
    public string HoraLocal { get; set; } = string.Empty;
    public string HoraUtc { get; set; } = string.Empty;
    public string Cola { get; set; } = string.Empty;
    public string Enrutamiento { get; set; } = string.Empty;
    public int SedesConocidas { get; set; }
    public int MensajesProcesados { get; set; }
    public int PeticionesProcesadas { get; set; }
    public int DisparosProcesados { get; set; }
    public string ProximoDisparo { get; set; } = string.Empty;
    public ResumenMensajeria? Mensajeria { get; set; }
}