using System;
using ConviTEC.Estructuras;

namespace ConviTEC.Dominio;
public sealed class GestorPedidos
{
    private readonly IIndice<Pedido> _enEspera = new ArbolAVL<Pedido>();
    private readonly ILista<Pedido> _pendientesEntrega = new ListaArreglo<Pedido>();
    private readonly IIndice<Pedido> _historial = new ArbolAVL<Pedido>();
    private readonly Action<string, string?>? _registro;
    public GestorPedidos(Action<string, string?>? registro = null)
    {
        _registro = registro;
    }
    public int CantidadEnEspera => _enEspera.Tamano;
    public int CantidadPendientesEntrega => _pendientesEntrega.Tamano;
    public int CantidadHistorial => _historial.Tamano;
    public int Cantidad => _enEspera.Tamano + _pendientesEntrega.Tamano + _historial.Tamano;
    public bool EstaVacio => Cantidad == 0;
    public void AgregarEnEspera(Pedido pedido)
    {
        if (pedido is null)
        {
            throw new ArgumentNullException(nameof(pedido));
        }
        if (pedido.Estado != EstadoPedido.PENDIENTE_RESERVA)
        {
            throw new InvalidOperationException(
                $"Solo se agrega a la espera un pedido PENDIENTE_RESERVA; el pedido {pedido.Id} está {pedido.Estado}.");
        }
        if (Buscar(pedido.Id) is not null)
        {
            throw new InvalidOperationException($"Ya existe un pedido con el id '{pedido.Id}'.");
        }

        _enEspera.Insertar(pedido.Id, pedido);
    }
    public bool Aceptar(string idPedido)
    {
        Pedido? pedido = BuscarEnEspera(idPedido);
        if (pedido is null)
        {
            return false;
        }
        if (!pedido.TodasReservasAceptadas())
        {
            throw new InvalidOperationException(
                $"El pedido {pedido.Id} no puede confirmarse: tiene líneas cuya reserva no fue aceptada (ni confirmada).");
        }

        pedido.CambiarEstado(EstadoPedido.PENDIENTE_ENTREGA);
        _enEspera.Eliminar(pedido.Id);
        _pendientesEntrega.Agregar(pedido);
        return true;
    }
    public bool Descartar(string idPedido)
    {
        Pedido? pedido = BuscarEnEspera(idPedido);
        if (pedido is null)
        {
            return false;
        }

        return _enEspera.Eliminar(pedido.Id);
    }

