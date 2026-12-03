using System;
using ConviTEC.Dominio;
using Xunit;

namespace ConviTEC.Pruebas.Dominio;

public class InventarioLocalPruebas
{
    private static readonly DateTime T0 = new DateTime(2026, 11, 16, 10, 0, 0);

    private static Producto P(string codigo) => new Producto(codigo, "Nombre " + codigo, "", "General", 1000);

    private static InventarioLocal Inventario(int cantidadP001 = 10)
    {
        var inv = new InventarioLocal();
        inv.AgregarProducto(P("P001"), cantidadP001);
        return inv;
    }

    private static Reserva R(string id, int cantidad, string codigo = "P001", DateTime? fecha = null) =>
        new Reserva(id, "ALA-000001", "ALA", codigo, cantidad, fecha ?? T0);

    // ---------- Productos y unidades ----------

    [Fact]
    public void AgregarProducto_YBuscar()
    {
        var inv = Inventario(10);
        Assert.Equal(10, inv.Buscar("P001")!.Cantidad);
        Assert.Equal(1, inv.CantidadProductos);
    }

    [Fact]
    public void AgregarProducto_Duplicado_DevuelveFalse()
    {
        var inv = Inventario(10);
        Assert.False(inv.AgregarProducto(P("P001"), 99));
        Assert.Equal(10, inv.Buscar("P001")!.Cantidad);
    }

    [Fact]
    public void Buscar_Inexistente_DevuelveNull()
    {
        Assert.True(Inventario().Buscar("P999") is null);
    }

    [Fact]
    public void AgregarUnidades_ProductoExistente()
    {
        var inv = Inventario(10);
        inv.AgregarUnidades("P001", 5);
        Assert.Equal(15, inv.Buscar("P001")!.Cantidad);
    }

    [Fact]
    public void AgregarUnidades_ProductoInexistente_Lanza()
    {
        Assert.Throws<InvalidOperationException>(() => Inventario().AgregarUnidades("P999", 5));
    }

    [Fact]
    public void ListarProductos_OrdenadoPorCodigo()
    {
        var inv = new InventarioLocal();
        inv.AgregarProducto(P("P002"));
        inv.AgregarProducto(P("P001"));
        var lista = inv.ListarProductos();
        Assert.Equal("P001", lista.Obtener(0).Codigo);
        Assert.Equal("P002", lista.Obtener(1).Codigo);
    }

    // ---------- Reservar ----------

    [Fact]
    public void Reservar_ConDisponible_QuedaAceptada()
    {
        var inv = Inventario(10);
        var reserva = R("RES-1", 4);
        Assert.True(inv.Reservar(reserva));
        Assert.Equal(EstadoReserva.ACEPTADA, reserva.Estado);
        Assert.Equal(6, inv.Buscar("P001")!.Disponible());
        Assert.Equal(1, inv.CantidadReservasActivas);
    }

    [Fact]
    public void Reservar_SinDisponibleSuficiente_QuedaRechazada_YNoCambiaNada()
    {
        var inv = Inventario(3);
        var reserva = R("RES-1", 4);
        Assert.False(inv.Reservar(reserva));
        Assert.Equal(EstadoReserva.RECHAZADA, reserva.Estado);
        Assert.Equal(3, inv.Buscar("P001")!.Disponible());
        Assert.Equal(0, inv.CantidadReservasActivas);
    }

    [Fact]
    public void Reservar_ProductoInexistente_QuedaRechazada()
    {
        var reserva = R("RES-1", 1, "P999");
        Assert.False(Inventario().Reservar(reserva));
        Assert.Equal(EstadoReserva.RECHAZADA, reserva.Estado);
    }

    [Fact]
    public void Reservar_MismaIdDosVeces_EsIdempotente()
    {
        // Simula un mensaje SolicitudReserva repetido.
        var inv = Inventario(10);
        Assert.True(inv.Reservar(R("RES-1", 4)));
        Assert.True(inv.Reservar(R("RES-1", 4)));
        Assert.Equal(6, inv.Buscar("P001")!.Disponible()); // Solo se apartaron 4, no 8.
        Assert.Equal(1, inv.CantidadReservasActivas);
    }

    [Fact]
    public void Reservar_Null_Lanza()
    {
        Assert.Throws<ArgumentNullException>(() => Inventario().Reservar(null!));
    }

    // ---------- Liberar y confirmar ----------

