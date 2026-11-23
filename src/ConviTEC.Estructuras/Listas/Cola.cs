using System;

namespace ConviTEC.Estructuras;

/// <summary>
/// Cola FIFO (el primero en entrar es el primero en salir) con nodos propios.
/// Sustituye a Queue&lt;T&gt;. Se usa, por ejemplo, como buffer de mensajes entrantes.
/// </summary>
/// <remarks>
/// Se encola por el fin y se desencola por el frente: ambas operaciones son O(1).
/// </remarks>
public sealed class Cola<T>
{
    private NodoLista<T>? _frente;
    private NodoLista<T>? _fin;
    private int _tamano;

    public int Tamano => _tamano;

    public bool EstaVacia => _tamano == 0;

    public void Encolar(T elemento)
    {
        if (elemento is null)
        {
            throw new ArgumentNullException(nameof(elemento), "La cola no acepta null (SUP-01).");
        }

        var nuevo = new NodoLista<T>(elemento);
        if (_fin is null)
        {
            _frente = nuevo;
            _fin = nuevo;
        }
        else
        {
            _fin.Siguiente = nuevo;
            _fin = nuevo;
        }
        _tamano++;
    }

    /// <summary>Saca y devuelve el elemento del frente.</summary>
    /// <exception cref="InvalidOperationException">Si la cola está vacía.</exception>
    public T Desencolar()
    {
        if (_frente is null)
        {
            throw new InvalidOperationException("No se puede desencolar: la cola está vacía.");
        }

        T dato = _frente.Dato;
        _frente = _frente.Siguiente;

        // Trampa clásica: si la cola quedó vacía, el fin también debe quedar en null.
        // Si no, el próximo Encolar enlazaría el nodo nuevo a un nodo que ya salió.
        if (_frente is null)
        {
            _fin = null;
        }

        _tamano--;
        return dato;
    }

    /// <summary>Devuelve el elemento del frente SIN sacarlo.</summary>
    /// <exception cref="InvalidOperationException">Si la cola está vacía.</exception>
    public T Frente()
    {
        if (_frente is null)
        {
            throw new InvalidOperationException("No hay frente: la cola está vacía.");
        }
        return _frente.Dato;
    }

    public void Limpiar()
    {
        _frente = null;
        _fin = null;
        _tamano = 0;
    }
}
