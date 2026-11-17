using System;
using Persistencia;

namespace Api.Mensajeria;
public sealed class RegistroDeduplicacion
{
    public const int CapacidadPorDefecto = 4000;
    private readonly object _candado = new object();
    private readonly IRegistroProcesados? _persistencia;
    private readonly Action<string, string?>? _registro;
    private readonly int _capacidad;

    private string[] _ids;
    private int _cantidad;
    private bool _cargado;

    public RegistroDeduplicacion(IRegistroProcesados? persistencia, Action<string, string?>? registro = null, int capacidad = CapacidadPorDefecto)
    {
        if (capacidad < 16)
        {
            capacidad = 16;
        }

        _persistencia = persistencia;
        _registro = registro;
        _capacidad = capacidad;
        _ids = new string[capacidad];
        _cantidad = 0;
    }

    /// Cantidad de identificadores recordados
    public int Cantidad
    {
        get
        {
            lock (_candado)
            {
                return _cantidad;
            }
        }
    }

    public void Cargar()
    {
        string[] leidos = Array.Empty<string>();

        if (_persistencia is not null)
        {
            try
            {
                leidos = _persistencia.CargarMensajesProcesados();
            }
            catch (ErrorPersistenciaException ex)
            {
                Registrar("ADVERTENCIA", "No se pudo leer la lista de mensajes procesados: " + ex.Message);
                leidos = Array.Empty<string>();
            }
        }

        lock (_candado)
        {
            int desde = leidos.Length > _capacidad ? leidos.Length - _capacidad : 0;
            int n = leidos.Length - desde;
            _ids = new string[_capacidad];
            for (int i = 0; i < n; i++)
            {
                _ids[i] = leidos[desde + i];
            }

            _cantidad = n;
            _cargado = true;
        }

        Registrar("INFO", $"Deduplicación cargada con {leidos.Length} identificador(es) ya procesados.");
    }

    ///Indica si el identificador ya fue aplicado
    public bool YaProcesado(string? idMensaje)
    {
        if (string.IsNullOrWhiteSpace(idMensaje))
        {
            return false;
        }

        lock (_candado)
        {
            AsegurarCargadoSinCandado();
            return IndiceDe(idMensaje!) >= 0;
        }
    }

    /// Registra el identificador como procesado y lo persiste (fuera del candado).
    /// Devuelve false si ya estaba registrado.
    public bool RegistrarProcesado(string? idMensaje)
    {
        if (string.IsNullOrWhiteSpace(idMensaje))
        {
            return true;
        }

        string[]? copia = null;

        lock (_candado)
        {
            AsegurarCargadoSinCandado();

            if (IndiceDe(idMensaje!) >= 0)
            {
                return false;
            }

            if (_cantidad == _capacidad)
            {
                // Se descarta el más antiguo: los arreglos no tienen Remove, se desplaza una posición.
                for (int i = 1; i < _cantidad; i++)
                {
                    _ids[i - 1] = _ids[i];
                }

                _cantidad--;
            }

            _ids[_cantidad] = idMensaje!;
            _cantidad++;
            copia = CopiarSinCandado();
        }

        Persistir(copia);
        return true;
    }
    public string[] ObtenerIds()
    {
        lock (_candado)
        {
            AsegurarCargadoSinCandado();
            return CopiarSinCandado();
        }
    }

    /// Depura la lista dejando solo los últimos 
    public int Depurar(int conservar)
    {
        if (conservar < 0)
        {
            conservar = 0;
        }

        int eliminados;
        string[]? copia = null;

        lock (_candado)
        {
            AsegurarCargadoSinCandado();

            if (_cantidad <= conservar)
            {
                return 0;
            }

            eliminados = _cantidad - conservar;
            for (int i = 0; i < conservar; i++)
            {
                _ids[i] = _ids[eliminados + i];
            }

            for (int i = conservar; i < _cantidad; i++)
            {
                _ids[i] = string.Empty;
            }

            _cantidad = conservar;
            copia = CopiarSinCandado();
        }

        Persistir(copia);
        Registrar("INFO", $"Depuración: se descartaron {eliminados} id(s); quedan {conservar}.");
        return eliminados;
    }

    /// Vacía por completo el registro (reinicio limpio)
    public void Limpiar()
    {
        lock (_candado)
        {
            _ids = new string[_capacidad];
            _cantidad = 0;
            _cargado = true;
        }

        Persistir(Array.Empty<string>());
    }

    private void AsegurarCargadoSinCandado()
    {
        if (_cargado)
        {
            return;
        }

        // si nadie llamó a Cargar(), se lee ahora mismo (una sola vez).
        _cargado = true;
        if (_persistencia is null)
        {
            return;
        }

        try
        {
            string[] leidos = _persistencia.CargarMensajesProcesados();
            int desde = leidos.Length > _capacidad ? leidos.Length - _capacidad : 0;
            for (int i = desde; i < leidos.Length; i++)
            {
                _ids[_cantidad] = leidos[i];
                _cantidad++;
            }
        }
        catch (ErrorPersistenciaException ex)
        {
            _registro?.Invoke("ADVERTENCIA", "No se pudo leer la lista de mensajes procesados: " + ex.Message);
        }
    }

    private int IndiceDe(string idMensaje)
    {
        for (int i = 0; i < _cantidad; i++)
        {
            if (string.Equals(_ids[i], idMensaje, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private string[] CopiarSinCandado()
    {
        string[] copia = new string[_cantidad];
        Array.Copy(_ids, copia, _cantidad);
        return copia;
    }

    private void Persistir(string[]? ids)
    {
        if (_persistencia is null || ids is null)
        {
            return;
        }

        try
        {
            _persistencia.GuardarMensajesProcesados(ids);
        }
        catch (ErrorPersistenciaException ex)
        {
            // No se pierde la operación: el mensaje ya se aplicó; solo queda el riesgo de repetirlo
            // si el broker lo reentrega y la sede se reinicia antes de que vuelva a guardarse.
            Registrar("ADVERTENCIA", "No se pudo guardar la deduplicación en disco: " + ex.Message);
        }
    }

    private void Registrar(string nivel, string mensaje)
    {
        _registro?.Invoke(nivel, mensaje);
    }
}
