using System;

namespace ConviTEC.Dominio;

/// <summary>
/// Producto que comercializa ConviTEC. Es inmutable: el precio es global y no varía (DEC-18),
/// y el código no cambia nunca porque es la clave del AVL del catálogo.
/// </summary>
public sealed class Producto
{
    public Producto(string codigo, string nombre, string descripcion, string categoria, double precio)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            throw new ArgumentException("El código del producto es obligatorio.", nameof(codigo));
        }
        if (string.IsNullOrWhiteSpace(nombre))
        {
            throw new ArgumentException("El nombre del producto es obligatorio.", nameof(nombre));
        }
        if (string.IsNullOrWhiteSpace(categoria))
        {
            throw new ArgumentException("La categoría del producto es obligatoria.", nameof(categoria));
        }
        if (double.IsNaN(precio) || double.IsInfinity(precio) || precio <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(precio), "El precio debe ser un número mayor que 0.");
        }

        Codigo = codigo.Trim();
        Nombre = nombre.Trim();
        Descripcion = descripcion?.Trim() ?? string.Empty; // La descripción es opcional.
        Categoria = categoria.Trim();
        Precio = precio;
    }

    public string Codigo { get; }

    public string Nombre { get; }

    public string Descripcion { get; }

    public string Categoria { get; }

    public double Precio { get; }

    public override string ToString() => $"{Codigo} - {Nombre}";
}
