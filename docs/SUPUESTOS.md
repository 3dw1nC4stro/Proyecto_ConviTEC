# Supuestos del proyecto ConviTEC

Decisiones que tomó el equipo donde el enunciado no define el comportamiento.

| ID | Módulo | Supuesto | Justificación |
|---|---|---|---|
| SUP-01 | Estructuras | `ListaArreglo`, `ListaEnlazada` y `Cola` no aceptan `null`: `Agregar`/`Encolar` lanzan `ArgumentNullException`; `Contiene`/`Eliminar` con `null` devuelven `false`. | Ningún dato del dominio (productos, pedidos, mensajes) es válido como `null`; rechazarlo en la entrada evita errores silenciosos más adelante. |
| SUP-02 | Estructuras | Las listas permiten elementos duplicados; `Eliminar` quita solo la primera aparición. | Mismo comportamiento esperado de una lista general. La unicidad por clave la garantiza `IIndice` (AVL), no las listas. |
| SUP-03 | Dominio | En una sincronización completa (`ReemplazarDeSede`), los productos que la sede tenía y ya no reporta quedan en 0 para esa sede. | La respuesta de sincronización es el inventario completo de la sede: si un producto no viene, no tiene disponible. |
| SUP-04 | Dominio | El inventario global guarda el **disponible** (cantidad − reservada), no la cantidad física. | Es el dato que necesita `AsignadorSedes` para elegir proveedora; las unidades reservadas ya están comprometidas. |
| SUP-05 | Dominio | La versión de un `ItemInventario` sube en **cada** cambio (agregar, reservar, liberar, descontar). | Cualquier cambio puede alterar el disponible; una regla única evita casos especiales. |
| SUP-06 | Dominio | La expiración de una reserva se mide con el reloj de la sede **proveedora**, desde que la registró. | Evita errores por diferencias de hora entre las computadoras. |
| SUP-07 | Integración | La primera vez que arranca una sede (sin archivos en `datos/<SEDE>`), carga el catálogo y sus cantidades desde `config/semilla`. Después siempre usa sus archivos. | Permite demostrar el sistema desde cero y reiniciar borrando `datos/<SEDE>`. |
| SUP-08 | Integración | Todo producto del catálogo existe en el inventario local de cada sede (con 0 si no lo tiene). | Así cualquier sede puede incorporar unidades de cualquier producto del catálogo global. |
| SUP-09 | Integración | Al arrancar, cada sede pide el inventario de las demás **y anuncia el suyo** (RespuestaSincronizacion en difusión). | Las sedes que ya estaban encendidas ven de inmediato a la que acaba de arrancar. |
| SUP-10 | Integración | La pestaña "Reservas" se conserva para probar el protocolo a mano (solicitar, confirmar, liberar). Sus reservas llevan `DEMO` en el id de pedido y ServicioPedidos no las libera. | Permite mostrar el protocolo paso a paso en la defensa, además del flujo automático de los pedidos. |
| SUP-11 | Inventario | Cada item de inventario nace con versión = milisegundos desde 1970 según el reloj de la sede (luego sube de 1 en 1, SUP-05). | Si se borra `datos/<SEDE>` con las demás sedes encendidas, las versiones nuevas superan a las viejas y DEC-19 no ignora el inventario reiniciado. |
| SUP-12 | Salidas | La fecha de una venta es la hora simulada de llegada: hora de la salida + minutos recorridos hasta esa parada. | Coherente con DEC-24 (reloj simulado): una salida de 11:00 que tarda 20 min registra la venta a las 11:20. |
| SUP-13 | Salidas | Si el vehículo llega a una parada pero la sede no puede registrar la entrega (pedido en conflicto o inexistente), ese pedido queda "No entregado" con su motivo, sin venta. Un recorrido sin ninguna entrega registrada no cuenta para el rendimiento. | El tiempo del viaje sí ocurrió (DEC-26), pero no hay monto que medir (DEC-29); así no aparece un "peor recorrido" de ₡0. |
| SUP-14 | Pedidos | Las entregas solo ocurren desde una salida (se eliminó la entrega manual por API). Al arrancar, la sede reconcilia pedidos y salidas: un pedido confirmado sin salida se asigna; uno entregado por la salida sin venta se completa. | Una sola forma de entregar evita estados contradictorios entre `pedidos.json` y `salidas.json`, que se guardan por separado. |
| SUP-15 | Pedidos | Los rechazos se recuerdan en memoria (los últimos 20) para mostrarlos con su motivo; no se guardan en disco. | DEC-12: los pedidos rechazados no forman parte del historial. |
| SUP-16 | Estadísticas | "Productos más vendidos" se ordena por ingresos (unidades × precio), igual que el producto estrella; ante empate, código menor. | Un solo criterio para el ranking y el producto estrella (DEC-31). |
