using System;
using System.Threading;
using System.Threading.Tasks;
using Api.Configuracion;
using Api.Mensajeria;
using Api.Sede;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Nucleo;
using Persistencia;

namespace Api.Controladores;
[ApiController]
[Route("api/mensajeria")]
public sealed class MensajeriaControlador : ControllerBase
{
    private readonly SedeConviTEC _sede;
    private readonly ILogger<MensajeriaControlador> _registro;
    private readonly SerializadorMensajes _serializador = new SerializadorMensajes(indentado: true);

    private long _etiquetaSimulacion;

    public MensajeriaControlador(SedeConviTEC sede, ILogger<MensajeriaControlador> registro)
    {
        _sede = sede ?? throw new ArgumentNullException(nameof(sede));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
    }

    [HttpGet("estado")]
    public ActionResult<EstadoMensajeria> Estado()
    {
        GestorMensajes? gestor = _sede.Servicios.Mensajes;

        if (gestor is null)
        {
            return Ok(new EstadoMensajeria
            {
                Sede = _sede.Codigo,
                Conectado = false,
                Cola = _sede.Configuracion.NombreCola,
                Exchange = _sede.Configuracion.Rabbit.NombreExchange,
                Detalle = "La mensajería todavía no se construyó (la sede está arrancando)."
            });
        }

        return Ok(new EstadoMensajeria
        {
            Sede = _sede.Codigo,
            Conectado = gestor.Conectado,
            Cola = _sede.Configuracion.NombreCola,
            Exchange = _sede.Configuracion.Rabbit.NombreExchange,
            Prefetch = _sede.Configuracion.Prefetch,
            TimeoutReservaSegundos = _sede.Configuracion.TimeoutReservaSegundos,
            TtlReservaSegundos = _sede.Configuracion.TtlReservaSegundos,
            Resumen = gestor.ObtenerResumen(),
            ReservasPendientes = gestor.ObtenerReservasPendientes(),
            Detalle = gestor.Conectado
                ? "Conectada al broker."
                : "Modo autónomo: no hay conexión con RabbitMQ; las publicaciones se omiten."
        });
    }

    [HttpGet("reservas-pendientes")]
    public ActionResult<ReservaPendiente[]> ReservasPendientes()
    {
        GestorMensajes? gestor = _sede.Servicios.Mensajes;
        return Ok(gestor?.ObtenerReservasPendientes() ?? Array.Empty<ReservaPendiente>());
    }

    [HttpGet("procesados")]
    public ActionResult<string[]> Procesados()
    {
        RegistroDeduplicacion? deduplicacion = _sede.Servicios.Deduplicacion;
        return Ok(deduplicacion?.ObtenerIds() ?? Array.Empty<string>());
    }

    [HttpGet("deduplicacion")]
    public ActionResult<EstadoDeduplicacion> Deduplicacion()
    {
        RegistroDeduplicacion? deduplicacion = _sede.Servicios.Deduplicacion;
        IRegistroProcesados? repositorio = _sede.RegistroProcesados;

        return Ok(new EstadoDeduplicacion
        {
            Cantidad = deduplicacion?.Cantidad ?? 0,
            Archivo = repositorio is null
                ? "(sin repositorio de sede: la deduplicación vive solo en memoria)"
                : System.IO.Path.GetFileName(repositorio.RutaArchivoMensajesProcesados),
            Persistente = repositorio is not null
        });
    }

    [HttpPost("depurar")]
    public ActionResult<ResultadoDepuracion> Depurar([FromQuery] int? conservar)
    {
        RegistroDeduplicacion? deduplicacion = _sede.Servicios.Deduplicacion;
        if (deduplicacion is null)
        {
            return Conflict(new ResultadoDepuracion { Descripcion = "La mensajería todavía no está construida." });
        }

        int objetivo = conservar.HasValue && conservar.Value >= 0
            ? conservar.Value
            : RegistroDeduplicacion.CapacidadPorDefecto / 2;

        int eliminados = deduplicacion.Depurar(objetivo);

        _registro.LogInformation(
            "Deduplicación depurada en la sede {Sede}: {Eliminados} descartado(s), quedan {Restantes}.",
            _sede.Codigo, eliminados, deduplicacion.Cantidad);

        return Ok(new ResultadoDepuracion
        {
            Eliminados = eliminados,
            Restantes = deduplicacion.Cantidad,
            Descripcion = "Se conservaron los identificadores más recientes."
        });
    }

