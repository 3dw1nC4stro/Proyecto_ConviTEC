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

        // Permite leer valores de enum escritos como texto; el discriminante se resuelve aparte.
        _opciones.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: true));
    }
    public JsonSerializerOptions Opciones => _opciones;
    public string Serializar(Mensaje mensaje)
    {
        if (mensaje is null)
        {
            throw new ArgumentNullException(nameof(mensaje));
        }

        // Declarado como Mensaje para que se escriba el discriminador "tipo".
        return JsonSerializer.Serialize(mensaje, typeof(Mensaje), _opciones);
    }
    public Mensaje Deserializar(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatoMensajeInvalidoException("El mensaje llegó vacío.");
        }

        string texto = json.TrimStart('\uFEFF').Trim();
        string nombreTipo = LeerTipo(texto);

        Type? concreto = TipoDe(nombreTipo);
        if (concreto is null)
        {
            throw new FormatoMensajeInvalidoException(
                "El tipo de mensaje \"" + nombreTipo + "\" no está registrado en el contrato.");
        }

        object? leido;
        try
        {
            leido = JsonSerializer.Deserialize(texto, concreto, _opciones);
        }
        catch (JsonException ex)
        {
            throw new FormatoMensajeInvalidoException("El JSON del mensaje no se pudo interpretar: " + ex.Message, ex);
        }
        catch (NotSupportedException ex)
        {
            throw new FormatoMensajeInvalidoException("El tipo de mensaje no está registrado en el contrato: " + ex.Message, ex);
        }

        Mensaje? mensaje = leido as Mensaje;
        if (mensaje is null)
        {
            throw new FormatoMensajeInvalidoException("El JSON del mensaje se leyó como nulo o con un tipo inesperado.");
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
    private static string LeerTipo(string texto)
    {
        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(texto);
        }
        catch (JsonException ex)
        {
            throw new FormatoMensajeInvalidoException("El JSON del mensaje no se pudo interpretar: " + ex.Message, ex);
        }

        using (documento)
        {
            if (documento.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new FormatoMensajeInvalidoException("El mensaje debe ser un objeto JSON.");
            }

            foreach (JsonProperty propiedad in documento.RootElement.EnumerateObject())
            {
                if (!string.Equals(propiedad.Name, "tipo", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (propiedad.Value.ValueKind != JsonValueKind.String)
                {
                    throw new FormatoMensajeInvalidoException(
                        "El campo \"tipo\" debe ser texto (por ejemplo \"NUEVO_PRODUCTO\"), no un número.");
                }

                string? valor = propiedad.Value.GetString();
                if (string.IsNullOrWhiteSpace(valor))
                {
                    throw new FormatoMensajeInvalidoException("El campo \"tipo\" llegó vacío.");
                }

                return valor.Trim();
            }
        }

        throw new FormatoMensajeInvalidoException(
            "El mensaje no trae el campo obligatorio \"tipo\" (por ejemplo \"NUEVO_PRODUCTO\").");
    }
    private static Type? TipoDe(string nombre)
    {
        switch ((nombre ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "SOLICITUD_RESERVA":
                return typeof(SolicitudReserva);
            case "RESPUESTA_RESERVA":
                return typeof(RespuestaReserva);
            case "CONFIRMACION_PEDIDO":
                return typeof(ConfirmacionPedido);
            case "ACUSE_CONFIRMACION":
                return typeof(AcuseConfirmacion);
            case "LIBERACION_RESERVA":
                return typeof(LiberacionReserva);
            case "ACTUALIZACION_INVENTARIO":
                return typeof(ActualizacionInventario);
            case "NUEVO_PRODUCTO":
                return typeof(NuevoProducto);
            case "SOLICITUD_SINCRONIZACION":
                return typeof(SolicitudSincronizacion);
            case "RESPUESTA_SINCRONIZACION":
                return typeof(RespuestaSincronizacion);
            default:
                return null;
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
