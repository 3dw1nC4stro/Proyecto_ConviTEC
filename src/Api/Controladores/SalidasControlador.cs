using System;
using Api.Salidas;
using Api.Sede;
using ConviTEC.Rutas;
using Microsoft.AspNetCore.Mvc;
using Persistencia;

namespace Api.Controladores;

/// <summary>Acciones de salidas y entregas implementadas por B.</summary>
[ApiController]
[Route("api/salidas")]
public class SalidasControlador : ControllerBase
{
    private SedeConviTEC _sede;

    public SalidasControlador(SedeConviTEC sede)
    {
        if (sede == null)
        {
            throw new ArgumentNullException(nameof(sede));
        }
        _sede = sede;
    }

    [HttpGet]
    public IActionResult ObtenerSalidas()
    {
        return Ejecutar(gestor => gestor.ObtenerSalidas());
    }

    [HttpGet("pedidos")]
    public IActionResult ObtenerPedidos()
    {
        return Ejecutar(gestor => gestor.ObtenerPedidos());
    }

    [HttpGet("recorridos")]
    public IActionResult ObtenerRecorridos()
    {
        return Ejecutar(gestor => gestor.ObtenerRecorridos());
    }

    [HttpGet("peor-recorrido")]
    public IActionResult ObtenerPeorRecorrido()
    {
        return Ejecutar(gestor => gestor.ObtenerPeorRecorrido());
    }

    [HttpGet("reloj")]
    public IActionResult ObtenerHoraSimulada()
    {
        return Ejecutar(gestor => new RespuestaRelojSalida { HoraLocal = gestor.HoraLocal });
    }

    /// <summary>Recibe el resumen de un pedido después de que el flujo de A/C lo confirmó.</summary>
    [HttpPost("pedidos-confirmados")]
    public IActionResult RegistrarPedidoConfirmado([FromBody] PedidoConfirmadoParaSalida? pedido)
    {
        if (pedido == null)
        {
            return BadRequest(new { error = "Indique los datos del pedido confirmado." });
        }

        return Ejecutar(gestor => gestor.RegistrarPedidoConfirmado(pedido));
    }

    /// <summary>Control de demostración para fijar el reloj simulado en una hora local.</summary>
    [HttpPost("reloj/fijar")]
    public IActionResult FijarHoraSimulada([FromBody] FijarHoraSalidaSolicitud? solicitud)
    {
        if (solicitud == null)
        {
            return BadRequest(new { error = "Indique la hora local del reloj simulado." });
        }

        return Ejecutar(gestor => gestor.FijarHoraSimulada(solicitud.HoraLocal));
    }

    [HttpPost("reloj/avanzar")]
    public IActionResult AvanzarReloj([FromBody] AvanzarRelojSalidaSolicitud? solicitud)
    {
        if (solicitud == null || solicitud.Minutos <= 0)
        {
            return BadRequest(new { error = "Indique una cantidad de minutos mayor que cero." });
        }

        return Ejecutar(gestor => gestor.AvanzarReloj(TimeSpan.FromMinutes(solicitud.Minutos)));
    }

    [HttpPost("{id}/iniciar")]
    public IActionResult IniciarSalida(string id)
    {
        return Ejecutar(gestor => gestor.IniciarSalida(id));
    }

    [HttpPost("{id}/siguiente")]
    public IActionResult SiguienteEntrega(string id)
    {
        return Ejecutar(gestor => gestor.SiguienteEntrega(id));
    }

    [HttpPost("{id}/completar")]
    public IActionResult CompletarRecorrido(string id)
    {
        return Ejecutar(gestor => gestor.CompletarRecorrido(id));
    }

    private IActionResult Ejecutar(Func<GestorSalidas, object?> operacion)
    {
        try
        {
            object? resultado = _sede.EjecutarBloqueante(
                () => operacion(CrearGestor()),
                "HTTP-Salidas");
            return Ok(resultado);
        }
        catch (ArgumentException error)
        {
            return BadRequest(new { error = error.Message });
        }
        catch (InvalidOperationException error)
        {
            return Conflict(new { error = error.Message });
        }
    }

    private GestorSalidas CrearGestor()
    {
        MotorRutas? motor = _sede.Rutas as MotorRutas;
        if (motor == null)
        {
            throw new InvalidOperationException(_sede.ErrorRutas);
        }

        RepositorioJson<EstadoSalidas> repositorio = new RepositorioJson<EstadoSalidas>(
            _sede.Configuracion.RutaDatos("salidas.json"),
            _sede.Serializador,
            estado => estado.Id,
            "salidas");

        return new GestorSalidas(motor, _sede.Configuracion, _sede.Reloj, repositorio);
    }
}

public class FijarHoraSalidaSolicitud
{
    public DateTime HoraLocal { get; set; }
}

public class AvanzarRelojSalidaSolicitud
{
    public int Minutos { get; set; }
}
