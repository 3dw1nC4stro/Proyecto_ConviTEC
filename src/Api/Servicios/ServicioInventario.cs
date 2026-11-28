using System;
using Api.Mensajeria;
using ConviTEC.Dominio;
using ConviTEC.Estructuras;
using Nucleo;
using Persistencia;

namespace Api.Servicios;

/// <summary>
/// Une el dominio de inventario (A) con la mensajería y la persistencia (C).
/// Cada cambio del inventario propio se guarda en disco y se difunde a las demás sedes (DEC-33).
/// </summary>
/// <remarks>
/// <para>Todos los métodos públicos deben llamarse con el candado de la sede tomado: las peticiones HTTP
/// entran por SedeConviTEC.EjecutarBloqueante y los mensajes por ManejadoresSede, que ya lo toman.</para>
/// <para>Los handlers devuelven true cuando el mensaje quedó atendido, aunque la respuesta de negocio sea
/// "rechazada": false significa error técnico y hace que el mensaje se rechace en RabbitMQ.</para>
/// </remarks>
public sealed class ServicioInventario
{
    private const int MaximoRespuestasRecordadas = 20;

    private readonly string _codigoSede;
    private readonly IAlmacenInventario _almacen;
    private readonly Func<GestorMensajes?> _mensajeria;
    private readonly IReloj _reloj;
    private readonly int _ttlReservaSegundos;
    private readonly Action<string, string?> _registro;

    /// <summary>Respuestas a reservas que ESTA sede pidió desde la pestaña Reservas (demostración del protocolo).</summary>
    private readonly ListaEnlazada<RespuestaReserva> _respuestas = new ListaEnlazada<RespuestaReserva>();

