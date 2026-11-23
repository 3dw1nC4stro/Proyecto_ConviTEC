namespace ConviTEC.Estructuras;

/// <summary>
/// Define cómo comparar dos elementos para ordenarlos (lo usa el Ordenador, Tarea 3).
/// Reemplaza a IComparer / OrderBy, que no se permiten (requisito no funcional 9).
/// </summary>
public interface IComparador<T>
{
    /// <returns>Negativo si a va antes que b, 0 si son equivalentes, positivo si a va después.</returns>
    int Comparar(T a, T b);
}
