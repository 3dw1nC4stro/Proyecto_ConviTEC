using System;
using System.Text.Json.Serialization;

namespace ConviTEC.Dominio;
public sealed class DetallePedido
{
    public DetallePedido(Producto producto, int cantidad, string sedeProveedora,
                         string idReserva = "", EstadoReserva estadoReserva = EstadoReserva.SOLICITADA)
    {
        if (producto is null)
        {
            throw new ArgumentNullException(nameof(producto));
        }
        if (cantidad <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad del detalle debe ser mayor que 0.");
        }
        if (string.IsNullOrWhiteSpace(sedeProveedora))
        {
            throw new ArgumentException("La sede proveedora es obligatoria.", nameof(sedeProveedora));
        }
        if (!Enum.IsDefined(typeof(EstadoReserva), estadoReserva))
        {
            throw new ArgumentOutOfRangeException(nameof(estadoReserva), $"El estado de reserva '{estadoReserva}' no es válido.");
        }
        if (estadoReserva != EstadoReserva.SOLICITADA && string.IsNullOrWhiteSpace(idReserva))
        {
            throw new ArgumentException(
                "Una reserva que no está SOLICITADA debe tener idReserva: es la clave con la que la sede proveedora la confirmará o liberará.",
                nameof(idReserva));
        }

        Producto = producto;
        Cantidad = cantidad;
        SedeProveedora = sedeProveedora.Trim().ToUpperInvariant();
        IdReserva = idReserva?.Trim() ?? string.Empty;
        EstadoReserva = estadoReserva;
    }

    public Producto Producto { get; }
    public string CodigoProducto => Producto.Codigo;
    public int Cantidad { get; }
    public double PrecioUnitario => Producto.Precio;
    public string SedeProveedora { get; }
    [JsonInclude]
    public string IdReserva { get; private set; }
    [JsonInclude]
    public EstadoReserva EstadoReserva { get; private set; }
    public double Subtotal() => Cantidad * PrecioUnitario;
    public void RegistrarReserva(string idReserva)
    {
        if (string.IsNullOrWhiteSpace(idReserva))
        {
            throw new ArgumentException("El id de la reserva es obligatorio.", nameof(idReserva));
        }

        string limpio = idReserva.Trim();
        if (IdReserva.Length > 0 && !string.Equals(IdReserva, limpio, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"La línea de {CodigoProducto} en {SedeProveedora} ya tiene la reserva '{IdReserva}'; no se puede reemplazar por '{limpio}'.");
        }

        IdReserva = limpio;
        EstadoReserva = EstadoReserva.SOLICITADA;
    }
    public void CambiarEstadoReserva(EstadoReserva nuevo)
    {
        if (!Enum.IsDefined(typeof(EstadoReserva), nuevo))
        {
            throw new ArgumentOutOfRangeException(nameof(nuevo), $"El estado de reserva '{nuevo}' no es válido.");
        }
        if (nuevo == EstadoReserva.SOLICITADA)
        {
            return; // Ya está solicitada: no hay nada que cambiar.
        }
        if (string.IsNullOrWhiteSpace(IdReserva))
        {
            throw new InvalidOperationException(
                $"La línea de {CodigoProducto} en {SedeProveedora} no tiene reserva emitida: no se puede pasar a {nuevo}.");
        }
        if (EstadoReserva != EstadoReserva.SOLICITADA && EstadoReserva != EstadoReserva.ACEPTADA)
        {
            throw new InvalidOperationException(
                $"La reserva '{IdReserva}' ya terminó ({EstadoReserva}): no se puede pasar a {nuevo}.");
        }

        EstadoReserva = nuevo;
    }

    public override string ToString() =>
        $"{CodigoProducto} x{Cantidad} desde {SedeProveedora} ({EstadoReserva})" + (IdReserva.Length > 0 ? " [" + IdReserva + "]" : string.Empty);
}
