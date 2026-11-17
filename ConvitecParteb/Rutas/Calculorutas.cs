public class MotorRutas
{
    private GrafoMatriz _grafo;
    private string[] _sedes;

    public MotorRutas(GrafoMatriz grafo, string[] sedes)
    {
        _grafo = grafo;
        _sedes = (string[])sedes.Clone();
    }

    public ResultadoDijkstra CalcularCamino(string origen)
    {
        int inicio = _grafo.IndiceDe(origen);
        if (inicio < 0)
        {
            throw new ArgumentException($"No existe la ubicación '{origen}'.");
        }

        int cantidadVertices = _grafo.NumVertices();
        int[] distancias = new int[cantidadVertices];
        int[] predecesores = new int[cantidadVertices];
        bool[] visitados = new bool[cantidadVertices];

        for (int i = 0; i < cantidadVertices; i++)
        {
            distancias[i] = int.MaxValue;
            predecesores[i] = -1;
        }

        distancias[inicio] = 0;

        for (int paso = 0; paso < cantidadVertices; paso++)
        {
            int actual = -1;
            int menorDistancia = int.MaxValue;

            for (int i = 0; i < cantidadVertices; i++)
            {
                if (!visitados[i] && distancias[i] < menorDistancia)
                {
                    actual = i;
                    menorDistancia = distancias[i];
                }
            }

            if (actual < 0)
            {
                break;
            }

            visitados[actual] = true;

            for (int vecino = 0; vecino < cantidadVertices; vecino++)
            {
                int peso = _grafo.Peso(actual, vecino);
                if (visitados[vecino] || peso == 0 || peso == GrafoMatriz.SIN_ARISTA)
                {
                    continue;
                }

                if (distancias[actual] > int.MaxValue - peso)
                {
                    continue;
                }

                int nuevaDistancia = distancias[actual] + peso;
                if (nuevaDistancia < distancias[vecino])
                {
                    distancias[vecino] = nuevaDistancia;
                    predecesores[vecino] = actual;
                }
            }
        }

        return new ResultadoDijkstra(distancias, predecesores, inicio);
    }

    public bool ValidarRuta(string origen, string destino)
    {
        for (int i = 0; i < _sedes.Length; i++)
        {
            if (_sedes[i] == destino)
            {
                return false;
            }
        }

        int indiceDestino = _grafo.IndiceDe(destino);
        if (indiceDestino < 0)
        {
            return false;
        }

        ResultadoDijkstra resultado = CalcularCamino(origen);
        return resultado.EsAlcanzable(indiceDestino);
    }

    public Recorrido CalcularRecorrido(string origen, SolicitudEntrega[] entregas)
    {
        if (_grafo.IndiceDe(origen) < 0)
        {
            throw new ArgumentException($"No existe la ubicación '{origen}'.");
        }

        bool[] usadas = new bool[entregas.Length];
        Lista<Parada> paradas = new Lista<Parada>();
        Lista<SolicitudEntrega> noAlcanzables = new Lista<SolicitudEntrega>();
        string ubicacionActual = origen;
        int tiempoAcumulado = 0;

        while (true)
        {
            ResultadoDijkstra resultado = CalcularCamino(ubicacionActual);
            int indiceElegido = -1;
            int menorTiempo = int.MaxValue;
            int menorIndiceDestino = int.MaxValue;

            for (int i = 0; i < entregas.Length; i++)
            {
                if (usadas[i])
                {
                    continue;
                }

                int indiceDestino = _grafo.IndiceDe(entregas[i].Destino);
                if (indiceDestino < 0 || EsSede(entregas[i].Destino))
                {
                    continue;
                }

                if (!resultado.EsAlcanzable(indiceDestino))
                {
                    continue;
                }

                int tiempo = resultado.TiempoHasta(indiceDestino);
                if (tiempo < menorTiempo || (tiempo == menorTiempo && indiceDestino < menorIndiceDestino))
                {
                    indiceElegido = i;
                    menorTiempo = tiempo;
                    menorIndiceDestino = indiceDestino;
                }
            }

            if (indiceElegido < 0)
            {
                break;
            }

            string destinoElegido = entregas[indiceElegido].Destino;
            Lista<string> idsPedidos = new Lista<string>();

            for (int i = 0; i < entregas.Length; i++)
            {
                if (!usadas[i] && entregas[i].Destino == destinoElegido)
                {
                    usadas[i] = true;
                    idsPedidos.Agregar(entregas[i].IdPedido);
                }
            }

            Lista<int> indicesCamino = resultado.ReconstruirCamino(menorIndiceDestino);
            string[] nombresCamino = new string[indicesCamino.Cantidad];
            for (int i = 0; i < nombresCamino.Length; i++)
            {
                nombresCamino[i] = _grafo.Ubicacion(indicesCamino.Obtener(i)).Nombre;
            }

            string[] pedidos = new string[idsPedidos.Cantidad];
            for (int i = 0; i < pedidos.Length; i++)
            {
                pedidos[i] = idsPedidos.Obtener(i);
            }

            tiempoAcumulado += menorTiempo;
            Parada parada = new Parada(destinoElegido, pedidos, nombresCamino, menorTiempo, tiempoAcumulado);
            paradas.Agregar(parada);
            ubicacionActual = destinoElegido;
        }

        for (int i = 0; i < entregas.Length; i++)
        {
            if (!usadas[i])
            {
                noAlcanzables.Agregar(entregas[i]);
            }
        }

        Parada[] arregloParadas = new Parada[paradas.Cantidad];
        for (int i = 0; i < arregloParadas.Length; i++)
        {
            arregloParadas[i] = paradas.Obtener(i);
        }

        SolicitudEntrega[] arregloNoAlcanzables = new SolicitudEntrega[noAlcanzables.Cantidad];
        for (int i = 0; i < arregloNoAlcanzables.Length; i++)
        {
            arregloNoAlcanzables[i] = noAlcanzables.Obtener(i);
        }

        return new Recorrido(arregloParadas, arregloNoAlcanzables, tiempoAcumulado);
    }

    private bool EsSede(string destino)
    {
        for (int i = 0; i < _sedes.Length; i++)
        {
            if (_sedes[i] == destino)
            {
                return true;
            }
        }

        return false;
    }
}
