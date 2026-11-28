using System;
using System.Globalization;
using Api.Salidas;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;

namespace Api.Servicios;

/// <summary>
/// Consultas de ventas y estadísticas de la sede (parte A):
/// historial de ventas, productos más vendidos, producto estrella (DEC-31) y peor recorrido (DEC-29, DEC-30).
/// </summary>
/// <remarks>
/// Solo lee: las ventas las registra ServicioPedidos al entregar (DEC-07) y los recorridos GestorSalidas.
/// Cada sede ve únicamente sus ventas (DEC-15). Se llama dentro del candado de la sede.
/// </remarks>
public sealed class ServicioEstadisticas
{
    private readonly ServicioPedidos _pedidos;
    private readonly Func<GestorSalidas?> _salidas;
    private readonly Func<string, Producto?> _buscarProducto;
    private readonly Func<TimeZoneInfo> _zona;

    public ServicioEstadisticas(
        ServicioPedidos pedidos,
        Func<GestorSalidas?> salidas,
        Func<string, Producto?> buscarProducto,
        Func<TimeZoneInfo> zona)
    {
        _pedidos = pedidos ?? throw new ArgumentNullException(nameof(pedidos));
        _salidas = salidas ?? throw new ArgumentNullException(nameof(salidas));
        _buscarProducto = buscarProducto ?? throw new ArgumentNullException(nameof(buscarProducto));
        _zona = zona ?? throw new ArgumentNullException(nameof(zona));
    }

    /// <summary>Resumen para la pestaña Estadísticas.</summary>
    public ResumenEstadisticas Resumen()
    {
        ILista<Venta> ventas = _pedidos.Ventas.Listar();
        ILista<VentasDeProducto> ranking = EstadisticasVentas.ProductosMasVendidos(ventas, NombreDe);

        var resumen = new ResumenEstadisticas
        {
            CantidadVentas = ventas.Tamano,
            IngresoTotal = _pedidos.Ventas.IngresoTotal(),
            ProductosMasVendidos = new VistaProductoVendido[ranking.Tamano],
            PeorRecorrido = PeorRecorrido()
        };

        for (int i = 0; i < ranking.Tamano; i++)
        {
            VentasDeProducto p = ranking.Obtener(i);
            resumen.ProductosMasVendidos[i] = new VistaProductoVendido
            {
                Codigo = p.Codigo,
                Nombre = p.Nombre,
                Unidades = p.Unidades,
                PrecioUnitario = p.PrecioUnitario,
                Ingresos = p.Ingresos
            };
            resumen.UnidadesVendidas += p.Unidades;
        }
        resumen.ProductoEstrella = ranking.EstaVacia ? null : resumen.ProductosMasVendidos[0];
        return resumen;
    }

    /// <summary>
    /// Historial de ventas, de la más reciente a la más antigua, con cantidades, fechas, precios y montos.
    /// Las líneas de un mismo producto surtido por varias sedes se muestran juntas.
    /// </summary>
    public VistaVenta[] HistorialVentas()
    {
        ILista<Venta> ordenadas = EstadisticasVentas.MasRecientesPrimero(_pedidos.Ventas.Listar());
        var vistas = new VistaVenta[ordenadas.Tamano];
        for (int i = 0; i < ordenadas.Tamano; i++)
        {
            Venta venta = ordenadas.Obtener(i);
            vistas[i] = new VistaVenta
            {
                Id = venta.Id,
                IdPedido = venta.IdPedido,
                IdSalida = venta.IdSalida,
                FechaLocal = FormatoLocal(TimeZoneInfo.ConvertTimeFromUtc(venta.Fecha, _zona())),
                Destino = _pedidos.Pedidos.Buscar(venta.IdPedido)?.Destino ?? string.Empty,
                Lineas = LineasAgrupadas(venta),
                Unidades = venta.UnidadesVendidas(),
                MontoTotal = venta.MontoTotal
            };
        }
        return vistas;
    }

