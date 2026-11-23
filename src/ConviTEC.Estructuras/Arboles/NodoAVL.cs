namespace ConviTEC.Estructuras;

/// <summary>
/// Nodo del árbol AVL: guarda la clave, el valor, su altura y sus dos hijos.
/// La altura de una hoja es 1; la de un subárbol vacío (null) es 0.
/// </summary>
internal sealed class NodoAVL<T>
{
    public NodoAVL(string clave, T valor)
    {
        Clave = clave;
        Valor = valor;
        Altura = 1;
    }

    /// <summary>Se puede reasignar solo al eliminar un nodo con dos hijos (se copia el sucesor).</summary>
    public string Clave { get; set; }

    public T Valor { get; set; }

    public int Altura { get; set; }

    public NodoAVL<T>? Izq { get; set; }

    public NodoAVL<T>? Der { get; set; }
}
