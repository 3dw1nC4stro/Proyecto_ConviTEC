using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Api.Configuracion;
using Api.Concurrencia;
using Api.Mensajeria;
using Api.Salidas;
using Api.Servicios;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;
using ConviTEC.Rutas;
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
    private readonly ServicioInventario _inventario;
    private readonly AsignadorSedes _asignador;
    private readonly ServicioPedidos _pedidos;
    private GestorSalidas? _salidas;
    private readonly ServicioEstadisticas _estadisticas;
    private ConexionPedidosSalidas? _conexionSalidas;
    private string _errorSalidas = "Las salidas todavía no se cargaron.";
    private IRegistroProcesados? _registroProcesados;
    private MotorRutas? _rutas;
    private string _errorRutas = "El grafo de rutas todavía no se cargó.";
    private IReloj _reloj;
    private volatile EstadoSede _estado = EstadoSede.Iniciando;
    private bool _iniciada;
    private bool _estuvoDesconectada;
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

        _servicios = new ServiciosSede(configuracion, MapaTipos, Serializador, Registrar, _candado);
        _fabrica = new FabricaMensajes(configuracion.Codigo, new RelojDeSede(this));

        // Inventario de A conectado con la mensajería y la persistencia de C.
        _inventario = new ServicioInventario(
            configuracion.Codigo,
            new AlmacenInventarioJson(configuracion.RutaDirectorioDatos, Serializador, Registrar),
            () => _servicios.Mensajes,
            new RelojDeSede(this),
            configuracion.TtlReservaSegundos,
            Registrar);
        _inventario.RegistrarEn(_servicios.Manejadores);

        // Pedidos: el asignador lee el global (eventualmente consistente) pero, para la sede propia,
        // el inventario local real. El servicio se encadena a los manejadores de inventario.
        _asignador = new AsignadorSedes(
            configuracion.Codigo,
            codigo => _inventario.Global.SedesConStock(codigo),
            codigo => _inventario.Catalogo.Buscar(codigo),
            codigo => _inventario.Local.Buscar(codigo)?.Disponible() ?? -1);

        _pedidos = new ServicioPedidos(
            configuracion.Codigo,
            () => _rutas,
            _asignador,
            _inventario,
            new AlmacenPedidosJson(configuracion.RutaDirectorioDatos, Serializador, Registrar),
            () => _servicios.Mensajes,
            new RelojDeSede(this),
            Registrar,
            configuracion.VerticeGrafo);
        _pedidos.RegistrarEn(_servicios.Manejadores);

        // Estadísticas (A): leen las ventas de ServicioPedidos y los recorridos de GestorSalidas.
        _estadisticas = new ServicioEstadisticas(
            _pedidos,
            () => _salidas,
            codigo => _inventario.Catalogo.Buscar(codigo),
            () => _reloj.ZonaHoraria);

        _programador = new ProgramadorTareas(() => _reloj, EjecutarTareaProgramada, Registrar);
    }
    public string Codigo => _configuracion.Codigo;
    public ConfiguracionSede Configuracion => _configuracion;
    public object Candado => _candado;
    public IReloj Reloj => _reloj;
    public IRegistroProcesados? RegistroProcesados => _registroProcesados;
    public ServiciosSede Servicios => _servicios;
    public ServicioInventario Inventario => _inventario;
    public ServicioPedidos Pedidos => _pedidos;

    /// <summary>Salidas de 11:00 y 15:00 (B). Una sola instancia por sede, conectada con los pedidos.</summary>
    public GestorSalidas? Salidas => _salidas;
    public string ErrorSalidas => _errorSalidas;
    public ServicioEstadisticas Estadisticas => _estadisticas;

    /// <summary>Motor de rutas (B). Es de solo lectura después de cargarse, por eso no necesita el candado.</summary>
    public MotorRutas? Rutas => _rutas;
    public string ErrorRutas => _errorRutas;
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
                _inventario.Cargar(LeerSemillaProductos(), LeerSemillaInventario());
            }
            catch (ArchivoCorruptoException ex)
            {
                _registro.LogWarning(
                    "Archivo corrupto en la sede {Codigo}: {Mensaje} Se continúa con una colección vacía.",
                    Codigo, ex.Message);
            }

            CargarRutas();
            CargarSalidas();
        }
    }

    /// <summary>
    /// Crea el único GestorSalidas de la sede (necesita el grafo) y lo conecta con ServicioPedidos:
    /// pedido confirmado → salida, y entrega → venta.
    /// </summary>
    private void CargarSalidas()
    {
        if (_rutas is null)
        {
            _salidas = null;
            _errorSalidas = "No se pueden programar salidas sin grafo de rutas: " + _errorRutas;
            return;
        }

        try
        {
            var repositorio = new RepositorioJson<EstadoSalidas>(
                _configuracion.RutaDatos("salidas.json"), Serializador, estado => estado.Id, "salidas", registro: Registrar);
            _salidas = new GestorSalidas(_rutas, _configuracion, _reloj, repositorio);
            _conexionSalidas = ConexionPedidosSalidas.Conectar(_pedidos, _salidas, Registrar);
            _errorSalidas = string.Empty;
        }
        catch (Exception ex) when (ex is ErrorPersistenciaException or ArgumentException or InvalidOperationException)
        {
            _salidas = null;
            _errorSalidas = "No se pudieron cargar las salidas: " + ex.Message;
            _registro.LogError("Sede {Codigo}: {Mensaje}", Codigo, _errorSalidas);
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
        lock (_candado)
        {
            _pedidos.RecuperarAlIniciar();
            // Pedidos y salidas se guardan en archivos distintos: se dejan coherentes por si la sede
            // se cerró entre dos guardados.
            _conexionSalidas?.Sincronizar();
        }

        // Además de pedir el inventario de las demás, la sede anuncia el suyo: así las otras
        // sedes la ven aunque ya estuvieran encendidas.
        lock (_candado)
        {
            _inventario.AnunciarInventario();
        }

        // Las salidas de 11:00 y 15:00 se disparan con un botón y reloj simulado (DEC-24), no por horario.
        _programador.Iniciar(
            new TareaPeriodica("ExpiracionReservas", "Liberación de reservas vencidas (60 s)", 0, 0, TimeSpan.FromSeconds(5)),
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
            catch (Exception ex) when (ex is not ArgumentException and not InvalidOperationException)
            {
                // Los errores de validación (Argument/InvalidOperation) los responde el controlador con 400/404.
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

            bool frecuente = false;
            switch (tarea.Nombre)
            {
                case "ExpiracionReservas":
                    _inventario.ExpirarReservas();
                    frecuente = true;
                    break;

                case "DepuracionDeduplicacion":
                    DepurarDeduplicacion();
                    break;

                case "VigilanciaReservas":
                    RevisarReservasVencidas();
                    PonerseAlDiaTrasReconectar();
                    frecuente = true;
                    break;

                default:
                    _registro.LogDebug("Sede {Codigo}: tarea {Tarea}.", Codigo, tarea.Nombre);
                    break;
            }

            // Las tareas de cada pocos segundos no reescriben estado.json (evita escribir en disco cada segundo).
            if (!frecuente)
            {
                GuardarEstado();
            }
        }
    }
    
    /// <summary>
    /// Si RabbitMQ se cayó y volvió, la sede se pone al día: anuncia su inventario (los cambios que hizo durante
    /// la caída no se enviaron) y pide el de las demás (los cambios de ellas tampoco le llegaron).
    /// Se revisa cada segundo junto con la vigilancia de reservas.
    /// </summary>
    private void PonerseAlDiaTrasReconectar()
    {
        bool conectada = _servicios.Mensajes?.Conectado ?? false;
        if (!conectada)
        {
            _estuvoDesconectada = _iniciada;
            return;
        }
        if (!_estuvoDesconectada)
        {
            return;
        }

        _estuvoDesconectada = false;
        _inventario.AnunciarInventario();
        _servicios.Mensajes!.Publicar(_fabrica.SolicitudSincronizacionSede(string.Empty, Codigo));
        _registro.LogInformation("Sede {Codigo}: RabbitMQ volvió; inventario anunciado y sincronización pedida.", Codigo);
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
                CodigosSedes = CodigosSedesConocidas(),
                MensajesProcesados = Volatile.Read(ref _mensajesProcesados),
                PeticionesProcesadas = Volatile.Read(ref _peticionesProcesadas),
                DisparosProcesados = Volatile.Read(ref _disparosProcesados),
                ProximoDisparo = _programador.DescribirProximoDisparo(),
                Mensajeria = _servicios.Mensajes?.ObtenerResumen(),
                Pedidos = _pedidos.Resumen()
            };
        }
    }
    private string[] CodigosSedesConocidas()
    {
        string[] codigos = new string[_configuracion.SedesConocidas.Length];
        for (int i = 0; i < codigos.Length; i++)
        {
            codigos[i] = _configuracion.SedesConocidas[i].Codigo;
        }
        return codigos;
    }

    /// <summary>Lee el grafo de rutas (B). Las sedes salen de la configuración: ahí no se entrega (DEC-23).</summary>
    private void CargarRutas()
    {
        try
        {
            ILista<Ruta> rutas = LectorRutas.Leer(_configuracion.RutaArchivoRutas, _configuracion.FormatoRutas);
            GrafoMatriz grafo = GrafoMatriz.DesdeRutas(rutas);

            var sedes = new ListaArreglo<string>();
            sedes.Agregar(_configuracion.VerticeGrafo);
            for (int i = 0; i < _configuracion.SedesConocidas.Length; i++)
            {
                string vertice = _configuracion.SedesConocidas[i].VerticeGrafo;
                if (!string.IsNullOrWhiteSpace(vertice) && !sedes.Contiene(vertice))
                {
                    sedes.Agregar(vertice);
                }
            }

            if (grafo.IndiceDe(_configuracion.VerticeGrafo) < 0)
            {
                _registro.LogWarning(
                    "El vértice de la sede ({Vertice}) no aparece en el archivo de rutas: la sede no podrá calcular entregas.",
                    _configuracion.VerticeGrafo);
            }

            _rutas = new MotorRutas(grafo, sedes);
            _errorRutas = string.Empty;
            _registro.LogInformation("Grafo de rutas cargado: {Vertices} ubicaciones, {Rutas} rutas.", grafo.NumVertices(), rutas.Tamano);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
        {
            _rutas = null;
            _errorRutas = "No se pudo cargar el archivo de rutas: " + ex.Message;
            _registro.LogError("{Mensaje}", _errorRutas);
        }
    }

    /// <summary>Carpeta config/semilla: datos iniciales que se usan solo la primera vez que arranca la sede.</summary>
    private string CarpetaSemilla()
    {
        string carpetaConfig = Path.GetDirectoryName(_configuracion.RutaArchivoConfiguracion) ?? string.Empty;
        string raizConfig = Path.GetDirectoryName(carpetaConfig) ?? carpetaConfig;
        return Path.Combine(raizConfig, "semilla");
    }

    private static readonly JsonSerializerOptions OpcionesSemilla = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private Producto[] LeerSemillaProductos()
    {
        string archivo = Path.Combine(CarpetaSemilla(), "productos.json");
        if (!File.Exists(archivo))
        {
            _registro.LogWarning("No hay semilla de productos en {Archivo}: el catálogo inicial queda vacío.", archivo);
            return Array.Empty<Producto>();
        }
        return JsonSerializer.Deserialize<Producto[]>(File.ReadAllText(archivo), OpcionesSemilla) ?? Array.Empty<Producto>();
    }

    private SemillaInventario[] LeerSemillaInventario()
    {
        string archivo = Path.Combine(CarpetaSemilla(), "inventario.json");
        if (!File.Exists(archivo))
        {
            return Array.Empty<SemillaInventario>();
        }

        SemillaInventario[] todas = JsonSerializer.Deserialize<SemillaInventario[]>(File.ReadAllText(archivo), OpcionesSemilla)
                                    ?? Array.Empty<SemillaInventario>();
        var propias = new ListaArreglo<SemillaInventario>();
        for (int i = 0; i < todas.Length; i++)
        {
            if (todas[i] is not null && string.Equals(todas[i].Sede, Codigo, StringComparison.OrdinalIgnoreCase))
            {
                propias.Agregar(todas[i]);
            }
        }
        return propias.AArreglo();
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

            _pedidos.AlVencerReserva(vencidas[i]);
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
    public string[] CodigosSedes { get; set; } = Array.Empty<string>();
    public int MensajesProcesados { get; set; }
    public int PeticionesProcesadas { get; set; }
    public int DisparosProcesados { get; set; }
    public string ProximoDisparo { get; set; } = string.Empty;
    public ResumenMensajeria? Mensajeria { get; set; }
    public ResumenPedidos? Pedidos { get; set; }
}