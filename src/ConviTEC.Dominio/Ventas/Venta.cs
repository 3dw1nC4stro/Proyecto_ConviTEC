using System;
using System.Text.Json.Serialization;

namespace ConviTEC.Dominio;
public sealed class Venta
{
    public Venta(string id, string idPedido, string idSalida, DateTime fecha, string codigoSede)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("El id de la venta es obligatorio.", nameof(id));
        }
        if (string.IsNullOrWhiteSpace(idPedido))
        {
            throw new ArgumentException("El id del pedido es obligatorio.", nameof(idPedido));
        }
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de sede es obligatorio.", nameof(codigoSede));
        }
        if (fecha == default)
        {
            throw new ArgumentOutOfRangeException(nameof(fecha), "La fecha de la venta es obligatoria.");
        }

        Id = id.Trim();
        IdPedido = idPedido.Trim();
        IdSalida = idSalida?.Trim() ?? string.Empty;
        Fecha = DateTime.SpecifyKind(fecha, DateTimeKind.Utc);
        CodigoSede = codigoSede.Trim().ToUpperInvariant();
    }

    public string Id { get; }
    public string IdPedido { get; }
    public string IdSalida { get; }
    public DateTime Fecha { get; }
    public string CodigoSede { get; }
    [JsonInclude]
    public DetalleVenta[] Detalles { get; private set; } = Array.Empty<DetalleVenta>();
    public double MontoTotal => CalcularTotal();
    public bool EstaVacia => Detalles.Length == 0;
    public void AgregarDetalle(DetalleVenta detalle)
    {
        if (detalle is null)
        {
            throw new ArgumentNullException(nameof(detalle));
        }

        DetalleVenta[] nuevos = new DetalleVenta[Detalles.Length + 1];
        Array.Copy(Detalles, nuevos, Detalles.Length);
        nuevos[Detalles.Length] = detalle;
        Detalles = nuevos;
    }
    public double CalcularTotal()
    {
        double total = 0;
        for (int i = 0; i < Detalles.Length; i++)
        {
            total += Detalles[i].Subtotal();
        }
        return total;
    }

    public int UnidadesVendidas()
    {
        int total = 0;
        for (int i = 0; i < Detalles.Length; i++)
        {
            total += Detalles[i].Cantidad;
        }
        return total;
    }
    public override string ToString() =>
        $"{Id} (pedido {IdPedido}, {CodigoSede}) {Fecha:yyyy-MM-dd HH:mm:ss} total {CalcularTotal():0.00}";
}
