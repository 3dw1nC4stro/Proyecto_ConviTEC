using System;
using System.IO;
using System.Threading.Tasks;
using Api.Configuracion;
using Api.Salidas;
using Api.Servicios;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;
using ConviTEC.Pruebas.Persistencia;
using ConviTEC.Rutas;
using Nucleo;
using Persistencia;
using Xunit;

namespace ConviTEC.Pruebas.Integracion;

/// <summary>
/// Flujo completo de la fase 2 entre las partes B y C, unidas por ConexionPedidosSalidas:
/// pedido → reservas → confirmación → salida (11:00/15:00) → entrega → venta → recorrido.
/// </summary>
public class FlujoPedidoSalidaVentaPruebas : ConCarpetaTemporal
{
    // Grafo pequeño: SJO -10- Heredia -12- ALA, y SJO -20- ALA. Las sedes no reciben entregas.
    private static MotorRutas Grafo()
    {
        var rutas = new ListaArreglo<Ruta>();
        ValidacionRuta.Agregar(rutas, "T1", "SJO", "Heredia", 10);
        ValidacionRuta.Agregar(rutas, "T2", "ALA", "Heredia", 12);
        ValidacionRuta.Agregar(rutas, "T3", "SJO", "ALA", 20);
        ValidacionRuta.Agregar(rutas, "T4", "Heredia", "Barva", 8);
        return new MotorRutas(GrafoMatriz.DesdeRutas(rutas), new[] { "SJO", "ALA" });
    }

    private static RelojSimulado RelojCostaRica(int hora, int minuto)
    {
        TimeZoneInfo zona = ZonaCostaRica.Obtener();
        DateTime local = new DateTime(2026, 11, 27, hora, minuto, 0, DateTimeKind.Unspecified);
        return new RelojSimulado(TimeZoneInfo.ConvertTimeToUtc(local, zona), zona);
    }

    private GestorSalidas Salidas(RelojSimulado reloj, string archivo = "salidas.json")
    {
        var configuracion = new ConfiguracionSede
        {
            Codigo = "SJO",
            Nombre = "San José",
            VerticeGrafo = "SJO",
            HoraSalidaManana = 11,
            HoraSalidaTarde = 15,
            MinutoSalida = 0
        };
        var repositorio = new RepositorioJson<EstadoSalidas>(
            Path.Combine(Carpeta, archivo), new SerializadorJson(new MapaTiposJson()), e => e.Id, "salidas");
        return new GestorSalidas(Grafo(), configuracion, reloj, repositorio);
    }

    private static async Task<(RedDeSedes Red, SedePrueba Sjo, SedePrueba Ala)> DosSedesAsync(int enSjo, int enAla)
    {
        var red = new RedDeSedes();
        SedePrueba sjo = await red.AgregarSedeConPedidosAsync("SJO", RedDeSedes.Semilla("SJO", ("P001", enSjo), ("P004", 10)), Grafo);
        SedePrueba ala = await red.AgregarSedeConPedidosAsync("ALA", RedDeSedes.Semilla("ALA", ("P001", enAla)), Grafo);
        sjo.Inventario.AnunciarInventario();
        ala.Inventario.AnunciarInventario();
        await red.EntregarTodoAsync();
        return (red, sjo, ala);
    }

    private static void Silencio(string nivel, string? texto)
    {
    }

    // ===================================================================================

    [Fact]
    public async Task PedidoConfirmadoEntreDosSedes_LlegaALaSalida_SeEntregaYGeneraVentaYRecorrido()
    {
        (RedDeSedes red, SedePrueba sjo, SedePrueba ala) = await DosSedesAsync(enSjo: 2, enAla: 5);
        GestorSalidas salidas = Salidas(RelojCostaRica(10, 0));
        ConexionPedidosSalidas.Conectar(sjo.Pedidos!, salidas, Silencio);

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 6);
        Assert.Null(rechazo);
        await red.EntregarTodoAsync(); // reserva en ALA → aceptada → confirmación → acuse

