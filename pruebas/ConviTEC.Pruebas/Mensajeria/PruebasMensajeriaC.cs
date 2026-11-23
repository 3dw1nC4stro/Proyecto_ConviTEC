using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Api.Mensajeria;
using ConviTEC.Dominio;
using Nucleo;
using Persistencia;

namespace ConviTEC.Pruebas.MensajeriaC;
///   1. Serialización del contrato (el campo tipo viaja y vuelve, los 8 tipos).
///   2. Deduplicación persistida (sobrevive al reinicio, tiene tope, tolera archivos corruptos).
///   3. Reglas de entrega del gestor (propio, duplicado, dirigido, inválido, fallos, candado).
///   4. Publicación (difusión, dirigida, modo autónomo, ids únicos).
///   5. Conversación completa entre dos sedes sin RabbitMQ (transporte en memoria).
///   6. Plazos de reserva (timeout con reloj simulado).
///   7. Adaptador del registro de procesados sobre archivo.
///   8. Nombres del contrato y tabla de manejadores.
///   9. Sede sin dominio conectado (no traba la cola).
///
/// <summary>
/// Verificaciones escritas por C para el bloque de mensajería. Antes estaban en el Program.cs de la API
/// (y reemplazaban el arranque de la sede); se movieron aquí sin cambiar su lógica.
/// Cada grupo se ejecuta como una prueba xUnit en <see cref="PruebasMensajeriaC"/>.
/// </summary>
internal static class VerificacionesMensajeria
{
    private static int _fallos;
    private static int _verificaciones;
    private static readonly string[] _eventos = new string[16384];
    private static int _eventosCantidad;
    private static readonly ISerializadorJson _serializadorArchivo = new SerializadorJson(new MapaTiposJson());

    private static string _detalleFallos = string.Empty;

    internal static int Fallos => _fallos;

    internal static int Verificaciones => _verificaciones;

    internal static string DetalleFallos => _detalleFallos;

    /// <summary>Pone los contadores en cero antes de cada grupo.</summary>
    internal static void Reiniciar()
    {
        _fallos = 0;
        _verificaciones = 0;
        _detalleFallos = string.Empty;
    }

    // =====================================================================================
    // 1. Serialización del contrato
    // =====================================================================================

    internal static void PruebasSerializacion()
    {
        Grupo("1. Serialización: el campo tipo viaja y vuelve (los 8 tipos del contrato)");

        SerializadorMensajes serializador = new SerializadorMensajes();

        string[] nombres =
        {
            "SOLICITUD_RESERVA", "RESPUESTA_RESERVA", "CONFIRMACION_PEDIDO", "LIBERACION_RESERVA",
            "ACTUALIZACION_INVENTARIO", "NUEVO_PRODUCTO", "SOLICITUD_SINCRONIZACION", "RESPUESTA_SINCRONIZACION"
        };

        string[] clases =
        {
            "SolicitudReserva", "RespuestaReserva", "ConfirmacionPedido", "LiberacionReserva",
            "ActualizacionInventario", "NuevoProducto", "SolicitudSincronizacion", "RespuestaSincronizacion"
        };

        Mensaje[] mensajes = LosOcho();

        for (int i = 0; i < mensajes.Length; i++)
        {
            Mensaje original = mensajes[i];
            string json = serializador.Serializar(original);

            Verificar(json.StartsWith("{\"tipo\":\"" + nombres[i] + "\"", StringComparison.Ordinal),
                nombres[i] + ": el JSON empieza con el discriminador tipo");

            int apariciones = 0;
            int desde = 0;
            while ((desde = json.IndexOf("\"tipo\"", desde, StringComparison.Ordinal)) >= 0)
            {
                apariciones++;
                desde += 6;
            }

            Verificar(apariciones == 1, nombres[i] + ": el discriminador aparece una sola vez");

            Mensaje copia = serializador.Deserializar(json);

            Verificar(copia.GetType().Name == clases[i], nombres[i] + ": vuelve como " + clases[i]);
            Verificar(copia.Tipo == (TipoMensaje)i, nombres[i] + ": la propiedad Tipo coincide con el enum");
            Verificar(copia.IdMensaje == original.IdMensaje, nombres[i] + ": conserva idMensaje");
            Verificar(copia.SedeOrigen == original.SedeOrigen && copia.SedeDestino == original.SedeDestino,
                nombres[i] + ": conserva sede de origen y destino");
            Verificar(copia.Timestamp == original.Timestamp, nombres[i] + ": conserva la marca de tiempo");
        }

        NuevoProducto producto = (NuevoProducto)serializador.Deserializar(serializador.Serializar(mensajes[5]));
        Verificar(producto.Codigo == "P-9" && producto.Nombre == "Taza" && producto.Precio == 3.5 && producto.Categoria == "Hogar",
            "NUEVO_PRODUCTO: conserva codigo, nombre, precio y categoria");

        RespuestaSincronizacion sincronizacion = (RespuestaSincronizacion)serializador.Deserializar(serializador.Serializar(mensajes[7]));
        Verificar(sincronizacion.Existencias.Length == 2 && sincronizacion.Existencias[1].Cantidad == 4,
            "RESPUESTA_SINCRONIZACION: conserva el arreglo de existencias");
        Verificar(sincronizacion.Productos.Length == 1 && sincronizacion.Productos[0].Codigo == "P-1",
            "RESPUESTA_SINCRONIZACION: conserva el arreglo de productos");

        ConfirmacionPedido confirmacion = (ConfirmacionPedido)serializador.Deserializar(serializador.Serializar(mensajes[2]));
        Verificar(confirmacion.IdsReserva.Length == 2 && confirmacion.IdsReserva[1] == "R-2",
            "CONFIRMACION_PEDIDO: conserva el arreglo de reservas");

        string tipoAlFinal = "{\"idMensaje\":\"X-1\",\"sedeOrigen\":\"LIB\",\"codigo\":\"P-2\",\"nombre\":\"Vaso\",\"precio\":1.5,\"tipo\":\"NUEVO_PRODUCTO\"}";
        Verificar(serializador.Deserializar(tipoAlFinal) is NuevoProducto leidoFinal && leidoFinal.Codigo == "P-2",
            "tipo al final del objeto: se lee igual (el orden no importa)");

        string tipoMinusculas = "{\"TIPO\":\"nuevo_producto\",\"idMensaje\":\"X-2\",\"codigo\":\"P-3\"}";
        Verificar(serializador.Deserializar(tipoMinusculas) is NuevoProducto,
            "tipo en minúsculas y con otra caja: se acepta");

        string conBom = "\uFEFF  " + tipoAlFinal + "  ";
        Verificar(serializador.Deserializar(conBom) is NuevoProducto, "tolera BOM y espacios al inicio y al final");

        string numerosComoTexto = "{\"tipo\":\"SOLICITUD_RESERVA\",\"idMensaje\":\"X-3\",\"cantidad\":\"12\"}";
        Verificar(serializador.Deserializar(numerosComoTexto) is SolicitudReserva solicitud && solicitud.Cantidad == 12,
            "lee números enviados como texto (cantidad)");

        string sobrantes = "{\"tipo\":\"NUEVO_PRODUCTO\",\"idMensaje\":\"X-4\",\"codigo\":\"P-4\",\"campoDelFuturo\":true}";
        Verificar(serializador.Deserializar(sobrantes) is NuevoProducto futuro && futuro.Codigo == "P-4",
            "ignora campos que no conoce (contrato extensible)");

        string soloTipo = "{\"tipo\":\"NUEVO_PRODUCTO\"}";
        Verificar(serializador.Deserializar(soloTipo) is NuevoProducto incompleto && incompleto.Codigo == string.Empty,
            "campos opcionales ausentes: quedan con su valor por defecto, sin excepción");

        Falla(serializador, "{\"idMensaje\":\"X\"}", "campo obligatorio",
            "sin tipo: se rechaza indicando el campo obligatorio");
        Falla(serializador, "{\"tipo\":\"PRODUCTO_INEXISTENTE\",\"idMensaje\":\"X\"}", "no está registrado",
            "tipo desconocido: se rechaza");
        Falla(serializador, "{\"tipo\":5,\"idMensaje\":\"X\"}", "debe ser texto",
            "tipo numérico: se rechaza");
        Falla(serializador, "{\"tipo\":\"   \",\"idMensaje\":\"X\"}", "vacío",
            "tipo vacío: se rechaza");
        Falla(serializador, "{esto no es json", "no se pudo interpretar",
            "JSON roto: se rechaza");
        Falla(serializador, "[1,2,3]", "objeto JSON",
            "raíz que no es objeto: se rechaza");
        Falla(serializador, "", "vacío",
            "texto vacío: se rechaza");

        try
        {
            serializador.Serializar(null!);
            Verificar(false, "serializar null lanza ArgumentNullException");
        }
        catch (ArgumentNullException)
        {
            Verificar(true, "serializar null lanza ArgumentNullException");
        }

        bool intento = serializador.IntentarDeserializar("nada de nada", out Mensaje? malo, out string motivo);
        Verificar(!intento && malo is null && motivo.Length > 0,
            "IntentarDeserializar devuelve false con motivo en vez de lanzar");

        bool intentoBueno = serializador.IntentarDeserializar(tipoAlFinal, out Mensaje? bueno, out _);
        Verificar(intentoBueno && bueno is not null, "IntentarDeserializar devuelve true con un mensaje válido");
    }