    [HttpPost("sincronizar")]
    public async Task<ActionResult<ResultadoPublicacion>> Sincronizar()
    {
        FabricaMensajes? fabrica = ObtenerFabrica();
        if (fabrica is null)
        {
            return Conflict(SinMensajeria());
        }

        SolicitudSincronizacion mensaje = fabrica.SolicitudSincronizacionSede(string.Empty, _sede.Codigo);
        return await PublicarYResponderAsync(mensaje).ConfigureAwait(false);
    }

    [HttpPost("solicitud-reserva")]
    public async Task<ActionResult<ResultadoPublicacion>> SolicitarReserva([FromBody] ComandoSolicitudReserva? comando)
    {
        FabricaMensajes? fabrica = ObtenerFabrica();
        if (fabrica is null)
        {
            return Conflict(SinMensajeria());
        }

        ComandoSolicitudReserva datos = comando ?? new ComandoSolicitudReserva();
        if (string.IsNullOrWhiteSpace(datos.SedeDestino))
        {
            return BadRequest(new ResultadoPublicacion
            {
                Publicado = false,
                Detalle = "Falta la sede proveedora (sedeDestino), por ejemplo SJO, ALA, LIB o LIM."
            });
        }

        if (string.Equals(datos.SedeDestino!.Trim(), _sede.Codigo, StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new ResultadoPublicacion
            {
                Publicado = false,
                Detalle = "La sede proveedora debe ser otra sede: las reservas locales no pasan por mensajería."
            });
        }

        GestorMensajes gestor = _sede.Servicios.Mensajes!;
        string idReserva = string.IsNullOrWhiteSpace(datos.IdReserva)
            ? "R-" + _sede.Reloj.AhoraUtc.ToString("HHmmssfff")
            : datos.IdReserva!;

        SolicitudReserva mensaje = fabrica.SolicitudReserva(
            datos.SedeDestino!,
            string.IsNullOrWhiteSpace(datos.IdPedido) ? _sede.Codigo + "-DEMO-" + _sede.Reloj.AhoraUtc.ToString("HHmmssfff") : datos.IdPedido!,
            idReserva,
            datos.CodigoProducto ?? string.Empty,
            datos.Cantidad);

        ActionResult<ResultadoPublicacion> respuesta = await PublicarYResponderAsync(mensaje).ConfigureAwait(false);

        bool publicado = respuesta.Value?.Publicado == true;
        if (publicado)
        {
            gestor.RegistrarReservaPendiente(
                idReserva, mensaje.IdPedido, mensaje.SedeDestino, _sede.Reloj.AhoraUtc, mensaje.Cantidad);
        }

        return respuesta;
    }

    /// <summary>Respuestas recibidas a las reservas que pidió esta sede (las aceptadas se pueden confirmar o liberar).</summary>
    [HttpGet("respuestas-reserva")]
    public ActionResult<RespuestaReserva[]> RespuestasReserva()
    {
        return Ok(_sede.EjecutarBloqueante(() => _sede.Inventario.UltimasRespuestas()));
    }

    /// <summary>Confirma una reserva aceptada: la sede proveedora descuenta su inventario (DEC-07).</summary>
    [HttpPost("confirmar-reserva")]
    public ActionResult<ResultadoReserva> ConfirmarReserva([FromQuery] string idReserva)
    {
        string? error = _sede.EjecutarBloqueante(() => _sede.Inventario.ConfirmarReservaRemota(idReserva ?? string.Empty));
        return error is null
            ? Ok(new ResultadoReserva { IdReserva = idReserva ?? string.Empty, Cerrada = true, Descripcion = "Confirmación enviada a la sede proveedora." })
            : NotFound(new ResultadoReserva { IdReserva = idReserva ?? string.Empty, Descripcion = error });
    }

