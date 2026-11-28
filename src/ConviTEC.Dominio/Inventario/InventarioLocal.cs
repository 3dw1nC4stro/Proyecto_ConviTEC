using System;
using ConviTEC.Estructuras;

namespace ConviTEC.Dominio;

/// <summary>
/// Inventario propio de la sede y sus reservas activas.
/// Solo esta sede autoriza cambios sobre su inventario (enunciado, "Descripción y propósito").
/// </summary>
/// <remarks>
/// <para>Es lógica pura: NO persiste ni envía mensajes. Devuelve resultados y ServicioInventario
/// (fase 2) se encarga de guardar y difundir.</para>
/// <para>Dos índices AVL: los items por código de producto y las reservas activas por idReserva.
/// Una reserva sale del índice de activas cuando se confirma, se libera o expira.</para>
/// </remarks>
public sealed class InventarioLocal
{
    private readonly IIndice<ItemInventario> _items = new ArbolAVL<ItemInventario>();
    private readonly IIndice<Reserva> _reservasActivas = new ArbolAVL<Reserva>();

    public int CantidadProductos => _items.Tamano;

    public int CantidadReservasActivas => _reservasActivas.Tamano;

    // ======================== PRODUCTOS Y UNIDADES ========================

    /// <summary>Registra un producto en el inventario de la sede.</summary>
    /// <param name="versionInicial">
    /// Versión con la que nace el item (DEC-19). ServicioInventario usa la hora del momento en milisegundos:
    /// así, si se borran los datos de la sede y vuelve a empezar, sus versiones nuevas siguen siendo mayores
    /// que las que las demás sedes ya conocían, y sus cambios no se ignoran (SUP-11).
    /// </param>
    /// <returns>false si el producto ya estaba registrado.</returns>
    public bool AgregarProducto(Producto producto, int cantidadInicial = 0, long versionInicial = 0)
    {
        if (producto is null)
        {
            throw new ArgumentNullException(nameof(producto));
        }
        return _items.Insertar(producto.Codigo, new ItemInventario(producto, cantidadInicial, 0, versionInicial));
    }

    /// <summary>Reconstruye un item leído de los archivos al iniciar la sede (requisito 16).</summary>
    /// <returns>false si ya existía un item con ese código.</returns>
    public bool CargarItem(ItemInventario item)
    {
        if (item is null)
        {
            throw new ArgumentNullException(nameof(item));
        }
        return _items.Insertar(item.Codigo, item);
    }

