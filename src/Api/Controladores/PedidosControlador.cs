using System;
using Api.Sede;
using Api.Servicios;
using ConviTEC.Dominio;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controladores;
public sealed class ComandoPedido
{
    public string? Destino { get; set; }
    public string? CodigoProducto { get; set; }
    public int Cantidad { get; set; }
    public LineaComando[]? Lineas { get; set; }
}

public sealed class LineaComando
{
    public string? CodigoProducto { get; set; }
    public int Cantidad { get; set; }
}

public sealed class PedidoVista
{
    public string Id { get; set; } = string.Empty;
    public string SedeOrigen { get; set; } = string.Empty;
    public string Destino { get; set; } = string.Empty;
    public string Estado { get; set; } = string.Empty;
    public DateTime FechaCreacionUtc { get; set; }
    public string IdSalida { get; set; } = string.Empty;
    public bool EnConflicto { get; set; }
    public string MotivoConflicto { get; set; } = string.Empty;
    public int Unidades { get; set; }
    public double Total { get; set; }
    public LineaVista[] Lineas { get; set; } = Array.Empty<LineaVista>();
}

public sealed class LineaVista
{
    public string CodigoProducto { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public int Cantidad { get; set; }
    public string SedeProveedora { get; set; } = string.Empty;
    public string IdReserva { get; set; } = string.Empty;
    public string EstadoReserva { get; set; } = string.Empty;
    public double PrecioUnitario { get; set; }
    public double Subtotal { get; set; }
}

[ApiController]
[Route("api/pedidos")]
public sealed class PedidosControlador : ControllerBase
{
    private readonly SedeConviTEC _sede;
    public PedidosControlador(SedeConviTEC sede)
    {
        _sede = sede ?? throw new ArgumentNullException(nameof(sede));
    }
    [HttpGet]
    public ActionResult<object> Listar()
    {
        return Ok(_sede.EjecutarBloqueante(() => new
        {
            resumen = _sede.Pedidos.Resumen(),
            pendientes = AVista(_sede.Pedidos.ListarPendientes()),
            historial = AVista(_sede.Pedidos.ListarHistorial()),
            rechazos = _sede.Pedidos.ListarRechazos()
        }));
    }
    [HttpGet("{idPedido}")]
    public ActionResult<PedidoVista> Obtener(string idPedido)
    {
        Pedido? pedido = _sede.EjecutarBloqueante(() => _sede.Pedidos.Pedidos.Buscar(idPedido));
        return pedido is null
            ? NotFound(new { error = $"No existe el pedido '{idPedido}'." })
            : Ok(Convertir(pedido));
    }
    [HttpPost]
    public ActionResult<PedidoVista> Registrar([FromBody] ComandoPedido? comando)
    {
        if (comando is null || string.IsNullOrWhiteSpace(comando.Destino))
        {
            return BadRequest(new { error = "Indique el destino de la entrega." });
        }

        LineaPedido[] lineas = LeerLineas(comando);
        if (lineas.Length == 0)
        {
            return BadRequest(new { error = "Indique al menos un producto y su cantidad." });
        }

        (Pedido? pedido, string? rechazo) = _sede.EjecutarBloqueante(
            () => _sede.Pedidos.RegistrarPedido(comando.Destino.Trim(), lineas));

        if (pedido is null)
        {
            return Conflict(new { error = rechazo ?? "El pedido no se pudo registrar." });
        }

        return CreatedAtAction(nameof(Obtener), new { idPedido = pedido.Id }, Convertir(pedido));
    }
    [HttpPost("{idPedido}/cancelar")]
    public ActionResult<object> Cancelar(string idPedido, [FromQuery] string? motivo)
    {
        bool cancelado = _sede.EjecutarBloqueante(
            () => _sede.Pedidos.Cancelar(idPedido, string.IsNullOrWhiteSpace(motivo) ? "Cancelado por el operador." : motivo));

        return cancelado
            ? Ok(new { cancelado = true, idPedido })
            : Conflict(new { error = $"El pedido '{idPedido}' no existe o ya no se puede cancelar." });
    }

