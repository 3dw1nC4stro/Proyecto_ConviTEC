using System;

namespace Api.Mensajeria;
public delegate bool ManejadorMensaje(Mensaje mensaje, ContextoMensaje contexto);
public sealed class ContextoMensaje
{
    public ContextoMensaje(string sedeDestino, string tipoConcreto, bool reentregado, DateTime recibidoUtc)
    {
        SedeDestino = sedeDestino ?? string.Empty;
        TipoConcreto = tipoConcreto ?? string.Empty;
        Reentregado = reentregado;
        RecibidoUtc = recibidoUtc;
    }
    public string SedeDestino { get; }
    public string TipoConcreto { get; }
    public bool Reentregado { get; }
    public DateTime RecibidoUtc { get; }
}

public sealed class RegistroManejadores
{
    public const int CantidadTipos = 9;
    private readonly object _candado = new object();
    private readonly ManejadorMensaje?[] _manejadores;
    private readonly string[] _descripciones;

    public RegistroManejadores()
    {
        _manejadores = new ManejadorMensaje?[CantidadTipos];
        _descripciones = new string[CantidadTipos];

        for (int i = 0; i < CantidadTipos; i++)
        {
            _descripciones[i] = NombreDeTipo((TipoMensaje)i);
        }
    }

    ///Asocia el tipo de mensaje con su manejador. Reemplaza el anterior si ya existía
    public void Registrar(TipoMensaje tipo, string descripcion, ManejadorMensaje manejador)
    {
        if (manejador is null)
        {
            throw new ArgumentNullException(nameof(manejador));
        }

        int indice = (int)tipo;
        if (indice < 0 || indice >= CantidadTipos)
        {
            throw new ArgumentOutOfRangeException(nameof(tipo),
                $"El tipo '{tipo}' ({indice}) no está contemplado en RegistroManejadores.CantidadTipos ({CantidadTipos}).");
        }

        lock (_candado)
        {
            _manejadores[indice] = manejador;
            _descripciones[indice] = string.IsNullOrWhiteSpace(descripcion) ? NombreDeTipo(tipo) : descripcion!;
        }
    }

    //Devuelve el manejador registrado o null si ese tipo no se atiende en esta sede
    public ManejadorMensaje? Obtener(TipoMensaje tipo)
    {
        int indice = (int)tipo;
        if (indice < 0 || indice >= CantidadTipos)
        {
            return null;
        }

        lock (_candado)
        {
            return _manejadores[indice];
        }
    }

    public string Describir(TipoMensaje tipo)
    {
        int indice = (int)tipo;
        if (indice < 0 || indice >= CantidadTipos)
        {
            return tipo.ToString();
        }

        lock (_candado)
        {
            return _descripciones[indice];
        }
    }

    public TipoMensaje[] TiposAtendidos()
    {
        int cantidad = 0;

        lock (_candado)
        {
            for (int i = 0; i < CantidadTipos; i++)
            {
                if (_manejadores[i] is not null)
                {
                    cantidad++;
                }
            }

            TipoMensaje[] tipos = new TipoMensaje[cantidad];
            int destino = 0;
            for (int i = 0; i < CantidadTipos; i++)
            {
                if (_manejadores[i] is not null)
                {
                    tipos[destino] = (TipoMensaje)i;
                    destino++;
                }
            }

            return tipos;
        }
    }

    //Nombres de los tipos atendidos (para el endpoint de estado)
    public string[] DescribirAtendidos()
    {
        TipoMensaje[] tipos = TiposAtendidos();
        string[] texto = new string[tipos.Length];
        for (int i = 0; i < tipos.Length; i++)
        {
            texto[i] = Describir(tipos[i]);
        }

        return texto;
    }

    private static string NombreDeTipo(TipoMensaje tipo)
    {
        switch (tipo)
        {
            case TipoMensaje.SOLICITUD_RESERVA: return "SOLICITUD_RESERVA (otra sede pide reservar unidades)";
            case TipoMensaje.RESPUESTA_RESERVA: return "RESPUESTA_RESERVA (respuesta a nuestra solicitud)";
            case TipoMensaje.CONFIRMACION_PEDIDO: return "CONFIRMACION_PEDIDO (pedido completo reservado)";
            case TipoMensaje.LIBERACION_RESERVA: return "LIBERACION_RESERVA (liberar unidades reservadas)";
            case TipoMensaje.ACTUALIZACION_INVENTARIO: return "ACTUALIZACION_INVENTARIO (existencia difundida)";
            case TipoMensaje.NUEVO_PRODUCTO: return "NUEVO_PRODUCTO (producto nuevo en el catálogo)";
            case TipoMensaje.SOLICITUD_SINCRONIZACION: return "SOLICITUD_SINCRONIZACION (otra sede pide catálogo y existencias)";
            case TipoMensaje.RESPUESTA_SINCRONIZACION: return "RESPUESTA_SINCRONIZACION (catálogo y existencias recibidos)";
            case TipoMensaje.ACUSE_CONFIRMACION: return "ACUSE_CONFIRMACION (qué reservas se descontaron y cuáles no)";
            default: return tipo.ToString();
        }
    }
}
