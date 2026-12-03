using System;
using ConviTEC.Dominio;
using Xunit;

namespace ConviTEC.Pruebas.Dominio;

public class ItemInventarioPruebas
{
    private static readonly Producto Cafe = new Producto("P001", "Café", "", "Bebidas", 2500);

    [Fact]
    public void NuevoItem_ValoresIniciales()
    {
        var item = new ItemInventario(Cafe, 10);
        Assert.Equal("P001", item.Codigo);
        Assert.Equal(10, item.Cantidad);
        Assert.Equal(0, item.CantidadReservada);
        Assert.Equal(10, item.Disponible());
        Assert.Equal(0L, item.Version);
    }

    [Fact]
    public void Constructor_ValoresInvalidos_Lanza()
    {
        Assert.Throws<ArgumentNullException>(() => new ItemInventario(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ItemInventario(Cafe, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ItemInventario(Cafe, 5, 6)); // reservada > cantidad
        Assert.Throws<ArgumentOutOfRangeException>(() => new ItemInventario(Cafe, 5, 0, -1));
    }

    [Fact]
    public void AgregarUnidades_SumaYSubeVersion()
    {
        var item = new ItemInventario(Cafe, 10);
        item.AgregarUnidades(5);
        Assert.Equal(15, item.Cantidad);
        Assert.Equal(1L, item.Version);
    }

    [Fact]
    public void Reservar_BajaElDisponible_PeroNoLaCantidad()
    {
        var item = new ItemInventario(Cafe, 10);
        item.Reservar(4);
        Assert.Equal(10, item.Cantidad);
        Assert.Equal(4, item.CantidadReservada);
        Assert.Equal(6, item.Disponible());
    }

    [Fact]
    public void Reservar_MasQueElDisponible_Lanza_YNoCambiaNada()
    {
        var item = new ItemInventario(Cafe, 10);
        item.Reservar(8);
        Assert.Throws<InvalidOperationException>(() => item.Reservar(3));
        Assert.Equal(2, item.Disponible());
    }

    [Fact]
    public void Liberar_DevuelveAlDisponible()
    {
        var item = new ItemInventario(Cafe, 10);
        item.Reservar(4);
        item.Liberar(4);
        Assert.Equal(10, item.Disponible());
        Assert.Throws<InvalidOperationException>(() => item.Liberar(1)); // Ya no hay reservadas.
    }

    [Fact]
    public void Descontar_BajaCantidadYReservada_ElDisponibleNoCambia()
    {
        var item = new ItemInventario(Cafe, 10);
        item.Reservar(4);
        item.Descontar(4);
        Assert.Equal(6, item.Cantidad);
        Assert.Equal(0, item.CantidadReservada);
        Assert.Equal(6, item.Disponible());
    }

    [Fact]
    public void Descontar_MasQueLoReservado_Lanza()
    {
        var item = new ItemInventario(Cafe, 10);
        item.Reservar(2);
        Assert.Throws<InvalidOperationException>(() => item.Descontar(3));
    }

    [Fact]
    public void Operaciones_ConCeroONegativo_Lanzan()
    {
        var item = new ItemInventario(Cafe, 10);
        Assert.Throws<ArgumentOutOfRangeException>(() => item.AgregarUnidades(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => item.Reservar(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => item.Liberar(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => item.Descontar(0));
    }

    [Fact]
    public void CadaCambio_SubeLaVersion()
    {
        var item = new ItemInventario(Cafe, 10);
        item.Reservar(2);
        item.Liberar(1);
        item.Descontar(1);
        item.AgregarUnidades(3);
        Assert.Equal(4L, item.Version);
    }
}
