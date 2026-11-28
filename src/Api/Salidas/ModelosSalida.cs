using System;
using ConviTEC.Rutas;

namespace Api.Salidas;

public enum EstadoSalida
{
    Programada,
    EnCurso,
    Completada
}

public enum EstadoPedidoSalida
{
    Pendiente,
    Entregado,
    NoAlcanzable,
    /// <summary>El vehículo llegó, pero la sede no pudo registrar la entrega (por ejemplo, pedido en conflicto).</summary>
    NoEntregado
}

/// <summary>Datos mínimos que B necesita cuando C confirma un pedido.</summary>
public class PedidoConfirmadoParaSalida
{
    public string IdPedido { get; set; } = string.Empty;
    public string Destino { get; set; } = string.Empty;
    public decimal MontoTotal { get; set; }
}

/// <summary>Copia operativa que B usa para programar y mostrar entregas.</summary>
public class PedidoSalida
{
    public string IdPedido { get; set; } = string.Empty;
    public string Destino { get; set; } = string.Empty;
    public decimal MontoTotal { get; set; }
    public string IdSalida { get; set; } = string.Empty;
    public EstadoPedidoSalida Estado { get; set; }
    /// <summary>Motivo cuando el pedido quedó NoEntregado.</summary>
    public string Motivo { get; set; } = string.Empty;
}

/// <summary>Una de las dos salidas del día de una sede.</summary>
public class Salida
{
    public string Id { get; set; } = string.Empty;
    public DateTime FechaHoraProgramada { get; set; }
    public DateTime? FechaHoraInicio { get; set; }
    public DateTime? FechaHoraFin { get; set; }
    public string Origen { get; set; } = string.Empty;
    public string UbicacionActual { get; set; } = string.Empty;
    public EstadoSalida Estado { get; set; }
    public int TiempoTotalMin { get; set; }
    public PedidoSalida[] Pedidos { get; set; } = Array.Empty<PedidoSalida>();
    public Parada[] Paradas { get; set; } = Array.Empty<Parada>();
}

/// <summary>Registro guardado al terminar una salida; sirve para calcular rendimiento.</summary>
public class RegistroRecorrido
{
    public string Id { get; set; } = string.Empty;
    public string IdSalida { get; set; } = string.Empty;
    public DateTime FechaHoraInicio { get; set; }
    public DateTime FechaHoraFin { get; set; }
    public int TiempoTotalMin { get; set; }
    public decimal MontoTotal { get; set; }
    public string[] IdsPedidos { get; set; } = Array.Empty<string>();
    public Parada[] Paradas { get; set; } = Array.Empty<Parada>();
}

/// <summary>Estado persistido exclusivamente por el módulo B.</summary>
public class EstadoSalidas
{
    public string Id { get; set; } = "SALIDAS";
    public DateTime RelojSimuladoUtc { get; set; }
    public Salida[] Salidas { get; set; } = Array.Empty<Salida>();
    public RegistroRecorrido[] Recorridos { get; set; } = Array.Empty<RegistroRecorrido>();
}

public class EstadoRelojSalida
{
    public DateTime HoraLocal { get; set; }
}

public class RespuestaSiguienteEntrega
{
    public bool HayEntrega { get; set; }
    public bool SalidaCompletada { get; set; }
    public Parada? Parada { get; set; }
    public string[] PedidosNoAlcanzables { get; set; } = Array.Empty<string>();
    /// <summary>Pedidos de esta parada que no se pudieron registrar como entregados, con su motivo.</summary>
    public string[] PedidosNoEntregados { get; set; } = Array.Empty<string>();
    public int TiempoTotalMin { get; set; }
}

public class RespuestaRelojSalida
{
    public DateTime HoraLocal { get; set; }
}
