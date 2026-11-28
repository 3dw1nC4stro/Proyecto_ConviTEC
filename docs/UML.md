# Diagrama de clases de ConviTEC

Versión final (27 nov 2026), hecha a partir del código. El diagrama completo está en `uml_ConviTEC.mmd`
(imagen: `uml_ConviTEC.png`); aquí se muestra en dos vistas para que se lea mejor. GitHub dibuja los bloques
`mermaid` directamente; también se pueden pegar en https://mermaid.live.

Responsables: **A** estructuras, inventario, estadísticas e integración · **B** rutas y salidas · **C** mensajería,
persistencia y pedidos.

## 1. Dominio y estructuras propias

![Dominio](uml_dominio.png)

```mermaid
classDiagram
direction LR

%% ======================= ESTRUCTURAS PROPIAS (A) =======================
namespace Estructuras {
  class ILista~T~ {
    <<interface>>
    +Agregar(T) void
    +Obtener(int) T
    +Eliminar(T) bool
    +Contiene(T) bool
    +Tamano int
    +Recorrer(Action~T~) void
    +AArreglo() T[]
  }
  class ListaArreglo~T~ {
    -T[] elementos
    -int tamano
  }
  class ListaEnlazada~T~ {
    -NodoLista~T~ inicio
    -NodoLista~T~ fin
  }
  class Cola~T~ {
    -NodoLista~T~ frente
    -NodoLista~T~ fin
    +Encolar(T) void
    +Desencolar() T
  }
  class IIndice~T~ {
    <<interface>>
    +Insertar(string, T) bool
    +Actualizar(string, T) bool
    +IntentarBuscar(string, out T) bool
    +Eliminar(string) bool
    +EnOrden() ILista~T~
  }
  class ArbolAVL~T~ {
    -NodoAVL~T~ raiz
    -RotarDerecha(NodoAVL) NodoAVL
    -RotarIzquierda(NodoAVL) NodoAVL
    -Balancear(NodoAVL) NodoAVL
  }
  class Ordenador {
    <<static>>
    +Ordenar(ILista~T~, IComparador~T~) void
  }
  class IComparador~T~ {
    <<interface>>
    +Comparar(T, T) int
  }
}
ListaArreglo ..|> ILista
ListaEnlazada ..|> ILista
ArbolAVL ..|> IIndice
Ordenador ..> IComparador


%% ======================= DOMINIO: INVENTARIO (A) =======================
namespace Inventario {
  class Producto {
    +string Codigo
    +string Nombre
    +string Categoria
    +double Precio
  }
  class Catalogo {
    -IIndice~Producto~ indice
    +Agregar(Producto) bool
    +Buscar(string) Producto
    +GenerarCodigo(string sede) string
  }
  class ItemInventario {
    +int Cantidad
    +int CantidadReservada
    +long Version
    +Disponible() int
    +Reservar(int) void
    +Liberar(int) void
    +Descontar(int) void
  }
  class Reserva {
    +string IdReserva
    +string IdPedido
    +string SedeSolicitante
    +int Cantidad
    +EstadoReserva Estado
    +HaExpirado(int seg, DateTime) bool
  }
  class InventarioLocal {
    -IIndice~ItemInventario~ items
    -IIndice~Reserva~ reservasActivas
    +Reservar(Reserva) bool
    +ConfirmarDescuento(string) bool
    +LiberarReserva(string) bool
    +ExpirarReservas(int, DateTime) ILista~Reserva~
  }
  class InventarioGlobal {
    -IIndice~ExistenciaGlobal~ indice
    +ActualizarExistencia(sede, codigo, cant, version) bool
    +ReemplazarDeSede(string, ILista~ExistenciaDto~) void
    +SedesConStock(string) ILista~ExistenciaSede~
  }
}
Catalogo "1" o-- "*" Producto
InventarioLocal "1" *-- "*" ItemInventario
InventarioLocal "1" *-- "*" Reserva
ItemInventario --> Producto
Catalogo ..> ArbolAVL : IIndice
InventarioGlobal ..> ArbolAVL : IIndice


%% ======================= DOMINIO: PEDIDOS, VENTAS Y ESTADÍSTICAS (C, A) =======================
namespace PedidosYVentas {
  class Pedido {
    +string Id
    +string SedeOrigen
    +string Destino
    +DateTime FechaCreacion
    +EstadoPedido Estado
    +string IdSalida
    +bool EnConflicto
    +DetallePedido[] Detalles
    +CalcularTotal() double
    +TodasReservasAceptadas() bool
  }
  class EstadoPedido {
    <<enumeration>>
    PENDIENTE_RESERVA
    PENDIENTE_ENTREGA
    ENTREGADO
  }
  class DetallePedido {
    +Producto Producto
    +int Cantidad
    +string SedeProveedora
    +string IdReserva
    +EstadoReserva EstadoReserva
    +Subtotal() double
  }
  class GestorPedidos {
    -IIndice~Pedido~ enEspera
    -ILista~Pedido~ pendientesEntrega
    -IIndice~Pedido~ historial
    +AgregarEnEspera(Pedido) void
    +Aceptar(string) bool
    +Descartar(string) bool
    +MarcarEntregado(string) bool
  }
  class Venta {
    +string Id
    +string IdPedido
    +string IdSalida
    +DateTime Fecha
    +DetalleVenta[] Detalles
    +MontoTotal double
  }
  class DetalleVenta {
    +string CodigoProducto
    +int Cantidad
    +double PrecioUnitario
  }
  class RegistroVentas {
    -ILista~Venta~ ventas
    +Registrar(Venta) void
    +IngresoTotal() double
  }
  class EstadisticasVentas {
    <<static>>
    +ProductosMasVendidos(ILista~Venta~) ILista~VentasDeProducto~
    +ProductoEstrella(ILista~Venta~) VentasDeProducto
  }
}
Pedido "1" *-- "1..*" DetallePedido
Pedido --> EstadoPedido
DetallePedido --> Producto
GestorPedidos "1" o-- "*" Pedido
Venta "1" *-- "1..*" DetalleVenta
RegistroVentas "1" o-- "*" Venta
EstadisticasVentas ..> Venta
EstadisticasVentas ..> Ordenador : merge sort
```

