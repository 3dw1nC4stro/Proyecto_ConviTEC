using System;
using System.IO;
using Api.Configuracion;
using ConviTEC.Estructuras;
using ConviTEC.Rutas;
using Nucleo;
using Persistencia;

namespace Api.Salidas;

/// <summary>Programa las salidas y avanza sus entregas. Esta clase pertenece a B.</summary>
public class GestorSalidas
{
    private MotorRutas _rutas;
    private ConfiguracionSede _configuracion;
    private IRepositorio<EstadoSalidas> _repositorio;
    private EstadoSalidas _estado;
    private RelojSimulado _reloj;

    public GestorSalidas(
        MotorRutas rutas,
        ConfiguracionSede configuracion,
        IReloj relojBase,
        IRepositorio<EstadoSalidas> repositorio)
    {
        if (rutas == null)
        {
            throw new ArgumentNullException(nameof(rutas));
        }
        if (configuracion == null)
        {
            throw new ArgumentNullException(nameof(configuracion));
        }
        if (repositorio == null)
        {
            throw new ArgumentNullException(nameof(repositorio));
        }
        if (relojBase == null)
        {
            throw new ArgumentNullException(nameof(relojBase));
        }

        _rutas = rutas;
        _configuracion = configuracion;
        _repositorio = repositorio;

        EstadoSalidas? estadoGuardado = _repositorio.Buscar("SALIDAS");
        if (estadoGuardado == null)
        {
            _estado = new EstadoSalidas();
            _estado.RelojSimuladoUtc = relojBase.AhoraUtc;
            _reloj = new RelojSimulado(_estado.RelojSimuladoUtc, relojBase.ZonaHoraria);
            AsegurarSalidasDelDia();
            Guardar();
        }
        else
        {
            _estado = estadoGuardado;
            if (_estado.Salidas is null)
            {
                _estado.Salidas = Array.Empty<Salida>();
            }
            if (_estado.Recorridos is null)
            {
                _estado.Recorridos = Array.Empty<RegistroRecorrido>();
            }
            if (_estado.RelojSimuladoUtc == DateTime.MinValue)
            {
                _estado.RelojSimuladoUtc = relojBase.AhoraUtc;
            }

            _reloj = new RelojSimulado(_estado.RelojSimuladoUtc, relojBase.ZonaHoraria);
            NormalizarHorasLocales();
            AsegurarSalidasDelDia();
        }
    }

    /// <summary>
    /// Las horas de salidas y recorridos son horas LOCALES de la sede. El archivo JSON guarda todas las fechas
    /// con "Z" (UTC), así que al leerlas vuelven marcadas como UTC aunque el número sea la hora local; si se
    /// dejaran así, la API las enviaría con "Z" y el navegador las correría 6 horas. Se vuelven a marcar
    /// como hora local sin zona (Unspecified), igual que cuando se crean.
    /// </summary>
    private void NormalizarHorasLocales()
    {
        for (int i = 0; i < _estado.Salidas.Length; i++)
        {
            Salida salida = _estado.Salidas[i];
            salida.FechaHoraProgramada = SinZona(salida.FechaHoraProgramada);
            salida.FechaHoraInicio = salida.FechaHoraInicio.HasValue ? SinZona(salida.FechaHoraInicio.Value) : null;
            salida.FechaHoraFin = salida.FechaHoraFin.HasValue ? SinZona(salida.FechaHoraFin.Value) : null;
            if (salida.Pedidos is null)
            {
                salida.Pedidos = Array.Empty<PedidoSalida>();
            }
            if (salida.Paradas is null)
            {
                salida.Paradas = Array.Empty<Parada>();
            }
        }
        for (int i = 0; i < _estado.Recorridos.Length; i++)
        {
            _estado.Recorridos[i].FechaHoraInicio = SinZona(_estado.Recorridos[i].FechaHoraInicio);
            _estado.Recorridos[i].FechaHoraFin = SinZona(_estado.Recorridos[i].FechaHoraFin);
        }
    }

