public class Ruta
{
    public string Id { get; set; }
    public string Origen { get; set; }
    public string Destino { get; set; }
    public int TiempoMin { get; set; }
    public Ruta(string id, string origen, string destino, int tiempoMin)
    { Id = id; Origen = origen; Destino = destino; TiempoMin = tiempoMin; }
}

public class Ubicacion
{
    public string Nombre { get; set; }
    public Ubicacion(string nombre) { Nombre = nombre; }
}

public class SolicitudEntrega
{
    public string IdPedido { get; set; }
    public string Destino { get; set; }
    public SolicitudEntrega(string idPedido, string destino) { IdPedido = idPedido; Destino = destino; }
}

public class SolicitudRecorrido
{
    public string Origen { get; set; }
    public SolicitudEntrega[] Entregas { get; set; }
    public SolicitudRecorrido(string origen, SolicitudEntrega[] entregas) { Origen = origen; Entregas = entregas; }
}

public class Parada
{
    public string Destino { get; set; }
    public string[] Pedidos { get; set; }
    public string[] CaminoIntermedio { get; set; }
    public int TiempoTramoMin { get; set; }
    public int TiempoAcumuladoMin { get; set; }
    public Parada(string destino, string[] pedidos, string[] camino, int tramo, int acumulado)
    { Destino = destino; Pedidos = pedidos; CaminoIntermedio = camino; TiempoTramoMin = tramo; TiempoAcumuladoMin = acumulado; }
}

public class Recorrido
{
    public Parada[] Paradas { get; set; }
    public SolicitudEntrega[] NoAlcanzables { get; set; }
    public int TiempoTotalMin { get; set; }
    public Recorrido(Parada[] paradas, SolicitudEntrega[] noAlcanzables, int tiempoTotal)
    { Paradas = paradas; NoAlcanzables = noAlcanzables; TiempoTotalMin = tiempoTotal; }
}
