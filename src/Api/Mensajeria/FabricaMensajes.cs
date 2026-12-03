using System;
using ConviTEC.Dominio;
using Nucleo;

namespace Api.Mensajeria;
/// Crea los mensajes del contrato ya completos: identificador único, sede de origen, destino y marca de tiempo.
public sealed class FabricaMensajes
{
    private readonly string _codigoSede;
    private readonly IReloj _reloj;
    private long _secuencia;
    private string _ultimoSegundo = string.Empty;
    private int _contadorSegundo;

    public FabricaMensajes(string codigoSede, IReloj reloj)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de sede es obligatorio.", nameof(codigoSede));
        }

        _codigoSede = codigoSede.Trim().ToUpperInvariant();
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    public string CodigoSede => _codigoSede;

    /// Identificador único y legible: sede + marca de tiempo UTC + secuencia del segundo + contador.
    /// El orden de los mensajes de una misma sede se puede reconstruir leyendo el identificador.
    public string NuevoIdMensaje()
    {
        string segundo = _reloj.AhoraUtc.ToString("yyyyMMddHHmmss");

        if (!string.Equals(segundo, _ultimoSegundo, StringComparison.Ordinal))
        {
            _ultimoSegundo = segundo;
            _contadorSegundo = 0;
        }

        _contadorSegundo++;
        _secuencia++;
        return _codigoSede + "-" + segundo + "-" + _secuencia.ToString("D6") + "-" + _contadorSegundo.ToString("D3");
    }

    // Constructores por tipo de mensaje 
    public SolicitudReserva SolicitudReserva(string sedeDestino, string idPedido, string idReserva, string codigoProducto, int cantidad)
    {
        SolicitudReserva mensaje = new SolicitudReserva
        {
            SedeDestino = sedeDestino ?? string.Empty,
            IdPedido = idPedido ?? string.Empty,
            IdReserva = idReserva ?? string.Empty,
            CodigoProducto = codigoProducto ?? string.Empty,
            Cantidad = cantidad
        };

        Completar(mensaje);
        return mensaje;
    }

    public RespuestaReserva RespuestaReserva(string sedeDestino, string idPedido, string idReserva, bool aceptada, string motivo, int cantidadDisponible)
    {
        RespuestaReserva mensaje = new RespuestaReserva
        {
            SedeDestino = sedeDestino ?? string.Empty,
            IdPedido = idPedido ?? string.Empty,
            IdReserva = idReserva ?? string.Empty,
            Aceptada = aceptada,
            Motivo = motivo ?? string.Empty,
            CantidadDisponible = cantidadDisponible
        };

        Completar(mensaje);
        return mensaje;
    }

    public ConfirmacionPedido ConfirmacionPedido(string sedeDestino, string idPedido, string[] idsReserva)
    {
        ConfirmacionPedido mensaje = new ConfirmacionPedido
        {
            SedeDestino = sedeDestino ?? string.Empty,
            IdPedido = idPedido ?? string.Empty,
            IdsReserva = idsReserva ?? Array.Empty<string>()
        };

        Completar(mensaje);
        return mensaje;
    }

    public AcuseConfirmacion AcuseConfirmacion(string sedeDestino, string idPedido, string[] idsAplicadas,
                                               string[] idsFallidas, string motivo)
    {
        AcuseConfirmacion mensaje = new AcuseConfirmacion
        {
            SedeDestino = sedeDestino ?? string.Empty,
            IdPedido = idPedido ?? string.Empty,
            IdsAplicadas = idsAplicadas ?? Array.Empty<string>(),
            IdsFallidas = idsFallidas ?? Array.Empty<string>(),
            Motivo = motivo ?? string.Empty
        };

        Completar(mensaje);
        return mensaje;
    }

    public LiberacionReserva LiberacionReserva(string sedeDestino, string idPedido, string idReserva, string motivo)
    {
        LiberacionReserva mensaje = new LiberacionReserva
        {
            SedeDestino = sedeDestino ?? string.Empty,
            IdPedido = idPedido ?? string.Empty,
            IdReserva = idReserva ?? string.Empty,
            Motivo = motivo ?? string.Empty
        };

        Completar(mensaje);
        return mensaje;
    }

    public ActualizacionInventario ActualizacionInventario(string codigo, int cantidad, long version)
    {
        ActualizacionInventario mensaje = new ActualizacionInventario
        {
            SedeDestino = string.Empty,
            Existencia = new ExistenciaDto { Codigo = codigo ?? string.Empty, Cantidad = cantidad, Version = version }
        };

        Completar(mensaje);
        return mensaje;
    }
    public NuevoProducto NuevoProducto(string codigo, string nombre, string descripcion, string categoria, double precio)
    {
        NuevoProducto mensaje = new NuevoProducto
        {
            SedeDestino = string.Empty,
            Codigo = codigo ?? string.Empty,
            Nombre = nombre ?? string.Empty,
            Descripcion = descripcion ?? string.Empty,
            Categoria = categoria ?? string.Empty,
            Precio = precio
        };

        Completar(mensaje);
        return mensaje;
    }

    public SolicitudSincronizacion SolicitudSincronizacionSede(string sedeDestino, string sedeSolicitante)
    {
        SolicitudSincronizacion mensaje = new SolicitudSincronizacion
        {
            SedeDestino = sedeDestino ?? string.Empty,
            SedeSolicitante = string.IsNullOrWhiteSpace(sedeSolicitante) ? _codigoSede : sedeSolicitante
        };

        Completar(mensaje);
        return mensaje;
    }

    public RespuestaSincronizacion RespuestaSincronizacionSede(string sedeDestino, ProductoDto[] productos, ExistenciaDto[] existencias)
    {
        RespuestaSincronizacion mensaje = new RespuestaSincronizacion
        {
            SedeDestino = sedeDestino ?? string.Empty,
            Productos = productos ?? Array.Empty<ProductoDto>(),
            Existencias = existencias ?? Array.Empty<ExistenciaDto>()
        };

        Completar(mensaje);
        return mensaje;
    }

    public TMensaje Completar<TMensaje>(TMensaje mensaje)
        where TMensaje : Mensaje
    {
        if (mensaje is null)
        {
            throw new ArgumentNullException(nameof(mensaje));
        }

        if (string.IsNullOrWhiteSpace(mensaje.IdMensaje))
        {
            mensaje.IdMensaje = NuevoIdMensaje();
        }

        mensaje.SedeOrigen = _codigoSede;
        mensaje.Timestamp = _reloj.AhoraUtc;
        return mensaje;
    }
}
