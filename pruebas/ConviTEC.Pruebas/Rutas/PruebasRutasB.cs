using System;
using System.IO;
using Api.Configuracion;
using ConviTEC.Estructuras;
using ConviTEC.Rutas;
using Xunit;

namespace ConviTEC.Pruebas.Rutas;

/// <summary>Pruebas escritas por B (parte de rutas), adaptadas a la biblioteca ConviTEC.Rutas.</summary>

public class PruebasRutas
{
    [Fact]
    public void CalculaElCaminoMasCortoDeSanJoseALimon()
    {
        MotorRutas motor = CrearMotor();
        GrafoMatriz grafo = CrearGrafo();
        ResultadoDijkstra resultado = motor.CalcularCamino("San José");
        int indiceLimon = grafo.IndiceDe("Limón");

        Assert.True(resultado.EsAlcanzable(indiceLimon));
        Assert.Equal(180, resultado.TiempoHasta(indiceLimon));
    }

    [Fact]
    public void CalculaElCaminoDirectoDeAlajuelaAPuntarenas()
    {
        MotorRutas motor = CrearMotor();
        GrafoMatriz grafo = CrearGrafo();
        ResultadoDijkstra resultado = motor.CalcularCamino("Alajuela");

        Assert.Equal(80, resultado.TiempoHasta(grafo.IndiceDe("Puntarenas")));
    }

    [Fact]
    public void CalculaElCaminoDirectoDeAlajuelaASanJose()
    {
        MotorRutas motor = CrearMotor();
        GrafoMatriz grafo = CrearGrafo();
        ResultadoDijkstra resultado = motor.CalcularCamino("Alajuela");

        Assert.Equal(35, resultado.TiempoHasta(grafo.IndiceDe("San José")));
    }

    [Fact]
    public void CalculaElCaminoDeLiberiaACanas()
    {
        MotorRutas motor = CrearMotor();
        GrafoMatriz grafo = CrearGrafo();
        ResultadoDijkstra resultado = motor.CalcularCamino("Liberia");

        Assert.Equal(65, resultado.TiempoHasta(grafo.IndiceDe("Cañas")));
    }

    [Fact]
    public void LiberiaNoTieneCaminoHastaSanJose()
    {
        MotorRutas motor = CrearMotor();
        GrafoMatriz grafo = CrearGrafo();
        ResultadoDijkstra resultado = motor.CalcularCamino("Liberia");
        int indiceSanJose = grafo.IndiceDe("San José");

        Assert.False(resultado.EsAlcanzable(indiceSanJose));
        ILista<int> camino = resultado.ReconstruirCamino(indiceSanJose);
        Assert.Equal(0, camino.Tamano);
    }

    [Fact]
    public void RechazaComoDestinoALasCuatroSedesConfiguradas()
    {
        MotorRutas motor = CrearMotor();
        string[] sedes = new string[] { "Liberia", "Alajuela", "San José", "Limón" };

        for (int i = 0; i < sedes.Length; i++)
        {
            Assert.False(motor.ValidarRuta("San José", sedes[i]));
        }
    }

    [Fact]
    public void AceptaUnDestinoAlcanzableQueNoEsSede()
    {
        MotorRutas motor = CrearMotor();

        Assert.True(motor.ValidarRuta("San José", "Heredia"));
    }

