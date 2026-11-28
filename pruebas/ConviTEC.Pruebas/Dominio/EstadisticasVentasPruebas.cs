using System;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;
using Xunit;

namespace ConviTEC.Pruebas.Dominio;

/// <summary>Producto estrella y ranking de ventas (parte A, DEC-31).</summary>
public class EstadisticasVentasPruebas
{
    private static readonly DateTime Base = new DateTime(2026, 11, 27, 17, 0, 0, DateTimeKind.Utc);

    private static Venta Venta(string id, int minutos, params (string codigo, int cantidad, double precio)[] lineas)
    {
        var venta = new Venta(id, "PED-" + id, "SAL", Base.AddMinutes(minutos), "SJO");
        for (int i = 0; i < lineas.Length; i++)
        {
            venta.AgregarDetalle(new DetalleVenta(lineas[i].codigo, lineas[i].cantidad, lineas[i].precio));
        }
        return venta;
    }

    private static ILista<Venta> Lista(params Venta[] ventas)
    {
        var lista = new ListaArreglo<Venta>();
        for (int i = 0; i < ventas.Length; i++)
        {
            lista.Agregar(ventas[i]);
        }
        return lista;
    }

    [Fact]
    public void SinVentas_NoHayProductoEstrellaNiRanking()
    {
        Assert.Null(EstadisticasVentas.ProductoEstrella(new ListaArreglo<Venta>()));
        Assert.True(EstadisticasVentas.ProductosMasVendidos(new ListaArreglo<Venta>()).EstaVacia);
    }

    [Fact]
    public void ElEstrellaEsElDeMayoresIngresos_NoElDeMasUnidades()
    {
        // P002: 30 u. × ₡650 = 19 500.  P008: 7 u. × ₡3 200 = 22 400 → gana P008 aunque vendió menos unidades.
        ILista<Venta> ventas = Lista(
            Venta("V1", 0, ("P002", 30, 650)),
            Venta("V2", 5, ("P008", 7, 3200)));

        VentasDeProducto? estrella = EstadisticasVentas.ProductoEstrella(ventas);

        Assert.NotNull(estrella);
        Assert.Equal("P008", estrella!.Codigo);
        Assert.Equal(22400, estrella.Ingresos);
        Assert.Equal(7, estrella.Unidades);
    }

    [Fact]
    public void AcumulaElMismoProductoEntreVentasYLineasDeVariasSedes()
    {
        // La misma venta puede traer P004 en dos líneas (20 de SJO y 5 de ALA).
        ILista<Venta> ventas = Lista(
            Venta("V1", 0, ("P004", 20, 1350), ("P004", 5, 1350), ("P008", 2, 3200)),
            Venta("V2", 1, ("P004", 1, 1350)));

        ILista<VentasDeProducto> ranking = EstadisticasVentas.ProductosMasVendidos(ventas);

        Assert.Equal(2, ranking.Tamano);
        Assert.Equal("P004", ranking.Obtener(0).Codigo);
        Assert.Equal(26, ranking.Obtener(0).Unidades);
        Assert.Equal(26 * 1350, ranking.Obtener(0).Ingresos);
        Assert.Equal("P008", ranking.Obtener(1).Codigo);
    }

    [Fact]
    public void EmpateEnIngresos_GanaElCodigoMenor()
    {
        // Los dos generan ₡6 000; se registran primero los de código mayor para que el orden no ayude.
        ILista<Venta> ventas = Lista(
            Venta("V1", 0, ("P009", 8, 750)),
            Venta("V2", 1, ("P003", 4, 1500)),
            Venta("V3", 2, ("P005", 1, 900)));

        ILista<VentasDeProducto> ranking = EstadisticasVentas.ProductosMasVendidos(ventas);

        Assert.Equal("P003", ranking.Obtener(0).Codigo);
        Assert.Equal("P009", ranking.Obtener(1).Codigo);
        Assert.Equal("P005", ranking.Obtener(2).Codigo);
        Assert.Equal("P003", EstadisticasVentas.ProductoEstrella(ventas)!.Codigo);
    }

    [Fact]
    public void UsaElNombreDelCatalogoYSiNoLoConoceMuestraElCodigo()
    {
        ILista<Venta> ventas = Lista(Venta("V1", 0, ("P001", 1, 2850), ("X-9", 1, 100)));

        ILista<VentasDeProducto> ranking = EstadisticasVentas.ProductosMasVendidos(
            ventas, codigo => codigo == "P001" ? "Café molido 250 g" : null);

        Assert.Equal("Café molido 250 g", ranking.Obtener(0).Nombre);
        Assert.Equal("X-9", ranking.Obtener(1).Nombre);
    }

    [Fact]
    public void HistorialDeVentas_MasRecientePrimeroSinModificarLaLista()
    {
        ILista<Venta> ventas = Lista(Venta("V1", 0, ("P001", 1, 1)), Venta("V2", 30, ("P001", 1, 1)), Venta("V3", 10, ("P001", 1, 1)));

        ILista<Venta> ordenadas = EstadisticasVentas.MasRecientesPrimero(ventas);

        Assert.Equal(new[] { "V2", "V3", "V1" }, new[] { ordenadas.Obtener(0).Id, ordenadas.Obtener(1).Id, ordenadas.Obtener(2).Id });
        Assert.Equal("V1", ventas.Obtener(0).Id); // la original no cambió
    }

    [Fact]
    public void ListaNula_LanzaExcepcion()
    {
        Assert.Throws<ArgumentNullException>(() => EstadisticasVentas.ProductosMasVendidos(null!));
        Assert.Throws<ArgumentNullException>(() => EstadisticasVentas.MasRecientesPrimero(null!));
    }
}