    /// <summary>
    /// Peor recorrido de la sede (DEC-29: rendimiento = monto / minutos; DEC-30: solo el peor, empate →
    /// el más antiguo) junto con sus pedidos. El cálculo lo hace GestorSalidas (B); aquí se completa la vista.
    /// </summary>
    public VistaPeorRecorrido? PeorRecorrido()
    {
        RegistroRecorrido? peor = _salidas()?.ObtenerPeorRecorrido();
        if (peor is null || peor.TiempoTotalMin <= 0)
        {
            return null;
        }

        var vista = new VistaPeorRecorrido
        {
            IdSalida = peor.IdSalida,
            InicioLocal = FormatoLocal(peor.FechaHoraInicio),
            TiempoTotalMin = peor.TiempoTotalMin,
            MontoTotal = peor.MontoTotal,
            Rendimiento = Math.Round(peor.MontoTotal / peor.TiempoTotalMin, 2),
            Paradas = new string[peor.Paradas.Length],
            Pedidos = new VistaPedidoRecorrido[peor.IdsPedidos.Length]
        };

        for (int i = 0; i < peor.Paradas.Length; i++)
        {
            vista.Paradas[i] = peor.Paradas[i].Destino;
        }
        for (int i = 0; i < peor.IdsPedidos.Length; i++)
        {
            Pedido? pedido = _pedidos.Pedidos.Buscar(peor.IdsPedidos[i]);
            vista.Pedidos[i] = new VistaPedidoRecorrido
            {
                IdPedido = peor.IdsPedidos[i],
                Destino = pedido?.Destino ?? string.Empty,
                Unidades = pedido?.UnidadesTotales() ?? 0,
                Monto = pedido?.CalcularTotal() ?? 0
            };
        }
        return vista;
    }

    private string? NombreDe(string codigo) => _buscarProducto(codigo)?.Nombre;

    /// <summary>Junta las líneas del mismo producto (por ejemplo 20 de SJO y 5 de ALA → 25), ordenadas por código.</summary>
    private VistaLineaVenta[] LineasAgrupadas(Venta venta)
    {
        var porCodigo = new ArbolAVL<VistaLineaVenta>();
        for (int i = 0; i < venta.Detalles.Length; i++)
        {
            DetalleVenta detalle = venta.Detalles[i];
            if (!porCodigo.IntentarBuscar(detalle.CodigoProducto, out VistaLineaVenta? linea) || linea is null)
            {
                linea = new VistaLineaVenta
                {
                    Codigo = detalle.CodigoProducto,
                    Nombre = NombreDe(detalle.CodigoProducto) ?? detalle.CodigoProducto,
                    PrecioUnitario = detalle.PrecioUnitario
                };
                porCodigo.Insertar(detalle.CodigoProducto, linea);
            }
            linea.Cantidad += detalle.Cantidad;
            linea.Subtotal += detalle.Subtotal();
        }
        return porCodigo.EnOrden().AArreglo();
    }

    private static string FormatoLocal(DateTime fecha) =>
        fecha.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}

// ============================== VISTAS PARA LA API ==============================

public sealed class ResumenEstadisticas
{
    public int CantidadVentas { get; set; }
    public int UnidadesVendidas { get; set; }
    public double IngresoTotal { get; set; }
    public VistaProductoVendido? ProductoEstrella { get; set; }
    public VistaProductoVendido[] ProductosMasVendidos { get; set; } = Array.Empty<VistaProductoVendido>();
    public VistaPeorRecorrido? PeorRecorrido { get; set; }
}

public sealed class VistaProductoVendido
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public int Unidades { get; set; }
    public double PrecioUnitario { get; set; }
    public double Ingresos { get; set; }
}

public sealed class VistaPeorRecorrido
{
    public string IdSalida { get; set; } = string.Empty;
    public string InicioLocal { get; set; } = string.Empty;
    public int TiempoTotalMin { get; set; }
    public decimal MontoTotal { get; set; }
    /// <summary>Colones por minuto (DEC-29).</summary>
    public decimal Rendimiento { get; set; }
    public string[] Paradas { get; set; } = Array.Empty<string>();
    public VistaPedidoRecorrido[] Pedidos { get; set; } = Array.Empty<VistaPedidoRecorrido>();
}

public sealed class VistaPedidoRecorrido
{
    public string IdPedido { get; set; } = string.Empty;
    public string Destino { get; set; } = string.Empty;
    public int Unidades { get; set; }
    public double Monto { get; set; }
}

public sealed class VistaVenta
{
    public string Id { get; set; } = string.Empty;
    public string IdPedido { get; set; } = string.Empty;
    public string IdSalida { get; set; } = string.Empty;
    public string FechaLocal { get; set; } = string.Empty;
    public string Destino { get; set; } = string.Empty;
    public VistaLineaVenta[] Lineas { get; set; } = Array.Empty<VistaLineaVenta>();
    public int Unidades { get; set; }
    public double MontoTotal { get; set; }
}

public sealed class VistaLineaVenta
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public int Cantidad { get; set; }
    public double PrecioUnitario { get; set; }
    public double Subtotal { get; set; }
}
