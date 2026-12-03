using System;
using ConviTEC.Estructuras;
using Xunit;

namespace ConviTEC.Pruebas.Estructuras;

public class ColaPruebas
{
    [Fact]
    public void NuevaCola_EstaVacia()
    {
        var cola = new Cola<string>();
        Assert.True(cola.EstaVacia);
        Assert.Equal(0, cola.Tamano);
    }

    [Fact]
    public void Desencolar_RespetaOrdenFIFO()
    {
        var cola = new Cola<string>();
        cola.Encolar("A");
        cola.Encolar("B");
        cola.Encolar("C");

        Assert.Equal(3, cola.Tamano);
        Assert.Equal("A", cola.Desencolar());
        Assert.Equal("B", cola.Desencolar());
        Assert.Equal("C", cola.Desencolar());
        Assert.True(cola.EstaVacia);
    }

    [Fact]
    public void Desencolar_ColaVacia_Lanza()
    {
        var cola = new Cola<string>();
        Assert.Throws<InvalidOperationException>(() => cola.Desencolar());
    }

    [Fact]
    public void Frente_ColaVacia_Lanza()
    {
        var cola = new Cola<string>();
        Assert.Throws<InvalidOperationException>(() => cola.Frente());
    }

    [Fact]
    public void Frente_NoSacaElElemento()
    {
        var cola = new Cola<string>();
        cola.Encolar("A");
        Assert.Equal("A", cola.Frente());
        Assert.Equal(1, cola.Tamano);
    }

    [Fact]
    public void VaciarYVolverAEncolar_Funciona()
    {
        // Verifica que el fin se reinicie cuando la cola queda vacía.
        var cola = new Cola<string>();
        cola.Encolar("A");
        cola.Desencolar();
        cola.Encolar("B");
        cola.Encolar("C");
        Assert.Equal("B", cola.Desencolar());
        Assert.Equal("C", cola.Desencolar());
    }

    [Fact]
    public void Intercalar_EncolarYDesencolar_MantieneFIFO()
    {
        var cola = new Cola<string>();
        cola.Encolar("A");
        cola.Encolar("B");
        Assert.Equal("A", cola.Desencolar());
        cola.Encolar("C");
        Assert.Equal("B", cola.Desencolar());
        Assert.Equal("C", cola.Desencolar());
    }

    [Fact]
    public void Encolar_Null_Lanza()
    {
        var cola = new Cola<string>();
        Assert.Throws<ArgumentNullException>(() => cola.Encolar(null!));
        Assert.True(cola.EstaVacia);
    }

    [Fact]
    public void Limpiar_DejaVacia_YSePuedeReutilizar()
    {
        var cola = new Cola<string>();
        cola.Encolar("A");
        cola.Encolar("B");
        cola.Limpiar();
        Assert.True(cola.EstaVacia);
        Assert.Throws<InvalidOperationException>(() => cola.Desencolar());
        cola.Encolar("C");
        Assert.Equal("C", cola.Desencolar());
    }
}
