using System;
using Api.Salidas;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;
using Persistencia;

namespace Api.Servicios;

/// <summary>
/// Une los pedidos (C) con las salidas (B) dentro de una sede:
/// <list type="number">
/// <item>Pedido confirmado (PENDIENTE_ENTREGA) → se asigna a la salida de 11:00 o 15:00 (DEC-13, DEC-23).</item>
/// <item>El vehículo entrega en una parada → el pedido pasa a ENTREGADO y se registra la venta (DEC-07).</item>
/// </list>
/// </summary>
/// <remarks>
/// Ambos avisos se ejecutan dentro del candado de la sede: los dispara un mensaje (ManejadoresSede)
/// o una petición HTTP (SedeConviTEC.EjecutarBloqueante), que ya lo toman.
/// </remarks>
public sealed class ConexionPedidosSalidas
{
    private readonly ServicioPedidos _pedidos;
    private readonly GestorSalidas _salidas;
    private readonly Action<string, string?> _registro;

    private ConexionPedidosSalidas(ServicioPedidos pedidos, GestorSalidas salidas, Action<string, string?> registro)
    {
        _pedidos = pedidos;
        _salidas = salidas;
        _registro = registro;
    }

    /// <summary>Conecta los dos avisos. Devuelve la conexión para poder sincronizar al arrancar.</summary>
    public static ConexionPedidosSalidas Conectar(ServicioPedidos pedidos, GestorSalidas salidas, Action<string, string?> registro)
    {
        if (pedidos is null)
        {
            throw new ArgumentNullException(nameof(pedidos));
        }
        if (salidas is null)
        {
            throw new ArgumentNullException(nameof(salidas));
        }

        var conexion = new ConexionPedidosSalidas(pedidos, salidas, registro ?? ((_, _) => { }));
        pedidos.AlConfirmar = conexion.AsignarASalida;
        salidas.AlEntregarPedido = conexion.RegistrarEntrega;
        return conexion;
    }

    /// <summary>Datos mínimos que GestorSalidas necesita de un pedido confirmado.</summary>
    public static PedidoConfirmadoParaSalida ParaSalida(Pedido pedido)
    {
        if (pedido is null)
        {
            throw new ArgumentNullException(nameof(pedido));
        }

        return new PedidoConfirmadoParaSalida
        {
            IdPedido = pedido.Id,
            Destino = pedido.Destino,
            // C trabaja en double (precio del dominio, DEC-18) y B en decimal: se convierte aquí, una sola vez.
            MontoTotal = Math.Round((decimal)pedido.CalcularTotal(), 2)
        };
    }

    private void AsignarASalida(Pedido pedido)
    {
        Salida salida = _salidas.RegistrarPedidoConfirmado(ParaSalida(pedido));
        _pedidos.AsignarSalida(pedido.Id, salida.Id);
        _registro("INFO", $"[{_pedidos.CodigoSede}] Pedido {pedido.Id} asignado a la salida {salida.Id}.");
    }

    private string? RegistrarEntrega(string idPedido, string idSalida, DateTime fechaEntregaUtc)
    {
        Pedido? pedido = _pedidos.Pedidos.Buscar(idPedido);
        if (pedido is not null && pedido.Estado == EstadoPedido.ENTREGADO)
        {
            return null; // Ya estaba entregado (por ejemplo, se repite tras un reinicio): idempotente.
        }

        (Venta? venta, string? error) = _pedidos.Entregar(idPedido, idSalida, fechaEntregaUtc);
        if (venta is null)
        {
            _registro("ADVERTENCIA", $"[{_pedidos.CodigoSede}] El pedido {idPedido} no se pudo registrar como entregado: {error}");
            return error ?? "No se pudo registrar la entrega.";
        }
        return null;
    }

    /// <summary>
    /// Al arrancar deja pedidos y salidas coherentes, por si la sede se cerró entre dos guardados:
    /// <list type="bullet">
    /// <item>todo pedido PENDIENTE_ENTREGA queda en alguna salida (RegistrarPedidoConfirmado es idempotente);</item>
    /// <item>todo pedido que la salida ya entregó queda ENTREGADO y con su venta.</item>
    /// </list>
    /// </summary>
    public void Sincronizar()
    {
        int asignados = 0;
        int entregados = 0;

        ILista<Pedido> pendientes = _pedidos.Pedidos.ListarPendientes();
        for (int i = 0; i < pendientes.Tamano; i++)
        {
            Pedido pedido = pendientes.Obtener(i);
            if (pedido.Estado != EstadoPedido.PENDIENTE_ENTREGA || BuscarEnSalidas(pedido.Id) is not null)
            {
                continue;
            }
            try
            {
                AsignarASalida(pedido);
                asignados++;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ErrorPersistenciaException)
            {
                _registro("ERROR", $"[{_pedidos.CodigoSede}] No se pudo asignar el pedido {pedido.Id} a una salida: {ex.Message}");
            }
        }

        Salida[] salidas = _salidas.ObtenerSalidas();
        for (int s = 0; s < salidas.Length; s++)
        {
            for (int p = 0; p < salidas[s].Pedidos.Length; p++)
            {
                PedidoSalida enSalida = salidas[s].Pedidos[p];
                Pedido? pedido = _pedidos.Pedidos.Buscar(enSalida.IdPedido);
                if (enSalida.Estado == EstadoPedidoSalida.Entregado && pedido is not null
                    && pedido.Estado == EstadoPedido.PENDIENTE_ENTREGA)
                {
                    DateTime fecha = salidas[s].FechaHoraFin ?? salidas[s].FechaHoraProgramada;
                    if (RegistrarEntrega(enSalida.IdPedido, salidas[s].Id, _salidas.HoraLocalAUtc(fecha)) is null)
                    {
                        entregados++;
                    }
                }
            }
        }

        if (asignados > 0 || entregados > 0)
        {
            _registro("ADVERTENCIA",
                $"[{_pedidos.CodigoSede}] Sincronización pedidos/salidas al arrancar: {asignados} asignado(s), {entregados} entregado(s).");
        }
    }

    private PedidoSalida? BuscarEnSalidas(string idPedido)
    {
        PedidoSalida[] todos = _salidas.ObtenerPedidos();
        for (int i = 0; i < todos.Length; i++)
        {
            if (todos[i].IdPedido == idPedido)
            {
                return todos[i];
            }
        }
        return null;
    }
}
