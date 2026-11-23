using System.Diagnostics.CodeAnalysis;

namespace ConviTEC.Estructuras;

/// <summary>
/// Contrato de un índice clave → valor ordenado por clave.
/// Sustituye a Dictionary&lt;K,V&gt; (prohibido por el requisito no funcional 6).
/// Implementación prevista: ArbolAVL&lt;T&gt; (Tarea 2).
/// </summary>
public interface IIndice<T>
{
    /// <summary>Inserta un par clave-valor.</summary>
    /// <returns>false si la clave ya existía (en ese caso NO modifica nada).</returns>
    bool Insertar(string clave, T valor);

    /// <summary>Reemplaza el valor de una clave existente.</summary>
    /// <returns>false si la clave no existe.</returns>
    bool Actualizar(string clave, T valor);

    /// <summary>Busca una clave sin lanzar excepción si no existe.</summary>
    /// <returns>true si la encontró; el valor queda en <paramref name="valor"/>.</returns>
    bool IntentarBuscar(string clave, [MaybeNullWhen(false)] out T valor);

    /// <summary>Indica si la clave existe.</summary>
    bool Contiene(string clave);

    /// <summary>Elimina la clave y su valor.</summary>
    /// <returns>false si la clave no existía.</returns>
    bool Eliminar(string clave);

    /// <summary>Devuelve los valores ordenados por clave (recorrido in-order).</summary>
    ILista<T> EnOrden();

    /// <summary>Cantidad de claves guardadas.</summary>
    int Tamano { get; }

    /// <summary>true si el índice no tiene claves.</summary>
    bool EstaVacio { get; }
}
