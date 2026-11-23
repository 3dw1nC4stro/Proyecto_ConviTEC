using System;

namespace ConviTEC.Estructuras;

/// <summary>
/// Lista simplemente enlazada con puntero a la cabeza y al fin.
/// </summary>
/// <remarks>
/// Complejidad:
/// - Agregar: O(1) gracias al puntero _fin (sin él habría que recorrer toda la lista).
/// - Obtener: O(n) (hay que caminar nodo por nodo). Por eso el Ordenador usa AArreglo().
/// - Eliminar / Contiene: O(n).
/// Ventaja frente a ListaArreglo: nunca necesita copiar todo para crecer ni desplazar al eliminar.
/// </remarks>
public sealed class ListaEnlazada<T> : ILista<T>
{
    private NodoLista<T>? _cabeza;
    private NodoLista<T>? _fin;
    private int _tamano;

    public int Tamano => _tamano;

    public bool EstaVacia => _tamano == 0;

    public void Agregar(T elemento)
    {
        if (elemento is null)
        {
            throw new ArgumentNullException(nameof(elemento), "La lista no acepta null (SUP-01).");
        }

        var nuevo = new NodoLista<T>(elemento);
        if (_fin is null)
        {
            // Lista vacía: el nuevo nodo es a la vez la cabeza y el fin.
            _cabeza = nuevo;
            _fin = nuevo;
        }
        else
        {
            _fin.Siguiente = nuevo;
            _fin = nuevo;
        }
        _tamano++;
    }

    public T Obtener(int indice)
    {
        if (indice < 0 || indice >= _tamano)
        {
            throw new ArgumentOutOfRangeException(nameof(indice),
                $"Índice {indice} fuera de rango. La lista tiene {_tamano} elemento(s).");
        }

        NodoLista<T> actual = _cabeza!;
        for (int i = 0; i < indice; i++)
        {
            actual = actual.Siguiente!;
        }
        return actual.Dato;
    }

    public bool Eliminar(T elemento)
    {
        if (elemento is null)
        {
            return false; // null nunca se guarda (SUP-01).
        }

        NodoLista<T>? anterior = null;
        NodoLista<T>? actual = _cabeza;
        while (actual is not null && !object.Equals(actual.Dato, elemento))
        {
            anterior = actual;
            actual = actual.Siguiente;
        }

        if (actual is null)
        {
            return false; // No estaba (incluye el caso de lista vacía).
        }

        // Caso 1: se elimina la cabeza. Caso 2: se elimina un nodo del medio o el último.
        if (anterior is null)
        {
            _cabeza = actual.Siguiente;
        }
        else
        {
            anterior.Siguiente = actual.Siguiente;
        }

        // Trampa clásica: si se eliminó el último nodo, el fin pasa a ser el anterior.
        // Si la lista quedó vacía, anterior es null y _fin queda en null también.
        if (actual == _fin)
        {
            _fin = anterior;
        }

        _tamano--;
        return true;
    }

    public bool Contiene(T elemento)
    {
        if (elemento is null)
        {
            return false;
        }
        for (NodoLista<T>? actual = _cabeza; actual is not null; actual = actual.Siguiente)
        {
            if (object.Equals(actual.Dato, elemento))
            {
                return true;
            }
        }
        return false;
    }

    public void Limpiar()
    {
        // Al soltar la cabeza y el fin, el recolector de basura libera los nodos.
        _cabeza = null;
        _fin = null;
        _tamano = 0;
    }

    public void Recorrer(Action<T> accion)
    {
        if (accion is null)
        {
            throw new ArgumentNullException(nameof(accion));
        }
        for (NodoLista<T>? actual = _cabeza; actual is not null; actual = actual.Siguiente)
        {
            accion(actual.Dato);
        }
    }

    public T[] AArreglo()
    {
        var copia = new T[_tamano];
        int i = 0;
        for (NodoLista<T>? actual = _cabeza; actual is not null; actual = actual.Siguiente)
        {
            copia[i] = actual.Dato;
            i++;
        }
        return copia;
    }
}
