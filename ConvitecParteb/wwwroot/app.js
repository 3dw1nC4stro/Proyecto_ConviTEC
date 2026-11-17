const origen = document.querySelector('#origen');
const destino = document.querySelector('#destino');
const resultado = document.querySelector('#resultado');
const panelRecorrido = document.querySelector('#recorrido');

async function cargarUbicaciones() {
  const respuesta = await fetch('/api/rutas/ubicaciones');
  const nombres = await respuesta.json();
  for (const nombre of nombres) {
    origen.add(new Option(nombre, nombre));
    destino.add(new Option(nombre, nombre));
  }
  origen.value = nombres.includes('San José') ? 'San José' : nombres[0];
  destino.value = nombres.find(nombre => nombre !== origen.value) ?? nombres[0];
}

document.querySelector('#consultar').addEventListener('click', async () => {
  const url = `/api/rutas/camino?origen=${encodeURIComponent(origen.value)}&destino=${encodeURIComponent(destino.value)}`;
  const respuesta = await fetch(url);
  const datos = await respuesta.json();
  if (!respuesta.ok) { resultado.textContent = datos.error; return; }
  if (!datos.alcanzable) { resultado.textContent = 'No existe una ruta entre estas ubicaciones.'; return; }
  resultado.innerHTML = `<strong>${datos.tiempoMin} min</strong><br>${datos.camino.join(' → ')}`;
});

document.querySelector('#demo').addEventListener('click', async () => {
  panelRecorrido.textContent = 'Calculando recorrido…';
  const datos = await (await fetch('/api/rutas/demo')).json();
  const respuesta = await fetch('/api/rutas/recorrido', {
    method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ origen: datos.sede, entregas: datos.entregas })
  });
  const recorrido = await respuesta.json();
  if (!respuesta.ok) { panelRecorrido.textContent = recorrido.error; return; }
  if (recorrido.paradas.length === 0) { panelRecorrido.textContent = 'No hay entregas alcanzables para mostrar.'; return; }
  panelRecorrido.innerHTML = recorrido.paradas.map((parada, i) =>
    `<div><strong>${i + 1}. ${parada.destino}</strong> · ${parada.tiempoTramoMin} min<br><span class="muted">${parada.caminoIntermedio.join(' → ')} · Pedidos: ${parada.pedidos.join(', ')}</span></div>`
  ).join('<hr>') + `<hr><strong>Tiempo total: ${recorrido.tiempoTotalMin} min</strong>` +
    (recorrido.noAlcanzables.length ? `<br><span class="muted">No alcanzables: ${recorrido.noAlcanzables.map(x => x.destino).join(', ')}</span>` : '');
});

cargarUbicaciones().catch(() => { resultado.textContent = 'No se pudieron cargar las rutas. Revisa el archivo rutas.json.'; });
