using System.Text.Json;

public interface ILectorRutas { Lista<Ruta> Leer(string archivo); }

public class LectorRutasLista : ILectorRutas
{
    public Lista<Ruta> Leer(string archivo)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(archivo));
        if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Se esperaba una lista de rutas.");
        Lista<Ruta> rutas = new Lista<Ruta>();
        foreach (JsonElement item in doc.RootElement.EnumerateArray())
            ValidacionRuta.Agregar(rutas, item.GetProperty("id").GetString() ?? "", item.GetProperty("origen").GetString() ?? "", item.GetProperty("destino").GetString() ?? "", item.GetProperty("tiempo").GetInt32());
        return rutas;
    }
}

public class LectorRutasMatriz : ILectorRutas
{
    public Lista<Ruta> Leer(string archivo)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(archivo));
        JsonElement raiz = doc.RootElement;
        string[] vertices = new string[raiz.GetProperty("vertices").GetArrayLength()];
        int i = 0;
        foreach (JsonElement v in raiz.GetProperty("vertices").EnumerateArray()) vertices[i++] = v.GetString() ?? "";
        JsonElement filas = raiz.GetProperty("matriz");
        if (filas.GetArrayLength() != vertices.Length) throw new InvalidDataException("La matriz debe ser cuadrada.");
        int[,] pesos = new int[vertices.Length, vertices.Length]; i = 0;
        foreach (JsonElement fila in filas.EnumerateArray())
        {
            if (fila.GetArrayLength() != vertices.Length) throw new InvalidDataException("La matriz debe ser cuadrada.");
            int j = 0; foreach (JsonElement p in fila.EnumerateArray()) pesos[i, j++] = p.GetInt32(); i++;
        }
        Lista<Ruta> resultado = new Lista<Ruta>(); int id = 1;
        for (i = 0; i < vertices.Length; i++) for (int j = i + 1; j < vertices.Length; j++)
            if (pesos[i, j] != 0) ValidacionRuta.Agregar(resultado, $"M{id++:D3}", vertices[i], vertices[j], pesos[i, j]);
        return resultado;
    }
}

public class LectorRutasSelector
{
    public Lista<Ruta> Leer(string archivo)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(archivo));
        ILectorRutas lector = doc.RootElement.ValueKind == JsonValueKind.Array ? new LectorRutasLista() : new LectorRutasMatriz();
        return lector.Leer(archivo);
    }
}

public static class ValidacionRuta
{
    public static void Agregar(Lista<Ruta> rutas, string id, string origen, string destino, int tiempo)
    {
        id = id.Trim(); origen = Normalizar(origen); destino = Normalizar(destino);
        if (id.Length == 0 || origen.Length == 0 || destino.Length == 0) throw new InvalidDataException("Hay campos vacíos en una ruta.");
        if (origen == destino) throw new InvalidDataException("El origen y el destino deben ser distintos.");
        if (tiempo <= 0) throw new InvalidDataException("El tiempo debe ser mayor que cero.");
        for (int i = 0; i < rutas.Cantidad; i++)
        {
            Ruta existente = rutas.Obtener(i);
            if ((existente.Origen == origen && existente.Destino == destino) || (existente.Origen == destino && existente.Destino == origen))
            {
                if (tiempo < existente.TiempoMin) rutas.Reemplazar(i, new Ruta(id, origen, destino, tiempo));
                return;
            }
        }
        rutas.Agregar(new Ruta(id, origen, destino, tiempo));
    }
    private static string Normalizar(string nombre)
    {
        nombre = nombre.Trim();
        return nombre.EndsWith(" (Sede)", StringComparison.OrdinalIgnoreCase) ? nombre[..^7].Trim() : nombre;
    }
}
