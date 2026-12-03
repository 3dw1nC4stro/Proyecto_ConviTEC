using System;

namespace Persistencia;
public sealed class RegistroProcesadosArchivo : IRegistroProcesados
{
    private readonly RepositorioJson<string> _repositorio;

    public RegistroProcesadosArchivo(
        string rutaArchivo,
        ISerializadorJson serializador,
        IEscritorAtomicoArchivos? escritor = null,
        Action<string, string?>? registro = null)
    {
        // La clave de un identificador es el propio texto.
        _repositorio = new RepositorioJson<string>(
            rutaArchivo,
            serializador,
            texto => texto,
            nombre: "mensajesProcesados",
            escritor: escritor,
            registro: registro);
    }
    public string RutaArchivoMensajesProcesados => _repositorio.RutaArchivo;
    public string[] CargarMensajesProcesados() => _repositorio.Cargar();
    public void GuardarMensajesProcesados(string[] ids) => _repositorio.Guardar(ids ?? Array.Empty<string>());
}