    /// <returns>El item, o null si el producto no está registrado en esta sede.</returns>
    public ItemInventario? Buscar(string codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }
        return _items.IntentarBuscar(codigo, out var item) ? item : null;
    }

    /// <exception cref="InvalidOperationException">Si el producto no está registrado.</exception>
    public void AgregarUnidades(string codigo, int cantidad)
    {
        ItemObligatorio(codigo).AgregarUnidades(cantidad);
    }

    /// <summary>Items ordenados por código.</summary>
    public ILista<ItemInventario> ListarProductos() => _items.EnOrden();

    // ======================== RESERVAS ========================

    /// <summary>
    /// Intenta reservar. Si lo logra, la reserva queda ACEPTADA; si no, RECHAZADA.
    /// Es idempotente: si llega dos veces la misma idReserva (mensaje repetido), no reserva dos veces.
    /// </summary>
    /// <returns>true si la reserva quedó aceptada.</returns>
    public bool Reservar(Reserva reserva)
    {
        if (reserva is null)
        {
            throw new ArgumentNullException(nameof(reserva));
        }

        if (_reservasActivas.IntentarBuscar(reserva.IdReserva, out var existente))
        {
            reserva.Estado = existente.Estado;
            return true; // Ya estaba aceptada: no se vuelve a descontar del disponible.
        }

        if (reserva.Estado != EstadoReserva.SOLICITADA)
        {
            throw new InvalidOperationException(
                $"Solo se puede reservar una reserva SOLICITADA; la reserva {reserva.IdReserva} está {reserva.Estado}.");
        }

        ItemInventario? item = Buscar(reserva.CodigoProducto);
        if (item is null || reserva.Cantidad > item.Disponible())
        {
            reserva.Estado = EstadoReserva.RECHAZADA;
            return false;
        }

        item.Reservar(reserva.Cantidad);
        reserva.Estado = EstadoReserva.ACEPTADA;
        _reservasActivas.Insertar(reserva.IdReserva, reserva);
        return true;
    }

    /// <summary>Reconstruye una reserva activa leída de los archivos. No vuelve a apartar unidades,
    /// porque el item ya se guardó con su CantidadReservada.</summary>
    public bool CargarReserva(Reserva reserva)
    {
        if (reserva is null)
        {
            throw new ArgumentNullException(nameof(reserva));
        }
        if (reserva.Estado != EstadoReserva.ACEPTADA)
        {
            return false; // Solo las aceptadas están activas.
        }
        return _reservasActivas.Insertar(reserva.IdReserva, reserva);
    }

    /// <summary>Cancela la reserva y devuelve las unidades al disponible.</summary>
    /// <returns>false si la reserva no está activa (no existe o ya terminó).</returns>
    public bool LiberarReserva(string idReserva)
    {
        Reserva? reserva = ReservaActiva(idReserva);
        if (reserva is null)
        {
            return false;
        }

        ItemObligatorio(reserva.CodigoProducto).Liberar(reserva.Cantidad);
        reserva.Estado = EstadoReserva.LIBERADA;
        _reservasActivas.Eliminar(idReserva);
        return true;
    }

    /// <summary>Descuenta definitivamente las unidades reservadas (pedido confirmado, DEC-07).</summary>
    /// <returns>false si la reserva no está activa (por ejemplo, ya expiró).</returns>
    public bool ConfirmarDescuento(string idReserva)
    {
        Reserva? reserva = ReservaActiva(idReserva);
        if (reserva is null)
        {
            return false;
        }

        ItemObligatorio(reserva.CodigoProducto).Descontar(reserva.Cantidad);
        reserva.Estado = EstadoReserva.CONFIRMADA;
        _reservasActivas.Eliminar(idReserva);
        return true;
    }

    /// <summary>
    /// Libera las reservas aceptadas que llevan al menos <paramref name="segundos"/> sin confirmarse (DEC-09: 60 s).
    /// </summary>
    /// <returns>Las reservas que expiraron, para que el servicio difunda el nuevo disponible.</returns>
    public ILista<Reserva> ExpirarReservas(int segundos, DateTime ahora)
    {
        if (segundos <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(segundos), "El plazo debe ser mayor que 0 segundos.");
        }

        // Paso 1: identificar las vencidas. Paso 2: quitarlas.
        // No se elimina del árbol mientras se recorre.
        var vencidas = new ListaArreglo<Reserva>();
        _reservasActivas.EnOrden().Recorrer(reserva =>
        {
            if (reserva.HaExpirado(segundos, ahora))
            {
                vencidas.Agregar(reserva);
            }
        });

        vencidas.Recorrer(reserva =>
        {
            ItemObligatorio(reserva.CodigoProducto).Liberar(reserva.Cantidad);
            reserva.Estado = EstadoReserva.EXPIRADA;
            _reservasActivas.Eliminar(reserva.IdReserva);
        });

        return vencidas;
    }

    /// <returns>La reserva activa con ese id, o null si no existe o ya terminó.</returns>
    public Reserva? BuscarReservaActiva(string idReserva) => ReservaActiva(idReserva);

    /// <summary>Reservas activas ordenadas por idReserva (para persistirlas).</summary>
    public ILista<Reserva> ListarReservasActivas() => _reservasActivas.EnOrden();

    // ======================== EXPORTAR PARA EL INVENTARIO GLOBAL ========================

    /// <summary>Disponible y versión de todos los productos (respuesta a una sincronización).</summary>
    public ILista<ExistenciaDto> ExportarExistencias()
    {
        var resultado = new ListaArreglo<ExistenciaDto>();
        _items.EnOrden().Recorrer(item =>
            resultado.Agregar(new ExistenciaDto(item.Codigo, item.Disponible(), item.Version)));
        return resultado;
    }

    /// <summary>Disponible y versión de un producto (para difundir un solo cambio).</summary>
    /// <returns>null si el producto no está registrado.</returns>
    public ExistenciaDto? ExistenciaDe(string codigo)
    {
        ItemInventario? item = Buscar(codigo);
        return item is null ? null : new ExistenciaDto(item.Codigo, item.Disponible(), item.Version);
    }

    // ======================== AUXILIARES ========================

    private ItemInventario ItemObligatorio(string codigo)
    {
        return Buscar(codigo)
            ?? throw new InvalidOperationException($"El producto '{codigo}' no está registrado en el inventario de esta sede.");
    }

    private Reserva? ReservaActiva(string idReserva)
    {
        if (string.IsNullOrWhiteSpace(idReserva))
        {
            return null;
        }
        return _reservasActivas.IntentarBuscar(idReserva, out var reserva) ? reserva : null;
    }
}
