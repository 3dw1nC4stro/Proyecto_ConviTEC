public class ResultadoDijkstra
{
    private int[] _distancias, _predecesores;
    private int _origen;
    public ResultadoDijkstra(int[] distancias, int[] predecesores, int origen)
    {
        _distancias = distancias;
        _predecesores = predecesores;
        _origen = origen;
    }

    public bool EsAlcanzable(int destino)
    {
        if (destino < 0 || destino >= _distancias.Length)
        {
            return false;
        }

        return _distancias[destino] != int.MaxValue;
    }

    public int TiempoHasta(int destino)
    {
        if (!EsAlcanzable(destino))
        {
            return int.MaxValue;
        }

        return _distancias[destino];
    }
    public Lista<int> ReconstruirCamino(int destino)
    {
        Lista<int> camino = new Lista<int>();
        if (!EsAlcanzable(destino))
        {
            return camino;
        }

        int[] inverso = new int[_distancias.Length];
        int cuenta = 0;
        int actual = destino;

        while (actual != _origen && actual >= 0 && cuenta < inverso.Length)
        {
            inverso[cuenta] = actual;
            cuenta++;
            actual = _predecesores[actual];
        }

        if (actual != _origen)
        {
            return new Lista<int>();
        }

        inverso[cuenta++] = _origen;
        for (int i = cuenta - 1; i >= 0; i--)
        {
            camino.Agregar(inverso[i]);
        }

        return camino;
    }
}
