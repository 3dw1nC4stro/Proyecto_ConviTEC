using System;

namespace Api.Mensajeria;
public static class RegistroMensajes
{
    public const string CabeceraTipo = "x-convitec-tipo";
    public const string CabeceraIdMensaje = "x-convitec-id";
    public const string CabeceraSedeOrigen = "x-convitec-sede";
    public const string CabeceraTipoMensaje = "x-convitec-tipo-mensaje";
    public static string ColaDe(string codigoSede) => "convitec.sede." + (codigoSede ?? string.Empty).Trim().ToUpperInvariant();
    public static string ClaveSede(string codigoSede) => "sede." + (codigoSede ?? string.Empty).Trim().ToUpperInvariant();
    public const string ClaveDifusion = "difusion";
    public static string ClaveDifusionDe(string codigoSede) => ClaveDifusion + "." + (codigoSede ?? string.Empty).Trim().ToUpperInvariant();
    public const string PatronDifusion = ClaveDifusion + ".*";
    public static string ExchangePorDefecto => "convitec";
    public static string NombreTipo(Mensaje mensaje)
    {
        if (mensaje is null)
        {
            throw new ArgumentNullException(nameof(mensaje));
        }

        return mensaje.GetType().Name;
    }
}
