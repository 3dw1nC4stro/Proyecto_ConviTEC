# ConviTEC — Inventario distribuido y sistema de pedidos

Proyecto 2 · CE1103 Algoritmos y Estructuras de Datos 1 · Instituto Tecnológico de Costa Rica.

Cuatro sedes independientes (Liberia, Alajuela, San José y Limón) administran su inventario, registran pedidos
que pueden surtirse desde varias sedes, planifican las entregas de 11:00 y 15:00 con Dijkstra y llevan sus ventas
y estadísticas. Se comunican por paso de mensajes con **RabbitMQ**. Cada sede tiene backend en C# (.NET 8),
frontend web y archivos locales. Todas las colecciones y algoritmos (listas, cola, árbol AVL, merge sort,
Dijkstra) son implementaciones propias.

## Estructura de la solución

| Proyecto | Responsable | Contenido |
|---|---|---|
| `src/ConviTEC.Estructuras` | A | `ILista`, `ListaArreglo`, `ListaEnlazada`, `Cola`, `IIndice`, `ArbolAVL`, `Ordenador` (merge sort) |
| `src/ConviTEC.Dominio` | A, C | Inventario (A): `Producto`, `Catalogo` (AVL), `ItemInventario`, `InventarioLocal`, `InventarioGlobal`. Pedidos y ventas (C): `Pedido`, `DetallePedido`, `GestorPedidos`, `Venta`, `RegistroVentas`. Estadísticas (A): `EstadisticasVentas` |
| `src/ConviTEC.Rutas` | B | Lectores de rutas (lista y matriz), `GrafoMatriz`, Dijkstra, recorrido voraz (`MotorRutas`) |
| `src/Nucleo` | C | Reloj del sistema y simulado, utilidades de fecha |
| `src/Persistencia` | C | Repositorios JSON con escritura atómica y respaldo de archivos corruptos |
| `src/Api` | B, C, A | Sede, RabbitMQ y mensajes (C); `ServicioPedidos` y `AsignadorSedes` (C); `GestorSalidas` (B); `ServicioInventario`, `ConexionPedidosSalidas` y `ServicioEstadisticas` (A); controladores REST y frontend `wwwroot` (B, A) |
| `pruebas/ConviTEC.Pruebas` | Todos | 279 pruebas xUnit: estructuras, dominio y estadísticas (A), rutas y salidas (B), mensajería, pedidos y persistencia (C) e integración de punta a punta |

```
config/config/        Configuración de cada sede (LIB, ALA, SJO, LIM)
config/rutas/         rutas.json (tabla del enunciado) y rutas_matriz.json (mismo grafo en formato matriz)
config/semilla/       Catálogo y cantidades iniciales (solo se usan la primera vez)
datos/<SEDE>/         Archivos que genera cada sede al ejecutarse (no se suben a Git)
docs/                 Decisiones de diseño (PDF IEEE), supuestos, diagrama UML y documento de diseño
```

## Requisitos

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- RabbitMQ 3.x. La forma más simple es con Docker:
  ```bash
  docker run -d --name rabbitmq -p 5672:5672 -p 15672:15672 rabbitmq:3-management
  ```
  Consola de administración: http://localhost:15672 (usuario `guest`, clave `guest`).

## Compilar y probar

Desde la carpeta raíz del repositorio:

```bash
dotnet build ConviTEC.sln
dotnet test
```

`dotnet test` debe terminar con **279 superadas y 0 con error**.

## Ejecutar las sedes

Cada sede es un proceso independiente. Abra una terminal por sede, **desde la carpeta raíz del repositorio**:

```bash
dotnet run --project src/Api -- --config config/config/LIB.json    # http://localhost:5001
dotnet run --project src/Api -- --config config/config/ALA.json    # http://localhost:5002
dotnet run --project src/Api -- --config config/config/SJO.json    # http://localhost:5003
dotnet run --project src/Api -- --config config/config/LIM.json    # http://localhost:5004
```

Abra en el navegador la dirección de cada sede. La API está documentada en `/swagger`.

- **Primera ejecución:** la sede carga el catálogo y sus cantidades desde `config/semilla` y crea `datos/<SEDE>/`.
- **Reiniciar desde cero:** detenga la sede y borre su carpeta `datos/<SEDE>/`. Las demás sedes pueden seguir encendidas: verán el inventario nuevo (SUP-11).
- **Sin RabbitMQ:** la sede arranca igual en *modo autónomo* (funciona con sus archivos y no se comunica).

