using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Api.Configuracion;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace Api.Mensajeria;
public sealed class MensajeroRabbit : IMensajero
{
    private const int ReintentosConexion = 3;
    private static readonly TimeSpan EsperaEntreIntentos = TimeSpan.FromSeconds(3);

    private readonly ConfiguracionSede _configuracion;
    private readonly Action<string, string?> _registro;
    private readonly object _candado = new object();
    private readonly object _candadoPublicacion = new object();

    private IConnection? _conexion;
    private IModel? _canalConsumo;
    private IModel? _canalPublicacion;
    private Func<EntregaRecibida, Task>? _manejador;
    private CancellationToken _cancelacion;
    private volatile bool _conectado;
    private volatile bool _cerrando;
    private bool _declarado;
    public MensajeroRabbit(ConfiguracionSede configuracion, Action<string, string?> registro)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
    }
    public bool Conectado => _conectado && _conexion is not null && _conexion.IsOpen;
    public string CodigoSede => _configuracion.Codigo;

    public async Task ConectarAsync(Func<EntregaRecibida, Task>? manejador, CancellationToken cancelacion)
    {
        _manejador = manejador;
        _cancelacion = cancelacion;
        _cerrando = false;

        ConnectionFactory fabrica = new ConnectionFactory
        {
            HostName = _configuracion.Rabbit.Host,
            Port = _configuracion.Rabbit.Puerto,
            UserName = _configuracion.Rabbit.Usuario,
            Password = _configuracion.Rabbit.Clave,
            VirtualHost = "/",
            DispatchConsumersAsync = true,          // consumidor async: el manejador puede esperar sin bloquear el hilo
            AutomaticRecoveryEnabled = true,        // reconexión automática del cliente
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
            TopologyRecoveryEnabled = true,
            RequestedHeartbeat = TimeSpan.FromSeconds(30),
            ClientProvidedName = $"ConviTEC-{_configuracion.Codigo}-{Environment.MachineName}"
        };

        Exception? ultimoError = null;

        for (int intento = 1; intento <= ReintentosConexion; intento++)
        {
            try
            {
                IConnection conexion = fabrica.CreateConnection($"ConviTEC {_configuracion.Codigo}");
                conexion.ConnectionShutdown += AlCerrarseLaConexion;
                if (conexion is IAutorecoveringConnection recuperable)
                {
                    recuperable.RecoverySucceeded += AlRecuperarseLaConexion;
                    recuperable.ConnectionRecoveryError += AlFallarLaRecuperacion;
                }

                lock (_candado)
                {
                    _conexion = conexion;
                    _declarado = false;
                }

                DeclararTopologia();
                IniciarConsumo();
                _conectado = true;

                _registro("INFO",
                    $"[{_configuracion.Codigo}] Conectado a RabbitMQ en {_configuracion.Rabbit.Host}:{_configuracion.Rabbit.Puerto} " +
                    $"(exchange={_configuracion.Rabbit.NombreExchange}, cola={_configuracion.NombreCola}, prefetch={_configuracion.Prefetch}).");
                return;
            }
            catch (Exception ex) when (ex is BrokerUnreachableException or ConnectFailureException or IOException or SocketException)
            {
                ultimoError = ex;
                _registro("ADVERTENCIA",
                    $"[{_configuracion.Codigo}] Intento {intento}/{ReintentosConexion} de conexión a RabbitMQ falló: {ExplicarFallo(ex)}");

                if (intento < ReintentosConexion)
                {
                    await Task.Delay(EsperaEntreIntentos, cancelacion).ConfigureAwait(false);
                }
            }
        }

        _conectado = false;
        throw new InvalidOperationException(
            $"No se pudo conectar a RabbitMQ en {_configuracion.Rabbit.Host}:{_configuracion.Rabbit.Puerto} " +
            $"tras {ReintentosConexion} intentos. Último error: {(ultimoError is null ? "desconocido" : ExplicarFallo(ultimoError))}", ultimoError);
    }

    /// <summary>
    /// RabbitMQ.Client resume TODO fallo de conexión como "None of the specified endpoints were reachable",
    /// incluido un usuario o clave incorrectos. Aquí se busca la causa real en las excepciones internas
    /// para que el registro diga qué revisar (red/firewall o credenciales).
    /// </summary>
    private string ExplicarFallo(Exception ex)
    {
        for (Exception? actual = ex; actual is not null; actual = actual.InnerException)
        {
            string texto = actual.Message ?? string.Empty;
            if (actual is AuthenticationFailureException
                || texto.IndexOf("ACCESS_REFUSED", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string pista = string.Equals(_configuracion.Rabbit.Usuario, "guest", StringComparison.OrdinalIgnoreCase)
                    ? " El usuario 'guest' solo puede conectarse desde la misma computadora que RabbitMQ: cree otro usuario (vea el README)."
                    : " Verifique que el usuario exista en RabbitMQ (rabbitmqctl list_users) y que la clave coincida.";
                return $"RabbitMQ rechazó el usuario '{_configuracion.Rabbit.Usuario}' (credenciales o permisos).{pista}";
            }
            if (actual is SocketException)
            {
                return $"no hay conexión de red con {_configuracion.Rabbit.Host}:{_configuracion.Rabbit.Puerto} ({texto}). " +
                       "Revise que RabbitMQ esté encendido, la IP y el firewall (puerto 5672).";
            }
        }
        string interno = ex.InnerException is null ? string.Empty : " → " + ex.InnerException.Message;
        return ex.Message + interno;
    }

    public void DeclararTopologia()
    {
        lock (_candado)
        {
            if (_conexion is null || !_conexion.IsOpen)
            {
                throw new InvalidOperationException("La conexión no está abierta: no se puede declarar la topología.");
            }

            if (_declarado)
            {
                return;
            }

            IModel canalDeclaracion = _conexion.CreateModel();
            try
            {
                canalDeclaracion.ExchangeDeclare(
                    exchange: _configuracion.Rabbit.NombreExchange,
                    type: ExchangeType.Topic,
                    durable: true,
                    autoDelete: false,
                    arguments: null);

                canalDeclaracion.QueueDeclare(
                    queue: _configuracion.NombreCola,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null);

                // Mensajes dirigidos a esta sede.
                canalDeclaracion.QueueBind(
                    queue: _configuracion.NombreCola,
                    exchange: _configuracion.Rabbit.NombreExchange,
                    routingKey: RegistroMensajes.ClaveSede(_configuracion.Codigo));

                // Difusiones (patrón topic: "difusion.<sede emisora>").
                canalDeclaracion.QueueBind(
                    queue: _configuracion.NombreCola,
                    exchange: _configuracion.Rabbit.NombreExchange,
                    routingKey: RegistroMensajes.PatronDifusion);

                _declarado = true;
            }
            finally
            {
                canalDeclaracion.Close();
                canalDeclaracion.Dispose();
            }
        }
    }

    public void IniciarConsumo()
    {
        lock (_candado)
        {
            if (_conexion is null || !_conexion.IsOpen)
            {
                throw new InvalidOperationException("La conexión no está abierta: no se puede consumir.");
            }

            CerrarCanalesSinCandado();

            _canalConsumo = _conexion.CreateModel();
            _canalConsumo.BasicQos(prefetchSize: 0, prefetchCount: _configuracion.Prefetch, global: false);

            _canalPublicacion = _conexion.CreateModel();
            _canalPublicacion.ConfirmSelect();

            AsyncEventingBasicConsumer consumidor = new AsyncEventingBasicConsumer(_canalConsumo);
            consumidor.Received += AlRecibir;

            _canalConsumo.BasicConsume(
                queue: _configuracion.NombreCola,
                autoAck: false,                 // clave: confirmación explícita después de aplicar
                consumer: consumidor);
        }

        _registro("INFO",
            $"[{_configuracion.Codigo}] Consumidor activo en '{_configuracion.NombreCola}' con ack manual y prefetch {_configuracion.Prefetch}.");
    }

    public Task PublicarParaSedeAsync(string codigoSede, string textoJson, CancellationToken cancelacion)
    {
        return PublicarConClaveAsync(RegistroMensajes.ClaveSede(codigoSede), textoJson, codigoSede);
    }
    public Task PublicarDifusionAsync(string codigoSedeEmisora, string textoJson, CancellationToken cancelacion)
    {
        return PublicarConClaveAsync(RegistroMensajes.ClaveDifusionDe(codigoSedeEmisora), textoJson, codigoSedeEmisora);
    }

    public Task ConfirmarAsync(EntregaRecibida entrega, CancellationToken cancelacion)
    {
        if (entrega?.Referencia is not BasicDeliverEventArgs argumentos)
        {
            return Task.CompletedTask;
        }

        IModel? canal = _canalConsumo;
        if (canal is null || !canal.IsOpen)
        {
            return Task.CompletedTask;
        }

        try
        {
            canal.BasicAck(argumentos.DeliveryTag, multiple: false);
        }
        catch (Exception ex) when (ex is AlreadyClosedException or IOException)
        {
            _registro("ADVERTENCIA", $"[{_configuracion.Codigo}] El canal se cerró al confirmar la entrega {argumentos.DeliveryTag}: {ex.Message}");
        }

        return Task.CompletedTask;
    }

    public Task RechazarAsync(EntregaRecibida entrega, CancellationToken cancelacion)
    {
        if (entrega?.Referencia is not BasicDeliverEventArgs argumentos)
        {
            return Task.CompletedTask;
        }

        IModel? canal = _canalConsumo;
        if (canal is null || !canal.IsOpen)
        {
            return Task.CompletedTask;
        }

        try
        {
            // requeue: false -> el mensaje se descarta. Evita un ciclo infinito con mensajes inválidos.
            canal.BasicNack(argumentos.DeliveryTag, multiple: false, requeue: false);
        }
        catch (Exception ex) when (ex is AlreadyClosedException or IOException)
        {
            _registro("ADVERTENCIA", $"[{_configuracion.Codigo}] El canal se cerró al rechazar la entrega {argumentos.DeliveryTag}: {ex.Message}");
        }

        return Task.CompletedTask;
    }

    public Task CerrarAsync()
    {
        _cerrando = true;
        _conectado = false;

        lock (_candado)
        {
            CerrarCanalesSinCandado();

            IConnection? conexion = _conexion;
            _conexion = null;
            _declarado = false;

            if (conexion is not null)
            {
                try
                {
                    conexion.ConnectionShutdown -= AlCerrarseLaConexion;
                    if (conexion is IAutorecoveringConnection recuperable)
                    {
                        recuperable.RecoverySucceeded -= AlRecuperarseLaConexion;
                        recuperable.ConnectionRecoveryError -= AlFallarLaRecuperacion;
                    }
                    if (conexion.IsOpen)
                    {
                        conexion.Close(TimeSpan.FromSeconds(5));
                    }

                    conexion.Dispose();
                }
                catch (Exception ex)
                {
                    _registro("ADVERTENCIA", $"[{_configuracion.Codigo}] Error al cerrar la conexión de RabbitMQ: {ex.Message}");
                }
            }
        }

        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await CerrarAsync().ConfigureAwait(false);
    }

    // Internos
    private async Task PublicarConClaveAsync(string claveEnrutamiento, string textoJson, string destino)
    {
        IModel? canal = _canalPublicacion;
        if (canal is null || !canal.IsOpen)
        {
            throw new InvalidOperationException("El canal de publicación no está abierto.");
        }

        byte[] cuerpo = Encoding.UTF8.GetBytes(textoJson ?? string.Empty);

        IBasicProperties propiedades;
        lock (_candadoPublicacion)
        {
            propiedades = canal.CreateBasicProperties();
        }
        propiedades.Persistent = true;
        propiedades.ContentType = "application/json";
        propiedades.ContentEncoding = "utf-8";
        propiedades.DeliveryMode = 2;
        propiedades.MessageId = ExtraerIdMensaje(textoJson ?? string.Empty);
        propiedades.Type = claveEnrutamiento;
        propiedades.Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        // Única colección nativa del proyecto: la API de RabbitMQ exige un IDictionary para los encabezados.
        // Es código de borde con la librería externa, permitido por el profesor (DEC-02).
        propiedades.Headers = new Dictionary<string, object>
        {
            { RegistroMensajes.CabeceraSedeOrigen, _configuracion.Codigo },
            { RegistroMensajes.CabeceraTipo, TipoDesdeClave(claveEnrutamiento) }
        };

        // Publicación con confirmación del broker: si el broker no confirma, se considera fallo.
        // El canal (IModel) no es seguro entre hilos: se publica de uno en uno (HTTP, consumidor y tareas).
        lock (_candadoPublicacion)
        {
            canal.BasicPublish(
                exchange: _configuracion.Rabbit.NombreExchange,
                routingKey: claveEnrutamiento,
                basicProperties: propiedades,
                body: cuerpo);

            if (!canal.WaitForConfirms(TimeSpan.FromSeconds(5)))
            {
                throw new InvalidOperationException($"El broker no confirmó la publicación en '{claveEnrutamiento}'.");
            }
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    private async Task AlRecibir(object remitente, BasicDeliverEventArgs argumentos)
    {
        if (_cerrando)
        {
            return;
        }

        string texto = Encoding.UTF8.GetString(argumentos.Body.Span.ToArray());
        string origen = LeerCabecera(argumentos.BasicProperties, RegistroMensajes.CabeceraSedeOrigen);
        string tipo = LeerCabecera(argumentos.BasicProperties, RegistroMensajes.CabeceraTipo);

        EntregaRecibida entrega = new EntregaRecibida(
            texto,
            argumentos.RoutingKey ?? string.Empty,
            origen,
            argumentos.Redelivered,
            (long)argumentos.DeliveryTag,
            argumentos);

        Func<EntregaRecibida, Task>? manejador = _manejador;
        if (manejador is null)
        {
            await RechazarAsync(entrega, CancellationToken.None).ConfigureAwait(false);
            return;
        }

        await manejador(entrega).ConfigureAwait(false);

        // El manejador ya confirmó o rechazó; aquí solo se deja constancia del tipo recibido.
        if (!string.IsNullOrEmpty(tipo))
        {
            _registro("DEBUG", $"[{_configuracion.Codigo}] Entrega {argumentos.DeliveryTag} procesada ({tipo}).");
        }
    }

    /// <summary>
    /// Se cerró la conexión (por ejemplo, RabbitMQ se detuvo). No se reconecta a mano: el cliente tiene
    /// AutomaticRecoveryEnabled y reintenta cada NetworkRecoveryInterval (5 s) hasta que el broker vuelve;
    /// con TopologyRecoveryEnabled restaura el exchange, la cola, los enlaces, los canales y el consumidor.
    /// Mientras tanto la sede queda en modo autónomo.
    /// </summary>
    /// <remarks>
    /// Antes se hacía UN intento propio a los 3 s: si el broker tardaba más en volver (un reinicio de Docker
    /// tarda de 5 a 15 s) fallaba y la sede quedaba marcada como desconectada para siempre.
    /// </remarks>
    private void AlCerrarseLaConexion(object? remitente, ShutdownEventArgs argumentos)
    {
        if (_cerrando)
        {
            return;
        }

        _conectado = false;
        if (argumentos.Initiator == ShutdownInitiator.Application)
        {
            return;
        }

        _registro("ADVERTENCIA",
            $"[{_configuracion.Codigo}] La conexión con RabbitMQ se cerró ({argumentos.ReplyCode}: {argumentos.ReplyText}). " +
            "Modo autónomo: el cliente reintenta cada 5 s hasta que RabbitMQ vuelva.");
    }

    /// <summary>El cliente recuperó la conexión, la cola y el consumidor: la sede vuelve a comunicarse.</summary>
    private void AlRecuperarseLaConexion(object? remitente, EventArgs argumentos)
    {
        if (_cerrando)
        {
            return;
        }

        _conectado = true;
        _registro("INFO", $"[{_configuracion.Codigo}] Reconectado a RabbitMQ: cola y consumidor restaurados.");
    }

    private void AlFallarLaRecuperacion(object? remitente, ConnectionRecoveryErrorEventArgs argumentos)
    {
        if (_cerrando)
        {
            return;
        }

        _registro("DEBUG",
            $"[{_configuracion.Codigo}] RabbitMQ todavía no responde; se reintentará en 5 s ({ExplicarFallo(argumentos.Exception)}).");
    }

    private void CerrarCanalesSinCandado()
    {
        if (_canalConsumo is not null)
        {
            try
            {
                if (_canalConsumo.IsOpen)
                {
                    _canalConsumo.Close();
                }
            }
            catch (Exception ex)
            {
                _registro("ADVERTENCIA", $"[{_configuracion.Codigo}] Error al cerrar el canal de consumo: {ex.Message}");
            }

            _canalConsumo.Dispose();
            _canalConsumo = null;
        }

        if (_canalPublicacion is not null)
        {
            try
            {
                if (_canalPublicacion.IsOpen)
                {
                    _canalPublicacion.Close();
                }
            }
            catch (Exception ex)
            {
                _registro("ADVERTENCIA", $"[{_configuracion.Codigo}] Error al cerrar el canal de publicación: {ex.Message}");
            }

            _canalPublicacion.Dispose();
            _canalPublicacion = null;
        }
    }

    private static string LeerCabecera(IBasicProperties? propiedades, string clave)
    {
        if (propiedades?.Headers is null || !propiedades.Headers.TryGetValue(clave, out object? valor) || valor is null)
        {
            return string.Empty;
        }

        byte[]? bytes = valor as byte[];
        return bytes is not null ? Encoding.UTF8.GetString(bytes) : valor.ToString() ?? string.Empty;
    }

    private static string ExtraerIdMensaje(string json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return string.Empty;
        }

        const string marca = "\"idMensaje\"";
        int posicion = json.IndexOf(marca, StringComparison.OrdinalIgnoreCase);
        if (posicion < 0)
        {
            return string.Empty;
        }

        int inicio = json.IndexOf(':', posicion);
        int abre = json.IndexOf('"', inicio + 1);
        if (abre < 0)
        {
            return string.Empty;
        }

        int cierra = json.IndexOf('"', abre + 1);
        if (cierra < 0)
        {
            return string.Empty;
        }

        return json.Substring(abre + 1, cierra - abre - 1);
    }

    private static string TipoDesdeClave(string clave)
    {
        if (string.IsNullOrEmpty(clave))
        {
            return string.Empty;
        }

        return clave.StartsWith("difusion", StringComparison.OrdinalIgnoreCase) ? "difusion" : "sede";
    }
}
