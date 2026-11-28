using System;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;
using Xunit;

namespace ConviTEC.Pruebas.Dominio;

public class InventarioGlobalPruebas
{
    private static ILista<ExistenciaDto> Datos(params ExistenciaDto[] datos)
    {
        var lista = new ListaArreglo<ExistenciaDto>();
        foreach (var d in datos)
        {
            lista.Agregar(d);
        }
        return lista;
    }

    [Fact]
    public void Nuevo_NoTieneProductos()
    {
        var global = new InventarioGlobal();
        Assert.True(global.Listar().EstaVacia);
        Assert.True(global.ConsultarDisponibilidad("P001") is null);
        Assert.True(global.SedesConStock("P001").EstaVacia);
    }

    [Fact]
    public void ActualizarExistencia_PrimeraVez_SeRegistra()
    {
        var global = new InventarioGlobal();
        Assert.True(global.ActualizarExistencia("SJO", "P001", 10, 1));
        var existencia = global.ConsultarDisponibilidad("P001")!;
        Assert.Equal(10, existencia.Total());
        Assert.Equal("SJO", existencia.PorSede.Obtener(0).CodigoSede);
    }

    [Fact]
    public void ActualizarExistencia_VersionMayor_SeAplica()
    {
        var global = new InventarioGlobal();
        global.ActualizarExistencia("SJO", "P001", 10, 1);
        Assert.True(global.ActualizarExistencia("SJO", "P001", 7, 2));
        Assert.Equal(7, global.ConsultarDisponibilidad("P001")!.Total());
    }

    [Fact]
    public void ActualizarExistencia_VersionMenorOIgual_SeIgnora()
    {
        // Mensajes que llegan desordenados o repetidos.
        var global = new InventarioGlobal();
        global.ActualizarExistencia("SJO", "P001", 7, 5);
        Assert.False(global.ActualizarExistencia("SJO", "P001", 10, 4));
        Assert.False(global.ActualizarExistencia("SJO", "P001", 10, 5));
        Assert.Equal(7, global.ConsultarDisponibilidad("P001")!.Total());
    }

    [Fact]
    public void VariasSedes_ElTotalSumaTodas()
    {
        var global = new InventarioGlobal();
        global.ActualizarExistencia("SJO", "P001", 10, 1);
        global.ActualizarExistencia("ALA", "P001", 5, 1);
        global.ActualizarExistencia("LIM", "P001", 0, 1);
        Assert.Equal(15, global.ConsultarDisponibilidad("P001")!.Total());
        Assert.Equal(3, global.ConsultarDisponibilidad("P001")!.PorSede.Tamano);
    }

    [Fact]
    public void SedesConStock_ExcluyeLasQueTienenCero()
    {
        var global = new InventarioGlobal();
        global.ActualizarExistencia("SJO", "P001", 10, 1);
        global.ActualizarExistencia("LIM", "P001", 0, 1);
        var sedes = global.SedesConStock("P001");
        Assert.Equal(1, sedes.Tamano);
        Assert.Equal("SJO", sedes.Obtener(0).CodigoSede);
    }

    [Fact]
    public void PorSede_DevuelveUnaCopia_QueNoAlteraElInventario()
    {
        var global = new InventarioGlobal();
        global.ActualizarExistencia("SJO", "P001", 10, 1);
        global.ConsultarDisponibilidad("P001")!.PorSede.Limpiar();
        Assert.Equal(10, global.ConsultarDisponibilidad("P001")!.Total());
    }

    [Fact]
    public void ActualizarExistencia_ArgumentosInvalidos_Lanza()
    {
        var global = new InventarioGlobal();
        Assert.Throws<ArgumentException>(() => global.ActualizarExistencia("", "P001", 1, 1));
        Assert.Throws<ArgumentException>(() => global.ActualizarExistencia("SJO", " ", 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => global.ActualizarExistencia("SJO", "P001", -1, 1));
    }

    [Fact]
    public void ReemplazarDeSede_AplicaLoQueVieneYPoneEnCeroLoQueFalta()
    {
        var global = new InventarioGlobal();
        global.ActualizarExistencia("SJO", "P001", 10, 1);
        global.ActualizarExistencia("SJO", "P002", 4, 1);
        global.ActualizarExistencia("ALA", "P002", 9, 1);

        // SJO reporta su inventario completo: P001 cambió y P002 ya no aparece.
        global.ReemplazarDeSede("SJO", Datos(new ExistenciaDto("P001", 8, 2), new ExistenciaDto("P003", 5, 1)));

        Assert.Equal(8, global.ConsultarDisponibilidad("P001")!.Total());
        Assert.Equal(9, global.ConsultarDisponibilidad("P002")!.Total()); // SJO en 0, ALA intacta.
        Assert.Equal(5, global.ConsultarDisponibilidad("P003")!.Total());
    }

    [Fact]
    public void ReemplazarDeSede_RespetaLaRegladeVersiones()
    {
        var global = new InventarioGlobal();
        global.ActualizarExistencia("SJO", "P001", 10, 5);
        global.ReemplazarDeSede("SJO", Datos(new ExistenciaDto("P001", 99, 3))); // Versión vieja.
        Assert.Equal(10, global.ConsultarDisponibilidad("P001")!.Total());
    }

    [Fact]
    public void ReemplazarDeSede_ArgumentosInvalidos_Lanza()
    {
        var global = new InventarioGlobal();
        Assert.Throws<ArgumentException>(() => global.ReemplazarDeSede("", Datos()));
        Assert.Throws<ArgumentNullException>(() => global.ReemplazarDeSede("SJO", null!));
    }

    [Fact]
    public void Listar_OrdenadoPorCodigo()
    {
        var global = new InventarioGlobal();
        global.ActualizarExistencia("SJO", "P002", 1, 1);
        global.ActualizarExistencia("SJO", "P001", 1, 1);
        var lista = global.Listar();
        Assert.Equal("P001", lista.Obtener(0).CodigoProducto);
        Assert.Equal("P002", lista.Obtener(1).CodigoProducto);
    }
}
