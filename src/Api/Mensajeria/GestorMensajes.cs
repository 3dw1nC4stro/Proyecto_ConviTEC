using System;
using System.Threading;
using System.Threading.Tasks;
using Nucleo;

namespace Api.Mensajeria;
public sealed class GestorMensajes : IAsyncDisposable
{
    private readonly IMensajero _mensajero;
    private readonly SerializadorMensajes _serializador;
    private readonly RegistroDeduplicacion _deduplicacion;
    private readonly RegistroManejadores _manejadores;
    private readonly Action<string, string?> _registro;
    private readonly IReloj _reloj;
    private readonly string _codigoSede;
    private ReservaPendiente?[] _reservasPendientes = new ReservaPendiente?[0];
    private int _cantidadReservas;
    private readonly object _candadoReservas = new object();

    private int _recibidos;
    private int _aplicados;
    private int _duplicados;
    private int _propios;
    private int _rechazados;
    private int _publicados;
    private int _omitidos;
    private int _fallos;
    private int _timeouts;
    private bool _conectado;
    private bool _desechado;

    public GestorMensajes(
        string codigoSede,
        IMensajero mensajero,
        SerializadorMensajes serializador,
        RegistroDeduplicacion deduplicacion,
        RegistroManejadores manejadores,
        IReloj reloj,
        Action<string, string?> registro)
    {
        _codigoSede = string.IsNullOrWhiteSpace(codigoSede) ? string.Empty : codigoSede.Trim().ToUpperInvariant();
        _mensajero = mensajero ?? throw new ArgumentNullException(nameof(mensajero));
        _serializador = serializador ?? throw new ArgumentNullException(nameof(serializador));
        _deduplicacion = deduplicacion ?? throw new ArgumentNullException(nameof(deduplicacion));
        _manejadores = manejadores ?? throw new ArgumentNullException(nameof(manejadores));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
    }

    public string CodigoSede => _codigoSede;
    public bool Conectado => _conectado && _mensajero.Conectado;
    public RegistroManejadores Manejadores => _manejadores;
    public RegistroDeduplicacion Deduplicacion => _deduplicacion;
    public TimeSpan TimeoutReserva { get; init; } = TimeSpan.FromSeconds(30);
    public async Task ConectarAsync(CancellationToken cancelacion = default)
    {
        _deduplicacion.Cargar();

        try
        {
            await _mensajero.ConectarAsync(ProcesarEntregaAsync, cancelacion).ConfigureAwait(false);
            _conectado = true;
            _registro("INFO", $"[{_codigoSede}] Mensajería conectada. Tipos atendidos: {DescribirAtendidos()}.");
        }
        catch (Exception ex)
        {
            _conectado = false;
            _registro("ADVERTENCIA",
                $"[{_codigoSede}] No se pudo conectar al broker ({ex.GetType().Name}: {ex.Message}). " +
                "La sede continúa en modo autónomo: las publicaciones se omitirán hasta la próxima reconexión.");
        }
    }

