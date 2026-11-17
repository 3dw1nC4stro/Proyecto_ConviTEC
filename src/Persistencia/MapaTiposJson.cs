using System;
using Nucleo;

namespace Persistencia;
public sealed class MapaTiposJson : IMapaTiposJson
{
    private readonly object _candado = new object();
    private string[] _nombres;
    private Type[] _tipos;
    private int _cantidad;

    public MapaTiposJson(params string[] nombresReservados)
    {
        _nombres = new string[8];
        _tipos = new Type[8];
        _cantidad = 0;

        if (nombresReservados is not null)
        {
            for (int i = 0; i < nombresReservados.Length; i++)
            {
                ReservarNombre(nombresReservados[i]);
            }
        }
    }
    public string[] NombresTipos
    {
        get
        {
            lock (_candado)
            {
                string[] copia = new string[_cantidad];
                Array.Copy(_nombres, copia, _cantidad);
                return copia;
            }
        }
    }
    public void Fijar(string nombreTipo, Type tipo)
    {
        if (string.IsNullOrWhiteSpace(nombreTipo))
        {
            throw new ArgumentException("El nombre de tipo no puede estar vacío.", nameof(nombreTipo));
        }

        if (tipo is null)
        {
            throw new ArgumentNullException(nameof(tipo));
        }

        lock (_candado)
        {
            int indice = BuscarIndice(nombreTipo);
            if (indice >= 0)
            {
                _tipos[indice] = tipo;
                return;
            }

            if (_cantidad == _nombres.Length)
            {
                Crecer();
            }

            _nombres[_cantidad] = nombreTipo;
            _tipos[_cantidad] = tipo;
            _cantidad++;
        }
    }
    public void Fijar(Type tipo)
    {
        if (tipo is null)
        {
            throw new ArgumentNullException(nameof(tipo));
        }

        Fijar(tipo.Name, tipo);
    }
    public void FijarVarios(params Type[] tipos)
    {
        if (tipos is null)
        {
            return;
        }

        for (int i = 0; i < tipos.Length; i++)
        {
            Fijar(tipos[i]);
        }
    }
    public void ReservarNombre(string nombreTipo)
    {
        if (string.IsNullOrWhiteSpace(nombreTipo))
        {
            return;
        }

        lock (_candado)
        {
            if (BuscarIndice(nombreTipo) >= 0)
            {
                return;
            }

            if (_cantidad == _nombres.Length)
            {
                Crecer();
            }

            _nombres[_cantidad] = nombreTipo;
            _tipos[_cantidad] = null!;
            _cantidad++;
        }
    }

    public bool Contiene(string nombreTipo)
    {
        if (string.IsNullOrWhiteSpace(nombreTipo))
        {
            return false;
        }

        lock (_candado)
        {
            int indice = BuscarIndice(nombreTipo);
            return indice >= 0 && _tipos[indice] is not null;
        }
    }

    public Type Resolver(string nombreTipo)
    {
        if (string.IsNullOrWhiteSpace(nombreTipo))
        {
            throw new TypeLoadException("Se recibió un nombre de tipo vacío en el JSON.");
        }

        lock (_candado)
        {
            int indice = BuscarIndice(nombreTipo);
            if (indice >= 0 && _tipos[indice] is not null)
            {
                return _tipos[indice];
            }
        }

        throw new TypeLoadException(
            $"Tipo desconocido '{nombreTipo}'. Regístrelo con mapa.Fijar(\"{nombreTipo}\", typeof(SuClase)).");
    }
    public string NombreDe(Type tipo)
    {
        if (tipo is null)
        {
            throw new ArgumentNullException(nameof(tipo));
        }

        lock (_candado)
        {
            for (int i = 0; i < _cantidad; i++)
            {
                if (_tipos[i] == tipo)
                {
                    return _nombres[i];
                }
            }
        }

        return tipo.Name;
    }
    private int BuscarIndice(string nombreTipo)
    {
        for (int i = 0; i < _cantidad; i++)
        {
            if (string.Equals(_nombres[i], nombreTipo, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private void Crecer()
    {
        int nuevoTamano = _nombres.Length * 2;
        string[] nombresAmpliados = new string[nuevoTamano];
        Type[] tiposAmpliados = new Type[nuevoTamano];
        Array.Copy(_nombres, nombresAmpliados, _cantidad);
        Array.Copy(_tipos, tiposAmpliados, _cantidad);
        _nombres = nombresAmpliados;
        _tipos = tiposAmpliados;
    }
}
