using System;
using System.IO;
using ConviTEC.Estructuras;

namespace ConviTEC.Rutas;

/// <summary>
/// Grafo no dirigido y ponderado con matriz de adyacencia (requisito 8).
/// El peso de cada arista es el tiempo de traslado en minutos.
/// </summary>
public sealed class GrafoMatriz
{
    /// <summary>Marca de "no hay arista". Nunca se suma a un peso (Dijkstra lo verifica antes).</summary>
    public const int SIN_ARISTA = int.MaxValue;

    private readonly Ubicacion[] _ubicaciones;
    private readonly int[,] _matriz;

    /// <summary>Nombre → índice en O(log n) con el AVL de A.</summary>
    private readonly IIndice<int> _indicePorNombre = new ArbolAVL<int>();

    public GrafoMatriz(Ubicacion[] ubicaciones, ILista<Ruta> rutas)
    {
        if (ubicaciones is null)
        {
            throw new ArgumentNullException(nameof(ubicaciones));
        }
        if (rutas is null)
        {
            throw new ArgumentNullException(nameof(rutas));
        }

        _ubicaciones = new Ubicacion[ubicaciones.Length];
        for (int i = 0; i < ubicaciones.Length; i++)
        {
            _ubicaciones[i] = ubicaciones[i] ?? throw new ArgumentException("Hay una ubicación null.", nameof(ubicaciones));
            if (!_indicePorNombre.Insertar(_ubicaciones[i].Nombre, i))
            {
                throw new InvalidDataException($"La ubicación '{_ubicaciones[i].Nombre}' está repetida.");
            }
        }

        _matriz = new int[ubicaciones.Length, ubicaciones.Length];
        for (int fila = 0; fila < ubicaciones.Length; fila++)
        {
            for (int columna = 0; columna < ubicaciones.Length; columna++)
            {
                _matriz[fila, columna] = fila == columna ? 0 : SIN_ARISTA;
            }
        }

        for (int i = 0; i < rutas.Tamano; i++)
        {
            Ruta ruta = rutas.Obtener(i);
            int origen = IndiceDe(ruta.Origen);
            int destino = IndiceDe(ruta.Destino);
            if (origen < 0 || destino < 0)
            {
                throw new InvalidDataException($"La ruta {ruta.Id} usa una ubicación desconocida.");
            }

            // No dirigido: se llenan ambas posiciones.
            _matriz[origen, destino] = ruta.TiempoMin;
            _matriz[destino, origen] = ruta.TiempoMin;
        }
    }

    /// <summary>
    /// Construye el grafo tomando las ubicaciones en orden de primera aparición en el archivo.
    /// Ese orden define los índices y, por lo tanto, el desempate (DEC-28).
    /// </summary>
    public static GrafoMatriz DesdeRutas(ILista<Ruta> rutas)
    {
        if (rutas is null)
        {
            throw new ArgumentNullException(nameof(rutas));
        }

        var vistas = new ArbolAVL<int>();
        var orden = new ListaArreglo<Ubicacion>();
        for (int i = 0; i < rutas.Tamano; i++)
        {
            Ruta ruta = rutas.Obtener(i);
            AgregarSiNueva(ruta.Origen);
            AgregarSiNueva(ruta.Destino);
        }
        return new GrafoMatriz(orden.AArreglo(), rutas);

        void AgregarSiNueva(string nombre)
        {
            if (vistas.Insertar(nombre, orden.Tamano))
            {
                orden.Agregar(new Ubicacion(nombre));
            }
        }
    }

    public int NumVertices() => _ubicaciones.Length;

    /// <returns>El índice del vértice, o -1 si no existe.</returns>
    public int IndiceDe(string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return -1;
        }
        return _indicePorNombre.IntentarBuscar(nombre, out int indice) ? indice : -1;
    }

    public int Peso(int origen, int destino)
    {
        ValidarIndice(origen);
        ValidarIndice(destino);
        return _matriz[origen, destino];
    }

    public Ubicacion Ubicacion(int indice)
    {
        ValidarIndice(indice);
        return _ubicaciones[indice];
    }

    /// <summary>Nombres de los vértices en orden de índice.</summary>
    public string[] Nombres()
    {
        string[] nombres = new string[_ubicaciones.Length];
        for (int i = 0; i < nombres.Length; i++)
        {
            nombres[i] = _ubicaciones[i].Nombre;
        }
        return nombres;
    }

    private void ValidarIndice(int indice)
    {
        if (indice < 0 || indice >= _ubicaciones.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(indice), $"El vértice {indice} no existe en el grafo.");
        }
    }
}
