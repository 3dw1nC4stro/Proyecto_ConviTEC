using System.Text.Json;

public class ConfiguracionSedes
{
    private string[] _verticesSedes;
    public string VerticeSedeActual { get; private set; }

    public ConfiguracionSedes(string[] verticesSedes, string verticeSedeActual)
    {
        if (verticesSedes == null || verticesSedes.Length != 4)
        {
            throw new ArgumentException("La configuración debe incluir las cuatro sedes.");
        }

        _verticesSedes = new string[verticesSedes.Length];
        for (int i = 0; i < verticesSedes.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(verticesSedes[i]))
            {
                throw new ArgumentException("Cada sede debe tener un vértice de grafo.");
            }

            _verticesSedes[i] = NormalizarVertice(verticesSedes[i]);
            for (int j = 0; j < i; j++)
            {
                if (_verticesSedes[j] == _verticesSedes[i])
                {
                    throw new ArgumentException("La configuración contiene sedes repetidas.");
                }
            }
        }

        VerticeSedeActual = NormalizarVertice(verticeSedeActual);
        bool sedeActualExiste = false;
        for (int i = 0; i < _verticesSedes.Length; i++)
        {
            if (_verticesSedes[i] == VerticeSedeActual)
            {
                sedeActualExiste = true;
            }
        }

        if (!sedeActualExiste)
        {
            throw new ArgumentException("El vértice de la sede actual debe estar en 'sedesConocidas'.");
        }
    }

    public string[] ObtenerVerticesSedes()
    {
        string[] copia = new string[_verticesSedes.Length];
        for (int i = 0; i < copia.Length; i++)
        {
            copia[i] = _verticesSedes[i];
        }

        return copia;
    }

    public static ConfiguracionSedes CargarDesdeArchivo(string rutaArchivo)
    {
        if (!File.Exists(rutaArchivo))
        {
            throw new FileNotFoundException("No se encontró el archivo de configuración de sedes.", rutaArchivo);
        }

        string texto = File.ReadAllText(rutaArchivo);
        using JsonDocument documento = JsonDocument.Parse(texto);
        JsonElement propiedadSedes;

        if (!BuscarPropiedad(documento.RootElement, "sedesConocidas", out propiedadSedes))
        {
            throw new InvalidDataException("La configuración debe incluir el arreglo 'sedesConocidas'.");
        }

        if (propiedadSedes.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("'sedesConocidas' debe ser un arreglo.");
        }

        string[] vertices = new string[propiedadSedes.GetArrayLength()];
        int indice = 0;
        foreach (JsonElement sede in propiedadSedes.EnumerateArray())
        {
            JsonElement propiedadVertice;
            if (!BuscarPropiedad(sede, "verticeGrafo", out propiedadVertice)
                || propiedadVertice.ValueKind != JsonValueKind.String)
            {
                throw new InvalidDataException("Cada sede debe indicar 'verticeGrafo'.");
            }

            vertices[indice] = NormalizarVertice(propiedadVertice.GetString() ?? "");
            indice++;
        }

        JsonElement propiedadSedeActual;
        string sedeActual = "";
        if (BuscarPropiedad(documento.RootElement, "verticeGrafo", out propiedadSedeActual)
            && propiedadSedeActual.ValueKind == JsonValueKind.String)
        {
            sedeActual = NormalizarVertice(propiedadSedeActual.GetString() ?? "");
        }

        if (sedeActual.Length == 0 && vertices.Length > 0)
        {
            sedeActual = vertices[0];
        }

        try
        {
            return new ConfiguracionSedes(vertices, sedeActual);
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException(error.Message, error);
        }
    }

    private static bool BuscarPropiedad(JsonElement objeto, string nombre, out JsonElement resultado)
    {
        foreach (JsonProperty propiedad in objeto.EnumerateObject())
        {
            if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
            {
                resultado = propiedad.Value;
                return true;
            }
        }

        resultado = default(JsonElement);
        return false;
    }

    private static string NormalizarVertice(string nombre)
    {
        nombre = nombre.Trim();
        if (nombre.EndsWith(" (Sede)", StringComparison.OrdinalIgnoreCase))
        {
            nombre = nombre.Substring(0, nombre.Length - 7).Trim();
        }

        return nombre;
    }
}