    private static Mensaje[] LosOcho()
    {
        return new Mensaje[]
        {
            new SolicitudReserva
            {
                IdMensaje = "M-0", SedeOrigen = "SJO", SedeDestino = "ALA",
                IdPedido = "PED-1", IdReserva = "R-1", CodigoProducto = "P-1", Cantidad = 3
            },
            new RespuestaReserva
            {
                IdMensaje = "M-1", SedeOrigen = "ALA", SedeDestino = "SJO",
                IdPedido = "PED-1", IdReserva = "R-1", Aceptada = true, Motivo = string.Empty, CantidadDisponible = 7
            },
            new ConfirmacionPedido
            {
                IdMensaje = "M-2", SedeOrigen = "SJO", SedeDestino = "ALA",
                IdPedido = "PED-1", IdsReserva = new[] { "R-1", "R-2" }
            },
            new LiberacionReserva
            {
                IdMensaje = "M-3", SedeOrigen = "LIB", SedeDestino = "SJO",
                IdPedido = "PED-2", IdReserva = "R-9", Motivo = "timeout"
            },
            new ActualizacionInventario
            {
                IdMensaje = "M-4", SedeOrigen = "LIM", SedeDestino = string.Empty,
                Existencia = new ExistenciaDto { Codigo = "P-1", Cantidad = 9, Version = 4 }
            },
            new NuevoProducto
            {
                IdMensaje = "M-5", SedeOrigen = "SJO", SedeDestino = string.Empty,
                Codigo = "P-9", Nombre = "Taza", Descripcion = "Cerámica", Categoria = "Hogar", Precio = 3.5
            },
            new SolicitudSincronizacion
            {
                IdMensaje = "M-6", SedeOrigen = "ALA", SedeDestino = string.Empty, SedeSolicitante = "ALA"
            },
            new RespuestaSincronizacion
            {
                IdMensaje = "M-7", SedeOrigen = "LIB", SedeDestino = "ALA",
                Existencias = new[]
                {
                    new ExistenciaDto { Codigo = "P-1", Cantidad = 5, Version = 1 },
                    new ExistenciaDto { Codigo = "P-2", Cantidad = 4, Version = 2 }
                },
                Productos = new[]
                {
                    new ProductoDto { Codigo = "P-1", Nombre = "Taza", Descripcion = string.Empty, Categoria = "Hogar", Precio = 3.5 }
                }
            }
        };
    }

    private static void Falla(SerializadorMensajes serializador, string json, string fragmento, string descripcion)
    {
        try
        {
            serializador.Deserializar(json);
            Verificar(false, descripcion + " (no lanzó excepción)");
        }
        catch (FormatoMensajeInvalidoException ex)
        {
            bool coincide = ex.Message.Contains(fragmento, StringComparison.OrdinalIgnoreCase);
            Verificar(coincide, descripcion + (coincide ? "" : " -> motivo: " + ex.Message));
        }
    }

    // =====================================================================================
    // 2. Deduplicación persistida
    // =====================================================================================

