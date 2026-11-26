using System;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;

namespace Api.Servicios;
public sealed class ResultadoAsignacion
{
    internal ResultadoAsignacion(int cantidadSolicitada, ILista<DetallePedido> detalles, int faltante, string motivo)
    {
        CantidadSolicitada = cantidadSolicitada;
        Detalles = detalles;
        Faltante = faltante;
        Motivo = motivo ?? string.Empty;

        int asignada = 0;
        for (int i = 0; i < detalles.Tamano; i++)
        {
            asignada += detalles.Obtener(i).Cantidad;
        }
        CantidadAsignada = asignada;
    }
    public int CantidadSolicitada { get; }
    public ILista<DetallePedido> Detalles { get; }
    public int CantidadAsignada { get; }
    public int Faltante { get; }
    public string Motivo { get; }
    public bool Completa => Faltante == 0;
    public bool SinAsignar => Detalles.EstaVacia;
    public string[] SedesParticipantes()
    {
        var sedes = new ListaArreglo<string>();
        for (int i = 0; i < Detalles.Tamano; i++)
        {
            string sede = Detalles.Obtener(i).SedeProveedora;
            if (!sedes.Contiene(sede))
            {
                sedes.Agregar(sede);
            }
        }
        return sedes.AArreglo();
    }

    public override string ToString() =>
        Completa
            ? $"Asignación completa: {CantidadAsignada} u. en {Detalles.Tamano} línea(s)."
            : $"Asignación incompleta: {CantidadAsignada} de {CantidadSolicitada} u. ({Motivo})";
}

public sealed class CompromisoAsignacion
{
    private string[] _codigos = Array.Empty<string>();
    private string[] _sedes = Array.Empty<string>();
    private int[] _cantidades = Array.Empty<int>();
    private int _cantidad;
    public int Cantidad => _cantidad;
    public void Sumar(string codigoProducto, string sede, int cantidad)
    {
        if (string.IsNullOrWhiteSpace(codigoProducto))
        {
            throw new ArgumentException("El código del producto es obligatorio.", nameof(codigoProducto));
        }
        if (string.IsNullOrWhiteSpace(sede))
        {
            throw new ArgumentException("La sede es obligatoria.", nameof(sede));
        }
        if (cantidad <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad comprometida debe ser mayor que 0.");
        }

        string codigo = codigoProducto.Trim();
        string codigoSede = sede.Trim().ToUpperInvariant();
        for (int i = 0; i < _cantidad; i++)
        {
            if (string.Equals(_codigos[i], codigo, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_sedes[i], codigoSede, StringComparison.Ordinal))
            {
                _cantidades[i] += cantidad;
                return;
            }
        }

        AsegurarCapacidad(1);
        _codigos[_cantidad] = codigo;
        _sedes[_cantidad] = codigoSede;
        _cantidades[_cantidad] = cantidad;
        _cantidad++;
    }
    public int De(string codigoProducto, string sede)
    {
        if (string.IsNullOrWhiteSpace(codigoProducto) || string.IsNullOrWhiteSpace(sede))
        {
            return 0;
        }

        for (int i = 0; i < _cantidad; i++)
        {
            if (string.Equals(_codigos[i], codigoProducto.Trim(), StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_sedes[i], sede.Trim().ToUpperInvariant(), StringComparison.Ordinal))
            {
                return _cantidades[i];
            }
        }
        return 0;
    }
    public int Total(string codigoProducto)
    {
        if (string.IsNullOrWhiteSpace(codigoProducto))
        {
            return 0;
        }

        int total = 0;
        for (int i = 0; i < _cantidad; i++)
        {
            if (string.Equals(_codigos[i], codigoProducto.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                total += _cantidades[i];
            }
        }
        return total;
    }
    public void Reiniciar()
    {
        _codigos = Array.Empty<string>();
        _sedes = Array.Empty<string>();
        _cantidades = Array.Empty<int>();
        _cantidad = 0;
    }

    private void AsegurarCapacidad(int adicional)
    {
        if (_cantidad + adicional <= _codigos.Length)
        {
            return;
        }

        int nuevo = _codigos.Length == 0 ? 4 : _codigos.Length * 2;
        while (nuevo < _cantidad + adicional)
        {
            nuevo *= 2;
        }

        string[] codigos = new string[nuevo];
        string[] sedes = new string[nuevo];
        int[] cantidades = new int[nuevo];
        Array.Copy(_codigos, codigos, _cantidad);
        Array.Copy(_sedes, sedes, _cantidad);
        Array.Copy(_cantidades, cantidades, _cantidad);
        _codigos = codigos;
        _sedes = sedes;
        _cantidades = cantidades;
    }
}
/// </remarks>
public sealed class AsignadorSedes
{
    private readonly string _codigoSede;
    private readonly Func<string, ILista<ExistenciaSede>> _existenciasPorSede;
    private readonly Func<string, Producto?> _buscarProducto;
    private readonly Func<string, int>? _disponibleLocal;
    public AsignadorSedes(
        string codigoSede,
        Func<string, ILista<ExistenciaSede>> existenciasPorSede,
        Func<string, Producto?> buscarProducto,
        Func<string, int>? disponibleLocal = null)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de sede es obligatorio.", nameof(codigoSede));
        }

