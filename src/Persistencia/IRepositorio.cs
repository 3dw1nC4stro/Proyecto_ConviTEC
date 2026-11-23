namespace Persistencia;
public interface IRepositorio<T>
{
    string Nombre { get; }
    string RutaArchivo { get; }
    bool Existe();
    T[] Cargar();
    void Guardar(T[] elementos);
    void GuardarElemento(T elemento);
    T? Buscar(string clave);
    bool Eliminar(string clave);
    void Borrar();
}
