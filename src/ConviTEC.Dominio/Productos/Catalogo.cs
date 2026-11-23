using System;
using ConviTEC.Estructuras;

namespace ConviTEC.Dominio;

/// <summary>
/// Catálogo de productos de la sede, indexado por código en un árbol AVL (requisito 7, DEC-17).
/// Contiene TODOS los productos de ConviTEC, tengan o no existencias en esta sede.
/// Se pueden registrar productos nuevos durante la ejecución (DEC-16).
/// </summary>
public sealed class Catalogo
{
    private readonly IIndice<Producto> _indice = new ArbolAVL<Producto>();

    public int Tamano => _indice.Tamano;

    /// <returns>false si ya existe un producto con ese código (no lo reemplaza).</returns>
    public bool Agregar(Producto producto)
    {
        if (producto is null)
        {
            throw new ArgumentNullException(nameof(producto));
        }
        return _indice.Insertar(producto.Codigo, producto);
    }

    /// <summary>Busca en O(log n).</summary>
    /// <returns>El producto, o null si no existe o el código es vacío.</returns>
    public Producto? Buscar(string codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }
        return _indice.IntentarBuscar(codigo, out var producto) ? producto : null;
    }

    public bool Contiene(string codigo) => Buscar(codigo) is not null;

    /// <summary>Productos ordenados por código.</summary>
    public ILista<Producto> Listar() => _indice.EnOrden();

    /// <summary>
    /// Genera el siguiente código libre para un producto creado en esta sede: "{SEDE}-P{4 dígitos}".
    /// El prefijo de sede evita que dos sedes creen el mismo código al mismo tiempo (DEC-16).
    /// </summary>
    /// <example>Si existen SJO-P0001 y SJO-P0002, devuelve SJO-P0003.</example>
    public string GenerarCodigo(string codigoSede)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de sede es obligatorio.", nameof(codigoSede));
        }

        string prefijo = codigoSede.Trim().ToUpperInvariant() + "-P";
        int maximo = 0;
        Listar().Recorrer(producto =>
        {
            if (producto.Codigo.StartsWith(prefijo, StringComparison.Ordinal)
                && int.TryParse(producto.Codigo.Substring(prefijo.Length), out int numero)
                && numero > maximo)
            {
                maximo = numero;
            }
        });
        return prefijo + (maximo + 1).ToString("D4");
    }
}
