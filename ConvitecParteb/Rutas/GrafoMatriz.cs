public class GrafoMatriz
{
    public const int SIN_ARISTA = int.MaxValue;

    private Ubicacion[] _ubicaciones;
    private int[,] _matriz;

    public GrafoMatriz(Ubicacion[] ubicaciones, Lista<Ruta> rutas)
    {
        _ubicaciones = (Ubicacion[])ubicaciones.Clone();
        _matriz = new int[ubicaciones.Length, ubicaciones.Length];

        for (int fila = 0; fila < ubicaciones.Length; fila++)
        {
            for (int columna = 0; columna < ubicaciones.Length; columna++)
            {
                if (fila == columna)
                {
                    _matriz[fila, columna] = 0;
                }
                else
                {
                    _matriz[fila, columna] = SIN_ARISTA;
                }
            }
        }

        for (int i = 0; i < rutas.Cantidad; i++)
        {
            Ruta ruta = rutas.Obtener(i);
            int indiceOrigen = IndiceDe(ruta.Origen);
            int indiceDestino = IndiceDe(ruta.Destino);

            if (indiceOrigen < 0 || indiceDestino < 0)
            {
                throw new InvalidDataException("Una ruta usa una ubicación desconocida.");
            }

            _matriz[indiceOrigen, indiceDestino] = ruta.TiempoMin;
            _matriz[indiceDestino, indiceOrigen] = ruta.TiempoMin;
        }
    }

    public int NumVertices()
    {
        return _ubicaciones.Length;
    }

    public int IndiceDe(string nombre)
    {
        for (int i = 0; i < _ubicaciones.Length; i++)
        {
            if (_ubicaciones[i].Nombre == nombre)
            {
                return i;
            }
        }

        return -1;
    }

    public int Peso(int origen, int destino)
    {
        return _matriz[origen, destino];
    }

    public Ubicacion Ubicacion(int indice)
    {
        return _ubicaciones[indice];
    }
}
