using System;

namespace Persistencia;
public class ErrorPersistenciaException : Exception
{
    public ErrorPersistenciaException(string mensaje)
        : base(mensaje)
    {
    }

    public ErrorPersistenciaException(string mensaje, Exception? interna)
        : base(mensaje, interna)
    {
    }
}
public sealed class ArchivoCorruptoException : ErrorPersistenciaException
{
    public ArchivoCorruptoException(string rutaArchivo, string rutaRespaldo, string motivo, Exception? interna = null)
        : base($"El archivo '{rutaArchivo}' está corrupto ({motivo}). Se conservó un respaldo en '{rutaRespaldo}'.", interna)
    {
        RutaArchivo = rutaArchivo;
        RutaRespaldo = rutaRespaldo;
        Motivo = motivo;
    }

    public string RutaArchivo { get; }

    public string RutaRespaldo { get; }

    public string Motivo { get; }
}

public sealed class ErrorEscrituraException : ErrorPersistenciaException
{
    public ErrorEscrituraException(string rutaArchivo, string motivo, Exception? interna = null)
        : base($"No se pudo guardar de forma atómica el archivo '{rutaArchivo}': {motivo}.", interna)
    {
        RutaArchivo = rutaArchivo;
    }
    public string RutaArchivo { get; }
}
