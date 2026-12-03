using System;
using Api.Sede;
using Api.Servicios;
using ConviTEC.Dominio;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controladores;

/// <summary>Inventario local, catálogo global y operaciones de inventario de la sede.</summary>
/// <remarks>Todo pasa por EjecutarBloqueante: el candado de la sede protege las estructuras propias.</remarks>
[ApiController]
[Route("api/inventario")]
public sealed class InventarioControlador : ControllerBase
{
    private readonly SedeConviTEC _sede;

    public InventarioControlador(SedeConviTEC sede)
    {
        _sede = sede ?? throw new ArgumentNullException(nameof(sede));
    }

    /// <summary>Productos de esta sede con precio, cantidad, reservado y disponible.</summary>
    [HttpGet("local")]
    public ActionResult<VistaItemInventario[]> Local()
    {
        return Ok(_sede.EjecutarBloqueante(() => _sede.Inventario.VistaInventarioLocal()));
    }

    /// <summary>Catálogo global: cada producto con su disponible en cada sede.</summary>
    [HttpGet("global")]
    public ActionResult<VistaExistenciaGlobal[]> Global()
    {
        return Ok(_sede.EjecutarBloqueante(() => _sede.Inventario.VistaCatalogoGlobal()));
    }

    /// <summary>Incorpora unidades de un producto al inventario local.</summary>
    [HttpPost("unidades")]
    public ActionResult<VistaItemInventario> AgregarUnidades([FromBody] ComandoAgregarUnidades? comando)
    {
        if (comando is null || string.IsNullOrWhiteSpace(comando.Codigo))
        {
            return BadRequest(new { error = "Indique el código del producto." });
        }

        try
        {
            ItemInventario item = _sede.EjecutarBloqueante(
                () => _sede.Inventario.AgregarUnidades(comando.Codigo.Trim(), comando.Cantidad));
            return Ok(new VistaItemInventario
            {
                Codigo = item.Codigo,
                Nombre = item.Producto.Nombre,
                Categoria = item.Producto.Categoria,
                Precio = item.Producto.Precio,
                Cantidad = item.Cantidad,
                Reservada = item.CantidadReservada,
                Disponible = item.Disponible(),
                Version = item.Version
            });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    /// <summary>Registra un producto nuevo (código generado por la sede) y lo difunde a las demás.</summary>
    [HttpPost("productos")]
    public ActionResult<Producto> RegistrarProducto([FromBody] ComandoRegistrarProducto? comando)
    {
        if (comando is null)
        {
            return BadRequest(new { error = "Faltan los datos del producto." });
        }

        try
        {
            Producto producto = _sede.EjecutarBloqueante(() => _sede.Inventario.RegistrarProducto(
                comando.Nombre ?? string.Empty,
                comando.Descripcion ?? string.Empty,
                comando.Categoria ?? string.Empty,
                comando.Precio,
                comando.CantidadInicial));
            return Created($"/api/inventario/local", producto);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}

public sealed class ComandoAgregarUnidades
{
    public string Codigo { get; set; } = string.Empty;
    public int Cantidad { get; set; }
}

public sealed class ComandoRegistrarProducto
{
    public string? Nombre { get; set; }
    public string? Descripcion { get; set; }
    public string? Categoria { get; set; }
    public double Precio { get; set; }
    public int CantidadInicial { get; set; }
}
