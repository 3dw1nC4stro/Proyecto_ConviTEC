using System;
using System.IO;
using Api.Configuracion;
using Api.Salidas;
using ConviTEC.Estructuras;
using ConviTEC.Rutas;
using Nucleo;
using Persistencia;
using Xunit;

namespace ConviTEC.Pruebas.Salidas;

public class SalidasBPruebas
{
    [Fact]
    public void PedidoAntesDeLasOnceVaALaSalidaDeLasOnce()
    {
        GestorSalidas gestor = CrearGestor(new DateTime(2026, 11, 25, 10, 59, 0));

        Salida salida = gestor.RegistrarPedidoConfirmado(Pedido("P-1", "Heredia", 100));

        Assert.Equal(new DateTime(2026, 11, 25, 11, 0, 0), salida.FechaHoraProgramada);
    }

    [Fact]
    public void PedidoALasOnceVaALaSalidaDeLasTres()
    {
        GestorSalidas gestor = CrearGestor(new DateTime(2026, 11, 25, 11, 0, 0));

        Salida salida = gestor.RegistrarPedidoConfirmado(Pedido("P-1", "Heredia", 100));

        Assert.Equal(new DateTime(2026, 11, 25, 15, 0, 0), salida.FechaHoraProgramada);
    }

    [Fact]
    public void PedidoALasQuinceVaALaSalidaDeLasTres()
    {
        GestorSalidas gestor = CrearGestor(new DateTime(2026, 11, 25, 15, 0, 0));

        Salida salida = gestor.RegistrarPedidoConfirmado(Pedido("P-1", "Heredia", 100));

        Assert.Equal(new DateTime(2026, 11, 25, 15, 0, 0), salida.FechaHoraProgramada);
    }

    [Fact]
    public void PedidoDespuesDeLasQuinceVaALaMananaSiguiente()
    {
        GestorSalidas gestor = CrearGestor(new DateTime(2026, 11, 25, 15, 1, 0));

        Salida salida = gestor.RegistrarPedidoConfirmado(Pedido("P-1", "Heredia", 100));

        Assert.Equal(new DateTime(2026, 11, 26, 11, 0, 0), salida.FechaHoraProgramada);
    }

    [Fact]
    public void NoPermiteProgramarUnaEntregaEnUnaSede()
    {
        GestorSalidas gestor = CrearGestor(new DateTime(2026, 11, 25, 10, 0, 0));

        Assert.Throws<ArgumentException>(() =>
            gestor.RegistrarPedidoConfirmado(Pedido("P-1", "San José", 100)));
    }

    [Fact]
    public void SiguienteEntregaRecalculaDesdeLaUbicacionActualYAgrupaPedidos()
    {
        GestorSalidas gestor = CrearGestor(new DateTime(2026, 11, 25, 10, 0, 0));
        gestor.RegistrarPedidoConfirmado(Pedido("P-1", "Cartago", 100));
        gestor.RegistrarPedidoConfirmado(Pedido("P-2", "Cartago", 50));
        Salida salida = gestor.RegistrarPedidoConfirmado(Pedido("P-3", "Heredia", 25));
        gestor.AvanzarReloj(TimeSpan.FromHours(1));
        gestor.IniciarSalida(salida.Id);

        RespuestaSiguienteEntrega primera = gestor.SiguienteEntrega(salida.Id);
        RespuestaSiguienteEntrega segunda = gestor.SiguienteEntrega(salida.Id);
        Parada primeraParada = Assert.IsType<Parada>(primera.Parada);
        Parada segundaParada = Assert.IsType<Parada>(segunda.Parada);

        Assert.Equal("Heredia", primeraParada.Destino);
        Assert.Equal(20, primeraParada.TiempoTramoMin);
        Assert.Equal("Cartago", segundaParada.Destino);
        Assert.Equal(65, segundaParada.TiempoTramoMin);
        Assert.Equal(2, segundaParada.Pedidos.Length);
        Assert.True(segunda.SalidaCompletada);
        Assert.Equal(85, segunda.TiempoTotalMin);
    }

    [Fact]
    public void CompletarRecorridoGuardaMontoTiempoYPedidos()
    {
        GestorSalidas gestor = CrearGestor(new DateTime(2026, 11, 25, 10, 0, 0));
        gestor.RegistrarPedidoConfirmado(Pedido("P-1", "Heredia", 250));
        Salida salida = gestor.ObtenerSalidas()[0];
        gestor.AvanzarReloj(TimeSpan.FromHours(1));

        Salida completada = gestor.CompletarRecorrido(salida.Id);
        RegistroRecorrido[] recorridos = gestor.ObtenerRecorridos();

        Assert.Equal(EstadoSalida.Completada, completada.Estado);
        Assert.Equal(20, completada.TiempoTotalMin);
        RegistroRecorrido registro = Assert.Single(recorridos);
        Assert.Equal(250, registro.MontoTotal);
        Assert.Equal("P-1", registro.IdsPedidos[0]);
    }

