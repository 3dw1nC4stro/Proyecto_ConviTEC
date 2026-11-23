using System;
using ConviTEC.Estructuras;
using Xunit;

namespace ConviTEC.Pruebas.Estructuras;

public class ArbolAVLPruebas
{
    /// <summary>Claves con relleno de ceros para que el orden ordinal coincida con el numérico.</summary>
    private static string Clave(int n) => "K" + n.ToString("D4");

    private static ArbolAVL<string> CrearCon(params string[] claves)
    {
        var arbol = new ArbolAVL<string>();
        foreach (var c in claves)
        {
            arbol.Insertar(c, "v" + c);
        }
        return arbol;
    }

    // ---------- Árbol vacío ----------

    [Fact]
    public void NuevoArbol_EstaVacio()
    {
        var arbol = new ArbolAVL<string>();
        Assert.True(arbol.EstaVacio);
        Assert.Equal(0, arbol.Tamano);
        Assert.Equal(0, arbol.Altura);
        Assert.Equal(0, arbol.EnOrden().Tamano);
    }

    [Fact]
    public void Buscar_EnArbolVacio_DevuelveFalse()
    {
        var arbol = new ArbolAVL<string>();
        Assert.False(arbol.IntentarBuscar("A", out _));
        Assert.False(arbol.Contiene("A"));
    }

    [Fact]
    public void Eliminar_EnArbolVacio_DevuelveFalse()
    {
        Assert.False(new ArbolAVL<string>().Eliminar("A"));
    }

    // ---------- Insertar y buscar ----------

    [Fact]
    public void Insertar_YBuscar_DevuelveElValor()
    {
        var arbol = new ArbolAVL<string>();
        Assert.True(arbol.Insertar("P001", "Café"));
        Assert.True(arbol.IntentarBuscar("P001", out var valor));
        Assert.Equal("Café", valor);
        Assert.True(arbol.Contiene("P001"));
        Assert.Equal(1, arbol.Tamano);
    }

    [Fact]
    public void Insertar_ClaveDuplicada_DevuelveFalse_YNoModificaNada()
    {
        var arbol = new ArbolAVL<string>();
        arbol.Insertar("P001", "Original");
        Assert.False(arbol.Insertar("P001", "Otro"));
        Assert.Equal(1, arbol.Tamano);
        arbol.IntentarBuscar("P001", out var valor);
        Assert.Equal("Original", valor);
    }

    [Fact]
    public void Insertar_ClaveVaciaONull_Lanza()
    {
        var arbol = new ArbolAVL<string>();
        Assert.Throws<ArgumentException>(() => arbol.Insertar("", "x"));
        Assert.Throws<ArgumentException>(() => arbol.Insertar("   ", "x"));
        Assert.Throws<ArgumentException>(() => arbol.Insertar(null!, "x"));
    }

    [Fact]
    public void Insertar_ValorNull_Lanza()
    {
        var arbol = new ArbolAVL<string>();
        Assert.Throws<ArgumentNullException>(() => arbol.Insertar("A", null!));
        Assert.True(arbol.EstaVacio);
    }

    // ---------- Actualizar ----------

    [Fact]
    public void Actualizar_ClaveExistente_CambiaElValor()
    {
        var arbol = CrearCon("A");
        Assert.True(arbol.Actualizar("A", "nuevo"));
        arbol.IntentarBuscar("A", out var valor);
        Assert.Equal("nuevo", valor);
        Assert.Equal(1, arbol.Tamano);
    }

    [Fact]
    public void Actualizar_ClaveInexistente_DevuelveFalse()
    {
        var arbol = CrearCon("A");
        Assert.False(arbol.Actualizar("Z", "x"));
        Assert.False(arbol.Contiene("Z"));
    }

    // ---------- Las cuatro rotaciones ----------
    // En todos los casos, tras insertar 3 claves la raíz debe ser "B" y la altura 2.

    [Fact]
    public void RotacionLL_InsertarDescendente()
    {
        var arbol = CrearCon("C", "B", "A");
        Assert.Equal("B", arbol.ClaveRaiz);
        Assert.Equal(2, arbol.Altura);
        Assert.True(arbol.EsAVLValido());
    }

    [Fact]
    public void RotacionRR_InsertarAscendente()
    {
        var arbol = CrearCon("A", "B", "C");
        Assert.Equal("B", arbol.ClaveRaiz);
        Assert.Equal(2, arbol.Altura);
        Assert.True(arbol.EsAVLValido());
    }

    [Fact]
    public void RotacionLR_IzquierdaDerecha()
    {
        var arbol = CrearCon("C", "A", "B");
        Assert.Equal("B", arbol.ClaveRaiz);
        Assert.Equal(2, arbol.Altura);
        Assert.True(arbol.EsAVLValido());
    }

    [Fact]
    public void RotacionRL_DerechaIzquierda()
    {
        var arbol = CrearCon("A", "C", "B");
        Assert.Equal("B", arbol.ClaveRaiz);
        Assert.Equal(2, arbol.Altura);
        Assert.True(arbol.EsAVLValido());
    }

    // ---------- Balanceo con muchos datos ----------

