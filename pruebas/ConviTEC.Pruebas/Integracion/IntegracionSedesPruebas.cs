using System;
using System.IO;
using System.Threading.Tasks;
using Api.Mensajeria;
using Api.Servicios;
using ConviTEC.Dominio;
using Persistencia;
using Xunit;

namespace ConviTEC.Pruebas.Integracion;

/// <summary>
/// Flujos completos entre sedes: inventario de A + mensajería de C, sin RabbitMQ.
/// Es el "primer flujo de punta a punta" del hito H3.
/// </summary>
public class IntegracionSedesPruebas
{
    private static async Task<(RedDeSedes red, SedePrueba sjo, SedePrueba ala)> DosSedes()
    {
        var red = new RedDeSedes();
        SedePrueba sjo = await red.AgregarSedeAsync("SJO", RedDeSedes.Semilla("SJO", ("P001", 30), ("P004", 20), ("P008", 12)));
        SedePrueba ala = await red.AgregarSedeAsync("ALA", RedDeSedes.Semilla("ALA", ("P001", 20), ("P004", 25)));
        sjo.Inventario.AnunciarInventario();
        ala.Inventario.AnunciarInventario();
        await red.EntregarTodoAsync();
        return (red, sjo, ala);
    }

    private static SolicitudReserva Solicitud(string destino, string idReserva, string codigo, int cantidad) => new SolicitudReserva
    {
        SedeDestino = destino, IdPedido = "SJO-000001", IdReserva = idReserva, CodigoProducto = codigo, Cantidad = cantidad
    };

    [Fact]
    public async Task AlArrancar_CadaSedeVeElInventarioDeLaOtra()
    {
        var (_, sjo, ala) = await DosSedes();
        Assert.Equal(25, sjo.DisponibleEn("ALA", "P004"));
        Assert.Equal(12, ala.DisponibleEn("SJO", "P008"));
        Assert.Equal(45, sjo.Inventario.Global.ConsultarDisponibilidad("P004")!.Total());
    }

    [Fact]
    public async Task AgregarUnidades_SeSincronizaEnLaOtraSede()
    {
        var (red, sjo, ala) = await DosSedes();
        ala.Inventario.AgregarUnidades("P004", 5);
        await red.EntregarTodoAsync();
        Assert.Equal(30, sjo.DisponibleEn("ALA", "P004"));
    }

    [Fact]
    public async Task ProductoNuevo_LlegaAlCatalogoDeLaOtraSede()
    {
        var (red, sjo, ala) = await DosSedes();
        Producto nuevo = ala.Inventario.RegistrarProducto("Té frío", "Botella 500 ml", "Bebidas", 950, 8);
        await red.EntregarTodoAsync();

        Assert.Equal("ALA-P0001", nuevo.Codigo);
        Assert.True(sjo.Inventario.Catalogo.Contiene("ALA-P0001"));
        Assert.Equal(0, sjo.Disponible("ALA-P0001"));          // SJO lo conoce, pero no tiene unidades
        Assert.Equal(8, sjo.DisponibleEn("ALA", "ALA-P0001"));
    }

    [Fact]
    public async Task Reserva_Aceptada_LuegoConfirmada_DescuentaEnLaProveedora()
    {
        var (red, sjo, ala) = await DosSedes();
        sjo.Gestor.Publicar(Solicitud("ALA", "R1", "P004", 5));
        await red.EntregarTodoAsync();

        RespuestaReserva respuesta = sjo.Inventario.UltimasRespuestas()[0];
        Assert.True(respuesta.Aceptada);
        Assert.Equal("ALA", respuesta.SedeOrigen);
        Assert.Equal(20, ala.Disponible("P004"));
        Assert.Equal(20, sjo.DisponibleEn("ALA", "P004")); // la reserva se difundió

        Assert.True(sjo.Inventario.ConfirmarReservaRemota("R1") is null);
        await red.EntregarTodoAsync();
        ItemInventario item = ala.Inventario.Local.Buscar("P004")!;
        Assert.Equal(20, item.Cantidad);
        Assert.Equal(0, item.CantidadReservada);
    }

    [Fact]
    public async Task Reserva_Liberada_DevuelveElDisponible()
    {
        var (red, sjo, ala) = await DosSedes();
        sjo.Gestor.Publicar(Solicitud("ALA", "R1", "P004", 5));
        await red.EntregarTodoAsync();

        Assert.True(sjo.Inventario.LiberarReservaRemota("R1", "pedido cancelado") is null);
        await red.EntregarTodoAsync();
        Assert.Equal(25, ala.Disponible("P004"));
        Assert.Equal(25, sjo.DisponibleEn("ALA", "P004"));
    }

    [Fact]
    public async Task Reserva_SinDisponible_SeRechazaConMotivo()
    {
        var (red, sjo, ala) = await DosSedes();
        sjo.Gestor.Publicar(Solicitud("ALA", "R1", "P008", 1)); // ALA no tiene queso
        await red.EntregarTodoAsync();

        RespuestaReserva respuesta = sjo.Inventario.UltimasRespuestas()[0];
        Assert.False(respuesta.Aceptada);
        Assert.True(respuesta.Motivo.Contains("insuficiente"), respuesta.Motivo);
        Assert.True(sjo.Inventario.ConfirmarReservaRemota("R1") is not null); // no se puede confirmar una rechazada
    }