    public bool MarcarEntregado(string idPedido)
    {
        if (string.IsNullOrWhiteSpace(idPedido))
        {
            return false;
        }

        for (int i = 0; i < _pendientesEntrega.Tamano; i++)
        {
            Pedido pedido = _pendientesEntrega.Obtener(i);
            if (!string.Equals(pedido.Id, idPedido, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            pedido.CambiarEstado(EstadoPedido.ENTREGADO);
            _pendientesEntrega.Eliminar(pedido);
            _historial.Insertar(pedido.Id, pedido);
            return true;
        }

        return false;
    }

    public Pedido? Buscar(string idPedido)
    {
        if (string.IsNullOrWhiteSpace(idPedido))
        {
            return null;
        }

        Pedido? pedido = BuscarEnEspera(idPedido);
        if (pedido is not null)
        {
            return pedido;
        }

        for (int i = 0; i < _pendientesEntrega.Tamano; i++)
        {
            if (string.Equals(_pendientesEntrega.Obtener(i).Id, idPedido, StringComparison.OrdinalIgnoreCase))
            {
                return _pendientesEntrega.Obtener(i);
            }
        }

        return _historial.IntentarBuscar(idPedido, out Pedido? entregado) ? entregado : null;
    }

    public ILista<Pedido> ListarEnEspera() => _enEspera.EnOrden();
    public ILista<Pedido> ListarPendientes()
    {
        Pedido[] pendientes = new Pedido[Cantidad - CantidadHistorial];
        int destino = 0;

        ILista<Pedido> espera = _enEspera.EnOrden();
        for (int i = 0; i < espera.Tamano; i++)
        {
            pendientes[destino] = espera.Obtener(i);
            destino++;
        }
        for (int i = 0; i < _pendientesEntrega.Tamano; i++)
        {
            pendientes[destino] = _pendientesEntrega.Obtener(i);
            destino++;
        }

        OrdenarPorFecha(pendientes);
        var lista = new ListaArreglo<Pedido>(pendientes.Length == 0 ? 1 : pendientes.Length);
        for (int i = 0; i < pendientes.Length; i++)
        {
            lista.Agregar(pendientes[i]);
        }
        return lista;
    }
    public ILista<Pedido> ListarHistorial() => _historial.EnOrden();
    public Pedido[] AArreglo()
    {
        Pedido[] todos = new Pedido[Cantidad];
        int destino = 0;

        ILista<Pedido> espera = _enEspera.EnOrden();
        for (int i = 0; i < espera.Tamano; i++)
        {
            todos[destino] = espera.Obtener(i);
            destino++;
        }
        for (int i = 0; i < _pendientesEntrega.Tamano; i++)
        {
            todos[destino] = _pendientesEntrega.Obtener(i);
            destino++;
        }
        ILista<Pedido> historial = _historial.EnOrden();
        for (int i = 0; i < historial.Tamano; i++)
        {
            todos[destino] = historial.Obtener(i);
            destino++;
        }

        OrdenarPorId(todos);
        return todos;
    }
    public void Cargar(Pedido[] pedidos)
    {
        if (pedidos is null)
        {
            throw new ArgumentNullException(nameof(pedidos));
        }

        // 1) Validación completa antes de tocar el estado actual.
        var unicos = new ListaArreglo<Pedido>();
        for (int i = 0; i < pedidos.Length; i++)
        {
            Pedido pedido = pedidos[i];
            if (pedido is null)
            {
                continue;
            }
            if (!Enum.IsDefined(typeof(EstadoPedido), pedido.Estado))
            {
                throw new InvalidOperationException(
                    $"El pedido '{pedido.Id}' tiene un estado desconocido ({pedido.Estado}); revise pedidos.json.");
            }
            if (Contiene(unicos, pedido.Id))
            {
                _registro?.Invoke("ADVERTENCIA", $"pedidos.json: el pedido '{pedido.Id}' está repetido; se conserva el primero.");
                continue;
            }
            unicos.Agregar(pedido);
        }

        // 2) Recién ahora se reemplaza el contenido.
        Limpiar();
        for (int i = 0; i < unicos.Tamano; i++)
        {
            Pedido pedido = unicos.Obtener(i);
            switch (pedido.Estado)
            {
                case EstadoPedido.PENDIENTE_RESERVA:
                    _enEspera.Insertar(pedido.Id, pedido);
                    break;
                case EstadoPedido.PENDIENTE_ENTREGA:
                    _pendientesEntrega.Agregar(pedido);
                    break;
                case EstadoPedido.ENTREGADO:
                    _historial.Insertar(pedido.Id, pedido);
                    break;
            }
        }
    }
    private static bool Contiene(ILista<Pedido> pedidos, string id)
    {
        for (int i = 0; i < pedidos.Tamano; i++)
        {
            if (string.Equals(pedidos.Obtener(i).Id, id, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public void Limpiar()
    {
        _enEspera.EnOrden().Recorrer(pedido => _enEspera.Eliminar(pedido.Id));
        _pendientesEntrega.Limpiar();
        _historial.EnOrden().Recorrer(pedido => _historial.Eliminar(pedido.Id));
    }

    private Pedido? BuscarEnEspera(string idPedido)
    {
        if (string.IsNullOrWhiteSpace(idPedido))
        {
            return null;
        }
        return _enEspera.IntentarBuscar(idPedido, out Pedido? pedido) ? pedido : null;
    }

    private static void OrdenarPorFecha(Pedido[] pedidos)
    {
        for (int i = 1; i < pedidos.Length; i++)
        {
            Pedido actual = pedidos[i];
            int j = i - 1;
            while (j >= 0 && CompararPorFecha(pedidos[j], actual) > 0)
            {
                pedidos[j + 1] = pedidos[j];
                j--;
            }
            pedidos[j + 1] = actual;
        }
    }

    private static int CompararPorFecha(Pedido izquierda, Pedido derecha)
    {
        int porFecha = izquierda.FechaCreacion.CompareTo(derecha.FechaCreacion);
        return porFecha != 0 ? porFecha : string.CompareOrdinal(izquierda.Id, derecha.Id);
    }

    private static void OrdenarPorId(Pedido[] pedidos)
    {
        for (int i = 1; i < pedidos.Length; i++)
        {
            Pedido actual = pedidos[i];
            int j = i - 1;
            while (j >= 0 && string.CompareOrdinal(pedidos[j].Id, actual.Id) > 0)
            {
                pedidos[j + 1] = pedidos[j];
                j--;
            }
            pedidos[j + 1] = actual;
        }
    }
}
