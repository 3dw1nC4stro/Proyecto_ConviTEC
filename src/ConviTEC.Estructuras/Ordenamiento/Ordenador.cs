using System;

namespace ConviTEC.Estructuras;

/// <summary>
/// Ordenamiento propio con Merge Sort (los Sort()/OrderBy() del lenguaje están prohibidos, requisito 9).
/// </summary>
/// <remarks>
/// <para>Idea: dividir el arreglo en mitades hasta tener elementos sueltos y luego mezclarlos en orden.</para>
/// <para>Por qué Merge Sort y no Quicksort:
/// 1) Siempre es O(n log n); Quicksort puede caer en O(n²).
/// 2) Es ESTABLE: los elementos iguales conservan su orden original. Sirve para desempates
///    del tipo "si empatan, gana el más antiguo" (DEC-30): basta con que la lista venga en orden de llegada.</para>
/// <para>Costo extra: un arreglo auxiliar de tamaño n (memoria O(n)).</para>
/// </remarks>
public static class Ordenador
{
    /// <summary>
    /// Ordena la lista en el lugar, de menor a mayor según el comparador.
    /// Para orden descendente, invertir el comparador: (a, b) => comparar(b, a).
    /// </summary>
    public static void Ordenar<T>(ILista<T> lista, IComparador<T> comparador)
    {
        if (lista is null)
        {
            throw new ArgumentNullException(nameof(lista));
        }
        if (comparador is null)
        {
            throw new ArgumentNullException(nameof(comparador));
        }
        if (lista.Tamano < 2)
        {
            return; // Vacía o con un elemento: ya está ordenada.
        }

        // Se trabaja sobre un arreglo: acceso O(1) por índice, incluso si la lista es enlazada.
        T[] datos = lista.AArreglo();
        T[] auxiliar = new T[datos.Length];
        MergeSort(datos, auxiliar, 0, datos.Length - 1, comparador);

        lista.Limpiar();
        for (int i = 0; i < datos.Length; i++)
        {
            lista.Agregar(datos[i]);
        }
    }

    private static void MergeSort<T>(T[] datos, T[] auxiliar, int izq, int der, IComparador<T> comparador)
    {
        if (izq >= der)
        {
            return;
        }

        int medio = izq + (der - izq) / 2; // Evita desbordamiento de (izq + der) con índices grandes.
        MergeSort(datos, auxiliar, izq, medio, comparador);
        MergeSort(datos, auxiliar, medio + 1, der, comparador);
        Mezclar(datos, auxiliar, izq, medio, der, comparador);
    }

    /// <summary>Mezcla las mitades ordenadas [izq..medio] y [medio+1..der].</summary>
    private static void Mezclar<T>(T[] datos, T[] auxiliar, int izq, int medio, int der, IComparador<T> comparador)
    {
        // Optimización: si el último de la izquierda ya es ≤ al primero de la derecha, no hay nada que mezclar.
        // Con esto, una lista que ya viene ordenada cuesta O(n).
        if (comparador.Comparar(datos[medio], datos[medio + 1]) <= 0)
        {
            return;
        }

        for (int k = izq; k <= der; k++)
        {
            auxiliar[k] = datos[k];
        }

        int i = izq;        // Recorre la mitad izquierda.
        int j = medio + 1;  // Recorre la mitad derecha.
        for (int k = izq; k <= der; k++)
        {
            if (i > medio)
            {
                datos[k] = auxiliar[j++];
            }
            else if (j > der)
            {
                datos[k] = auxiliar[i++];
            }
            else if (comparador.Comparar(auxiliar[i], auxiliar[j]) <= 0)
            {
                // "<=" y no "<": ante un empate gana el de la izquierda, que llegó antes. Esto da la ESTABILIDAD.
                datos[k] = auxiliar[i++];
            }
            else
            {
                datos[k] = auxiliar[j++];
            }
        }
    }
}
