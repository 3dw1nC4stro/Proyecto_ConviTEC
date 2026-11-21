# Parte B: grafos y rutas

## Ejecutar la aplicación

Desde la carpeta `ConvitecParteb`, ejecute:

```powershell
dotnet run
```

La aplicación lee las conexiones de `rutas.json` y muestra la página web local indicada en la terminal.

## Configuración de sedes

Las cuatro sedes y sus vértices se leen de `config/sedes.json`, en el arreglo `sedesConocidas`. Cada elemento debe incluir `verticeGrafo`. La sede activa para la demostración se indica con `verticeGrafo` en la raíz del archivo.

Para usar directamente el archivo de configuración de C, defina la variable de entorno `CONVITEC_CONFIG` con la ruta del JSON. El lector utiliza la propiedad `sedesConocidas` que comparte ese formato. Así, el código no fija Liberia ni los códigos de las sedes.

Los vértices configurados como sedes no se aceptan como destinos de entrega. `MotorRutas.ValidarRuta` devuelve falso si el destino es una sede, no existe o no se puede alcanzar.

## Ejecutar pruebas

Desde la raíz del repositorio, ejecute:

```powershell
dotnet test ConvitecParteb.Pruebas/ConvitecParteb.Pruebas.csproj
```

Las pruebas cubren las distancias de ejemplo, destinos de sede, destinos inalcanzables, grafo vacío, origen inválido, lectura de matriz y agrupamiento de varios pedidos en una parada.
