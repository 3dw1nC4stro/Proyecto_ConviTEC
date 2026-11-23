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
| SUP-10 | Integración | Hasta que exista ServicioPedidos (fase 2), las reservas entre sedes se prueban desde la pestaña "Reservas" (solicitar, confirmar, liberar). | Permite demostrar el protocolo de reservas antes de tener el flujo completo de pedidos. |
