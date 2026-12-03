using System;
using System.Text.Json.Serialization;
using ConviTEC.Dominio;

namespace Api.Mensajeria;
[JsonPolymorphic(TypeDiscriminatorPropertyName = "tipo")]
[JsonDerivedType(typeof(SolicitudReserva), "SOLICITUD_RESERVA")]
[JsonDerivedType(typeof(RespuestaReserva), "RESPUESTA_RESERVA")]
[JsonDerivedType(typeof(ConfirmacionPedido), "CONFIRMACION_PEDIDO")]
[JsonDerivedType(typeof(AcuseConfirmacion), "ACUSE_CONFIRMACION")]
[JsonDerivedType(typeof(LiberacionReserva), "LIBERACION_RESERVA")]
[JsonDerivedType(typeof(ActualizacionInventario), "ACTUALIZACION_INVENTARIO")]
[JsonDerivedType(typeof(NuevoProducto), "NUEVO_PRODUCTO")]
[JsonDerivedType(typeof(SolicitudSincronizacion), "SOLICITUD_SINCRONIZACION")]
[JsonDerivedType(typeof(RespuestaSincronizacion), "RESPUESTA_SINCRONIZACION")]
public abstract class Mensaje
{
    [JsonIgnore]
    public TipoMensaje Tipo
    {
        get
        {
            if (this is SolicitudReserva) return TipoMensaje.SOLICITUD_RESERVA;
            if (this is RespuestaReserva) return TipoMensaje.RESPUESTA_RESERVA;
            if (this is ConfirmacionPedido) return TipoMensaje.CONFIRMACION_PEDIDO;
            if (this is AcuseConfirmacion) return TipoMensaje.ACUSE_CONFIRMACION;
            if (this is LiberacionReserva) return TipoMensaje.LIBERACION_RESERVA;
            if (this is ActualizacionInventario) return TipoMensaje.ACTUALIZACION_INVENTARIO;
            if (this is NuevoProducto) return TipoMensaje.NUEVO_PRODUCTO;
            if (this is SolicitudSincronizacion) return TipoMensaje.SOLICITUD_SINCRONIZACION;
            if (this is RespuestaSincronizacion) return TipoMensaje.RESPUESTA_SINCRONIZACION;
            return TipoMensaje.NUEVO_PRODUCTO;
        }
        set { }
    }
    public string IdMensaje { get; set; } = string.Empty;
    public string SedeOrigen { get; set; } = string.Empty;
    public string SedeDestino { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public sealed class SolicitudReserva : Mensaje
{
    public string IdPedido { get; set; } = string.Empty;
    public string IdReserva { get; set; } = string.Empty;
    public string CodigoProducto { get; set; } = string.Empty;
    public int Cantidad { get; set; }
}

public sealed class RespuestaReserva : Mensaje
{
    public string IdPedido { get; set; } = string.Empty;
    public string IdReserva { get; set; } = string.Empty;
    public bool Aceptada { get; set; }
    public string Motivo { get; set; } = string.Empty;
    public int CantidadDisponible { get; set; }
}

public sealed class ConfirmacionPedido : Mensaje
{
    public string IdPedido { get; set; } = string.Empty;
    public string[] IdsReserva { get; set; } = Array.Empty<string>();
}

public sealed class AcuseConfirmacion : Mensaje
{
    public string IdPedido { get; set; } = string.Empty;
    public string[] IdsAplicadas { get; set; } = Array.Empty<string>();
    public string[] IdsFallidas { get; set; } = Array.Empty<string>();
    public string Motivo { get; set; } = string.Empty;
}

public sealed class LiberacionReserva : Mensaje
{
    public string IdPedido { get; set; } = string.Empty;
    public string IdReserva { get; set; } = string.Empty;
    public string Motivo { get; set; } = string.Empty;
}

public sealed class ProductoDto
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string Categoria { get; set; } = string.Empty;
    public double Precio { get; set; }
}

public sealed class ActualizacionInventario : Mensaje
{
    public ExistenciaDto Existencia { get; set; } = new ExistenciaDto();
}

public sealed class NuevoProducto : Mensaje
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string Categoria { get; set; } = string.Empty;
    public double Precio { get; set; }
}
public sealed class SolicitudSincronizacion : Mensaje
{
    public string SedeSolicitante { get; set; } = string.Empty;
}

public sealed class RespuestaSincronizacion : Mensaje
{
    public ExistenciaDto[] Existencias { get; set; } = Array.Empty<ExistenciaDto>();

    public ProductoDto[] Productos { get; set; } = Array.Empty<ProductoDto>();
}