### Cuatro sedes en dos computadoras

El enunciado pide al menos dos computadoras. Ejemplo: RabbitMQ, Liberia y Alajuela en la PC1; San José y Limón en la PC2.
Los pasos 1 y 2 se hacen **una sola vez** en la PC1 (quedan guardados aunque se reinicie).

1. **PC1 — usuario de RabbitMQ.** `guest` solo puede conectarse desde la misma computadora que RabbitMQ:
   ```bash
   docker exec rabbitmq rabbitmqctl add_user convitec convitec123
   docker exec rabbitmq rabbitmqctl set_permissions -p / convitec ".*" ".*" ".*"
   docker exec rabbitmq rabbitmqctl list_users        # debe aparecer convitec
   ```
   El usuario vive dentro del contenedor: si se borra el contenedor (`docker rm`), hay que crearlo otra vez.
2. **PC1 — firewall.** En PowerShell como administrador (`-Profile Any` sirve para cualquier red, también el hotspot de un teléfono):
   ```powershell
   New-NetFirewallRule -DisplayName "RabbitMQ ConviTEC" -Direction Inbound -Protocol TCP -LocalPort 5672 -Action Allow -Profile Any
   ```
3. **PC1 — IP.** `ipconfig` → "Dirección IPv4" del adaptador Wi-Fi o Ethernet. Cambia en cada red nueva.
4. **PC2 — prueba de red.** `Test-NetConnection <IP de la PC1> -Port 5672` debe dar `TcpTestSucceeded : True`.
   Si da `False`, el problema es la red o el firewall (algunas redes aíslan los equipos: use un hotspot).
5. **PC2 — configuración.** En `config/config/SJO.json` y `LIM.json`:
   ```json
   "rabbit": { "host": "<IP de la PC1>", "puerto": 5672, "usuario": "convitec", "clave": "convitec123", "exchange": "convitec", "prefetch": 1 }
   ```
   No suba estos cambios al repositorio.
6. **Arranque.** Primero RabbitMQ (`docker start rabbitmq`), luego las sedes de la PC1 y por último las de la PC2.
   Una sede que arranca sin RabbitMQ queda en *modo autónomo* y hay que reiniciarla cuando el broker esté listo.

Si la consola de una sede dice que RabbitMQ *rechazó el usuario*, revise el paso 1 y el bloque `rabbit`;
si dice que *no hay conexión de red*, revise los pasos 2 a 4.

### Configuración de una sede (`config/config/SJO.json`)

| Campo | Uso |
|---|---|
| `codigo`, `nombre`, `verticeGrafo` | Identidad de la sede y su vértice en el grafo de rutas |
| `puertoApi` | Puerto web de la sede |
| `rabbit` | Servidor, usuario y exchange de RabbitMQ |
| `datos.archivoRutas`, `datos.formatoRutas` | Archivo de rutas y su formato: `"lista"` o `"matriz"` (DEC-21) |
| `operacion.timeoutReservaSegundos` | Espera máxima de una respuesta de reserva: 30 s (DEC-09) |
| `operacion.ttlReservaSegundos` | Vigencia de una reserva sin confirmar: 60 s (DEC-09) |
| `sedesConocidas` | Las cuatro sedes y sus vértices: ahí no se entregan pedidos (DEC-23) |

Si en la defensa cambia el archivo de rutas o las sedes, basta con editar estos archivos: nada está fijo en el código (DEC-20).

## Interfaz web

| Pestaña | Qué hace |
|---|---|
| Inventario local | Productos de la sede (cantidad, reservado, disponible) e incorporar unidades |
| Catálogo global | Disponible de cada producto en cada sede; registrar productos nuevos |
| Pedidos | Realizar un pedido (varios productos y punto de entrega), ver su resultado en vivo (hasta 30 s), pendientes, historial completo y rechazos con su motivo |
| Salidas | Reloj simulado, salidas de 11:00 y 15:00, "Iniciar salida", "Siguiente entrega", "Completar recorrido" y cola de entrega |
| Ventas y estadísticas | Totales, producto estrella, peores pedidos (peor recorrido), productos más vendidos, historial de ventas y recorridos |
| Rutas | Camino más corto (Dijkstra) y recorrido voraz de ejemplo |
| Reservas | Prueba manual del protocolo de reservas entre sedes |
| Estado | Conexión con RabbitMQ y contadores de mensajes |

