using System;

namespace ConviTEC.Dominio;

/// <summary>
/// Existencias de UN producto en esta sede.
/// El propio item protege su invariante: 0 ≤ CantidadReservada ≤ Cantidad.
/// Nadie de afuera puede modificar las cantidades directamente; solo con estos métodos.
/// </summary>
/// <remarks>
/// Disponible = Cantidad − CantidadReservada. Las unidades reservadas siguen físicamente en la sede,
/// pero ya están comprometidas con un pedido y no se pueden ofrecer a otro.
/// Version sube en cada cambio: las demás sedes la usan para ignorar actualizaciones viejas (DEC-19).
/// </remarks>
public sealed class ItemInventario
{
    /// <summary>Crea un item. Los parámetros opcionales sirven para reconstruirlo desde los archivos (requisito 16).</summary>
    public ItemInventario(Producto producto, int cantidad = 0, int cantidadReservada = 0, long version = 0)
    {
        if (producto is null)
        {
            throw new ArgumentNullException(nameof(producto));
        }
        if (cantidad < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad no puede ser negativa.");
        }
        if (cantidadReservada < 0 || cantidadReservada > cantidad)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidadReservada),
                "La cantidad reservada debe estar entre 0 y la cantidad total.");
        }
        if (version < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(version), "La versión no puede ser negativa.");
        }

        Producto = producto;
        Cantidad = cantidad;
        CantidadReservada = cantidadReservada;
        Version = version;
    }

    public Producto Producto { get; }

    public string Codigo => Producto.Codigo;

    public int Cantidad { get; private set; }

    public int CantidadReservada { get; private set; }

    public long Version { get; private set; }

    public int Disponible() => Cantidad - CantidadReservada;

    /// <summary>Incorpora unidades nuevas al inventario (Evaluación, Gestión de productos, punto 2).</summary>
    public void AgregarUnidades(int unidades)
    {
        ValidarPositivo(unidades);
        Cantidad += unidades;
        Version++;
    }

    /// <summary>Compromete unidades para un pedido. Siguen en la sede, pero ya no están disponibles.</summary>
    public void Reservar(int unidades)
    {
        ValidarPositivo(unidades);
        if (unidades > Disponible())
        {
            throw new InvalidOperationException(
                $"No hay suficiente disponible de {Codigo}: se piden {unidades} y hay {Disponible()}.");
        }
        CantidadReservada += unidades;
        Version++;
    }

    /// <summary>Devuelve unidades reservadas al disponible (pedido cancelado o reserva vencida).</summary>
    public void Liberar(int unidades)
    {
        ValidarPositivo(unidades);
        if (unidades > CantidadReservada)
        {
            throw new InvalidOperationException(
                $"No se pueden liberar {unidades} de {Codigo}: solo hay {CantidadReservada} reservadas.");
        }
        CantidadReservada -= unidades;
        Version++;
    }

    /// <summary>
    /// Descuenta definitivamente unidades que estaban reservadas (pedido confirmado, DEC-07).
    /// Baja la cantidad total y la reservada; el disponible no cambia porque ya estaban apartadas.
    /// </summary>
    public void Descontar(int unidades)
    {
        ValidarPositivo(unidades);
        if (unidades > CantidadReservada)
        {
            throw new InvalidOperationException(
                $"No se pueden descontar {unidades} de {Codigo}: solo hay {CantidadReservada} reservadas.");
        }
        Cantidad -= unidades;
        CantidadReservada -= unidades;
        Version++;
    }

    private static void ValidarPositivo(int unidades)
    {
        if (unidades <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unidades), "La cantidad de unidades debe ser mayor que 0.");
        }
    }
}
