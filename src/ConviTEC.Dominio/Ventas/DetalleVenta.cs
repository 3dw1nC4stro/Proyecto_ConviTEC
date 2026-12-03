using System;

namespace ConviTEC.Dominio;
public sealed class DetalleVenta
{
    public DetalleVenta(string codigoProducto, int cantidad, double precioUnitario)
    {
        if (string.IsNullOrWhiteSpace(codigoProducto))
        {
            throw new ArgumentException("El código del producto es obligatorio.", nameof(codigoProducto));
        }
        if (cantidad <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad vendida debe ser mayor que 0.");
        }
        if (double.IsNaN(precioUnitario) || double.IsInfinity(precioUnitario) || precioUnitario <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(precioUnitario), "El precio unitario debe ser un número mayor que 0.");
        }

        CodigoProducto = codigoProducto.Trim();
        Cantidad = cantidad;
        PrecioUnitario = precioUnitario;
    }

    public string CodigoProducto { get; }
    public int Cantidad { get; }
    public double PrecioUnitario { get; }
    public double Subtotal() => Cantidad * PrecioUnitario;
    public override string ToString() => $"{CodigoProducto} x{Cantidad} @ {PrecioUnitario:0.00} = {Subtotal():0.00}";
}
