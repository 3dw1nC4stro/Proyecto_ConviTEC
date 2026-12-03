using System;
using ConviTEC.Estructuras;
using Xunit;

namespace ConviTEC.Pruebas.Estructuras;

/// <summary>
/// Pruebas del contrato ILista. Son abstractas: cada implementación (ListaArreglo, ListaEnlazada)
/// hereda esta clase y solo indica cómo crear la lista. Así ambas pasan exactamente las mismas pruebas.
/// </summary>
public abstract class ContratoListaPruebas
{
    protected abstract ILista<string> Crear();

    private ILista<string> CrearCon(params string[] elementos)
    {
        var lista = Crear();
        foreach (var e in elementos)
        {
            lista.Agregar(e);
        }
        return lista;
    }

    // ---------- Lista vacía ----------

    [Fact]
    public void NuevaLista_EstaVacia()
    {
        var lista = Crear();
        Assert.True(lista.EstaVacia);
        Assert.Equal(0, lista.Tamano);
        Assert.Equal(0, lista.AArreglo().Length);
    }

    [Fact]
    public void Obtener_EnListaVacia_Lanza()
    {
        var lista = Crear();
        Assert.Throws<ArgumentOutOfRangeException>(() => lista.Obtener(0));
    }

    [Fact]
    public void Eliminar_EnListaVacia_DevuelveFalse()
    {
        Assert.False(Crear().Eliminar("A"));
    }

    // ---------- Agregar y Obtener ----------

    [Fact]
    public void Agregar_ConservaElOrden()
    {
        var lista = CrearCon("A", "B", "C");
        Assert.Equal(3, lista.Tamano);
        Assert.False(lista.EstaVacia);
        Assert.Equal("A", lista.Obtener(0));
        Assert.Equal("B", lista.Obtener(1));
        Assert.Equal("C", lista.Obtener(2));
    }

    [Fact]
    public void Agregar_Null_Lanza()
    {
        var lista = Crear();
        Assert.Throws<ArgumentNullException>(() => lista.Agregar(null!));
        Assert.True(lista.EstaVacia);
    }

    [Fact]
    public void Obtener_IndiceNegativo_Lanza()
    {
        var lista = CrearCon("A");
        Assert.Throws<ArgumentOutOfRangeException>(() => lista.Obtener(-1));
    }

    [Fact]
    public void Obtener_IndiceIgualAlTamano_Lanza()
    {
        var lista = CrearCon("A", "B");
        Assert.Throws<ArgumentOutOfRangeException>(() => lista.Obtener(2));
    }

    [Fact]
    public void MilElementos_MantienenOrdenYTamano()
    {
        var lista = Crear();
        for (int i = 0; i < 1000; i++)
        {
            lista.Agregar("E" + i);
        }
        Assert.Equal(1000, lista.Tamano);
        Assert.Equal("E0", lista.Obtener(0));
        Assert.Equal("E500", lista.Obtener(500));
        Assert.Equal("E999", lista.Obtener(999));
    }

    // ---------- Eliminar ----------

    [Fact]
    public void Eliminar_LaCabeza()
    {
        var lista = CrearCon("A", "B", "C");
        Assert.True(lista.Eliminar("A"));
        Assert.Equal(new[] { "B", "C" }, lista.AArreglo());
    }

    [Fact]
    public void Eliminar_DelMedio()
    {
        var lista = CrearCon("A", "B", "C");
        Assert.True(lista.Eliminar("B"));
        Assert.Equal(new[] { "A", "C" }, lista.AArreglo());
    }

    [Fact]
    public void Eliminar_ElUltimo_YLuegoAgregar_QuedaEnOrden()
    {
        // Verifica que el "fin" se actualice bien al eliminar el último.
        var lista = CrearCon("A", "B", "C");
        Assert.True(lista.Eliminar("C"));
        lista.Agregar("D");
        Assert.Equal(new[] { "A", "B", "D" }, lista.AArreglo());
    }

    [Fact]
    public void Eliminar_UnicoElemento_DejaVacia_YSePuedeReutilizar()
    {
        var lista = CrearCon("A");
        Assert.True(lista.Eliminar("A"));
        Assert.True(lista.EstaVacia);
        lista.Agregar("B");
        Assert.Equal(new[] { "B" }, lista.AArreglo());
    }

    [Fact]
    public void Eliminar_Inexistente_DevuelveFalse_YNoCambiaNada()
    {
        var lista = CrearCon("A", "B");
        Assert.False(lista.Eliminar("Z"));
        Assert.Equal(new[] { "A", "B" }, lista.AArreglo());
    }

    [Fact]
    public void Eliminar_Null_DevuelveFalse()
    {
        var lista = CrearCon("A");
        Assert.False(lista.Eliminar(null!));
        Assert.Equal(1, lista.Tamano);
    }

    // ---------- Duplicados ----------

    [Fact]
    public void Duplicados_SePermiten_YEliminarQuitaSoloLaPrimeraAparicion()
    {
        var lista = CrearCon("A", "B", "A");
        Assert.Equal(3, lista.Tamano);
        Assert.True(lista.Eliminar("A"));
        Assert.Equal(new[] { "B", "A" }, lista.AArreglo());
        Assert.True(lista.Contiene("A"));
    }

    // ---------- Contiene ----------

    [Fact]
    public void Contiene_DistingueExistentesDeInexistentes()
    {
        var lista = CrearCon("A", "B");
        Assert.True(lista.Contiene("A"));
        Assert.True(lista.Contiene("B"));
        Assert.False(lista.Contiene("C"));
        Assert.False(lista.Contiene(null!));
    }

    // ---------- Limpiar ----------

    [Fact]
    public void Limpiar_DejaVacia_YSePuedeReutilizar()
    {
        var lista = CrearCon("A", "B", "C");
        lista.Limpiar();
        Assert.True(lista.EstaVacia);
        Assert.False(lista.Contiene("A"));
        lista.Agregar("D");
        Assert.Equal(new[] { "D" }, lista.AArreglo());
    }

    // ---------- Recorrer ----------

    [Fact]
    public void Recorrer_VisitaTodosEnOrden()
    {
        var lista = CrearCon("A", "B", "C");
        string visitados = "";
        lista.Recorrer(e => visitados += e);
        Assert.Equal("ABC", visitados);
    }

    [Fact]
    public void Recorrer_ListaVacia_NoEjecutaLaAccion()
    {
        int llamadas = 0;
        Crear().Recorrer(_ => llamadas++);
        Assert.Equal(0, llamadas);
    }

    [Fact]
    public void Recorrer_AccionNull_Lanza()
    {
        var lista = CrearCon("A");
        Assert.Throws<ArgumentNullException>(() => lista.Recorrer(null!));
    }

    // ---------- AArreglo ----------

    [Fact]
    public void AArreglo_DevuelveCopiaIndependiente()
    {
        var lista = CrearCon("A", "B");
        var arreglo = lista.AArreglo();
        arreglo[0] = "X";
        Assert.Equal("A", lista.Obtener(0));
    }
}
