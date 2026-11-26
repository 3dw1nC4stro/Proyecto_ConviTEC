using System;
using Api.Servicios;
using ConviTEC.Dominio;
using Xunit;

namespace ConviTEC.Pruebas.Pedidos;
public class AsignadorSedesPruebas
{
    private static readonly Producto Cafe = new Producto("P001", "Café molido 250 g", "", "Bebidas", 2850);
    private static readonly Producto Pan = new Producto("P004", "Pan cuadrado", "", "Panadería", 1350);
    private static AsignadorSedes Crear(string sedeLocal, params (string sede, int cantidad)[] existencias)
    {
        var catalogo = new Catalogo();
        catalogo.Agregar(Cafe);
        catalogo.Agregar(Pan);

        var global = new InventarioGlobal();
        long version = 1;
        for (int i = 0; i < existencias.Length; i++)
        {
            global.ActualizarExistencia(existencias[i].sede, Cafe.Codigo, existencias[i].cantidad, version++);
        }

        return new AsignadorSedes(sedeLocal, codigo => global.SedesConStock(codigo), codigo => catalogo.Buscar(codigo));
    }

    [Fact]
    public void PriorizaLaSedeLocal_AunqueOtraTengaMasStock()
    {
        AsignadorSedes asignador = Crear("SJO", ("ALA", 50), ("SJO", 5), ("LIM", 40));

        ResultadoAsignacion resultado = asignador.Asignar("P001", 5);

        Assert.True(resultado.Completa);
        Assert.Equal(1, resultado.Detalles.Tamano);
        Assert.Equal("SJO", resultado.Detalles.Obtener(0).SedeProveedora);
        Assert.Equal(5, resultado.Detalles.Obtener(0).Cantidad);
    }

    [Fact]
    public void SiLaLocalNoAlcanza_CompletaConLaDeMayorStock()
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 5), ("ALA", 10), ("LIM", 40));

        ResultadoAsignacion resultado = asignador.Asignar("P001", 25);

        Assert.True(resultado.Completa);
        Assert.Equal(2, resultado.Detalles.Tamano);
        Assert.Equal("SJO", resultado.Detalles.Obtener(0).SedeProveedora);
        Assert.Equal(5, resultado.Detalles.Obtener(0).Cantidad);
        Assert.Equal("LIM", resultado.Detalles.Obtener(1).SedeProveedora);
        Assert.Equal(20, resultado.Detalles.Obtener(1).Cantidad);
    }

    [Fact]
    public void DivideEntreTodasLasSedes_SiNingunaAlcanzaSola()
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 5), ("ALA", 10), ("LIM", 40));

        ResultadoAsignacion resultado = asignador.Asignar("P001", 60);

        Assert.False(resultado.Completa);
        Assert.Equal(3, resultado.Detalles.Tamano);
        Assert.Equal(55, resultado.CantidadAsignada);
        Assert.Equal(5, resultado.Faltante);
        Assert.Contains("insuficiente", resultado.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NoAsignaMasQueElDisponibleDeCadaSede()
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 5), ("ALA", 10));

        ResultadoAsignacion resultado = asignador.Asignar("P001", 8);

        Assert.Equal(5, resultado.Detalles.Obtener(0).Cantidad);
        Assert.Equal(3, resultado.Detalles.Obtener(1).Cantidad);
        Assert.Equal(8, resultado.CantidadAsignada);
    }

    [Fact]
    public void SinStock_NoGeneraLineasYExplicaElMotivo()
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 0), ("ALA", 0));

        ResultadoAsignacion resultado = asignador.Asignar("P001", 7);

        Assert.True(resultado.SinAsignar);
        Assert.Equal(0, resultado.CantidadAsignada);
        Assert.Equal(7, resultado.Faltante);
        Assert.Contains("Ninguna sede reporta", resultado.Motivo);
    }

    [Fact]
    public void ProductoInexistente_SeRechazaConMotivo()
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 10));

        ResultadoAsignacion resultado = asignador.Asignar("NO-EXISTE", 3);

        Assert.True(resultado.SinAsignar);
        Assert.Equal(3, resultado.Faltante);
        Assert.Contains("no existe en el catálogo global", resultado.Motivo);
    }

    [Fact]
    public void EmpateDeStock_GanaElCodigoDeSedeMenor()
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 0), ("LIM", 10), ("ALA", 10));

        ResultadoAsignacion resultado = asignador.Asignar("P001", 10);

        Assert.Equal("ALA", resultado.Detalles.Obtener(0).SedeProveedora);
    }

    [Fact]
    public void ElCodigoDeSedeLocalSeNormaliza()
    {
        AsignadorSedes asignador = Crear("sjo", ("SJO", 3), ("ALA", 30));

        ResultadoAsignacion resultado = asignador.Asignar("P001", 3);

        Assert.Equal("SJO", resultado.Detalles.Obtener(0).SedeProveedora);
    }

    [Fact]
    public void LasLineasNuevasQuedanSinReservaEmitida()
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 4));

        DetallePedido detalle = asignador.Asignar("P001", 4).Detalles.Obtener(0);

        Assert.Equal(string.Empty, detalle.IdReserva);
        Assert.Equal(EstadoReserva.SOLICITADA, detalle.EstadoReserva);
        Assert.Equal(2850.0, detalle.PrecioUnitario);
        Assert.Equal(11400.0, detalle.Subtotal());
    }

    [Fact]
    public void CantidadAsignadaMasFaltante_EsSiempreLaPedida()
    {
        int[] cantidades = { 1, 4, 5, 6, 60, 100 };
        for (int i = 0; i < cantidades.Length; i++)
        {
            AsignadorSedes asignador = Crear("SJO", ("SJO", 5), ("ALA", 10), ("LIM", 40));
            ResultadoAsignacion resultado = asignador.Asignar("P001", cantidades[i]);

            Assert.Equal(cantidades[i], resultado.CantidadAsignada + resultado.Faltante);
        }
    }

    [Fact]
    public void SedesParticipantes_NoSeRepiten()
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 5), ("ALA", 7));

        ResultadoAsignacion resultado = asignador.Asignar("P001", 12);

        Assert.Equal(new[] { "SJO", "ALA" }, resultado.SedesParticipantes());
    }

    [Fact]
    public void DisponibleTotal_SumaSoloCantidadesPositivas()
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 5), ("ALA", 0), ("LIM", 40));

        Assert.Equal(45, asignador.DisponibleTotal("P001"));
        Assert.Equal(0, asignador.DisponibleTotal("NO-EXISTE"));
        Assert.Equal(0, asignador.DisponibleTotal(" "));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void CantidadNoPositiva_Lanza(int cantidad)
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 10));

        Assert.Throws<ArgumentOutOfRangeException>(() => asignador.Asignar("P001", cantidad));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CodigoVacio_Lanza(string codigo)
    {
        AsignadorSedes asignador = Crear("SJO", ("SJO", 10));

        Assert.Throws<ArgumentException>(() => asignador.Asignar(codigo, 1));
    }

    [Fact]
    public void Constructor_ExigeSedeYAccesos()
    {
        Assert.Throws<ArgumentException>(() => new AsignadorSedes(" ", _ => null!, _ => null));
        Assert.Throws<ArgumentNullException>(() => new AsignadorSedes("SJO", null!, _ => null));
        Assert.Throws<ArgumentNullException>(() => new AsignadorSedes("SJO", _ => null!, null!));
    }
}
