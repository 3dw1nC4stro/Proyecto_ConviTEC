using System;
using ConviTEC.Estructuras;

namespace ConviTEC.Dominio;
public sealed class RegistroVentas
{
    private readonly ILista<Venta> _ventas = new ListaEnlazada<Venta>();
    public int Cantidad => _ventas.Tamano;
    public bool EstaVacio => _ventas.EstaVacia;
    public void Registrar(Venta venta)
    {
        if (venta is null)
        {
            throw new ArgumentNullException(nameof(venta));
        }
        if (Buscar(venta.Id) is not null)
        {
            throw new InvalidOperationException($"Ya existe una venta con el id '{venta.Id}'.");
        }

        _ventas.Agregar(venta);
    }

    public Venta? Buscar(string idVenta)
    {
        if (string.IsNullOrWhiteSpace(idVenta))
        {
            return null;
        }

        for (int i = 0; i < _ventas.Tamano; i++)
        {
            Venta venta = _ventas.Obtener(i);
            if (string.Equals(venta.Id, idVenta, StringComparison.OrdinalIgnoreCase))
            {
                return venta;
            }
        }
        return null;
    }
    public ILista<Venta> VentasDePedido(string idPedido)
    {
        var resultado = new ListaArreglo<Venta>();
        if (string.IsNullOrWhiteSpace(idPedido))
        {
            return resultado;
        }

        for (int i = 0; i < _ventas.Tamano; i++)
        {
            Venta venta = _ventas.Obtener(i);
            if (string.Equals(venta.IdPedido, idPedido, StringComparison.OrdinalIgnoreCase))
            {
                resultado.Agregar(venta);
            }
        }
        return resultado;
    }
    public ILista<Venta> Listar()
    {
        var copia = new ListaArreglo<Venta>(Math.Max(1, _ventas.Tamano));
        for (int i = 0; i < _ventas.Tamano; i++)
        {
            copia.Agregar(_ventas.Obtener(i));
        }
        return copia;
    }
    public Venta[] AArreglo() => _ventas.AArreglo();
    public double IngresoTotal()
    {
        double total = 0;
        for (int i = 0; i < _ventas.Tamano; i++)
        {
            total += _ventas.Obtener(i).CalcularTotal();
        }
        return total;
    }
    public void Cargar(Venta[] ventas)
    {
        if (ventas is null)
        {
            throw new ArgumentNullException(nameof(ventas));
        }

        Limpiar();
        for (int i = 0; i < ventas.Length; i++)
        {
            Venta venta = ventas[i];
            if (venta is null || Buscar(venta.Id) is not null)
            {
                continue;
            }
            _ventas.Agregar(venta);
        }
    }

    public void Limpiar() => _ventas.Limpiar();
}
