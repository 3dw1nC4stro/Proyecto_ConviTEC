using System;
using ConviTEC.Estructuras;

namespace ConviTEC.Dominio;

/// <summary>Unidades e ingresos acumulados de un producto en las ventas de una sede.</summary>
public sealed class VentasDeProducto
{
    internal VentasDeProducto(string codigo, string nombre, double precioUnitario)
    {
        Codigo = codigo;
        Nombre = nombre;
        PrecioUnitario = precioUnitario;
    }

    public string Codigo { get; }
    public string Nombre { get; }
    public double PrecioUnitario { get; }
    public int Unidades { get; private set; }

    /// <summary>Unidades vendidas por precio unitario (DEC-31).</summary>
    public double Ingresos { get; private set; }

    internal void Sumar(int unidades, double precioUnitario)
    {
        Unidades += unidades;
        Ingresos += unidades * precioUnitario;
    }
}

/// <summary>
/// Estadísticas de ventas de una sede (parte A): ranking de productos y producto estrella.
/// </summary>
/// <remarks>
/// <para>Producto estrella (DEC-31): el de mayores ingresos = unidades vendidas × precio unitario.
/// Si dos empatan, gana el de código menor.</para>
/// <para>Cómo se calcula: un ArbolAVL indexado por código acumula cada producto en O(log p) por línea
/// de venta (p = productos distintos). Su recorrido en orden ya sale ordenado por código; después se
/// ordena por ingresos (de mayor a menor) con el merge sort propio, que es ESTABLE: ante ingresos iguales
/// conserva el orden por código, así el desempate de DEC-31 sale solo. Total: O(n log p + p log p).</para>
/// </remarks>
public static class EstadisticasVentas
{
    /// <summary>Productos vendidos de mayor a menor ingreso (empate: código menor primero).</summary>
    /// <param name="ventas">Ventas de la sede (las que registró al entregar, DEC-07 y DEC-15).</param>
    /// <param name="nombreDe">Nombre del producto según el catálogo; si no se conoce se muestra el código.</param>
    public static ILista<VentasDeProducto> ProductosMasVendidos(ILista<Venta> ventas, Func<string, string?>? nombreDe = null)
    {
        if (ventas is null)
        {
            throw new ArgumentNullException(nameof(ventas));
        }

        var porCodigo = new ArbolAVL<VentasDeProducto>();
        for (int i = 0; i < ventas.Tamano; i++)
        {
            Venta venta = ventas.Obtener(i);
            if (venta is null)
            {
                continue;
            }

            for (int j = 0; j < venta.Detalles.Length; j++)
            {
                DetalleVenta detalle = venta.Detalles[j];
                if (!porCodigo.IntentarBuscar(detalle.CodigoProducto, out VentasDeProducto? acumulado) || acumulado is null)
                {
                    string nombre = nombreDe?.Invoke(detalle.CodigoProducto) ?? detalle.CodigoProducto;
                    acumulado = new VentasDeProducto(detalle.CodigoProducto, nombre, detalle.PrecioUnitario);
                    porCodigo.Insertar(detalle.CodigoProducto, acumulado);
                }
                acumulado.Sumar(detalle.Cantidad, detalle.PrecioUnitario);
            }
        }

        ILista<VentasDeProducto> ranking = porCodigo.EnOrden(); // ya viene por código ascendente
        Ordenador.Ordenar(ranking, new ComparadorFuncion<VentasDeProducto>(
            (a, b) => b.Ingresos.CompareTo(a.Ingresos))); // mayor ingreso primero; estable ante empates
        return ranking;
    }

    /// <summary>Producto estrella de la sede, o null si todavía no hay ventas.</summary>
    public static VentasDeProducto? ProductoEstrella(ILista<Venta> ventas, Func<string, string?>? nombreDe = null)
    {
        ILista<VentasDeProducto> ranking = ProductosMasVendidos(ventas, nombreDe);
        return ranking.EstaVacia ? null : ranking.Obtener(0);
    }

    /// <summary>Ventas de la más reciente a la más antigua (historial de ventas).</summary>
    public static ILista<Venta> MasRecientesPrimero(ILista<Venta> ventas)
    {
        if (ventas is null)
        {
            throw new ArgumentNullException(nameof(ventas));
        }

        var copia = new ListaArreglo<Venta>(ventas.Tamano == 0 ? 1 : ventas.Tamano);
        for (int i = 0; i < ventas.Tamano; i++)
        {
            if (ventas.Obtener(i) is not null)
            {
                copia.Agregar(ventas.Obtener(i));
            }
        }
        Ordenador.Ordenar(copia, new ComparadorFuncion<Venta>((a, b) =>
        {
            int porFecha = b.Fecha.CompareTo(a.Fecha);
            return porFecha != 0 ? porFecha : string.CompareOrdinal(a.Id, b.Id);
        }));
        return copia;
    }
}