        _codigoSede = codigoSede.Trim().ToUpperInvariant();
        _existenciasPorSede = existenciasPorSede ?? throw new ArgumentNullException(nameof(existenciasPorSede));
        _buscarProducto = buscarProducto ?? throw new ArgumentNullException(nameof(buscarProducto));
        _disponibleLocal = disponibleLocal;
    }

    public string CodigoSede => _codigoSede;
    public ResultadoAsignacion Asignar(string codigoProducto, int cantidad)
    {
        return Asignar(codigoProducto, cantidad, null, null);
    }
    public ResultadoAsignacion Asignar(string codigoProducto, int cantidad, CompromisoAsignacion? compromiso, string[]? sedesExcluidas)
    {
        if (string.IsNullOrWhiteSpace(codigoProducto))
        {
            throw new ArgumentException("El código del producto es obligatorio.", nameof(codigoProducto));
        }
        if (cantidad <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad pedida debe ser mayor que 0.");
        }

        string codigo = codigoProducto.Trim();
        var detalles = new ListaArreglo<DetallePedido>();

        Producto? producto = _buscarProducto(codigo);
        if (producto is null)
        {
            return new ResultadoAsignacion(cantidad, detalles, cantidad,
                $"El producto '{codigo}' no existe en el catálogo global.");
        }

        ILista<ExistenciaSede> existencias = _existenciasPorSede(codigo);
        Candidato[] ordenadas = OrdenarPorPrioridad(existencias, codigo, compromiso, sedesExcluidas);
        if (ordenadas.Length == 0)
        {
            return new ResultadoAsignacion(cantidad, detalles, cantidad,
                $"Ninguna sede reporta disponible de '{codigo}': se piden {cantidad} y hay 0.");
        }

        int pendiente = cantidad;
        for (int i = 0; i < ordenadas.Length && pendiente > 0; i++)
        {
            Candidato candidato = ordenadas[i];
            if (candidato.Cantidad <= 0)
            {
                continue; // Una sede sin disponible no aporta y no debe generar una línea vacía.
            }

            int tomar = candidato.Cantidad < pendiente ? candidato.Cantidad : pendiente;
            detalles.Agregar(new DetallePedido(producto, tomar, candidato.CodigoSede));
            pendiente -= tomar;
        }

        string motivo = pendiente == 0
            ? string.Empty
            : $"Disponible insuficiente de '{codigo}': se piden {cantidad} y solo hay {cantidad - pendiente}.";

        return new ResultadoAsignacion(cantidad, detalles, pendiente, motivo);
    }
    public int DisponibleTotal(string codigoProducto)
    {
        if (string.IsNullOrWhiteSpace(codigoProducto))
        {
            return 0;
        }

        ILista<ExistenciaSede> existencias = _existenciasPorSede(codigoProducto.Trim());
        if (existencias is null)
        {
            return 0;
        }

        int total = 0;
        for (int i = 0; i < existencias.Tamano; i++)
        {
            int disponible = existencias.Obtener(i).Cantidad;
            if (disponible > 0)
            {
                total += disponible;
            }
        }
        return total;
    }

    private Candidato[] OrdenarPorPrioridad(ILista<ExistenciaSede>? existencias, string codigo,
                                            CompromisoAsignacion? compromiso, string[]? sedesExcluidas)
    {
        int cantidad = existencias is null ? 0 : existencias.Tamano;
        Candidato[] ordenadas = new Candidato[cantidad];
        int usados = 0;

        for (int i = 0; i < cantidad; i++)
        {
            ExistenciaSede existencia = existencias!.Obtener(i);
            if (existencia is null || string.IsNullOrWhiteSpace(existencia.CodigoSede))
            {
                continue;
            }

            string sede = existencia.CodigoSede.Trim().ToUpperInvariant();
            int disponible = existencia.Cantidad;

            // El global puede venir atrasado: para la sede propia manda el inventario local.
            if (EsLocal(sede) && _disponibleLocal is not null)
            {
                int real = _disponibleLocal(codigo);
                disponible = real < 0 ? 0 : real;
            }

            if (compromiso is not null)
            {
                disponible -= compromiso.De(codigo, sede);
            }
            if (EstaExcluida(sede, sedesExcluidas))
            {
                disponible = 0;
            }

            ordenadas[usados] = new Candidato(sede, disponible <= 0 ? 0 : disponible);
            usados++;
        }
        if (_disponibleLocal is not null && !EstaExcluida(_codigoSede, sedesExcluidas) && !Contiene(ordenadas, usados))
        {
            int real = _disponibleLocal(codigo);
            if (compromiso is not null)
            {
                real -= compromiso.De(codigo, _codigoSede);
            }
            if (real > 0)
            {
                if (usados == ordenadas.Length)
                {
                    Array.Resize(ref ordenadas, usados + 1);
                }
                ordenadas[usados] = new Candidato(_codigoSede, real);
                usados++;
            }
        }

        if (usados != ordenadas.Length)
        {
            Candidato[] recortado = new Candidato[usados];
            Array.Copy(ordenadas, recortado, usados);
            ordenadas = recortado;
        }

        for (int i = 1; i < ordenadas.Length; i++)
        {
            Candidato actual = ordenadas[i];
            int j = i - 1;
            while (j >= 0 && Comparar(ordenadas[j], actual) > 0)
            {
                ordenadas[j + 1] = ordenadas[j];
                j--;
            }
            ordenadas[j + 1] = actual;
        }

        return ordenadas;
    }

    private bool Contiene(Candidato[] candidatos, int usados)
    {
        for (int i = 0; i < usados; i++)
        {
            if (EsLocal(candidatos[i].CodigoSede))
            {
                return true;
            }
        }
        return false;
    }
    private bool EstaExcluida(string sede, string[]? sedesExcluidas)
    {
        if (sedesExcluidas is null)
        {
            return false;
        }

        for (int i = 0; i < sedesExcluidas.Length; i++)
        {
            if (string.Equals(sedesExcluidas[i]?.Trim(), sede, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
    private int Comparar(Candidato izquierda, Candidato derecha)
    {
        bool izquierdaLocal = EsLocal(izquierda.CodigoSede);
        bool derechaLocal = EsLocal(derecha.CodigoSede);
        if (izquierdaLocal != derechaLocal)
        {
            return izquierdaLocal ? -1 : 1;
        }

        if (izquierda.Cantidad != derecha.Cantidad)
        {
            return derecha.Cantidad.CompareTo(izquierda.Cantidad); // Mayor disponible primero.
        }

        return string.CompareOrdinal(izquierda.CodigoSede, derecha.CodigoSede);
    }

    private bool EsLocal(string codigoSede) =>
        string.Equals(codigoSede, _codigoSede, StringComparison.OrdinalIgnoreCase);

    private sealed class Candidato
    {
        public Candidato(string codigoSede, int cantidad)
        {
            CodigoSede = codigoSede;
            Cantidad = cantidad;
        }

        public string CodigoSede { get; }
        public int Cantidad { get; }
    }
}
