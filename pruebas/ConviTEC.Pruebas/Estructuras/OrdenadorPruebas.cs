using System;
using ConviTEC.Estructuras;
using Xunit;

namespace ConviTEC.Pruebas.Estructuras;

public class OrdenadorPruebas
{
    private static readonly IComparador<int> Ascendente =
        new ComparadorFuncion<int>((a, b) => a.CompareTo(b));

    private static ILista<int> Lista(params int[] valores)
    {
        var lista = new ListaArreglo<int>();
        foreach (var v in valores)
        {
            lista.Agregar(v);
        }
        return lista;
    }

    /// <summary>Elemento con clave y orden de llegada, para probar la estabilidad.</summary>
    private sealed record Elemento(int Clave, string Llegada);

    // ---------- Casos borde ----------

    [Fact]
    public void ListaVacia_NoFalla()
    {
        var lista = Lista();
        Ordenador.Ordenar(lista, Ascendente);
        Assert.True(lista.EstaVacia);
    }

    [Fact]
    public void UnElemento_QuedaIgual()
    {
        var lista = Lista(7);
        Ordenador.Ordenar(lista, Ascendente);
        Assert.Equal(new[] { 7 }, lista.AArreglo());
    }

    [Fact]
    public void ArgumentosNull_Lanzan()
    {
        Assert.Throws<ArgumentNullException>(() => Ordenador.Ordenar<int>(null!, Ascendente));
        Assert.Throws<ArgumentNullException>(() => Ordenador.Ordenar(Lista(1, 2), null!));
        Assert.Throws<ArgumentNullException>(() => new ComparadorFuncion<int>(null!));
    }

    // ---------- Casos normales ----------

    [Fact]
    public void YaOrdenada_SeMantiene()
    {
        var lista = Lista(1, 2, 3, 4, 5);
        Ordenador.Ordenar(lista, Ascendente);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, lista.AArreglo());
    }

    [Fact]
    public void Invertida_QuedaOrdenada()
    {
        var lista = Lista(5, 4, 3, 2, 1);
        Ordenador.Ordenar(lista, Ascendente);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, lista.AArreglo());
    }

    [Fact]
    public void ConDuplicados_QuedaOrdenada()
    {
        var lista = Lista(3, 1, 3, 2, 1);
        Ordenador.Ordenar(lista, Ascendente);
        Assert.Equal(new[] { 1, 1, 2, 3, 3 }, lista.AArreglo());
    }

    [Fact]
    public void ComparadorInvertido_OrdenaDescendente()
    {
        // Así se ordenarán las sedes de mayor a menor stock (DEC-06).
        var descendente = new ComparadorFuncion<int>((a, b) => b.CompareTo(a));
        var lista = Lista(2, 9, 4);
        Ordenador.Ordenar(lista, descendente);
        Assert.Equal(new[] { 9, 4, 2 }, lista.AArreglo());
    }

    [Fact]
    public void FuncionaIgualConListaEnlazada()
    {
        var lista = new ListaEnlazada<int>();
        lista.Agregar(3);
        lista.Agregar(1);
        lista.Agregar(2);
        Ordenador.Ordenar(lista, Ascendente);
        Assert.Equal(new[] { 1, 2, 3 }, lista.AArreglo());
        Assert.Equal(3, lista.Tamano);
    }

    [Fact]
    public void Estable_LosEmpatesConservanSuOrdenDeLlegada()
    {
        var lista = new ListaArreglo<Elemento>();
        lista.Agregar(new Elemento(2, "primero"));
        lista.Agregar(new Elemento(1, "x"));
        lista.Agregar(new Elemento(2, "segundo"));
        lista.Agregar(new Elemento(2, "tercero"));

        Ordenador.Ordenar(lista, new ComparadorFuncion<Elemento>((a, b) => a.Clave.CompareTo(b.Clave)));

        Assert.Equal("x", lista.Obtener(0).Llegada);
        Assert.Equal("primero", lista.Obtener(1).Llegada);
        Assert.Equal("segundo", lista.Obtener(2).Llegada);
        Assert.Equal("tercero", lista.Obtener(3).Llegada);
    }

    [Fact]
    public void MilValoresPseudoaleatorios_QuedanOrdenados()
    {
        var lista = new ListaArreglo<int>();
        int semilla = 12345;
        for (int i = 0; i < 1000; i++)
        {
            semilla = (semilla * 1103515245 + 12345) & 0x7fffffff; // Generador fijo: la prueba siempre es igual.
            lista.Agregar(semilla % 500);
        }

        Ordenador.Ordenar(lista, Ascendente);

        Assert.Equal(1000, lista.Tamano);
        for (int i = 1; i < lista.Tamano; i++)
        {
            Assert.True(lista.Obtener(i - 1) <= lista.Obtener(i));
        }
    }
}
