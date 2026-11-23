using ConviTEC.Estructuras;

namespace ConviTEC.Pruebas.Estructuras;

/// <summary>
/// La lista enlazada debe cumplir exactamente el mismo contrato que la de arreglo.
/// Las pruebas de "eliminar el último y luego agregar" del contrato validan el puntero fin.
/// </summary>
public class ListaEnlazadaPruebas : ContratoListaPruebas
{
    protected override ILista<string> Crear() => new ListaEnlazada<string>();
}