## 2. Sede, servicios, mensajería, salidas y rutas

Las clases sin atributos al borde del diagrama (`Catalogo`, `InventarioLocal`, `GestorPedidos`, …) son las de la vista 1.

![Sede](uml_sede.png)

```mermaid
classDiagram
direction LR

%% ======================= RUTAS (B) =======================
namespace Rutas {
  class ILectorRutas {
    <<interface>>
    +Leer(string archivo) ILista~Ruta~
  }
  class LectorRutasLista
  class LectorRutasMatriz
  class GrafoMatriz {
    -int[,] matriz
    -IIndice~int~ indicePorNombre
    +IndiceDe(string) int
    +Peso(int, int) int
  }
  class MotorRutas {
    +CalcularCamino(string origen) ResultadoDijkstra
    +ExplicarRechazo(string, string) string
    +CalcularRecorrido(string, SolicitudEntrega[]) Recorrido
  }
  class Recorrido {
    +Parada[] Paradas
    +int TiempoTotalMin
  }
  class Parada {
    +string Destino
    +string[] Pedidos
    +int TiempoTramoMin
  }
}
LectorRutasLista ..|> ILectorRutas
LectorRutasMatriz ..|> ILectorRutas
MotorRutas --> GrafoMatriz
MotorRutas ..> Recorrido
Recorrido *-- Parada


%% ======================= SALIDAS (B) =======================
namespace Salidas {
  class GestorSalidas {
    -RelojSimulado reloj
    -EstadoSalidas estado
    +AlEntregarPedido Func
    +RegistrarPedidoConfirmado(PedidoConfirmadoParaSalida) Salida
    +IniciarSalida(string) Salida
    +SiguienteEntrega(string) RespuestaSiguienteEntrega
    +CompletarRecorrido(string) Salida
    +ObtenerPeorRecorrido() RegistroRecorrido
  }
  class Salida {
    +string Id
    +DateTime FechaHoraProgramada
    +string UbicacionActual
    +EstadoSalida Estado
    +int TiempoTotalMin
    +PedidoSalida[] Pedidos
  }
  class RegistroRecorrido {
    +string IdSalida
    +int TiempoTotalMin
    +decimal MontoTotal
    +string[] IdsPedidos
  }
}
GestorSalidas "1" *-- "*" Salida
GestorSalidas "1" *-- "*" RegistroRecorrido
GestorSalidas --> MotorRutas : Dijkstra tras cada entrega


%% ======================= SEDE, SERVICIOS Y MENSAJERÍA (C, A) =======================
namespace Sede {
  class SedeConviTEC {
    -object candado
    -ProgramadorTareas programador
    +EjecutarBloqueante(Func) T
    +IniciarAsync() Task
  }
  class ConfiguracionSede {
    +string Codigo
    +string VerticeGrafo
    +int PuertoApi
    +ConfiguracionRabbit Rabbit
    +SedeConocida[] SedesConocidas
  }
  class ServicioInventario {
    +Catalogo Catalogo
    +InventarioLocal Local
    +InventarioGlobal Global
    +AgregarUnidades(string, int) ItemInventario
    +RegistrarProducto(...) Producto
    +AtenderSolicitudReserva(SolicitudReserva) bool
  }
  class ServicioPedidos {
    +AlConfirmar Action~Pedido~
    +RegistrarPedido(destino, LineaPedido[]) Pedido
    +AlResponderReserva(RespuestaReserva) bool
    +Cancelar(string, string) bool
    +Entregar(idPedido, idSalida, fecha) Venta
  }
  class AsignadorSedes {
    +Asignar(codigo, cantidad) ResultadoAsignacion
  }
  class ConexionPedidosSalidas {
    +Conectar(ServicioPedidos, GestorSalidas)$ ConexionPedidosSalidas
    +Sincronizar() void
  }
  class ServicioEstadisticas {
    +Resumen() ResumenEstadisticas
    +HistorialVentas() VistaVenta[]
    +PeorRecorrido() VistaPeorRecorrido
  }
  class GestorMensajes {
    +Publicar(Mensaje) bool
    +ProcesarEntregaAsync(EntregaRecibida) Task
    +RegistrarReservaPendiente(...) void
  }
  class IMensajero {
    <<interface>>
    +PublicarParaSedeAsync(sede, json) Task
    +PublicarDifusionAsync(emisora, json) Task
    +ConfirmarAsync(EntregaRecibida) Task
  }
  class MensajeroRabbit
  class RegistroDeduplicacion {
    -ArbolAVL~string~ indice
    +YaProcesado(string) bool
    +RegistrarProcesado(string) bool
  }
  class Mensaje {
    <<abstract>>
    +string IdMensaje
    +string SedeOrigen
    +string SedeDestino
    +TipoMensaje Tipo
  }
  class RepositorioJson~T~ {
    +Cargar() T[]
    +Guardar(T[]) void
  }
}
SedeConviTEC --> ConfiguracionSede
SedeConviTEC *-- ServicioInventario
SedeConviTEC *-- ServicioPedidos
SedeConviTEC *-- GestorSalidas
SedeConviTEC *-- ServicioEstadisticas
SedeConviTEC *-- GestorMensajes
ServicioInventario *-- Catalogo
ServicioInventario *-- InventarioLocal
ServicioInventario *-- InventarioGlobal
ServicioPedidos *-- GestorPedidos
ServicioPedidos *-- RegistroVentas
ServicioPedidos --> AsignadorSedes
ServicioPedidos --> ServicioInventario : reserva local
ServicioPedidos --> MotorRutas : valida destino
AsignadorSedes ..> InventarioGlobal : SedesConStock
ConexionPedidosSalidas ..> ServicioPedidos
ConexionPedidosSalidas ..> GestorSalidas
ServicioEstadisticas ..> EstadisticasVentas
ServicioEstadisticas ..> GestorSalidas : peor recorrido
GestorMensajes --> IMensajero
MensajeroRabbit ..|> IMensajero
GestorMensajes --> RegistroDeduplicacion
GestorMensajes ..> Mensaje
ServicioInventario ..> RepositorioJson : productos, inventario, reservas
ServicioPedidos ..> RepositorioJson : pedidos, ventas
GestorSalidas ..> RepositorioJson : salidas
```

