using System;
using System.IO;
using Api.Configuracion;
using Persistencia;

namespace Api;
public static class Program
{
    public static int Main(string[] args)
    {
        (string? rutaConfig, bool autodiagnostico) = LeerArgumentos(args);

        if (autodiagnostico)
        {
            return AutodiagnosticoPersistencia.Ejecutar(rutaConfig);
        }

        try
        {
            string directorioBase = ResolverDirectorioBase();
            AvisarModoDeEjecucion(directorioBase);

            ConfiguracionSede configuracion = rutaConfig is null
                ? ConfiguracionSede.CargarDesdeArchivo(Path.Combine("config", "config", "SJO.json"), directorioBase)
                : ConfiguracionSede.CargarDesdeArchivo(rutaConfig, directorioBase);

            return ConstructorSede.EjecutarAsync(configuracion, args, directorioBase).GetAwaiter().GetResult();
        }
        catch (ErrorConfiguracionException ex)
        {
            Console.Error.WriteLine("[ERROR DE CONFIGURACIÓN] " + ex.Message);
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[ERROR FATAL AL INICIAR LA SEDE] " + ex);
            return 1;
        }
    }
    private static void AvisarModoDeEjecucion(string directorioBase)
    {
        Console.WriteLine("ConviTEC - infraestructura distribuida (rol C)");
        Console.WriteLine("Carpeta de trabajo: " + directorioBase);
        Console.WriteLine("Para cambiar de sede: --config config/config/ALA.json  o  la variable CONVITEC_CONFIG.");
    }

    private static string ResolverDirectorioBase()
    {
        string actual = Path.GetFullPath(Directory.GetCurrentDirectory());

        for (int nivel = 0; nivel < 8 && !string.IsNullOrEmpty(actual); nivel++)
        {
            if (Directory.Exists(Path.Combine(actual, "config", "config")))
            {
                return actual;
            }

            DirectoryInfo? padre = Directory.GetParent(actual);
            if (padre is null)
            {
                break;
            }

            actual = padre.FullName;
        }

        return Path.GetFullPath(Directory.GetCurrentDirectory());
    }

    private static (string? RutaConfiguracion, bool Autodiagnostico) LeerArgumentos(string[] args)
    {
        string? ruta = null;
        bool autodiagnostico = false;

        for (int i = 0; i < args.Length; i++)
        {
            string argumento = args[i];

            if (argumento == "--autodiagnostico" || argumento == "--autodiagnóstico")
            {
                autodiagnostico = true;
            }
            else if (argumento == "--config")
            {
                if (i + 1 < args.Length)
                {
                    ruta = args[i + 1];
                    i++;
                }
            }
            else if (argumento.StartsWith("--config=", StringComparison.OrdinalIgnoreCase))
            {
                ruta = argumento.Substring("--config=".Length);
            }
        }

        if (ruta is null)
        {
            ruta = Environment.GetEnvironmentVariable("CONVITEC_CONFIG");
        }

        return (ruta, autodiagnostico);
    }
}

public static class AutodiagnosticoPersistencia
{
    /// Repositorio mínimo que NO implementa IIdentificablePersistido: sirve para demostrar
    /// el selector de clave externo 
    private sealed class Nota
    {
        public string Codigo { get; set; } = string.Empty;

        public string Texto { get; set; } = string.Empty;

        public DateTime CreadaUtc { get; set; }
    }

    public static int Ejecutar(string? rutaConfig)
    {
        string directorio = Path.Combine(Path.GetTempPath(), "convitec-autodiagnostico-" + DateTime.UtcNow.Ticks);
        Directory.CreateDirectory(directorio);

        try
        {
            MapaTiposJson mapa = new MapaTiposJson(typeof(Nota).Name);
            mapa.Fijar(typeof(Nota));
            SerializadorJson serializador = new SerializadorJson(mapa);

            string ruta = Path.Combine(directorio, "notas.json");
            RepositorioJson<Nota> repositorio = new RepositorioJson<Nota>(ruta, serializador, n => n.Codigo, nombre: "notas");

            Console.WriteLine("=== AUTODIAGNÓSTICO DE PERSISTENCIA ===");

            Nota[] ausentes = repositorio.Cargar();
            Console.WriteLine($"1) Archivo ausente  -> elementos: {ausentes.Length} (esperado 0)");

            repositorio.Guardar(new[]
            {
                new Nota { Codigo = "N-001", Texto = "Primera nota", CreadaUtc = DateTime.UtcNow },
                new Nota { Codigo = "N-002", Texto = "Segunda nota", CreadaUtc = DateTime.UtcNow }
            });

            Nota[] cargadas = repositorio.Cargar();
            Console.WriteLine($"2) Ida y vuelta     -> elementos: {cargadas.Length} (esperado 2)");
            Console.WriteLine($"   contenido del archivo:\n{File.ReadAllText(ruta)}");

            File.WriteAllText(ruta, "{ esto no es JSON válido ]");
            try
            {
                repositorio.Cargar();
            }
            catch (ArchivoCorruptoException ex)
            {
                Console.WriteLine($"3) Archivo corrupto -> respaldo: {Path.GetFileName(ex.RutaRespaldo)}");
                Console.WriteLine($"   archivo principal existe: {File.Exists(ruta)} (esperado False)");
                Console.WriteLine($"   respaldo existe: {File.Exists(ex.RutaRespaldo)} (esperado True)");
            }

            Console.WriteLine("=== FIN DEL AUTODIAGNÓSTICO ===");
            return 0;
        }
        finally
        {
            try
            {
                Directory.Delete(directorio, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
