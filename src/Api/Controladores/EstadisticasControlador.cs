using System;
using Api.Sede;
using Api.Servicios;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controladores;

/// <summary>Ventas y estadísticas de la sede (parte A). Solo consultas.</summary>
[ApiController]
[Route("api/estadisticas")]
public sealed class EstadisticasControlador : ControllerBase
{
    private readonly SedeConviTEC _sede;

    public EstadisticasControlador(SedeConviTEC sede)
    {
        _sede = sede ?? throw new ArgumentNullException(nameof(sede));
    }

    /// <summary>Totales, productos más vendidos, producto estrella (DEC-31) y peor recorrido (DEC-29, DEC-30).</summary>
    [HttpGet]
    public ActionResult<ResumenEstadisticas> Resumen()
    {
        return Ok(_sede.EjecutarBloqueante(() => _sede.Estadisticas.Resumen(), "HTTP-Estadisticas"));
    }

    /// <summary>Historial de ventas con cantidades, fechas, precios y montos (más reciente primero).</summary>
    [HttpGet("ventas")]
    public ActionResult<VistaVenta[]> Ventas()
    {
        return Ok(_sede.EjecutarBloqueante(() => _sede.Estadisticas.HistorialVentas(), "HTTP-Estadisticas"));
    }

    /// <summary>Solo el producto estrella; 204 si todavía no hay ventas.</summary>
    [HttpGet("producto-estrella")]
    public ActionResult<VistaProductoVendido> ProductoEstrella()
    {
        VistaProductoVendido? estrella = _sede.EjecutarBloqueante(() => _sede.Estadisticas.Resumen().ProductoEstrella, "HTTP-Estadisticas");
        return estrella is null ? NoContent() : Ok(estrella);
    }
}