    internal static void PruebasDeduplicacion(string carpeta)
    {
        Grupo("2. Deduplicación persistida: sobrevive al reinicio y no crece sin control");

        string ruta = Ruta(carpeta, "dedup");

        RegistroDeduplicacion registro = new RegistroDeduplicacion(
            new RegistroProcesadosArchivo(ruta, _serializadorArchivo, registro: Log), Log);

        registro.Cargar();
        Verificar(registro.Cantidad == 0, "archivo ausente: arranca con 0 recordados");
        Verificar(!registro.YaProcesado("ID-1"), "un id nunca visto no figura como procesado");

        Verificar(registro.RegistrarProcesado("ID-1"), "registrar un id nuevo devuelve true");
        Verificar(!registro.RegistrarProcesado("ID-1"), "registrar el mismo id devuelve false");
        Verificar(registro.Cantidad == 1, "no se duplica en memoria");
        Verificar(File.Exists(ruta), "se creó mensajesProcesados.json");
        Verificar(!File.Exists(ruta + ".tmp"), "no quedó ningún .tmp (escritura atómica)");
        Verificar(File.ReadAllText(ruta).Contains("ID-1", StringComparison.Ordinal), "el id quedó escrito en disco");

        RegistroDeduplicacion trasReinicio = new RegistroDeduplicacion(
            new RegistroProcesadosArchivo(ruta, _serializadorArchivo), Log);

        trasReinicio.Cargar();
        Verificar(trasReinicio.YaProcesado("ID-1"), "tras reiniciar (nueva instancia) el id se reconoce");
        Verificar(trasReinicio.Cantidad == 1, "se cargó exactamente lo guardado");

        Verificar(registro.RegistrarProcesado(""), "un id vacío no se registra (devuelve true sin efecto)");
        Verificar(registro.Cantidad == 1, "el id vacío no ocupa lugar");

        string rutaChica = Ruta(carpeta, "dedup-chica");
        RegistroDeduplicacion chica = new RegistroDeduplicacion(
            new RegistroProcesadosArchivo(rutaChica, _serializadorArchivo), Log, capacidad: 16);

        chica.Cargar();
        for (int i = 0; i < 40; i++)
        {
            chica.RegistrarProcesado("T-" + i);
        }

        Verificar(chica.Cantidad == 16, "el registro se limita a la capacidad: " + chica.Cantidad);
        Verificar(chica.YaProcesado("T-39"), "conserva el más reciente");
        Verificar(!chica.YaProcesado("T-23"), "descartó el más antiguo que salió de la ventana");

        string rutaDepurar = Ruta(carpeta, "dedup-depurar");
        RegistroDeduplicacion depurable = new RegistroDeduplicacion(
            new RegistroProcesadosArchivo(rutaDepurar, _serializadorArchivo), Log);

        depurable.Cargar();
        for (int i = 0; i < 10; i++)
        {
            depurable.RegistrarProcesado("D-" + i);
        }

        int eliminados = depurable.Depurar(4);
        Verificar(eliminados == 6, "Depurar(4) informa 6 descartados: " + eliminados);
        Verificar(depurable.Cantidad == 4 && depurable.YaProcesado("D-9") && !depurable.YaProcesado("D-5"),
            "quedan los 4 últimos");

        RegistroDeduplicacion depuradoRecargado = new RegistroDeduplicacion(
            new RegistroProcesadosArchivo(rutaDepurar, _serializadorArchivo), Log);

        depuradoRecargado.Cargar();
        Verificar(depuradoRecargado.Cantidad == 4, "la depuración también se guardó en disco");

        depurable.Limpiar();
        Verificar(depurable.Cantidad == 0, "Limpiar deja el registro vacío");
        Verificar(File.ReadAllText(rutaDepurar).Trim() == "[]", "el archivo queda como arreglo vacío");

        string rutaRota = Ruta(carpeta, "dedup-rota");
        File.WriteAllText(rutaRota, "{esto no es json");

        RegistroDeduplicacion rota = new RegistroDeduplicacion(
            new RegistroProcesadosArchivo(rutaRota, _serializadorArchivo), Log);

        rota.Cargar();
        Verificar(File.Exists(rutaRota + ".corrupto"), "el archivo corrupto se conserva como .corrupto");
        Verificar(rota.Cantidad == 0, "la sede arranca con deduplicación vacía en vez de caerse");

        RegistroDeduplicacion concurrente = new RegistroDeduplicacion(null, Log, capacidad: 512);
        Task[] hilos = new Task[8];

        for (int t = 0; t < hilos.Length; t++)
        {
            int baseIndice = t * 25;
            hilos[t] = Task.Run(() =>
            {
                for (int i = 0; i < 25; i++)
                {
                    concurrente.RegistrarProcesado("C-" + (baseIndice + i));
                }
            });
        }

        bool terminaron = Task.WaitAll(hilos, TimeSpan.FromSeconds(20));
        Verificar(terminaron, "200 registros en 8 hilos terminan sin bloqueo");
        Verificar(concurrente.Cantidad == 200, "no se perdió ningún id: " + concurrente.Cantidad);
        Verificar(concurrente.YaProcesado("C-0") && concurrente.YaProcesado("C-199"), "quedan el primero y el último");

        string rutaConcurrente = Ruta(carpeta, "dedup-concurrente");
        RegistroDeduplicacion conArchivo = new RegistroDeduplicacion(
            new RegistroProcesadosArchivo(rutaConcurrente, _serializadorArchivo), Log);

        conArchivo.Cargar();
        Task[] conDisco = new Task[20];

        for (int t = 0; t < conDisco.Length; t++)
        {
            int baseIndice = t * 5;
            conDisco[t] = Task.Run(() =>
            {
                for (int i = 0; i < 5; i++)
                {
                    conArchivo.RegistrarProcesado("K-" + (baseIndice + i));
                }
            });
        }

        bool fin = Task.WaitAll(conDisco, TimeSpan.FromSeconds(30));
        Verificar(fin, "100 registros con persistencia terminan sin bloqueo");
        Verificar(conArchivo.Cantidad == 100, "en memoria quedan los 100");
        Verificar(File.Exists(rutaConcurrente) && !File.Exists(rutaConcurrente + ".tmp"),
            "el archivo quedó escrito y sin .tmp");

        RegistroDeduplicacion recargadoConcurrente = new RegistroDeduplicacion(
            new RegistroProcesadosArchivo(rutaConcurrente, _serializadorArchivo), Log);

        recargadoConcurrente.Cargar();
        Verificar(recargadoConcurrente.Cantidad > 0,
            "el archivo se puede releer tras la escritura concurrente: " + recargadoConcurrente.Cantidad + " ids");
    }

    // =====================================================================================
    // 3. Reglas de entrega del gestor
    // =====================================================================================

