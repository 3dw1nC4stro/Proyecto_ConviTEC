using System;

namespace ConviTEC.Dominio;

/// <summary>
/// Ciclo de vida de una reserva:
/// SOLICITADA → ACEPTADA → CONFIRMADA (se descuenta el inventario)
///                       → LIBERADA   (se canceló el pedido)
///                       → EXPIRADA   (venció el plazo de 60 s, DEC-09)
/// SOLICITADA → RECHAZADA (no había producto o disponible suficiente)
/// </summary>
public enum EstadoReserva
{
    SOLICITADA,
    ACEPTADA,
    RECHAZADA,
    CONFIRMADA,
    LIBERADA,
    EXPIRADA
}

/// <summary>
/// Unidades de un producto apartadas en ESTA sede (la proveedora) para un pedido de otra sede o de ella misma.
/// </summary>
public sealed class Reserva
{
    /// <param name="fechaCreacion">
    /// Momento en que la sede proveedora registró la reserva, según SU propio reloj.
    /// Se usa el reloj local para que la diferencia de hora entre computadoras no afecte la expiración.
    /// </param>
    /// <param name="estado">Opcional: solo para reconstruir reservas desde los archivos.</param>
    public Reserva(string idReserva, string idPedido, string sedeSolicitante, string codigoProducto,
                   int cantidad, DateTime fechaCreacion, EstadoReserva estado = EstadoReserva.SOLICITADA)
    {
        if (string.IsNullOrWhiteSpace(idReserva))
        {
            throw new ArgumentException("El id de la reserva es obligatorio.", nameof(idReserva));
        }
        if (string.IsNullOrWhiteSpace(idPedido))
        {
            throw new ArgumentException("El id del pedido es obligatorio.", nameof(idPedido));
        }
        if (string.IsNullOrWhiteSpace(sedeSolicitante))
        {
            throw new ArgumentException("La sede solicitante es obligatoria.", nameof(sedeSolicitante));
        }
        if (string.IsNullOrWhiteSpace(codigoProducto))
        {
            throw new ArgumentException("El código de producto es obligatorio.", nameof(codigoProducto));
        }
        if (cantidad <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad reservada debe ser mayor que 0.");
        }

        IdReserva = idReserva;
        IdPedido = idPedido;
        SedeSolicitante = sedeSolicitante;
        CodigoProducto = codigoProducto;
        Cantidad = cantidad;
        FechaCreacion = fechaCreacion;
        Estado = estado;
    }

    public string IdReserva { get; }

    public string IdPedido { get; }

    public string SedeSolicitante { get; }

    public string CodigoProducto { get; }

    public int Cantidad { get; }

    public DateTime FechaCreacion { get; }

    /// <summary>Solo InventarioLocal cambia el estado (internal set).</summary>
    public EstadoReserva Estado { get; internal set; }

    /// <summary>Solo una reserva ACEPTADA puede vencer. La hora se recibe como parámetro para poder probarlo.</summary>
    public bool HaExpirado(int segundos, DateTime ahora)
    {
        return Estado == EstadoReserva.ACEPTADA && (ahora - FechaCreacion).TotalSeconds >= segundos;
    }
}