    [Fact]
    public void LiberarReserva_DevuelveElDisponible()
    {
        var inv = Inventario(10);
        var reserva = R("RES-1", 4);
        inv.Reservar(reserva);
        Assert.True(inv.LiberarReserva("RES-1"));
        Assert.Equal(EstadoReserva.LIBERADA, reserva.Estado);
        Assert.Equal(10, inv.Buscar("P001")!.Disponible());
        Assert.False(inv.LiberarReserva("RES-1")); // Ya no está activa.
    }

    [Fact]
    public void ConfirmarDescuento_BajaLaCantidadReal()
    {
        var inv = Inventario(10);
        var reserva = R("RES-1", 4);
        inv.Reservar(reserva);
        Assert.True(inv.ConfirmarDescuento("RES-1"));
        Assert.Equal(EstadoReserva.CONFIRMADA, reserva.Estado);
        Assert.Equal(6, inv.Buscar("P001")!.Cantidad);
        Assert.Equal(0, inv.CantidadReservasActivas);
        Assert.False(inv.LiberarReserva("RES-1")); // Una confirmada ya no se puede liberar.
    }

    [Fact]
    public void LiberarOConfirmar_ReservaInexistente_DevuelveFalse()
    {
        var inv = Inventario();
        Assert.False(inv.LiberarReserva("NO-EXISTE"));
        Assert.False(inv.ConfirmarDescuento("NO-EXISTE"));
        Assert.False(inv.ConfirmarDescuento(""));
    }

    // ---------- Expiración (DEC-09: 60 s) ----------

    [Fact]
    public void ExpirarReservas_SoloLiberaLasVencidas()
    {
        var inv = Inventario(10);
        var vieja = R("RES-1", 3, fecha: T0);
        var nueva = R("RES-2", 2, fecha: T0.AddSeconds(50));
        inv.Reservar(vieja);
        inv.Reservar(nueva);

        var vencidas = inv.ExpirarReservas(60, T0.AddSeconds(60));

        Assert.Equal(1, vencidas.Tamano);
        Assert.Equal("RES-1", vencidas.Obtener(0).IdReserva);
        Assert.Equal(EstadoReserva.EXPIRADA, vieja.Estado);
        Assert.Equal(EstadoReserva.ACEPTADA, nueva.Estado);
        Assert.Equal(8, inv.Buscar("P001")!.Disponible()); // 10 - 2 de la que sigue activa.
    }

    [Fact]
    public void ExpirarReservas_UnaExpirada_NoSePuedeConfirmar()
    {
        var inv = Inventario(10);
        inv.Reservar(R("RES-1", 3));
        inv.ExpirarReservas(60, T0.AddSeconds(61));
        Assert.False(inv.ConfirmarDescuento("RES-1"));
        Assert.Equal(10, inv.Buscar("P001")!.Cantidad);
    }

    [Fact]
    public void ExpirarReservas_SinReservas_DevuelveListaVacia()
    {
        Assert.True(Inventario().ExpirarReservas(60, T0).EstaVacia);
    }

    [Fact]
    public void ExpirarReservas_PlazoInvalido_Lanza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Inventario().ExpirarReservas(0, T0));
    }

    // ---------- Persistencia y exportación ----------

    [Fact]
    public void CargarItemYReserva_NoVuelveAApartarUnidades()
    {
        // Al reiniciar, el item ya viene con su CantidadReservada guardada.
        var inv = new InventarioLocal();
        inv.CargarItem(new ItemInventario(P("P001"), 10, 4, 7));
        var guardada = new Reserva("RES-1", "ALA-000001", "ALA", "P001", 4, T0, EstadoReserva.ACEPTADA);

        Assert.True(inv.CargarReserva(guardada));
        Assert.Equal(6, inv.Buscar("P001")!.Disponible());
        Assert.True(inv.LiberarReserva("RES-1"));
        Assert.Equal(10, inv.Buscar("P001")!.Disponible());
    }

    [Fact]
    public void CargarReserva_NoAceptada_SeIgnora()
    {
        var inv = Inventario(10);
        Assert.False(inv.CargarReserva(R("RES-1", 4))); // Está SOLICITADA, no activa.
        Assert.Equal(0, inv.CantidadReservasActivas);
    }

    [Fact]
    public void ExportarExistencias_DevuelveDisponibleYVersion()
    {
        var inv = Inventario(10);
        inv.Reservar(R("RES-1", 4));
        var dto = inv.ExportarExistencias().Obtener(0);
        Assert.Equal("P001", dto.Codigo);
        Assert.Equal(6, dto.Cantidad); // Se exporta el DISPONIBLE (SUP-04).
        Assert.Equal(1L, dto.Version);
        Assert.True(inv.ExistenciaDe("P999") is null);
    }
}
