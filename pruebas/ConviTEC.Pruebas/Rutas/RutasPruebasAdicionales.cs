using System;
using System.IO;
using ConviTEC.Estructuras;
using ConviTEC.Rutas;
using Xunit;

namespace ConviTEC.Pruebas.Rutas;

/// <summary>Pruebas de rutas que complementan las de B: lectores, validaciones, motivos de rechazo y recorrido.</summary>
public class RutasPruebasAdicionales
{
    private static readonly string ArchivoLista = Path.Combine(AppContext.BaseDirectory, "Datos", "rutas.json");
    private static readonly string ArchivoMatriz = Path.Combine(AppContext.BaseDirectory, "Datos", "rutas_matriz.json");

    private static MotorRutas Motor(string archivo, string? formato = null)
    {
        var sedes = new ListaArreglo<string>();
        sedes.Agregar("Liberia");
        sedes.Agregar("Alajuela");
        sedes.Agregar("San José");
        sedes.Agregar("Limón");
        return new MotorRutas(GrafoMatriz.DesdeRutas(LectorRutas.Leer(archivo, formato)), sedes);
    }

    private static int Tiempo(MotorRutas motor, string origen, string destino) =>
        motor.CalcularCamino(origen).TiempoHasta(motor.Grafo.IndiceDe(destino));

    private static string Camino(MotorRutas motor, string origen, string destino)
    {
        ILista<int> indices = motor.CalcularCamino(origen).ReconstruirCamino(motor.Grafo.IndiceDe(destino));
        string texto = "";
        for (int i = 0; i < indices.Tamano; i++)
        {
            texto += (i > 0 ? ">" : "") + motor.Grafo.Ubicacion(indices.Obtener(i)).Nombre;
        }
        return texto;
    }

    // ---------- Lectura del archivo ----------

    [Fact]
    public void LeerLista_NormalizaElSufijoSede()
    {
        ILista<Ruta> rutas = LectorRutas.Leer(ArchivoLista, "lista");
        Assert.Equal(15, rutas.Tamano);
        Assert.Equal("Liberia", rutas.Obtener(0).Origen); // "Liberia (Sede)" → "Liberia"
    }

    [Fact]
    public void LeerMatriz_DaLosMismosTiemposQueLaLista()
    {
        MotorRutas lista = Motor(ArchivoLista, "lista");
        MotorRutas matriz = Motor(ArchivoMatriz, "matriz");
        Assert.Equal(Tiempo(lista, "San José", "Limón"), Tiempo(matriz, "San José", "Limón"));
        Assert.Equal(Tiempo(lista, "Alajuela", "Puntarenas"), Tiempo(matriz, "Alajuela", "Puntarenas"));
    }

    [Fact]
    public void LectorDetectaElFormatoSiNoSeIndica()
    {
        Assert.Equal(180, Tiempo(Motor(ArchivoMatriz), "San José", "Limón"));
    }

    [Fact]
    public void RutaDuplicada_ConservaElMenorTiempo_SinCambiarElOrden()
    {
        var rutas = new ListaArreglo<Ruta>();
        ValidacionRuta.Agregar(rutas, "R1", "A", "B", 50);
        ValidacionRuta.Agregar(rutas, "R2", "B", "C", 10);
        ValidacionRuta.Agregar(rutas, "R3", "B", "A", 30); // misma conexión, al revés y más corta
        Assert.Equal(2, rutas.Tamano);
        Assert.Equal(30, rutas.Obtener(0).TiempoMin);
        Assert.Equal("R3", rutas.Obtener(0).Id);
    }

    [Fact]
    public void RutasInvalidas_Lanzan()
    {
        var rutas = new ListaArreglo<Ruta>();
        Assert.Throws<InvalidDataException>(() => ValidacionRuta.Agregar(rutas, "", "A", "B", 5));
        Assert.Throws<InvalidDataException>(() => ValidacionRuta.Agregar(rutas, "R1", "A", "A", 5));
        Assert.Throws<InvalidDataException>(() => ValidacionRuta.Agregar(rutas, "R1", "A", "B", 0));
        Assert.Throws<InvalidDataException>(() => ValidacionRuta.Agregar(rutas, "R1", "A (Sede)", "A", 5));
    }

    [Fact]
    public void ArchivoInexistente_Lanza()
    {
        Assert.Throws<FileNotFoundException>(() => LectorRutas.Leer(Path.Combine(AppContext.BaseDirectory, "no-existe.json")));
    }

