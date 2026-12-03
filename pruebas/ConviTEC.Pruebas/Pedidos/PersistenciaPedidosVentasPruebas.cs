using System;
using System.IO;
using Api.Servicios;
using ConviTEC.Dominio;
using ConviTEC.Pruebas.Persistencia;
using Persistencia;
using Xunit;

namespace ConviTEC.Pruebas.Pedidos;
public class PersistenciaPedidosVentasPruebas : ConCarpetaTemporal
{
    private static readonly Producto Cafe = new Producto("P001", "Café molido 250 g", "", "Bebidas", 2850);
    private static readonly Producto Pan = new Producto("P004", "Pan cuadrado", "", "Panadería", 1350);
    private static readonly DateTime Momento = new DateTime(2026, 11, 18, 15, 0, 0, DateTimeKind.Utc);
    private AlmacenPedidosJson Almacen() => new AlmacenPedidosJson(Carpeta, new SerializadorJson(new MapaTiposJson()));
    private static DetallePedido Linea(Producto producto, int cantidad, string sede, string idReserva, EstadoReserva estado)
    {
        return new DetallePedido(producto, cantidad, sede, idReserva, estado);
    }

    private static Pedido PedidoDeEjemplo(string id = "SJO-000001", EstadoPedido estado = EstadoPedido.PENDIENTE_RESERVA)
    {
        var pedido = new Pedido(id, "SJO", "Heredia", Momento, estado);
        pedido.AgregarDetalle(Linea(Cafe, 3, "SJO", "SJO-R1", EstadoReserva.ACEPTADA));
        pedido.AgregarDetalle(Linea(Pan, 2, "ALA", "ALA-R2", EstadoReserva.ACEPTADA));
        return pedido;
    }

    private static Venta VentaDeEjemplo(string id = "SJO-V1", string idPedido = "SJO-000001")
    {
        var venta = new Venta(id, idPedido, "SAL-01", Momento, "SJO");
        venta.AgregarDetalle(new DetalleVenta("P001", 3, 2850));
        venta.AgregarDetalle(new DetalleVenta("P004", 2, 1350));
        return venta;
    }

    // ======================== PEDIDOS ========================

    [Fact]
    public void Pedido_IdaYVuelta_ConservaTodasLasLineas()
    {
        Pedido original = PedidoDeEjemplo();
        original.AsignarSalida("SAL-01");

        Almacen().GuardarPedidos(new[] { original });
        Pedido leido = Almacen().CargarPedidos()[0];

        Assert.Equal("SJO-000001", leido.Id);
        Assert.Equal("SJO", leido.SedeOrigen);
        Assert.Equal("Heredia", leido.Destino);
        Assert.Equal(Momento, leido.FechaCreacion);
        Assert.Equal(EstadoPedido.PENDIENTE_RESERVA, leido.Estado);
        Assert.Equal("SAL-01", leido.IdSalida);
        Assert.Equal(2, leido.Detalles.Length);

        Assert.Equal("P001", leido.Detalles[0].CodigoProducto);
        Assert.Equal("Café molido 250 g", leido.Detalles[0].Producto.Nombre);
        Assert.Equal(2850.0, leido.Detalles[0].PrecioUnitario);
        Assert.Equal(3, leido.Detalles[0].Cantidad);
        Assert.Equal("SJO", leido.Detalles[0].SedeProveedora);
        Assert.Equal("SJO-R1", leido.Detalles[0].IdReserva);
        Assert.Equal(EstadoReserva.ACEPTADA, leido.Detalles[0].EstadoReserva);

        Assert.Equal("ALA", leido.Detalles[1].SedeProveedora);
        Assert.Equal(11250.0, leido.CalcularTotal());
        Assert.Equal(new[] { "SJO", "ALA" }, leido.SedesParticipantes());
    }

