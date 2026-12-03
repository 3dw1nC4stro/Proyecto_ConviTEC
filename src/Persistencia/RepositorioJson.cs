using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Persistencia;
public sealed class RepositorioJson<T> : IRepositorio<T>
    where T : class
{
    private readonly object _candadoArchivo = new object();
    private readonly ISerializadorJson _serializador;
    private readonly IEscritorAtomicoArchivos _escritor;
    private readonly Func<T, string> _selectorClave;
    private readonly Action<string, string?>? _registro;
    public RepositorioJson(
        string rutaArchivo,
        ISerializadorJson serializador,
        Func<T, string>? selectorClave = null,
        string? nombre = null,
        IEscritorAtomicoArchivos? escritor = null,
        Action<string, string?>? registro = null)
    {
        if (string.IsNullOrWhiteSpace(rutaArchivo))
        {
            throw new ArgumentException("La ruta del archivo es obligatoria.", nameof(rutaArchivo));
        }

        _serializador = serializador ?? throw new ArgumentNullException(nameof(serializador));
        _escritor = escritor ?? new EscritorAtomicoArchivos();
        _selectorClave = selectorClave ?? ClavePorDefecto;
        _registro = registro;

        RutaArchivo = Path.GetFullPath(rutaArchivo);
        Nombre = string.IsNullOrWhiteSpace(nombre) ? typeof(T).Name : nombre!;
    }

    public string Nombre { get; }
    public string RutaArchivo { get; }
    public string RutaRespaldoCorrupto => RutaArchivo + ".corrupto";
    public bool Existe() => File.Exists(RutaArchivo);
    public T[] Cargar()
    {
        lock (_candadoArchivo)
        {
            return CargarSinCandado();
        }
    }

    public void Guardar(T[] elementos)
    {
        T[] seguro = elementos ?? Array.Empty<T>();
        string contenido;

        // Se serializa DENTRO del candado: si dos hilos guardan a la vez, el que llega último no puede
        // terminar escribiendo una foto (snapshot) vieja que se serializó antes que la del otro.
        lock (_candadoArchivo)
        {
            contenido = SerializarSeguro(seguro);
            EscribirSeguro(contenido);
        }

        Registrar("INFO", $"[{Nombre}] Se guardaron {seguro.Length} registro(s) en '{Path.GetFileName(RutaArchivo)}'.");
    }
    private string SerializarSeguro(T[] elementos)
    {
        try
        {
            return _serializador.SerializarArreglo(elementos);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            throw new ErrorEscrituraException(RutaArchivo, "los datos no se pudieron serializar: " + ex.Message, ex);
        }
    }

    private void EscribirSeguro(string contenido)
    {
        try
        {
            _escritor.EscribirTextoAtomico(RutaArchivo, contenido);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ErrorEscrituraException(RutaArchivo, ex.Message, ex);
        }
    }

    public void GuardarElemento(T elemento)
    {
        if (elemento is null)
        {
            throw new ArgumentNullException(nameof(elemento));
        }

        string clave = ObtenerClave(elemento);

        lock (_candadoArchivo)
        {
            T[] actuales = CargarSinCandado();
            int indice = IndiceDeClave(actuales, clave);

            T[] nuevos;
            if (indice >= 0)
            {
                nuevos = actuales;
                nuevos[indice] = elemento;
            }
            else
            {
                nuevos = new T[actuales.Length + 1];
                Array.Copy(actuales, nuevos, actuales.Length);
                nuevos[actuales.Length] = elemento;
            }

            EscribirSeguro(SerializarSeguro(nuevos));
        }

        Registrar("INFO", $"[{Nombre}] Se persistió el registro '{clave}'.");
    }

    public T? Buscar(string clave)
    {
        if (clave is null)
        {
            return null;
        }

        T[] elementos = Cargar();
        int indice = IndiceDeClave(elementos, clave);
        return indice >= 0 ? elementos[indice] : null;
    }

    public bool Eliminar(string clave)
    {
        if (clave is null)
        {
            return false;
        }

        lock (_candadoArchivo)
        {
            T[] actuales = CargarSinCandado();
            int indice = IndiceDeClave(actuales, clave);
            if (indice < 0)
            {
                return false;
            }

            T[] nuevos = new T[actuales.Length - 1];
            int destino = 0;
            for (int i = 0; i < actuales.Length; i++)
            {
                if (i != indice)
                {
                    nuevos[destino] = actuales[i];
                    destino++;
                }
            }

            string contenido = _serializador.SerializarArreglo(nuevos);
            try
            {
                _escritor.EscribirTextoAtomico(RutaArchivo, contenido);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new ErrorEscrituraException(RutaArchivo, ex.Message, ex);
            }
        }

        Registrar("INFO", $"[{Nombre}] Se eliminó el registro '{clave}'.");
        return true;
    }

    public void Borrar()
    {
        lock (_candadoArchivo)
        {
            EliminarArchivoSiExiste(RutaArchivo);
            EliminarArchivoSiExiste(RutaRespaldoCorrupto);

            string? directorio = Path.GetDirectoryName(RutaArchivo);
            string baseNombre = Path.GetFileName(RutaArchivo);
            if (!string.IsNullOrEmpty(directorio) && Directory.Exists(directorio))
            {
                string[] archivos = Directory.GetFiles(directorio, baseNombre + ".*.tmp");
                for (int i = 0; i < archivos.Length; i++)
                {
                    EliminarArchivoSiExiste(archivos[i]);
                }
            }
        }
    }

    private T[] CargarSinCandado()
    {
        if (!File.Exists(RutaArchivo))
        {
            Registrar("INFO", $"[{Nombre}] No existe '{Path.GetFileName(RutaArchivo)}': se inicia con colección vacía.");
            return Array.Empty<T>();
        }

        string contenido;
        try
        {
            contenido = LeerTodoCompartido(RutaArchivo);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ErrorPersistenciaException(
                $"[{Nombre}] No se pudo leer '{RutaArchivo}': {ex.Message}", ex);
        }

        if (string.IsNullOrWhiteSpace(contenido))
        {
            Registrar("ADVERTENCIA", $"[{Nombre}] El archivo '{Path.GetFileName(RutaArchivo)}' está vacío.");
            string respaldoVacio = ResguardarCorrupto("archivo vacío o solo espacios");
            throw new ArchivoCorruptoException(RutaArchivo, respaldoVacio, "archivo vacío");
        }

        contenido = contenido.TrimStart('\uFEFF');

        try
        {
            return _serializador.DeserializarArreglo<T>(contenido);
        }
        catch (JsonException ex)
        {
            string respaldo = ResguardarCorrupto(ex.Message);
            Registrar("ERROR", $"[{Nombre}] Archivo corrupto. Respaldo creado en '{Path.GetFileName(respaldo)}'.");
            throw new ArchivoCorruptoException(RutaArchivo, respaldo, ex.Message, ex);
        }
        catch (ArgumentException ex)
        {
            string respaldo = ResguardarCorrupto("registro inválido: " + ex.Message);
            Registrar("ERROR", $"[{Nombre}] Archivo con un registro inválido. Respaldo en '{Path.GetFileName(respaldo)}'.");
            throw new ArchivoCorruptoException(RutaArchivo, respaldo, "registro inválido: " + ex.Message, ex);
        }
        catch (TypeLoadException ex)
        {
            string respaldo = ResguardarCorrupto(ex.Message);
            Registrar("ERROR", $"[{Nombre}] Tipo desconocido en el archivo. Respaldo en '{Path.GetFileName(respaldo)}'.");
            throw new ArchivoCorruptoException(RutaArchivo, respaldo, ex.Message, ex);
        }
        catch (NotSupportedException ex)
        {
            string respaldo = ResguardarCorrupto(ex.Message);
            throw new ArchivoCorruptoException(RutaArchivo, respaldo, ex.Message, ex);
        }
    }
    private string ResguardarCorrupto(string motivo)
    {
        string destino = RutaRespaldoCorrupto;

        if (File.Exists(destino))
        {
            string marca = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
            destino = RutaArchivo + "." + marca + ".corrupto";
        }

        try
        {
            File.Copy(RutaArchivo, destino, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Registrar("ERROR", $"[{Nombre}] No se pudo respaldar el archivo corrupto: {ex.Message}");
            throw new ErrorPersistenciaException(
                $"[{Nombre}] Archivo corrupto ({motivo}) y no se pudo crear el respaldo '{destino}'.", ex);
        }

        EliminarArchivoSiExiste(RutaArchivo);
        return destino;
    }

    private int IndiceDeClave(T[] elementos, string clave)
    {
        if (elementos.Length == 0)
        {
            return -1;
        }

        for (int i = 0; i < elementos.Length; i++)
        {
            string actual;
            try
            {
                actual = _selectorClave(elementos[i]) ?? string.Empty;
            }
            catch (NullReferenceException)
            {
                continue;
            }

            if (string.Equals(actual, clave, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static string ClavePorDefecto(T elemento)
    {
        if (elemento is IIdentificablePersistido identificable)
        {
            return identificable.ClavePersistida;
        }

        throw new InvalidOperationException(
            $"El tipo '{typeof(T).Name}' no implementa IIdentificablePersistido. " +
            $"Cree el repositorio con un selector de clave: new RepositorioJson<{typeof(T).Name}>(ruta, serializador, x => x.SuId).");
    }

    private string ObtenerClave(T elemento)
    {
        return _selectorClave(elemento) ?? string.Empty;
    }

    private static string LeerTodoCompartido(string ruta)
    {
        using FileStream flujo = new FileStream(
            ruta,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using StreamReader lector = new StreamReader(flujo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return lector.ReadToEnd();
    }

    private static void EliminarArchivoSiExiste(string ruta)
    {
        try
        {
            if (File.Exists(ruta))
            {
                File.Delete(ruta);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void Registrar(string nivel, string mensaje)
    {
        _registro?.Invoke(nivel, mensaje);
    }
}

public sealed class RepositorioDocumentoJson<T> : IRepositorio<T> where T : class
{
    private readonly object _candadoArchivo = new object();
    private readonly ISerializadorJson _serializador;
    private readonly IEscritorAtomicoArchivos _escritor;
    private readonly Func<T, string>? _selectorClave;
    private readonly Action<string, string?>? _registro;
    private T? _contenido;
    private bool _cargado;

    public RepositorioDocumentoJson(
        string rutaArchivo,
        ISerializadorJson serializador,
        string? nombre = null,
        IEscritorAtomicoArchivos? escritor = null,
        Func<T, string>? selectorClave = null,
        Action<string, string?>? registro = null)
    {
        _serializador = serializador ?? throw new ArgumentNullException(nameof(serializador));
        _escritor = escritor ?? new EscritorAtomicoArchivos();
        _selectorClave = selectorClave;
        _registro = registro;
        RutaArchivo = Path.GetFullPath(rutaArchivo);
        Nombre = string.IsNullOrWhiteSpace(nombre) ? typeof(T).Name : nombre!;
    }

    public string Nombre { get; }
    public string RutaArchivo { get; }
    public string RutaRespaldoCorrupto => RutaArchivo + ".corrupto";
    public bool Existe() => File.Exists(RutaArchivo);
    public T[] Cargar()
    {
        lock (_candadoArchivo)
        {
            T? documento = ObtenerDocumento();
            return documento is null ? Array.Empty<T>() : new[] { documento };
        }
    }
    public void Guardar(T[] elementos)
    {
        if (elementos is null || elementos.Length == 0)
        {
            throw new ArgumentException("El repositorio de documento requiere exactamente un elemento.", nameof(elementos));
        }

        GuardarElemento(elementos[0]);
    }

    public void GuardarElemento(T elemento)
    {
        if (elemento is null)
        {
            throw new ArgumentNullException(nameof(elemento));
        }

        string contenido = _serializador.Serializar(elemento);

        lock (_candadoArchivo)
        {
            try
            {
                _escritor.EscribirTextoAtomico(RutaArchivo, contenido);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new ErrorEscrituraException(RutaArchivo, ex.Message, ex);
            }

            _contenido = elemento;
            _cargado = true;
        }
    }

    public T? Buscar(string clave)
    {
        lock (_candadoArchivo)
        {
            T? documento = ObtenerDocumento();
            if (documento is null || _selectorClave is null || clave is null)
            {
                return null;
            }

            string actual = _selectorClave(documento) ?? string.Empty;
            return string.Equals(actual, clave, StringComparison.OrdinalIgnoreCase) ? documento : null;
        }
    }

    public bool Eliminar(string clave)
    {
        lock (_candadoArchivo)
        {
            if (!File.Exists(RutaArchivo))
            {
                return false;
            }

            _contenido = null;
            _cargado = true;
            try
            {
                File.Delete(RutaArchivo);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new ErrorEscrituraException(RutaArchivo, ex.Message, ex);
            }

            return true;
        }
    }

    public void Borrar()
    {
        lock (_candadoArchivo)
        {
            _contenido = null;
            _cargado = true;
            foreach (string ruta in new[] { RutaArchivo, RutaRespaldoCorrupto })
            {
                try
                {
                    if (File.Exists(ruta))
                    {
                        File.Delete(ruta);
                    }
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private T? ObtenerDocumento()
    {
        if (_cargado)
        {
            return _contenido;
        }

        _cargado = true;
        _contenido = null;

        if (!File.Exists(RutaArchivo))
        {
            Registrar("INFO", $"[{Nombre}] No existe '{Path.GetFileName(RutaArchivo)}': documento vacío.");
            return null;
        }

        string contenido;
        try
        {
            using FileStream flujo = new FileStream(RutaArchivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader lector = new StreamReader(flujo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            contenido = lector.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ErrorPersistenciaException($"[{Nombre}] No se pudo leer '{RutaArchivo}': {ex.Message}", ex);
        }

        contenido = contenido.TrimStart('\uFEFF');
        if (string.IsNullOrWhiteSpace(contenido))
        {
            string respaldo = ResguardarCorrupto("documento vacío");
            throw new ArchivoCorruptoException(RutaArchivo, respaldo, "documento vacío");
        }

        try
        {
            _contenido = _serializador.Deserializar<T>(contenido);
            return _contenido;
        }
        catch (JsonException ex)
        {
            string respaldo = ResguardarCorrupto(ex.Message);
            throw new ArchivoCorruptoException(RutaArchivo, respaldo, ex.Message, ex);
        }
        catch (ArgumentException ex)
        {
            string respaldo = ResguardarCorrupto("documento inválido: " + ex.Message);
            throw new ArchivoCorruptoException(RutaArchivo, respaldo, "documento inválido: " + ex.Message, ex);
        }
    }

    private string ResguardarCorrupto(string motivo)
    {
        string destino = RutaRespaldoCorrupto;
        if (File.Exists(destino))
        {
            destino = RutaArchivo + "." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".corrupto";
        }

        try
        {
            File.Copy(RutaArchivo, destino, overwrite: false);
            File.Delete(RutaArchivo);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ErrorPersistenciaException(
                $"[{Nombre}] Documento corrupto ({motivo}) y no se pudo respaldar en '{destino}'.", ex);
        }

        return destino;
    }

    private void Registrar(string nivel, string mensaje)
    {
        _registro?.Invoke(nivel, mensaje);
    }
}
