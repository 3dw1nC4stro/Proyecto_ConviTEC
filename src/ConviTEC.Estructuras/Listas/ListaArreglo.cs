using System;

namespace ConviTEC.Estructuras;

/// <summary>
/// Lista basada en un arreglo nativo que crece dinámicamente
/// (los arreglos nativos están permitidos como base, requisito no funcional 6).
/// </summary>
/// <remarks>
/// Complejidad:
/// - Agregar: O(1) amortizado (cuando se llena, el arreglo se duplica y se copia: O(n) ocasional).
/// - Obtener: O(1) (acceso directo por índice). Esta es su ventaja sobre la lista enlazada.
/// - Eliminar / Contiene: O(n) (hay que buscar y, al eliminar, desplazar los elementos).
/// </remarks>
public sealed class ListaArreglo<T> : ILista<T>
{
    private const int CapacidadPorDefecto = 8;

    private T[] _datos;
    private int _tamano;

    public ListaArreglo() : this(CapacidadPorDefecto)
    {
    }

    public ListaArreglo(int capacidadInicial)
    {
        if (capacidadInicial < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacidadInicial),
                "La capacidad inicial debe ser al menos 1.");
        }
        _datos = new T[capacidadInicial];
    }

    public int Tamano => _tamano;

    public bool EstaVacia => _tamano == 0;

    /// <summary>Tamaño real del arreglo interno. Solo visible para las pruebas.</summary>
    internal int Capacidad => _datos.Length;

    public void Agregar(T elemento)
    {
        if (elemento is null)
        {
            throw new ArgumentNullException(nameof(elemento), "La lista no acepta null (SUP-01).");
        }
        if (_tamano == _datos.Length)
        {
            Crecer();
        }
        _datos[_tamano] = elemento;
        _tamano++;
    }

    public T Obtener(int indice)
    {
        ValidarIndice(indice);
        return _datos[indice];
    }

    public bool Eliminar(T elemento)
    {
        int posicion = IndiceDe(elemento);
        if (posicion < 0)
        {
            return false;
        }

        // Desplaza una posición a la izquierda todo lo que está después del eliminado.
        for (int i = posicion; i < _tamano - 1; i++)
        {
            _datos[i] = _datos[i + 1];
        }

        _tamano--;
        // Limpia la última casilla para no retener una referencia que ya no es parte de la lista.
        _datos[_tamano] = default!;
        return true;
    }

    public bool Contiene(T elemento) => IndiceDe(elemento) >= 0;

    public void Limpiar()
    {
        for (int i = 0; i < _tamano; i++)
        {
            _datos[i] = default!;
        }
        _tamano = 0;
    }

    public void Recorrer(Action<T> accion)
    {
        if (accion is null)
        {
            throw new ArgumentNullException(nameof(accion));
        }
        for (int i = 0; i < _tamano; i++)
        {
            accion(_datos[i]);
        }
    }

    public T[] AArreglo()
    {
        var copia = new T[_tamano];
        for (int i = 0; i < _tamano; i++)
        {
            copia[i] = _datos[i];
        }
        return copia;
    }

    /// <summary>Devuelve la posición de la primera aparición, o -1 si no está.</summary>
    private int IndiceDe(T elemento)
    {
        if (elemento is null)
        {
            return -1; // null nunca se guarda (SUP-01).
        }
        for (int i = 0; i < _tamano; i++)
        {
            if (object.Equals(_datos[i], elemento))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Duplica la capacidad copiando los elementos a mano (sin Array.Resize).</summary>
    private void Crecer()
    {
        var nuevo = new T[_datos.Length * 2];
        for (int i = 0; i < _tamano; i++)
        {
            nuevo[i] = _datos[i];
        }
        _datos = nuevo;
    }

    /// <summary>Valida contra _tamano, NO contra _datos.Length: las casillas extra no tienen datos.</summary>
    private void ValidarIndice(int indice)
    {
        if (indice < 0 || indice >= _tamano)
        {
            throw new ArgumentOutOfRangeException(nameof(indice),
                $"Índice {indice} fuera de rango. La lista tiene {_tamano} elemento(s).");
        }
    }
}