    [Fact]
    public void Pedido_ArchivoAusente_DevuelveColeccionVacia()
    {
        Assert.Empty(Almacen().CargarPedidos());
    }

    [Fact]
    public void Pedido_EscrituraAtomica_NoDejaTemporales()
    {
        AlmacenPedidosJson almacen = Almacen();
        almacen.GuardarPedidos(new[] { PedidoDeEjemplo() });
        almacen.GuardarPedidos(new[] { PedidoDeEjemplo("SJO-000002") });

        Assert.True(File.Exists(almacen.RutaArchivoPedidos));
        Assert.Empty(Directory.GetFiles(Carpeta, "*.tmp"));
    }

    [Fact]
    public void Pedido_ArchivoCorrupto_LanzaYGuardaRespaldo()
    {
        AlmacenPedidosJson almacen = Almacen();
        File.WriteAllText(almacen.RutaArchivoPedidos, "{ esto no es JSON ]");

        ArchivoCorruptoException error = Assert.Throws<ArchivoCorruptoException>(() => almacen.CargarPedidos());

        Assert.True(File.Exists(error.RutaRespaldo));
        Assert.False(File.Exists(almacen.RutaArchivoPedidos));
    }

    [Fact]
    public void Pedido_GuardarReemplazaElContenidoAnterior()
    {
        AlmacenPedidosJson almacen = Almacen();
        almacen.GuardarPedidos(new[] { PedidoDeEjemplo("SJO-000001") });
        almacen.GuardarPedidos(new[] { PedidoDeEjemplo("SJO-000009") });

        Pedido[] pedidos = almacen.CargarPedidos();

        Assert.Single(pedidos);
        Assert.Equal("SJO-000009", pedidos[0].Id);
    }

    [Fact]
    public void Pedido_GuardarNull_DejaArregloVacio()
    {
        AlmacenPedidosJson almacen = Almacen();
        almacen.GuardarPedidos(new[] { PedidoDeEjemplo() });
        almacen.GuardarPedidos(null!);

        Assert.Empty(almacen.CargarPedidos());
    }

    // ======================== VENTAS ========================

    [Fact]
    public void Venta_IdaYVuelta_ConservaMontoYLineas()
    {
        Venta original = VentaDeEjemplo();

        Almacen().GuardarVentas(new[] { original });
        Venta leida = Almacen().CargarVentas()[0];

        Assert.Equal("SJO-V1", leida.Id);
        Assert.Equal("SJO-000001", leida.IdPedido);
        Assert.Equal("SAL-01", leida.IdSalida);
        Assert.Equal(Momento, leida.Fecha);
        Assert.Equal("SJO", leida.CodigoSede);
        Assert.Equal(2, leida.Detalles.Length);
        Assert.Equal(5, leida.UnidadesVendidas());
        Assert.Equal(11250.0, leida.MontoTotal);
    }

    [Fact]
    public void Venta_ArchivoAusente_DevuelveColeccionVacia()
    {
        Assert.Empty(Almacen().CargarVentas());
    }

    [Fact]
    public void Venta_ArchivoCorrupto_LanzaYGuardaRespaldo()
    {
        AlmacenPedidosJson almacen = Almacen();
        File.WriteAllText(almacen.RutaArchivoVentas, "[ { ]");

        ArchivoCorruptoException error = Assert.Throws<ArchivoCorruptoException>(() => almacen.CargarVentas());

        Assert.True(File.Exists(error.RutaRespaldo));
    }

    // ======================== GESTOR DE PEDIDOS ========================

    [Fact]
    public void Gestor_RecorridoDeEstados()
    {
        var gestor = new GestorPedidos();
        gestor.AgregarEnEspera(PedidoDeEjemplo("SJO-000001"));

        Assert.Equal(1, gestor.CantidadEnEspera);
        Assert.True(gestor.Aceptar("SJO-000001"));
        Assert.Equal(0, gestor.CantidadEnEspera);
        Assert.Equal(1, gestor.CantidadPendientesEntrega);
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, gestor.Buscar("SJO-000001")!.Estado);

