using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Api.Mensajeria;
public sealed class SerializadorMensajes
{
    private readonly JsonSerializerOptions _opciones;

    public SerializadorMensajes(bool indentado = false)
    {
        _opciones = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            WriteIndented = indentado,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };

        // El discriminante "tipo" es un serializado como texto: este convertidor lo hace posible
        // y también permite leerlo miles de veces sin reconstruir el diccionario interno.
        _opciones.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: true));
    }
    public JsonSerializerOptions Opciones => _opciones;

    /// Serializa un mensaje concreto
    public string Serializar(Mensaje mensaje)
    {
        if (mensaje is null)
        {
            throw new ArgumentNullException(nameof(mensaje));
        }

        return JsonSerializer.Serialize(mensaje, mensaje.GetType(), _opciones);
    }

    /// Reconstruye el mensaje concreto a partir del JSON.
    public Mensaje Deserializar(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatoMensajeInvalidoException("El mensaje llegó vacío.");
        }

        Mensaje? mensaje;
        try
        {
            mensaje = JsonSerializer.Deserialize<Mensaje>(json.TrimStart('\uFEFF'), _opciones);
        }
        catch (JsonException ex)
        {
            throw new FormatoMensajeInvalidoException("El JSON del mensaje no se pudo interpretar: " + ex.Message, ex);
        }
        catch (NotSupportedException ex)
        {
            throw new FormatoMensajeInvalidoException("El tipo de mensaje no está registrado en el contrato: " + ex.Message, ex);
        }

        if (mensaje is null)
        {
            throw new FormatoMensajeInvalidoException("El JSON del mensaje se leyó como nulo.");
        }

        return mensaje;
    }

    public bool IntentarDeserializar(string json, out Mensaje? mensaje, out string motivo)
    {
        mensaje = null;
        motivo = string.Empty;

        try
        {
            mensaje = Deserializar(json);
            return true;
        }
        catch (FormatoMensajeInvalidoException ex)
        {
            motivo = ex.Message;
            return false;
        }
    }
}

public sealed class FormatoMensajeInvalidoException : Exception
{
    public FormatoMensajeInvalidoException(string mensaje)
        : base(mensaje)
    {
    }
    public FormatoMensajeInvalidoException(string mensaje, Exception interna)
        : base(mensaje, interna)
    {
    }
}
