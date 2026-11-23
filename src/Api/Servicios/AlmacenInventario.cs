using System;
using System.IO;
using ConviTEC.Dominio;
using Persistencia;

namespace Api.Servicios;

/// <summary>Lo que ServicioInventario necesita guardar y leer. Permite probarlo sin archivos.</summary>
public interface IAlmacenInventario
{
    Producto[] CargarProductos();

    void GuardarProductos(Producto[] productos);

    ItemInventario[] CargarInventario();

    void GuardarInventario(ItemInventario[] items);

    Reserva[] CargarReservas();

    void GuardarReservas(Reserva[] reservas);
}

/// <summary>
/// Guarda catálogo, inventario y reservas en datos/&lt;SEDE&gt;/ con los repositorios JSON de C
/// (escritura atómica y respaldo de archivos corruptos).
/// </summary>
public sealed class AlmacenInventarioJson : IAlmacenInventario
{
    private readonly IRepositorio<Producto> _productos;
    private readonly IRepositorio<ItemInventario> _inventario;
    private readonly IRepositorio<Reserva> _reservas;

    public AlmacenInventarioJson(string directorioDatos, ISerializadorJson serializador, Action<string, string?>? registro = null)
    {
        if (string.IsNullOrWhiteSpace(directorioDatos))
        {
            throw new ArgumentException("El directorio de datos es obligatorio.", nameof(directorioDatos));
        }
        if (serializador is null)
        {
            throw new ArgumentNullException(nameof(serializador));
        }

        Directory.CreateDirectory(directorioDatos);
        _productos = new RepositorioJson<Producto>(Path.Combine(directorioDatos, "productos.json"), serializador, p => p.Codigo, "productos", registro: registro);
        _inventario = new RepositorioJson<ItemInventario>(Path.Combine(directorioDatos, "inventario.json"), serializador, i => i.Codigo, "inventario", registro: registro);
        _reservas = new RepositorioJson<Reserva>(Path.Combine(directorioDatos, "reservas.json"), serializador, r => r.IdReserva, "reservas", registro: registro);
    }

    public Producto[] CargarProductos() => _productos.Cargar();

    public void GuardarProductos(Producto[] productos) => _productos.Guardar(productos ?? Array.Empty<Producto>());

    public ItemInventario[] CargarInventario() => _inventario.Cargar();

    public void GuardarInventario(ItemInventario[] items) => _inventario.Guardar(items ?? Array.Empty<ItemInventario>());

    public Reserva[] CargarReservas() => _reservas.Cargar();

    public void GuardarReservas(Reserva[] reservas) => _reservas.Guardar(reservas ?? Array.Empty<Reserva>());
}

/// <summary>Almacén en memoria para pruebas: conserva lo último que se guardó.</summary>
public sealed class AlmacenInventarioMemoria : IAlmacenInventario
{
    private Producto[] _productos = Array.Empty<Producto>();
    private ItemInventario[] _items = Array.Empty<ItemInventario>();
    private Reserva[] _reservas = Array.Empty<Reserva>();

    public Producto[] CargarProductos() => _productos;

    public void GuardarProductos(Producto[] productos) => _productos = productos ?? Array.Empty<Producto>();

    public ItemInventario[] CargarInventario() => _items;

    public void GuardarInventario(ItemInventario[] items) => _items = items ?? Array.Empty<ItemInventario>();

    public Reserva[] CargarReservas() => _reservas;

    public void GuardarReservas(Reserva[] reservas) => _reservas = reservas ?? Array.Empty<Reserva>();
}
