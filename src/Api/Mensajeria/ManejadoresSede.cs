using System;

namespace Api.Mensajeria;
public sealed class ManejadoresSede
{
    private readonly Action<string, string?> _registro;

    public ManejadoresSede(Action<string, string?> registro)
    {
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
    }

    // ---------------- Reservas ----------------
    public Func<SolicitudReserva, bool>? AlSolicitarReserva { get; set; }
    public Func<RespuestaReserva, bool>? AlResponderReserva { get; set; }
    public Func<ConfirmacionPedido, bool>? AlConfirmarPedido { get; set; }
    public Func<AcuseConfirmacion, bool>? AlRecibirAcuseConfirmacion { get; set; }
    public Func<LiberacionReserva, bool>? AlLiberarReserva { get; set; }

    // ---------------- Catálogo e inventario ----------------
    public Func<ActualizacionInventario, bool>? AlActualizarInventario { get; set; }
    public Func<NuevoProducto, bool>? AlRegistrarProductoNuevo { get; set; }

    // ---------------- Sincronización ----------------
    public Func<SolicitudSincronizacion, bool>? AlSolicitarSincronizacion { get; set; }
    public Func<RespuestaSincronizacion, bool>? AlRecibirSincronizacion { get; set; }
    public RegistroManejadores ConstruirRegistro()
    {
        RegistroManejadores registro = new RegistroManejadores();

        registro.Registrar(TipoMensaje.SOLICITUD_RESERVA, "SOLICITUD_RESERVA", (mensaje, contexto) =>
            Invocar(AlSolicitarReserva, (SolicitudReserva)mensaje, mensaje, contexto, "solicitud de reserva"));

        registro.Registrar(TipoMensaje.RESPUESTA_RESERVA, "RESPUESTA_RESERVA", (mensaje, contexto) =>
            Invocar(AlResponderReserva, (RespuestaReserva)mensaje, mensaje, contexto, "respuesta de reserva"));

        registro.Registrar(TipoMensaje.CONFIRMACION_PEDIDO, "CONFIRMACION_PEDIDO", (mensaje, contexto) =>
            Invocar(AlConfirmarPedido, (ConfirmacionPedido)mensaje, mensaje, contexto, "confirmación de pedido"));

        registro.Registrar(TipoMensaje.ACUSE_CONFIRMACION, "ACUSE_CONFIRMACION", (mensaje, contexto) =>
            Invocar(AlRecibirAcuseConfirmacion, (AcuseConfirmacion)mensaje, mensaje, contexto, "acuse de confirmación"));

        registro.Registrar(TipoMensaje.LIBERACION_RESERVA, "LIBERACION_RESERVA", (mensaje, contexto) =>
            Invocar(AlLiberarReserva, (LiberacionReserva)mensaje, mensaje, contexto, "liberación de reserva"));

        registro.Registrar(TipoMensaje.ACTUALIZACION_INVENTARIO, "ACTUALIZACION_INVENTARIO", (mensaje, contexto) =>
            Invocar(AlActualizarInventario, (ActualizacionInventario)mensaje, mensaje, contexto, "actualización de inventario"));

        registro.Registrar(TipoMensaje.NUEVO_PRODUCTO, "NUEVO_PRODUCTO", (mensaje, contexto) =>
            Invocar(AlRegistrarProductoNuevo, (NuevoProducto)mensaje, mensaje, contexto, "producto nuevo"));

        registro.Registrar(TipoMensaje.SOLICITUD_SINCRONIZACION, "SOLICITUD_SINCRONIZACION", (mensaje, contexto) =>
            Invocar(AlSolicitarSincronizacion, (SolicitudSincronizacion)mensaje, mensaje, contexto, "solicitud de sincronización"));

        registro.Registrar(TipoMensaje.RESPUESTA_SINCRONIZACION, "RESPUESTA_SINCRONIZACION", (mensaje, contexto) =>
            Invocar(AlRecibirSincronizacion, (RespuestaSincronizacion)mensaje, mensaje, contexto, "respuesta de sincronización"));

        return registro;
    }

    public void AgregarAlResponderReserva(Func<RespuestaReserva, bool> manejador)
    {
        if (manejador is null)
        {
            throw new ArgumentNullException(nameof(manejador));
        }

        Func<RespuestaReserva, bool>? previo = AlResponderReserva;
        AlResponderReserva = mensaje => (previo is null || previo(mensaje)) && manejador(mensaje);
    }
    public void AgregarAlRecibirAcuseConfirmacion(Func<AcuseConfirmacion, bool> manejador)
    {
        if (manejador is null)
        {
            throw new ArgumentNullException(nameof(manejador));
        }

        Func<AcuseConfirmacion, bool>? previo = AlRecibirAcuseConfirmacion;
        AlRecibirAcuseConfirmacion = mensaje => (previo is null || previo(mensaje)) && manejador(mensaje);
    }

    private bool Invocar<TMensaje>(Func<TMensaje, bool>? delegado, TMensaje mensaje, Mensaje general, ContextoMensaje contexto, string descripcion)
    {
        if (delegado is null)
        {
            _registro("ADVERTENCIA",
                $"[{contexto.SedeDestino}] Llegó {descripcion} (id={IdDe(general)}) pero el dominio todavía no está conectado: " +
                "se confirma sin aplicar. Asigne el delegado en ManejadoresSede para procesarlo.");
            return true;
        }

        return delegado(mensaje);
    }

    private static string IdDe(Mensaje mensaje)
    {
        return string.IsNullOrWhiteSpace(mensaje.IdMensaje) ? "sin id" : mensaje.IdMensaje;
    }
}