    /// Procesa una entrega del broker. 
    public async Task ProcesarEntregaAsync(EntregaRecibida entrega)
    {
        if (entrega is null)
        {
            return;
        }

        Interlocked.Increment(ref _recibidos);

        Mensaje? mensaje = null;
        if (!_serializador.IntentarDeserializar(entrega.Texto, out mensaje, out string motivo) || mensaje is null)
        {
            Interlocked.Increment(ref _rechazados);
            _registro("ERROR",
                $"[{_codigoSede}] Mensaje descartado (formato inválido): {motivo} " +
                "Se rechaza sin reencolar para no crear un ciclo de reintentos.");
            await RechazarAsync(entrega).ConfigureAwait(false);
            return;
        }

        string tipoConcreto = RegistroMensajes.NombreTipo(mensaje);
        string sedeOrigen = ElegirOrigen(mensaje, entrega);

        if (string.Equals(sedeOrigen, _codigoSede, StringComparison.OrdinalIgnoreCase))
        {
            Interlocked.Increment(ref _propios);
            _registro("INFO", $"[{_codigoSede}] Se ignora un mensaje de difusión propio ({tipoConcreto}, id={Identificar(mensaje)}).");
            await ConfirmarAsync(entrega).ConfigureAwait(false);
            return;
        }

        string id = mensaje.IdMensaje;
        if (_deduplicacion.YaProcesado(id))
        {
            Interlocked.Increment(ref _duplicados);
            _registro("INFO",
                $"[{_codigoSede}] Mensaje repetido ({tipoConcreto}, id={Identificar(mensaje)}) ya aplicado: se confirma y se descarta. " +
                $"reentrega={entrega.Reentregado}");
            await ConfirmarAsync(entrega).ConfigureAwait(false);
            return;
        }

        // Los mensajes dirigidos a otra sede no deberían llegar aquí, pero se descartan sin aplicar.
        if (!string.IsNullOrWhiteSpace(mensaje.SedeDestino) &&
            !string.Equals(mensaje.SedeDestino, _codigoSede, StringComparison.OrdinalIgnoreCase))
        {
            Interlocked.Increment(ref _rechazados);
            _registro("ADVERTENCIA",
                $"[{_codigoSede}] Llegó un mensaje dirigido a {mensaje.SedeDestino} ({tipoConcreto}, id={Identificar(mensaje)}). Se descarta.");
            await ConfirmarAsync(entrega).ConfigureAwait(false);
            return;
        }

        ManejadorMensaje? manejador = _manejadores.Obtener(mensaje.Tipo);
        if (manejador is null)
        {
            // Tipo conocido pero que esta sede no atiende: se confirma para sacarlo de la cola.
            Interlocked.Increment(ref _rechazados);
            _registro("ADVERTENCIA",
                $"[{_codigoSede}] No hay manejador para {mensaje.Tipo} ({tipoConcreto}, id={Identificar(mensaje)}). Se confirma sin aplicar.");
            _deduplicacion.RegistrarProcesado(id);
            await ConfirmarAsync(entrega).ConfigureAwait(false);
            return;
        }

        bool aplicado;
        try
        {
            ContextoMensaje contexto = new ContextoMensaje(_codigoSede, tipoConcreto, entrega.Reentregado, _reloj.AhoraUtc);
            aplicado = manejador(mensaje, contexto);
        }
        catch (Exception ex)
        {
            aplicado = false;
            _registro("ERROR", $"[{_codigoSede}] Error al aplicar {tipoConcreto} (id={Identificar(mensaje)}): {ex.Message}");
        }

        if (!aplicado)
        {
            Interlocked.Increment(ref _fallos);
            await RechazarAsync(entrega).ConfigureAwait(false);
            return;
        }

        _deduplicacion.RegistrarProcesado(id);
        Interlocked.Increment(ref _aplicados);
        _registro("INFO", $"[{_codigoSede}] Aplicado {tipoConcreto} de {sedeOrigen} (id={Identificar(mensaje)}).");
        await ConfirmarAsync(entrega).ConfigureAwait(false);
    }

