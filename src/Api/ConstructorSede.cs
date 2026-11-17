using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Api.Configuracion;
using Api.Sede;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Api;
public static class ConstructorSede
{
    public static async Task<int> EjecutarAsync(ConfiguracionSede configuracion, string[] argumentos, string directorioBase)
    {
        Environment.SetEnvironmentVariable("CONVITEC_BASE_RUTAS", directorioBase);
        WebApplicationBuilder constructor = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = argumentos,
            ContentRootPath = AppContext.BaseDirectory
        });

        constructor.Logging.ClearProviders();
        constructor.Logging.AddSimpleConsole(opciones =>
        {
            opciones.SingleLine = true;
            opciones.TimestampFormat = "HH:mm:ss ";
        });
        constructor.Logging.SetMinimumLevel(LogLevel.Information);

        constructor.WebHost.UseUrls($"http://localhost:{configuracion.PuertoApi}");

        constructor.Services.AddSingleton(configuracion);
        constructor.Services.AddSingleton<SedeConviTEC>();
        // Detiene la sede cuando el servidor se cierra con Ctrl+C o al terminar la aplicación:
        // así se liberan los canales de RabbitMQ y se guarda el estado final.
        constructor.Services.AddSingleton<IHostedService, CierreOrdenadoSede>();

        constructor.Services.AddControllers();
        constructor.Services.AddEndpointsApiExplorer();
        constructor.Services.AddSwaggerGen(opciones =>
        {
            opciones.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
            {
                Title = $"ConviTEC API - Sede {configuracion.Codigo} ({configuracion.Nombre})",
                Version = "v1",
                Description = "Inventario distribuido, pedidos y rutas de entrega. Rol C: infraestructura distribuida."
            });
        });

        constructor.Services.AddCors(opciones =>
        {
            opciones.AddDefaultPolicy(politica => politica
                .AllowAnyOrigin()
                .AllowAnyHeader()
                .AllowAnyMethod());
        });

        WebApplication aplicacion = constructor.Build();
        SedeConviTEC sede = aplicacion.Services.GetRequiredService<SedeConviTEC>();

        ILogger registro = aplicacion.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ConviTEC.Arranque");
        registro.LogInformation("Configuración cargada: {Descripcion}", configuracion.Describir());

        try
        {
            AsegurarDirectorios(configuracion, registro);

            string[] avisosRutas = sede.ValidarRutas();
            for (int i = 0; i < avisosRutas.Length; i++)
            {
                registro.LogWarning("{Aviso}", avisosRutas[i]);
            }

            VerificarMensajeria(configuracion, registro);

            sede.CargarRepositorios();
            await sede.IniciarAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            registro.LogError(ex, "La sede {Codigo} no pudo completar el arranque.", configuracion.Codigo);
            return 1;
        }
        aplicacion.UseCors();
        aplicacion.UseSwagger();
        aplicacion.UseSwaggerUI(opciones =>
        {
            opciones.SwaggerEndpoint("/swagger/v1/swagger.json", $"ConviTEC {configuracion.Codigo}");
            opciones.RoutePrefix = "swagger";
        });

        aplicacion.MapControllers();
        aplicacion.MapGet("/", () => Results.Text(
            $"ConviTEC - Sede {configuracion.Codigo} ({configuracion.Nombre}). Estado: {sede.Estado}. Swagger: /swagger",
            "text/plain"));

        if (sede.Servicios.MensajeriaConectada)
        {
            registro.LogInformation(
                "Mensajería activa: cola {Cola}, exchange {Exchange}, enrutamiento {Clave}.",
                configuracion.NombreCola, configuracion.Rabbit.NombreExchange, configuracion.ClaveEnrutamientoSede);
        }
        else
        {
            registro.LogWarning(
                "Mensajería en MODO AUTÓNOMO: la sede funciona solo con sus archivos. " +
                "Revise que RabbitMQ esté en marcha en {Broker} y que exista el exchange '{Exchange}'.",
                configuracion.Rabbit.ToString(), configuracion.Rabbit.NombreExchange);
        }

        registro.LogInformation("API levantada en http://localhost:{Puerto} (Swagger en /swagger).", configuracion.PuertoApi);

        await aplicacion.RunAsync().ConfigureAwait(false);

        sede.Detener();
        return 0;
    }

    /// Revisa lo que la sede necesita para hablar con las demás y lo informa ANTES de conectar, para que un
    /// error de configuración se vea como advertencia clara y no como un fallo de socket.
    /// No detiene el arranque: la sede debe poder vender sin broker.
    private static void VerificarMensajeria(ConfiguracionSede configuracion, ILogger registro)
    {
        if (string.IsNullOrWhiteSpace(configuracion.Rabbit.Host))
        {
            registro.LogWarning("La configuración no define rabbit.host: se usará localhost.");
        }

        if (configuracion.SedesConocidas.Length <= 1)
        {
            registro.LogWarning(
                "La sede {Codigo} no tiene otras sedes en 'sedesConocidas': no habrá con quién sincronizar.",
                configuracion.Codigo);
        }

        if (configuracion.TimeoutReservaSegundos <= 0 || configuracion.TimeoutReservaSegundos > 60)
        {
            registro.LogWarning(
                "El plazo de reserva ({Plazo}s) sale del rango razonable 1..60: se usa lo configurado, pero una reserva no debería esperar más de un minuto.",
                configuracion.TimeoutReservaSegundos);
        }

        registro.LogInformation(
            "Mensajería configurada: broker {Broker}, exchange {Exchange}, cola {Cola}, prefetch {Prefetch}, plazo de reserva {Plazo}s.",
            configuracion.Rabbit.ToString(), configuracion.Rabbit.NombreExchange, configuracion.NombreCola,
            configuracion.Prefetch, configuracion.TimeoutReservaSegundos);
    }

    private static void AsegurarDirectorios(ConfiguracionSede configuracion, ILogger registro)
    {
        if (!Directory.Exists(configuracion.RutaDirectorioDatos))
        {
            Directory.CreateDirectory(configuracion.RutaDirectorioDatos);
            registro.LogInformation("Directorio de datos creado: {Ruta}", configuracion.RutaDirectorioDatos);
        }
    }
}

/// Servicio de host que cierra la sede cuando la aplicación se detiene (Ctrl+C, cierre de la ventana o
/// fin del proceso de depuración). Sin esto, los canales de RabbitMQ quedarían abiertos hasta que el
/// broker notara el corte y la cola tardaría en liberar los mensajes sin confirmar.
public sealed class CierreOrdenadoSede : IHostedService
{
    private readonly SedeConviTEC _sede;
    private readonly ILogger<CierreOrdenadoSede> _registro;

    public CierreOrdenadoSede(SedeConviTEC sede, ILogger<CierreOrdenadoSede> registro)
    {
        _sede = sede ?? throw new ArgumentNullException(nameof(sede));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
    }

    public Task StartAsync(CancellationToken cancelacion)
    {
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancelacion)
    {
        try
        {
            _registro.LogInformation("Cerrando la sede {Codigo}...", _sede.Codigo);
            _sede.Detener();
        }
        catch (Exception ex)
        {
            _registro.LogWarning(ex, "Error al cerrar la sede {Codigo}.", _sede.Codigo);
        }

        return Task.CompletedTask;
    }
}