        // Confirmado: está en la salida de las 11:00 con su monto (DEC-13, DEC-23).
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, pedido!.Estado);
        Salida salida = Assert.Single(salidas.ObtenerSalidas(), s => s.Pedidos.Length == 1);
        Assert.Equal(11, salida.FechaHoraProgramada.Hour);
        Assert.Equal(pedido.Id, salida.Pedidos[0].IdPedido);
        Assert.Equal((decimal)pedido.CalcularTotal(), salida.Pedidos[0].MontoTotal);
        Assert.Equal(salida.Id, pedido.IdSalida);
        Assert.Equal(1, ala.Disponible("P001")); // SJO puso 2 y ALA 4 de sus 5 (DEC-05, DEC-06)

        // Salida de las 11:00: una parada en Heredia, a 10 min.
        salidas.FijarHoraSimulada(new DateTime(2026, 11, 27, 11, 0, 0));
        salidas.IniciarSalida(salida.Id);
        RespuestaSiguienteEntrega paso = salidas.SiguienteEntrega(salida.Id);

        Assert.True(paso.HayEntrega);
        Assert.True(paso.SalidaCompletada);
        Assert.Empty(paso.PedidosNoEntregados);

        // La entrega pasó el pedido a ENTREGADO y registró UNA venta (DEC-07, DEC-15).
        Assert.Equal(EstadoPedido.ENTREGADO, pedido.Estado);
        Venta venta = Assert.Single(sjo.Pedidos.ListarVentas());
        Assert.Equal(pedido.Id, venta.IdPedido);
        Assert.Equal(salida.Id, venta.IdSalida);
        Assert.Equal(6, venta.UnidadesVendidas());
        // Hora de la venta = salida (11:00) + 10 min de recorrido, en hora simulada (DEC-24).
        DateTime ventaLocal = TimeZoneInfo.ConvertTimeFromUtc(venta.Fecha, ZonaCostaRica.Obtener());
        Assert.Equal(new DateTime(2026, 11, 27, 11, 10, 0), ventaLocal);

        // El recorrido quedó registrado para el rendimiento (DEC-29).
        RegistroRecorrido recorrido = Assert.Single(salidas.ObtenerRecorridos());
        Assert.Equal(10, recorrido.TiempoTotalMin);
        Assert.Equal((decimal)venta.MontoTotal, recorrido.MontoTotal);
        Assert.Equal(recorrido.Id, salidas.ObtenerPeorRecorrido()!.Id);
    }

    [Fact]
    public async Task DosPedidosAlMismoDestino_SeEntreganEnUnaSolaParadaYCadaUnoTieneSuVenta()
    {
        (RedDeSedes red, SedePrueba sjo, _) = await DosSedesAsync(enSjo: 10, enAla: 0);
        GestorSalidas salidas = Salidas(RelojCostaRica(9, 0));
        ConexionPedidosSalidas.Conectar(sjo.Pedidos!, salidas, Silencio);

        (Pedido? p1, _) = sjo.Pedidos!.RegistrarPedido("Barva", "P001", 2);
        (Pedido? p2, _) = sjo.Pedidos.RegistrarPedido("Barva", new[] { new LineaPedido("P001", 1), new LineaPedido("P004", 3) });
        (Pedido? p3, _) = sjo.Pedidos.RegistrarPedido("Heredia", "P004", 1);
        await red.EntregarTodoAsync();

        Salida salida = Assert.Single(salidas.ObtenerSalidas(), s => s.Pedidos.Length > 0);
        Assert.Equal(3, salida.Pedidos.Length);

        salidas.FijarHoraSimulada(new DateTime(2026, 11, 27, 11, 0, 0));
        Salida final = salidas.CompletarRecorrido(salida.Id);

        // Heredia (10 min) y luego Barva (8 min): 18 min, sin regreso (DEC-26).
        Assert.Equal(18, final.TiempoTotalMin);
        Assert.Equal(2, final.Paradas.Length);
        Assert.Equal(EstadoPedido.ENTREGADO, p1!.Estado);
        Assert.Equal(EstadoPedido.ENTREGADO, p2!.Estado);
        Assert.Equal(EstadoPedido.ENTREGADO, p3!.Estado);
        Assert.Equal(3, sjo.Pedidos.ListarVentas().Length);

        double total = p1.CalcularTotal() + p2.CalcularTotal() + p3.CalcularTotal();
        Assert.Equal(Math.Round((decimal)total, 2), Assert.Single(salidas.ObtenerRecorridos()).MontoTotal);
    }

    [Fact]
    public async Task PedidoQueLaSedeNoReconoce_QuedaNoEntregadoConMotivoYSinVentaNiRecorrido()
    {
        (_, SedePrueba sjo, _) = await DosSedesAsync(enSjo: 5, enAla: 0);
        GestorSalidas salidas = Salidas(RelojCostaRica(9, 0));
        ConexionPedidosSalidas.Conectar(sjo.Pedidos!, salidas, Silencio);

        // Un pedido que llega a la salida sin existir en ServicioPedidos (dato inconsistente).
        Salida salida = salidas.RegistrarPedidoConfirmado(new PedidoConfirmadoParaSalida
        {
            IdPedido = "SJO-FANTASMA",
            Destino = "Heredia",
            MontoTotal = 1000
        });

        salidas.FijarHoraSimulada(new DateTime(2026, 11, 27, 11, 0, 0));
        salidas.IniciarSalida(salida.Id);
        RespuestaSiguienteEntrega paso = salidas.SiguienteEntrega(salida.Id);

        Assert.True(paso.HayEntrega); // el vehículo sí llegó
        Assert.Single(paso.PedidosNoEntregados);
        Assert.Contains("SJO-FANTASMA", paso.PedidosNoEntregados[0]);

        PedidoSalida enSalida = Assert.Single(salidas.ObtenerPedidos());
        Assert.Equal(EstadoPedidoSalida.NoEntregado, enSalida.Estado);
        Assert.Contains("no existe", enSalida.Motivo, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(sjo.Pedidos!.ListarVentas());
        Assert.Empty(salidas.ObtenerRecorridos()); // sin ventas no hay rendimiento que medir
    }

    [Fact]
    public async Task AlArrancar_SincronizarAsignaPedidosSinSalidaYCompletaEntregasSinVenta()
    {
        (RedDeSedes red, SedePrueba sjo, _) = await DosSedesAsync(enSjo: 10, enAla: 0);

        // 1) La sede "se cerró" justo después de confirmar: el pedido no llegó a salidas.json.
        (Pedido? sinSalida, _) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 1);
        await red.EntregarTodoAsync();
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, sinSalida!.Estado);

        // 2) Otro pedido que la salida entregó, pero cuya venta no alcanzó a registrarse.
        GestorSalidas salidas = Salidas(RelojCostaRica(9, 0));
        (Pedido? sinVenta, _) = sjo.Pedidos.RegistrarPedido("Barva", "P001", 2);
        await red.EntregarTodoAsync();
        Salida salida = salidas.RegistrarPedidoConfirmado(ConexionPedidosSalidas.ParaSalida(sinVenta!));
        salidas.FijarHoraSimulada(new DateTime(2026, 11, 27, 11, 0, 0));
        salidas.CompletarRecorrido(salida.Id); // sin conexión: B la da por entregada, C no se enteró
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, sinVenta!.Estado);

        // Al arrancar se conectan y se sincronizan.
        ConexionPedidosSalidas conexion = ConexionPedidosSalidas.Conectar(sjo.Pedidos, salidas, Silencio);
        conexion.Sincronizar();

        Assert.NotNull(BuscarEnSalidas(salidas, sinSalida.Id));
        Assert.Equal(EstadoPedido.PENDIENTE_ENTREGA, sinSalida.Estado);
        Assert.Equal(EstadoPedido.ENTREGADO, sinVenta.Estado);
        Assert.Single(sjo.Pedidos.ListarVentas());

        // Repetir la sincronización no duplica nada.
        conexion.Sincronizar();
        Assert.Single(sjo.Pedidos.ListarVentas());
        Assert.Equal(2, salidas.ObtenerPedidos().Length);
    }

    [Fact]
    public async Task LasSalidasSobrevivenAlReinicioYLaEntregaSiguenGenerandoLaVenta()
    {
        (RedDeSedes red, SedePrueba sjo, _) = await DosSedesAsync(enSjo: 5, enAla: 0);
        ConexionPedidosSalidas.Conectar(sjo.Pedidos!, Salidas(RelojCostaRica(12, 0)), Silencio);

        (Pedido? pedido, _) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 1);
        await red.EntregarTodoAsync();

        // "Reinicio" de las salidas: nueva instancia leyendo el mismo salidas.json.
        GestorSalidas recargado = Salidas(RelojCostaRica(12, 0));
        ConexionPedidosSalidas.Conectar(sjo.Pedidos, recargado, Silencio);
        PedidoSalida enSalida = Assert.Single(recargado.ObtenerPedidos());
        Assert.Equal(pedido!.Id, enSalida.IdPedido);
        Assert.Equal(enSalida.IdSalida, pedido.IdSalida);

        // Confirmado a las 12:00 → salida de las 15:00 (DEC-23). Tras releer el JSON la hora sigue siendo
        // local (15:00, sin zona): si quedara marcada como UTC, el navegador la mostraría a las 9:00.
        Salida programada = Assert.Single(recargado.ObtenerSalidas(), s => s.Id == enSalida.IdSalida);
        Assert.Equal(15, programada.FechaHoraProgramada.Hour);
        Assert.Equal(DateTimeKind.Unspecified, programada.FechaHoraProgramada.Kind);
        recargado.FijarHoraSimulada(new DateTime(2026, 11, 27, 15, 0, 0));
        recargado.CompletarRecorrido(enSalida.IdSalida);
        Assert.Equal(EstadoPedido.ENTREGADO, pedido.Estado);
        Assert.Single(sjo.Pedidos.ListarVentas());
    }

    [Fact]
    public async Task ElOrigenDeLaRutaEsElVerticeDeLaSedeNoSuCodigo()
    {
        // En la configuración real la sede SJO está en el vértice "San José": antes el pedido se
        // validaba desde "SJO" y TODOS los pedidos se rechazaban con "la sede de origen no existe".
        var rutas = new ListaArreglo<Ruta>();
        ValidacionRuta.Agregar(rutas, "R07", "San José (Sede)", "Heredia", 20);
        var motor = new MotorRutas(GrafoMatriz.DesdeRutas(rutas), new[] { "San José" });

        var red = new RedDeSedes();
        SedePrueba sjo = await red.AgregarSedeConPedidosAsync(
            "SJO", RedDeSedes.Semilla("SJO", ("P001", 5)), () => motor, verticeGrafo: "San José");

        (Pedido? pedido, string? rechazo) = sjo.Pedidos!.RegistrarPedido("Heredia", "P001", 1);
        Assert.Null(rechazo);
        Assert.NotNull(pedido);

        (Pedido? enSede, string? motivo) = sjo.Pedidos.RegistrarPedido("San José", "P001", 1);
        Assert.Null(enSede);
        Assert.Contains("es una sede", motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Estadisticas_DespuesDeEntregar_MuestranEstrellaPeorRecorridoEHistorialAgrupado()
    {
        (RedDeSedes red, SedePrueba sjo, _) = await DosSedesAsync(enSjo: 2, enAla: 5);
        GestorSalidas salidas = Salidas(RelojCostaRica(10, 0));
        ConexionPedidosSalidas.Conectar(sjo.Pedidos!, salidas, Silencio);
        var estadisticas = new ServicioEstadisticas(
            sjo.Pedidos!, () => salidas, codigo => sjo.Inventario.Catalogo.Buscar(codigo), ZonaCostaRica.Obtener);

        // Sin ventas: todo vacío, sin errores.
        ResumenEstadisticas vacio = estadisticas.Resumen();
        Assert.Null(vacio.ProductoEstrella);
        Assert.Null(vacio.PeorRecorrido);
        Assert.Empty(estadisticas.HistorialVentas());

        // P001 se reparte entre SJO (2) y ALA (4); P004 sale de SJO.
        (Pedido? pedido, _) = sjo.Pedidos!.RegistrarPedido("Heredia",
            new[] { new LineaPedido("P001", 6), new LineaPedido("P004", 1) });
        await red.EntregarTodoAsync();
        salidas.FijarHoraSimulada(new DateTime(2026, 11, 27, 11, 0, 0));
        salidas.CompletarRecorrido(pedido!.IdSalida);

        ResumenEstadisticas resumen = estadisticas.Resumen();
        Assert.Equal(1, resumen.CantidadVentas);
        Assert.Equal(7, resumen.UnidadesVendidas);
        Assert.Equal("P001", resumen.ProductoEstrella!.Codigo);   // 6 × 2850 > 1 × 1350
        Assert.Equal("Café molido 250 g", resumen.ProductoEstrella.Nombre);
        Assert.Equal(6 * 2850, resumen.ProductoEstrella.Ingresos);

        VistaPeorRecorrido peor = resumen.PeorRecorrido!;
        Assert.Equal(10, peor.TiempoTotalMin);
        Assert.Equal(Math.Round((decimal)pedido.CalcularTotal() / 10, 2), peor.Rendimiento);
        Assert.Equal(pedido.Id, Assert.Single(peor.Pedidos).IdPedido);
        Assert.Equal("Heredia", peor.Pedidos[0].Destino);

        VistaVenta venta = Assert.Single(estadisticas.HistorialVentas());
        Assert.Equal("2026-11-27 11:10", venta.FechaLocal);
        Assert.Equal(2, venta.Lineas.Length);                       // P001 (2+4 juntas) y P004
        Assert.Equal(6, venta.Lineas[0].Cantidad);
        Assert.Equal(6 * 2850, venta.Lineas[0].Subtotal);
    }

    private static PedidoSalida? BuscarEnSalidas(GestorSalidas salidas, string idPedido)
    {
        PedidoSalida[] pedidos = salidas.ObtenerPedidos();
        for (int i = 0; i < pedidos.Length; i++)
        {
            if (pedidos[i].IdPedido == idPedido)
            {
                return pedidos[i];
            }
        }
        return null;
    }
}
