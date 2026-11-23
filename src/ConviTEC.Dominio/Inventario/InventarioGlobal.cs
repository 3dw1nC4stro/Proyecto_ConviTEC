using System;
using ConviTEC.Estructuras;

namespace ConviTEC.Dominio;

/// <summary>Disponible de un producto en UNA sede, según la última actualización recibida.</summary>
public sealed class ExistenciaSede
{
    internal ExistenciaSede(string codigoSede, int cantidad, long version)
    {
        CodigoSede = codigoSede;
        Cantidad = cantidad;
        Version = version;
    }

    public string CodigoSede { get; }

    public int Cantidad { get; internal set; }

    public long Version { get; internal set; }
}

/// <summary>Disponible de un producto en todas las sedes que lo tienen.</summary>
public sealed class ExistenciaGlobal
{
    // Con 4 sedes, una lista es suficiente: buscar una sede cuesta como máximo 4 comparaciones.
    private readonly ILista<ExistenciaSede> _porSede = new ListaArreglo<ExistenciaSede>();

    internal ExistenciaGlobal(string codigoProducto)
    {
        CodigoProducto = codigoProducto;
    }

    public string CodigoProducto { get; }

    /// <summary>Copia de la lista: quien la reciba no puede alterar el inventario global.</summary>
    public ILista<ExistenciaSede> PorSede
    {
        get
        {
            var copia = new ListaArreglo<ExistenciaSede>();
            _porSede.Recorrer(copia.Agregar);
            return copia;
        }
    }

    /// <summary>Suma del disponible en todas las sedes.</summary>
    public int Total()
    {
        int total = 0;
        _porSede.Recorrer(e => total += e.Cantidad);
        return total;
    }

    internal ExistenciaSede? BuscarSede(string codigoSede)
    {
        for (int i = 0; i < _porSede.Tamano; i++)
        {
            ExistenciaSede existencia = _porSede.Obtener(i);
            if (existencia.CodigoSede == codigoSede)
            {
                return existencia;
            }
        }
        return null;
    }

    internal void AgregarSede(ExistenciaSede existencia) => _porSede.Agregar(existencia);
}

/// <summary>
/// Copia local del inventario de TODAS las sedes (incluida la propia).
/// Se mantiene con los mensajes ActualizacionInventario y RespuestaSincronizacion.
/// </summary>
/// <remarks>
/// Regla de versiones (DEC-19): cada (sede, producto) tiene una versión que solo la sede dueña incrementa.
/// Si llega una versión menor o igual a la guardada, es un mensaje viejo o desordenado y se ignora.
/// Las cantidades son el DISPONIBLE (cantidad − reservada), que es lo que importa para asignar pedidos.
/// </remarks>
public sealed class InventarioGlobal
{
    private readonly IIndice<ExistenciaGlobal> _indice = new ArbolAVL<ExistenciaGlobal>();

    /// <returns>true si se aplicó; false si se ignoró por tener una versión vieja.</returns>
    public bool ActualizarExistencia(string sede, string codigo, int cantidad, long version)
    {
        if (string.IsNullOrWhiteSpace(sede))
        {
            throw new ArgumentException("La sede es obligatoria.", nameof(sede));
        }
        if (string.IsNullOrWhiteSpace(codigo))
        {
            throw new ArgumentException("El código de producto es obligatorio.", nameof(codigo));
        }
        if (cantidad < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad no puede ser negativa.");
        }

        if (!_indice.IntentarBuscar(codigo, out var global))
        {
            global = new ExistenciaGlobal(codigo);
            _indice.Insertar(codigo, global);
        }

        ExistenciaSede? existencia = global.BuscarSede(sede);
        if (existencia is null)
        {
            global.AgregarSede(new ExistenciaSede(sede, cantidad, version));
            return true;
        }

        if (version <= existencia.Version)
        {
            return false; // Actualización vieja: se ignora.
        }

        existencia.Cantidad = cantidad;
        existencia.Version = version;
        return true;
    }

    /// <returns>El detalle por sede, o null si ninguna sede ha reportado ese producto.</returns>
    public ExistenciaGlobal? ConsultarDisponibilidad(string codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }
        return _indice.IntentarBuscar(codigo, out var global) ? global : null;
    }

    /// <summary>
    /// Sedes con disponible mayor que 0 para el producto, en orden de llegada.
    /// AsignadorSedes las ordena después (local primero, luego mayor stock: DEC-06).
    /// </summary>
    public ILista<ExistenciaSede> SedesConStock(string codigo)
    {
        var resultado = new ListaArreglo<ExistenciaSede>();
        ConsultarDisponibilidad(codigo)?.PorSede.Recorrer(existencia =>
        {
            if (existencia.Cantidad > 0)
            {
                resultado.Agregar(existencia);
            }
        });
        return resultado;
    }

    /// <summary>
    /// Aplica el inventario COMPLETO de una sede (respuesta a una sincronización).
    /// Los productos de esa sede que no vienen en los datos quedan en 0 (SUP-03).
    /// </summary>
    public void ReemplazarDeSede(string sede, ILista<ExistenciaDto> datos)
    {
        if (string.IsNullOrWhiteSpace(sede))
        {
            throw new ArgumentException("La sede es obligatoria.", nameof(sede));
        }
        if (datos is null)
        {
            throw new ArgumentNullException(nameof(datos));
        }

        // Índice temporal de los códigos que sí vienen, para consultar en O(log n).
        var codigosRecibidos = new ArbolAVL<ExistenciaDto>();
        datos.Recorrer(dato =>
        {
            if (dato is null)
            {
                throw new ArgumentException("Los datos de sincronización contienen un elemento null.", nameof(datos));
            }
            codigosRecibidos.Insertar(dato.Codigo, dato);
        });

        // 1) Lo que la sede tenía y ya no reporta queda en 0.
        _indice.EnOrden().Recorrer(global =>
        {
            ExistenciaSede? existencia = global.BuscarSede(sede);
            if (existencia is not null && !codigosRecibidos.Contiene(global.CodigoProducto))
            {
                existencia.Cantidad = 0;
            }
        });

        // 2) Lo que sí viene se aplica con la regla de versiones.
        datos.Recorrer(dato => ActualizarExistencia(sede, dato.Codigo, dato.Cantidad, dato.Version));
    }

    /// <summary>Todo el inventario global ordenado por código (vista "Catálogo global").</summary>
    public ILista<ExistenciaGlobal> Listar() => _indice.EnOrden();
}
