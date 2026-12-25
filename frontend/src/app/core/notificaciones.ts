import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { api } from './api';
import { Notificacion } from './modelos';

/** Adónde lleva cada notificación según lo que la originó. */
export function rutaNotificacion(n: Notificacion): unknown[] | null {
  switch (n.entidadTipo) {
    case 'venta': return n.entidadId ? ['/ventas', n.entidadId] : ['/ventas'];
    case 'credito': return n.entidadId ? ['/cartera', n.entidadId] : ['/cartera'];
    case 'solicitud_credito': return ['/solicitudes-credito'];
    case 'producto': return n.entidadId ? ['/productos', n.entidadId] : ['/productos'];
    case 'faltantes': return ['/compras/faltantes'];
    case 'sesion_caja': return ['/caja'];
    case 'finanzas': return ['/inicio'];
    case 'obligacion': return ['/calendario'];
    case 'importacion': return n.entidadId ? ['/importaciones', n.entidadId] : ['/productos/pendientes'];
    default: return null;
  }
}

/** El número de notificaciones sin leer y las acciones para marcarlas. Lo comparten la campanita, la pantalla y el push. */
@Injectable({ providedIn: 'root' })
export class CentroNotificaciones {
  private readonly http = inject(HttpClient);
  readonly noLeidas = signal(0);

  async contar(): Promise<void> {
    try {
      const r = await firstValueFrom(this.http.get<{ noLeidas: number }>(api('/api/v1/notificaciones/no-leidas')));
      this.noLeidas.set(r.noLeidas);
    } catch {
      // Sin conexión: se vuelve a intentar en el siguiente minuto.
    }
  }

  /** Marca una como leída. Si falla no se avisa: no debe impedir abrir lo que la notificación muestra. */
  async leer(id: string): Promise<void> {
    try {
      await firstValueFrom(this.http.post(api(`/api/v1/notificaciones/${id}/leida`), {}));
      void this.contar();
    } catch {
      // Queda sin leer.
    }
  }

  async leerTodas(): Promise<void> {
    await firstValueFrom(this.http.post(api('/api/v1/notificaciones/leidas'), {}));
    this.noLeidas.set(0);
  }
}