    [Fact]
    public async Task SolicitudRepetida_NoReservaDosVeces()
    {
        var (red, _, ala) = await DosSedes();
        string json = new SerializadorMensajes().Serializar(new SolicitudReserva
        {
            IdMensaje = "SJO-dup-1", SedeOrigen = "SJO", SedeDestino = "ALA",
            IdPedido = "SJO-000001", IdReserva = "R1", CodigoProducto = "P004", Cantidad = 5
        });

        await ala.Mensajero.EntregarAsync(json, "sede.ALA");
        await ala.Mensajero.EntregarAsync(json, "sede.ALA"); // RabbitMQ lo reentrega
        await red.EntregarTodoAsync();
        Assert.Equal(20, ala.Disponible("P004"));
    }

    [Fact]
    public async Task ReservaSinConfirmar_ExpiraALos60Segundos()
    {
        var (red, sjo, ala) = await DosSedes();
        sjo.Gestor.Publicar(Solicitud("ALA", "R1", "P004", 5));
        await red.EntregarTodoAsync();

        red.Reloj.Avanzar(TimeSpan.FromSeconds(59));
        Assert.Equal(0, ala.Inventario.ExpirarReservas());
        red.Reloj.Avanzar(TimeSpan.FromSeconds(2));
        Assert.Equal(1, ala.Inventario.ExpirarReservas());
        await red.EntregarTodoAsync();

        Assert.Equal(25, ala.Disponible("P004"));
        Assert.Equal(25, sjo.DisponibleEn("ALA", "P004"));

        // Una confirmación tardía ya no descuenta nada.
        sjo.Inventario.ConfirmarReservaRemota("R1");
        await red.EntregarTodoAsync();
        Assert.Equal(25, ala.Inventario.Local.Buscar("P004")!.Cantidad);
    }

    [Fact]
    public async Task SolicitudDeSincronizacion_RespondeSoloALaSolicitante()
    {
        var red = new RedDeSedes();
        SedePrueba sjo = await red.AgregarSedeAsync("SJO", RedDeSedes.Semilla("SJO", ("P001", 30)));
        SedePrueba lim = await red.AgregarSedeAsync("LIM", RedDeSedes.Semilla("LIM", ("P001", 7)));

        lim.Gestor.Publicar(new SolicitudSincronizacion { SedeSolicitante = "LIM" });
        await red.EntregarTodoAsync();

        Assert.Equal(30, lim.DisponibleEn("SJO", "P001"));
        Assert.Equal(-1, sjo.DisponibleEn("LIM", "P001")); // SJO no pidió nada: no recibe el inventario de LIM
    }

    [Fact]
    public async Task Reinicio_RecuperaInventarioYReservasDesdeLosArchivos()
    {
        string carpeta = Path.Combine(Path.GetTempPath(), "convitec-reinicio-" + Guid.NewGuid().ToString("N"));
        try
        {
            var serializador = new SerializadorJson(new MapaTiposJson());
            var almacen = new AlmacenInventarioJson(carpeta, serializador);

            var red = new RedDeSedes();
            SedePrueba sjo = await red.AgregarSedeAsync("SJO", RedDeSedes.Semilla("SJO", ("P001", 30)));
            SedePrueba ala = await red.AgregarSedeAsync("ALA", RedDeSedes.Semilla("ALA", ("P004", 25)), almacen);
            ala.Inventario.AgregarUnidades("P004", 5);                    // 30
            sjo.Gestor.Publicar(Solicitud("ALA", "R1", "P004", 4));     // reserva 4
            await red.EntregarTodoAsync();

            // "Reinicio": servicio nuevo, mismos archivos. La semilla ya no se usa.
            var red2 = new RedDeSedes();
            SedePrueba alaReiniciada = await red2.AgregarSedeAsync("ALA", RedDeSedes.Semilla("ALA", ("P004", 999)), new AlmacenInventarioJson(carpeta, serializador));

            ItemInventario item = alaReiniciada.Inventario.Local.Buscar("P004")!;
            Assert.Equal(30, item.Cantidad);
            Assert.Equal(4, item.CantidadReservada);
            Assert.Equal(1, alaReiniciada.Inventario.Local.CantidadReservasActivas);
            Assert.True(alaReiniciada.Inventario.Local.LiberarReserva("R1"));
        }
        finally
        {
            if (Directory.Exists(carpeta))
            {
                Directory.Delete(carpeta, recursive: true);
            }
        }
    }

    [Fact]
    public async Task PrimerArranque_UsaLaSemilla_YLaGuardaEnDisco()
    {
        var almacen = new AlmacenInventarioMemoria();
        var red = new RedDeSedes();
        SedePrueba sede = await red.AgregarSedeAsync("SJO", RedDeSedes.Semilla("SJO", ("P001", 30)), almacen);

        Assert.Equal(3, sede.Inventario.Catalogo.Tamano);       // todo el catálogo
        Assert.Equal(30, sede.Disponible("P001"));
        Assert.Equal(0, sede.Disponible("P008"));               // existe con 0: se le pueden agregar unidades
        Assert.Equal(3, almacen.CargarProductos().Length);
        Assert.Equal(3, almacen.CargarInventario().Length);
    }
}
