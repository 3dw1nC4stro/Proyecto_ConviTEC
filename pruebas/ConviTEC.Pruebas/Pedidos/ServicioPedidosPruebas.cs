using System;
using System.IO;
using System.Threading.Tasks;
using Api.Mensajeria;
using Api.Servicios;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;
using ConviTEC.Pruebas.Integracion;
using ConviTEC.Pruebas.Persistencia;
using ConviTEC.Rutas;
using Nucleo;
using Persistencia;
using Xunit;

namespace ConviTEC.Pruebas.Pedidos;
public class ServicioPedidosPruebas : ConCarpetaTemporal
{
    private static readonly DateTime Momento = new DateTime(2026, 11, 26, 10, 0, 0, DateTimeKind.Utc);
    private static readonly RelojSimulado Reloj = new RelojSimulado(Momento);

    private static void Silencio(string nivel, string? texto)
    {
    }

    // ======================== INFRAESTRUCTURA DE PRUEBA ========================

    private static MotorRutas GrafoLocal()
    {
        var rutas = new ListaArreglo<Ruta>();
        ValidacionRuta.Agregar(rutas, "T1", "SJO", "Heredia", 10);
        return new MotorRutas(GrafoMatriz.DesdeRutas(rutas), new[] { "SJO" });
    }
    private static MotorRutas GrafoTresSedes()
    {
        var rutas = new ListaArreglo<Ruta>();
        ValidacionRuta.Agregar(rutas, "T1", "SJO", "Heredia", 10);
        ValidacionRuta.Agregar(rutas, "T2", "ALA", "Heredia", 12);
        ValidacionRuta.Agregar(rutas, "T3", "LIM", "Heredia", 40);
        ValidacionRuta.Agregar(rutas, "T4", "SJO", "ALA", 20);
        ValidacionRuta.Agregar(rutas, "T5", "ALA", "LIM", 30);
        return new MotorRutas(GrafoMatriz.DesdeRutas(rutas), new[] { "SJO", "ALA", "LIM" });
    }

    private static async Task<SedePrueba> SedeLocalAsync(RedDeSedes red, int unidades)
    {
        return await red.AgregarSedeConPedidosAsync("SJO", RedDeSedes.Semilla("SJO", ("P001", unidades)), GrafoLocal);
    }
    private static async Task<(RedDeSedes Red, SedePrueba Sjo, SedePrueba Ala, SedePrueba Lim)> TresSedesAsync(
        int enSjo, int enAla, int enLim)
    {
        var red = new RedDeSedes();
        SedePrueba sjo = await red.AgregarSedeConPedidosAsync("SJO", RedDeSedes.Semilla("SJO", ("P001", enSjo)), GrafoTresSedes);
        SedePrueba ala = await red.AgregarSedeConPedidosAsync("ALA", RedDeSedes.Semilla("ALA", ("P001", enAla)), GrafoTresSedes);
        SedePrueba lim = await red.AgregarSedeConPedidosAsync("LIM", RedDeSedes.Semilla("LIM", ("P001", enLim)), GrafoTresSedes);

        sjo.Inventario.AnunciarInventario();
        ala.Inventario.AnunciarInventario();
        lim.Inventario.AnunciarInventario();
        await red.EntregarTodoAsync();
        return (red, sjo, ala, lim);
    }

    private sealed class AlmacenQueFalla : IAlmacenPedidos
    {
        public string DirectorioDatos => "falla";

        public Pedido[] CargarPedidos() => Array.Empty<Pedido>();

        public void GuardarPedidos(Pedido[] pedidos) =>
            throw new ErrorEscrituraException("pedidos.json", "disco lleno");

        public Venta[] CargarVentas() => Array.Empty<Venta>();

        public void GuardarVentas(Venta[] ventas) =>
            throw new ErrorEscrituraException("ventas.json", "disco lleno");
    }

    // ======================== REGISTRAR: VALIDACIÓN ========================