    private static DateTime SinZona(DateTime horaLocal) => DateTime.SpecifyKind(horaLocal, DateTimeKind.Unspecified);

    /// <summary>Convierte una hora local de la sede (como las de Salida) a UTC.</summary>
    public DateTime HoraLocalAUtc(DateTime horaLocal) =>
        TimeZoneInfo.ConvertTimeToUtc(SinZona(horaLocal), _reloj.ZonaHoraria);

    /// <summary>
    /// Aviso de integración: se llama por cada pedido que el vehículo entrega (idPedido, idSalida, hora UTC
    /// simulada). Devuelve null si la entrega quedó registrada, o el motivo si no. Lo conecta SedeConviTEC
    /// con ServicioPedidos.Entregar, que marca el pedido ENTREGADO y registra la venta (DEC-07).
    /// </summary>
    public Func<string, string, DateTime, string?>? AlEntregarPedido { get; set; }

    public DateTime HoraLocal
    {
        get { return _reloj.AhoraLocal; }
    }

    public Salida[] ObtenerSalidas()
    {
        AsegurarSalidasDelDia();
        return CopiarSalidas(_estado.Salidas);
    }

    public PedidoSalida[] ObtenerPedidos()
    {
        int cantidad = 0;
        for (int i = 0; i < _estado.Salidas.Length; i++)
        {
            cantidad += _estado.Salidas[i].Pedidos.Length;
        }

        PedidoSalida[] pedidos = new PedidoSalida[cantidad];
        int destino = 0;
        for (int i = 0; i < _estado.Salidas.Length; i++)
        {
            for (int j = 0; j < _estado.Salidas[i].Pedidos.Length; j++)
            {
                pedidos[destino] = CopiarPedido(_estado.Salidas[i].Pedidos[j]);
                destino++;
            }
        }

        return pedidos;
    }

    public RegistroRecorrido[] ObtenerRecorridos()
    {
        return CopiarRecorridos(_estado.Recorridos);
    }

    public RegistroRecorrido? ObtenerPeorRecorrido()
    {
        if (_estado.Recorridos.Length == 0)
        {
            return null;
        }

        int peor = 0;
        for (int i = 1; i < _estado.Recorridos.Length; i++)
        {
            RegistroRecorrido actual = _estado.Recorridos[i];
            RegistroRecorrido elegido = _estado.Recorridos[peor];
            decimal rendimientoActual = actual.MontoTotal / actual.TiempoTotalMin;
            decimal rendimientoElegido = elegido.MontoTotal / elegido.TiempoTotalMin;

            if (rendimientoActual < rendimientoElegido
                || (rendimientoActual == rendimientoElegido && actual.FechaHoraInicio < elegido.FechaHoraInicio))
            {
                peor = i;
            }
        }

        return CopiarRecorrido(_estado.Recorridos[peor]);
    }

    /// <summary>Frontera para que C entregue a B un pedido que ya quedó confirmado.</summary>
    public Salida RegistrarPedidoConfirmado(PedidoConfirmadoParaSalida pedido)
    {
        if (pedido is null)
        {
            throw new ArgumentNullException(nameof(pedido));
        }
        if (string.IsNullOrWhiteSpace(pedido.IdPedido))
        {
            throw new ArgumentException("El identificador del pedido es obligatorio.", nameof(pedido));
        }
        if (pedido.MontoTotal < 0)
        {
            throw new ArgumentException("El monto del pedido no puede ser negativo.", nameof(pedido));
        }

        for (int i = 0; i < _estado.Salidas.Length; i++)
        {
            for (int j = 0; j < _estado.Salidas[i].Pedidos.Length; j++)
            {
                if (_estado.Salidas[i].Pedidos[j].IdPedido == pedido.IdPedido)
                {
                    return CopiarSalida(_estado.Salidas[i]);
                }
            }
        }

        string? rechazo = _rutas.ExplicarRechazo(_configuracion.VerticeGrafo, pedido.Destino);
        if (rechazo != null)
        {
            throw new ArgumentException(rechazo, nameof(pedido));
        }

        DateTime programada = AsignarHorario(_reloj.AhoraLocal);
        Salida salida = BuscarOCrearSalida(programada);
        PedidoSalida[] pedidos = new PedidoSalida[salida.Pedidos.Length + 1];
        Array.Copy(salida.Pedidos, pedidos, salida.Pedidos.Length);
        pedidos[pedidos.Length - 1] = new PedidoSalida
        {
            IdPedido = pedido.IdPedido.Trim(),
            Destino = pedido.Destino.Trim(),
            MontoTotal = pedido.MontoTotal,
            IdSalida = salida.Id,
            Estado = EstadoPedidoSalida.Pendiente
        };
        salida.Pedidos = pedidos;
        Guardar();
        return CopiarSalida(salida);
    }

