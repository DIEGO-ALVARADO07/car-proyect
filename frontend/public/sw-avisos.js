// Service worker de los avisos push (RF-NOT-02). No usa el SDK de Firebase: el token lo pide la página con
// este registro y aquí solo llega el mensaje Web Push que envía Firebase Cloud Messaging:
// { notification: { title, body }, data: { evento, notificacionId, entidadTipo, entidadId } }.

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', evento => evento.waitUntil(self.clients.claim()));

// Misma tabla que rutaNotificacion() en src/app/layout/campanita.ts: si cambia una, cambiar la otra.
function ruta(datos) {
  const id = datos && datos.entidadId;
  switch (datos && datos.entidadTipo) {
    case 'venta': return id ? `/ventas/${id}` : '/ventas';
    case 'credito': return id ? `/cartera/${id}` : '/cartera';
    case 'solicitud_credito': return '/solicitudes-credito';
    case 'producto': return id ? `/productos/${id}` : '/productos';
    case 'faltantes': return '/compras/faltantes';
    case 'sesion_caja': return '/caja';
    case 'finanzas': return '/inicio';
    case 'obligacion': return '/calendario';
    case 'importacion': return id ? `/importaciones/${id}` : '/productos/pendientes';
    default: return '/notificaciones';
  }
}

function leer(evento) {
  try {
    return evento.data ? evento.data.json() : {};
  } catch {
    return { notification: { body: evento.data.text() } };
  }
}

self.addEventListener('push', evento => {
  const mensaje = leer(evento);
  const aviso = mensaje.notification || {};
  const datos = mensaje.data || {};
  evento.waitUntil((async () => {
    const pestanas = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
    // La campanita de las pestañas abiertas se actualiza al instante.
    for (const p of pestanas) p.postMessage({ tipo: 'notificacion', datos });
    // Con la aplicación al frente basta la campanita; si no, el aviso del sistema.
    if (pestanas.some(p => p.focused && p.visibilityState === 'visible')) return;
    await self.registration.showNotification(aviso.title || 'Inventario', {
      body: aviso.body || '',
      icon: '/favicon.ico',
      tag: datos.notificacionId || undefined,
      data: { url: ruta(datos), notificacionId: datos.notificacionId },
    });
  })());
});

self.addEventListener('notificationclick', evento => {
  evento.notification.close();
  const destino = (evento.notification.data && evento.notification.data.url) || '/notificaciones';
  evento.waitUntil((async () => {
    const pestanas = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
    const abierta = pestanas.find(p => new URL(p.url).origin === self.location.origin);
    if (!abierta) return self.clients.openWindow(destino);
    // La aplicación abierta navega sin recargar (PushNavegador escucha este mensaje).
    await abierta.focus();
    abierta.postMessage({ tipo: 'abrir', ruta: destino, notificacionId: evento.notification.data && evento.notification.data.notificacionId });
  })());
});