### Flujo de una demostración

1. **Salidas:** fijar el reloj simulado, por ejemplo a las 10:00.
2. **Pedidos:** registrar un pedido a Heredia con más unidades de las que tiene la sede (se piden a otra sede).
   El resultado dice qué sede surte cada producto y a qué salida va (antes de las 11:00 → salida de 11:00).
3. **Salidas:** fijar el reloj a las 11:00, "Iniciar salida" y "Siguiente entrega" hasta terminar.
4. **Ventas y estadísticas:** aparecen la venta, el producto estrella y el peor recorrido.

## API principal

La documentación completa está en `/swagger`. Al usarla, escriba las horas sin `Z` (por ejemplo `2026-11-27T10:00:00`):
la `Z` significa UTC y correría el reloj 6 horas.

| Método | Ruta | Descripción |
|---|---|---|
| GET | `/api/inventario/local` · `/api/inventario/global` | Inventario de la sede · catálogo global con disponible por sede |
| POST | `/api/inventario/unidades` · `/api/inventario/productos` | Incorporar unidades · registrar un producto nuevo (código `SEDE-P0001`) |
| POST | `/api/pedidos` | `{ "destino", "lineas": [{ "codigoProducto", "cantidad" }] }`. 201 si se registró (queda `PENDIENTE_RESERVA`), 409 con el motivo si se rechaza |
| GET | `/api/pedidos` · `/api/pedidos/{id}` · `/api/pedidos/rechazos` | Pendientes, historial completo y rechazos · un pedido · rechazos recientes |
| POST | `/api/pedidos/{id}/cancelar` | Cancela un pedido que todavía espera reservas |
| GET | `/api/salidas` · `/api/salidas/pedidos` · `/api/salidas/recorridos` | Salidas, pedidos asignados y recorridos completados |
| POST | `/api/salidas/reloj/fijar` · `/api/salidas/reloj/avanzar` | Reloj simulado (`{ "horaLocal" }` · `{ "minutos" }`) |
| POST | `/api/salidas/{id}/iniciar` · `/siguiente` · `/completar` | Avanzar una salida (la entrega registra la venta) |
| GET | `/api/estadisticas` · `/api/estadisticas/ventas` · `/api/estadisticas/producto-estrella` | Resumen · historial de ventas · producto estrella (204 si no hay ventas) |
| GET | `/api/ventas` | Ventas en bruto de la sede |
| GET | `/api/rutas/camino?destino=` · `/api/rutas/validar?destino=` | Camino más corto · ¿se puede entregar ahí? (con el motivo) |
| POST | `/api/mensajeria/solicitud-reserva` · `confirmar-reserva` · `liberar-reserva` | Prueba manual del protocolo de reservas |
| GET | `/api/estado` · `/api/mensajeria/estado` | Diagnóstico de la sede y de la mensajería |

## Mensajería

- *Exchange* `convitec` tipo **topic**, durable. Una cola durable por sede: `convitec.sede.<CODIGO>`.
- Mensajes dirigidos: clave `sede.<CODIGO>`. Difusiones: `difusion.<emisora>`.
- Confirmación manual (*ack*) después de aplicar, mensajes persistentes y reconexión automática.
- Cada `idMensaje` aplicado se guarda en `datos/<SEDE>/mensajesProcesados.json`: un mensaje repetido no se aplica dos veces, ni siquiera después de reiniciar.
- Todo cambio en las estructuras (peticiones HTTP, mensajes y tareas programadas) se hace dentro de un único candado por sede.

## Documentación

- `docs/DecisionesConviTEC.pdf`: registro de decisiones de diseño (DEC-01 a DEC-36), formato IEEE.
- `docs/SUPUESTOS.md`: supuestos del equipo (SUP-xx).
- `docs/UML.md`: **diagrama de clases** (dos vistas que GitHub dibuja directamente) y sus relaciones principales.
  Fuente completa en `docs/uml_ConviTEC.mmd` e imagen en `docs/uml_ConviTEC.png`.