    public RespuestaRelojSalida FijarHoraSimulada(DateTime horaLocal)
    {
        _reloj.FijarHoraLocal(horaLocal);
        ActualizarHoraGuardada();
        AsegurarSalidasDelDia();
        Guardar();
        return new RespuestaRelojSalida { HoraLocal = _reloj.AhoraLocal };
    }

    public RespuestaRelojSalida AvanzarReloj(TimeSpan intervalo)
    {
        _reloj.Avanzar(intervalo);
        ActualizarHoraGuardada();
        AsegurarSalidasDelDia();
        Guardar();
        return new RespuestaRelojSalida { HoraLocal = _reloj.AhoraLocal };
    }

    public Salida IniciarSalida(string idSalida)
    {
        Salida salida = BuscarSalida(idSalida);
        if (salida.Estado == EstadoSalida.Completada)
        {
            throw new InvalidOperationException("La salida ya fue completada.");
        }
        if (_reloj.AhoraLocal < salida.FechaHoraProgramada)
        {
            throw new InvalidOperationException("Avance el reloj simulado hasta la hora de salida para iniciarla.");
        }

        if (salida.Estado == EstadoSalida.Programada)
        {
            salida.Estado = EstadoSalida.EnCurso;
            salida.FechaHoraInicio = SinZona(_reloj.AhoraLocal);
            salida.UbicacionActual = salida.Origen;
            Guardar();
        }

        return CopiarSalida(salida);
    }

    public RespuestaSiguienteEntrega SiguienteEntrega(string idSalida)
    {
        Salida salida = BuscarSalida(idSalida);
        if (salida.Estado != EstadoSalida.EnCurso)
        {
            throw new InvalidOperationException("Primero debe iniciar la salida.");
        }

        return AvanzarUnaEntrega(salida);
    }

    public Salida CompletarRecorrido(string idSalida)
    {
        Salida salida = BuscarSalida(idSalida);
        if (salida.Estado == EstadoSalida.Programada)
        {
            IniciarSalida(idSalida);
        }

        if (salida.Estado == EstadoSalida.Completada)
        {
            return CopiarSalida(salida);
        }

        while (salida.Estado != EstadoSalida.Completada)
        {
            AvanzarUnaEntrega(salida);
        }

        return CopiarSalida(salida);
    }

