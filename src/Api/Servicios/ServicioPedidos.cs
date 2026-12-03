using System;
using Api.Mensajeria;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;
using ConviTEC.Rutas;
using Nucleo;
using Persistencia;

namespace Api.Servicios;
public sealed class LineaPedido
{
    public LineaPedido(string codigoProducto, int cantidad)
    {
        CodigoProducto = codigoProducto ?? string.Empty;
        Cantidad = cantidad;
    }
    public string CodigoProducto { get; }
    public int Cantidad { get; }
}
public sealed class RechazoPedido
{
    public RechazoPedido(string destino, string motivo, DateTime fechaUtc)
    {
        Destino = destino ?? string.Empty;
        Motivo = motivo ?? string.Empty;
        FechaUtc = fechaUtc;
    }
    public string Destino { get; }
    public string Motivo { get; }
    public DateTime FechaUtc { get; }
}

public sealed class ResumenPedidos
{
    public int EnEspera { get; set; }
    public int PendientesEntrega { get; set; }
    public int Entregados { get; set; }
    public int EnConflicto { get; set; }
    public int Ventas { get; set; }
    public double IngresoTotal { get; set; }
    public int Rechazos { get; set; }
    public int ReservasPendientes { get; set; }
}

public sealed class ServicioPedidos
{
    private const int MaximoRechazosRecordados = 20;