    /// <summary>
    /// Libera una reserva: si ya fue aceptada, la sede proveedora devuelve las unidades al disponible;
    /// si todavía esperaba respuesta, solo se cierra el plazo.
    /// </summary>
    [HttpPost("liberar-reserva")]
    public ActionResult<ResultadoReserva> LiberarReserva([FromQuery] string idReserva, [FromQuery] string? motivo)
    {
        GestorMensajes? gestor = _sede.Servicios.Mensajes;
        if (gestor is null)
        {
            return Conflict(new ResultadoReserva { Descripcion = "La mensajería todavía no está construida." });
        }

        string id = idReserva ?? string.Empty;
        bool cerradaPendiente = gestor.CerrarReservaPendiente(id);
        string? error = _sede.EjecutarBloqueante(() => _sede.Inventario.LiberarReservaRemota(id, motivo ?? string.Empty));
        bool liberada = error is null;

        return Ok(new ResultadoReserva
        {
            IdReserva = id,
            Cerrada = cerradaPendiente || liberada,
            Pendientes = gestor.ObtenerReservasPendientes().Length,
            Descripcion = liberada
                ? "Liberación enviada a la sede proveedora."
                : cerradaPendiente ? "Se cerró el plazo de una reserva que aún no tenía respuesta." : error!
        });
    }

    [HttpPost("publicar")]
    public async Task<ActionResult<ResultadoPublicacion>> Publicar([FromBody] ContenidoMensaje? contenido)
    {
        GestorMensajes? gestor = _sede.Servicios.Mensajes;
        FabricaMensajes? fabrica = ObtenerFabrica();
        if (gestor is null || fabrica is null)
        {
            return Conflict(SinMensajeria());
        }

        Mensaje? mensaje = null;
        string motivo;
        if (!_serializador.IntentarDeserializar(contenido?.Json ?? string.Empty, out mensaje, out motivo) || mensaje is null)
        {
            return BadRequest(new ResultadoPublicacion { Publicado = false, Detalle = motivo });
        }

        fabrica.Completar(mensaje);
        bool publicado = await gestor.PublicarAsync(mensaje).ConfigureAwait(false);

        return Ok(new ResultadoPublicacion
        {
            Publicado = publicado,
            IdMensaje = mensaje.IdMensaje,
            Tipo = RegistroMensajes.NombreTipo(mensaje),
            Destino = string.IsNullOrWhiteSpace(mensaje.SedeDestino) ? "difusión" : mensaje.SedeDestino,
            Json = _serializador.Serializar(mensaje),
            Detalle = publicado
                ? "Publicado."
                : "Omitido: no hay conexión con el broker (modo autónomo)."
        });
    }
    [HttpPost("simular-entrada")]
    public async Task<ActionResult<ResultadoSimulacion>> SimularEntrada([FromBody] ContenidoMensaje? contenido, [FromQuery] string? sedeOrigen)
    {
        GestorMensajes? gestor = _sede.Servicios.Mensajes;
        if (gestor is null)
        {
            return Conflict(new ResultadoSimulacion { Aceptado = false, Detalle = "La mensajería todavía no está construida." });
        }

        string texto = contenido?.Json ?? string.Empty;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return BadRequest(new ResultadoSimulacion { Aceptado = false, Detalle = "Falta el campo 'json' con el mensaje." });
        }

        ResumenMensajeria antes = gestor.ObtenerResumen();
        string origen = string.IsNullOrWhiteSpace(sedeOrigen) ? "SIM" : sedeOrigen!.Trim().ToUpperInvariant();
        EntregaRecibida entrega = new EntregaRecibida(
            texto,
            RegistroMensajes.ClaveDifusionDe(origen),
            origen,
            false,
            Interlocked.Increment(ref _etiquetaSimulacion),
            null);

        await gestor.ProcesarEntregaAsync(entrega).ConfigureAwait(false);

        ResumenMensajeria despues = gestor.ObtenerResumen();

