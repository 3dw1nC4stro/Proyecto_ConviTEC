WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
WebApplication app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

string archivoRutas = Path.Combine(AppContext.BaseDirectory, "rutas.json");
if (!File.Exists(archivoRutas)) archivoRutas = Path.Combine(Directory.GetCurrentDirectory(), "rutas.json");
Lista<Ruta> rutas = new LectorRutasSelector().Leer(archivoRutas);
Lista<Ubicacion> ubicaciones = new Lista<Ubicacion>();
for (int i = 0; i < rutas.Cantidad; i++)
{
    AgregarUbicacion(rutas.Obtener(i).Origen);
    AgregarUbicacion(rutas.Obtener(i).Destino);
}
Ubicacion[] arregloUbicaciones = new Ubicacion[ubicaciones.Cantidad];
for (int i = 0; i < arregloUbicaciones.Length; i++) arregloUbicaciones[i] = ubicaciones.Obtener(i);
GrafoMatriz grafo = new GrafoMatriz(arregloUbicaciones, rutas);

MotorRutas motor = new MotorRutas(grafo, ["Liberia"]);

app.MapGet("/api/rutas/ubicaciones", () =>
{
    string[] nombres = new string[arregloUbicaciones.Length];
    for (int i = 0; i < nombres.Length; i++) nombres[i] = arregloUbicaciones[i].Nombre;
    return nombres;
});
app.MapGet("/api/rutas/camino", (string origen, string destino) =>
{
    try
    {
        ResultadoDijkstra resultado = motor.CalcularCamino(origen);
        int indice = grafo.IndiceDe(destino);
        Lista<int> indices = resultado.ReconstruirCamino(indice);
        string[] camino = new string[indices.Cantidad];
        for (int i = 0; i < camino.Length; i++) camino[i] = grafo.Ubicacion(indices.Obtener(i)).Nombre;
        return Results.Ok(new { alcanzable = resultado.EsAlcanzable(indice), tiempoMin = resultado.TiempoHasta(indice), camino });
    }
    catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
});
app.MapPost("/api/rutas/recorrido", (SolicitudRecorrido solicitud) =>
{
    try { return Results.Ok(motor.CalcularRecorrido(solicitud.Origen, solicitud.Entregas)); }
    catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
});
app.MapGet("/api/rutas/demo", () => new
{
    sede = "San Jos\u00E9",
    entregas = new[] { new SolicitudEntrega("P-001", "Cartago"), new SolicitudEntrega("P-002", "Lim\u00F3n"), new SolicitudEntrega("P-003", "Heredia") }
});
app.Run();

void AgregarUbicacion(string nombre)
{
    for (int i = 0; i < ubicaciones.Cantidad; i++) if (ubicaciones.Obtener(i).Nombre == nombre) return;
    ubicaciones.Agregar(new Ubicacion(nombre));
}