    private readonly string _sede;
    /// <summary>Vértice del grafo donde está la sede (por ejemplo "San José"): origen de las rutas.</summary>
    private readonly string _vertice;
    private readonly Func<MotorRutas?> _rutas;
    private readonly AsignadorSedes _asignador;
    private readonly ServicioInventario _inventario;
    private readonly IAlmacenPedidos _almacen;
    private readonly Func<GestorMensajes?> _mensajeria;
    private readonly IReloj _reloj;
    private readonly Action<string, string?> _registro;
    private readonly GestorPedidos _pedidos;
    private readonly RegistroVentas _ventas = new RegistroVentas();
    private readonly ListaEnlazada<RechazoPedido> _rechazos = new ListaEnlazada<RechazoPedido>();
    private long _secuencia;
    public ServicioPedidos(
        string codigoSede,
        Func<MotorRutas?> rutas,
        AsignadorSedes asignador,
        ServicioInventario inventario,
        IAlmacenPedidos almacen,
        Func<GestorMensajes?> mensajeria,
        IReloj reloj,
        Action<string, string?> registro,
        string? verticeGrafo = null)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de sede es obligatorio.", nameof(codigoSede));
        }

        _sede = codigoSede.Trim().ToUpperInvariant();
        // El código (SJO) identifica a la sede en los mensajes; el vértice ("San José") la ubica en el grafo.
        _vertice = string.IsNullOrWhiteSpace(verticeGrafo) ? _sede : verticeGrafo.Trim();
        _rutas = rutas ?? throw new ArgumentNullException(nameof(rutas));
        _asignador = asignador ?? throw new ArgumentNullException(nameof(asignador));
        _inventario = inventario ?? throw new ArgumentNullException(nameof(inventario));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _mensajeria = mensajeria ?? throw new ArgumentNullException(nameof(mensajeria));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));

        // El gestor avisa por este mismo registro cuando descarta un pedido repetido al cargar.
        _pedidos = new GestorPedidos(registro);
    }
    public string CodigoSede => _sede;

    /// <summary>
    /// Aviso de integración: se llama cuando un pedido pasa a PENDIENTE_ENTREGA (DEC-13), para que
    /// GestorSalidas lo asigne a la salida de 11:00 o 15:00 (DEC-23). Lo conecta SedeConviTEC.
    /// </summary>
    public Action<Pedido>? AlConfirmar { get; set; }

    public GestorPedidos Pedidos => _pedidos;
    public RegistroVentas Ventas => _ventas;
    public void RegistrarEn(ManejadoresSede manejadores)
    {
        if (manejadores is null)
        {
            throw new ArgumentNullException(nameof(manejadores));
        }

        manejadores.AgregarAlResponderReserva(AlResponderReserva);
        manejadores.AgregarAlRecibirAcuseConfirmacion(AlRecibirAcuse);
    }

    // =====================================================================
    // 1) REGISTRAR: validar ruta, asignar, persistir y publicar
    // =====================================================================
    public (Pedido? Pedido, string? Rechazo) RegistrarPedido(string destino, string codigoProducto, int cantidad)
    {
        return RegistrarPedido(destino, new[] { new LineaPedido(codigoProducto, cantidad) });
    }
    public (Pedido? Pedido, string? Rechazo) RegistrarPedido(string destino, LineaPedido[] lineas)
    {
        if (string.IsNullOrWhiteSpace(destino))
        {
            return Rechazar(destino, "El destino del pedido es obligatorio.");
        }
        if (lineas is null || lineas.Length == 0)
        {
            return Rechazar(destino, "El pedido no tiene líneas: indique al menos un producto.");
        }
        for (int i = 0; i < lineas.Length; i++)
        {
            if (lineas[i] is null || string.IsNullOrWhiteSpace(lineas[i].CodigoProducto))
            {
                return Rechazar(destino, "Todas las líneas deben indicar un código de producto.");
            }
            if (lineas[i].Cantidad <= 0)
            {
                return Rechazar(destino, $"La cantidad de '{lineas[i].CodigoProducto}' debe ser mayor que 0.");
            }
        }

        // la ruta se valida ANTES de reservar. Nada de stock apartado para un destino inválido.
        MotorRutas? rutas = _rutas();
        if (rutas is null)
        {
            return Rechazar(destino, "El grafo de rutas no está cargado: no se puede validar la entrega.");
        }
        string? motivoRuta = rutas.ExplicarRechazo(_vertice, destino);
        if (motivoRuta is not null)
        {
            return Rechazar(destino, motivoRuta);
        }

        // reparto entre sedes, descontando lo ya comprometido dentro del mismo pedido.
        var compromiso = new CompromisoAsignacion();
        var detalles = new ListaArreglo<DetallePedido>();
        for (int i = 0; i < lineas.Length; i++)
        {
            ResultadoAsignacion asignacion = _asignador.Asignar(lineas[i].CodigoProducto, lineas[i].Cantidad, compromiso, null);
            if (!asignacion.Completa)
            {
                return Rechazar(destino, asignacion.Motivo);
            }

            for (int j = 0; j < asignacion.Detalles.Tamano; j++)
            {
                DetallePedido detalle = asignacion.Detalles.Obtener(j);
                compromiso.Sumar(detalle.CodigoProducto, detalle.SedeProveedora, detalle.Cantidad);
                detalles.Agregar(detalle);
            }
        }

        var pedido = new Pedido(NuevoIdPedido(), _sede, destino, _reloj.AhoraUtc);
        for (int i = 0; i < detalles.Tamano; i++)
        {
            DetallePedido detalle = detalles.Obtener(i);
            pedido.AgregarDetalle(detalle);
            detalle.RegistrarReserva(SiguienteIdReserva(pedido));
        }

        _pedidos.AgregarEnEspera(pedido);

        // Se guarda ANTES de publicar: si el disco falla, todavía no salió nada y se descarta sin efectos.
        try
        {
            Persistir();
        }
        catch (ErrorPersistenciaException ex)
        {
            _pedidos.Descartar(pedido.Id);
            return Rechazar(destino, "No se pudo guardar el pedido: " + ex.Message);
        }

        string? errorReserva = EnviarReservas(pedido, pedido.Detalles);
        if (errorReserva is not null)
        {
            CancelarInterno(pedido, errorReserva);
            return (null, errorReserva);
        }

        // La ronda pudo cerrarse sola: la reserva local falló y RechazarLinea canceló el pedido.
        if (_pedidos.Buscar(pedido.Id) is null)
        {
            return (null, UltimoRechazo("El pedido no pudo reservar todo lo pedido."));
        }

        // Un pedido que se cubre solo con la sede local no espera ninguna respuesta: se confirma aquí.
        if (pedido.Estado == EstadoPedido.PENDIENTE_RESERVA && pedido.TodasReservasAceptadas())
        {
            Confirmar(pedido);
        }

        _registro("INFO",
            $"[{_sede}] Pedido {pedido.Id} registrado para {destino}: {pedido.Detalles.Length} línea(s) en {pedido.SedesParticipantes().Length} sede(s), {pedido.UnidadesTotales()} u.");
        return (pedido, null);
    }
    private string? EnviarReservas(Pedido pedido, DetallePedido[] lineas)
    {
        GestorMensajes? gestor = _mensajeria();
        bool huboLocal = false;

        for (int i = 0; i < lineas.Length; i++)
        {
            // Una reasignación o cancelación anterior ya cerró el pedido: no se emite nada más (M5).
            if (_pedidos.Buscar(pedido.Id) is null)
            {
                return null;
            }

            DetallePedido detalle = lineas[i];
            if (detalle.IdReserva.Length == 0)
            {
                detalle.RegistrarReserva(SiguienteIdReserva(pedido));
            }

            if (string.Equals(detalle.SedeProveedora, _sede, StringComparison.Ordinal))
            {
                var reserva = new Reserva(detalle.IdReserva, pedido.Id, _sede,
                                          detalle.CodigoProducto, detalle.Cantidad, _reloj.AhoraUtc);
                if (!_inventario.Local.Reservar(reserva))
                {
                    detalle.CambiarEstadoReserva(EstadoReserva.RECHAZADA);
                    int indice = IndiceDeReserva(pedido, detalle.IdReserva);
                    if (indice < 0)
                    {
                        return $"La sede {_sede} se quedó sin disponible de '{detalle.CodigoProducto}'.";
                    }
                    RechazarLinea(pedido, indice,
                        $"La sede {_sede} se quedó sin disponible de '{detalle.CodigoProducto}'.");
                    continue;
                }

                detalle.CambiarEstadoReserva(EstadoReserva.ACEPTADA);
                huboLocal = true;
                continue;
            }

            if (gestor is null || !gestor.Conectado)
            {
                return $"Sin mensajería no se puede reservar en {detalle.SedeProveedora}. " +
                       "Arranque RabbitMQ o use una sede local.";
            }

            var solicitud = new SolicitudReserva
            {
                SedeDestino = detalle.SedeProveedora,
                IdPedido = pedido.Id,
                IdReserva = detalle.IdReserva,
                CodigoProducto = detalle.CodigoProducto,
                Cantidad = detalle.Cantidad
            };
            gestor.RegistrarReservaPendiente(detalle.IdReserva, pedido.Id, detalle.SedeProveedora,
                                             _reloj.AhoraUtc, detalle.Cantidad);
            if (!gestor.Publicar(solicitud))
            {
                gestor.CerrarReservaPendiente(detalle.IdReserva);
                return $"No se pudo enviar la solicitud de reserva a {detalle.SedeProveedora}.";
            }
        }

        if (huboLocal)
        {
            try
            {
                _inventario.Guardar();
            }
            catch (ErrorPersistenciaException ex)
            {
                return "No se pudo guardar la reserva local: " + ex.Message;
            }

            // el disponible cambió; hay que refrescar el global propio y avisar a las demás sedes.
            for (int i = 0; i < lineas.Length; i++)
            {
                if (string.Equals(lineas[i].SedeProveedora, _sede, StringComparison.Ordinal))
                {
                    _inventario.NotificarCambioLocal(lineas[i].CodigoProducto);
                }
            }

            PersistirSeguro("reserva local");
        }

        return null;
    }

    // =====================================================================
    // 2) RESPUESTAS: aceptar, rechazar (con una segunda pasada) o rechazar todo
    // =====================================================================
    public bool AlResponderReserva(RespuestaReserva respuesta)
    {
        if (respuesta is null)
        {
            return true;
        }

        _mensajeria()?.CerrarReservaPendiente(respuesta.IdReserva);

        Pedido? pedido = _pedidos.Buscar(respuesta.IdPedido);
        if (pedido is null)
        {
            // El pedido no existe (se rechazó antes o ya se entregó): si la sede aceptó, hay que devolver el stock.
            // las reservas de la pantalla de demostración no tienen pedido propio y no se liberan.
            if (respuesta.Aceptada && !EsDemostracion(respuesta.IdPedido))
            {
                LiberarRemota(respuesta.SedeOrigen, respuesta.IdPedido, respuesta.IdReserva,
                              "La sede no tiene este pedido registrado.");
            }
            return true;
        }

        int indice = IndiceDeReserva(pedido, respuesta.IdReserva);
        if (indice < 0)
        {
            return true;
        }

        DetallePedido linea = pedido.Detalles[indice];

        if (pedido.Estado != EstadoPedido.PENDIENTE_RESERVA)
        {
            return true;
        }

        if (!respuesta.Aceptada)
        {
            RechazarLinea(pedido, indice, respuesta.Motivo);
            return true;
        }

        if (linea.EstadoReserva != EstadoReserva.SOLICITADA)
        {
            return true; // Respuesta repetida: la reserva ya está resuelta.
        }

        linea.CambiarEstadoReserva(EstadoReserva.ACEPTADA);
        if (pedido.TodasReservasAceptadas())
        {
            Confirmar(pedido);
        }
        else
        {
            PersistirSeguro("aceptación de reserva");
        }
        return true;
    }
    private void RechazarLinea(Pedido pedido, int indice, string motivoSede)
    {
        DetallePedido rechazada = pedido.Detalles[indice];
        if (rechazada.EstadoReserva == EstadoReserva.SOLICITADA || rechazada.EstadoReserva == EstadoReserva.ACEPTADA)
        {
            rechazada.CambiarEstadoReserva(EstadoReserva.RECHAZADA);
        }

        string motivo = $"Rechazo de {rechazada.SedeProveedora} por '{rechazada.CodigoProducto}': " +
                        (string.IsNullOrWhiteSpace(motivoSede) ? "sin disponible." : motivoSede);

        CompromisoAsignacion compromiso = CompromisoDe(pedido, indice);
        ResultadoAsignacion segunda = _asignador.Asignar(
            rechazada.CodigoProducto, rechazada.Cantidad, compromiso, new[] { rechazada.SedeProveedora });

        if (!segunda.Completa)
        {
            CancelarInterno(pedido, motivo + " " + segunda.Motivo);
            return;
        }

        var reemplazos = new ListaArreglo<DetallePedido>();
        for (int i = 0; i < segunda.Detalles.Tamano; i++)
        {
            DetallePedido nuevo = segunda.Detalles.Obtener(i);
            nuevo.RegistrarReserva(SiguienteIdReservaCon(pedido, reemplazos));
            reemplazos.Agregar(nuevo);
        }

        if (reemplazos.EstaVacia)
        {
            CancelarInterno(pedido, motivo);
            return;
        }

        pedido.ReemplazarDetalles(indice, reemplazos.AArreglo());
        string[] sedesNuevas = segunda.SedesParticipantes();
        _registro("ADVERTENCIA",
            $"[{_sede}] Pedido {pedido.Id}: {motivo} Se reasigna a {string.Join(",", sedesNuevas)}.");

        string? error = EnviarReservas(pedido, reemplazos.AArreglo());
        if (error is not null)
        {
            CancelarInterno(pedido, motivo + " " + error);
            return;
        }

        if (pedido.TodasReservasAceptadas())
        {
            Confirmar(pedido);
        }
        else
        {
            PersistirSeguro("reasignación");
        }
    }

    // =====================================================================
    // 3) CONFIRMAR: descontar de verdad  y pedir acuse 
    // =====================================================================

    private void Confirmar(Pedido pedido)
    {
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            DetallePedido detalle = pedido.Detalles[i];
            if (!string.Equals(detalle.SedeProveedora, _sede, StringComparison.Ordinal))
            {
                continue;
            }
            if (_inventario.Local.BuscarReservaActiva(detalle.IdReserva) is null)
            {
                CancelarInterno(pedido,
                    $"La reserva local {detalle.IdReserva} ya no estaba activa antes de confirmar: no se confirmó ninguna sede.");
                return;
            }
        }
        _pedidos.Aceptar(pedido.Id);
        PersistirSeguro("decisión de confirmar");

        string[] sedes = pedido.SedesParticipantes();
        bool huboLocal = false;

        for (int s = 0; s < sedes.Length; s++)
        {
            string sede = sedes[s];
            var ids = new ListaArreglo<string>();
            for (int i = 0; i < pedido.Detalles.Length; i++)
            {
                if (string.Equals(pedido.Detalles[i].SedeProveedora, sede, StringComparison.Ordinal))
                {
                    ids.Agregar(pedido.Detalles[i].IdReserva);
                }
            }

            if (string.Equals(sede, _sede, StringComparison.Ordinal))
            {
                for (int i = 0; i < ids.Tamano; i++)
                {
                    if (_inventario.Local.ConfirmarDescuento(ids.Obtener(i)))
                    {
                        MarcarConfirmada(pedido, ids.Obtener(i));
                        huboLocal = true;
                    }
                    else
                    {
                        pedido.MarcarConflicto(
                            $"La reserva local {ids.Obtener(i)} ya no estaba activa: no se descontó el stock.");
                    }
                }
                continue;
            }

            GestorMensajes? gestor = _mensajeria();
            var confirmacion = new ConfirmacionPedido
            {
                SedeDestino = sede,
                IdPedido = pedido.Id,
                IdsReserva = ids.AArreglo()
            };
            if (gestor is null || !gestor.Publicar(confirmacion))
            {
                // Sin acuse no se puede asegurar el descuento: queda como conflicto para revisión.
                pedido.MarcarConflicto($"No se pudo enviar la confirmación a {sede}; sus reservas pueden expirar.");
                _registro("ERROR", $"[{_sede}] Pedido {pedido.Id}: no se pudo confirmar en {sede}.");
            }
        }

        if (huboLocal)
        {
            try
            {
                _inventario.Guardar();
            }
            catch (ErrorPersistenciaException ex)
            {
                _registro("ERROR", $"[{_sede}] No se pudo guardar el inventario confirmado: {ex.Message}");
            }

            for (int i = 0; i < pedido.Detalles.Length; i++)
            {
                if (string.Equals(pedido.Detalles[i].SedeProveedora, _sede, StringComparison.Ordinal))
                {
                    _inventario.NotificarCambioLocal(pedido.Detalles[i].CodigoProducto);
                }
            }
        }

        PersistirSeguro("confirmación");

        _registro("INFO",
            $"[{_sede}] Pedido {pedido.Id} confirmado: {pedido.UnidadesTotales()} u. descontadas en {sedes.Length} sede(s)." +
            (pedido.EnConflicto ? " CON CONFLICTO: " + pedido.MotivoConflicto : string.Empty));

        AvisarConfirmado(pedido);
    }

    /// <summary>Guarda en el pedido la salida que le tocó (la decide GestorSalidas, DEC-23).</summary>
    /// <returns>false si el pedido no existe.</returns>
    public bool AsignarSalida(string idPedido, string idSalida)
    {
        Pedido? pedido = _pedidos.Buscar(idPedido);
        if (pedido is null || string.IsNullOrWhiteSpace(idSalida))
        {
            return false;
        }
        if (pedido.IdSalida != idSalida.Trim())
        {
            pedido.AsignarSalida(idSalida);
            PersistirSeguro("asignación de salida");
        }
        return true;
    }

    /// <summary>Entrega el pedido confirmado a las salidas. Un fallo ahí no deshace la confirmación.</summary>
    private void AvisarConfirmado(Pedido pedido)
    {
        try
        {
            AlConfirmar?.Invoke(pedido);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ErrorPersistenciaException)
        {
            _registro("ERROR", $"[{_sede}] Pedido {pedido.Id} confirmado pero no se pudo asignar a una salida: {ex.Message}");
        }
    }

    private static void MarcarConfirmada(Pedido pedido, string idReserva)
    {
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            DetallePedido detalle = pedido.Detalles[i];
            if (detalle.IdReserva == idReserva && detalle.EstadoReserva == EstadoReserva.ACEPTADA)
            {
                detalle.CambiarEstadoReserva(EstadoReserva.CONFIRMADA);
                return;
            }
        }
    }
    public bool AlRecibirAcuse(AcuseConfirmacion acuse)
    {
        if (acuse is null)
        {
            return true;
        }

        Pedido? pedido = _pedidos.Buscar(acuse.IdPedido);
        if (pedido is null)
        {
            return true;
        }
        int aplicadas = acuse.IdsAplicadas?.Length ?? 0;
        for (int i = 0; i < aplicadas; i++)
        {
            MarcarConfirmada(pedido, acuse.IdsAplicadas![i]);
        }

        int fallidas = acuse.IdsFallidas?.Length ?? 0;
        if (fallidas > 0)
        {
            string detalle = acuse.IdsFallidas is null ? string.Empty : string.Join(",", acuse.IdsFallidas);
            pedido.MarcarConflicto(
                $"{acuse.SedeOrigen} no descontó {fallidas} reserva(s) ({detalle}): {acuse.Motivo}");
            _registro("ERROR", $"[{_sede}] Pedido {pedido.Id} CON CONFLICTO: {pedido.MotivoConflicto}");
        }
        else
        {
            _registro("INFO", $"[{_sede}] Pedido {pedido.Id}: {acuse.SedeOrigen} confirmó {aplicadas} reserva(s).");
        }

        PersistirSeguro("acuse");
        return true;
    }

    // =====================================================================
    // 4) CANCELAR: liberar TODO (también lo que sigue en SOLICITADA)
    // =====================================================================
    public bool Cancelar(string idPedido, string motivo)
    {
        Pedido? pedido = _pedidos.Buscar(idPedido);
        if (pedido is null || pedido.Estado != EstadoPedido.PENDIENTE_RESERVA)
        {
            return false;
        }

        CancelarInterno(pedido, motivo);
        return true;
    }
    private void CancelarInterno(Pedido pedido, string motivo)
    {
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            DetallePedido detalle = pedido.Detalles[i];
            EstadoReserva estado = detalle.EstadoReserva;
            if (estado != EstadoReserva.SOLICITADA && estado != EstadoReserva.ACEPTADA)
            {
                continue;
            }

            if (string.Equals(detalle.SedeProveedora, _sede, StringComparison.Ordinal))
            {
                if (estado == EstadoReserva.ACEPTADA && _inventario.Local.LiberarReserva(detalle.IdReserva))
                {
                    _inventario.NotificarCambioLocal(detalle.CodigoProducto);
                }
            }
            else
            {
                LiberarRemota(detalle.SedeProveedora, pedido.Id, detalle.IdReserva, motivo);
            }

            _mensajeria()?.CerrarReservaPendiente(detalle.IdReserva);
            detalle.CambiarEstadoReserva(EstadoReserva.LIBERADA);
        }

        try
        {
            _inventario.Guardar();
        }
        catch (ErrorPersistenciaException ex)
        {
            _registro("ERROR", $"[{_sede}] No se pudo guardar la liberación local: {ex.Message}");
        }

        _pedidos.Descartar(pedido.Id);
        RegistrarRechazo(pedido.Destino, $"Pedido {pedido.Id} cancelado: {motivo}");
        PersistirSeguro("cancelación");
    }
    public void AlVencerReserva(ReservaPendiente vencida)
    {
        if (vencida is null)
        {
            return;
        }

        Pedido? pedido = _pedidos.Buscar(vencida.IdPedido);
        if (pedido is null || pedido.Estado != EstadoPedido.PENDIENTE_RESERVA)
        {
            return;
        }

        CancelarInterno(pedido,
            $"Sin respuesta de {vencida.SedeProveedora} para la reserva {vencida.IdReserva} dentro del plazo.");
    }
    private void LiberarRemota(string sede, string idPedido, string idReserva, string motivo)
    {
        GestorMensajes? gestor = _mensajeria();
        if (gestor is null)
        {
            _registro("ADVERTENCIA", $"[{_sede}] Sin mensajería: no se pudo liberar {idReserva} en {sede}.");
            return;
        }

        var liberacion = new LiberacionReserva
        {
            SedeDestino = sede,
            IdPedido = idPedido,
            IdReserva = idReserva,
            Motivo = string.IsNullOrWhiteSpace(motivo) ? "Pedido cancelado." : motivo
        };
        if (!gestor.Publicar(liberacion))
        {
            _registro("ADVERTENCIA",
                $"[{_sede}] No se pudo avisar la liberación de {idReserva} a {sede}: expirará por TTL.");
        }
    }

    // =====================================================================
    // 5) ENTREGAR: venta y luego pedido 
    // =====================================================================
    public (Venta? Venta, string? Error) Entregar(string idPedido, string idSalida)
        => Entregar(idPedido, idSalida, _reloj.AhoraUtc);

    /// <summary>
    /// Marca el pedido como ENTREGADO y registra su venta (DEC-07: la venta se registra al entregar).
    /// <paramref name="fechaEntregaUtc"/> es la hora en que el vehículo llegó: GestorSalidas pasa la
    /// hora de su reloj simulado (DEC-24), así la fecha de la venta coincide con la del recorrido.
    /// </summary>
    public (Venta? Venta, string? Error) Entregar(string idPedido, string idSalida, DateTime fechaEntregaUtc)
    {
        Pedido? pedido = _pedidos.Buscar(idPedido);
        if (pedido is null)
        {
            return (null, $"No existe el pedido '{idPedido}'.");
        }
        if (pedido.Estado != EstadoPedido.PENDIENTE_ENTREGA)
        {
            return (null, $"El pedido {idPedido} está {pedido.Estado}: solo se entrega uno PENDIENTE_ENTREGA.");
        }
        if (pedido.EnConflicto)
        {
            return (null,
                $"El pedido {idPedido} está en conflicto y no se puede entregar: {pedido.MotivoConflicto}");
        }

        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            if (pedido.Detalles[i].EstadoReserva != EstadoReserva.CONFIRMADA)
            {
                return (null,
                    $"El pedido {idPedido} aún espera la confirmación de {pedido.Detalles[i].SedeProveedora} " +
                    $"para la reserva {pedido.Detalles[i].IdReserva} ({pedido.Detalles[i].EstadoReserva}).");
            }
        }

        if (!string.IsNullOrWhiteSpace(idSalida) && pedido.IdSalida.Length == 0)
        {
            pedido.AsignarSalida(idSalida);
        }

        string idVenta = "V-" + pedido.Id;
        Venta? venta = _ventas.Buscar(idVenta);
        if (venta is null)
        {
            venta = new Venta(idVenta, pedido.Id, pedido.IdSalida, fechaEntregaUtc, _sede);
            for (int i = 0; i < pedido.Detalles.Length; i++)
            {
                DetallePedido detalle = pedido.Detalles[i];
                venta.AgregarDetalle(new DetalleVenta(detalle.CodigoProducto, detalle.Cantidad, detalle.PrecioUnitario));
            }
            _ventas.Registrar(venta);

            // 1.º la venta: si esto falla, el pedido sigue PENDIENTE_ENTREGA y el reintento es idempotente.
            try
            {
                _almacen.GuardarVentas(_ventas.AArreglo());
            }
            catch (ErrorPersistenciaException ex)
            {
                return (null, "No se pudo guardar la venta: " + ex.Message);
            }
        }

        _pedidos.MarcarEntregado(pedido.Id);
        try
        {
            _almacen.GuardarPedidos(_pedidos.AArreglo());
        }
        catch (ErrorPersistenciaException ex)
        {
            return (null,
                "La venta quedó guardada pero el pedido no: " + ex.Message +
                " Al reiniciar se completa el estado sin duplicar la venta.");
        }

        _registro("INFO", $"[{_sede}] Pedido {pedido.Id} entregado; venta {venta.Id} por {venta.MontoTotal:0.00}.");
        return (venta, null);
    }

    // =====================================================================
    // 6) ARRANQUE: recuperar un estado coherente 
    // =====================================================================

    public void RecuperarAlIniciar()
    {
        Pedido[] guardados = Array.Empty<Pedido>();
        Venta[] ventas = Array.Empty<Venta>();
        try
        {
            guardados = _almacen.CargarPedidos();
        }
        catch (ArchivoCorruptoException ex)
        {
            _registro("ERROR", $"[{_sede}] pedidos.json corrupto y conservado como respaldo: {ex.Message}");
        }

        try
        {
            ventas = _almacen.CargarVentas();
        }
        catch (ArchivoCorruptoException ex)
        {
            _registro("ERROR", $"[{_sede}] ventas.json corrupto y conservado como respaldo: {ex.Message}");
        }

        try
        {
            _pedidos.Cargar(guardados);
        }
        catch (InvalidOperationException ex)
        {
            _registro("ERROR", $"[{_sede}] pedidos.json inconsistente; se arranca sin pedidos: {ex.Message}");
            _pedidos.Limpiar();
        }

        _ventas.Cargar(ventas);
        _secuencia = MayorSecuencia(guardados);

        // Pedidos entregados sin venta (cayó entre GuardarVentas y GuardarPedidos... o al revés).
        ILista<Pedido> historial = _pedidos.ListarHistorial();
        for (int i = 0; i < historial.Tamano; i++)
        {
            Pedido pedido = historial.Obtener(i);
            if (_ventas.VentasDePedido(pedido.Id).EstaVacia)
            {
                RecrearVenta(pedido);
            }
        }

        // Pedidos que quedaron confirmando: no se cancelan (parte del stock puede estar descontado),
        // se marcan en conflicto para que el operador los revise.
        ILista<Pedido> pendientes = _pedidos.ListarPendientes();
        for (int i = 0; i < pendientes.Tamano; i++)
        {
            Pedido pedido = pendientes.Obtener(i);
            if (pedido.Estado == EstadoPedido.PENDIENTE_ENTREGA && TieneReservasSinConfirmar(pedido))
            {
                pedido.MarcarConflicto("La sede se reinició durante la confirmación: revise el descuento en cada proveedor.");
                _registro("ADVERTENCIA", $"[{_sede}] Pedido {pedido.Id} marcado en conflicto al arrancar.");
            }
        }

        // Pedidos que quedaron reservando: se liberan y se descartan (no hay stock que conservar).
        ILista<Pedido> enEspera = _pedidos.ListarEnEspera();
        for (int i = 0; i < enEspera.Tamano; i++)
        {
            CancelarInterno(enEspera.Obtener(i), "La sede se reinició durante la reserva.");
        }
        try
        {
            _almacen.GuardarVentas(_ventas.AArreglo());
        }
        catch (ErrorPersistenciaException ex)
        {
            _registro("ERROR", $"[{_sede}] No se pudieron guardar las ventas recuperadas: {ex.Message}");
        }

        PersistirSeguro("recuperación al iniciar");

        _registro("INFO",
            $"[{_sede}] Pedidos recuperados: {_pedidos.CantidadPendientesEntrega} por entregar, " +
            $"{_pedidos.CantidadHistorial} entregados, {_ventas.Cantidad} venta(s).");
    }

    private void RecrearVenta(Pedido pedido)
    {
        string idVenta = "V-" + pedido.Id;
        if (_ventas.Buscar(idVenta) is not null)
        {
            return;
        }

        var venta = new Venta(idVenta, pedido.Id, pedido.IdSalida, pedido.FechaCreacion, _sede);
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            DetallePedido detalle = pedido.Detalles[i];
            venta.AgregarDetalle(new DetalleVenta(detalle.CodigoProducto, detalle.Cantidad, detalle.PrecioUnitario));
        }
        _ventas.Registrar(venta);
        _registro("ADVERTENCIA", $"[{_sede}] Venta {idVenta} recreada al arrancar (el pedido estaba entregado sin venta).");
    }

    private static bool TieneReservasSinConfirmar(Pedido pedido)
    {
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            if (pedido.Detalles[i].EstadoReserva == EstadoReserva.ACEPTADA)
            {
                return true;
            }
        }
        return false;
    }

    // =====================================================================
    // CONSULTAS
    // =====================================================================

    public Pedido[] ListarPendientes() => _pedidos.ListarPendientes().AArreglo();
    public Pedido[] ListarHistorial() => _pedidos.ListarHistorial().AArreglo();

    /// <summary>
    /// Historial completo de la sede: todos los pedidos registrados, en cualquier estado, del más reciente
    /// al más antiguo (los rechazados no se guardan, DEC-12). Se ordena con el merge sort propio.
    /// </summary>
    public Pedido[] ListarTodos()
    {
        Pedido[] todos = _pedidos.AArreglo();
        var lista = new ListaArreglo<Pedido>(todos.Length == 0 ? 1 : todos.Length);
        for (int i = 0; i < todos.Length; i++)
        {
            lista.Agregar(todos[i]);
        }
        Ordenador.Ordenar(lista, new ComparadorFuncion<Pedido>((a, b) =>
        {
            int porFecha = b.FechaCreacion.CompareTo(a.FechaCreacion);
            return porFecha != 0 ? porFecha : string.CompareOrdinal(b.Id, a.Id);
        }));
        return lista.AArreglo();
    }
    public Venta[] ListarVentas() => _ventas.AArreglo();
    public RechazoPedido[] ListarRechazos() => _rechazos.AArreglo();
    public ResumenPedidos Resumen()
    {
        int conflictos = 0;
        Pedido[] todos = _pedidos.AArreglo();
        for (int i = 0; i < todos.Length; i++)
        {
            if (todos[i].EnConflicto)
            {
                conflictos++;
            }
        }

        return new ResumenPedidos
        {
            EnEspera = _pedidos.CantidadEnEspera,
            PendientesEntrega = _pedidos.CantidadPendientesEntrega,
            Entregados = _pedidos.CantidadHistorial,
            EnConflicto = conflictos,
            Ventas = _ventas.Cantidad,
            IngresoTotal = _ventas.IngresoTotal(),
            Rechazos = _rechazos.Tamano,
            ReservasPendientes = _mensajeria()?.ObtenerReservasPendientes().Length ?? 0
        };
    }

    // =====================================================================
    // AUXILIARES
    // =====================================================================

    private (Pedido?, string?) Rechazar(string? destino, string motivo)
    {
        RegistrarRechazo(destino ?? string.Empty, motivo);
        return (null, motivo);
    }
    private void RegistrarRechazo(string destino, string motivo)
    {
        _rechazos.Agregar(new RechazoPedido(destino, motivo, _reloj.AhoraUtc));
        while (_rechazos.Tamano > MaximoRechazosRecordados)
        {
            _rechazos.Eliminar(_rechazos.Obtener(0));
        }
        _registro("ADVERTENCIA", $"[{_sede}] Pedido rechazado hacia '{destino}': {motivo}");
    }
    private string NuevoIdPedido()
    {
        _secuencia++;
        return _sede + "-" + _secuencia.ToString("D6");
    }

    private static long MayorSecuencia(Pedido[] pedidos)
    {
        long mayor = 0;
        for (int i = 0; i < pedidos.Length; i++)
        {
            Pedido pedido = pedidos[i];
            if (pedido is null || pedido.Id is null)
            {
                continue;
            }

            int guion = pedido.Id.LastIndexOf('-');
            if (guion < 0 || guion == pedido.Id.Length - 1)
            {
                continue;
            }

            if (long.TryParse(pedido.Id.Substring(guion + 1), out long numero) && numero > mayor)
            {
                mayor = numero;
            }
        }
        return mayor;
    }
    private static string SiguienteIdReserva(Pedido pedido)
    {
        return SiguienteIdReservaCon(pedido, null);
    }

    private static string SiguienteIdReservaCon(Pedido pedido, ILista<DetallePedido>? adicionales)
    {
        int mayor = 0;
        string prefijo = pedido.Id + "-R";

        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            mayor = MayorSufijo(pedido.Detalles[i].IdReserva, prefijo, mayor);
        }
        if (adicionales is not null)
        {
            for (int i = 0; i < adicionales.Tamano; i++)
            {
                mayor = MayorSufijo(adicionales.Obtener(i).IdReserva, prefijo, mayor);
            }
        }

        return prefijo + (mayor + 1);
    }

    private static int MayorSufijo(string idReserva, string prefijo, int mayor)
    {
        if (string.IsNullOrEmpty(idReserva) || !idReserva.StartsWith(prefijo, StringComparison.Ordinal))
        {
            return mayor;
        }

        return int.TryParse(idReserva.Substring(prefijo.Length), out int numero) && numero > mayor ? numero : mayor;
    }

    private static int IndiceDeReserva(Pedido pedido, string idReserva)
    {
        if (string.IsNullOrWhiteSpace(idReserva))
        {
            return -1;
        }

        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            if (string.Equals(pedido.Detalles[i].IdReserva, idReserva, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }
    private static CompromisoAsignacion CompromisoDe(Pedido pedido, int indiceExcluido)
    {
        var compromiso = new CompromisoAsignacion();
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            if (i == indiceExcluido)
            {
                continue;
            }

            DetallePedido detalle = pedido.Detalles[i];
            if (detalle.EstadoReserva == EstadoReserva.RECHAZADA || detalle.EstadoReserva == EstadoReserva.LIBERADA)
            {
                continue;
            }
            compromiso.Sumar(detalle.CodigoProducto, detalle.SedeProveedora, detalle.Cantidad);
        }
        return compromiso;
    }
    private string UltimoRechazo(string porDefecto)
    {
        if (_rechazos.EstaVacia)
        {
            return porDefecto;
        }

        RechazoPedido ultimo = _rechazos.Obtener(_rechazos.Tamano - 1);
        return string.IsNullOrWhiteSpace(ultimo.Motivo) ? porDefecto : ultimo.Motivo;
    }
    private static bool EsDemostracion(string? idPedido)
    {
        return idPedido is not null &&
               idPedido.IndexOf("DEMO", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void Persistir() => _almacen.GuardarPedidos(_pedidos.AArreglo());
    private void PersistirSeguro(string contexto)
    {
        try
        {
            Persistir();
        }
        catch (ErrorPersistenciaException ex)
        {
            _registro("ERROR", $"[{_sede}] No se pudo guardar pedidos ({contexto}): {ex.Message}");
        }
    }
}
