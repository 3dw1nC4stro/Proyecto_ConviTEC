using System;
using ConviTEC.Estructuras;

namespace ConviTEC.Rutas;

/// <summary>
/// Dijkstra y recorrido voraz de entregas (en el UML: PlanificadorEntregas).
/// </summary>
/// <remarks>
/// Dijkstra con arreglos en O(V²): con matriz de adyacencia no hace falta cola de prioridad,
/// porque igual hay que revisar toda la fila de cada vértice.
/// </remarks>
public sealed class MotorRutas
{
    private readonly GrafoMatriz _grafo;
    private readonly ILista<string> _sedes;

    /// <param name="sedes">Vértices que son sedes: ahí no se entrega (DEC-23). Vienen de la configuración.</param>
    public MotorRutas(GrafoMatriz grafo, ILista<string> sedes)
    {
        _grafo = grafo ?? throw new ArgumentNullException(nameof(grafo));
        if (sedes is null)
        {
            throw new ArgumentNullException(nameof(sedes));
        }

        _sedes = new ListaArreglo<string>();
        sedes.Recorrer(sede => _sedes.Agregar(ValidacionRuta.Normalizar(sede)));
    }

    /// <summary>Constructor con arreglo de sedes (el que usaba la parte B).</summary>
    public MotorRutas(GrafoMatriz grafo, string[] sedes)
        : this(grafo, ListaDe(sedes))
    {
    }

    public GrafoMatriz Grafo => _grafo;

    private static ILista<string> ListaDe(string[] sedes)
    {
        if (sedes is null)
        {
            throw new ArgumentNullException(nameof(sedes));
        }
        var lista = new ListaArreglo<string>();
        for (int i = 0; i < sedes.Length; i++)
        {
            lista.Agregar(sedes[i]);
        }
        return lista;
    }

    public bool EsSede(string ubicacion) => _sedes.Contiene(ValidacionRuta.Normalizar(ubicacion));

    public ResultadoDijkstra CalcularCamino(string origen)
    {
        int inicio = _grafo.IndiceDe(origen);
        if (inicio < 0)
        {
            throw new ArgumentException($"No existe la ubicación '{origen}'.", nameof(origen));
        }

        int cantidad = _grafo.NumVertices();
        int[] distancias = new int[cantidad];
        int[] predecesores = new int[cantidad];
        bool[] visitados = new bool[cantidad];

        for (int i = 0; i < cantidad; i++)
        {
            distancias[i] = int.MaxValue;
            predecesores[i] = -1;
        }
        distancias[inicio] = 0;

        for (int paso = 0; paso < cantidad; paso++)
        {
            // 1. Elegir el vértice no visitado más cercano.
            int actual = -1;
            int menor = int.MaxValue;
            for (int i = 0; i < cantidad; i++)
            {
                if (!visitados[i] && distancias[i] < menor)
                {
                    actual = i;
                    menor = distancias[i];
                }
            }

            if (actual < 0)
            {
                break; // Lo que queda es inalcanzable (ej. componente de Liberia).
            }
            visitados[actual] = true;

            // 2. Relajar sus aristas.
            for (int vecino = 0; vecino < cantidad; vecino++)
            {
                int peso = _grafo.Peso(actual, vecino);
                if (visitados[vecino] || peso == 0 || peso == GrafoMatriz.SIN_ARISTA)
                {
                    continue;
                }
                if (distancias[actual] > int.MaxValue - peso)
                {
                    continue; // Evita el desbordamiento.
                }

                int nueva = distancias[actual] + peso;
                if (nueva < distancias[vecino])
                {
                    distancias[vecino] = nueva;
                    predecesores[vecino] = actual;
                }
            }
        }

        return new ResultadoDijkstra(distancias, predecesores, inicio);
    }

