using System;
using System.IO;

namespace Persistencia;
public interface IEscritorAtomicoArchivos
{
    void EscribirTextoAtomico(string ruta, string contenido);
}

public sealed class EscritorAtomicoArchivos : IEscritorAtomicoArchivos
{
    public void EscribirTextoAtomico(string ruta, string contenido)
    {
        string rutaAbsoluta = Path.GetFullPath(ruta);
        string? directorio = Path.GetDirectoryName(rutaAbsoluta);

        if (!string.IsNullOrEmpty(directorio) && !Directory.Exists(directorio))
        {
            Directory.CreateDirectory(directorio);
        }

        string rutaTemporal = rutaAbsoluta + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(contenido);

            using (FileStream flujo = new FileStream(
                       rutaTemporal,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 8192,
                       FileOptions.None))
            {
                flujo.Write(bytes, 0, bytes.Length);
                flujo.Flush(flushToDisk: true);
            }

            ReemplazarDestino(rutaTemporal, rutaAbsoluta);
        }
        catch
        {
            EliminarSiExiste(rutaTemporal);
            throw;
        }
    }

    private static void ReemplazarDestino(string rutaTemporal, string rutaDestino)
    {
        if (!File.Exists(rutaDestino))
        {
            File.Move(rutaTemporal, rutaDestino, overwrite: true);
            return;
        }

        try
        {
            File.Replace(rutaTemporal, rutaDestino, destinationBackupFileName: null, ignoreMetadataErrors: true);
        }
        catch (IOException)
        {
            // El destino está abierto/bloqueado 
            // File.Move con sobrescritura sigue siendo atómico y sustituye el archivo de una sola vez.
            File.Move(rutaTemporal, rutaDestino, overwrite: true);
        }
        catch (PlatformNotSupportedException)
        {
            File.Move(rutaTemporal, rutaDestino, overwrite: true);
        }
    }

    private static void EliminarSiExiste(string ruta)
    {
        try
        {
            if (File.Exists(ruta))
            {
                File.Delete(ruta);
            }
        }
        catch (IOException)
        {
            // Ignorado a propósito: si no se puede borrar el temporal, el dato bueno sigue intacto.
        }
        catch (UnauthorizedAccessException)
        {
            // Ignorado a propósito: idem.
        }
    }
}