## Relaciones principales

| Relación | Significado |
|---|---|
| `ArbolAVL ..\|> IIndice`, `ListaArreglo/ListaEnlazada ..\|> ILista` | Toda colección del sistema es propia (RNF 6). |
| `Catalogo`, `InventarioLocal`, `GestorPedidos`, `RegistroDeduplicacion`, `GrafoMatriz` → `ArbolAVL` | Búsquedas por clave en O(log n) (RNF 7, DEC-17). |
| `EstadisticasVentas`, `ServicioPedidos`, `AsignadorSedes` → `Ordenador` / ordenamiento propio | Sin `Sort()` ni `OrderBy()` (RNF 9). |
| `SedeConviTEC *-- servicios` | Una instancia de cada servicio por sede, todos bajo un único candado (DEC-34). |
| `ServicioPedidos --> MotorRutas` | El destino se valida con Dijkstra antes de reservar (DEC-04). |
| `ConexionPedidosSalidas` | Pedido confirmado → salida (DEC-23); entrega → venta (DEC-07). |
| `GestorSalidas --> MotorRutas` | Dijkstra se recalcula después de cada entrega (RNF 10). |
| `GestorMensajes --> IMensajero <\|.. MensajeroRabbit` | Las sedes solo se comunican por mensajes (RNF 13, 14). |