    /// <summary>
    /// Explica por qué no se puede entregar en un destino (el enunciado pide rechazar "con una explicación").
    /// </summary>
    /// <returns>null si el destino es válido; si no, el motivo del rechazo.</returns>
    public string? ExplicarRechazo(string origen, string destino)
    {
        if (_grafo.IndiceDe(origen) < 0)
        {
            return $"La sede de origen '{origen}' no existe en el grafo de rutas.";
        }
        if (_grafo.IndiceDe(destino) < 0)
        {
            return $"El destino '{destino}' no existe en el grafo de rutas.";
        }
        if (EsSede(destino))
        {
            return $"'{destino}' es una sede: no se realizan entregas en las sedes.";
        }
        if (!CalcularCamino(origen).EsAlcanzable(_grafo.IndiceDe(destino)))
        {
            return $"No existe una ruta desde '{origen}' hasta '{destino}'.";
        }
        return null;
    }

    /// <summary>Validación previa a reservar (DEC-04): el destino existe, es alcanzable y no es una sede.</summary>
    public bool ValidarRuta(string origen, string destino) => ExplicarRechazo(origen, destino) is null;

    /// <summary>
    /// Recorrido voraz: desde la ubicación actual se elige el destino pendiente más cercano,
    /// se entregan juntos todos sus pedidos y se recalcula Dijkstra desde ahí (requisito 10).
    /// Empate de tiempo: gana el menor índice del grafo (DEC-28). Sin regreso a la sede (DEC-26).
    /// </summary>
    public Recorrido CalcularRecorrido(string origen, SolicitudEntrega[] entregas)
    {
        if (entregas is null)
        {
            throw new ArgumentNullException(nameof(entregas));
        }
        if (_grafo.IndiceDe(origen) < 0)
        {
            throw new ArgumentException($"No existe la ubicación '{origen}'.", nameof(origen));
        }

        bool[] usadas = new bool[entregas.Length];
        var paradas = new ListaArreglo<Parada>();
        string ubicacionActual = origen;
        int tiempoAcumulado = 0;

        while (true)
        {
            ResultadoDijkstra resultado = CalcularCamino(ubicacionActual);
            int elegido = -1;
            int menorTiempo = int.MaxValue;
            int menorIndice = int.MaxValue;

            for (int i = 0; i < entregas.Length; i++)
            {
                if (usadas[i] || entregas[i] is null)
                {
                    continue;
                }

                int indice = _grafo.IndiceDe(entregas[i].Destino);
                if (indice < 0 || EsSede(entregas[i].Destino) || !resultado.EsAlcanzable(indice))
                {
                    continue;
                }

                int tiempo = resultado.TiempoHasta(indice);
                if (tiempo < menorTiempo || (tiempo == menorTiempo && indice < menorIndice))
                {
                    elegido = i;
                    menorTiempo = tiempo;
                    menorIndice = indice;
                }
            }

            if (elegido < 0)
            {
                break;
            }

            // Todos los pedidos con el mismo destino se entregan en la misma visita.
            string destino = entregas[elegido].Destino;
            var pedidos = new ListaArreglo<string>();
            for (int i = 0; i < entregas.Length; i++)
            {
                if (!usadas[i] && entregas[i] is not null && entregas[i].Destino == destino)
                {
                    usadas[i] = true;
                    pedidos.Agregar(entregas[i].IdPedido);
                }
            }

            ILista<int> indicesCamino = resultado.ReconstruirCamino(menorIndice);
            string[] camino = new string[indicesCamino.Tamano];
            for (int i = 0; i < camino.Length; i++)
            {
                camino[i] = _grafo.Ubicacion(indicesCamino.Obtener(i)).Nombre;
            }

            tiempoAcumulado += menorTiempo;
            paradas.Agregar(new Parada(destino, pedidos.AArreglo(), camino, menorTiempo, tiempoAcumulado));
            ubicacionActual = destino;
        }

        var noAlcanzables = new ListaArreglo<SolicitudEntrega>();
        for (int i = 0; i < entregas.Length; i++)
        {
            if (!usadas[i] && entregas[i] is not null)
            {
                noAlcanzables.Agregar(entregas[i]);
            }
        }

        return new Recorrido(paradas.AArreglo(), noAlcanzables.AArreglo(), tiempoAcumulado);
    }
}