    [Fact]
    public async Task CaminoFelizLocal_ReservaDescuentaYEntregaGeneraUnaSolaVenta()
    {
        var red = new RedDeSedes();
        SedePrueba sjo = await SedeLocalAsync(red, 10);

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 3);

        Assert.Null(rechazo);
        Assert.NotNull(pedido);
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, pedido!.Estado);
        Assert.Equal(7, sjo.Disponible("P001"));

        (Venta? venta, string? error) = sjo.Pedidos.Entregar(pedido.Id, "SAL-01");

        Assert.Null(error);
        Assert.NotNull(venta);
        Assert.Equal("V-" + pedido.Id, venta!.Id);
        Assert.Equal(3, venta.UnidadesVendidas());
        Assert.Single(sjo.Pedidos.ListarVentas());

        (Venta? repetida, string? errorRepetido) = sjo.Pedidos.Entregar(pedido.Id, "SAL-01");

        Assert.Null(repetida);
        Assert.NotNull(errorRepetido);
        Assert.Single(sjo.Pedidos.ListarVentas());
    }

    [Fact]
    public async Task Multisede_TresSedes_ReparteConfirmaConAcuseYDescuentaEnCadaUna()
    {
        (RedDeSedes red, SedePrueba sjo, SedePrueba ala, SedePrueba lim) = await TresSedesAsync(2, 5, 5);

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 10);

        Assert.Null(rechazo);
        Assert.NotNull(pedido);
        Assert.Equal(3, pedido!.Detalles.Length);
        Assert.Equal(0, sjo.Disponible("P001")); // lo local se reservó de inmediato

        await red.EntregarTodoAsync();

        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, pedido.Estado);
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            Assert.Equal(EstadoReserva.CONFIRMADA, pedido.Detalles[i].EstadoReserva);
        }

        Assert.Equal(0, ala.Disponible("P001"));
        Assert.Equal(2, lim.Disponible("P001"));

        (Venta? venta, string? error) = sjo.Pedidos.Entregar(pedido.Id, "SAL-02");

        Assert.Null(error);
        Assert.NotNull(venta);
        Assert.Equal(10, venta!.UnidadesVendidas());
    }

    [Fact]
    public async Task RutaInvalida_NoReservaNiGuardaNada()
    {
        (_, SedePrueba sjo, _, _) = await TresSedesAsync(10, 5, 5);

        (Pedido? inexistente, string? motivoInexistente) = sjo.Pedidos!.RegistrarPedido("Ahogados", "P001", 1);
        Assert.Null(inexistente);
        Assert.NotNull(motivoInexistente);
        Assert.Contains("no existe", motivoInexistente, StringComparison.OrdinalIgnoreCase);

        (Pedido? enSede, string? motivoSede) = sjo.Pedidos.RegistrarPedido("ALA", "P001", 1);
        Assert.Null(enSede);
        Assert.Contains("es una sede", motivoSede, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(0, sjo.Pedidos.Pedidos.Cantidad);
        Assert.Equal(10, sjo.Disponible("P001"));
        Assert.Equal(0, sjo.Inventario.Local.CantidadReservasActivas);
    }

    [Fact]
    public async Task StockInsuficiente_RechazaSinReservarNada()
    {
        var red = new RedDeSedes();
        SedePrueba sjo = await SedeLocalAsync(red, 2);

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 5);

        Assert.Null(pedido);
        Assert.Contains("insuficiente", rechazo, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, sjo.Pedidos.Pedidos.Cantidad);
        Assert.Equal(2, sjo.Disponible("P001"));
    }

    [Fact]
    public async Task MismoProductoRepetido_NoSobreasigna()
    {
        var red = new RedDeSedes();
        SedePrueba sjo = await SedeLocalAsync(red, 10);

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", new[]
        {
            new LineaPedido("P001", 3),
            new LineaPedido("P001", 3)
        });

        Assert.Null(rechazo);
        Assert.NotNull(pedido);
        Assert.Equal(4, sjo.Disponible("P001"));

        (Pedido? excedido, string? motivo) = sjo.Pedidos.RegistrarPedido("Heredia", new[]
        {
            new LineaPedido("P001", 3),
            new LineaPedido("P001", 3)
        });

        Assert.Null(excedido);
        Assert.NotNull(motivo);
        Assert.Equal(4, sjo.Disponible("P001"));
    }

    [Fact]
    public async Task SedeRemotaRechaza_LaSegundaPasadaCubreConOtra()
    {
        (RedDeSedes red, SedePrueba sjo, SedePrueba ala, _) = await TresSedesAsync(0, 3, 3);

        // ALA ya se quedó sin stock real, pero su existencia global (3) sigue como la ve SJO: va a rechazar.
        Assert.True(ala.Inventario.Local.Reservar(
            new Reserva("BLOQUEO", "OTRO", "SJO", "P001", 3, red.Reloj.AhoraUtc)));

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 3);

        Assert.Null(rechazo);
        Assert.NotNull(pedido);
        await red.EntregarTodoAsync();

        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, pedido!.Estado);
        Assert.Equal(1, pedido.Detalles.Length);
        Assert.Equal("LIM", pedido.Detalles[0].SedeProveedora);
    }

    [Fact]
    public async Task SedeRemotaRechazaSinAlternativa_CancelaTodoYLiberaLoDemas()
    {
        (RedDeSedes red, SedePrueba sjo, SedePrueba ala, _) = await TresSedesAsync(1, 3, 0);
        Assert.True(ala.Inventario.Local.Reservar(
            new Reserva("BLOQUEO", "OTRO", "SJO", "P001", 3, red.Reloj.AhoraUtc)));

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 4);
        Assert.NotNull(pedido);

        await red.EntregarTodoAsync(); // el rechazo de ALA llega por mensaje y cancela la ronda

        Assert.Equal(0, sjo.Pedidos.Pedidos.Cantidad);
        Assert.Null(rechazo); // el registro salió bien; la cancelación llega con el rechazo remoto

        RechazoPedido[] rechazos = sjo.Pedidos.ListarRechazos();
        Assert.True(rechazos.Length >= 1);
        Assert.Contains("Rechazo de ALA", rechazos[rechazos.Length - 1].Motivo, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, sjo.Pedidos.Pedidos.Cantidad);
        Assert.Equal(1, sjo.Disponible("P001")); // la reserva local se liberó
    }

    [Fact]
    public async Task Timeout_CancelaYLiberaLaReservaLocal()
    {
        (RedDeSedes red, SedePrueba sjo, SedePrueba ala, _) = await TresSedesAsync(1, 5, 0);

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 4);
        Assert.Null(rechazo);
        Assert.NotNull(pedido);
        Assert.Equal(0, sjo.Disponible("P001"));

        string idReservaRemota = string.Empty;
        for (int i = 0; i < pedido!.Detalles.Length; i++)
        {
            if (pedido.Detalles[i].SedeProveedora == "ALA")
            {
                idReservaRemota = pedido.Detalles[i].IdReserva;
            }
        }

        sjo.Pedidos.AlVencerReserva(new ReservaPendiente(
            idReservaRemota, pedido.Id, "ALA", Momento, Momento.AddSeconds(30), 3));

        Assert.Equal(0, sjo.Pedidos.Pedidos.Cantidad);
        Assert.Equal(1, sjo.Disponible("P001"));

        // El plazo no toca el stock de ALA: lo devuelve el mensaje de liberación cuando se entrega.
        await red.EntregarTodoAsync();
        Assert.Equal(5, ala.Disponible("P001"));
    }

    [Fact]
    public async Task AceptacionTardiaSobrePedidoCancelado_SeLiberaSinRomper()
    {
        (RedDeSedes red, SedePrueba sjo, SedePrueba ala, _) = await TresSedesAsync(1, 5, 0);

        (Pedido? pedido, _) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 4);
        Assert.True(sjo.Pedidos.Cancelar(pedido!.Id, "Prueba de cancelación."));

        await red.EntregarTodoAsync(); // llega la respuesta de ALA cuando el pedido ya no existe

        Assert.Equal(5, ala.Disponible("P001"));
        Assert.Equal(1, sjo.Disponible("P001"));
    }

    [Fact]
    public async Task FalloDeDiscoAlRegistrar_DescartaSinPublicar()
    {
        var red = new RedDeSedes();
        SedePrueba sjo = await red.AgregarSedeConPedidosAsync(
            "SJO", RedDeSedes.Semilla("SJO", ("P001", 10)), GrafoLocal, new AlmacenQueFalla());

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 2);

        Assert.Null(pedido);
        Assert.Contains("No se pudo guardar", rechazo, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, sjo.Pedidos.Pedidos.Cantidad);
        Assert.Equal(10, sjo.Disponible("P001"));
        Assert.Equal(0, red.Pendientes);
    }

    [Fact]
    public async Task AcuseConFallidas_MarcaConflictoYBloqueaLaEntrega()
    {
        (RedDeSedes red, SedePrueba sjo, _, _) = await TresSedesAsync(1, 5, 0);

        (Pedido? pedido, _) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 4);
        await red.EntregarTodoAsync();
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, pedido!.Estado);

        string idRemota = string.Empty;
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            if (pedido.Detalles[i].SedeProveedora == "ALA")
            {
                idRemota = pedido.Detalles[i].IdReserva;
            }
        }

        sjo.Pedidos.AlRecibirAcuse(new AcuseConfirmacion
        {
            SedeOrigen = "ALA",
            IdPedido = pedido.Id,
            IdsAplicadas = Array.Empty<string>(),
            IdsFallidas = new[] { idRemota },
            Motivo = "La reserva expiró antes de confirmar."
        });

        Assert.True(pedido.EnConflicto);

        (Venta? venta, string? error) = sjo.Pedidos.Entregar(pedido.Id, "SAL-09");
        Assert.Null(venta);
        Assert.Contains("conflicto", error, StringComparison.OrdinalIgnoreCase);
    }

    // ======================== RECUPERACIÓN AL INICIAR (C3) ========================

    private ServicioPedidos CrearServicio(string sede, IAlmacenPedidos almacen)
    {
        var inventario = new ServicioInventario(sede, new AlmacenInventarioMemoria(), () => null, Reloj, 60, Silencio);
        var asignador = new AsignadorSedes(
            sede,
            codigo => inventario.Global.SedesConStock(codigo),
            codigo => inventario.Catalogo.Buscar(codigo),
            codigo => inventario.Local.Buscar(codigo)?.Disponible() ?? -1);

        return new ServicioPedidos(sede, () => null, asignador, inventario, almacen, () => null, Reloj, Silencio);
    }

    private AlmacenPedidosJson Almacen() =>
        new AlmacenPedidosJson(Carpeta, new SerializadorJson(new MapaTiposJson()));

    private static Pedido PedidoGuardado(string id, EstadoPedido estado, EstadoReserva estadoReserva)
    {
        var producto = new Producto("P001", "Café molido 250 g", string.Empty, "Bebidas", 2850);
        var pedido = new Pedido(id, "SJO", "Heredia", Momento, estado);
        pedido.AsignarSalida("SAL-01");
        pedido.AgregarDetalle(new DetallePedido(producto, 2, "SJO", id + "-R1", estadoReserva));
        return pedido;
    }

    [Fact]
    public void PedidosCorruptoConVentasSanas_LasVentasSeConservan()
    {
        AlmacenPedidosJson almacen = Almacen();
        var venta = new Venta("V-SJO-000001", "SJO-000001", "SAL-01", Momento, "SJO");
        venta.AgregarDetalle(new DetalleVenta("P001", 2, 2850));
        almacen.GuardarVentas(new[] { venta });
        File.WriteAllText(Path.Combine(Carpeta, AlmacenPedidosJson.ArchivoPedidos), "{{{ roto");

        ServicioPedidos servicio = CrearServicio("SJO", almacen);
        servicio.RecuperarAlIniciar();

        Assert.Single(servicio.ListarVentas());
        Assert.Equal("V-SJO-000001", servicio.ListarVentas()[0].Id);
    }

    [Fact]
    public void PedidoEntregadoSinVenta_SeRecreaYQuedaEnDisco()
    {
        AlmacenPedidosJson almacen = Almacen();
        almacen.GuardarPedidos(new[] { PedidoGuardado("SJO-000003", EstadoPedido.ENTREGADO, EstadoReserva.CONFIRMADA) });

        ServicioPedidos servicio = CrearServicio("SJO", almacen);
        servicio.RecuperarAlIniciar();

        Assert.Single(servicio.ListarVentas());
        Assert.Single(almacen.CargarVentas());
    }

    [Fact]
    public void CaidaDuranteLaConfirmacion_QuedaEnConflictoYNoSeCancela()
    {
        AlmacenPedidosJson almacen = Almacen();
        almacen.GuardarPedidos(new[] { PedidoGuardado("SJO-000004", EstadoPedido.PENDIENTE_ENTREGA, EstadoReserva.ACEPTADA) });

        ServicioPedidos servicio = CrearServicio("SJO", almacen);
        servicio.RecuperarAlIniciar();

        Pedido[] pendientes = servicio.ListarPendientes();
        Assert.Single(pendientes);
        Assert.True(pendientes[0].EnConflicto);
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, pendientes[0].Estado);
    }

    [Fact]
    public void EstadoFueraDeRango_NoDejaElGestorAMedias()
    {
        AlmacenPedidosJson almacen = Almacen();
        string ruta = Path.Combine(Carpeta, AlmacenPedidosJson.ArchivoPedidos);
        File.WriteAllText(ruta,
            "[{\"id\":\"SJO-000005\",\"sedeOrigen\":\"SJO\",\"destino\":\"Heredia\",\"estado\":99," +
            "\"fechaCreacion\":\"2026-11-26T10:00:00Z\",\"detalles\":[]}]");

        ServicioPedidos servicio = CrearServicio("SJO", almacen);
        servicio.RecuperarAlIniciar();

        Assert.Equal(0, servicio.Pedidos.Cantidad);
    }

    // ======================== HALLAZGOS H1, H2 y H3 ========================

    [Fact]
    public async Task RechazoLocalAMitadDelPedido_LasLineasSiguientesIgualSeReservan()
    {
        var red = new RedDeSedes();

        // El asignador MIENTE sobre la sede local: dice que hay 3 de P004 cuando en realidad hay 0.
        Func<string, int> mentira = codigo =>
            string.Equals(codigo, "P001", StringComparison.Ordinal) ? 10 :
            string.Equals(codigo, "P004", StringComparison.Ordinal) ? 3 : 0;

        SedePrueba sjo = await red.AgregarSedeConPedidosAsync(
            "SJO", RedDeSedes.Semilla("SJO", ("P001", 10), ("P004", 0)), GrafoTresSedes,
            disponibleLocal: mentira);
        SedePrueba ala = await red.AgregarSedeConPedidosAsync(
            "ALA", RedDeSedes.Semilla("ALA", ("P004", 5), ("P008", 5)), GrafoTresSedes);

        sjo.Inventario.AnunciarInventario();
        ala.Inventario.AnunciarInventario();
        await red.EntregarTodoAsync();

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", new[]
        {
            new LineaPedido("P001", 2),
            new LineaPedido("P004", 3),
            new LineaPedido("P008", 2)
        });

        Assert.Null(rechazo);
        Assert.NotNull(pedido);
        Assert.Equal(3, pedido!.Detalles.Length);
        Assert.Equal("ALA", pedido.Detalles[1].SedeProveedora); // P004 se reasignó

        await red.EntregarTodoAsync();

        // H1: la tercera línea (P008) también se reservó y confirmó, así que el pedido no queda colgado.
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, pedido.Estado);
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            Assert.Equal(EstadoReserva.CONFIRMADA, pedido.Detalles[i].EstadoReserva);
        }

        (Venta? venta, string? error) = sjo.Pedidos.Entregar(pedido.Id, "SAL-10");
        Assert.Null(error);
        Assert.NotNull(venta);
    }

    [Fact]
    public async Task ReservaLocalInactivaAntesDeConfirmar_NoSaleNingunaConfirmacion()
    {
        (RedDeSedes red, SedePrueba sjo, SedePrueba ala, _) = await TresSedesAsync(2, 5, 0);

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 5);
        Assert.Null(rechazo);
        Assert.NotNull(pedido);

        string idLocal = string.Empty;
        for (int i = 0; i < pedido!.Detalles.Length; i++)
        {
            if (pedido.Detalles[i].SedeProveedora == "SJO")
            {
                idLocal = pedido.Detalles[i].IdReserva;
            }
        }

        // La reserva local se cae antes de que llegue la respuesta de ALA (M1).
        Assert.True(sjo.Inventario.Local.LiberarReserva(idLocal));

        await red.EntregarTodoAsync();

        Assert.Equal(0, sjo.Pedidos.Pedidos.Cantidad); // se canceló sin confirmar a nadie
        Assert.Equal(5, ala.Disponible("P001"));       // y ALA recuperó lo suyo
        Assert.Empty(sjo.Pedidos.ListarVentas());
    }

    [Fact]
    public async Task EntregarConAcusePendiente_SeRechaza()
    {
        (_, SedePrueba sjo, _, _) = await TresSedesAsync(10, 0, 0);

        var producto = new Producto("P004", "Pan cuadrado", string.Empty, "Panadería", 1350);
        var pedido = new Pedido("SJO-000900", "SJO", "Heredia", Momento);
        pedido.AgregarDetalle(new DetallePedido(producto, 2, "ALA", "SJO-000900-R1", EstadoReserva.ACEPTADA));

        sjo.Pedidos!.Pedidos.AgregarEnEspera(pedido);
        Assert.True(sjo.Pedidos.Pedidos.Aceptar(pedido.Id));

        (Venta? venta, string? error) = sjo.Pedidos.Entregar(pedido.Id, "SAL-77");

        Assert.Null(venta);
        Assert.Contains("espera la confirmación", error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(sjo.Pedidos.ListarVentas());
    }

    [Fact]
    public async Task RespuestaAceptadaRepetidaSobrePedidoConfirmado_NoTocaNada()
    {
        (RedDeSedes red, SedePrueba sjo, SedePrueba ala, _) = await TresSedesAsync(1, 5, 0);

        (Pedido? pedido, _) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 4);
        await red.EntregarTodoAsync();
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, pedido!.Estado);

        string idRemota = string.Empty;
        int indiceRemoto = -1;
        for (int i = 0; i < pedido.Detalles.Length; i++)
        {
            if (pedido.Detalles[i].SedeProveedora == "ALA")
            {
                idRemota = pedido.Detalles[i].IdReserva;
                indiceRemoto = i;
            }
        }
        Assert.Equal(EstadoReserva.CONFIRMADA, pedido.Detalles[indiceRemoto].EstadoReserva);

        int antes = ala.Disponible("P001");
        Assert.True(sjo.Pedidos.AlResponderReserva(new RespuestaReserva
        {
            SedeOrigen = "ALA",
            SedeDestino = "SJO",
            IdPedido = pedido.Id,
            IdReserva = idRemota,
            Aceptada = true,
            Motivo = string.Empty
        }));

        await red.EntregarTodoAsync();

        Assert.Equal(EstadoReserva.CONFIRMADA, pedido.Detalles[indiceRemoto].EstadoReserva);
        Assert.Equal(antes, ala.Disponible("P001"));
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, pedido.Estado);
    }
}
