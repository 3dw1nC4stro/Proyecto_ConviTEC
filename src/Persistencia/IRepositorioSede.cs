namespace Persistencia;
public interface IRepositorioSede<TProducto, TItemInventario, TReserva, TPedido, TVenta, TRecorrido>
    where TProducto : class
    where TItemInventario : class
    where TReserva : class
    where TPedido : class
    where TVenta : class
    where TRecorrido : class
{
    string CodigoSede { get; }
    string DirectorioDatos { get; }

    // ---------------- Productos ----------------
    void GuardarProductos(TProducto[] productos);
    TProducto[] CargarProductos();

    // ---------------- Inventario ----------------
    void GuardarInventario(TItemInventario[] items);
    TItemInventario[] CargarInventario();

    // ---------------- Reservas ----------------
    void GuardarReservas(TReserva[] reservas);
    TReserva[] CargarReservas();

    // ---------------- Pedidos ----------------

    void GuardarPedidos(TPedido[] pedidos);
    TPedido[] CargarPedidos();

    // ---------------- Ventas ----------------
    void GuardarVentas(TVenta[] ventas);
    TVenta[] CargarVentas();

    // ---------------- Recorridos ----------------
    void GuardarRecorridos(TRecorrido[] recorridos);
    TRecorrido[] CargarRecorridos();

    // ---------------- Deduplicación de mensajes ----------------
    void GuardarMensajesProcesados(string[] ids);
    string[] CargarMensajesProcesados();

    // ---------------- Utilidades ----------------
    bool ExisteAlgunArchivo();
    void BorrarTodo();
}