using System;

namespace ConviTEC.Estructuras;

/// <summary>
/// Adaptador para crear un IComparador a partir de una función, sin escribir una clase por cada criterio.
/// Ejemplo: new ComparadorFuncion&lt;Recorrido&gt;((a, b) => a.Rendimiento().CompareTo(b.Rendimiento()))
/// </summary>
public sealed class ComparadorFuncion<T> : IComparador<T>
{
    private readonly Func<T, T, int> _funcion;

    public ComparadorFuncion(Func<T, T, int> funcion)
    {
        _funcion = funcion ?? throw new ArgumentNullException(nameof(funcion));
    }

    public int Comparar(T a, T b) => _funcion(a, b);
}
