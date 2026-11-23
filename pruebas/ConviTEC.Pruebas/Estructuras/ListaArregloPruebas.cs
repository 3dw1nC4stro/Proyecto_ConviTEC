using System;
using ConviTEC.Estructuras;
using Xunit;

namespace ConviTEC.Pruebas.Estructuras;

/// <summary>Contrato de ILista + pruebas propias del crecimiento del arreglo.</summary>
public class ListaArregloPruebas : ContratoListaPruebas
{
    protected override ILista<string> Crear() => new ListaArreglo<string>();

    [Fact]
    public void Constructor_CapacidadMenorQueUno_Lanza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ListaArreglo<string>(0));
    }

    [Fact]
    public void Agregar_AlLlenarse_DuplicaLaCapacidad_SinPerderDatos()
    {
        var lista = new ListaArreglo<string>(); // capacidad inicial 8
        Assert.Equal(8, lista.Capacidad);

        for (int i = 0; i < 9; i++)
        {
            lista.Agregar("E" + i);
        }

        Assert.Equal(16, lista.Capacidad);
        Assert.Equal(9, lista.Tamano);
        Assert.Equal("E0", lista.Obtener(0));
        Assert.Equal("E8", lista.Obtener(8));
    }

    [Fact]
    public void Obtener_NoPermiteLeerCasillasVaciasDelArreglo()
    {
        // La capacidad es 8, pero solo hay 1 elemento: el índice 1 no es válido.
        var lista = new ListaArreglo<string>();
        lista.Agregar("A");
        Assert.Throws<ArgumentOutOfRangeException>(() => lista.Obtener(1));
    }
}