    private RespuestaSiguienteEntrega AvanzarUnaEntrega(Salida salida)
    {
        ILista<SolicitudEntrega> pendientes = new ListaArreglo<SolicitudEntrega>();
        for (int i = 0; i < salida.Pedidos.Length; i++)
        {
            PedidoSalida pedido = salida.Pedidos[i];
            if (pedido.Estado == EstadoPedidoSalida.Pendiente)
            {
                pendientes.Agregar(new SolicitudEntrega(pedido.IdPedido, pedido.Destino));
            }
        }

        Recorrido recorrido = _rutas.CalcularRecorrido(salida.UbicacionActual, pendientes.AArreglo());
        if (recorrido.Paradas.Length == 0)
        {
            string[] noAlcanzables = MarcarNoAlcanzables(salida);
            FinalizarSalida(salida);
            Guardar();
            return new RespuestaSiguienteEntrega
            {
                HayEntrega = false,
                SalidaCompletada = true,
                PedidosNoAlcanzables = noAlcanzables,
                TiempoTotalMin = salida.TiempoTotalMin
            };
        }

        Parada siguiente = recorrido.Paradas[0];
        ILista<string> noEntregados = new ListaArreglo<string>();
        for (int i = 0; i < salida.Pedidos.Length; i++)
        {
            for (int j = 0; j < siguiente.Pedidos.Length; j++)
            {
                if (salida.Pedidos[i].IdPedido == siguiente.Pedidos[j])
                {
                    string? motivo = RegistrarEntrega(salida, salida.Pedidos[i], salida.TiempoTotalMin + siguiente.TiempoTramoMin);
                    if (motivo is null)
                    {
                        salida.Pedidos[i].Estado = EstadoPedidoSalida.Entregado;
                    }
                    else
                    {
                        salida.Pedidos[i].Estado = EstadoPedidoSalida.NoEntregado;
                        salida.Pedidos[i].Motivo = motivo;
                        noEntregados.Agregar(salida.Pedidos[i].IdPedido + ": " + motivo);
                    }
                    break;
                }
            }
        }

        salida.UbicacionActual = siguiente.Destino;
        salida.TiempoTotalMin += siguiente.TiempoTramoMin;
        salida.Paradas = AgregarParada(salida.Paradas, siguiente);

        bool quedanPendientes = false;
        for (int i = 0; i < salida.Pedidos.Length; i++)
        {
            if (salida.Pedidos[i].Estado == EstadoPedidoSalida.Pendiente)
            {
                quedanPendientes = true;
                break;
            }
        }

        bool completada = false;
        if (!quedanPendientes)
        {
            FinalizarSalida(salida);
            completada = true;
        }

        Guardar();
        return new RespuestaSiguienteEntrega
        {
            HayEntrega = true,
            SalidaCompletada = completada,
            Parada = CopiarParada(siguiente),
            PedidosNoEntregados = noEntregados.AArreglo(),
            TiempoTotalMin = salida.TiempoTotalMin
        };
    }

    /// <summary>
    /// Avisa la entrega a la sede. La hora de entrega es la de salida más los minutos recorridos hasta
    /// esa parada (reloj simulado, DEC-24). Sin aviso conectado (pruebas de B) la entrega se da por buena.
    /// </summary>
    private string? RegistrarEntrega(Salida salida, PedidoSalida pedido, int minutosDesdeLaSalida)
    {
        if (AlEntregarPedido is null)
        {
            return null;
        }

        DateTime inicioLocal = salida.FechaHoraInicio ?? _reloj.AhoraLocal;
        DateTime entregaUtc = HoraLocalAUtc(inicioLocal.AddMinutes(minutosDesdeLaSalida));
        return AlEntregarPedido(pedido.IdPedido, salida.Id, entregaUtc);
    }

    private string[] MarcarNoAlcanzables(Salida salida)
    {
        ILista<string> ids = new ListaArreglo<string>();
        for (int i = 0; i < salida.Pedidos.Length; i++)
        {
            if (salida.Pedidos[i].Estado == EstadoPedidoSalida.Pendiente)
            {
                salida.Pedidos[i].Estado = EstadoPedidoSalida.NoAlcanzable;
                ids.Agregar(salida.Pedidos[i].IdPedido);
            }
        }

        return ids.AArreglo();
    }