    /// Publica un mensaje. Dirigido si tiene <c>SedeDestino</c>; difusión si está vacío.
    /// Devuelve false cuando no hay conexión (modo autónomo) y el mensaje se omite.
    public async Task<bool> PublicarAsync(Mensaje mensaje, CancellationToken cancelacion = default)
    {
        if (mensaje is null)
        {
            throw new ArgumentNullException(nameof(mensaje));
        }

        if (string.IsNullOrWhiteSpace(mensaje.IdMensaje))
        {
            mensaje.IdMensaje = NuevoIdMensaje();
        }

        if (string.IsNullOrWhiteSpace(mensaje.SedeOrigen))
        {
            mensaje.SedeOrigen = _codigoSede;
        }

        if (mensaje.Timestamp == default)
        {
            mensaje.Timestamp = _reloj.AhoraUtc;
        }
        mensaje.SedeOrigen = _codigoSede;
        string texto = _serializador.Serializar(mensaje);

        if (!Conectado)
        {
            Interlocked.Increment(ref _omitidos);
            _registro("ADVERTENCIA",
                $"[{_codigoSede}] Publicación omitida (sin conexión): {RegistroMensajes.NombreTipo(mensaje)} id={mensaje.IdMensaje}.");
            return false;
        }

        try
        {
            if (string.IsNullOrWhiteSpace(mensaje.SedeDestino))
            {
                await _mensajero.PublicarDifusionAsync(_codigoSede, texto, cancelacion).ConfigureAwait(false);
            }
            else
            {
                await _mensajero.PublicarParaSedeAsync(mensaje.SedeDestino, texto, cancelacion).ConfigureAwait(false);
            }
            Interlocked.Increment(ref _publicados);
            _registro("INFO",
                $"[{_codigoSede}] Publicado {RegistroMensajes.NombreTipo(mensaje)} id={mensaje.IdMensaje} " +
                $"destino={(string.IsNullOrWhiteSpace(mensaje.SedeDestino) ? "difusión" : mensaje.SedeDestino)}.");
            return true;
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref _omitidos);
            _registro("ERROR", $"[{_codigoSede}] No se pudo publicar {RegistroMensajes.NombreTipo(mensaje)}: {ex.Message}");
            return false;
        }
    }
    /// Publica un mensaje de forma síncrona 
    public bool Publicar(Mensaje mensaje)
    {
        return PublicarAsync(mensaje).GetAwaiter().GetResult();
    }

    ///identificador de mensaje único y legible (sede + marca de tiempo + secuencia)
    public string NuevoIdMensaje()
    {
        long secuencia = Interlocked.Increment(ref _secuenciaId);
        return _codigoSede + "-" + _reloj.AhoraUtc.ToString("yyyyMMddHHmmssfff") + "-" + secuencia.ToString("D4");
    }

    private long _secuenciaId;
    // Timeout de reservas
    /// Abre el plazo de una solicitud de reserva emitida por esta sede
    public void RegistrarReservaPendiente(string idReserva, string idPedido, string sedeProveedora, DateTime emitidaUtc, int cantidad)
    {
        if (string.IsNullOrWhiteSpace(idReserva))
        {
            return;
        }

        DateTime vence = emitidaUtc.Add(TimeoutReserva);

        lock (_candadoReservas)
        {
            // Si ya existía, se reemplaza el plazo (misma reserva reenviada no debe acumularse).
            int existente = IndiceReserva(idReserva);
            ReservaPendiente nueva = new ReservaPendiente(idReserva, idPedido, sedeProveedora, emitidaUtc, vence, cantidad);
            if (existente >= 0)
            {
                _reservasPendientes[existente] = nueva;
            }
            else
            {
                AsegurarCapacidadReservas(1);
                _reservasPendientes[_cantidadReservas] = nueva;
                _cantidadReservas++;
            }
        }
        _registro("INFO",
            $"[{_codigoSede}] Reserva {idReserva} ({cantidad} u. de {sedeProveedora}) pendiente hasta las " +
            $"{ConvertirLocal(vence):HH:mm:ss} ({TimeoutReserva.TotalSeconds:0}s).");
    }

    /// Cierra el plazo de una reserva (llegó respuesta, se liberó o se canceló el pedido)
    public bool CerrarReservaPendiente(string idReserva)
    {
        if (string.IsNullOrWhiteSpace(idReserva))
        {
            return false;
        }

        lock (_candadoReservas)
        {
            int indice = IndiceReserva(idReserva);
            if (indice < 0)
            {
                return false;
            }

            // Se compacta el hueco para que el arreglo no crezca indefinidamente.
            for (int i = indice; i < _cantidadReservas - 1; i++)
            {
                _reservasPendientes[i] = _reservasPendientes[i + 1];
            }

            _cantidadReservas--;
            _reservasPendientes[_cantidadReservas] = null;
            return true;
        }
    }

    ///Reservas pendientes al momento de la consulta (copia defensiva para el controlador
    public ReservaPendiente[] ObtenerReservasPendientes()
    {
        ReservaPendiente[] pendientes;

        lock (_candadoReservas)
        {
            pendientes = new ReservaPendiente[_cantidadReservas];
            for (int i = 0; i < _cantidadReservas; i++)
            {
                pendientes[i] = _reservasPendientes[i]!;
            }
        }

        // Orden por vencimiento
        for (int i = 1; i < pendientes.Length; i++)
        {
            ReservaPendiente actual = pendientes[i];
            int j = i - 1;
            while (j >= 0 && pendientes[j].VenceUtc > actual.VenceUtc)
            {
                pendientes[j + 1] = pendientes[j];
                j--;
            }

            pendientes[j + 1] = actual;
        }

        return pendientes;
    }

    /// Recorre las reservas pendientes y avisa cuáles vencieron. 
    public ReservaPendiente[] RevisarVencidas()
    {
        DateTime ahora = _reloj.AhoraUtc;
        ReservaPendiente[] vencidas = new ReservaPendiente[0];

        lock (_candadoReservas)
        {
            int cantidad = 0;
            for (int i = 0; i < _cantidadReservas; i++)
            {
                if (_reservasPendientes[i]!.VenceUtc <= ahora)
                {
                    cantidad++;
                }
            }

            if (cantidad == 0)
            {
                return vencidas;
            }

            vencidas = new ReservaPendiente[cantidad];
            int destino = 0;
            for (int i = 0; i < _cantidadReservas; i++)
            {
                ReservaPendiente? item = _reservasPendientes[i];
                if (item is not null && item.VenceUtc <= ahora)
                {
                    vencidas[destino] = item;
                    destino++;
                }
            }
        }

        for (int i = 0; i < vencidas.Length; i++)
        {
            CerrarReservaPendiente(vencidas[i].IdReserva);
        }

        if (vencidas.Length > 0)
        {
            Interlocked.Add(ref _timeouts, vencidas.Length);
            _registro("ADVERTENCIA",
                $"[{_codigoSede}] {vencidas.Length} reserva(s) sin respuesta dentro de {TimeoutReserva.TotalSeconds:0}s " +
                $"(el plazo de reserva no espera más de un minuto): {ResumirVencidas(vencidas)}");
        }

        return vencidas;
    }
    public async Task VigilarReservasAsync(Action<ReservaPendiente[]> alVencer, TimeSpan? intervalo, CancellationToken cancelacion)
    {
        TimeSpan espera = intervalo ?? TimeSpan.FromSeconds(5);

        while (!cancelacion.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(espera, cancelacion).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            ReservaPendiente[] vencidas = RevisarVencidas();
            if (vencidas.Length > 0 && alVencer is not null)
            {
                alVencer(vencidas);
            }
        }
    }

    // Estado
    public ResumenMensajeria ObtenerResumen()
    {
        return new ResumenMensajeria
        {
            Sede = _codigoSede,
            Conectado = Conectado,
            Recibidos = Volatile.Read(ref _recibidos),
            Aplicados = Volatile.Read(ref _aplicados),
            Duplicados = Volatile.Read(ref _duplicados),
            DifusionesPropias = Volatile.Read(ref _propios),
            Rechazados = Volatile.Read(ref _rechazados),
            Publicados = Volatile.Read(ref _publicados),
            Omitidos = Volatile.Read(ref _omitidos),
            Fallos = Volatile.Read(ref _fallos),
            TimeoutsReserva = Volatile.Read(ref _timeouts),
            DeduplicacionRecordados = _deduplicacion.Cantidad,
            ReservasPendientes = ObtenerReservasPendientes().Length,
            TiposAtendidos = _manejadores.DescribirAtendidos()
        };
    }

    public async ValueTask DisposeAsync()
    {
        if (_desechado)
        {
            return;
        }

        _desechado = true;
        _conectado = false;

        await _mensajero.DisposeAsync().ConfigureAwait(false);
    }

    // Internos
    private async Task ConfirmarAsync(EntregaRecibida entrega)
    {
        try
        {
            await _mensajero.ConfirmarAsync(entrega, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _registro("ADVERTENCIA", $"[{_codigoSede}] No se pudo confirmar la entrega {entrega.EtiquetaEntrega}: {ex.Message}");
        }
    }

    private async Task RechazarAsync(EntregaRecibida entrega)
    {
        try
        {
            await _mensajero.RechazarAsync(entrega, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _registro("ADVERTENCIA", $"[{_codigoSede}] No se pudo rechazar la entrega {entrega.EtiquetaEntrega}: {ex.Message}");
        }
    }

    private static string ElegirOrigen(Mensaje mensaje, EntregaRecibida entrega)
    {
        if (!string.IsNullOrWhiteSpace(mensaje.SedeOrigen))
        {
            return mensaje.SedeOrigen.Trim().ToUpperInvariant();
        }

        return string.IsNullOrWhiteSpace(entrega.CodigoSedeOrigen)
            ? string.Empty
            : entrega.CodigoSedeOrigen.Trim().ToUpperInvariant();
    }

    private static string Identificar(Mensaje mensaje)
    {
        return string.IsNullOrWhiteSpace(mensaje.IdMensaje) ? "sin id" : mensaje.IdMensaje;
    }

    private string DescribirAtendidos()
    {
        string[] tipos = _manejadores.DescribirAtendidos();
        if (tipos.Length == 0)
        {
            return "ninguno";
        }

        string texto = tipos[0];
        for (int i = 1; i < tipos.Length; i++)
        {
            texto += "; " + tipos[i];
        }

        return texto;
    }

    private int IndiceReserva(string idReserva)
    {
        for (int i = 0; i < _cantidadReservas; i++)
        {
            ReservaPendiente? item = _reservasPendientes[i];
            if (item is not null && string.Equals(item.IdReserva, idReserva, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private void AsegurarCapacidadReservas(int adicionales)
    {
        int necesaria = _cantidadReservas + adicionales;
        if (necesaria <= _reservasPendientes.Length)
        {
            return;
        }

        int nuevoTamano = _reservasPendientes.Length == 0 ? 8 : _reservasPendientes.Length * 2;
        while (nuevoTamano < necesaria)
        {
            nuevoTamano *= 2;
        }

        ReservaPendiente?[] ampliado = new ReservaPendiente?[nuevoTamano];
        for (int i = 0; i < _cantidadReservas; i++)
        {
            ampliado[i] = _reservasPendientes[i];
        }

        _reservasPendientes = ampliado;
    }

    private static string ResumirVencidas(ReservaPendiente[] vencidas)
    {
        string texto = string.Empty;
        for (int i = 0; i < vencidas.Length; i++)
        {
            if (i > 0)
            {
                texto += ", ";
            }

            texto += vencidas[i].IdReserva + " (" + vencidas[i].SedeProveedora + ")";
        }
        return texto;
    }

    private DateTime ConvertirLocal(DateTime utc)
    {
        return TimeZoneInfo.ConvertTimeFromUtc(utc, _reloj.ZonaHoraria);
    }
}

/// Reserva emitida por esta sede que todavía espera respuesta de la sede proveedora
public sealed class ReservaPendiente
{
    public ReservaPendiente(string idReserva, string idPedido, string sedeProveedora, DateTime emitidaUtc, DateTime venceUtc, int cantidad)
    {
        IdReserva = idReserva ?? string.Empty;
        IdPedido = idPedido ?? string.Empty;
        SedeProveedora = sedeProveedora ?? string.Empty;
        EmitidaUtc = emitidaUtc;
        VenceUtc = venceUtc;
        Cantidad = cantidad;
    }

    public string IdReserva { get; }

    public string IdPedido { get; }

    public string SedeProveedora { get; }

    public DateTime EmitidaUtc { get; }

    public DateTime VenceUtc { get; }

    public int Cantidad { get; }
}

///Cifras de mensajería de la sede (las usa el endpoint de estado).
public sealed class ResumenMensajeria
{
    public string Sede { get; set; } = string.Empty;
    public bool Conectado { get; set; }
    public int Recibidos { get; set; }
    public int Aplicados { get; set; }
    public int Duplicados { get; set; }
    public int DifusionesPropias { get; set; }
    public int Rechazados { get; set; }
    public int Publicados { get; set; }
    public int Omitidos { get; set; }
    public int Fallos { get; set; }
    public int TimeoutsReserva { get; set; }
    public int DeduplicacionRecordados { get; set; }
    public int ReservasPendientes { get; set; }
    public string[] TiposAtendidos { get; set; } = Array.Empty<string>();
}
