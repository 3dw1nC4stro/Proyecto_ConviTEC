using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nucleo;

namespace Persistencia;
public sealed class ConvertidorTipoPolimorfico : JsonConverter<object>
{
    private readonly IMapaTiposJson _mapa;

    public ConvertidorTipoPolimorfico(IMapaTiposJson mapa)
    {
        _mapa = mapa ?? throw new ArgumentNullException(nameof(mapa));
    }

    public override bool CanConvert(Type tipoAConvertir) => tipoAConvertir == typeof(object);

    public override object? Read(ref Utf8JsonReader lector, Type tipoDestino, JsonSerializerOptions opciones)
    {
        if (lector.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        using JsonDocument documento = JsonDocument.ParseValue(ref lector);
        return LeerValor(documento.RootElement, opciones);
    }

    public override void Write(Utf8JsonWriter escritor, object valor, JsonSerializerOptions opciones)
    {
        EscribirValor(escritor, valor, opciones);
    }
    internal static void EscribirValor(Utf8JsonWriter escritor, object? valor, JsonSerializerOptions opciones)
    {
        if (valor is null)
        {
            escritor.WriteNullValue();
            return;
        }

        if (EscribirPrimitivo(escritor, valor))
        {
            return;
        }

        JsonSerializer.Serialize(escritor, valor, valor.GetType(), opciones);
    }
    internal static object? LeerValor(JsonElement elemento, JsonSerializerOptions opciones)
    {
        switch (elemento.ValueKind)
        {
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return null;

            case JsonValueKind.True:
                return true;

            case JsonValueKind.False:
                return false;

            case JsonValueKind.String:
            {
                string texto = elemento.GetString() ?? string.Empty;
                if (FormatoUtc.IntentarLeer(texto, out DateTime fecha) && PareceFechaIso(texto))
                {
                    return fecha;
                }

                return texto;
            }

            case JsonValueKind.Number:
            {
                if (elemento.TryGetInt64(out long entero))
                {
                    return entero >= int.MinValue && entero <= int.MaxValue ? (object)(int)entero : entero;
                }

                if (elemento.TryGetDecimal(out decimal decimales))
                {
                    return decimales;
                }

                return elemento.GetDouble();
            }

            case JsonValueKind.Array:
            {
                object?[] valores = new object?[elemento.GetArrayLength()];
                int i = 0;
                foreach (JsonElement hijo in elemento.EnumerateArray())
                {
                    valores[i] = LeerValor(hijo, opciones);
                    i++;
                }

                return valores;
            }

            case JsonValueKind.Object:
            {
                if (!elemento.TryGetProperty("tipo", out JsonElement marca) || marca.ValueKind != JsonValueKind.String)
                {
                    throw new JsonException("Objeto polimórfico sin discriminante \"tipo\".");
                }

                string nombreTipo = marca.GetString() ?? string.Empty;
                Type tipoConcreto = ResolverDesdeOpciones(opciones, nombreTipo);
                return elemento.Deserialize(tipoConcreto, opciones);
            }

            default:
                throw new JsonException($"Token JSON no soportado: {elemento.ValueKind}.");
        }
    }

    private static bool EscribirPrimitivo(Utf8JsonWriter escritor, object valor)
    {
        switch (valor)
        {
            case string texto:
                escritor.WriteStringValue(texto);
                return true;
            case bool booleano:
                escritor.WriteBooleanValue(booleano);
                return true;
            case int entero:
                escritor.WriteNumberValue(entero);
                return true;
            case long largo:
                escritor.WriteNumberValue(largo);
                return true;
            case short corto:
                escritor.WriteNumberValue(corto);
                return true;
            case byte octeto:
                escritor.WriteNumberValue(octeto);
                return true;
            case uint enteroSinSigno:
                escritor.WriteNumberValue(enteroSinSigno);
                return true;
            case ulong largoSinSigno:
                escritor.WriteNumberValue(largoSinSigno);
                return true;
            case decimal decimales:
                escritor.WriteNumberValue(decimales);
                return true;
            case double doble:
                escritor.WriteNumberValue(doble);
                return true;
            case float flotante:
                escritor.WriteNumberValue(flotante);
                return true;
            case DateTime fecha:
                escritor.WriteStringValue(FormatoUtc.ATexto(fecha));
                return true;
            case DateTimeOffset desfasada:
                escritor.WriteStringValue(desfasada.UtcDateTime);
                return true;
            case TimeSpan intervalo:
                escritor.WriteStringValue(intervalo.ToString("c", CultureInfo.InvariantCulture));
                return true;
            case Guid identificador:
                escritor.WriteStringValue(identificador.ToString("D"));
                return true;
            case Enum enumerado:
                escritor.WriteStringValue(enumerado.ToString());
                return true;
            default:
                return false;
        }
    }

    private static bool PareceFechaIso(string texto)
    {
        // Evita convertir strings de negocio que casualmente empiecen con dígitos.
        return texto.Length >= 10
               && texto[4] == '-'
               && texto[7] == '-'
               && (texto.Length == 10 || texto[10] == 'T' || texto[10] == ' ');
    }

    internal static IMapaTiposJson? MapaDe(JsonSerializerOptions opciones)
    {
        if (opciones.Converters is null)
        {
            return null;
        }

        for (int i = 0; i < opciones.Converters.Count; i++)
        {
            switch (opciones.Converters[i])
            {
                case ConvertidorTipoPolimorfico polimorfico:
                    return polimorfico._mapa;
                case ConvertidorTiposDerivados<object> derivados:
                    return derivados.Mapa;
            }
        }

        return null;
    }

    internal static Type ResolverDesdeOpciones(JsonSerializerOptions opciones, string nombreTipo)
    {
        IMapaTiposJson? mapa = MapaDe(opciones);
        if (mapa is not null)
        {
            return mapa.Resolver(nombreTipo);
        }

        throw new JsonException($"No hay mapa de tipos registrado para resolver '{nombreTipo}'.");
    }
}

public sealed class ConvertidorTiposDerivados<TBase> : JsonConverter<TBase>
    where TBase : class
{
    private readonly IMapaTiposJson _mapa;

    public ConvertidorTiposDerivados(IMapaTiposJson mapa)
    {
        _mapa = mapa ?? throw new ArgumentNullException(nameof(mapa));
    }
    internal IMapaTiposJson Mapa => _mapa;
    internal Type Resolver(string nombreTipo) => _mapa.Resolver(nombreTipo);
    internal string NombreDe(Type tipoReal) => _mapa.NombreDe(tipoReal);
    public override TBase? Read(ref Utf8JsonReader lector, Type tipoDestino, JsonSerializerOptions opciones)
    {
        if (lector.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        using JsonDocument documento = JsonDocument.ParseValue(ref lector);
        JsonElement raiz = documento.RootElement;

        if (raiz.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException($"Se esperaba un objeto JSON para '{typeof(TBase).Name}'.");
        }

        string nombreTipo;
        if (raiz.TryGetProperty("tipo", out JsonElement marca) && marca.ValueKind == JsonValueKind.String)
        {
            nombreTipo = marca.GetString() ?? string.Empty;
        }
        else if (!raiz.TryGetProperty("idMensaje", out _) && !raiz.TryGetProperty("dato", out _) && !raiz.TryGetProperty("elementos", out _))
        {
            throw new JsonException($"Objeto de tipo '{typeof(TBase).Name}' sin discriminante \"tipo\".");
        }
        else
        {
            // Sobres antiguos sin discriminante: se reconstruye el tipo base de mensaje.
            nombreTipo = typeof(TBase).Name;
        }

        Type tipoConcreto = _mapa.Contiene(nombreTipo) ? _mapa.Resolver(nombreTipo) : typeof(TBase);
        object? instancia = raiz.Deserialize(tipoConcreto, opciones);

        if (instancia is null)
        {
            return null;
        }

        if (instancia is not TBase baseCorrecta)
        {
            throw new JsonException($"El tipo '{tipoConcreto.Name}' no deriva de '{typeof(TBase).Name}'.");
        }

        return baseCorrecta;
    }

    public override void Write(Utf8JsonWriter escritor, TBase valor, JsonSerializerOptions opciones)
    {
        if (valor is null)
        {
            escritor.WriteNullValue();
            return;
        }

        Type tipoReal = valor.GetType();
        bool esExacto = tipoReal == typeof(TBase);

        escritor.WriteStartObject();

        if (!esExacto)
        {
            escritor.WriteString("tipo", NombreDe(tipoReal));
        }

        // Serializa solo las propiedades declaradas en el tipo real (sin recursión al convertidor de la base).
        JsonSerializer.Serialize(escritor, valor, tipoReal, opciones);

        escritor.WriteEndObject();
    }
}

/// Serializa DateTime siempre en UTC ISO 8601 con sufijo Z, tanto al escribir como al leer,
/// eliminando ambigüedades entre sedes con distinta zona horaria o configuración regional.
public sealed class ConvertidorFechaUtc : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader lector, Type tipoDestino, JsonSerializerOptions opciones)
    {
        if (lector.TokenType == JsonTokenType.String)
        {
            string? texto = lector.GetString();
            if (FormatoUtc.IntentarLeer(texto, out DateTime fecha))
            {
                return fecha;
            }
        }

        return lector.GetDateTime().ToUniversalTime();
    }

    public override void Write(Utf8JsonWriter escritor, DateTime valor, JsonSerializerOptions opciones)
    {
        escritor.WriteStringValue(FormatoUtc.ATexto(valor));
    }
}
