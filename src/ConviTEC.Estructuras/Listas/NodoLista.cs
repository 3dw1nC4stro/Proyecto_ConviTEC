namespace ConviTEC.Estructuras;

/// <summary>
/// Nodo simple: un dato y la referencia al siguiente nodo.
/// Lo comparten <see cref="ListaEnlazada{T}"/> y <see cref="Cola{T}"/>.
/// Es internal porque solo las estructuras de este proyecto deben manipular nodos.
/// </summary>
internal sealed class NodoLista<T>
{
    public NodoLista(T dato)
    {
        Dato = dato;
    }

    public T Dato { get; }

    public NodoLista<T>? Siguiente { get; set; }
}