    internal static async Task PruebasReglasDeEntrega(string carpeta)
    {
        Grupo("3. Reglas de entrega del gestor");

        MensajeroFalso transporte = new MensajeroFalso();
        Nodo sjo = CrearNodo("SJO", Ruta(carpeta, "reglas"), transporte);
        await sjo.Gestor.ConectarAsync();

        string producto = "{\"tipo\":\"NUEVO_PRODUCTO\",\"codigo\":\"P-100\",\"nombre\":\"Taza\",\"precio\":3.5,\"idMensaje\":\"ID-1\",\"sedeOrigen\":\"ALA\",\"sedeDestino\":\"\"}";

        await sjo.Gestor.ProcesarEntregaAsync(Entrega(producto));
        Verificar(sjo.Total == 1, "un mensaje válido se aplica al dominio");
        Verificar(sjo.AplicadosPorTipo[(int)TipoMensaje.NUEVO_PRODUCTO] == 1, "se aplicó el manejador del tipo correcto");
        Verificar(transporte.Confirmadas == 1, "se confirma al broker");
        Verificar(sjo.Dedup.YaProcesado("ID-1"), "el id queda en la deduplicación");

        await sjo.Gestor.ProcesarEntregaAsync(Entrega(producto));
        Verificar(sjo.Total == 1, "el duplicado no vuelve a aplicarse");
        Verificar(sjo.Gestor.ObtenerResumen().Duplicados == 1, "se contó como duplicado");

        await sjo.Gestor.ProcesarEntregaAsync(Entrega(producto, reentrega: true));
        Verificar(sjo.Gestor.ObtenerResumen().Duplicados == 2, "una reentrega marcada por el broker también se descarta");

        string propio = producto.Replace("ID-1", "ID-2", StringComparison.Ordinal)
            .Replace("\"sedeOrigen\":\"ALA\"", "\"sedeOrigen\":\"SJO\"", StringComparison.Ordinal);

        await sjo.Gestor.ProcesarEntregaAsync(Entrega(propio, "ALA"));
        Verificar(sjo.Total == 1, "la difusión propia no se aplica");
        Verificar(sjo.Gestor.ObtenerResumen().DifusionesPropias == 1, "se contó como difusión propia");

        string aOtraSede = "{\"tipo\":\"NUEVO_PRODUCTO\",\"codigo\":\"P-2\",\"idMensaje\":\"ID-3\",\"sedeOrigen\":\"ALA\",\"sedeDestino\":\"LIB\"}";
        await sjo.Gestor.ProcesarEntregaAsync(Entrega(aOtraSede));
        Verificar(sjo.Total == 1, "un mensaje dirigido a otra sede no se aplica");
        Verificar(sjo.Gestor.ObtenerResumen().Rechazados == 1, "se cuenta como rechazado");
        Verificar(!sjo.Dedup.YaProcesado("ID-3"), "no se marca como procesado (puede llegar a su destino)");

        string aMiSede = aOtraSede
            .Replace("\"sedeDestino\":\"LIB\"", "\"sedeDestino\":\"SJO\"", StringComparison.Ordinal)
            .Replace("ID-3", "ID-4", StringComparison.Ordinal);

        await sjo.Gestor.ProcesarEntregaAsync(Entrega(aMiSede));
        Verificar(sjo.Total == 2, "un mensaje dirigido a esta sede sí se aplica");

        await sjo.Gestor.ProcesarEntregaAsync(Entrega("no-json"));
        Verificar(sjo.Gestor.ObtenerResumen().Rechazados == 2, "un mensaje ilegible se rechaza");
        Verificar(EnLog("formato inválido"), "se deja constancia en el registro");
        Verificar(transporte.Rechazadas == 1, "se rechaza la entrega (no se reencola)");

        await sjo.Gestor.ProcesarEntregaAsync(Entrega("{\"idMensaje\":\"ID-5\"}"));
        Verificar(sjo.Gestor.ObtenerResumen().Rechazados == 3, "un mensaje sin tipo se rechaza");
        Verificar(EnLog("campo obligatorio"), "el motivo menciona el campo obligatorio");

        int recibidosAntes = sjo.Gestor.ObtenerResumen().Recibidos;
        await sjo.Gestor.ProcesarEntregaAsync(null!);
        Verificar(sjo.Gestor.ObtenerResumen().Recibidos == recibidosAntes, "una entrega nula no cuenta ni rompe");

        RegistroManejadores vacio = new RegistroManejadores();
        RegistroDeduplicacion dedupVacia = new RegistroDeduplicacion(null, Log);
        MensajeroFalso transporteVacio = new MensajeroFalso();
        GestorMensajes sinManejador = new GestorMensajes("ALA", transporteVacio, new SerializadorMensajes(),
            dedupVacia, vacio, new RelojSistema(), Log, new object());

        await sinManejador.ConectarAsync();

        string huerfano = "{\"tipo\":\"NUEVO_PRODUCTO\",\"idMensaje\":\"ID-6\",\"sedeOrigen\":\"SJO\"}";
        await sinManejador.ProcesarEntregaAsync(Entrega(huerfano, "SJO"));
        Verificar(transporteVacio.Confirmadas == 1, "sin manejador se confirma para no trabar la cola");
        Verificar(sinManejador.ObtenerResumen().Rechazados == 1, "se registra como rechazado");
        Verificar(dedupVacia.YaProcesado("ID-6"), "se marca como procesado para no repetirlo");

        await sinManejador.ProcesarEntregaAsync(Entrega(huerfano, "SJO"));
        Verificar(sinManejador.ObtenerResumen().Duplicados == 1, "el segundo intento se ve como duplicado");

        Nodo fallador = CrearNodo("LIB", Ruta(carpeta, "reglas-false"));
        fallador.Manejadores.AlRegistrarProductoNuevo = _ => false;
        await fallador.Gestor.ConectarAsync();

        string fallido = "{\"tipo\":\"NUEVO_PRODUCTO\",\"codigo\":\"P-7\",\"idMensaje\":\"ID-7\",\"sedeOrigen\":\"SJO\"}";
        await fallador.Gestor.ProcesarEntregaAsync(Entrega(fallido, "SJO"));
        Verificar(fallador.Gestor.ObtenerResumen().Fallos == 1, "un manejador que devuelve false cuenta como fallo");

        await fallador.Gestor.ProcesarEntregaAsync(Entrega(fallido, "SJO"));
        Verificar(fallador.Gestor.ObtenerResumen().Fallos == 2, "el reintento vuelve a intentar aplicarlo (no se marcó como procesado)");

        Nodo explosivo = CrearNodo("LIM", Ruta(carpeta, "reglas-throw"));
        explosivo.Manejadores.AlRegistrarProductoNuevo = _ => throw new InvalidOperationException("el dominio respondió con error");
        await explosivo.Gestor.ConectarAsync();

        await explosivo.Gestor.ProcesarEntregaAsync(
            Entrega("{\"tipo\":\"NUEVO_PRODUCTO\",\"idMensaje\":\"ID-8\",\"sedeOrigen\":\"SJO\"}", "SJO"));
        Verificar(explosivo.Gestor.ObtenerResumen().Fallos == 1, "una excepción del manejador se cuenta como fallo");
        Verificar(EnLog("el dominio respondió con error"), "el error queda en el registro con su motivo");

        explosivo.Manejadores.AlRegistrarProductoNuevo = _ => true;
        await explosivo.Gestor.ProcesarEntregaAsync(
            Entrega("{\"tipo\":\"NUEVO_PRODUCTO\",\"idMensaje\":\"ID-9\",\"sedeOrigen\":\"SJO\"}", "SJO"));
        ResumenMensajeria trasElFallo = explosivo.Gestor.ObtenerResumen();
        Verificar(trasElFallo.Aplicados == 1 && trasElFallo.Fallos == 1,
            "la sede sigue procesando después de un fallo (el siguiente mensaje se aplica)");

        bool dentroDelCandado = false;
        Nodo candadoNodo = CrearNodo("SJO", Ruta(carpeta, "reglas-candado"));
        candadoNodo.Manejadores.AlRegistrarProductoNuevo = _ =>
        {
            dentroDelCandado = Monitor.IsEntered(candadoNodo.Candado);
            return true;
        };

        await candadoNodo.Gestor.ConectarAsync();
        await candadoNodo.Gestor.ProcesarEntregaAsync(
            Entrega("{\"tipo\":\"NUEVO_PRODUCTO\",\"idMensaje\":\"ID-10\",\"sedeOrigen\":\"ALA\"}"));

        Verificar(dentroDelCandado, "el manejador se ejecuta con el candado de la sede tomado");

        bool libre = Monitor.TryEnter(candadoNodo.Candado, 0);
        if (libre)
        {
            Monitor.Exit(candadoNodo.Candado);
        }

        Verificar(libre, "el candado se libera al terminar (no queda trabado)");

        Nodo concurrente = CrearNodo("SJO", Ruta(carpeta, "reglas-concurrente"));
        await concurrente.Gestor.ConectarAsync();

        const int mensajes = 30;
        Task[] mezcla = new Task[mensajes * 2];

        for (int i = 0; i < mensajes; i++)
        {
            int indice = i;
            mezcla[i] = Task.Run(async () =>
            {
                string json = "{\"tipo\":\"NUEVO_PRODUCTO\",\"codigo\":\"P-" + indice +
                              "\",\"idMensaje\":\"CONC-" + indice + "\",\"sedeOrigen\":\"ALA\"}";
                await concurrente.Gestor.ProcesarEntregaAsync(Entrega(json));
            });

            mezcla[mensajes + i] = Task.Run(() =>
            {
                lock (concurrente.Candado)
                {
                    _ = 0;
                }
            });
        }

        bool sinDeadlock = Task.WaitAll(mezcla, TimeSpan.FromSeconds(30));
        Verificar(sinDeadlock, "60 operaciones concurrentes (mensajes + peticiones) terminan sin deadlock");
        Verificar(concurrente.Total == mensajes, "se aplicaron los 30 mensajes: " + concurrente.Total);
        Verificar(concurrente.Dedup.Cantidad == mensajes, "la deduplicación registró los 30 ids");
    }

