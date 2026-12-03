using System;
using Api.Mensajeria;
using Api.Servicios;
using ConviTEC.Dominio;
using Nucleo;
using Xunit;

namespace ConviTEC.Pruebas.Integracion;

/// <summary>
/// Borrar la carpeta datos/ de una sede mientras las demás siguen encendidas (SUP-11).
/// Antes, la sede reiniciada volvía a contar versiones desde 0 y las demás ignoraban sus anuncios (DEC-19).
/// </summary>
public class ReinicioDeDatosPruebas
{
    private static void Silencio(string nivel, string? texto)
    {
    }

    private static ServicioInventario SedeAlajuela(RelojSimulado reloj)
    {
        var servicio = new ServicioInventario("ALA", new AlmacenInventarioMemoria(), () => (GestorMensajes?)null, reloj, 60, Silencio);
        servicio.Cargar(RedDeSedes.Productos(), RedDeSedes.Semilla("ALA", ("P004", 25)));
        return servicio;
    }

    [Fact]
    public void SedeQueEmpiezaDeCero_SusVersionesSuperanALasViejasYLasDemasLaVen()
    {
        var reloj = new RelojSimulado(new DateTime(2026, 11, 27, 16, 0, 0, DateTimeKind.Utc));
        var otraSede = new InventarioGlobal(); // copia del global que tiene, por ejemplo, San José

        // ALA trabaja un rato: agrega unidades varias veces (su versión sube).
        ServicioInventario antes = SedeAlajuela(reloj);
        for (int i = 0; i < 5; i++)
        {
            antes.AgregarUnidades("P004", 1);
        }
        otraSede.ReemplazarDeSede("ALA", antes.Local.ExportarExistencias());
        Assert.Equal(30, otraSede.ConsultarDisponibilidad("P004")!.BuscarSede("ALA")!.Cantidad);

        // Se borran los datos de ALA y arranca de nuevo desde la semilla, un minuto después.
        reloj.Avanzar(TimeSpan.FromMinutes(1));
        ServicioInventario despues = SedeAlajuela(reloj);
        otraSede.ReemplazarDeSede("ALA", despues.Local.ExportarExistencias());

        // Las demás sedes aceptan el inventario nuevo (25) en vez de quedarse con el viejo (30).
        Assert.Equal(25, otraSede.ConsultarDisponibilidad("P004")!.BuscarSede("ALA")!.Cantidad);
        Assert.True(despues.Local.Buscar("P004")!.Version > antes.Local.Buscar("P004")!.Version);
    }
}
