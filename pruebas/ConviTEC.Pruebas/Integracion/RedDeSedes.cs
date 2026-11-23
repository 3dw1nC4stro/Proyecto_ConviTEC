using System;
using System.Threading.Tasks;
using Api.Mensajeria;
using Api.Servicios;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;
using Nucleo;

namespace ConviTEC.Pruebas.Integracion;

/// <summary>Una sede de prueba: servicio de inventario real + gestor de mensajes real, sin RabbitMQ.</summary>
public sealed class SedePrueba
{
    public SedePrueba(string codigo, ServicioInventario inventario, GestorMensajes gestor, MensajeroEnMemoria mensajero, IAlmacenInventario almacen)
    {
        Codigo = codigo;
        Inventario = inventario;
        Gestor = gestor;
        Mensajero = mensajero;
        Almacen = almacen;
    }

    public string Codigo { get; }
    public ServicioInventario Inventario { get; }
    public GestorMensajes Gestor { get; }
    public MensajeroEnMemoria Mensajero { get; }
    public IAlmacenInventario Almacen { get; }
    public object Candado { get; } = new object();

    public int Disponible(string codigo) => Inventario.Local.Buscar(codigo)!.Disponible();

    /// <summary>Disponible que ESTA sede cree que tiene <paramref name="otraSede"/> (su copia del inventario global).</summary>
    public int DisponibleEn(string otraSede, string codigo)
    {
        ExistenciaGlobal? global = Inventario.Global.ConsultarDisponibilidad(codigo);
        if (global is null)
        {
            return -1;
        }
        ILista<ExistenciaSede> porSede = global.PorSede;
        for (int i = 0; i < porSede.Tamano; i++)
        {
            if (porSede.Obtener(i).CodigoSede == otraSede)
            {
                return porSede.Obtener(i).Cantidad;
            }
        }
        return -1;
    }
}

/// <summary>
/// Broker en memoria: guarda los mensajes en una Cola (de A) y los entrega en orden al llamar a EntregarTodoAsync,
/// igual que RabbitMQ entrega de forma asíncrona. Así un handler nunca se ejecuta dentro de otro.
/// </summary>
public sealed class RedDeSedes
{
    private sealed class Envio
    {
        public Envio(string destino, string json)
        {
            Destino = destino;
            Json = json;
        }

        public string Destino { get; }
        public string Json { get; }
    }

    private const string Difusion = "*";
    private readonly Cola<Envio> _pendientes = new Cola<Envio>();
    private readonly ListaArreglo<SedePrueba> _sedes = new ListaArreglo<SedePrueba>();

    public RelojSimulado Reloj { get; } = new RelojSimulado(new DateTime(2026, 11, 18, 15, 0, 0, DateTimeKind.Utc));

    public static Producto[] Productos() => new[]
    {
        new Producto("P001", "Café molido 250 g", "", "Bebidas", 2850),
        new Producto("P004", "Pan cuadrado", "", "Panadería", 1350),
        new Producto("P008", "Queso tierno 500 g", "", "Lácteos", 3200)
    };

    public static SemillaInventario[] Semilla(string sede, params (string codigo, int cantidad)[] datos)
    {
        var semilla = new SemillaInventario[datos.Length];
        for (int i = 0; i < datos.Length; i++)
        {
            semilla[i] = new SemillaInventario { Sede = sede, Codigo = datos[i].codigo, Cantidad = datos[i].cantidad };
        }
        return semilla;
    }

    public async Task<SedePrueba> AgregarSedeAsync(string codigo, SemillaInventario[] semilla, IAlmacenInventario? almacen = null)
    {
        IAlmacenInventario almacenUsado = almacen ?? new AlmacenInventarioMemoria();
        var mensajero = new MensajeroEnMemoria(codigo);
        GestorMensajes? gestor = null;
        var servicio = new ServicioInventario(codigo, almacenUsado, () => gestor, Reloj, 60, Silencio);

        var candado = new object();
        var manejadores = new ManejadoresSede(Silencio);
        servicio.RegistrarEn(manejadores);
        gestor = new GestorMensajes(codigo, mensajero, new SerializadorMensajes(), new RegistroDeduplicacion(null),
                                    manejadores.ConstruirRegistro(), Reloj, Silencio, candado);

        mensajero.EngancharSede((destino, json) => { _pendientes.Encolar(new Envio(destino, json)); return Task.CompletedTask; });
        mensajero.EngancharDifusion((emisor, json) => { _pendientes.Encolar(new Envio(Difusion, json)); return Task.CompletedTask; });
        await gestor.ConectarAsync();

        servicio.Cargar(Productos(), semilla);
        var nueva = new SedePrueba(codigo, servicio, gestor, mensajero, almacenUsado);
        _sedes.Agregar(nueva);
        return nueva;
    }

    /// <summary>Entrega todos los mensajes pendientes (y los que generen las respuestas).</summary>
    public async Task EntregarTodoAsync()
    {
        int entregas = 0;
        while (!_pendientes.EstaVacia)
        {
            if (++entregas > 10_000)
            {
                throw new InvalidOperationException("Demasiados mensajes: posible ciclo entre sedes.");
            }

            Envio envio = _pendientes.Desencolar();
            for (int i = 0; i < _sedes.Tamano; i++)
            {
                SedePrueba sede = _sedes.Obtener(i);
                if (envio.Destino == Difusion)
                {
                    await sede.Mensajero.EntregarAsync(envio.Json);
                }
                else if (envio.Destino == sede.Codigo)
                {
                    await sede.Mensajero.EntregarAsync(envio.Json, "sede." + sede.Codigo);
                }
            }
        }
    }

    private static void Silencio(string nivel, string? texto)
    {
    }

}