    // =====================================================================================
    // 4. Publicación
    // =====================================================================================

    internal static async Task PruebasPublicacion(string carpeta)
    {
        Grupo("4. Publicación: difusión, dirigida y modo autónomo");

        MensajeroFalso transporte = new MensajeroFalso();
        Nodo sjo = CrearNodo("SJO", Ruta(carpeta, "publicacion"), transporte);

        FabricaMensajes fabrica = new FabricaMensajes("SJO", new RelojSistema());
        NuevoProducto producto = fabrica.NuevoProducto("P-1", "Taza", "Cerámica", "Hogar", 3.5);

        bool publicadoSinConexion = await sjo.Gestor.PublicarAsync(producto);
        Verificar(!publicadoSinConexion, "sin conexión la publicación se omite (modo autónomo)");
        Verificar(sjo.Gestor.ObtenerResumen().Omitidos == 1, "se cuenta como omitida");
        Verificar(transporte.Publicados == 0, "no salió nada al transporte");

        await sjo.Gestor.ConectarAsync();

        bool publicado = await sjo.Gestor.PublicarAsync(producto);
        Verificar(publicado, "con conexión la difusión se publica");
        Verificar(sjo.Gestor.ObtenerResumen().Publicados == 1, "se cuenta como publicada");
        Verificar(transporte.Publicados == 1 && transporte.Clave(0) == "difusion.SJO", "usa la clave de difusión de la sede");
        Verificar(transporte.Texto(0).Contains("\"tipo\":\"NUEVO_PRODUCTO\"", StringComparison.Ordinal),
            "el JSON publicado lleva el campo tipo");
        Verificar(transporte.Texto(0).TrimStart().StartsWith("{\"tipo\"", StringComparison.Ordinal),
            "el campo tipo va como primera propiedad");

        SolicitudReserva solicitud = fabrica.SolicitudReserva("LIB", "PED-9", "R-9", "P-1", 2);
        await sjo.Gestor.PublicarAsync(solicitud);
        Verificar(transporte.Publicados == 2 && transporte.Clave(1) == "sede.LIB",
            "un mensaje dirigido usa la clave de la sede destino");

        NuevoProducto incompleto = new NuevoProducto { Codigo = "P-2", Nombre = "Vaso", SedeOrigen = "ALA" };
        await sjo.Gestor.PublicarAsync(incompleto);

        Verificar(incompleto.IdMensaje.StartsWith("SJO-", StringComparison.Ordinal),
            "se generó el id con el prefijo de la sede: " + incompleto.IdMensaje);
        Verificar(incompleto.SedeOrigen == "SJO", "la sede de origen se corrige a la emisora real");
        Verificar(incompleto.Timestamp != default, "se completó la marca de tiempo");

        string[] ids = new string[500];
        Parallel.For(0, ids.Length, i => { ids[i] = sjo.Gestor.NuevoIdMensaje(); });

        bool unicos = true;
        for (int i = 1; i < ids.Length && unicos; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (string.Equals(ids[i], ids[j], StringComparison.Ordinal))
                {
                    unicos = false;
                    break;
                }
            }
        }

