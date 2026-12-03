using System;
using ConviTEC.Dominio;
using Xunit;

namespace ConviTEC.Pruebas.Dominio;

public class ProductoPruebas
{
    [Fact]
    public void Crear_ProductoValido_LimpiaEspacios()
    {
        var p = new Producto(" P001 ", " Café ", "Molido 250 g", " Bebidas ", 2500);
        Assert.Equal("P001", p.Codigo);
        Assert.Equal("Café", p.Nombre);
        Assert.Equal("Bebidas", p.Categoria);
        Assert.Equal(2500.0, p.Precio);
    }

    [Fact]
    public void Crear_DescripcionNull_QuedaVacia()
    {
        var p = new Producto("P001", "Café", null!, "Bebidas", 2500);
        Assert.Equal("", p.Descripcion);
    }

    [Fact]
    public void Crear_CamposObligatoriosVacios_Lanza()
    {
        Assert.Throws<ArgumentException>(() => new Producto("", "Café", "", "Bebidas", 1));
        Assert.Throws<ArgumentException>(() => new Producto("P001", " ", "", "Bebidas", 1));
        Assert.Throws<ArgumentException>(() => new Producto("P001", "Café", "", "", 1));
    }

    [Fact]
    public void Crear_PrecioCeroONegativoONaN_Lanza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Producto("P001", "Café", "", "Bebidas", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Producto("P001", "Café", "", "Bebidas", -5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Producto("P001", "Café", "", "Bebidas", double.NaN));
    }
}

public class CatalogoPruebas
{
    private static Producto P(string codigo) => new Producto(codigo, "Nombre " + codigo, "", "General", 1000);

    [Fact]
    public void NuevoCatalogo_EstaVacio()
    {
        var catalogo = new Catalogo();
        Assert.Equal(0, catalogo.Tamano);
        Assert.True(catalogo.Listar().EstaVacia);
    }

    [Fact]
    public void Agregar_YBuscar()
    {
        var catalogo = new Catalogo();
        Assert.True(catalogo.Agregar(P("P001")));
        Assert.Equal("Nombre P001", catalogo.Buscar("P001")!.Nombre);
        Assert.True(catalogo.Contiene("P001"));
    }

    [Fact]
    public void Agregar_CodigoDuplicado_DevuelveFalse_YConservaElOriginal()
    {
        var catalogo = new Catalogo();
        catalogo.Agregar(P("P001"));
        Assert.False(catalogo.Agregar(new Producto("P001", "Otro", "", "General", 1)));
        Assert.Equal("Nombre P001", catalogo.Buscar("P001")!.Nombre);
        Assert.Equal(1, catalogo.Tamano);
    }

    [Fact]
    public void Agregar_Null_Lanza()
    {
        Assert.Throws<ArgumentNullException>(() => new Catalogo().Agregar(null!));
    }

    [Fact]
    public void Buscar_InexistenteOVacio_DevuelveNull()
    {
        var catalogo = new Catalogo();
        catalogo.Agregar(P("P001"));
        Assert.True(catalogo.Buscar("P999") is null);
        Assert.True(catalogo.Buscar("") is null);
        Assert.False(catalogo.Contiene(null!));
    }

    [Fact]
    public void Listar_DevuelveOrdenadoPorCodigo()
    {
        var catalogo = new Catalogo();
        catalogo.Agregar(P("P003"));
        catalogo.Agregar(P("P001"));
        catalogo.Agregar(P("P002"));
        var lista = catalogo.Listar();
        Assert.Equal("P001", lista.Obtener(0).Codigo);
        Assert.Equal("P002", lista.Obtener(1).Codigo);
        Assert.Equal("P003", lista.Obtener(2).Codigo);
    }

    [Fact]
    public void GenerarCodigo_CatalogoSinProductosDeLaSede_EmpiezaEn0001()
    {
        var catalogo = new Catalogo();
        catalogo.Agregar(P("P001")); // Producto inicial sin prefijo de sede.
        Assert.Equal("SJO-P0001", catalogo.GenerarCodigo("SJO"));
    }

    [Fact]
    public void GenerarCodigo_UsaElSiguienteDeLaMismaSede_EIgnoraLasDemas()
    {
        var catalogo = new Catalogo();
        catalogo.Agregar(P("SJO-P0001"));
        catalogo.Agregar(P("SJO-P0002"));
        catalogo.Agregar(P("ALA-P0007"));
        Assert.Equal("SJO-P0003", catalogo.GenerarCodigo("SJO"));
        Assert.Equal("ALA-P0008", catalogo.GenerarCodigo("ala")); // Normaliza a mayúsculas.
    }

    [Fact]
    public void GenerarCodigo_SedeVacia_Lanza()
    {
        Assert.Throws<ArgumentException>(() => new Catalogo().GenerarCodigo(" "));
    }
}