    [Fact]
    public void CargaLosCuatroVerticesDeSedeDesdeConfiguracion()
    {
        // La configuración de sedes de B (config/sedes.json) se unificó con la de C: mismo formato
        // "verticeGrafo" + "sedesConocidas". Esta prueba lee ese formato con ConfiguracionSede.
        string carpeta = Path.Combine(Path.GetTempPath(), "convitec-b-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        string archivo = Path.Combine(carpeta, "SJO.json");
        string json = "{\"codigo\":\"SJO\",\"nombre\":\"San José\",\"puertoApi\":5003,\"verticeGrafo\":\"San José\",\"sedesConocidas\":["
            + "{\"codigo\":\"LIB\",\"verticeGrafo\":\"Liberia\"},"
            + "{\"codigo\":\"ALA\",\"verticeGrafo\":\"Alajuela\"},"
            + "{\"codigo\":\"SJO\",\"verticeGrafo\":\"San José\"},"
            + "{\"codigo\":\"LIM\",\"verticeGrafo\":\"Limón\"}]}";

        try
        {
            File.WriteAllText(archivo, json);
            ConfiguracionSede configuracion = ConfiguracionSede.CargarDesdeArchivo(archivo, carpeta);
            string[] vertices = new string[configuracion.SedesConocidas.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = configuracion.SedesConocidas[i].VerticeGrafo;
            }

            Assert.Equal(4, vertices.Length);
            Assert.Equal("San José", configuracion.VerticeGrafo);
            Assert.Contains("Alajuela", vertices);
            Assert.Contains("Liberia", vertices);
            Assert.Contains("Limón", vertices);
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact]
    public void DistanciaDeUnaUbicacionHastaSiMismaEsCero()
    {
        MotorRutas motor = CrearMotor();
        GrafoMatriz grafo = CrearGrafo();
        ResultadoDijkstra resultado = motor.CalcularCamino("San José");
        int indiceSanJose = grafo.IndiceDe("San José");

        Assert.True(resultado.EsAlcanzable(indiceSanJose));
        Assert.Equal(0, resultado.TiempoHasta(indiceSanJose));
    }

    [Fact]
    public void AgrupaPedidosDelMismoDestinoEnUnaParada()
    {
        MotorRutas motor = CrearMotor();
        SolicitudEntrega[] entregas = new SolicitudEntrega[]
        {
            new SolicitudEntrega("P-01", "Cartago"),
            new SolicitudEntrega("P-02", "Cartago"),
            new SolicitudEntrega("P-03", "Heredia")
        };

        Recorrido recorrido = motor.CalcularRecorrido("San José", entregas);

        Assert.Equal(2, recorrido.Paradas.Length);
        Assert.Equal("Heredia", recorrido.Paradas[0].Destino);
        Assert.Equal("Cartago", recorrido.Paradas[1].Destino);
        Assert.Equal(2, recorrido.Paradas[1].Pedidos.Length);
    }

    [Fact]
    public void ReportaErrorCuandoElOrigenNoExiste()
    {
        MotorRutas motor = CrearMotor();

        Assert.Throws<ArgumentException>(() => motor.CalcularCamino("Ubicación inventada"));
    }

    [Fact]
    public void ReportaErrorCuandoElGrafoEstaVacio()
    {
        Ubicacion[] ubicaciones = new Ubicacion[0];
        ILista<Ruta> rutas = new ListaArreglo<Ruta>();
        GrafoMatriz grafo = new GrafoMatriz(ubicaciones, rutas);
        MotorRutas motor = new MotorRutas(grafo, new string[0]);

        Assert.Throws<ArgumentException>(() => motor.CalcularCamino("San José"));
    }

    [Fact]
    public void LectorCargaUnaMatrizDeAdyacencia()
    {
        string archivo = Path.GetTempFileName();
        string json = "{\"vertices\":[\"Punto A\",\"Punto B\"],\"matriz\":[[0,12],[12,0]]}";

        try
        {
            File.WriteAllText(archivo, json);
            ILista<Ruta> rutas = new LectorRutasMatriz().Leer(archivo);
            Ubicacion[] ubicaciones = new Ubicacion[]
            {
                new Ubicacion("Punto A"),
                new Ubicacion("Punto B")
            };
            GrafoMatriz grafo = new GrafoMatriz(ubicaciones, rutas);
            MotorRutas motor = new MotorRutas(grafo, new string[0]);
            ResultadoDijkstra resultado = motor.CalcularCamino("Punto A");

            Assert.Equal(12, resultado.TiempoHasta(grafo.IndiceDe("Punto B")));
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    private static MotorRutas CrearMotor()
    {
        GrafoMatriz grafo = CrearGrafo();
        string[] sedes = new string[] { "Liberia", "Alajuela", "San José", "Limón" };
        return new MotorRutas(grafo, sedes);
    }

    private static GrafoMatriz CrearGrafo()
    {
        string[] nombres = new string[]
        {
            "Liberia", "Cañas", "Puntarenas", "Orotina", "Alajuela", "San José",
            "Heredia", "Cartago", "Paraíso", "Turrialba", "Guápiles", "Siquirres", "Limón"
        };

        Ubicacion[] ubicaciones = new Ubicacion[nombres.Length];
        for (int i = 0; i < nombres.Length; i++)
        {
            ubicaciones[i] = new Ubicacion(nombres[i]);
        }

        ILista<Ruta> rutas = new ListaArreglo<Ruta>();
        rutas.Agregar(new Ruta("R01", "Liberia", "Cañas", 65));
        rutas.Agregar(new Ruta("R02", "Puntarenas", "Orotina", 45));
        rutas.Agregar(new Ruta("R03", "Puntarenas", "Alajuela", 80));
        rutas.Agregar(new Ruta("R04", "Orotina", "Alajuela", 55));
        rutas.Agregar(new Ruta("R05", "Alajuela", "San José", 35));
        rutas.Agregar(new Ruta("R06", "Alajuela", "Heredia", 20));
        rutas.Agregar(new Ruta("R07", "San José", "Heredia", 20));
        rutas.Agregar(new Ruta("R08", "San José", "Cartago", 45));
        rutas.Agregar(new Ruta("R09", "Cartago", "Paraíso", 15));
        rutas.Agregar(new Ruta("R10", "Paraíso", "Turrialba", 45));
        rutas.Agregar(new Ruta("R11", "San José", "Guápiles", 70));
        rutas.Agregar(new Ruta("R12", "Guápiles", "Siquirres", 55));
        rutas.Agregar(new Ruta("R13", "Siquirres", "Limón", 65));
        rutas.Agregar(new Ruta("R14", "Turrialba", "Limón", 75));
        rutas.Agregar(new Ruta("R15", "Guápiles", "Turrialba", 80));

        return new GrafoMatriz(ubicaciones, rutas);
    }
}