        Verificar(unicos, "500 ids generados en paralelo son únicos");
    }

    // =====================================================================================
    // 5. Conversación entre dos sedes con transporte en memoria
    // =====================================================================================

    internal static async Task PruebasDosSedes(string carpeta)
    {
        Grupo("5. Conversación completa entre sedes (transporte en memoria, sin RabbitMQ)");

        MensajeroEnMemoria traficoSjo = new MensajeroEnMemoria("SJO", Log);
        MensajeroEnMemoria traficoAla = new MensajeroEnMemoria("ALA", Log);
        MensajeroEnMemoria traficoLib = new MensajeroEnMemoria("LIB", Log);

        Nodo sjo = CrearNodo("SJO", Ruta(carpeta, "dos-sedes-sjo"), traficoSjo);
        Nodo ala = CrearNodo("ALA", Ruta(carpeta, "dos-sedes-ala"), traficoAla);
        Nodo lib = CrearNodo("LIB", Ruta(carpeta, "dos-sedes-lib"), traficoLib);

        traficoSjo.EngancharDifusion(async (emisora, texto) =>
        {
            string clave = RegistroMensajes.ClaveDifusionDe(emisora);
            await ala.Gestor.ProcesarEntregaAsync(new EntregaRecibida(texto, clave, emisora, false, 1, null));
            await lib.Gestor.ProcesarEntregaAsync(new EntregaRecibida(texto, clave, emisora, false, 1, null));
        });

        traficoSjo.EngancharSede((destino, texto) => destino == "LIB"
            ? lib.Gestor.ProcesarEntregaAsync(new EntregaRecibida(texto, RegistroMensajes.ClaveSede(destino), "SJO", false, 1, null))
            : Task.CompletedTask);

        traficoLib.EngancharSede((destino, texto) => destino == "SJO"
            ? sjo.Gestor.ProcesarEntregaAsync(new EntregaRecibida(texto, RegistroMensajes.ClaveSede(destino), "LIB", false, 1, null))
            : Task.CompletedTask);

        await sjo.Gestor.ConectarAsync();
        await ala.Gestor.ConectarAsync();
        await lib.Gestor.ConectarAsync();

        FabricaMensajes fabricaSjo = new FabricaMensajes("SJO", new RelojSistema());
        NuevoProducto producto = fabricaSjo.NuevoProducto("P-500", "Yerba", "1 kg", "Almacén", 2500);

        bool salio = await sjo.Gestor.PublicarAsync(producto);
        Verificar(salio, "SJO publica el producto nuevo");
        Verificar(traficoSjo.Enviados.Length == 1, "salió un mensaje por difusión");
        Verificar(ala.Total == 1 && ala.AplicadosPorTipo[(int)TipoMensaje.NUEVO_PRODUCTO] == 1,
            "ALA lo aplicó una vez");
        Verificar(lib.Total == 1 && lib.AplicadosPorTipo[(int)TipoMensaje.NUEVO_PRODUCTO] == 1,
            "LIB también lo aplicó (difusión a todas las demás sedes)");
        Verificar(traficoSjo.Enviados[0].StartsWith("difusion.SJO|", StringComparison.Ordinal),
            "la difusión sale con la clave difusion.SJO");

        string texto = TextoDe(traficoSjo.Enviados[0]);
        await ala.Gestor.ProcesarEntregaAsync(new EntregaRecibida(texto, "difusion.SJO", "SJO", true, 2, null));
        Verificar(ala.Total == 1, "la reentrega del mismo mensaje no se vuelve a aplicar");
        Verificar(ala.Gestor.ObtenerResumen().Duplicados == 1, "se contó como duplicado en ALA");

        SolicitudReserva solicitud = fabricaSjo.SolicitudReserva("LIB", "PED-1", "R-1", "P-500", 4);
        await sjo.Gestor.PublicarAsync(solicitud);

        Verificar(lib.Total == 2, "LIB recibió la solicitud de reserva");
        Verificar(lib.AplicadosPorTipo[(int)TipoMensaje.SOLICITUD_RESERVA] == 1, "LIB aplicó SOLICITUD_RESERVA");
        Verificar(ala.AplicadosPorTipo[(int)TipoMensaje.SOLICITUD_RESERVA] == 0,
            "ALA no recibió un mensaje dirigido a LIB");

        FabricaMensajes fabricaLib = new FabricaMensajes("LIB", new RelojSistema());
        RespuestaReserva respuesta = fabricaLib.RespuestaReserva("SJO", "PED-1", "R-1", true, string.Empty, 10);
        await lib.Gestor.PublicarAsync(respuesta);

        Verificar(sjo.AplicadosPorTipo[(int)TipoMensaje.RESPUESTA_RESERVA] == 1,
            "SJO recibió la respuesta de la reserva (conversación completa de ida y vuelta)");
        Verificar(sjo.Gestor.ObtenerResumen().Duplicados == 0, "sin falsos duplicados en la conversación");
        Verificar(sjo.Dedup.YaProcesado(respuesta.IdMensaje), "SJO registró el id de la respuesta");
    }

    private static string TextoDe(string enviado)
    {
        int separador = enviado.IndexOf('|');
        return separador < 0 ? enviado : enviado.Substring(separador + 1);
    }

    // =====================================================================================
    // 6. Plazos de reserva
    // =====================================================================================

    internal static void PruebasReservasPendientes(string carpeta)
    {
        Grupo("6. Plazos de reserva (timeout con reloj simulado)");

        RelojSimulado reloj = new RelojSimulado(new DateTime(2026, 11, 22, 10, 0, 0, DateTimeKind.Utc));
        Nodo sjo = CrearNodo("SJO", Ruta(carpeta, "reservas"), new MensajeroFalso(), reloj,
            timeoutReserva: TimeSpan.FromSeconds(60));

        sjo.Gestor.RegistrarReservaPendiente("R-1", "PED-1", "ALA", reloj.AhoraUtc, 3);
        ReservaPendiente[] pendientes = sjo.Gestor.ObtenerReservasPendientes();

        Verificar(pendientes.Length == 1, "la reserva queda pendiente");
        Verificar(pendientes[0].VenceUtc == reloj.AhoraUtc.AddSeconds(60), "el vencimiento es emisión + 60 s");
        Verificar(pendientes[0].Cantidad == 3 && pendientes[0].SedeProveedora == "ALA", "conserva cantidad y proveedora");
        Verificar(sjo.Gestor.RevisarVencidas().Length == 0, "antes del plazo no vence nada");

        reloj.Avanzar(TimeSpan.FromSeconds(59));
        Verificar(sjo.Gestor.RevisarVencidas().Length == 0, "a los 59 s todavía no venció");

        reloj.Avanzar(TimeSpan.FromSeconds(2));
        ReservaPendiente[] vencidas = sjo.Gestor.RevisarVencidas();

        Verificar(vencidas.Length == 1 && vencidas[0].IdReserva == "R-1", "a los 61 s vence y se informa");
        Verificar(sjo.Gestor.ObtenerResumen().TimeoutsReserva == 1, "se cuenta el timeout");
        Verificar(sjo.Gestor.ObtenerReservasPendientes().Length == 0, "la vencida sale de la lista");
        Verificar(!sjo.Gestor.CerrarReservaPendiente("R-1"), "cerrar una reserva que ya no está devuelve false");

        sjo.Gestor.RegistrarReservaPendiente("R-2", "PED-2", "LIB", reloj.AhoraUtc, 1);
        Verificar(sjo.Gestor.CerrarReservaPendiente("R-2"), "cerrar una reserva pendiente devuelve true");
        Verificar(sjo.Gestor.ObtenerReservasPendientes().Length == 0, "queda sin pendientes");

        sjo.Gestor.RegistrarReservaPendiente("R-3", "PED-3", "ALA", reloj.AhoraUtc, 2);
        sjo.Gestor.RegistrarReservaPendiente("R-3", "PED-3", "ALA", reloj.AhoraUtc.AddSeconds(5), 9);

        ReservaPendiente[] reemplazo = sjo.Gestor.ObtenerReservasPendientes();
        Verificar(reemplazo.Length == 1 && reemplazo[0].Cantidad == 9,
            "reenviar la misma reserva no acumula: reemplaza el plazo");

        sjo.Gestor.RegistrarReservaPendiente("   ", "PED-4", "ALA", reloj.AhoraUtc, 1);
        Verificar(sjo.Gestor.ObtenerReservasPendientes().Length == 1, "un id vacío no crea reserva");

        sjo.Gestor.RegistrarReservaPendiente("R-4", "PED-4", "ALA", reloj.AhoraUtc.AddSeconds(-120), 1);
        Verificar(sjo.Gestor.RevisarVencidas().Length == 1, "una reserva ya vencida al registrarse se detecta enseguida");
        Verificar(sjo.Gestor.ObtenerResumen().TimeoutsReserva == 2, "el contador de timeouts acumula");
    }

    // =====================================================================================
    // 7. Adaptador del registro de procesados
    // =====================================================================================

    internal static void PruebasAdaptadorArchivo(string carpeta)
    {
        Grupo("7. Adaptador del registro de procesados sobre archivo");

        string ruta = Ruta(carpeta, "adaptador");
        RegistroProcesadosArchivo archivo = new RegistroProcesadosArchivo(ruta, _serializadorArchivo, registro: Log);

        Verificar(archivo.RutaArchivoMensajesProcesados == ruta, "expone la ruta real del archivo");
        Verificar(archivo.CargarMensajesProcesados().Length == 0, "archivo ausente = arreglo vacío");

        archivo.GuardarMensajesProcesados(new[] { "A-1", "A-2", "A-3" });
        string[] leidos = archivo.CargarMensajesProcesados();

        Verificar(leidos.Length == 3, "guarda y devuelve los 3 ids");
        Verificar(leidos[0] == "A-1" && leidos[1] == "A-2" && leidos[2] == "A-3", "conserva el orden");

        for (int i = 0; i < 5; i++)
        {
            archivo.GuardarMensajesProcesados(new[] { "R-" + i });
        }

        Verificar(!File.Exists(ruta + ".tmp"), "tras 5 sobrescrituras no queda ningún .tmp");

        archivo.GuardarMensajesProcesados(Array.Empty<string>());
        Verificar(File.ReadAllText(ruta).Trim() == "[]", "guardar vacío deja [] en el archivo");
        Verificar(archivo.CargarMensajesProcesados().Length == 0, "y se relee vacío");

        string rutaRota = Ruta(carpeta, "adaptador-rota");
        File.WriteAllText(rutaRota, "]]] roto");

        RegistroProcesadosArchivo roto = new RegistroProcesadosArchivo(rutaRota, _serializadorArchivo, registro: Log);
        string[] deRoto;

        try
        {
            deRoto = roto.CargarMensajesProcesados();
        }
        catch (ErrorPersistenciaException)
        {
            deRoto = Array.Empty<string>();
        }

        Verificar(deRoto.Length == 0, "un archivo corrupto devuelve lista vacía");
        Verificar(File.Exists(rutaRota + ".corrupto"), "y se conserva como .corrupto");
    }

    // =====================================================================================
    // 8. Nombres del contrato y tabla de manejadores
    // =====================================================================================

    internal static void PruebasContratoYNombres()
    {
        Grupo("8. Nombres del contrato y tabla de manejadores");

        Verificar(RegistroMensajes.ColaDe("sjo") == "convitec.sede.SJO", "la cola normaliza el código de sede");
        Verificar(RegistroMensajes.ClaveSede("lib") == "sede.LIB", "la clave directa normaliza el código");
        Verificar(RegistroMensajes.ClaveDifusionDe("ala") == "difusion.ALA", "la clave de difusión lleva la sede emisora");
        Verificar(RegistroMensajes.PatronDifusion == "difusion.*", "el patrón de difusión es difusion.*");
        Verificar(RegistroMensajes.ExchangePorDefecto == "convitec", "el exchange es convitec");
        Verificar(RegistroMensajes.CabeceraTipo == "x-convitec-tipo", "la cabecera del tipo conserva su nombre");

        Verificar(RegistroManejadores.CantidadTipos == 8, "la tabla contempla los 8 tipos");
        Verificar((int)TipoMensaje.SOLICITUD_RESERVA == 0 && (int)TipoMensaje.RESPUESTA_SINCRONIZACION == 7,
            "el enum conserva el orden del contrato (0..7)");

        ManejadoresSede todos = new ManejadoresSede(Log);
        todos.AlSolicitarReserva = _ => true;
        todos.AlResponderReserva = _ => true;
        todos.AlConfirmarPedido = _ => true;
        todos.AlLiberarReserva = _ => true;
        todos.AlActualizarInventario = _ => true;
        todos.AlRegistrarProductoNuevo = _ => true;
        todos.AlSolicitarSincronizacion = _ => true;
        todos.AlRecibirSincronizacion = _ => true;

        RegistroManejadores tabla = todos.ConstruirRegistro();

        Verificar(tabla.TiposAtendidos().Length == 8, "con los 8 delegados la sede atiende los 8 tipos");
        Verificar(tabla.Describir(TipoMensaje.SOLICITUD_RESERVA).Contains("SOLICITUD_RESERVA", StringComparison.Ordinal),
            "la descripción identifica el tipo");
        Verificar(tabla.Obtener(TipoMensaje.NUEVO_PRODUCTO) is not null, "la tabla devuelve el manejador del tipo");

        RegistroManejadores vacia = new RegistroManejadores();
        Verificar(vacia.TiposAtendidos().Length == 0 && vacia.Obtener(TipoMensaje.NUEVO_PRODUCTO) is null,
            "sin registrar, no hay manejadores");

        RelojSimulado reloj = new RelojSimulado(new DateTime(2026, 11, 22, 10, 30, 0, DateTimeKind.Utc));
        FabricaMensajes fabrica = new FabricaMensajes("sjo", reloj);

        Verificar(fabrica.CodigoSede == "SJO", "la fábrica normaliza el código de sede");

        string id = fabrica.NuevoIdMensaje();
        string[] partes = id.Split('-');

        Verificar(partes.Length == 4 && partes[0] == "SJO" && partes[1] == "20261122103000",
            "el id lleva sede y marca de tiempo: " + id);
        Verificar(partes[2].Length == 6 && partes[3].Length == 3, "el id lleva secuencia y contador con ceros a la izquierda");

        NuevoProducto producto = fabrica.NuevoProducto("P-1", "Taza", string.Empty, "Hogar", 1);
        Verificar(producto.IdMensaje.Length > 0 && producto.SedeOrigen == "SJO" && producto.Timestamp == reloj.AhoraUtc,
            "la fábrica completa id, origen y marca de tiempo");
        Verificar(producto.Tipo == TipoMensaje.NUEVO_PRODUCTO, "la fábrica asigna el tipo correcto por clase");

        string[] ids = new string[1000];
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = fabrica.NuevoIdMensaje();
        }

        bool unicos = true;
        for (int i = 1; i < ids.Length && unicos; i++)
        {
            if (string.Equals(ids[i], ids[i - 1], StringComparison.Ordinal))
            {
                unicos = false;
            }
        }

        Verificar(unicos, "1000 ids consecutivos son únicos");
    }

    // =====================================================================================
    // 9. Sede sin dominio conectado
    // =====================================================================================

    internal static async Task PruebasSinDominio(string carpeta)
    {
        Grupo("9. Sede sin dominio conectado (no traba la cola)");

        MensajeroFalso transporte = new MensajeroFalso();
        Nodo sjo = CrearNodo("SJO", Ruta(carpeta, "sin-dominio"), transporte, conManejadores: false);
        await sjo.Gestor.ConectarAsync();

        await sjo.Gestor.ProcesarEntregaAsync(
            Entrega("{\"tipo\":\"NUEVO_PRODUCTO\",\"codigo\":\"P-1\",\"idMensaje\":\"SD-1\",\"sedeOrigen\":\"ALA\"}"));

        Verificar(transporte.Confirmadas == 1, "se confirma el mensaje aunque el dominio no esté conectado");
        Verificar(sjo.Total == 0, "no se aplicó nada (no hay dominio)");
        Verificar(EnLog("dominio todavía no está conectado"), "el registro avisa que falta conectar el dominio");
        Verificar(sjo.Dedup.YaProcesado("SD-1"), "el mensaje se marca como procesado (no se reintenta)");
        Verificar(sjo.Gestor.ObtenerResumen().TiposAtendidos.Length == 8, "la sede sigue anunciando los 8 tipos");
    }

    // =====================================================================================
    // Infraestructura de la batería
    // =====================================================================================

    private sealed class Nodo
    {
        public string Codigo = string.Empty;
        public object Candado = new object();
        public IMensajero Transporte = null!;
        public ManejadoresSede Manejadores = null!;
        public RegistroDeduplicacion Dedup = null!;
        public GestorMensajes Gestor = null!;
        public int[] AplicadosPorTipo = new int[8];
        public int Total;
    }

    private static Nodo CrearNodo(
        string codigo,
        string ruta,
        IMensajero? transporte = null,
        IReloj? reloj = null,
        bool conManejadores = true,
        TimeSpan? timeoutReserva = null)
    {
        Nodo nodo = new Nodo
        {
            Codigo = codigo,
            Transporte = transporte ?? new MensajeroFalso()
        };

        nodo.Manejadores = new ManejadoresSede(Log);

        if (conManejadores)
        {
            ConectarContadores(nodo);
        }

        RegistroManejadores tabla = nodo.Manejadores.ConstruirRegistro();

        nodo.Dedup = new RegistroDeduplicacion(
            new RegistroProcesadosArchivo(ruta, _serializadorArchivo, registro: Log), Log);

        nodo.Gestor = new GestorMensajes(
            codigo,
            nodo.Transporte,
            new SerializadorMensajes(),
            nodo.Dedup,
            tabla,
            reloj ?? new RelojSistema(),
            Log,
            nodo.Candado)
        {
            TimeoutReserva = timeoutReserva ?? TimeSpan.FromSeconds(30)
        };

        return nodo;
    }

    private static void ConectarContadores(Nodo nodo)
    {
        nodo.Manejadores.AlSolicitarReserva = _ => Contar(nodo, TipoMensaje.SOLICITUD_RESERVA);
        nodo.Manejadores.AlResponderReserva = _ => Contar(nodo, TipoMensaje.RESPUESTA_RESERVA);
        nodo.Manejadores.AlConfirmarPedido = _ => Contar(nodo, TipoMensaje.CONFIRMACION_PEDIDO);
        nodo.Manejadores.AlLiberarReserva = _ => Contar(nodo, TipoMensaje.LIBERACION_RESERVA);
        nodo.Manejadores.AlActualizarInventario = _ => Contar(nodo, TipoMensaje.ACTUALIZACION_INVENTARIO);
        nodo.Manejadores.AlRegistrarProductoNuevo = _ => Contar(nodo, TipoMensaje.NUEVO_PRODUCTO);
        nodo.Manejadores.AlSolicitarSincronizacion = _ => Contar(nodo, TipoMensaje.SOLICITUD_SINCRONIZACION);
        nodo.Manejadores.AlRecibirSincronizacion = _ => Contar(nodo, TipoMensaje.RESPUESTA_SINCRONIZACION);
    }

    private static bool Contar(Nodo nodo, TipoMensaje tipo)
    {
        Interlocked.Increment(ref nodo.AplicadosPorTipo[(int)tipo]);
        Interlocked.Increment(ref nodo.Total);
        return true;
    }

    private sealed class MensajeroFalso : IMensajero
    {
        private readonly object _candado = new object();
        private string[] _claves = new string[0];
        private string[] _textos = new string[0];

        public bool Conectado { get; private set; }
        public int Confirmadas;
        public int Rechazadas;

        public int Publicados
        {
            get
            {
                lock (_candado)
                {
                    return _textos.Length;
                }
            }
        }

        public string Clave(int indice)
        {
            lock (_candado)
            {
                return _claves[indice];
            }
        }

        public string Texto(int indice)
        {
            lock (_candado)
            {
                return _textos[indice];
            }
        }

        public Task ConectarAsync(Func<EntregaRecibida, Task>? manejador, CancellationToken cancelacion)
        {
            Conectado = true;
            return Task.CompletedTask;
        }

        public Task PublicarParaSedeAsync(string codigoSede, string textoJson, CancellationToken cancelacion)
        {
            Anotar(RegistroMensajes.ClaveSede(codigoSede), textoJson);
            return Task.CompletedTask;
        }

        public Task PublicarDifusionAsync(string codigoSedeEmisora, string textoJson, CancellationToken cancelacion)
        {
            Anotar(RegistroMensajes.ClaveDifusionDe(codigoSedeEmisora), textoJson);
            return Task.CompletedTask;
        }

        public Task ConfirmarAsync(EntregaRecibida entrega, CancellationToken cancelacion)
        {
            Interlocked.Increment(ref Confirmadas);
            return Task.CompletedTask;
        }

        public Task RechazarAsync(EntregaRecibida entrega, CancellationToken cancelacion)
        {
            Interlocked.Increment(ref Rechazadas);
            return Task.CompletedTask;
        }

        public Task CerrarAsync()
        {
            Conectado = false;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Conectado = false;
            return ValueTask.CompletedTask;
        }

        private void Anotar(string clave, string texto)
        {
            lock (_candado)
            {
                string[] claves = new string[_claves.Length + 1];
                string[] textos = new string[_textos.Length + 1];
                Array.Copy(_claves, claves, _claves.Length);
                Array.Copy(_textos, textos, _textos.Length);
                claves[_claves.Length] = clave;
                textos[_textos.Length] = texto;
                _claves = claves;
                _textos = textos;
            }
        }
    }

    private static EntregaRecibida Entrega(string json, string origen = "ALA", string clave = "difusion.ALA", bool reentrega = false)
    {
        return new EntregaRecibida(json, clave, origen, reentrega, 1, null);
    }

    private static string Ruta(string carpeta, string nombre)
    {
        string directorio = Path.Combine(carpeta, nombre);
        Directory.CreateDirectory(directorio);
        return Path.Combine(directorio, "mensajesProcesados.json");
    }

    private static void Grupo(string titulo)
    {
        Console.WriteLine();
        Console.WriteLine(titulo);
    }

    private static void Verificar(bool condicion, string descripcion)
    {
        _verificaciones++;

        if (!condicion)
        {
            _fallos++;
            _detalleFallos += descripcion + " | ";
        }

        Console.WriteLine((condicion ? "  OK    " : "  FALLA ") + descripcion);
    }

    private static void Log(string nivel, string? texto)
    {
        int indice = Interlocked.Increment(ref _eventosCantidad) - 1;
        if (indice >= 0 && indice < _eventos.Length)
        {
            _eventos[indice] = nivel + ": " + (texto ?? string.Empty);
        }
    }

    private static bool EnLog(string fragmento)
    {
        int cantidad = Volatile.Read(ref _eventosCantidad);

        for (int i = 0; i < cantidad && i < _eventos.Length; i++)
        {
            string? linea = _eventos[i];
            if (linea is not null && linea.Contains(fragmento, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Los 9 grupos de verificaciones de C como pruebas xUnit.</summary>
public class PruebasMensajeriaC : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "convitec_pruebasC_" + Guid.NewGuid().ToString("N"));

    public PruebasMensajeriaC()
    {
        Directory.CreateDirectory(_carpeta);
        VerificacionesMensajeria.Reiniciar();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static void SinFallos()
    {
        Xunit.Assert.True(VerificacionesMensajeria.Verificaciones > 0, "El grupo no ejecutó verificaciones.");
        Xunit.Assert.True(VerificacionesMensajeria.Fallos == 0, VerificacionesMensajeria.DetalleFallos);
    }

    [Xunit.Fact] public void G1_Serializacion() { VerificacionesMensajeria.PruebasSerializacion(); SinFallos(); }
    [Xunit.Fact] public void G2_DeduplicacionPersistida() { VerificacionesMensajeria.PruebasDeduplicacion(_carpeta); SinFallos(); }
    [Xunit.Fact] public async Task G3_ReglasDeEntrega() { await VerificacionesMensajeria.PruebasReglasDeEntrega(_carpeta); SinFallos(); }
    [Xunit.Fact] public async Task G4_Publicacion() { await VerificacionesMensajeria.PruebasPublicacion(_carpeta); SinFallos(); }
    [Xunit.Fact] public async Task G5_ConversacionEntreSedes() { await VerificacionesMensajeria.PruebasDosSedes(_carpeta); SinFallos(); }
    [Xunit.Fact] public void G6_PlazosDeReserva() { VerificacionesMensajeria.PruebasReservasPendientes(_carpeta); SinFallos(); }
    [Xunit.Fact] public void G7_AdaptadorDeArchivo() { VerificacionesMensajeria.PruebasAdaptadorArchivo(_carpeta); SinFallos(); }
    [Xunit.Fact] public void G8_ContratoYNombres() { VerificacionesMensajeria.PruebasContratoYNombres(); SinFallos(); }
    [Xunit.Fact] public async Task G9_SedeSinDominio() { await VerificacionesMensajeria.PruebasSinDominio(_carpeta); SinFallos(); }
}
