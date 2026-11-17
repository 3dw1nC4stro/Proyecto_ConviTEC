public class Lista<T>
{
    private T[] _datos = new T[4];
    public int Cantidad { get; private set; }
    public void Agregar(T item)
    {
        if (Cantidad == _datos.Length) Array.Resize(ref _datos, _datos.Length * 2);
        _datos[Cantidad++] = item;
    }
    public T Obtener(int indice)
    {
        if (indice < 0 || indice >= Cantidad)
        {
            throw new ArgumentOutOfRangeException(nameof(indice));
        }

        return _datos[indice];
    }

    public void Reemplazar(int indice, T item)
    {
        if (indice < 0 || indice >= Cantidad)
        {
            throw new ArgumentOutOfRangeException(nameof(indice));
        }

        _datos[indice] = item;
    }
}