    // ---------- Dijkstra con la tabla del PDF ----------

    [Fact]
    public void SanJoseALimon_ElCaminoPasaPorCartago()
    {
        MotorRutas motor = Motor(ArchivoLista);
        Assert.Equal(180, Tiempo(motor, "San José", "Limón"));
        Assert.Equal("San José>Cartago>Paraíso>Turrialba>Limón", Camino(motor, "San José", "Limón"));
    }

    // ---------- Validación de destinos (DEC-04 y DEC-23) ----------

    [Fact]
    public void ValidarRuta_RechazaInalcanzablesEInexistentes()
    {
        MotorRutas motor = Motor(ArchivoLista);
        Assert.True(motor.ValidarRuta("San José", "Cartago"));
        Assert.True(motor.ValidarRuta("Liberia", "Cañas"));
        Assert.False(motor.ValidarRuta("San José", "Alajuela")); // es sede
        Assert.False(motor.ValidarRuta("Liberia", "Cartago"));   // inalcanzable
        Assert.False(motor.ValidarRuta("San José", "Narnia"));   // no existe
    }

    [Fact]
    public void ExplicarRechazo_DaElMotivo()
    {
        MotorRutas motor = Motor(ArchivoLista);
        Assert.True(motor.ExplicarRechazo("San José", "Cartago") is null);
        Assert.True(motor.ExplicarRechazo("San José", "Limón")!.Contains("es una sede"));
        Assert.True(motor.ExplicarRechazo("Liberia", "Cartago")!.Contains("No existe una ruta"));
        Assert.True(motor.ExplicarRechazo("San José", "Narnia")!.Contains("no existe"));
    }

    // ---------- Recorrido voraz ----------

    [Fact]
    public void Recorrido_EligeElMasCercano_AgrupaYSeparaInalcanzables()
    {
        MotorRutas motor = Motor(ArchivoLista);
        Recorrido recorrido = motor.CalcularRecorrido("San José", new[]
        {
            new SolicitudEntrega("P1", "Cartago"),
            new SolicitudEntrega("P2", "Siquirres"),
            new SolicitudEntrega("P3", "Heredia"),
            new SolicitudEntrega("P4", "Cartago"),
            new SolicitudEntrega("P5", "Cañas"),  // otro componente
            new SolicitudEntrega("P6", "Limón")   // es sede
        });

        // Heredia (20) → Cartago (65 desde Heredia) → Siquirres (170 desde Cartago)
        Assert.Equal(3, recorrido.Paradas.Length);
        Assert.Equal("Heredia", recorrido.Paradas[0].Destino);
        Assert.Equal("Cartago", recorrido.Paradas[1].Destino);
        Assert.Equal(2, recorrido.Paradas[1].Pedidos.Length);
        Assert.Equal("Siquirres", recorrido.Paradas[2].Destino);
        Assert.Equal(255, recorrido.TiempoTotalMin);
        Assert.Equal(255, recorrido.Paradas[2].TiempoAcumuladoMin);
        Assert.Equal(2, recorrido.NoAlcanzables.Length);
    }

    [Fact]
    public void Recorrido_Vacio_YNull()
    {
        MotorRutas motor = Motor(ArchivoLista);
        Recorrido vacio = motor.CalcularRecorrido("San José", Array.Empty<SolicitudEntrega>());
        Assert.Equal(0, vacio.Paradas.Length);
        Assert.Equal(0, vacio.TiempoTotalMin);
        Assert.Throws<ArgumentNullException>(() => motor.CalcularRecorrido("San José", null!));
    }

    [Fact]
    public void Recorrido_EmpateDeTiempo_GanaElMenorIndice()
    {
        // S está a 10 de X y de Y; X aparece antes que Y en el archivo (DEC-28).
        var rutas = new ListaArreglo<Ruta>();
        ValidacionRuta.Agregar(rutas, "R1", "S", "X", 10);
        ValidacionRuta.Agregar(rutas, "R2", "S", "Y", 10);
        var sedes = new ListaArreglo<string>();
        sedes.Agregar("S");
        var motor = new MotorRutas(GrafoMatriz.DesdeRutas(rutas), sedes);

        Recorrido recorrido = motor.CalcularRecorrido("S", new[] { new SolicitudEntrega("a", "Y"), new SolicitudEntrega("b", "X") });
        Assert.Equal("X", recorrido.Paradas[0].Destino);
    }
}
