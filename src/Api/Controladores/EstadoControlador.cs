using Api.Sede;
using Microsoft.AspNetCore.Mvc;

namespace ConviTEC.Api.Controladores;
[ApiController]
[Route("api/estado")]
public sealed class EstadoControlador : ControllerBase
{
    private readonly SedeConviTEC _sede;
    public EstadoControlador(SedeConviTEC sede)
    {
        _sede = sede;
    }
    [HttpGet]
    public ActionResult<EstadoSedeResumen> Obtener()
    {
        return Ok(_sede.ObtenerResumen());
    }
    [HttpGet("salud")]
    public ActionResult<string> Salud()
    {
        EstadoSedeResumen resumen = _sede.ObtenerResumen();
        return Ok($"OK {resumen.Codigo} | estado={resumen.Estado} | hora local={resumen.HoraLocal} | reloj={resumen.Reloj}");
    }
}