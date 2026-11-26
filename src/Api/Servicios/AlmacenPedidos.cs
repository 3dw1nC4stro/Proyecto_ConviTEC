using System;
using System.IO;
using ConviTEC.Dominio;
using Persistencia;

namespace Api.Servicios;
public interface IAlmacenPedidos
{
    string DirectorioDatos { get; }
    Pedido[] CargarPedidos();
    void GuardarPedidos(Pedido[] pedidos);
    Venta[] CargarVentas();
    void GuardarVentas(Venta[] ventas);
}

public sealed class AlmacenPedidosJson : IAlmacenPedidos
{
    public const string ArchivoPedidos = "pedidos.json";
    public const string ArchivoVentas = "ventas.json";
    private readonly IRepositorio<Pedido> _pedidos;
    private readonly IRepositorio<Venta> _ventas;
    public AlmacenPedidosJson(string directorioDatos, ISerializadorJson serializador, Action<string, string?>? registro = null)
    {
        if (string.IsNullOrWhiteSpace(directorioDatos))
        {
            throw new ArgumentException("El directorio de datos es obligatorio.", nameof(directorioDatos));
        }
        if (serializador is null)
        {
            throw new ArgumentNullException(nameof(serializador));
        }

        DirectorioDatos = Path.GetFullPath(directorioDatos);
        Directory.CreateDirectory(DirectorioDatos);

        _pedidos = new RepositorioJson<Pedido>(
            Path.Combine(DirectorioDatos, ArchivoPedidos), serializador, pedido => pedido.Id, "pedidos", registro: registro);
        _ventas = new RepositorioJson<Venta>(
            Path.Combine(DirectorioDatos, ArchivoVentas), serializador, venta => venta.Id, "ventas", registro: registro);
    }

    public string DirectorioDatos { get; }
    public string RutaArchivoPedidos => _pedidos.RutaArchivo;
    public string RutaArchivoVentas => _ventas.RutaArchivo;
    public Pedido[] CargarPedidos() => _pedidos.Cargar();
    public void GuardarPedidos(Pedido[] pedidos) => _pedidos.Guardar(pedidos ?? Array.Empty<Pedido>());
    public Venta[] CargarVentas() => _ventas.Cargar();
    public void GuardarVentas(Venta[] ventas) => _ventas.Guardar(ventas ?? Array.Empty<Venta>());
}

public sealed class AlmacenPedidosMemoria : IAlmacenPedidos
{
    private Pedido[] _pedidos = Array.Empty<Pedido>();
    private Venta[] _ventas = Array.Empty<Venta>();
    public AlmacenPedidosMemoria(string directorioDatos = "memoria")
    {
        DirectorioDatos = string.IsNullOrWhiteSpace(directorioDatos) ? "memoria" : directorioDatos;
    }
    public string DirectorioDatos { get; }
    public Pedido[] CargarPedidos() => _pedidos;
    public void GuardarPedidos(Pedido[] pedidos) => _pedidos = pedidos ?? Array.Empty<Pedido>();
    public Venta[] CargarVentas() => _ventas;
    public void GuardarVentas(Venta[] ventas) => _ventas = ventas ?? Array.Empty<Venta>();
}