    [HttpPost("{idPedido}/entregar")]
    public ActionResult<object> Entregar(string idPedido, [FromQuery] string? idSalida)
    {
        (Venta? venta, string? error) = _sede.EjecutarBloqueante(
            () => _sede.Pedidos.Entregar(idPedido, idSalida ?? string.Empty));

        return venta is null
            ? Conflict(new { error = error ?? "El pedido no se pudo entregar." })
            : Ok(new { venta.Id, venta.IdPedido, venta.IdSalida, total = venta.MontoTotal, unidades = venta.UnidadesVendidas() });
    }

    [HttpGet("rechazos")]
    public ActionResult<RechazoPedido[]> Rechazos()
    {
        return Ok(_sede.EjecutarBloqueante(() => _sede.Pedidos.ListarRechazos()));
    }

    private static LineaPedido[] LeerLineas(ComandoPedido comando)
    {
        if (comando.Lineas is not null && comando.Lineas.Length > 0)
        {
            var lineas = new ListaPedido(comando.Lineas.Length);
            for (int i = 0; i < comando.Lineas.Length; i++)
            {
                LineaComando linea = comando.Lineas[i];
                if (linea is null || string.IsNullOrWhiteSpace(linea.CodigoProducto))
                {
                    continue;
                }
                lineas.Agregar(new LineaPedido(linea.CodigoProducto!, linea.Cantidad));
            }
            return lineas.AArreglo();
        }

        if (string.IsNullOrWhiteSpace(comando.CodigoProducto))
        {
            return Array.Empty<LineaPedido>();
        }

        return new[] { new LineaPedido(comando.CodigoProducto!, comando.Cantidad) };
    }
    private static PedidoVista[] AVista(Pedido[] pedidos)
    {
        var vista = new PedidoVista[pedidos.Length];
        for (int i = 0; i < pedidos.Length; i++)
        {
            vista[i] = Convertir(pedidos[i]);
        }
        return vista;
    }
    private static PedidoVista Convertir(Pedido pedido)
    {
        var lineas = new LineaVista[pedido.Detalles.Length];
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            DetallePedido detalle = pedido.Detalles[i];
            lineas[i] = new LineaVista
            {
                CodigoProducto = detalle.CodigoProducto,
                Nombre = detalle.Producto.Nombre,
                Cantidad = detalle.Cantidad,
                SedeProveedora = detalle.SedeProveedora,
                IdReserva = detalle.IdReserva,
                EstadoReserva = detalle.EstadoReserva.ToString(),
                PrecioUnitario = detalle.PrecioUnitario,
                Subtotal = detalle.Subtotal()
            };
        }

        return new PedidoVista
        {
            Id = pedido.Id,
            SedeOrigen = pedido.SedeOrigen,
            Destino = pedido.Destino,
            Estado = pedido.Estado.ToString(),
            FechaCreacionUtc = pedido.FechaCreacion,
            IdSalida = pedido.IdSalida,
            EnConflicto = pedido.EnConflicto,
            MotivoConflicto = pedido.MotivoConflicto,
            Unidades = pedido.UnidadesTotales(),
            Total = pedido.CalcularTotal(),
            Lineas = lineas
        };
    }
    private sealed class ListaPedido
    {
        private LineaPedido[] _items;
        private int _cantidad;

        public ListaPedido(int capacidad)
        {
            _items = new LineaPedido[capacidad < 1 ? 1 : capacidad];
        }

        public void Agregar(LineaPedido linea)
        {
            if (_cantidad == _items.Length)
            {
                var nuevos = new LineaPedido[_items.Length * 2];
                Array.Copy(_items, nuevos, _cantidad);
                _items = nuevos;
            }
            _items[_cantidad] = linea;
            _cantidad++;
        }

        public LineaPedido[] AArreglo()
        {
            var copia = new LineaPedido[_cantidad];
            Array.Copy(_items, copia, _cantidad);
            return copia;
        }
    }
}

[ApiController]
[Route("api/ventas")]
public sealed class VentasControlador : ControllerBase
{
    private readonly SedeConviTEC _sede;

    public VentasControlador(SedeConviTEC sede)
    {
        _sede = sede ?? throw new ArgumentNullException(nameof(sede));
    }

    [HttpGet]
    public ActionResult<object> Listar()
    {
        return Ok(_sede.EjecutarBloqueante(() => new
        {
            ventas = _sede.Pedidos.ListarVentas(),
            cantidad = _sede.Pedidos.Ventas.Cantidad,
            ingresoTotal = _sede.Pedidos.Ventas.IngresoTotal()
        }));
    }
}