    [Fact]
    public void SePuedeReabrirElGestorYRecuperarSalidasPersistidas()
    {
        string carpeta = Path.Combine(Path.GetTempPath(), "salidas-b-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);

        try
        {
            MapaTiposJson mapa = new MapaTiposJson();
            SerializadorJson serializador = new SerializadorJson(mapa);
            RepositorioJson<EstadoSalidas> repositorio = new RepositorioJson<EstadoSalidas>(
                Path.Combine(carpeta, "salidas.json"), serializador, estado => estado.Id);
            RelojSimulado reloj = CrearReloj(new DateTime(2026, 11, 25, 10, 0, 0));
            GestorSalidas primero = CrearGestor(reloj, repositorio);
            primero.RegistrarPedidoConfirmado(Pedido("P-1", "Heredia", 100));

            GestorSalidas reiniciado = CrearGestor(reloj, repositorio);
            PedidoSalida[] pedidos = reiniciado.ObtenerPedidos();

            Assert.Single(pedidos);
            Assert.Equal("P-1", pedidos[0].IdPedido);
        }
        finally
        {
            Directory.Delete(carpeta, true);
        }
    }

    private static PedidoConfirmadoParaSalida Pedido(string id, string destino, decimal monto)
    {
        return new PedidoConfirmadoParaSalida
        {
            IdPedido = id,
            Destino = destino,
            MontoTotal = monto
        };
    }

    private static GestorSalidas CrearGestor(DateTime horaLocal)
    {
        RelojSimulado reloj = CrearReloj(horaLocal);
        return CrearGestor(reloj, new RepositorioEnMemoria<EstadoSalidas>());
    }

    private static RelojSimulado CrearReloj(DateTime horaLocal)
    {
        TimeZoneInfo zona = ZonaCostaRica.Obtener();
        DateTime horaUtc = TimeZoneInfo.ConvertTimeToUtc(horaLocal, zona);
        return new RelojSimulado(horaUtc, zona);
    }

    private static GestorSalidas CrearGestor(IReloj reloj, IRepositorio<EstadoSalidas> repositorio)
    {
        ConfiguracionSede configuracion = new ConfiguracionSede
        {
            Codigo = "SJO",
            Nombre = "San José",
            VerticeGrafo = "San José",
            HoraSalidaManana = 11,
            HoraSalidaTarde = 15,
            MinutoSalida = 0
        };

        return new GestorSalidas(CrearMotor(), configuracion, reloj, repositorio);
    }

    private static MotorRutas CrearMotor()
    {
        string[] nombres = new string[] { "San José", "Heredia", "Cartago", "Liberia", "Cañas" };
        Ubicacion[] ubicaciones = new Ubicacion[nombres.Length];
        for (int i = 0; i < nombres.Length; i++)
        {
            ubicaciones[i] = new Ubicacion(nombres[i]);
        }

        ILista<Ruta> rutas = new ListaArreglo<Ruta>();
        ValidacionRuta.Agregar(rutas, "R01", "San José", "Heredia", 20);
        ValidacionRuta.Agregar(rutas, "R02", "San José", "Cartago", 45);
        ValidacionRuta.Agregar(rutas, "R03", "Liberia", "Cañas", 65);
        GrafoMatriz grafo = new GrafoMatriz(ubicaciones, rutas);
        ILista<string> sedes = new ListaArreglo<string>();
        sedes.Agregar("San José");
        sedes.Agregar("Liberia");
        return new MotorRutas(grafo, sedes);
    }

    private class RepositorioEnMemoria<T> : IRepositorio<T> where T : class
    {
        private T? _elemento;

        public string Nombre
        {
            get { return "memoria"; }
        }

        public string RutaArchivo
        {
            get { return string.Empty; }
        }

        public bool Existe()
        {
            return _elemento != null;
        }

        public T[] Cargar()
        {
            if (_elemento == null)
            {
                return Array.Empty<T>();
            }

            return new T[] { _elemento };
        }

        public void Guardar(T[] elementos)
        {
            if (elementos.Length == 0)
            {
                _elemento = null;
                return;
            }

            _elemento = elementos[0];
        }

        public void GuardarElemento(T elemento)
        {
            _elemento = elemento;
        }

        public T? Buscar(string clave)
        {
            return _elemento;
        }

        public bool Eliminar(string clave)
        {
            _elemento = null;
            return true;
        }

        public void Borrar()
        {
            _elemento = null;
        }
    }
}
