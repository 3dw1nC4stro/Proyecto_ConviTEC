using System;
using System.IO;
using Api.Configuracion;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;
using ConviTEC.Rutas;
using Persistencia;
using Xunit;

namespace ConviTEC.Pruebas.Persistencia;

/// <summary>Carpeta temporal que se borra al terminar cada prueba.</summary>
public abstract class ConCarpetaTemporal : IDisposable
{
    protected ConCarpetaTemporal()
    {
        Carpeta = Path.Combine(Path.GetTempPath(), "convitec-pruebas-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Carpeta);
    }

    protected string Carpeta { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Carpeta, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

public class RepositorioJsonPruebas : ConCarpetaTemporal
{
    private RepositorioJson<ItemInventario> Repositorio() =>
        new RepositorioJson<ItemInventario>(Path.Combine(Carpeta, "inventario.json"), new SerializadorJson(new MapaTiposJson()), i => i.Codigo, "inventario");

    [Fact]
    public void ArchivoAusente_DevuelveColeccionVacia()
    {
        Assert.Equal(0, Repositorio().Cargar().Length);
    }

    [Fact]
    public void IdaYVuelta_ConLasClasesDelDominio()
    {
        var producto = new Producto("P001", "Café", "Molido", "Bebidas", 2850);
        Repositorio().Guardar(new[] { new ItemInventario(producto, 10, 4, 7) });

        ItemInventario leido = Repositorio().Cargar()[0];
        Assert.Equal("P001", leido.Codigo);
        Assert.Equal(10, leido.Cantidad);
        Assert.Equal(4, leido.CantidadReservada);
        Assert.Equal(7L, leido.Version);
        Assert.Equal(2850.0, leido.Producto.Precio);
    }

    [Fact]
    public void EscrituraAtomica_NoDejaTemporales()
    {
        Repositorio().Guardar(new[] { new ItemInventario(new Producto("P001", "Café", "", "Bebidas", 1), 1) });
        Assert.Equal(0, Directory.GetFiles(Carpeta, "*.tmp").Length);
    }

    [Fact]
    public void ArchivoCorrupto_LanzaYGuardaRespaldo()
    {
        File.WriteAllText(Path.Combine(Carpeta, "inventario.json"), "{ esto no es JSON ]");
        ArchivoCorruptoException error = Assert.Throws<ArchivoCorruptoException>(() => Repositorio().Cargar());
        Assert.True(File.Exists(error.RutaRespaldo));
    }
}

public class ConfiguracionPruebas
{
    /// <summary>Sube carpetas desde la salida de las pruebas hasta encontrar config/config.</summary>
    private static string RaizProyecto()
    {
        DirectoryInfo? actual = new DirectoryInfo(AppContext.BaseDirectory);
        while (actual is not null && !Directory.Exists(Path.Combine(actual.FullName, "config", "config")))
        {
            actual = actual.Parent;
        }
        return actual?.FullName ?? throw new DirectoryNotFoundException("No se encontró la carpeta config/config.");
    }

    [Fact]
    public void LasCuatroConfiguraciones_SonValidas_YCoincidenConElGrafo()
    {
        string raiz = RaizProyecto();
        string[] codigos = { "LIB", "ALA", "SJO", "LIM" };
        var puertos = new ListaArreglo<int>();

        foreach (string codigo in codigos)
        {
            ConfiguracionSede config = ConfiguracionSede.CargarDesdeArchivo(Path.Combine("config", "config", codigo + ".json"), raiz);
            Assert.Equal(codigo, config.Codigo);
            Assert.Equal(4, config.SedesConocidas.Length);
            Assert.True(config.TtlReservaSegundos > config.TimeoutReservaSegundos);
            Assert.False(puertos.Contiene(config.PuertoApi));
            puertos.Agregar(config.PuertoApi);

            GrafoMatriz grafo = GrafoMatriz.DesdeRutas(LectorRutas.Leer(config.RutaArchivoRutas, config.FormatoRutas));
            Assert.True(grafo.IndiceDe(config.VerticeGrafo) >= 0, $"El vértice de {codigo} no está en el grafo.");
        }
    }

    [Fact]
    public void ArchivoInexistente_DaErrorDeConfiguracionClaro()
    {
        Assert.Throws<ErrorConfiguracionException>(() => ConfiguracionSede.CargarDesdeArchivo("config/config/NOEXISTE.json", RaizProyecto()));
    }
}
