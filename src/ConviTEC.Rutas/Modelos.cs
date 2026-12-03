using System;

namespace ConviTEC.Rutas;

/// <summary>Conexión bidireccional entre dos ubicaciones, leída del archivo de rutas.</summary>
public sealed class Ruta
{
    public Ruta(string id, string origen, string destino, int tiempoMin)
    {
        Id = id;
        Origen = origen;
        Destino = destino;
        TiempoMin = tiempoMin;
    }

    public string Id { get; internal set; }

    public string Origen { get; }

    public string Destino { get; }

    /// <summary>Se puede reducir al consolidar rutas duplicadas (se conserva la de menor tiempo).</summary>
    public int TiempoMin { get; internal set; }
}

/// <summary>Vértice del grafo: una sede o un punto de entrega.</summary>
public sealed class Ubicacion
{
    public Ubicacion(string nombre)
    {
        Nombre = nombre ?? throw new ArgumentNullException(nameof(nombre));
    }

    public string Nombre { get; }
}

/// <summary>Pedido que debe entregarse en un destino. No depende de la clase Pedido del dominio.</summary>
public sealed class SolicitudEntrega
{
    public SolicitudEntrega(string idPedido, string destino)
    {
        IdPedido = idPedido;
        Destino = destino;
    }

    public string IdPedido { get; set; }

    public string Destino { get; set; }
}

/// <summary>Datos de entrada del endpoint de recorrido.</summary>
public sealed class SolicitudRecorrido
{
    public SolicitudRecorrido(string origen, SolicitudEntrega[] entregas)
    {
        Origen = origen;
        Entregas = entregas;
    }

    public string Origen { get; set; }

    public SolicitudEntrega[] Entregas { get; set; }
}

/// <summary>Una visita del vehículo: todos los pedidos que van a ese destino se entregan juntos.</summary>
/// <remarks>Usa arreglos nativos porque es un objeto de salida que se envía como JSON.</remarks>
public sealed class Parada
{
    public Parada(string destino, string[] pedidos, string[] caminoIntermedio, int tiempoTramoMin, int tiempoAcumuladoMin)
    {
        Destino = destino;
        Pedidos = pedidos;
        CaminoIntermedio = caminoIntermedio;
        TiempoTramoMin = tiempoTramoMin;
        TiempoAcumuladoMin = tiempoAcumuladoMin;
    }

    public string Destino { get; }

    public string[] Pedidos { get; }

    /// <summary>Ubicaciones recorridas desde la parada anterior hasta esta (incluye ambos extremos).</summary>
    public string[] CaminoIntermedio { get; }

    public int TiempoTramoMin { get; }

    public int TiempoAcumuladoMin { get; }
}

/// <summary>Resultado del algoritmo voraz. El recorrido termina en la última entrega, sin regreso (DEC-26).</summary>
public sealed class Recorrido
{
    public Recorrido(Parada[] paradas, SolicitudEntrega[] noAlcanzables, int tiempoTotalMin)
    {
        Paradas = paradas;
        NoAlcanzables = noAlcanzables;
        TiempoTotalMin = tiempoTotalMin;
    }

    public Parada[] Paradas { get; }

    /// <summary>Pedidos cuyo destino no existe, es una sede o no se puede alcanzar.</summary>
    public SolicitudEntrega[] NoAlcanzables { get; }

    public int TiempoTotalMin { get; }
}
