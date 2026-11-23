using System;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Mensajeria;
public sealed class MensajeroEnMemoria : IMensajero
{
    private readonly object _candado = new object();
    private readonly Action<string, string?>? _registro;
    private readonly string _nombre;
    private Func<EntregaRecibida, Task>? _manejador;
    private Func<string, string, Task>? _enviarASede;
    private Func<string, string, Task>? _difundir;
    private string[] _enviados = Array.Empty<string>();
    private long _etiqueta;
    private bool _abierto;

    public MensajeroEnMemoria(string nombre = "memoria", Action<string, string?>? registro = null)
    {
        _nombre = nombre;
        _registro = registro;
    }

    public bool Conectado => _abierto;
    public string[] Enviados
    {
        get
        {
            lock (_candado)
            {
                string[] copia = new string[_enviados.Length];
                Array.Copy(_enviados, copia, _enviados.Length);
                return copia;
            }
        }
    }

    public Task ConectarAsync(Func<EntregaRecibida, Task>? manejador, CancellationToken cancelacion)
    {
        _manejador = manejador;
        _abierto = true;
        _registro?.Invoke("INFO", $"[{_nombre}] Transporte en memoria abierto (sin broker).");
        return Task.CompletedTask;
    }
    public void EngancharSede(Func<string, string, Task> envio)
    {
        _enviarASede = envio;
    }
    public void EngancharDifusion(Func<string, string, Task> difusion)
    {
        _difundir = difusion;
    }

    public async Task PublicarParaSedeAsync(string codigoSede, string textoJson, CancellationToken cancelacion)
    {
        Anotar(textoJson, "sede." + codigoSede);
        if (_enviarASede is null)
        {
            return;
        }

        await _enviarASede(codigoSede, textoJson).ConfigureAwait(false);
    }

    public async Task PublicarDifusionAsync(string codigoSedeEmisora, string textoJson, CancellationToken cancelacion)
    {
        Anotar(textoJson, RegistroMensajes.ClaveDifusionDe(codigoSedeEmisora));
        if (_difundir is null)
        {
            return;
        }

        await _difundir(codigoSedeEmisora, textoJson).ConfigureAwait(false);
    }
    public async Task EntregarAsync(string textoJson, string claveEnrutamiento = RegistroMensajes.ClaveDifusion, string sedeOrigen = "")
    {
        if (_manejador is null)
        {
            throw new InvalidOperationException("El transporte no tiene manejador: llame primero a ConectarAsync.");
        }

        long etiqueta = Interlocked.Increment(ref _etiqueta);
        EntregaRecibida entrega = new EntregaRecibida(textoJson, claveEnrutamiento, sedeOrigen, false, etiqueta, null);
        await _manejador(entrega).ConfigureAwait(false);
    }

    public Task ConfirmarAsync(EntregaRecibida entrega, CancellationToken cancelacion)
    {
        return Task.CompletedTask;
    }

    public Task RechazarAsync(EntregaRecibida entrega, CancellationToken cancelacion)
    {
        return Task.CompletedTask;
    }

    public Task CerrarAsync()
    {
        _abierto = false;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _abierto = false;
        return ValueTask.CompletedTask;
    }

    private void Anotar(string texto, string clave)
    {
        lock (_candado)
        {
            string[] nuevos = new string[_enviados.Length + 1];
            Array.Copy(_enviados, nuevos, _enviados.Length);
            nuevos[_enviados.Length] = clave + "|" + texto;
            _enviados = nuevos;
        }
    }
}
