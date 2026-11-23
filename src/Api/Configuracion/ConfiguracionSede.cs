using System;
using System.IO;
using System.Text.Json;
using Persistencia;

namespace Api.Configuracion;
public sealed class ConfiguracionSede
{
    public string Codigo { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Provincia { get; init; } = string.Empty;
    public string VerticeGrafo { get; init; } = string.Empty;
    public int PuertoApi { get; init; }
    public string UrlPublica { get; init; } = string.Empty;
    public ConfiguracionRabbit Rabbit { get; init; } = new ConfiguracionRabbit();
    public string RutaDirectorioDatos { get; init; } = string.Empty;
    public string RutaArchivoRutas { get; init; } = string.Empty;
    public string FormatoRutasValor { get; init; } = "lista";

    public string IdDocumento { get; init; } = string.Empty;
    public TimeSpan TimeoutReserva { get; init; } = TimeSpan.FromSeconds(30);
    public int TimeoutReservaSegundos { get; init; } = 30;
    public int TtlReservaSegundos { get; init; } = 60;
    public ushort Prefetch { get; init; } = 1;
    public int MinutosRetencionDeduplicacion { get; init; } = 1440;
    public int HoraSalidaManana { get; init; } = 11;
    public int HoraSalidaTarde { get; init; } = 15;
    public int MinutoSalida { get; init; } = 0;

    public InfoSede[] SedesConocidas { get; init; } = Array.Empty<InfoSede>();
    public string RutaArchivoConfiguracion { get; init; } = string.Empty;
    public string NombreCola => "convitec.sede." + Codigo;
    public string ClaveEnrutamientoSede => "sede." + Codigo;
    public string NombreConsumidor => Nombre + " [" + Codigo + "]";
    public string FormatoRutas => FormatoRutasValor;
    public bool RutasEnMatriz => string.Equals(FormatoRutasValor, "matriz", StringComparison.OrdinalIgnoreCase);
    public string RutaDatos(string nombreArchivo) => Path.Combine(RutaDirectorioDatos, nombreArchivo);
    public InfoSede? BuscarSede(string codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }

        for (int i = 0; i < SedesConocidas.Length; i++)
        {
            if (string.Equals(SedesConocidas[i].Codigo, codigo, StringComparison.OrdinalIgnoreCase))
            {
                return SedesConocidas[i];
            }
        }
        return null;
    }