    private void FinalizarSalida(Salida salida)
    {
        salida.Estado = EstadoSalida.Completada;
        salida.FechaHoraFin = SinZona(_reloj.AhoraLocal);

        if (salida.TiempoTotalMin == 0 || salida.Paradas.Length == 0)
        {
            return;
        }

        ILista<string> idsPedidos = new ListaArreglo<string>();
        decimal montoTotal = 0;
        for (int i = 0; i < salida.Pedidos.Length; i++)
        {
            if (salida.Pedidos[i].Estado == EstadoPedidoSalida.Entregado)
            {
                idsPedidos.Agregar(salida.Pedidos[i].IdPedido);
                montoTotal += salida.Pedidos[i].MontoTotal;
            }
        }

        // Si en ninguna parada se pudo registrar una entrega, no hay ventas que medir (DEC-29).
        if (idsPedidos.Tamano == 0)
        {
            return;
        }

        RegistroRecorrido registro = new RegistroRecorrido
        {
            Id = "REC-" + salida.Id,
            IdSalida = salida.Id,
            FechaHoraInicio = salida.FechaHoraInicio.HasValue
                ? salida.FechaHoraInicio.Value
                : salida.FechaHoraFin.Value,
            FechaHoraFin = salida.FechaHoraFin.Value,
            TiempoTotalMin = salida.TiempoTotalMin,
            MontoTotal = montoTotal,
            IdsPedidos = idsPedidos.AArreglo(),
            Paradas = CopiarParadas(salida.Paradas)
        };

        _estado.Recorridos = AgregarRegistro(_estado.Recorridos, registro);
    }

    private DateTime AsignarHorario(DateTime confirmacion)
    {
        DateTime salidaManana = CrearHora(confirmacion, _configuracion.HoraSalidaManana);
        DateTime salidaTarde = CrearHora(confirmacion, _configuracion.HoraSalidaTarde);

        if (confirmacion < salidaManana)
        {
            return salidaManana;
        }
        if (confirmacion <= salidaTarde)
        {
            return salidaTarde;
        }

        return CrearHora(confirmacion.AddDays(1), _configuracion.HoraSalidaManana);
    }

    private DateTime CrearHora(DateTime fecha, int hora)
    {
        return new DateTime(
            fecha.Year,
            fecha.Month,
            fecha.Day,
            hora,
            _configuracion.MinutoSalida,
            0,
            DateTimeKind.Unspecified);
    }

    private void AsegurarSalidasDelDia()
    {
        DateTime ahora = _reloj.AhoraLocal;
        DateTime manana = CrearHora(ahora, _configuracion.HoraSalidaManana);
        DateTime tarde = CrearHora(ahora, _configuracion.HoraSalidaTarde);
        bool cambio = AsegurarSalida(manana) | AsegurarSalida(tarde);
        if (cambio)
        {
            Guardar();
        }
    }

    private bool AsegurarSalida(DateTime fechaHora)
    {
        string id = CrearIdSalida(fechaHora);
        for (int i = 0; i < _estado.Salidas.Length; i++)
        {
            if (_estado.Salidas[i].Id == id)
            {
                return false;
            }
        }

        Salida salida = new Salida
        {
            Id = id,
            FechaHoraProgramada = fechaHora,
            Origen = _configuracion.VerticeGrafo,
            UbicacionActual = _configuracion.VerticeGrafo,
            Estado = EstadoSalida.Programada
        };
        _estado.Salidas = AgregarSalida(_estado.Salidas, salida);
        return true;
    }

    private Salida BuscarOCrearSalida(DateTime fechaHora)
    {
        string id = CrearIdSalida(fechaHora);
        for (int i = 0; i < _estado.Salidas.Length; i++)
        {
            if (_estado.Salidas[i].Id == id)
            {
                return _estado.Salidas[i];
            }
        }

        AsegurarSalida(fechaHora);
        return BuscarSalida(id);
    }

    private Salida BuscarSalida(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Indique el identificador de la salida.", nameof(id));
        }

        for (int i = 0; i < _estado.Salidas.Length; i++)
        {
            if (_estado.Salidas[i].Id == id)
            {
                return _estado.Salidas[i];
            }
        }

