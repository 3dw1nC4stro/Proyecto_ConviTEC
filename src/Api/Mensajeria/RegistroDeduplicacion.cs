using System;
using ConviTEC.Estructuras;
using Persistencia;

namespace Api.Mensajeria;

/// <summary>
/// Recuerda los idMensaje ya aplicados para no procesar dos veces un mensaje que RabbitMQ reentrega.
/// </summary>
/// <remarks>
/// Usa dos estructuras propias:
/// - ArbolAVL: responde "¿ya lo procesé?" en O(log n).
/// - ListaEnlazada: conserva el orden de llegada para descartar primero los más antiguos
///   cuando se llega a la capacidad (eliminar la cabeza cuesta O(1)).
/// Se persiste en disco para que la protección siga después de reiniciar la sede (DEC-35).
/// </remarks>
public sealed class RegistroDeduplicacion
{
    public const int CapacidadPorDefecto = 4000;

    private readonly object _candado = new object();
    private readonly IRegistroProcesados? _persistencia;
    private readonly Action<string, string?>? _registro;
    private readonly int _capacidad;

    private ArbolAVL<string> _indice = new ArbolAVL<string>();
    private ListaEnlazada<string> _orden = new ListaEnlazada<string>();
    private bool _cargado;

    public RegistroDeduplicacion(IRegistroProcesados? persistencia, Action<string, string?>? registro = null, int capacidad = CapacidadPorDefecto)
    {
        _persistencia = persistencia;
        _registro = registro;
        _capacidad = capacidad < 16 ? 16 : capacidad;
    }

    /// <summary>Cantidad de identificadores recordados.</summary>
    public int Cantidad
    {
        get
        {
            lock (_candado)
            {
                return _orden.Tamano;
            }
        }
    }

    /// <summary>true si los identificadores se guardan en disco.</summary>
    public bool EsPersistente => _persistencia is not null;

    public void Cargar()
    {
        string[] leidos = LeerDeDisco();
        lock (_candado)
        {
            Reiniciar();
            AgregarLeidosSinCandado(leidos);
            _cargado = true;
        }
        Registrar("INFO", $"Deduplicación cargada con {leidos.Length} identificador(es) ya procesados.");
    }

    /// <summary>Indica si el identificador ya fue aplicado.</summary>
    public bool YaProcesado(string? idMensaje)
    {
        if (string.IsNullOrWhiteSpace(idMensaje))
        {
            return false;
        }

        lock (_candado)
        {
            AsegurarCargadoSinCandado();
            return _indice.Contiene(idMensaje!);
        }
    }

    /// <summary>Registra el identificador como procesado y lo persiste (fuera del candado).</summary>
    /// <returns>false si ya estaba registrado.</returns>
    public bool RegistrarProcesado(string? idMensaje)
    {
        if (string.IsNullOrWhiteSpace(idMensaje))
        {
            return true;
        }

        string[] copia;
        lock (_candado)
        {
            AsegurarCargadoSinCandado();
            if (!_indice.Insertar(idMensaje!, idMensaje!))
            {
                return false;
            }

            _orden.Agregar(idMensaje!);
            if (_orden.Tamano > _capacidad)
            {
                DescartarMasAntiguoSinCandado();
            }
            copia = _orden.AArreglo();
        }

        Persistir(copia);
        return true;
    }

    /// <summary>Identificadores en orden de llegada (el más antiguo primero).</summary>
    public string[] ObtenerIds()
    {
        lock (_candado)
        {
            AsegurarCargadoSinCandado();
            return _orden.AArreglo();
        }
    }

    /// <summary>Deja solo los <paramref name="conservar"/> identificadores más recientes.</summary>
    /// <returns>Cuántos se descartaron.</returns>
    public int Depurar(int conservar)
    {
        if (conservar < 0)
        {
            conservar = 0;
        }

        int eliminados = 0;
        string[] copia;
        lock (_candado)
        {
            AsegurarCargadoSinCandado();
            while (_orden.Tamano > conservar)
            {
                DescartarMasAntiguoSinCandado();
                eliminados++;
            }
            copia = _orden.AArreglo();
        }

        if (eliminados > 0)
        {
            Persistir(copia);
            Registrar("INFO", $"Depuración: se descartaron {eliminados} id(s); quedan {conservar}.");
        }
        return eliminados;
    }

    /// <summary>Vacía por completo el registro (reinicio limpio).</summary>
    public void Limpiar()
    {
        lock (_candado)
        {
            Reiniciar();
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

        // Si nadie llamó a Cargar(), se lee ahora mismo (una sola vez).
        _cargado = true;
        AgregarLeidosSinCandado(LeerDeDisco());
    }

    private void AgregarLeidosSinCandado(string[] leidos)
    {
        // Si el archivo trae más que la capacidad, se conservan los más recientes (los del final).
        int desde = leidos.Length > _capacidad ? leidos.Length - _capacidad : 0;
        for (int i = desde; i < leidos.Length; i++)
        {
            string id = leidos[i];
            if (!string.IsNullOrWhiteSpace(id) && _indice.Insertar(id, id))
            {
                _orden.Agregar(id);
            }
        }
    }

    private void DescartarMasAntiguoSinCandado()
    {
        string masAntiguo = _orden.Obtener(0); // La cabeza: O(1).
        _orden.Eliminar(masAntiguo);           // Lo encuentra en la cabeza: O(1).
        _indice.Eliminar(masAntiguo);
    }

    private void Reiniciar()
    {
        _indice = new ArbolAVL<string>();
        _orden = new ListaEnlazada<string>();
    }

    private string[] LeerDeDisco()
    {
        if (_persistencia is null)
        {
            return Array.Empty<string>();
        }

        try
        {
            return _persistencia.CargarMensajesProcesados();
        }
        catch (ErrorPersistenciaException ex)
        {
            Registrar("ADVERTENCIA", "No se pudo leer la lista de mensajes procesados: " + ex.Message);
            return Array.Empty<string>();
        }
    }

    private void Persistir(string[] ids)
    {
        if (_persistencia is null)
        {
            return;
        }

        try
        {
            _persistencia.GuardarMensajesProcesados(ids);
        }
        catch (ErrorPersistenciaException ex)
        {
            // El mensaje ya se aplicó; solo queda el riesgo de repetirlo si la sede se reinicia
            // antes de volver a guardar y el broker lo reentrega.
            Registrar("ADVERTENCIA", "No se pudo guardar la deduplicación en disco: " + ex.Message);
        }
    }

    private void Registrar(string nivel, string mensaje)
    {
        _registro?.Invoke(nivel, mensaje);
    }
}
