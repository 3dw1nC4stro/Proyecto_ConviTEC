using System;
using System.IO;

namespace Persistencia;
public sealed class RepositorioSedeJson<TProducto, TItemInventario, TReserva, TPedido, TVenta, TRecorrido>
    : IRepositorioSede<TProducto, TItemInventario, TReserva, TPedido, TVenta, TRecorrido>, IRegistroProcesados
    where TProducto : class
    where TItemInventario : class
    where TReserva : class
    where TPedido : class
    where TVenta : class
    where TRecorrido : class
{
    public const string ArchivoProductos = "productos.json";
    public const string ArchivoInventario = "inventario.json";
    public const string ArchivoReservas = "reservas.json";
    public const string ArchivoPedidos = "pedidos.json";
    public const string ArchivoVentas = "ventas.json";
    public const string ArchivoRecorridos = "recorridos.json";
    public const string ArchivoMensajesProcesados = "mensajesProcesados.json";

    private static readonly string[] NombresArchivos =
    {
        ArchivoProductos,
        ArchivoInventario,
        ArchivoReservas,
        ArchivoPedidos,
        ArchivoVentas,
        ArchivoRecorridos,
        ArchivoMensajesProcesados
    };

    private readonly IRepositorio<TProducto> _productos;
    private readonly IRepositorio<TItemInventario> _inventario;
    private readonly IRepositorio<TReserva> _reservas;
    private readonly IRepositorio<TPedido> _pedidos;
    private readonly IRepositorio<TVenta> _ventas;
    private readonly IRepositorio<TRecorrido> _recorridos;
    private readonly IRepositorio<TextoPersistido> _mensajesProcesados;
    public RepositorioSedeJson(
        string codigoSede,
        string directorioDatos,
        ISerializadorJson serializador,
        Func<TProducto, string> claveProducto,
        Func<TItemInventario, string> claveItemInventario,
        Func<TReserva, string> claveReserva,
        Func<TPedido, string> clavePedido,
        Func<TVenta, string> claveVenta,
        Func<TRecorrido, string> claveRecorrido,
        Action<string, string?>? registro = null)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de sede es obligatorio.", nameof(codigoSede));
        }

        if (string.IsNullOrWhiteSpace(directorioDatos))
        {
            throw new ArgumentException("El directorio de datos es obligatorio.", nameof(directorioDatos));
        }

        if (serializador is null)
        {
            throw new ArgumentNullException(nameof(serializador));
        }

        CodigoSede = codigoSede.Trim().ToUpperInvariant();
        DirectorioDatos = Path.GetFullPath(directorioDatos);
        Directory.CreateDirectory(DirectorioDatos);

        _productos = new RepositorioJson<TProducto>(
            RutaDe(ArchivoProductos), serializador, claveProducto, "productos", null, registro);
        _inventario = new RepositorioJson<TItemInventario>(
            RutaDe(ArchivoInventario), serializador, claveItemInventario, "inventario", null, registro);
        _reservas = new RepositorioJson<TReserva>(
            RutaDe(ArchivoReservas), serializador, claveReserva, "reservas", null, registro);
        _pedidos = new RepositorioJson<TPedido>(
            RutaDe(ArchivoPedidos), serializador, clavePedido, "pedidos", null, registro);
        _ventas = new RepositorioJson<TVenta>(
            RutaDe(ArchivoVentas), serializador, claveVenta, "ventas", null, registro);
        _recorridos = new RepositorioJson<TRecorrido>(
            RutaDe(ArchivoRecorridos), serializador, claveRecorrido, "recorridos", null, registro);
        _mensajesProcesados = new RepositorioJson<TextoPersistido>(
            RutaDe(ArchivoMensajesProcesados), serializador, t => t.Id, "mensajesProcesados", null, registro);
    }

    public string CodigoSede { get; }
    public string DirectorioDatos { get; }
    public string RutaArchivoMensajesProcesados => _mensajesProcesados.RutaArchivo;
    public void GuardarProductos(TProducto[] productos) => _productos.Guardar(productos ?? Array.Empty<TProducto>());
    public TProducto[] CargarProductos() => _productos.Cargar();
    public void GuardarInventario(TItemInventario[] items) => _inventario.Guardar(items ?? Array.Empty<TItemInventario>());
    public TItemInventario[] CargarInventario() => _inventario.Cargar();
    public void GuardarReservas(TReserva[] reservas) => _reservas.Guardar(reservas ?? Array.Empty<TReserva>());
    public TReserva[] CargarReservas() => _reservas.Cargar();
    public void GuardarPedidos(TPedido[] pedidos) => _pedidos.Guardar(pedidos ?? Array.Empty<TPedido>());
    public TPedido[] CargarPedidos() => _pedidos.Cargar();
    public void GuardarVentas(TVenta[] ventas) => _ventas.Guardar(ventas ?? Array.Empty<TVenta>());
    public TVenta[] CargarVentas() => _ventas.Cargar();
    public void GuardarRecorridos(TRecorrido[] recorridos) => _recorridos.Guardar(recorridos ?? Array.Empty<TRecorrido>());
    public TRecorrido[] CargarRecorridos() => _recorridos.Cargar();
    public void GuardarMensajesProcesados(string[] ids)
    {
        string[] seguro = ids ?? Array.Empty<string>();
        TextoPersistido[] documentos = new TextoPersistido[seguro.Length];
        for (int i = 0; i < seguro.Length; i++)
        {
            documentos[i] = new TextoPersistido { Id = seguro[i] };
        }

        _mensajesProcesados.Guardar(documentos);
    }

    public string[] CargarMensajesProcesados()
    {
        TextoPersistido[] documentos = _mensajesProcesados.Cargar();
        string[] ids = new string[documentos.Length];
        for (int i = 0; i < documentos.Length; i++)
        {
            ids[i] = documentos[i].Id;
        }

        return ids;
    }

    public bool ExisteAlgunArchivo()
    {
        for (int i = 0; i < NombresArchivos.Length; i++)
        {
            if (File.Exists(RutaDe(NombresArchivos[i])))
            {
                return true;
            }
        }

        return false;
    }

    public void BorrarTodo()
    {
        Borrar(_productos);
        Borrar(_inventario);
        Borrar(_reservas);
        Borrar(_pedidos);
        Borrar(_ventas);
        Borrar(_recorridos);
        Borrar(_mensajesProcesados);
    }
    public string RutaDe(string nombreArchivo) => Path.Combine(DirectorioDatos, nombreArchivo);

    private static void Borrar<T>(IRepositorio<T> repositorio) where T : class
    {
        repositorio.Borrar();
    }
    public sealed class TextoPersistido : IIdentificablePersistido
    {
        public string Id { get; set; } = string.Empty;

        public string ClavePersistida => Id;
    }
}
