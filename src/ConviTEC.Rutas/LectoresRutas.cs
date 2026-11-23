using System;
using System.IO;
using System.Text.Json;
using ConviTEC.Estructuras;

namespace ConviTEC.Rutas;

/// <summary>Lee el archivo de rutas. Hay dos formatos posibles (DEC-21).</summary>
public interface ILectorRutas
{
    ILista<Ruta> Leer(string archivo);
}

/// <summary>Formato lista: [ { "id", "origen", "destino", "tiempo" }, ... ] (tabla del enunciado).</summary>
public sealed class LectorRutasLista : ILectorRutas
{
    public ILista<Ruta> Leer(string archivo)
    {
        using JsonDocument documento = JsonDocument.Parse(LectorRutas.LeerTexto(archivo));
        if (documento.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Se esperaba una lista de rutas.");
        }

        var rutas = new ListaArreglo<Ruta>();
        foreach (JsonElement item in documento.RootElement.EnumerateArray())
        {
            ValidacionRuta.Agregar(
                rutas,
                LeerTexto(item, "id"),
                LeerTexto(item, "origen"),
                LeerTexto(item, "destino"),
                LeerEntero(item, "tiempo"));
        }
        return rutas;
    }

    private static string LeerTexto(JsonElement item, string campo)
    {
        if (!item.TryGetProperty(campo, out JsonElement valor) || valor.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException($"Falta el campo de texto '{campo}' en una ruta.");
        }
        return valor.GetString() ?? string.Empty;
    }

    private static int LeerEntero(JsonElement item, string campo)
    {
        if (!item.TryGetProperty(campo, out JsonElement valor) || !valor.TryGetInt32(out int numero))
        {
            throw new InvalidDataException($"Falta el campo numérico '{campo}' en una ruta.");
        }
        return numero;
    }
}

/// <summary>
/// Formato matriz: { "vertices": [...], "matriz": [[...]] }. Un 0 significa que no hay conexión.
/// Solo se lee el triángulo superior porque el grafo es no dirigido.
/// </summary>
public sealed class LectorRutasMatriz : ILectorRutas
{
    public ILista<Ruta> Leer(string archivo)
    {
        using JsonDocument documento = JsonDocument.Parse(LectorRutas.LeerTexto(archivo));
        JsonElement raiz = documento.RootElement;
        if (raiz.ValueKind != JsonValueKind.Object
            || !raiz.TryGetProperty("vertices", out JsonElement elementoVertices)
            || !raiz.TryGetProperty("matriz", out JsonElement filas))
        {
            throw new InvalidDataException("Se esperaba un objeto con 'vertices' y 'matriz'.");
        }

        string[] vertices = new string[elementoVertices.GetArrayLength()];
        int i = 0;
        foreach (JsonElement vertice in elementoVertices.EnumerateArray())
        {
            vertices[i++] = vertice.GetString() ?? string.Empty;
        }

        if (filas.GetArrayLength() != vertices.Length)
        {
            throw new InvalidDataException("La matriz debe ser cuadrada y tener una fila por vértice.");
        }

        int[,] pesos = new int[vertices.Length, vertices.Length];
        i = 0;
        foreach (JsonElement fila in filas.EnumerateArray())
        {
            if (fila.GetArrayLength() != vertices.Length)
            {
                throw new InvalidDataException("La matriz debe ser cuadrada y tener una columna por vértice.");
            }

            int j = 0;
            foreach (JsonElement peso in fila.EnumerateArray())
            {
                pesos[i, j++] = peso.GetInt32();
            }
            i++;
        }

        var rutas = new ListaArreglo<Ruta>();
        int id = 1;
        for (i = 0; i < vertices.Length; i++)
        {
            for (int j = i + 1; j < vertices.Length; j++)
            {
                if (pesos[i, j] != 0)
                {
                    ValidacionRuta.Agregar(rutas, $"M{id++:D3}", vertices[i], vertices[j], pesos[i, j]);
                }
            }
        }
        return rutas;
    }
}

/// <summary>Elige el lector según el formato de la configuración ("lista" o "matriz"), o lo detecta.</summary>
public static class LectorRutas
{
    public static ILista<Ruta> Leer(string archivo, string? formato = null)
    {
        ILectorRutas lector;
        if (string.Equals(formato, "matriz", StringComparison.OrdinalIgnoreCase))
        {
            lector = new LectorRutasMatriz();
        }
        else if (string.Equals(formato, "lista", StringComparison.OrdinalIgnoreCase))
        {
            lector = new LectorRutasLista();
        }
        else
        {
            using JsonDocument documento = JsonDocument.Parse(LeerTexto(archivo));
            lector = documento.RootElement.ValueKind == JsonValueKind.Array
                ? new LectorRutasLista()
                : new LectorRutasMatriz();
        }
        return lector.Leer(archivo);
    }

    internal static string LeerTexto(string archivo)
    {
        if (string.IsNullOrWhiteSpace(archivo))
        {
            throw new ArgumentException("Debe indicar el archivo de rutas.", nameof(archivo));
        }
        if (!File.Exists(archivo))
        {
            throw new FileNotFoundException($"No se encontró el archivo de rutas '{archivo}'.", archivo);
        }
        return File.ReadAllText(archivo);
    }
}

/// <summary>Valida y normaliza cada ruta antes de agregarla.</summary>
public static class ValidacionRuta
{
    private const string SufijoSede = " (Sede)";

    /// <summary>
    /// Agrega la ruta. Si la conexión ya existía (en cualquier dirección), conserva el menor tiempo
    /// sin cambiar el orden de la lista: el orden define los índices del grafo y el desempate (DEC-28).
    /// </summary>
    public static void Agregar(ILista<Ruta> rutas, string id, string origen, string destino, int tiempo)
    {
        id = (id ?? string.Empty).Trim();
        origen = Normalizar(origen);
        destino = Normalizar(destino);

        if (id.Length == 0 || origen.Length == 0 || destino.Length == 0)
        {
            throw new InvalidDataException("Hay campos vacíos en una ruta.");
        }
        if (origen == destino)
        {
            throw new InvalidDataException($"La ruta {id} tiene el mismo origen y destino ({origen}).");
        }
        if (tiempo <= 0)
        {
            throw new InvalidDataException($"La ruta {id} debe tener un tiempo mayor que cero.");
        }

        for (int i = 0; i < rutas.Tamano; i++)
        {
            Ruta existente = rutas.Obtener(i);
            bool mismaConexion = (existente.Origen == origen && existente.Destino == destino)
                              || (existente.Origen == destino && existente.Destino == origen);
            if (mismaConexion)
            {
                if (tiempo < existente.TiempoMin)
                {
                    existente.TiempoMin = tiempo;
                    existente.Id = id;
                }
                return;
            }
        }

        rutas.Agregar(new Ruta(id, origen, destino, tiempo));
    }

    /// <summary>Quita espacios y el sufijo " (Sede)": qué vértice es sede lo dice la configuración.</summary>
    public static string Normalizar(string? nombre)
    {
        string limpio = (nombre ?? string.Empty).Trim();
        return limpio.EndsWith(SufijoSede, StringComparison.OrdinalIgnoreCase)
            ? limpio.Substring(0, limpio.Length - SufijoSede.Length).Trim()
            : limpio;
    }
}