        Assert.True(gestor.MarcarEntregado("SJO-000001"));
        Assert.Equal(0, gestor.CantidadPendientesEntrega);
        Assert.Equal(1, gestor.CantidadHistorial);
        Assert.Equal(EstadoPedido.ENTREGADO, gestor.Buscar("SJO-000001")!.Estado);
        Assert.False(gestor.MarcarEntregado("SJO-000001"));
    }

    [Fact]
    public void Gestor_Descartar_SoloAfectaLaEspera()
    {
        var gestor = new GestorPedidos();
        gestor.AgregarEnEspera(PedidoDeEjemplo("SJO-000001"));
        gestor.AgregarEnEspera(PedidoDeEjemplo("SJO-000002"));
        gestor.Aceptar("SJO-000002");

        Assert.True(gestor.Descartar("SJO-000001"));
        Assert.False(gestor.Descartar("SJO-000001"));
        Assert.False(gestor.Descartar("SJO-000002"));
        Assert.Null(gestor.Buscar("SJO-000001"));
        Assert.NotNull(gestor.Buscar("SJO-000002"));
    }

    [Fact]
    public void Gestor_ListarPendientes_OrdenaPorFecha()
    {
        var gestor = new GestorPedidos();
        var tarde = new Pedido("SJO-000003", "SJO", "Cartago", Momento.AddMinutes(20));
        var temprano = new Pedido("SJO-000002", "SJO", "Heredia", Momento);
        gestor.AgregarEnEspera(tarde);
        gestor.AgregarEnEspera(temprano);

        Pedido[] pendientes = gestor.ListarPendientes().AArreglo();

        Assert.Equal(2, pendientes.Length);
        Assert.Equal("SJO-000002", pendientes[0].Id);
        Assert.Equal("SJO-000003", pendientes[1].Id);
    }

    [Fact]
    public void Gestor_Cargar_ReconstruyeLosTresEstados()
    {
        var gestor = new GestorPedidos();
        gestor.Cargar(new[]
        {
            PedidoDeEjemplo("SJO-000001", EstadoPedido.PENDIENTE_RESERVA),
            PedidoDeEjemplo("SJO-000002", EstadoPedido.PENDIENTE_ENTREGA),
            PedidoDeEjemplo("SJO-000003", EstadoPedido.ENTREGADO)
        });

        Assert.Equal(1, gestor.CantidadEnEspera);
        Assert.Equal(1, gestor.CantidadPendientesEntrega);
        Assert.Equal(1, gestor.CantidadHistorial);
        Assert.Equal(3, gestor.Cantidad);
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, gestor.Buscar("SJO-000002")!.Estado);
        Assert.Equal(EstadoPedido.ENTREGADO, gestor.Buscar("SJO-000003")!.Estado);
    }

    [Fact]
    public void Gestor_Cargar_IgnoraIdsRepetidos()
    {
        var gestor = new GestorPedidos();
        gestor.Cargar(new[]
        {
            PedidoDeEjemplo("SJO-000001"),
            PedidoDeEjemplo("SJO-000001"),
            PedidoDeEjemplo("SJO-000002")
        });

        Assert.Equal(2, gestor.Cantidad);
    }

    [Fact]
    public void Gestor_AgregarEnEspera_RechazaDuplicadosYEstadosInvalidos()
    {
        var gestor = new GestorPedidos();
        gestor.AgregarEnEspera(PedidoDeEjemplo("SJO-000001"));

        Assert.Throws<InvalidOperationException>(() => gestor.AgregarEnEspera(PedidoDeEjemplo("SJO-000001")));
        Assert.Throws<InvalidOperationException>(() =>
            gestor.AgregarEnEspera(PedidoDeEjemplo("SJO-000002", EstadoPedido.PENDIENTE_ENTREGA)));
        Assert.Throws<ArgumentNullException>(() => gestor.AgregarEnEspera(null!));
    }

    // ======================== REGISTRO DE VENTAS ========================

    [Fact]
    public void RegistroVentas_TotalYBusqueda()
    {
        var registro = new RegistroVentas();
        registro.Registrar(VentaDeEjemplo("SJO-V1"));
        registro.Registrar(new Venta("SJO-V2", "SJO-000002", "SAL-02", Momento.AddHours(1), "SJO"));

        Assert.Equal(2, registro.Cantidad);
        Assert.Equal(11250.0, registro.IngresoTotal());
        Assert.Equal("SJO-V2", registro.Buscar("SJO-V2")!.Id);
        Assert.Null(registro.Buscar("NO-EXISTE"));
        Assert.Null(registro.Buscar(" "));
        Assert.Equal(1, registro.VentasDePedido("SJO-000001").Tamano);
        Assert.Equal(2, registro.Listar().Tamano);
    }

    [Fact]
    public void RegistroVentas_NoPermiteIdRepetido()
    {
        var registro = new RegistroVentas();
        registro.Registrar(VentaDeEjemplo("SJO-V1"));

        Assert.Throws<InvalidOperationException>(() => registro.Registrar(VentaDeEjemplo("SJO-V1")));
        Assert.Throws<ArgumentNullException>(() => registro.Registrar(null!));
    }

    [Fact]
    public void RegistroVentas_Cargar_IgnoraDuplicados()
    {
        var registro = new RegistroVentas();
        registro.Cargar(new[] { VentaDeEjemplo("SJO-V1"), VentaDeEjemplo("SJO-V1"), VentaDeEjemplo("SJO-V2") });

        Assert.Equal(2, registro.Cantidad);
        Assert.Equal(0, registro.VentasDePedido("").Tamano);
    }

    // ======================== RECUPERACIÓN COMPLETA ========================

    [Fact]
    public void Recuperacion_EntreReinicios_ReponePedidosYVentas()
    {
        AlmacenPedidosJson almacen = Almacen();

        var gestor = new GestorPedidos();
        gestor.AgregarEnEspera(PedidoDeEjemplo("SJO-000001"));
        gestor.AgregarEnEspera(PedidoDeEjemplo("SJO-000002"));
        gestor.Aceptar("SJO-000002");
        gestor.AgregarEnEspera(PedidoDeEjemplo("SJO-000003"));
        gestor.Aceptar("SJO-000003");
        gestor.MarcarEntregado("SJO-000003");
        almacen.GuardarPedidos(gestor.AArreglo());

        var ventas = new RegistroVentas();
        ventas.Registrar(VentaDeEjemplo("SJO-V1"));
        almacen.GuardarVentas(ventas.AArreglo());

        // "Reinicio": gestores nuevos que se cargan desde los archivos.
        var gestorRecuperado = new GestorPedidos();
        gestorRecuperado.Cargar(almacen.CargarPedidos());

        var ventasRecuperadas = new RegistroVentas();
        ventasRecuperadas.Cargar(almacen.CargarVentas());

        Assert.Equal(3, gestorRecuperado.Cantidad);
        Assert.Equal(1, gestorRecuperado.CantidadEnEspera);
        Assert.Equal(1, gestorRecuperado.CantidadPendientesEntrega);
        Assert.Equal(1, gestorRecuperado.CantidadHistorial);
        Assert.Equal(EstadoPedido.ENTREGADO, gestorRecuperado.Buscar("SJO-000003")!.Estado);
        Assert.Equal(1, ventasRecuperadas.Cantidad);
        Assert.Equal(11250.0, ventasRecuperadas.IngresoTotal());
    }

    [Fact]
    public void AlmacenMemoria_NoEscribeArchivos()
    {
        var almacen = new AlmacenPedidosMemoria();
        almacen.GuardarPedidos(new[] { PedidoDeEjemplo() });
        almacen.GuardarVentas(new[] { VentaDeEjemplo() });

        Assert.Single(almacen.CargarPedidos());
        Assert.Single(almacen.CargarVentas());
        Assert.Empty(Directory.GetFiles(Carpeta));
    }

    // ======================== VALIDACIONES DEL DOMINIO ========================

    [Fact]
    public void Pedido_NoPermiteRetrocederDeEstado()
    {
        Pedido pedido = PedidoDeEjemplo(estado: EstadoPedido.PENDIENTE_ENTREGA);

        Assert.Throws<InvalidOperationException>(() => pedido.CambiarEstado(EstadoPedido.PENDIENTE_RESERVA));
        pedido.CambiarEstado(EstadoPedido.PENDIENTE_ENTREGA); // Mismo estado: no lanza.
        pedido.CambiarEstado(EstadoPedido.ENTREGADO);
        Assert.Equal(EstadoPedido.ENTREGADO, pedido.Estado);
    }

    [Fact]
    public void Pedido_ReservasAceptadas_SoloDevuelveLasAceptadas()
    {
        var pedido = new Pedido("SJO-000001", "SJO", "Heredia", Momento);
        pedido.AgregarDetalle(Linea(Cafe, 1, "SJO", "R1", EstadoReserva.ACEPTADA));
        pedido.AgregarDetalle(Linea(Pan, 1, "ALA", "R2", EstadoReserva.SOLICITADA));
        pedido.AgregarDetalle(Linea(Pan, 1, "LIM", "R3", EstadoReserva.RECHAZADA));

        Assert.Equal(new[] { "R1" }, pedido.ReservasAceptadas());
        Assert.False(pedido.TodasReservasAceptadas());
        Assert.True(pedido.AlgunaReservaLiberada());

        pedido.Detalles[1].CambiarEstadoReserva(EstadoReserva.ACEPTADA);
        Assert.Equal(new[] { "R1", "R2" }, pedido.ReservasAceptadas());
        Assert.True(pedido.AlgunaReservaLiberada());
        Assert.False(pedido.TodasReservasAceptadas());
    }

    [Fact]
    public void DetallePedido_Validaciones()
    {
        Assert.Throws<ArgumentNullException>(() => new DetallePedido(null!, 1, "SJO"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DetallePedido(Cafe, 0, "SJO"));
        Assert.Throws<ArgumentException>(() => new DetallePedido(Cafe, 1, " "));
        Assert.Throws<ArgumentException>(() => new DetallePedido(Cafe, 1, "SJO", "", EstadoReserva.ACEPTADA));

        var detalle = new DetallePedido(Cafe, 1, "sjo");
        Assert.Equal("SJO", detalle.SedeProveedora);
        detalle.RegistrarReserva("R1");
        detalle.CambiarEstadoReserva(EstadoReserva.RECHAZADA);
        Assert.Throws<InvalidOperationException>(() => detalle.CambiarEstadoReserva(EstadoReserva.ACEPTADA));
        Assert.Throws<InvalidOperationException>(() => detalle.RegistrarReserva("R2"));
    }

    [Fact]
    public void Venta_Validaciones()
    {
        Assert.Throws<ArgumentException>(() => new Venta(" ", "SJO-1", "", Momento, "SJO"));
        Assert.Throws<ArgumentException>(() => new Venta("V1", " ", "", Momento, "SJO"));
        Assert.Throws<ArgumentException>(() => new Venta("V1", "SJO-1", "", Momento, " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Venta("V1", "SJO-1", "", default, "SJO"));
        Assert.Throws<ArgumentNullException>(() => VentaDeEjemplo().AgregarDetalle(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DetalleVenta("P001", 0, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DetalleVenta("P001", 1, 0));
        Assert.Throws<ArgumentException>(() => new DetalleVenta(" ", 1, 100));
    }
}
