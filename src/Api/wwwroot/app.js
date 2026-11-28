// ConviTEC · interfaz de la sede. Toda la lógica (ordenar, filtrar, calcular rutas) vive en el backend;
// aquí solo se muestran los datos. Los textos se escapan porque pueden venir de otras sedes.

const $ = selector => document.querySelector(selector);
const esc = valor => String(valor ?? '').replace(/[&<>"']/g,
  c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const colones = n => '₡' + Number(n).toLocaleString('es-CR', { maximumFractionDigits: 2 });

let sedeActual = null;
let productosLocales = [];

// ---------------------------------------------------------------- utilidades HTTP
async function api(url, opciones) {
  const respuesta = await fetch(url, opciones);
  let datos = null;
  try { datos = await respuesta.json(); } catch { /* respuesta sin cuerpo */ }
  if (!respuesta.ok) {
    throw new Error(datos?.error || datos?.detalle || datos?.descripcion || datos?.title || `Error ${respuesta.status}`);
  }
  return datos;
}
const post = (url, cuerpo) => api(url, {
  method: 'POST', headers: { 'Content-Type': 'application/json' },
  body: cuerpo === undefined ? undefined : JSON.stringify(cuerpo)
});

function avisar(texto, esError = false) {
  const aviso = $('#aviso');
  aviso.textContent = texto;
  aviso.className = 'aviso' + (esError ? ' error' : '');
  clearTimeout(avisar.temporizador);
  avisar.temporizador = setTimeout(() => aviso.classList.add('oculto'), 5000);
}

// ---------------------------------------------------------------- navegación
function mostrar(seccion) {
  document.querySelectorAll('[data-panel]').forEach(p => p.classList.toggle('oculto', p.dataset.panel !== seccion));
  document.querySelectorAll('#menu a').forEach(a => a.classList.toggle('activa', a.dataset.seccion === seccion));
  const cargar = { inventario: cargarInventario, catalogo: cargarCatalogo, rutas: cargarRutas, reservas: cargarReservas, estado: cargarEstado,
    pedidos: cargarPedidos, salidas: cargarSalidas, estadisticas: cargarEstadisticas }[seccion];
  cargar?.().catch(e => avisar(e.message, true));
}
window.addEventListener('hashchange', () => mostrar(location.hash.slice(1) || 'inventario'));

// ---------------------------------------------------------------- encabezado
async function cargarSede() {
  const estado = await api('/api/estado');
  sedeActual = estado;
  $('#nombre-sede').textContent = `Sede ${estado.nombre} (${estado.codigo})`;
  document.title = `ConviTEC · ${estado.nombre}`;
  const conectada = estado.mensajeria?.conectado;
  const badge = $('#estado-mensajeria');
  badge.textContent = conectada ? '● RabbitMQ conectado' : '● Modo autónomo (sin RabbitMQ)';
  badge.classList.toggle('alerta', !conectada);
}

// ---------------------------------------------------------------- inventario local
async function cargarInventario() {
  productosLocales = await api('/api/inventario/local');
  $('#tabla-local').innerHTML = productosLocales.map(p => `<tr>
      <td>${esc(p.codigo)}</td><td>${esc(p.nombre)}</td><td>${esc(p.categoria)}</td>
      <td class="num">${colones(p.precio)}</td><td class="num">${p.cantidad}</td>
      <td class="num">${p.reservada}</td><td class="num"><strong>${p.disponible}</strong></td></tr>`).join('')
    || '<tr><td colspan="7" class="muted">No hay productos.</td></tr>';
  llenarProductos('#unidades-producto');
}

function llenarProductos(selector) {
  const select = $(selector);
  const elegido = select.value;
  select.innerHTML = productosLocales.map(p => `<option value="${esc(p.codigo)}">${esc(p.codigo)} · ${esc(p.nombre)}</option>`).join('');
  if (elegido) select.value = elegido;
}

$('#form-unidades').addEventListener('submit', async evento => {
  evento.preventDefault();
  try {
    const item = await post('/api/inventario/unidades', {
      codigo: $('#unidades-producto').value, cantidad: Number($('#unidades-cantidad').value)
    });
    avisar(`${item.nombre}: ahora hay ${item.cantidad} (disponible ${item.disponible}). Cambio difundido a las demás sedes.`);
    await cargarInventario();
  } catch (e) { avisar(e.message, true); }
});

// ---------------------------------------------------------------- catálogo global
async function cargarCatalogo() {
  const catalogo = await api('/api/inventario/global');
  const sedes = [];
  catalogo.forEach(p => p.porSede.forEach(s => { if (!sedes.includes(s.sede)) sedes.push(s.sede); }));
  $('#cabecera-global').innerHTML = `<tr><th>Código</th><th>Producto</th><th>Categoría</th><th class="num">Precio</th>
      ${sedes.map(s => `<th class="num">${esc(s)}</th>`).join('')}<th class="num">Total</th></tr>`;
  $('#tabla-global').innerHTML = catalogo.map(p => {
    const celdas = sedes.map(s => {
      const dato = p.porSede.find(x => x.sede === s);
      return `<td class="num ${dato && dato.disponible > 0 ? '' : 'muted'}">${dato ? dato.disponible : '—'}</td>`;
    }).join('');
    return `<tr><td>${esc(p.codigo)}</td><td>${esc(p.nombre)}</td><td>${esc(p.categoria)}</td>
      <td class="num">${colones(p.precio)}</td>${celdas}<td class="num"><strong>${p.total}</strong></td></tr>`;
  }).join('') || '<tr><td class="muted">El catálogo está vacío.</td></tr>';
}

$('#form-producto').addEventListener('submit', async evento => {
  evento.preventDefault();
  try {
    const producto = await post('/api/inventario/productos', {
      nombre: $('#producto-nombre').value, categoria: $('#producto-categoria').value,
      descripcion: $('#producto-descripcion').value, precio: Number($('#producto-precio').value),
      cantidadInicial: Number($('#producto-cantidad').value || 0)
    });
    avisar(`Producto ${producto.codigo} registrado y difundido.`);
    evento.target.reset();
    await cargarCatalogo();
  } catch (e) { avisar(e.message, true); }
});

// ---------------------------------------------------------------- rutas (parte B)
async function cargarRutas() {
  if ($('#origen').options.length) return;
  const datos = await api('/api/rutas/ubicaciones');
  for (const nombre of datos.ubicaciones) {
    const etiqueta = datos.sedes.includes(nombre) ? `${nombre} (sede)` : nombre;
    $('#origen').add(new Option(etiqueta, nombre));
    $('#destino').add(new Option(etiqueta, nombre));
  }
  $('#origen').value = datos.origen;
  $('#destino').value = datos.ubicaciones.find(n => !datos.sedes.includes(n)) ?? datos.ubicaciones[0];
}

$('#consultar').addEventListener('click', async () => {
  try {
    const url = `/api/rutas/camino?origen=${encodeURIComponent($('#origen').value)}&destino=${encodeURIComponent($('#destino').value)}`;
    const datos = await api(url);
    let html = datos.alcanzable
      ? `<strong>${datos.tiempoMin} min</strong><br>${datos.camino.map(esc).join(' → ')}`
      : 'No existe una ruta entre estas ubicaciones.';
    if (datos.motivoRechazoEntrega && datos.alcanzable) {
      html += `<br><span class="muted">Un pedido a este destino se rechazaría: ${esc(datos.motivoRechazoEntrega)}</span>`;
    }
    $('#resultado').innerHTML = html;
  } catch (e) { $('#resultado').textContent = e.message; }
});

$('#demo').addEventListener('click', async () => {
  const panel = $('#recorrido');
  panel.textContent = 'Calculando recorrido…';
  try {
    const solicitud = await api('/api/rutas/demo');
    const recorrido = await post('/api/rutas/recorrido', solicitud);
    if (recorrido.paradas.length === 0) { panel.textContent = 'No hay entregas alcanzables desde esta sede.'; return; }
    panel.innerHTML = recorrido.paradas.map((parada, i) =>
      `<div><strong>${i + 1}. ${esc(parada.destino)}</strong> · ${parada.tiempoTramoMin} min (acumulado ${parada.tiempoAcumuladoMin})<br>
       <span class="muted">${parada.caminoIntermedio.map(esc).join(' → ')} · Pedidos: ${parada.pedidos.map(esc).join(', ')}</span></div>`
    ).join('<hr>') + `<hr><strong>Tiempo total: ${recorrido.tiempoTotalMin} min</strong>` +
      (recorrido.noAlcanzables.length
        ? `<br><span class="muted">Inalcanzables desde esta sede: ${recorrido.noAlcanzables.map(x => esc(x.destino)).join(', ')}</span>` : '');
  } catch (e) { panel.textContent = e.message; }
});

// ---------------------------------------------------------------- reservas entre sedes
async function cargarReservas() {
  if (!productosLocales.length) productosLocales = await api('/api/inventario/local');
  llenarProductos('#reserva-producto');
  const estado = await api('/api/estado');
  const select = $('#reserva-sede');
  if (!select.options.length) {
    // Las sedes salen de la configuración (pueden cambiar en la defensa, DEC-20).
    (estado.codigosSedes || []).filter(c => c !== estado.codigo).forEach(c => select.add(new Option(c, c)));
  }
  const respuestas = await api('/api/mensajeria/respuestas-reserva');
  $('#tabla-respuestas').innerHTML = respuestas.slice().reverse().map(r => `<tr>
      <td>${esc(r.idReserva)}</td><td>${esc(r.sedeOrigen)}</td>
      <td>${r.aceptada ? '<span class="ok">Aceptada</span>' : '<span class="mal">Rechazada</span>'}</td>
      <td class="muted">${esc(r.motivo)}</td>
      <td>${r.aceptada ? `<button class="mini" data-confirmar="${esc(r.idReserva)}">Confirmar</button>
                          <button class="mini secundario" data-liberar="${esc(r.idReserva)}">Liberar</button>` : ''}</td></tr>`).join('')
    || '<tr><td colspan="5" class="muted">Todavía no hay respuestas.</td></tr>';
}

$('#form-reserva').addEventListener('submit', async evento => {
  evento.preventDefault();
  try {
    const resultado = await post('/api/mensajeria/solicitud-reserva', {
      sedeDestino: $('#reserva-sede').value, idPedido: 'DEMO-' + Date.now(),
      codigoProducto: $('#reserva-producto').value, cantidad: Number($('#reserva-cantidad').value)
    });
    avisar(resultado.publicado ? 'Solicitud enviada. La respuesta aparece en unos segundos.' : resultado.detalle, !resultado.publicado);
    setTimeout(() => cargarReservas().catch(() => {}), 1500);
  } catch (e) { avisar(e.message, true); }
});

$('#tabla-respuestas').addEventListener('click', async evento => {
  const id = evento.target.dataset.confirmar || evento.target.dataset.liberar;
  if (!id) return;
  const accion = evento.target.dataset.confirmar ? 'confirmar-reserva' : 'liberar-reserva';
  try {
    const r = await post(`/api/mensajeria/${accion}?idReserva=${encodeURIComponent(id)}`);
    avisar(r.descripcion);
    await cargarReservas();
  } catch (e) { avisar(e.message, true); }
});
$('#refrescar-reservas').addEventListener('click', () => cargarReservas().catch(e => avisar(e.message, true)));

// ---------------------------------------------------------------- estado
async function cargarEstado() {
  const sede = await api('/api/estado');
  const mensajeria = await api('/api/mensajeria/estado');
  const filas = pares => pares.map(([k, v]) => `<dt>${esc(k)}</dt><dd>${esc(v)}</dd>`).join('');
  $('#datos-sede').innerHTML = filas([
    ['Código', sede.codigo], ['Nombre', sede.nombre], ['Vértice del grafo', sede.verticeGrafo],
    ['Estado', sede.estado], ['Hora local', sede.horaLocal], ['Sedes conocidas', sede.sedesConocidas]]);
  const r = mensajeria.resumen || {};
  $('#datos-mensajeria').innerHTML = filas([
    ['Conexión', mensajeria.detalle], ['Cola', mensajeria.cola], ['Exchange', mensajeria.exchange],
    ['Recibidos', r.recibidos ?? 0], ['Aplicados', r.aplicados ?? 0], ['Duplicados descartados', r.duplicados ?? 0],
    ['Publicados', r.publicados ?? 0], ['Omitidos (sin conexión)', r.omitidos ?? 0],
    ['Reservas esperando respuesta', (mensajeria.reservasPendientes || []).length]]);
}
$('#refrescar-estado').addEventListener('click', () => cargarEstado().catch(e => avisar(e.message, true)));

// ---------------------------------------------------------------- salidas, entregas y estadísticas (parte B)
const nombreEstadoSalida = estado => ['Programada', 'En curso', 'Completada'][Number(estado)] || String(estado);
const mostrarFecha = fecha => new Date(fecha).toLocaleString('es-CR');
const completarDosDigitos = numero => String(numero).padStart(2, '0');
const fechaParaEntrada = fecha => {
  const valor = new Date(fecha);
  return `${valor.getFullYear()}-${completarDosDigitos(valor.getMonth() + 1)}-${completarDosDigitos(valor.getDate())}T${completarDosDigitos(valor.getHours())}:${completarDosDigitos(valor.getMinutes())}`;
};

async function cargarPedidosSalida() {
  const pedidos = await api('/api/salidas/pedidos');
  $('#tabla-pedidos-salida').innerHTML = pedidos.map(p => `<tr>
    <td>${esc(p.idPedido)}</td><td>${esc(p.destino)}</td><td>${esc(p.idSalida)}</td>
    <td>${esc(['Pendiente', 'Entregado', 'No alcanzable', 'No entregado'][Number(p.estado)] || p.estado)}</td>
    <td class="num">${colones(p.montoTotal)}</td></tr>`).join('')
    || '<tr><td colspan="5" class="muted">Todavía no se han recibido pedidos confirmados.</td></tr>';
}

async function cargarHoraSimulada() {
  const reloj = await api('/api/salidas/reloj');
  $('#hora-simulada').textContent = `Hora simulada: ${mostrarFecha(reloj.horaLocal)}`;
  $('#entrada-reloj').value = fechaParaEntrada(reloj.horaLocal);
}

async function cargarSalidas() {
  const salidas = await api('/api/salidas');
  await cargarHoraSimulada();
  await cargarPedidosSalida();
  $('#lista-salidas').innerHTML = salidas.slice().reverse().map(s => {
    const botones = s.estado === 0 || s.estado === 'Programada'
      ? `<button data-accion-salida="iniciar" data-id-salida="${esc(s.id)}">Iniciar salida</button>`
      : s.estado === 1 || s.estado === 'EnCurso'
        ? `<button data-accion-salida="siguiente" data-id-salida="${esc(s.id)}">Siguiente entrega</button><button class="secundario" data-accion-salida="completar" data-id-salida="${esc(s.id)}">Completar recorrido</button>` : '';
    const paradas = (s.paradas || []).map(p => esc(p.destino)).join(' → ') || 'Sin entregas todavía';
    return `<article class="card salida-card"><div class="card-title"><div><p class="eyebrow">SALIDA ${esc(s.id)}</p><h2>${mostrarFecha(s.fechaHoraProgramada)} · ${nombreEstadoSalida(s.estado)}</h2></div></div>
      <p class="help">Origen: ${esc(s.origen)} · Ubicación actual: ${esc(s.ubicacionActual)} · Tiempo recorrido: ${s.tiempoTotalMin} min</p>
      <p class="help">Pedidos: ${(s.pedidos || []).length} · Recorrido: ${paradas}</p>
      <div class="acciones-salida">${botones}</div>
      <table><thead><tr><th>Pedido</th><th>Destino</th><th>Estado</th><th class="num">Monto</th></tr></thead><tbody>${(s.pedidos || []).map(p => `<tr><td>${esc(p.idPedido)}</td><td>${esc(p.destino)}</td><td>${esc(['Pendiente', 'Entregado', 'No alcanzable', 'No entregado'][Number(p.estado)] || p.estado)}</td><td class="num">${colones(p.montoTotal)}</td></tr>`).join('') || '<tr><td colspan="4" class="muted">No hay pedidos asignados a esta salida.</td></tr>'}</tbody></table></article>`;
  }).join('') || '<article class="card muted">No hay salidas registradas.</article>';
}

async function cargarEstadisticas() {
  const [resumen, ventas, recorridos] = await Promise.all([
    api('/api/estadisticas'), api('/api/estadisticas/ventas'), api('/api/salidas/recorridos')]);

  $('#kpi-ventas').textContent = resumen.cantidadVentas;
  $('#kpi-unidades').textContent = resumen.unidadesVendidas;
  $('#kpi-ingresos').textContent = colones(resumen.ingresoTotal);

  const estrella = resumen.productoEstrella;
  $('#producto-estrella').innerHTML = estrella
    ? `<strong>${esc(estrella.codigo)} · ${esc(estrella.nombre)}</strong><br>${estrella.unidades} u. × ${colones(estrella.precioUnitario)} = <strong>${colones(estrella.ingresos)}</strong>`
    : 'Todavía no hay ventas.';

  const peor = resumen.peorRecorrido;
  $('#peor-recorrido').innerHTML = peor
    ? `<strong>Salida ${esc(peor.idSalida)}</strong> · ${esc(peor.inicioLocal)}<br>
       Rendimiento: <strong>${colones(peor.rendimiento)} por minuto</strong> (${colones(peor.montoTotal)} en ${peor.tiempoTotalMin} min)<br>
       Recorrido: ${peor.paradas.map(esc).join(' → ')}<br>
       Pedidos: ${peor.pedidos.map(p => `${esc(p.idPedido)} (${esc(p.destino)}, ${p.unidades} u., ${colones(p.monto)})`).join('; ')}`
    : 'Todavía no hay recorridos completados.';

  $('#tabla-mas-vendidos').innerHTML = resumen.productosMasVendidos.map((p, i) => `<tr>
      <td>${i + 1}</td><td>${esc(p.codigo)}</td><td>${esc(p.nombre)}</td><td class="num">${p.unidades}</td>
      <td class="num">${colones(p.precioUnitario)}</td><td class="num"><strong>${colones(p.ingresos)}</strong></td></tr>`).join('')
    || '<tr><td colspan="6" class="muted">Todavía no hay ventas.</td></tr>';

  $('#tabla-ventas').innerHTML = ventas.map(v => `<tr>
      <td>${esc(v.fechaLocal)}</td><td>${esc(v.id)}</td><td>${esc(v.idPedido)}</td><td>${esc(v.destino)}</td>
      <td>${v.lineas.map(l => `${esc(l.nombre)} × ${l.cantidad} @ ${colones(l.precioUnitario)} = ${colones(l.subtotal)}`).join('<br>')}</td>
      <td class="num">${v.unidades}</td><td class="num"><strong>${colones(v.montoTotal)}</strong></td></tr>`).join('')
    || '<tr><td colspan="7" class="muted">Todavía no hay ventas.</td></tr>';

  $('#tabla-recorridos').innerHTML = recorridos.map(r => `<tr><td>${esc(r.idSalida)}</td><td>${mostrarFecha(r.fechaHoraInicio)}</td>
      <td class="num">${colones(r.montoTotal)}</td><td class="num">${r.tiempoTotalMin} min</td>
      <td class="num">${colones(r.montoTotal / r.tiempoTotalMin)}/min</td><td>${(r.idsPedidos || []).map(esc).join(', ')}</td></tr>`).join('')
    || '<tr><td colspan="6" class="muted">No hay recorridos en el historial.</td></tr>';
}

$('#refrescar-pedidos').addEventListener('click', () => cargarPedidos().catch(e => avisar(e.message, true)));
$('#refrescar-salidas').addEventListener('click', () => cargarSalidas().catch(e => avisar(e.message, true)));
$('#refrescar-estadisticas').addEventListener('click', () => cargarEstadisticas().catch(e => avisar(e.message, true)));

$('#form-reloj').addEventListener('submit', async evento => {
  evento.preventDefault();
  try {
    await post('/api/salidas/reloj/fijar', { horaLocal: $('#entrada-reloj').value });
    avisar('Se actualizó el reloj simulado.');
    await cargarSalidas();
  } catch (e) { avisar(e.message, true); }
});

$('#avanzar-reloj').addEventListener('click', async () => {
  try {
    await post('/api/salidas/reloj/avanzar', { minutos: 15 });
    await cargarSalidas();
    avisar('El reloj avanzó 15 minutos.');
  } catch (e) { avisar(e.message, true); }
});

$('#lista-salidas').addEventListener('click', async evento => {
  const boton = evento.target.closest('[data-accion-salida]');
  if (!boton) return;
  try {
    const id = encodeURIComponent(boton.dataset.idSalida);
    const accion = boton.dataset.accionSalida;
    const respuesta = await post(`/api/salidas/${id}/${accion}`);
    if (accion === 'siguiente') {
      const noEntregados = (respuesta.pedidosNoEntregados || []).length
        ? ` No se pudo registrar: ${respuesta.pedidosNoEntregados.join('; ')}` : '';
      avisar(respuesta.hayEntrega
        ? `Entrega en ${respuesta.parada.destino} (pedidos ${respuesta.parada.pedidos.join(', ')}). Tiempo del recorrido: ${respuesta.tiempoTotalMin} min.${noEntregados}`
        : 'No quedan destinos alcanzables. La salida terminó.', noEntregados !== '');
    } else if (accion === 'completar') {
      avisar('Se completó el recorrido.');
    } else {
      avisar('La salida inició.');
    }
    await cargarSalidas();
  } catch (e) { avisar(e.message, true); }
});

// ---------------------------------------------------------------- pedidos
let catalogoPedido = [];      // productos del catálogo global con su disponible total
const estadoPedido = e => `<span class="estado-pill ${esc(e)}">${esc({ PENDIENTE_RESERVA: 'Esperando reservas',
  PENDIENTE_ENTREGA: 'Por entregar', ENTREGADO: 'Entregado' }[e] || e)}</span>`;
// Las líneas del mismo producto (surtidas por varias sedes) se muestran juntas: "Pan cuadrado × 25".
function resumenLineas(lineas) {
  const juntas = [];
  for (const l of lineas || []) {
    const previa = juntas.find(x => x.codigoProducto === l.codigoProducto);
    if (previa) { previa.cantidad += l.cantidad; previa.sedes.push(l.sedeProveedora); }
    else juntas.push({ ...l, sedes: [l.sedeProveedora] });
  }
  return juntas.map(l => `${esc(l.nombre || l.codigoProducto)} × ${l.cantidad} <span class="muted">(${l.sedes.map(esc).join(', ')})</span>`).join('<br>');
}

async function prepararFormularioPedido() {
  catalogoPedido = await api('/api/inventario/global');
  const destino = $('#pedido-destino');
  if (!destino.options.length) {
    const datos = await api('/api/rutas/ubicaciones');
    // No se entrega en las sedes (DEC-04): no se ofrecen como destino.
    datos.ubicaciones.filter(n => !datos.sedes.includes(n)).forEach(n => destino.add(new Option(n, n)));
  }
  if (!$('#lineas-pedido').children.length) agregarLinea();
  document.querySelectorAll('#lineas-pedido tr').forEach(actualizarDisponible);
}

function opcionesProducto(elegido) {
  return catalogoPedido.map(p => `<option value="${esc(p.codigo)}" ${p.codigo === elegido ? 'selected' : ''}>${esc(p.codigo)} · ${esc(p.nombre)} · ${colones(p.precio)}</option>`).join('');
}
function agregarLinea() {
  const fila = document.createElement('tr');
  fila.innerHTML = `<td><select class="linea-producto">${opcionesProducto()}</select></td><td class="num linea-disponible"></td>
    <td class="num"><input class="linea-cantidad" type="number" min="1" value="1" required></td>
    <td><button type="button" class="mini secundario quitar-linea">Quitar</button></td>`;
  $('#lineas-pedido').appendChild(fila);
  actualizarDisponible(fila);
}
function actualizarDisponible(fila) {
  const codigo = fila.querySelector('.linea-producto').value;
  const producto = catalogoPedido.find(p => p.codigo === codigo);
  fila.querySelector('.linea-disponible').textContent = producto ? producto.total : '—';
}
$('#agregar-linea').addEventListener('click', agregarLinea);
$('#lineas-pedido').addEventListener('change', e => { if (e.target.matches('.linea-producto')) actualizarDisponible(e.target.closest('tr')); });
$('#lineas-pedido').addEventListener('click', e => {
  if (!e.target.matches('.quitar-linea')) return;
  if ($('#lineas-pedido').children.length > 1) e.target.closest('tr').remove();
});

function mostrarResultadoPedido(html, tipo) {
  const caja = $('#resultado-pedido');
  caja.className = 'resultado' + (tipo === 'ok' ? ' ok-box' : tipo === 'error' ? ' error-box' : '');
  caja.innerHTML = html;
}

// La API responde de inmediato con el pedido en PENDIENTE_RESERVA; aquí se consulta su estado
// cada segundo hasta 30 s (DEC-11), que es lo máximo que la sede espera las respuestas de reserva.
async function esperarResultado(id) {
  const limite = Date.now() + 31000;
  while (Date.now() < limite) {
    let pedido = null;
    try { pedido = await api(`/api/pedidos/${encodeURIComponent(id)}`); }
    catch {
      // Ya no existe: se rechazó (los rechazados no se guardan, DEC-12). Se busca su motivo.
      const rechazos = await api('/api/pedidos/rechazos');
      const r = rechazos.slice().reverse().find(x => (x.motivo || '').includes(id));
      return mostrarResultadoPedido(`<strong>Pedido ${esc(id)} rechazado.</strong><br>${esc(r ? r.motivo : 'Se canceló y se liberaron sus reservas.')}`, 'error');
    }
    if (pedido.estado !== 'PENDIENTE_RESERVA') {
      return mostrarResultadoPedido(`<strong>Pedido ${esc(id)} aceptado</strong> · total ${colones(pedido.total)}<br>
        ${resumenLineas(pedido.lineas)}<br>Saldrá en la salida <strong>${esc(pedido.idSalida || '—')}</strong> hacia ${esc(pedido.destino)}.` +
        (pedido.enConflicto ? `<br><span class="mal">Atención: ${esc(pedido.motivoConflicto)}</span>` : ''), 'ok');
    }
    mostrarResultadoPedido(`Pedido ${esc(id)}: esperando la respuesta de las sedes proveedoras… (${Math.max(0, Math.round((limite - Date.now()) / 1000))} s)`);
    await new Promise(r => setTimeout(r, 1000));
  }
  mostrarResultadoPedido(`Pedido ${esc(id)}: todavía sin respuesta. Revise la tabla de pendientes en unos segundos.`);
}

$('#form-pedido').addEventListener('submit', async evento => {
  evento.preventDefault();
  const lineas = [...document.querySelectorAll('#lineas-pedido tr')].map(f => ({
    codigoProducto: f.querySelector('.linea-producto').value, cantidad: Number(f.querySelector('.linea-cantidad').value)
  }));
  const boton = $('#enviar-pedido');
  boton.disabled = true;
  try {
    const pedido = await post('/api/pedidos', { destino: $('#pedido-destino').value, lineas });
    mostrarResultadoPedido(`Pedido ${esc(pedido.id)} registrado. Reservando productos…`);
    await esperarResultado(pedido.id);
  } catch (e) {
    mostrarResultadoPedido(`<strong>Pedido rechazado.</strong><br>${esc(e.message)}`, 'error');
  } finally {
    boton.disabled = false;
    await cargarPedidos().catch(() => {});
  }
});

async function cargarPedidos() {
  await prepararFormularioPedido();
  const datos = await api('/api/pedidos');
  $('#tabla-pendientes').innerHTML = datos.pendientes.map(p => `<tr>
      <td>${esc(p.id)}</td><td>${estadoPedido(p.estado)}${p.enConflicto ? '<br><span class="mal">En conflicto</span>' : ''}</td>
      <td>${esc(p.destino)}</td><td>${resumenLineas(p.lineas)}</td><td>${esc(p.idSalida || '—')}</td>
      <td class="num">${colones(p.total)}</td></tr>`).join('')
    || '<tr><td colspan="6" class="muted">No hay pedidos pendientes de entrega.</td></tr>';
  $('#tabla-historial').innerHTML = (datos.todos || []).map(p => `<tr>
      <td>${esc(p.id)}</td><td>${mostrarFecha(p.fechaCreacionUtc)}</td><td>${estadoPedido(p.estado)}</td>
      <td>${esc(p.destino)}</td><td>${resumenLineas(p.lineas)}</td><td class="num">${colones(p.total)}</td></tr>`).join('')
    || '<tr><td colspan="6" class="muted">Todavía no hay pedidos.</td></tr>';
  $('#tabla-rechazos').innerHTML = (datos.rechazos || []).slice().reverse().map(r => `<tr>
      <td>${mostrarFecha(r.fechaUtc)}</td><td>${esc(r.destino)}</td><td class="muted">${esc(r.motivo)}</td></tr>`).join('')
    || '<tr><td colspan="3" class="muted">No hay rechazos recientes.</td></tr>';
}

// ---------------------------------------------------------------- arranque
cargarSede()
  .catch(() => avisar('No se pudo contactar el backend de la sede.', true))
  .finally(() => mostrar(location.hash.slice(1) || 'inventario'));
setInterval(() => cargarSede().catch(() => {}), 15000);
