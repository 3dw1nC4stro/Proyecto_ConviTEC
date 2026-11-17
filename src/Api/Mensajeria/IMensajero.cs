using System;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Mensajeria;
public interface IMensajero : IAsyncDisposable
{
    bool Conectado { get; }
    Task ConectarAsync(Func<EntregaRecibida, Task>? manejador, CancellationToken cancelacion);
    Task PublicarParaSedeAsync(string codigoSede, string textoJson, CancellationToken cancelacion);
    Task PublicarDifusionAsync(string codigoSedeEmisora, string textoJson, CancellationToken cancelacion);
    Task ConfirmarAsync(EntregaRecibida entrega, CancellationToken cancelacion);
    Task RechazarAsync(EntregaRecibida entrega, CancellationToken cancelacion);
    Task CerrarAsync();
}

public sealed class EntregaRecibida
{
    public EntregaRecibida(string texto, string tipoTecnico, string codigoSedeOrigen, bool reentregado, long etiquetaEntrega, object? referencia)
    {
        Texto = texto ?? string.Empty;
        TipoTecnico = tipoTecnico ?? string.Empty;
        CodigoSedeOrigen = codigoSedeOrigen ?? string.Empty;
        Reentregado = reentregado;
        EtiquetaEntrega = etiquetaEntrega;
        Referencia = referencia;
    }
    public string Texto { get; }
    public string TipoTecnico { get; }
    public string CodigoSedeOrigen { get; }
    public bool Reentregado { get; }
    public long EtiquetaEntrega { get; }
    public object? Referencia { get; }
}