    public ServicioInventario(
        string codigoSede,
        IAlmacenInventario almacen,
        Func<GestorMensajes?> mensajeria,
        IReloj reloj,
        int ttlReservaSegundos,
        Action<string, string?> registro)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
        {
            throw new ArgumentException("El código de sede es obligatorio.", nameof(codigoSede));
        }
        if (ttlReservaSegundos <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ttlReservaSegundos), "La vigencia de las reservas debe ser mayor que 0.");
        }

        _codigoSede = codigoSede.Trim().ToUpperInvariant();
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _mensajeria = mensajeria ?? throw new ArgumentNullException(nameof(mensajeria));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _ttlReservaSegundos = ttlReservaSegundos;
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
    }

    public string CodigoSede => _codigoSede;

    public Catalogo Catalogo { get; } = new Catalogo();

    public InventarioLocal Local { get; } = new InventarioLocal();

    public InventarioGlobal Global { get; } = new InventarioGlobal();

    /// <summary>Registra los manejadores de los 8 tipos de mensaje que atiende este servicio.</summary>
    public void RegistrarEn(ManejadoresSede manejadores)
    {
        if (manejadores is null)
        {
            throw new ArgumentNullException(nameof(manejadores));
        }

        manejadores.AlSolicitarReserva = AtenderSolicitudReserva;
        manejadores.AlResponderReserva = RegistrarRespuestaReserva;
        manejadores.AlConfirmarPedido = AtenderConfirmacion;
        manejadores.AlLiberarReserva = AtenderLiberacion;
        manejadores.AlActualizarInventario = AplicarActualizacion;
        manejadores.AlRegistrarProductoNuevo = AplicarNuevoProducto;
        manejadores.AlSolicitarSincronizacion = AtenderSolicitudSincronizacion;
        manejadores.AlRecibirSincronizacion = AplicarSincronizacion;
    }

    // =====================================================================
    // CARGA Y GUARDADO (requisitos 15 y 16)
    // =====================================================================

    /// <summary>
    /// Reconstruye catálogo, inventario y reservas desde los archivos de la sede.
    /// Si es la primera vez (no hay archivos), usa la semilla de config/semilla.
    /// </summary>
    public void Cargar(Producto[] semillaProductos, SemillaInventario[] semillaInventario)
    {
        Producto[] productos = _almacen.CargarProductos();
        bool primeraVez = productos.Length == 0;
        if (primeraVez)
        {
            productos = semillaProductos ?? Array.Empty<Producto>();
        }

        for (int i = 0; i < productos.Length; i++)
        {
            if (productos[i] is not null && !Catalogo.Agregar(productos[i]))
            {
                _registro("ADVERTENCIA", $"[{_codigoSede}] Producto repetido en los datos: {productos[i].Codigo}. Se conserva el primero.");
            }
        }

        // Inventario guardado: se reconstruye con la misma instancia de Producto del catálogo.
        ItemInventario[] items = primeraVez ? Array.Empty<ItemInventario>() : _almacen.CargarInventario();
        for (int i = 0; i < items.Length; i++)
        {
            ItemInventario guardado = items[i];
            Producto producto = Catalogo.Buscar(guardado.Codigo) ?? guardado.Producto;
            Catalogo.Agregar(producto);
            Local.CargarItem(new ItemInventario(producto, guardado.Cantidad, guardado.CantidadReservada, guardado.Version));
        }

        // Todo producto del catálogo existe en el inventario local (con 0 si la sede no lo tiene),
        // así se le pueden agregar unidades más adelante.
        Catalogo.Listar().Recorrer(producto =>
        {
            if (Local.Buscar(producto.Codigo) is null)
            {
                Local.AgregarProducto(producto, primeraVez ? CantidadSemilla(semillaInventario, producto.Codigo) : 0, VersionInicial());
            }
        });

        Reserva[] reservas = primeraVez ? Array.Empty<Reserva>() : _almacen.CargarReservas();
        for (int i = 0; i < reservas.Length; i++)
        {
            Local.CargarReserva(reservas[i]);
        }

        Global.ReemplazarDeSede(_codigoSede, Local.ExportarExistencias());

        if (primeraVez)
        {
            Guardar();
        }

        _registro("INFO",
            $"[{_codigoSede}] Inventario cargado: {Catalogo.Tamano} producto(s), {Local.CantidadReservasActivas} reserva(s) activa(s)" +
            (primeraVez ? " (datos iniciales desde la semilla)." : "."));
    }

    public void Guardar()
    {
        _almacen.GuardarProductos(Catalogo.Listar().AArreglo());
        _almacen.GuardarInventario(Local.ListarProductos().AArreglo());
        _almacen.GuardarReservas(Local.ListarReservasActivas().AArreglo());
    }

    // =====================================================================
    // OPERACIONES DE LA SEDE (llamadas desde la API)
    // =====================================================================

    /// <summary>Incorpora unidades al inventario local, guarda y difunde el nuevo disponible.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Si la cantidad no es positiva.</exception>
    /// <exception cref="InvalidOperationException">Si el producto no existe en esta sede.</exception>
    public ItemInventario AgregarUnidades(string codigo, int cantidad)
    {
        Local.AgregarUnidades(codigo, cantidad);
        Guardar();
        DifundirExistencia(codigo);
        return Local.Buscar(codigo)!;
    }

    /// <summary>Registra un producto nuevo con código de esta sede (DEC-16) y lo difunde.</summary>
    /// <exception cref="ArgumentException">Si los datos del producto no son válidos.</exception>
    public Producto RegistrarProducto(string nombre, string descripcion, string categoria, double precio, int cantidadInicial)
    {
        if (cantidadInicial < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidadInicial), "La cantidad inicial no puede ser negativa.");
        }

        var producto = new Producto(Catalogo.GenerarCodigo(_codigoSede), nombre, descripcion, categoria, precio);
        Catalogo.Agregar(producto);
        Local.AgregarProducto(producto, cantidadInicial, VersionInicial());
        Guardar();

        Publicar(new NuevoProducto
        {
            Codigo = producto.Codigo,
            Nombre = producto.Nombre,
            Descripcion = producto.Descripcion,
            Categoria = producto.Categoria,
            Precio = producto.Precio
        });
        DifundirExistencia(producto.Codigo);
        return producto;
    }

    /// <summary>Libera las reservas vencidas (DEC-09: 60 s). La llama el programador de tareas.</summary>
    /// <returns>Cuántas reservas expiraron.</returns>
    public int ExpirarReservas()
    {
        ILista<Reserva> vencidas = Local.ExpirarReservas(_ttlReservaSegundos, _reloj.AhoraUtc);
        if (vencidas.EstaVacia)
        {
            return 0;
        }

        Guardar();
        vencidas.Recorrer(reserva =>
        {
            _registro("ADVERTENCIA",
                $"[{_codigoSede}] Reserva {reserva.IdReserva} de {reserva.SedeSolicitante} expiró sin confirmarse; se liberan {reserva.Cantidad} u. de {reserva.CodigoProducto}.");
            DifundirExistencia(reserva.CodigoProducto);
        });
        return vencidas.Tamano;
    }

    /// <summary>Al arrancar: envía a todas las sedes el catálogo y el disponible propios.</summary>
    public void AnunciarInventario()
    {
        Publicar(CrearRespuestaSincronizacion(string.Empty));
    }

    public void NotificarCambioLocal(string codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return;
        }
        DifundirExistencia(codigo.Trim());
    }

    // =====================================================================
    // MENSAJES ENTRANTES (se registran en ManejadoresSede)
    // =====================================================================

    /// <summary>Otra sede pide reservar unidades de ESTA sede (sede proveedora).</summary>
    public bool AtenderSolicitudReserva(SolicitudReserva solicitud)
    {
        bool aceptada = false;
        string motivo;
        try
        {
            var reserva = new Reserva(solicitud.IdReserva, solicitud.IdPedido, solicitud.SedeOrigen,
                                      solicitud.CodigoProducto, solicitud.Cantidad, _reloj.AhoraUtc);
            aceptada = Local.Reservar(reserva);
            motivo = aceptada ? "Reserva aceptada." : MotivoRechazo(solicitud.CodigoProducto, solicitud.Cantidad);
        }
        catch (ArgumentException ex)
        {
            motivo = "Solicitud inválida: " + ex.Message;
        }

        if (aceptada)
        {
            // si el disco falla, la reserva NO puede quedar solo en memoria (el solicitante esperaría
            // el timeout completo para nada). Se revierte y se responde el rechazo con el motivo real.
            try
            {
                Guardar();
            }
            catch (ErrorPersistenciaException ex)
            {
                Local.LiberarReserva(solicitud.IdReserva);
                aceptada = false;
                motivo = "La sede " + _codigoSede + " no pudo guardar la reserva: " + ex.Message;
                _registro("ERROR", $"[{_codigoSede}] Reserva {solicitud.IdReserva} revertida por fallo de persistencia: {ex.Message}");
            }
        }

        Publicar(new RespuestaReserva
        {
            SedeDestino = solicitud.SedeOrigen,
            IdPedido = solicitud.IdPedido,
            IdReserva = solicitud.IdReserva,
            Aceptada = aceptada,
            Motivo = motivo,
            CantidadDisponible = Local.Buscar(solicitud.CodigoProducto)?.Disponible() ?? 0
        });

        if (aceptada)
        {
            DifundirExistencia(solicitud.CodigoProducto);
        }
        return true;
    }

    /// <summary>El pedido se confirmó: se descuenta definitivamente lo reservado (DEC-07).</summary>
    public bool AtenderConfirmacion(ConfirmacionPedido confirmacion)
    {
        string[] ids = confirmacion.IdsReserva ?? Array.Empty<string>();
        var aplicadas = new ListaArreglo<string>();
        var fallidas = new ListaArreglo<string>();

        for (int i = 0; i < ids.Length; i++)
        {
            Reserva? reserva = Local.BuscarReservaActiva(ids[i]);
            if (reserva is null || !Local.ConfirmarDescuento(ids[i]))
            {
                fallidas.Agregar(ids[i]);
                _registro("ADVERTENCIA",
                    $"[{_codigoSede}] Confirmación del pedido {confirmacion.IdPedido}: la reserva {ids[i]} no está activa (¿expiró?).");
                continue;
            }

            aplicadas.Agregar(ids[i]);
            DifundirExistencia(reserva.CodigoProducto, guardar: false);
        }

        if (aplicadas.Tamano > 0)
        {
            Guardar();
        }

        if (!string.IsNullOrWhiteSpace(confirmacion.SedeOrigen))
        {
            string motivo = fallidas.Tamano == 0
                ? "Confirmación aplicada."
                : $"{fallidas.Tamano} reserva(s) ya no estaban activas en {_codigoSede} (probablemente expiraron).";
            Publicar(new AcuseConfirmacion
            {
                SedeDestino = confirmacion.SedeOrigen,
                IdPedido = confirmacion.IdPedido,
                IdsAplicadas = aplicadas.AArreglo(),
                IdsFallidas = fallidas.AArreglo(),
                Motivo = motivo
            });
        }

        return true;
    }

    /// <summary>El pedido se canceló: las unidades vuelven al disponible.</summary>
    public bool AtenderLiberacion(LiberacionReserva liberacion)
    {
        Reserva? reserva = Local.BuscarReservaActiva(liberacion.IdReserva);
        if (reserva is null || !Local.LiberarReserva(liberacion.IdReserva))
        {
            _registro("INFO", $"[{_codigoSede}] Liberación de {liberacion.IdReserva}: la reserva ya no estaba activa.");
            return true;
        }

        Guardar();
        DifundirExistencia(reserva.CodigoProducto, guardar: false);
        return true;
    }

    /// <summary>Otra sede cambió su disponible de un producto.</summary>
    public bool AplicarActualizacion(ActualizacionInventario actualizacion)
    {
        ExistenciaDto? existencia = actualizacion.Existencia;
        if (existencia is null || string.IsNullOrWhiteSpace(existencia.Codigo))
        {
            _registro("ADVERTENCIA", $"[{_codigoSede}] Actualización de inventario sin datos desde {actualizacion.SedeOrigen}.");
            return true;
        }

        try
        {
            Global.ActualizarExistencia(actualizacion.SedeOrigen, existencia.Codigo, existencia.Cantidad, existencia.Version);
        }
        catch (ArgumentException ex)
        {
            _registro("ADVERTENCIA", $"[{_codigoSede}] Actualización inválida desde {actualizacion.SedeOrigen}: {ex.Message}");
        }
        return true;
    }

    /// <summary>Otra sede registró un producto nuevo: se agrega al catálogo y al inventario local con 0.</summary>
    public bool AplicarNuevoProducto(NuevoProducto nuevo)
    {
        if (IncorporarProducto(nuevo.Codigo, nuevo.Nombre, nuevo.Descripcion, nuevo.Categoria, nuevo.Precio))
        {
            Guardar();
        }
        return true;
    }

    /// <summary>Otra sede pide el inventario de esta: se le responde solo a ella.</summary>
    public bool AtenderSolicitudSincronizacion(SolicitudSincronizacion solicitud)
    {
        string destino = string.IsNullOrWhiteSpace(solicitud.SedeSolicitante) ? solicitud.SedeOrigen : solicitud.SedeSolicitante;
        Publicar(CrearRespuestaSincronizacion(destino));
        return true;
    }

    /// <summary>Inventario completo de otra sede (respuesta o anuncio al arrancar).</summary>
    public bool AplicarSincronizacion(RespuestaSincronizacion respuesta)
    {
        bool nuevos = false;
        ProductoDto[] productos = respuesta.Productos ?? Array.Empty<ProductoDto>();
        for (int i = 0; i < productos.Length; i++)
        {
            ProductoDto p = productos[i];
            if (p is not null && IncorporarProducto(p.Codigo, p.Nombre, p.Descripcion, p.Categoria, p.Precio))
            {
                nuevos = true;
            }
        }

        var existencias = new ListaArreglo<ExistenciaDto>();
        ExistenciaDto[] recibidas = respuesta.Existencias ?? Array.Empty<ExistenciaDto>();
        for (int i = 0; i < recibidas.Length; i++)
        {
            if (recibidas[i] is not null && !string.IsNullOrWhiteSpace(recibidas[i].Codigo) && recibidas[i].Cantidad >= 0)
            {
                existencias.Agregar(recibidas[i]);
            }
        }
        Global.ReemplazarDeSede(respuesta.SedeOrigen, existencias);

        if (nuevos)
        {
            Guardar();
        }
        _registro("INFO", $"[{_codigoSede}] Inventario de {respuesta.SedeOrigen} sincronizado ({existencias.Tamano} existencia(s)).");
        return true;
    }

    /// <summary>
    /// Respuesta a una reserva que pidió ESTA sede: se cierra el plazo y se recuerda para la demostración.
    /// Las reservas de pedidos las decide ServicioPedidos, que se encadena a este mismo manejador.
    /// </summary>
    public bool RegistrarRespuestaReserva(RespuestaReserva respuesta)
    {
        _mensajeria()?.CerrarReservaPendiente(respuesta.IdReserva);
        _respuestas.Agregar(respuesta);
        if (_respuestas.Tamano > MaximoRespuestasRecordadas)
        {
            _respuestas.Eliminar(_respuestas.Obtener(0));
        }
        return true;
    }

    // =====================================================================
    // DEMOSTRACIÓN DE RESERVAS ENTRE SEDES 
    // =====================================================================

    public RespuestaReserva[] UltimasRespuestas() => _respuestas.AArreglo();

    /// <summary>Confirma una reserva que otra sede aceptó: allá se descuenta el inventario.</summary>
    /// <returns>null si se envió; si no, el motivo.</returns>
    public string? ConfirmarReservaRemota(string idReserva)
    {
        RespuestaReserva? respuesta = BuscarRespuestaAceptada(idReserva);
        if (respuesta is null)
        {
            return $"No hay una reserva aceptada con id '{idReserva}'.";
        }

        Publicar(new ConfirmacionPedido
        {
            SedeDestino = respuesta.SedeOrigen,
            IdPedido = respuesta.IdPedido,
            IdsReserva = new[] { respuesta.IdReserva }
        });
        _respuestas.Eliminar(respuesta);
        return null;
    }

    /// <summary>Libera una reserva que otra sede aceptó: allá vuelve al disponible.</summary>
    /// <returns>null si se envió; si no, el motivo.</returns>
    public string? LiberarReservaRemota(string idReserva, string motivo)
    {
        RespuestaReserva? respuesta = BuscarRespuestaAceptada(idReserva);
        if (respuesta is null)
        {
            return $"No hay una reserva aceptada con id '{idReserva}'.";
        }

        Publicar(new LiberacionReserva
        {
            SedeDestino = respuesta.SedeOrigen,
            IdPedido = respuesta.IdPedido,
            IdReserva = respuesta.IdReserva,
            Motivo = string.IsNullOrWhiteSpace(motivo) ? "Cancelada desde la sede solicitante." : motivo
        });
        _respuestas.Eliminar(respuesta);
        return null;
    }

    // =====================================================================
    // CONSULTAS PARA LA INTERFAZ
    // =====================================================================

    public VistaItemInventario[] VistaInventarioLocal()
    {
        ItemInventario[] items = Local.ListarProductos().AArreglo();
        var vista = new VistaItemInventario[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            ItemInventario item = items[i];
            vista[i] = new VistaItemInventario
            {
                Codigo = item.Codigo,
                Nombre = item.Producto.Nombre,
                Categoria = item.Producto.Categoria,
                Precio = item.Producto.Precio,
                Cantidad = item.Cantidad,
                Reservada = item.CantidadReservada,
                Disponible = item.Disponible(),
                Version = item.Version
            };
        }
        return vista;
    }

    /// <summary>Catálogo global: todos los productos y su disponible en cada sede.</summary>
    public VistaExistenciaGlobal[] VistaCatalogoGlobal()
    {
        Producto[] productos = Catalogo.Listar().AArreglo();
        var vista = new VistaExistenciaGlobal[productos.Length];
        for (int i = 0; i < productos.Length; i++)
        {
            Producto producto = productos[i];
            ExistenciaGlobal? global = Global.ConsultarDisponibilidad(producto.Codigo);
            ExistenciaSede[] porSede = global?.PorSede.AArreglo() ?? Array.Empty<ExistenciaSede>();

            var sedes = new VistaExistenciaSede[porSede.Length];
            for (int j = 0; j < porSede.Length; j++)
            {
                sedes[j] = new VistaExistenciaSede { Sede = porSede[j].CodigoSede, Disponible = porSede[j].Cantidad };
            }

            vista[i] = new VistaExistenciaGlobal
            {
                Codigo = producto.Codigo,
                Nombre = producto.Nombre,
                Descripcion = producto.Descripcion,
                Categoria = producto.Categoria,
                Precio = producto.Precio,
                PorSede = sedes,
                Total = global?.Total() ?? 0
            };
        }
        return vista;
    }

    // =====================================================================
    // AUXILIARES
    // =====================================================================

    /// <summary>
    /// Versión con la que nace un item de esta sede: milisegundos desde 1970 según el reloj de la sede.
    /// Cada cambio sube la versión de 1 en 1 (SUP-05), mucho más lento que el reloj; por eso un item creado
    /// después (por ejemplo, tras borrar la carpeta datos/ de la sede) siempre supera a las versiones viejas
    /// que las demás sedes guardaron, y la regla de DEC-19 no lo ignora (SUP-11).
    /// </summary>
    private long VersionInicial()
    {
        DateTime ahora = _reloj.AhoraUtc;
        return ahora <= DateTime.UnixEpoch ? 0 : (long)(ahora - DateTime.UnixEpoch).TotalMilliseconds;
    }

    private bool IncorporarProducto(string codigo, string nombre, string descripcion, string categoria, double precio)
    {
        if (string.IsNullOrWhiteSpace(codigo) || Catalogo.Contiene(codigo))
        {
            return false;
        }

        try
        {
            var producto = new Producto(codigo, nombre, descripcion, categoria, precio);
            Catalogo.Agregar(producto);
            Local.AgregarProducto(producto, 0, VersionInicial());
            ActualizarGlobalPropio(producto.Codigo);
            return true;
        }
        catch (ArgumentException ex)
        {
            _registro("ADVERTENCIA", $"[{_codigoSede}] Producto recibido inválido ({codigo}): {ex.Message}");
            return false;
        }
    }

    private string MotivoRechazo(string codigo, int cantidad)
    {
        ItemInventario? item = Local.Buscar(codigo);
        return item is null
            ? $"El producto '{codigo}' no existe en la sede {_codigoSede}."
            : $"Disponible insuficiente en {_codigoSede}: se piden {cantidad} y hay {item.Disponible()}.";
    }

    private RespuestaReserva? BuscarRespuestaAceptada(string idReserva)
    {
        for (int i = 0; i < _respuestas.Tamano; i++)
        {
            RespuestaReserva respuesta = _respuestas.Obtener(i);
            if (respuesta.Aceptada && respuesta.IdReserva == idReserva)
            {
                return respuesta;
            }
        }
        return null;
    }

    private RespuestaSincronizacion CrearRespuestaSincronizacion(string sedeDestino)
    {
        Producto[] productos = Catalogo.Listar().AArreglo();
        var dtos = new ProductoDto[productos.Length];
        for (int i = 0; i < productos.Length; i++)
        {
            dtos[i] = new ProductoDto
            {
                Codigo = productos[i].Codigo,
                Nombre = productos[i].Nombre,
                Descripcion = productos[i].Descripcion,
                Categoria = productos[i].Categoria,
                Precio = productos[i].Precio
            };
        }

        return new RespuestaSincronizacion
        {
            SedeDestino = sedeDestino,
            Productos = dtos,
            Existencias = Local.ExportarExistencias().AArreglo()
        };
    }

    /// <summary>Actualiza la copia propia en el inventario global y avisa a las demás sedes.</summary>
    private void DifundirExistencia(string codigo, bool guardar = false)
    {
        ExistenciaDto? existencia = ActualizarGlobalPropio(codigo);
        if (existencia is null)
        {
            return;
        }
        if (guardar)
        {
            Guardar();
        }
        Publicar(new ActualizacionInventario { Existencia = existencia });
    }

    private ExistenciaDto? ActualizarGlobalPropio(string codigo)
    {
        ExistenciaDto? existencia = Local.ExistenciaDe(codigo);
        if (existencia is not null)
        {
            Global.ActualizarExistencia(_codigoSede, existencia.Codigo, existencia.Cantidad, existencia.Version);
        }
        return existencia;
    }

    private static int CantidadSemilla(SemillaInventario[] semilla, string codigo)
    {
        if (semilla is null)
        {
            return 0;
        }
        for (int i = 0; i < semilla.Length; i++)
        {
            if (semilla[i] is not null && semilla[i].Codigo == codigo)
            {
                return semilla[i].Cantidad < 0 ? 0 : semilla[i].Cantidad;
            }
        }
        return 0;
    }

    private void Publicar(Mensaje mensaje)
    {
        GestorMensajes? gestor = _mensajeria();
        if (gestor is null)
        {
            _registro("ADVERTENCIA", $"[{_codigoSede}] Mensajería no construida: no se envió {mensaje.GetType().Name}.");
            return;
        }
        gestor.Publicar(mensaje); // Si no hay broker, GestorMensajes lo registra y la sede sigue en modo autónomo.
    }
}

/// <summary>Cantidad inicial de un producto en una sede (config/semilla/inventario.json).</summary>
public sealed class SemillaInventario
{
    public string Sede { get; set; } = string.Empty;
    public string Codigo { get; set; } = string.Empty;
    public int Cantidad { get; set; }
}

public sealed class VistaItemInventario
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Categoria { get; set; } = string.Empty;
    public double Precio { get; set; }
    public int Cantidad { get; set; }
    public int Reservada { get; set; }
    public int Disponible { get; set; }
    public long Version { get; set; }
}

public sealed class VistaExistenciaSede
{
    public string Sede { get; set; } = string.Empty;
    public int Disponible { get; set; }
}

public sealed class VistaExistenciaGlobal
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string Categoria { get; set; } = string.Empty;
    public double Precio { get; set; }
    public VistaExistenciaSede[] PorSede { get; set; } = Array.Empty<VistaExistenciaSede>();
    public int Total { get; set; }
}