    public bool EsOtraSede(string? codigo)
    {
        return !string.IsNullOrWhiteSpace(codigo)
               && !string.Equals(codigo, Codigo, StringComparison.OrdinalIgnoreCase)
               && BuscarSede(codigo!) is not null;
    }
    private static readonly JsonSerializerOptions OpcionesCarga = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
    private sealed class ModeloArchivo
    {
        public string? Codigo { get; set; }
        public string? Nombre { get; set; }
        public string? Provincia { get; set; }
        public string? VerticeGrafo { get; set; }
        public int PuertoApi { get; set; }
        public string? UrlPublica { get; set; }
        public ModeloRabbit? Rabbit { get; set; }
        public ModeloDatos? Datos { get; set; }
        public ModeloOperacion? Operacion { get; set; }
        public ModeloSede[]? SedesConocidas { get; set; }
    }
    private sealed class ModeloRabbit
    {
        public string? Host { get; set; }
        public int Puerto { get; set; }
        public string? Usuario { get; set; }
        public string? Clave { get; set; }
        public string? Exchange { get; set; }
        public ushort Prefetch { get; set; }
    }
    private sealed class ModeloDatos
    {
        public string? Directorio { get; set; }
        public string? ArchivoRutas { get; set; }
        public string? FormatoRutas { get; set; }
    }
    private sealed class ModeloOperacion
    {
        public int TimeoutReservaSegundos { get; set; }
        public int TtlReservaSegundos { get; set; }
        public int? HoraSalidaManana { get; set; }
        public int? HoraSalidaTarde { get; set; }
        public int? MinutoSalida { get; set; }
        public int? MinutosRetencionDeduplicacion { get; set; }
    }
    private sealed class ModeloSede
    {
        public string? Codigo { get; set; }
        public string? Nombre { get; set; }
        public string? Provincia { get; set; }
        public string? VerticeGrafo { get; set; }
        public string? UrlApi { get; set; }
    }
    public static ConfiguracionSede CargarDesdeArchivo(string rutaArchivo, string? directorioBase = null)
    {
        if (string.IsNullOrWhiteSpace(rutaArchivo))
        {
            throw new ErrorConfiguracionException("Debe indicar el archivo de configuración: --config config/SJO.json");
        }

        string baseDirectorio = Path.GetFullPath(
            directorioBase
            ?? Environment.GetEnvironmentVariable("CONVITEC_BASE_RUTAS")
            ?? Directory.GetCurrentDirectory());
        string rutaAbsoluta = Path.IsPathRooted(rutaArchivo)
            ? Path.GetFullPath(rutaArchivo)
            : Path.GetFullPath(Path.Combine(baseDirectorio, rutaArchivo));

        if (!File.Exists(rutaAbsoluta))
        {
            throw new ErrorConfiguracionException(
                $"No se encontró el archivo de configuración '{rutaAbsoluta}'. " +
                "Ejemplo de uso: dotnet run -- --config config/SJO.json");
        }

        string texto;
        try
        {
            texto = File.ReadAllText(rutaAbsoluta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ErrorConfiguracionException($"No se pudo leer '{rutaAbsoluta}': {ex.Message}", ex);
        }

        ModeloArchivo? modelo;
        try
        {
            modelo = JsonSerializer.Deserialize<ModeloArchivo>(texto, OpcionesCarga);
        }
        catch (JsonException ex)
        {
            throw new ErrorConfiguracionException(
                $"El archivo de configuración '{rutaAbsoluta}' no es JSON válido (línea {ex.LineNumber}, posición {ex.BytePositionInLine}): {ex.Message}",
                ex);
        }

        if (modelo is null)
        {
            throw new ErrorConfiguracionException($"El archivo de configuración '{rutaAbsoluta}' está vacío.");
        }

        string codigo = Exigir(modelo.Codigo, "codigo", rutaAbsoluta).Trim().ToUpperInvariant();
        ValidarCodigo(codigo, rutaAbsoluta);
        string nombreSede = Exigir(modelo.Nombre, "nombre", rutaAbsoluta).Trim();
        string vertice = Exigir(modelo.VerticeGrafo, "verticeGrafo", rutaAbsoluta).Trim();

        int puerto = modelo.PuertoApi;
        if (puerto <= 0 || puerto > 65535)
        {
            throw new ErrorConfiguracionException(
                $"El campo 'puertoApi' de '{rutaAbsoluta}' debe estar entre 1 y 65535 (valor actual: {puerto}).");
        }

        ModeloRabbit rabbitModelo = modelo.Rabbit ?? new ModeloRabbit();
        string host = string.IsNullOrWhiteSpace(rabbitModelo.Host) ? "localhost" : rabbitModelo.Host!.Trim();
        int puertoRabbit = rabbitModelo.Puerto > 0 ? rabbitModelo.Puerto : 5672;
        string usuario = string.IsNullOrWhiteSpace(rabbitModelo.Usuario) ? "guest" : rabbitModelo.Usuario!.Trim();
        string clave = string.IsNullOrWhiteSpace(rabbitModelo.Clave) ? "guest" : rabbitModelo.Clave!;
        string exchange = string.IsNullOrWhiteSpace(rabbitModelo.Exchange) ? "convitec" : rabbitModelo.Exchange!.Trim();
        ushort prefetch = rabbitModelo.Prefetch == 0 ? (ushort)1 : rabbitModelo.Prefetch;

        ModeloDatos datosModelo = modelo.Datos ?? new ModeloDatos();
        string directorioDatosTexto = string.IsNullOrWhiteSpace(datosModelo.Directorio)
            ? Path.Combine("datos", codigo)
            : datosModelo.Directorio!;
        string archivoRutasTexto = string.IsNullOrWhiteSpace(datosModelo.ArchivoRutas)
            ? Path.Combine("config", "rutas", "rutas.json")
            : datosModelo.ArchivoRutas!;

        string directorioDatos = ResolverRuta(directorioDatosTexto, baseDirectorio);
        string archivoRutas = ResolverRuta(archivoRutasTexto, baseDirectorio);
        string formatoRutas = NormalizarFormatoRutas(datosModelo.FormatoRutas, rutaAbsoluta);
        ModeloOperacion operacion = modelo.Operacion ?? new ModeloOperacion();
        int timeoutSegundos = operacion.TimeoutReservaSegundos <= 0 ? 30 : operacion.TimeoutReservaSegundos;
        if (timeoutSegundos > 60)
        {
            throw new ErrorConfiguracionException(
                $"El timeout de reserva no puede superar 60 segundos (archivo '{rutaAbsoluta}', valor: {timeoutSegundos}). " +
                "Regla de negocio: una reserva entre sedes nunca espera más de 1 minuto.");
        }

        int ttlSegundos = operacion.TtlReservaSegundos <= 0 ? 60 : operacion.TtlReservaSegundos;
        if (ttlSegundos < timeoutSegundos)
        {
            throw new ErrorConfiguracionException(
                $"ttlReservaSeg ({ttlSegundos}) no puede ser menor que timeoutReservaSeg ({timeoutSegundos}) " +
                $"en '{rutaAbsoluta}': la reserva expiraría antes de esperar la respuesta.");
        }

        int horaManana = operacion.HoraSalidaManana ?? 11;
        int horaTarde = operacion.HoraSalidaTarde ?? 15;
        int minutoSalida = operacion.MinutoSalida ?? 0;
        ValidarRango(horaManana, 0, 23, "horaSalidaManana");
        ValidarRango(horaTarde, 0, 23, "horaSalidaTarde");
        ValidarRango(minutoSalida, 0, 59, "minutoSalida");

        if (horaManana >= horaTarde)
        {
            throw new ErrorConfiguracionException(
                $"La salida de la mañana ({horaManana}:00) debe ser anterior a la de la tarde ({horaTarde}:00).");
        }

        InfoSede[] sedes = ConstruirSedes(modelo.SedesConocidas, codigo, nombreSede, vertice, puerto, modelo.UrlPublica, rutaAbsoluta);

        return new ConfiguracionSede
        {
            Codigo = codigo,
            Nombre = nombreSede,
            Provincia = string.IsNullOrWhiteSpace(modelo.Provincia) ? nombreSede : modelo.Provincia!.Trim(),
            VerticeGrafo = vertice,
            PuertoApi = puerto,
            UrlPublica = string.IsNullOrWhiteSpace(modelo.UrlPublica)
                ? $"http://localhost:{puerto}"
                : modelo.UrlPublica!.Trim(),
            RutaArchivoConfiguracion = rutaAbsoluta,
            Rabbit = new ConfiguracionRabbit
            {
                Host = host,
                Puerto = puertoRabbit,
                Usuario = usuario,
                Clave = clave,
                NombreExchange = exchange,
                Prefetch = prefetch
            },
            RutaDirectorioDatos = directorioDatos,
            RutaArchivoRutas = archivoRutas,
            FormatoRutasValor = formatoRutas,
            IdDocumento = codigo,
            TimeoutReserva = TimeSpan.FromSeconds(timeoutSegundos),
            TimeoutReservaSegundos = timeoutSegundos,
            TtlReservaSegundos = ttlSegundos,
            Prefetch = prefetch,
            MinutosRetencionDeduplicacion = operacion.MinutosRetencionDeduplicacion is > 0
                ? operacion.MinutosRetencionDeduplicacion!.Value
                : 1440,
            HoraSalidaManana = horaManana,
            HoraSalidaTarde = horaTarde,
            MinutoSalida = minutoSalida,
            SedesConocidas = sedes
        };
    }
    private static InfoSede[] ConstruirSedes(
        ModeloSede[]? declaradas,
        string codigoPropio,
        string nombrePropio,
        string verticePropio,
        int puertoPropio,
        string? urlPropia,
        string rutaArchivo)
    {
        if (declaradas is null || declaradas.Length == 0)
        {
            return new[]
            {
                new InfoSede
                {
                    Codigo = codigoPropio,
                    Nombre = nombrePropio,
                    Provincia = nombrePropio,
                    VerticeGrafo = verticePropio,
                    UrlApi = string.IsNullOrWhiteSpace(urlPropia) ? $"http://localhost:{puertoPropio}" : urlPropia!.Trim(),
                    EsSedePropia = true
                }
            };
        }

        InfoSede[] resultado = new InfoSede[declaradas.Length];
        for (int i = 0; i < declaradas.Length; i++)
        {
            ModeloSede item = declaradas[i];
            string codigoSede = Exigir(item.Codigo, $"sedesConocidas[{i}].codigo", rutaArchivo).Trim().ToUpperInvariant();

            for (int j = 0; j < i; j++)
            {
                if (string.Equals(resultado[j].Codigo, codigoSede, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ErrorConfiguracionException(
                        $"La sede '{codigoSede}' está repetida en 'sedesConocidas' del archivo '{rutaArchivo}'.");
                }
            }

            bool esPropia = string.Equals(codigoSede, codigoPropio, StringComparison.OrdinalIgnoreCase);
            resultado[i] = new InfoSede
            {
                Codigo = codigoSede,
                Nombre = string.IsNullOrWhiteSpace(item.Nombre) ? codigoSede : item.Nombre!.Trim(),
                Provincia = string.IsNullOrWhiteSpace(item.Provincia) ? string.Empty : item.Provincia!.Trim(),
                VerticeGrafo = string.IsNullOrWhiteSpace(item.VerticeGrafo)
                    ? (esPropia ? verticePropio : string.Empty)
                    : item.VerticeGrafo!.Trim(),
                UrlApi = !string.IsNullOrWhiteSpace(item.UrlApi) ? item.UrlApi!.Trim() : string.Empty,
                EsSedePropia = esPropia
            };
        }

        return resultado;
    }
    public static string NormalizarFormatoRutas(string? valor, string rutaArchivo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return "lista";
        }

        string normalizado = valor!.Trim().ToLowerInvariant();
        if (normalizado == "lista" || normalizado == "matriz")
        {
            return normalizado;
        }

        throw new ErrorConfiguracionException(
            $"El campo 'formatoRutas' de '{rutaArchivo}' debe ser \"lista\" o \"matriz\" (valor actual: '{valor}').");
    }

    private static string ResolverRuta(string valor, string directorioBase)
    {
        return Path.IsPathRooted(valor)
            ? Path.GetFullPath(valor)
            : Path.GetFullPath(Path.Combine(directorioBase, valor));
    }
    private static string Exigir(string? valor, string campo, string rutaArchivo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            throw new ErrorConfiguracionException(
                $"Falta el campo obligatorio '{campo}' en el archivo de configuración '{rutaArchivo}'.");
        }
        return valor;
    }
    private static void ValidarCodigo(string codigo, string rutaArchivo)
    {
        if (codigo.Length < 2 || codigo.Length > 6)
        {
            throw new ErrorConfiguracionException(
                $"El código de sede debe tener entre 2 y 6 caracteres (archivo '{rutaArchivo}', valor: '{codigo}').");
        }

        for (int i = 0; i < codigo.Length; i++)
        {
            char c = codigo[i];
            bool valido = (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
            if (!valido)
            {
                throw new ErrorConfiguracionException(
                    $"El código de sede solo admite letras A-Z y dígitos (archivo '{rutaArchivo}', valor: '{codigo}').");
            }
        }
    }
    private static void ValidarRango(int valor, int minimo, int maximo, string campo)
    {
        if (valor < minimo || valor > maximo)
        {
            throw new ErrorConfiguracionException($"El campo '{campo}' debe estar entre {minimo} y {maximo} (valor: {valor}).");
        }
    }
    public string Describir()
    {
        return $"{Codigo} | {Nombre} | grafo=\"{VerticeGrafo}\" | api={PuertoApi} | rabbit={Rabbit.Host}:{Rabbit.Puerto} | " +
               $"datos={RutaDirectorioDatos} | rutas={FormatoRutasValor} | sedes={SedesConocidas.Length} | " +
               $"timeoutReserva={TimeoutReservaSegundos}s | ttlReserva={TtlReservaSegundos}s";
    }
}

public sealed class ConfiguracionRabbit
{
    public string Host { get; init; } = "localhost";
    public int Puerto { get; init; } = 5672;
    public string Usuario { get; init; } = "guest";
    public string Clave { get; init; } = "guest";
    public string NombreExchange { get; init; } = "convitec";
    public ushort Prefetch { get; init; } = 1;
    public string ConstruirUri()
    {
        return $"amqp://{Uri.EscapeDataString(Usuario)}:{Uri.EscapeDataString(Clave)}@{Host}:{Puerto}/";
    }
    public override string ToString() => $"{Host}:{Puerto} (exchange {NombreExchange})";
}
public sealed class InfoSede
{
    public string Codigo { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Provincia { get; init; } = string.Empty;
    public string VerticeGrafo { get; init; } = string.Empty;
    public string UrlApi { get; init; } = string.Empty;
    public bool EsSedePropia { get; init; }

    public override string ToString() => $"{Codigo} ({Nombre})";
}
public sealed class ErrorConfiguracionException : Exception
{
    public ErrorConfiguracionException(string mensaje)
        : base(mensaje)
    {
    }
    public ErrorConfiguracionException(string mensaje, Exception interna)
        : base(mensaje, interna)
    {
    }
}