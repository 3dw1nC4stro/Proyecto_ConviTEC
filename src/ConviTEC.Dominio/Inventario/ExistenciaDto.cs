namespace ConviTEC.Dominio;

/// <summary>
/// Dato de transferencia: cuántas unidades DISPONIBLES tiene una sede de un producto, y en qué versión.
/// Lo produce InventarioLocal.ExportarExistencias() y lo consume InventarioGlobal.
/// La mensajería (C) lo usa dentro de ActualizacionInventario y RespuestaSincronizacion: así hay un
/// solo contrato y el dominio no depende de las clases de mensajería.
/// </summary>
/// <remarks>
/// Tiene dos constructores: el de tres parámetros (dominio) y el vacío con propiedades init
/// (System.Text.Json y los inicializadores { Codigo = ..., ... } que usa la mensajería).
/// </remarks>
public sealed record ExistenciaDto
{
    public ExistenciaDto()
    {
    }

    public ExistenciaDto(string codigo, int cantidad, long version)
    {
        Codigo = codigo;
        Cantidad = cantidad;
        Version = version;
    }

    public string Codigo { get; init; } = string.Empty;

    public int Cantidad { get; init; }

    public long Version { get; init; }
}