        return Ok(new ResultadoSimulacion
        {
            Aceptado = despues.Aplicados > antes.Aplicados || despues.Duplicados > antes.Duplicados ||
                       despues.DifusionesPropias > antes.DifusionesPropias,
            Aplicados = despues.Aplicados - antes.Aplicados,
            Duplicados = despues.Duplicados - antes.Duplicados,
            Rechazados = despues.Rechazados - antes.Rechazados,
            IgnoradosPropios = despues.DifusionesPropias - antes.DifusionesPropias,
            Detalle = despues.Rechazados > antes.Rechazados
                ? "El mensaje no se pudo interpretar y quedó rechazado."
                : "El mensaje se procesó con las reglas normales."
        });
    }
    private FabricaMensajes? ObtenerFabrica()
    {
        return _sede.Fabrica;
    }

    private async Task<ActionResult<ResultadoPublicacion>> PublicarYResponderAsync(Mensaje mensaje)
    {
        GestorMensajes gestor = _sede.Servicios.Mensajes!;
        bool publicado = await gestor.PublicarAsync(mensaje).ConfigureAwait(false);

        _registro.LogInformation(
            "Sede {Sede}: {Tipo} {Id} -> {Destino} ({Estado}).",
            _sede.Codigo, RegistroMensajes.NombreTipo(mensaje), mensaje.IdMensaje,
            string.IsNullOrWhiteSpace(mensaje.SedeDestino) ? "difusión" : mensaje.SedeDestino,
            publicado ? "publicado" : "omitido");

        return Ok(new ResultadoPublicacion
        {
            Publicado = publicado,
            IdMensaje = mensaje.IdMensaje,
            Tipo = RegistroMensajes.NombreTipo(mensaje),
            Destino = string.IsNullOrWhiteSpace(mensaje.SedeDestino) ? "difusión" : mensaje.SedeDestino,
            Json = _serializador.Serializar(mensaje),
            Detalle = publicado
                ? "Publicado."
                : "Omitido: no hay conexión con el broker (modo autónomo). El mensaje no se reintenta después."
        });
    }

    private ResultadoPublicacion SinMensajeria()
    {
        return new ResultadoPublicacion
        {
            Publicado = false,
            Detalle = "La mensajería todavía no está construida."
        };
    }
}

public sealed class EstadoMensajeria
{
    public string? Sede { get; set; }
    public bool Conectado { get; set; }
    public string? Cola { get; set; }
    public string? Exchange { get; set; }
    public int Prefetch { get; set; }
    public int TimeoutReservaSegundos { get; set; }
    public int TtlReservaSegundos { get; set; }
    public ResumenMensajeria? Resumen { get; set; }
    public ReservaPendiente[] ReservasPendientes { get; set; } = Array.Empty<ReservaPendiente>();
    public string? Detalle { get; set; }
}

public sealed class ContenidoMensaje
{
    public string? Json { get; set; }
}

public sealed class ComandoSolicitudReserva
{
    public string? SedeDestino { get; set; }
    public string? IdPedido { get; set; }
    public string? IdReserva { get; set; }
    public string? CodigoProducto { get; set; }
    public int Cantidad { get; set; }
}

public sealed class ResultadoPublicacion
{
    public bool Publicado { get; set; }
    public string? IdMensaje { get; set; }
    public string? Tipo { get; set; }
    public string? Destino { get; set; }
    public string? Json { get; set; }
    public string? Detalle { get; set; }
}

public sealed class ResultadoSimulacion
{
    public bool Aceptado { get; set; }
    public int Aplicados { get; set; }
    public int Duplicados { get; set; }
    public int Rechazados { get; set; }
    public int IgnoradosPropios { get; set; }
    public string? Detalle { get; set; }
}
public sealed class ResultadoReserva
{
    public string? IdReserva { get; set; }
    public bool Cerrada { get; set; }
    public int Pendientes { get; set; }
    public string? Descripcion { get; set; }
}

public sealed class ResultadoDepuracion
{
    public int Eliminados { get; set; }
    public int Restantes { get; set; }
    public string? Descripcion { get; set; }
}

public sealed class EstadoDeduplicacion
{
    public int Cantidad { get; set; }
    public string? Archivo { get; set; }
    public bool Persistente { get; set; }
}
