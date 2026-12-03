using System;

namespace ConviTEC.Estructuras;

/// <summary>
/// Contrato común de todas las listas propias del proyecto.
/// Sustituye a List&lt;T&gt; (prohibida por el requisito no funcional 6).
/// Implementaciones: <see cref="ListaArreglo{T}"/> y <see cref="ListaEnlazada{T}"/>.
/// </summary>
/// <remarks>
/// Decisión SUP-01: las listas NO aceptan null. Agregar(null) lanza ArgumentNullException;
/// buscar o eliminar null simplemente devuelve false (nunca puede estar adentro).
/// </remarks>
public interface ILista<T>
{
    /// <summary>Agrega el elemento al final de la lista.</summary>
    void Agregar(T elemento);

    /// <summary>Devuelve el elemento en la posición indicada (base 0).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Si el índice no está entre 0 y Tamano - 1.</exception>
    T Obtener(int indice);

    /// <summary>Elimina la PRIMERA aparición del elemento (compara con Equals).</summary>
    /// <returns>true si lo encontró y eliminó; false si no existía.</returns>
    bool Eliminar(T elemento);

    /// <summary>Indica si el elemento está en la lista (compara con Equals).</summary>
    bool Contiene(T elemento);

    /// <summary>Cantidad de elementos guardados.</summary>
    int Tamano { get; }

    /// <summary>true si la lista no tiene elementos.</summary>
    bool EstaVacia { get; }

    /// <summary>Elimina todos los elementos.</summary>
    void Limpiar();

    /// <summary>
    /// Ejecuta la acción sobre cada elemento, en orden.
    /// No se debe modificar la lista dentro de la acción.
    /// </summary>
    void Recorrer(Action<T> accion);

    /// <summary>
    /// Copia los elementos a un arreglo nuevo del tamaño exacto.
    /// La usa el Ordenador: ordenar sobre un arreglo cuesta O(n log n),
    /// mientras que usar Obtener(i) en una lista enlazada costaría O(n) por acceso.
    /// </summary>
    T[] AArreglo();
}
