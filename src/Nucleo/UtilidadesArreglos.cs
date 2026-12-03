using System;
using System.Collections.Generic;

namespace Nucleo;
public static class UtilidadesArreglos
{
    public static T[] Vacio<T>() => Array.Empty<T>();
    public static T[] Copiar<T>(T[]? origen)
    {
        if (origen is null || origen.Length == 0)
        {
            return Vacio<T>();
        }

        T[] copia = new T[origen.Length];
        Array.Copy(origen, copia, origen.Length);
        return copia;
    }
    public static T[] AArreglo<T>(System.Collections.Generic.IEnumerable<T> origen)
    {
        if (origen is null)
        {
            return Vacio<T>();
        }

        T[] resultado = new T[0];
        int cantidad = 0;

        foreach (T elemento in origen)
        {
            if (cantidad == resultado.Length)
            {
                int nuevoTamano = resultado.Length == 0 ? 4 : resultado.Length * 2;
                T[] ampliado = new T[nuevoTamano];
                Array.Copy(resultado, ampliado, cantidad);
                resultado = ampliado;
            }

            resultado[cantidad] = elemento;
            cantidad++;
        }

        if (cantidad == resultado.Length)
        {
            return resultado;
        }

        T[] exacto = new T[cantidad];
        Array.Copy(resultado, exacto, cantidad);
        return exacto;
    }

    public static bool EstaVacio<T>(T[]? arreglo) => arreglo is null || arreglo.Length == 0;
    public static int IndiceDe<T>(T[]? arreglo, T buscado, IEqualityComparer<T>? comparador = null)
    {
        if (arreglo is null)
        {
            return -1;
        }

        IEqualityComparer<T> criterio = comparador ?? System.Collections.Generic.EqualityComparer<T>.Default;
        for (int i = 0; i < arreglo.Length; i++)
        {
            if (criterio.Equals(arreglo[i], buscado))
            {
                return i;
            }
        }

        return -1;
    }
}