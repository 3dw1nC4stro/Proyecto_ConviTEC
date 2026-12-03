namespace Persistencia;
public interface IRegistroProcesados
{
    void GuardarMensajesProcesados(string[] ids);
    string[] CargarMensajesProcesados();
    string RutaArchivoMensajesProcesados { get; }
}