        throw new ArgumentException("No existe la salida '" + id + "'.", nameof(id));
    }

    private static string CrearIdSalida(DateTime fechaHora)
    {
        return fechaHora.ToString("yyyyMMdd-HHmm");
    }

    private void ActualizarHoraGuardada()
    {
        _estado.RelojSimuladoUtc = _reloj.AhoraUtc;
    }

    private void Guardar()
    {
        ActualizarHoraGuardada();
        _repositorio.GuardarElemento(_estado);
    }

    private static Salida[] AgregarSalida(Salida[] existentes, Salida nueva)
    {
        Salida[] resultado = new Salida[existentes.Length + 1];
        Array.Copy(existentes, resultado, existentes.Length);
        resultado[resultado.Length - 1] = nueva;
        return resultado;
    }

    private static RegistroRecorrido[] AgregarRegistro(RegistroRecorrido[] existentes, RegistroRecorrido nuevo)
    {
        RegistroRecorrido[] resultado = new RegistroRecorrido[existentes.Length + 1];
        Array.Copy(existentes, resultado, existentes.Length);
        resultado[resultado.Length - 1] = nuevo;
        return resultado;
    }

    private static Parada[] AgregarParada(Parada[] existentes, Parada nueva)
    {
        Parada[] resultado = new Parada[existentes.Length + 1];
        Array.Copy(existentes, resultado, existentes.Length);
        resultado[resultado.Length - 1] = CopiarParada(nueva);
        return resultado;
    }

    private static Salida[] CopiarSalidas(Salida[] originales)
    {
        Salida[] copia = new Salida[originales.Length];
        for (int i = 0; i < originales.Length; i++)
        {
            copia[i] = CopiarSalida(originales[i]);
        }
        return copia;
    }

    private static Salida CopiarSalida(Salida original)
    {
        PedidoSalida[] pedidos = new PedidoSalida[original.Pedidos.Length];
        for (int i = 0; i < pedidos.Length; i++)
        {
            pedidos[i] = CopiarPedido(original.Pedidos[i]);
        }

        return new Salida
        {
            Id = original.Id,
            FechaHoraProgramada = original.FechaHoraProgramada,
            FechaHoraInicio = original.FechaHoraInicio,
            FechaHoraFin = original.FechaHoraFin,
            Origen = original.Origen,
            UbicacionActual = original.UbicacionActual,
            Estado = original.Estado,
            TiempoTotalMin = original.TiempoTotalMin,
            Pedidos = pedidos,
            Paradas = CopiarParadas(original.Paradas)
        };
    }

    private static PedidoSalida CopiarPedido(PedidoSalida original)
    {
        return new PedidoSalida
        {
            IdPedido = original.IdPedido,
            Destino = original.Destino,
            MontoTotal = original.MontoTotal,
            IdSalida = original.IdSalida,
            Estado = original.Estado,
            Motivo = original.Motivo
        };
    }

    private static RegistroRecorrido[] CopiarRecorridos(RegistroRecorrido[] originales)
    {
        RegistroRecorrido[] copia = new RegistroRecorrido[originales.Length];
        for (int i = 0; i < copia.Length; i++)
        {
            copia[i] = CopiarRecorrido(originales[i]);
        }
        return copia;
    }

    private static RegistroRecorrido CopiarRecorrido(RegistroRecorrido original)
    {
        string[] ids = new string[original.IdsPedidos.Length];
        Array.Copy(original.IdsPedidos, ids, ids.Length);
        return new RegistroRecorrido
        {
            Id = original.Id,
            IdSalida = original.IdSalida,
            FechaHoraInicio = original.FechaHoraInicio,
            FechaHoraFin = original.FechaHoraFin,
            TiempoTotalMin = original.TiempoTotalMin,
            MontoTotal = original.MontoTotal,
            IdsPedidos = ids,
            Paradas = CopiarParadas(original.Paradas)
        };
    }

    private static Parada[] CopiarParadas(Parada[] originales)
    {
        Parada[] copia = new Parada[originales.Length];
        for (int i = 0; i < copia.Length; i++)
        {
            copia[i] = CopiarParada(originales[i]);
        }
        return copia;
    }

    private static Parada CopiarParada(Parada original)
    {
        string[] pedidos = new string[original.Pedidos.Length];
        string[] camino = new string[original.CaminoIntermedio.Length];
        Array.Copy(original.Pedidos, pedidos, pedidos.Length);
        Array.Copy(original.CaminoIntermedio, camino, camino.Length);
        return new Parada(original.Destino, pedidos, camino, original.TiempoTramoMin, original.TiempoAcumuladoMin);
    }
}
