# ConviTEC — Parte B: grafos, rutas y frontend

## Ejecutar

Requiere .NET 10. Desde la carpeta `ConvitecParteb`:

```powershell
dotnet run
```

Abra la dirección local que imprime ASP.NET. La interfaz estática consulta el backend en `/api/rutas`. El archivo `ConvitecParteb/rutas.json` contiene la tabla del enunciado.

## Módulo de rutas

- `ILectorRutas` permite leer la lista del enunciado o la matriz JSON `{ "vertices": [...], "matriz": [[...]] }`. En ambos formatos, cero significa que no hay conexión.
- `GrafoMatriz` representa las rutas bidireccionales con una matriz de adyacencia.
- `MotorRutas` ejecuta Dijkstra con arreglos en O(V²), y recalcula desde cada parada al formar el recorrido voraz.
- Los empates de destino se resuelven con el menor índice de vértice; los pedidos del mismo destino se agrupan.
- Se normaliza el sufijo ` (Sede)`. Las sedes que no admiten entregas se pasan a `MotorRutas` desde configuración.
- Las aristas duplicadas en cualquier dirección se consolidan conservando el menor tiempo.

La estrategia voraz selecciona el destino más cercano en cada paso. Es simple y cumple el procedimiento del enunciado, pero no garantiza que la suma total del recorrido sea la mínima posible: una elección local puede dejar un orden global más largo.

## Rutas HTTP

- `GET /api/rutas/ubicaciones`
- `GET /api/rutas/camino?origen=San%20Jos%C3%A9&destino=Lim%C3%B3n`
- `POST /api/rutas/recorrido` con `{ "origen": "San José", "entregas": [{ "idPedido": "P-1", "destino": "Cartago" }] }`

El frontend actual es una demostración enfocada en consultas de rutas. El proyecto original está vacío y no incluye las estructuras de A ni la configuración de C; por eso se utiliza una lista propia pequeña como adaptador temporal y la sede que no acepta destinos se configura en `Program.cs`.
