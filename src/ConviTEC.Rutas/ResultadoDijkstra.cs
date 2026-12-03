using ConviTEC.Estructuras;

namespace ConviTEC.Rutas;

/// <summary>Distancias mínimas desde un origen y predecesores para reconstruir cada camino.</summary>
public sealed class ResultadoDijkstra
{
    private readonly int[] _distancias;
    private readonly int[] _predecesores;
    private readonly int _origen;

    public ResultadoDijkstra(int[] distancias, int[] predecesores, int origen)
    {
        _distancias = distancias;
        _predecesores = predecesores;
        _origen = origen;
    }

    public int Origen => _origen;

    public bool EsAlcanzable(int destino)
    {
        if (destino < 0 || destino >= _distancias.Length)
        {
            return false;
        }
        return _distancias[destino] != int.MaxValue;
    }

    /// <returns>Minutos hasta el destino, o int.MaxValue si es inalcanzable.</returns>
    public int TiempoHasta(int destino)
    {
        return EsAlcanzable(destino) ? _distancias[destino] : int.MaxValue;
    }

    /// <summary>Índices desde el origen hasta el destino (ambos incluidos). Vacía si es inalcanzable.</summary>
    public ILista<int> ReconstruirCamino(int destino)
    {
        var camino = new ListaArreglo<int>();
        if (!EsAlcanzable(destino))
        {
            return camino;
        }

        // Se recorre hacia atrás con los predecesores y luego se invierte.
        int[] inverso = new int[_distancias.Length];
        int cuenta = 0;
        int actual = destino;
        while (actual != _origen && actual >= 0 && cuenta < inverso.Length)
        {
            inverso[cuenta++] = actual;
            actual = _predecesores[actual];
        }

        if (actual != _origen)
        {
            return new ListaArreglo<int>();
        }

        inverso[cuenta++] = _origen;
        for (int i = cuenta - 1; i >= 0; i--)
        {
            camino.Agregar(inverso[i]);
        }
        return camino;
    }
}
