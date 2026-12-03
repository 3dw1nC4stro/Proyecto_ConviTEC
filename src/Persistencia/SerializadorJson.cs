using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nucleo;

namespace Persistencia;
public static class OpcionesJson
{
    public static JsonSerializerOptions Crear(IMapaTiposJson mapa, bool indentado)
    {
        JsonSerializerOptions opciones = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DictionaryKeyPolicy = null,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = indentado,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            IncludeFields = false,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            MaxDepth = 64,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        opciones.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: true));
        opciones.Converters.Add(new ConvertidorFechaUtc());
        opciones.Converters.Add(new ConvertidorTipoPolimorfico(mapa));
        return opciones;
    }
}
public sealed class SerializadorJson : ISerializadorJson
{
    private readonly JsonSerializerOptions _opcionesArchivo;
    private readonly JsonSerializerOptions _opcionesRed;

    public SerializadorJson(IMapaTiposJson mapa)
    {
        Mapa = mapa ?? throw new ArgumentNullException(nameof(mapa));
        _opcionesArchivo = OpcionesJson.Crear(mapa, indentado: true);
        _opcionesRed = OpcionesJson.Crear(mapa, indentado: false);
    }
    public IMapaTiposJson Mapa { get; }

    public string Serializar<T>(T valor)
    {
        return JsonSerializer.Serialize(valor, _opcionesArchivo);
    }

    public T Deserializar<T>(string json)
    {
        if (json is null)
        {
            throw new ArgumentNullException(nameof(json));
        }

        T? resultado = JsonSerializer.Deserialize<T>(json, _opcionesArchivo);
        if (resultado is null)
        {
            throw new JsonException($"El JSON no representa un valor de tipo '{typeof(T).Name}'.");
        }

        return resultado;
    }

    public T[] DeserializarArreglo<T>(string json)
    {
        if (json is null)
        {
            throw new ArgumentNullException(nameof(json));
        }

        T[]? resultado = JsonSerializer.Deserialize<T[]>(json, _opcionesArchivo);
        return resultado ?? Array.Empty<T>();
    }

    public string SerializarArreglo<T>(T[] elementos)
    {
        T[] seguro = elementos ?? Array.Empty<T>();
        return JsonSerializer.Serialize(seguro, _opcionesArchivo);
    }

    public string SerializarCompacto<T>(T valor)
    {
        return JsonSerializer.Serialize(valor, _opcionesRed);
    }

    public T DeserializarCompacto<T>(string json)
    {
        T? resultado = JsonSerializer.Deserialize<T>(json, _opcionesRed);
        if (resultado is null)
        {
            throw new JsonException($"El JSON no representa un valor de tipo '{typeof(T).Name}'.");
        }

        return resultado;
    }
}