    [Fact]
    public void MilClavesEnOrden_AlturaLogaritmica()
    {
        // Este es el peor caso para un BST sin balanceo: quedaría con altura 1000.
        var arbol = new ArbolAVL<string>();
        for (int i = 1; i <= 1000; i++)
        {
            arbol.Insertar(Clave(i), "v");
        }

        Assert.Equal(1000, arbol.Tamano);
        Assert.True(arbol.Altura <= 1.44 * Math.Log2(1000 + 2));
        Assert.True(arbol.EsAVLValido());
    }

    // ---------- EnOrden ----------

    [Fact]
    public void EnOrden_DevuelveValoresOrdenadosPorClave()
    {
        var arbol = CrearCon("D", "B", "F", "A", "C", "E", "G");
        Assert.Equal(new[] { "vA", "vB", "vC", "vD", "vE", "vF", "vG" }, arbol.EnOrden().AArreglo());
    }

    [Fact]
    public void EnOrden_UsaOrdenOrdinal_IdsConCerosOrdenanBien()
    {
        var arbol = CrearCon("SJO-000010", "SJO-000009", "SJO-000100");
        Assert.Equal(new[] { "vSJO-000009", "vSJO-000010", "vSJO-000100" }, arbol.EnOrden().AArreglo());
    }

    [Fact]
    public void EnOrden_OrdinalPoneMayusculasAntesQueMinusculas()
    {
        // CompareOrdinal compara códigos de carácter: 'B' (66) va antes que 'a' (97).
        var arbol = CrearCon("a", "B");
        Assert.Equal(new[] { "vB", "va" }, arbol.EnOrden().AArreglo());
    }

    // ---------- Eliminar ----------

    [Fact]
    public void Eliminar_Hoja()
    {
        var arbol = CrearCon("B", "A", "C");
        Assert.True(arbol.Eliminar("A"));
        Assert.Equal(new[] { "vB", "vC" }, arbol.EnOrden().AArreglo());
        Assert.True(arbol.EsAVLValido());
    }

    [Fact]
    public void Eliminar_NodoConUnHijo()
    {
        var arbol = CrearCon("B", "A", "C", "D");
        Assert.True(arbol.Eliminar("C")); // C tiene solo a D como hijo.
        Assert.Equal(new[] { "vA", "vB", "vD" }, arbol.EnOrden().AArreglo());
        Assert.True(arbol.EsAVLValido());
    }

    [Fact]
    public void Eliminar_NodoConDosHijos_UsaElSucesor()
    {
        var arbol = CrearCon("D", "B", "F", "A", "C", "E", "G");
        Assert.True(arbol.Eliminar("B")); // B tiene a A y C.
        Assert.False(arbol.Contiene("B"));
        Assert.Equal(new[] { "vA", "vC", "vD", "vE", "vF", "vG" }, arbol.EnOrden().AArreglo());
        Assert.True(arbol.EsAVLValido());
    }

    [Fact]
    public void Eliminar_LaRaiz()
    {
        var arbol = CrearCon("B", "A", "C");
        Assert.True(arbol.Eliminar("B"));
        Assert.Equal(2, arbol.Tamano);
        Assert.Equal(new[] { "vA", "vC" }, arbol.EnOrden().AArreglo());
        Assert.True(arbol.EsAVLValido());
    }

    [Fact]
    public void Eliminar_UnicoNodo_DejaArbolVacio_YSePuedeReutilizar()
    {
        var arbol = CrearCon("A");
        Assert.True(arbol.Eliminar("A"));
        Assert.True(arbol.EstaVacio);
        Assert.Equal(0, arbol.Altura);
        Assert.True(arbol.Insertar("A", "otra vez"));
    }

    [Fact]
    public void Eliminar_Inexistente_DevuelveFalse_YNoCambiaTamano()
    {
        var arbol = CrearCon("A", "B");
        Assert.False(arbol.Eliminar("Z"));
        Assert.Equal(2, arbol.Tamano);
    }

    [Fact]
    public void Eliminar_QueProvocaRotacion_MantieneElBalance()
    {
        // Árbol: B (raíz), A a la izquierda, C y D a la derecha.
        // Al quitar A, la raíz queda cargada a la derecha y debe rotar.
        var arbol = CrearCon("B", "A", "C", "D");
        Assert.True(arbol.Eliminar("A"));
        Assert.Equal("C", arbol.ClaveRaiz);
        Assert.True(arbol.EsAVLValido());
    }

    [Fact]
    public void EliminarLaMitad_DeQuinientos_SigueBalanceadoYOrdenado()
    {
        var arbol = new ArbolAVL<string>();
        for (int i = 1; i <= 500; i++)
        {
            arbol.Insertar(Clave(i), Clave(i));
        }
        for (int i = 2; i <= 500; i += 2)
        {
            Assert.True(arbol.Eliminar(Clave(i)));
        }

        Assert.Equal(250, arbol.Tamano);
        Assert.True(arbol.EsAVLValido());
        Assert.True(arbol.Contiene(Clave(499)));
        Assert.False(arbol.Contiene(Clave(500)));

        var ordenados = arbol.EnOrden();
        for (int i = 1; i < ordenados.Tamano; i++)
        {
            Assert.True(string.CompareOrdinal(ordenados.Obtener(i - 1), ordenados.Obtener(i)) < 0);
        }
    }
}
