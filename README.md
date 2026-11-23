# ConviTEC — Inventario distribuido y sistema de pedidos

Proyecto 2 · CE1103 Algoritmos y Estructuras de Datos 1 · Instituto Tecnológico de Costa Rica.

Cuatro sedes independientes (Liberia, Alajuela, San José y Limón) administran su inventario y se comunican
por paso de mensajes con **RabbitMQ**. Cada sede tiene backend en C# (.NET 8), frontend web y archivos locales.
Todas las colecciones y algoritmos (listas, cola, árbol AVL, merge sort, Dijkstra) son implementaciones propias.

## Estructura de la solución

| Proyecto | Responsable | Contenido |
|---|---|---|
| `src/ConviTEC.Estructuras` | A | `ILista`, `ListaArreglo`, `ListaEnlazada`, `Cola`, `IIndice`, `ArbolAVL`, `Ordenador` (merge sort) |
| `src/ConviTEC.Dominio` | A | `Producto`, `Catalogo` (AVL), `ItemInventario`, `InventarioLocal` (reservas), `InventarioGlobal` (versiones) |
| `src/ConviTEC.Rutas` | B | Lectores de rutas (lista y matriz), `GrafoMatriz`, Dijkstra, recorrido voraz (`MotorRutas`) |
| `src/Nucleo` | C | Reloj del sistema y simulado, utilidades de fecha |
| `src/Persistencia` | C | Repositorios JSON con escritura atómica y respaldo de archivos corruptos |
| `src/Api` | C (+ integración) | Sede, RabbitMQ, mensajes, deduplicación, servicios, controladores REST y frontend (`wwwroot`, de B) |
| `pruebas/ConviTEC.Pruebas` | Todos | 196 pruebas xUnit: estructuras y dominio (A), rutas (B), mensajería (C, 211 verificaciones), persistencia, configuración e integración entre sedes |

```
config/config/        Configuración de cada sede (LIB, ALA, SJO, LIM)
config/rutas/         rutas.json (tabla del enunciado) y rutas_matriz.json (mismo grafo en formato matriz)
config/semilla/       Catálogo y cantidades iniciales (solo se usan la primera vez)
datos/<SEDE>/         Archivos que genera cada sede al ejecutarse (no se suben a Git)
docs/                 Decisiones de diseño (PDF IEEE), supuestos y diagrama UML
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
- **Reiniciar desde cero:** detenga la sede y borre su carpeta `datos/<SEDE>/`.
- **Sin RabbitMQ:** la sede arranca igual en *modo autónomo* (funciona con sus archivos y no se comunica).

### Cuatro sedes en dos computadoras

El enunciado pide al menos dos computadoras. Ejemplo: RabbitMQ, Liberia y Alajuela en la PC1; San José y Limón en la PC2.

1. En la PC1, cree un usuario para RabbitMQ (`guest` solo funciona desde la misma computadora):
   ```bash
   docker exec rabbitmq rabbitmqctl add_user convitec convitec123
   docker exec rabbitmq rabbitmqctl set_permissions -p / convitec ".*" ".*" ".*"
   ```
2. Abra el puerto **5672** en el firewall de la PC1.
3. En la PC2, edite `config/config/SJO.json` y `config/config/LIM.json`:
   ```json
   "rabbit": { "host": "<IP de la PC1>", "puerto": 5672, "usuario": "convitec", "clave": "convitec123", ... }
   ```
   (Haga lo mismo en las sedes de la PC1, con `"host": "localhost"`, si quiere usar el mismo usuario.)
4. Arranque cada sede en su computadora con el comando de arriba.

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
| Rutas | Camino más corto (Dijkstra) y recorrido voraz de ejemplo |
| Reservas | Pedir una reserva a otra sede, confirmarla o liberarla (prueba del protocolo) |
| Estado | Conexión con RabbitMQ y contadores de mensajes |

Pedidos, salidas de 11:00 y 15:00, ventas y estadísticas corresponden a la **fase 2**.

## API principal

| Método | Ruta | Descripción |
|---|---|---|
| GET | `/api/inventario/local` | Inventario de la sede |
| GET | `/api/inventario/global` | Catálogo global con disponible por sede |
| POST | `/api/inventario/unidades` | `{ "codigo", "cantidad" }` incorpora unidades y las difunde |
| POST | `/api/inventario/productos` | Registra un producto nuevo (código `SEDE-P0001`) y lo difunde |
| GET | `/api/rutas/camino?destino=` | Camino más corto y motivo si no se puede entregar ahí |
| GET | `/api/rutas/validar?destino=` | ¿Se puede entregar ahí? Con el motivo del rechazo |
| POST | `/api/rutas/recorrido` | Recorrido voraz para una lista de entregas |
| POST | `/api/mensajeria/solicitud-reserva` | Pide una reserva a otra sede |
| POST | `/api/mensajeria/confirmar-reserva?idReserva=` | Confirma: la sede proveedora descuenta |
| POST | `/api/mensajeria/liberar-reserva?idReserva=` | Libera: la sede proveedora devuelve al disponible |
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
- `docs/uml_ConviTEC_v2.mmd`: diagrama de clases en Mermaid (se puede ver en https://mermaid.live). Se actualizará al cerrar la fase 2.
- `docs/CAMBIOS_INTEGRACION.md`: qué se corrigió al unir las partes A, B y C.
