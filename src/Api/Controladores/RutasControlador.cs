using System;
using Api.Sede;
using ConviTEC.Estructuras;
using ConviTEC.Rutas;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controladores;

/// <summary>Consultas de rutas (parte B): ubicaciones, camino más corto y recorrido voraz.</summary>
[ApiController]
[Route("api/rutas")]
public sealed class RutasControlador : ControllerBase
{
    private readonly SedeConviTEC _sede;

    public RutasControlador(SedeConviTEC sede)
    {
        _sede = sede ?? throw new ArgumentNullException(nameof(sede));
    }

    [HttpGet("ubicaciones")]
    public ActionResult<RespuestaUbicaciones> Ubicaciones()
    {
        if (_sede.Rutas is not MotorRutas motor)
        {
            return SinRutas();
        }

        string[] nombres = motor.Grafo.Nombres();
        var sedes = new ListaArreglo<string>();
        for (int i = 0; i < nombres.Length; i++)
        {
            if (motor.EsSede(nombres[i]))
            {
                sedes.Agregar(nombres[i]);
            }
        }

        return Ok(new RespuestaUbicaciones
        {
            Origen = _sede.Configuracion.VerticeGrafo,
            Ubicaciones = nombres,
            Sedes = sedes.AArreglo()
        });
    }

    /// <summary>Camino más corto con Dijkstra. Si no se puede entregar, incluye el motivo.</summary>
    [HttpGet("camino")]
    public ActionResult<RespuestaCamino> Camino([FromQuery] string? origen, [FromQuery] string destino)
    {
        if (_sede.Rutas is not MotorRutas motor)
        {
            return SinRutas();
        }

        string desde = string.IsNullOrWhiteSpace(origen) ? _sede.Configuracion.VerticeGrafo : origen;
        try
        {
            ResultadoDijkstra resultado = motor.CalcularCamino(desde);
            int indice = motor.Grafo.IndiceDe(destino);
            ILista<int> indices = resultado.ReconstruirCamino(indice);
            string[] camino = new string[indices.Tamano];
            for (int i = 0; i < camino.Length; i++)
            {
                camino[i] = motor.Grafo.Ubicacion(indices.Obtener(i)).Nombre;
            }

            bool alcanzable = resultado.EsAlcanzable(indice);
            return Ok(new RespuestaCamino
            {
                Alcanzable = alcanzable,
                TiempoMin = alcanzable ? resultado.TiempoHasta(indice) : null,
                Camino = camino,
                MotivoRechazoEntrega = motor.ExplicarRechazo(desde, destino)
            });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Valida si se puede entregar en un destino (endpoint de B). Responde el motivo concreto del rechazo:
    /// el enunciado pide rechazar los pedidos "con una explicación".
    /// </summary>
    [HttpGet("validar")]
    public ActionResult<RespuestaValidacion> Validar([FromQuery] string? origen, [FromQuery] string destino)
    {
        if (_sede.Rutas is not MotorRutas motor)
        {
            return SinRutas();
        }

        string desde = string.IsNullOrWhiteSpace(origen) ? _sede.Configuracion.VerticeGrafo : origen;
        string? motivo = motor.ExplicarRechazo(desde, destino);
        return Ok(new RespuestaValidacion
        {
            Origen = desde,
            Destino = destino,
            Valida = motivo is null,
            Mensaje = motivo ?? "El destino es válido para entrega."
        });
    }

    /// <summary>Recorrido voraz: siguiente destino más cercano, recalculando Dijkstra en cada parada.</summary>
    [HttpPost("recorrido")]
    public ActionResult<Recorrido> CalcularRecorrido([FromBody] SolicitudRecorrido? solicitud)
    {
        if (_sede.Rutas is not MotorRutas motor)
        {
            return SinRutas();
        }
        if (solicitud is null || solicitud.Entregas is null)
        {
            return BadRequest(new { error = "Indique las entregas del recorrido." });
        }

        string origen = string.IsNullOrWhiteSpace(solicitud.Origen) ? _sede.Configuracion.VerticeGrafo : solicitud.Origen;
        try
        {
            return Ok(motor.CalcularRecorrido(origen, solicitud.Entregas));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Ejemplo: un pedido a cada ubicación que no es sede, desde la sede actual.</summary>
    [HttpGet("demo")]
    public ActionResult<SolicitudRecorrido> Demo()
    {
        if (_sede.Rutas is not MotorRutas motor)
        {
            return SinRutas();
        }

        string[] nombres = motor.Grafo.Nombres();
        var entregas = new ListaArreglo<SolicitudEntrega>();
        int numero = 1;
        for (int i = 0; i < nombres.Length; i++)
        {
            if (!motor.EsSede(nombres[i]))
            {
                entregas.Agregar(new SolicitudEntrega($"DEMO-{numero++:D3}", nombres[i]));
            }
        }
        return Ok(new SolicitudRecorrido(_sede.Configuracion.VerticeGrafo, entregas.AArreglo()));
    }

    private ObjectResult SinRutas()
    {
        return StatusCode(503, new { error = _sede.ErrorRutas });
    }
}

public sealed class RespuestaUbicaciones
{
    public string Origen { get; set; } = string.Empty;
    public string[] Ubicaciones { get; set; } = Array.Empty<string>();
    public string[] Sedes { get; set; } = Array.Empty<string>();
}

public sealed class RespuestaCamino
{
    public bool Alcanzable { get; set; }
    public int? TiempoMin { get; set; }
    public string[] Camino { get; set; } = Array.Empty<string>();

    /// <summary>null si se puede entregar en ese destino; si no, la explicación (destino sede, inalcanzable...).</summary>
    public string? MotivoRechazoEntrega { get; set; }
}

public sealed class RespuestaValidacion
{
    public string Origen { get; set; } = string.Empty;
    public string Destino { get; set; } = string.Empty;
    public bool Valida { get; set; }
    public string Mensaje { get; set; } = string.Empty;
}
