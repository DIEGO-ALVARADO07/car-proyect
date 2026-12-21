import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import type { FirebaseApp } from 'firebase/app';
import type { Messaging } from 'firebase/messaging';
import { firstValueFrom } from 'rxjs';
import { api } from './api';
import { Sesion } from './sesion';

/** Lo que la API entrega para pedir el token (GET /notificaciones/push/configuracion). */
interface ConfiguracionPush {
  activo: boolean;
  apiKey: string | null;
  authDomain: string | null;
  projectId: string | null;
  messagingSenderId: string | null;
  appId: string | null;
  vapidKey: string | null;
}

/**
 * - no_soportado: el navegador no tiene service worker o Push (o la página no es https).
 * - sin_configurar: el servidor no tiene Firebase.
 * - bloqueado: el usuario negó el permiso; se cambia desde el candado de la barra de direcciones.
 */
export type EstadoPush = 'revisando' | 'no_soportado' | 'sin_configurar' | 'bloqueado' | 'inactivo' | 'activo';

/** En este navegador: de quién es el push y con qué token está registrado (null al cerrar sesión). */
interface Guardado {
  usuarioId: string;
  token: string | null;
}

const CLAVE = 'inventario.push';
const SERVICE_WORKER = '/sw-avisos.js';

/**
 * RF-NOT-02: avisos push en el navegador con Firebase Cloud Messaging. El usuario lo activa en Mi cuenta;
 * después, al entrar, el navegador se vuelve a registrar solo (el token puede cambiar) y al cerrar sesión
 * se da de baja. El SDK de Firebase se carga solo cuando hace falta.
 */
@Injectable({ providedIn: 'root' })
export class PushNavegador {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly sesion = inject(Sesion);

  readonly estado = signal<EstadoPush>('revisando');
  /** Cambia con cada aviso que llega mientras la aplicación está abierta (la campanita vuelve a contar). */
  readonly llegadas = signal(0);

  private configuracion?: Promise<ConfiguracionPush>;
  private mensajeria?: Messaging;

  constructor() {
    if (!this.soportado()) return;
    navigator.serviceWorker.addEventListener('message', (e: MessageEvent<{ tipo?: string; ruta?: string; notificacionId?: string }>) => {
      if (e.data?.tipo === 'notificacion') this.llegadas.update(n => n + 1);
      if (e.data?.tipo === 'abrir' && e.data.ruta) void this.abrir(e.data.ruta, e.data.notificacionId);
    });
    navigator.serviceWorker.startMessages();
  }

  private soportado(): boolean {
    return typeof window !== 'undefined' && window.isSecureContext
      && 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
  }

  /** Calcula el estado para Mi cuenta. */
  async revisar(): Promise<EstadoPush> {
    let estado: EstadoPush;
    if (!this.soportado()) estado = 'no_soportado';
    else if (!(await this.config()).activo) estado = 'sin_configurar';
    else if (Notification.permission === 'denied') estado = 'bloqueado';
    else {
      const guardado = this.leer();
      estado = Notification.permission === 'granted' && guardado?.token && guardado.usuarioId === this.usuarioId() ? 'activo' : 'inactivo';
    }
    this.estado.set(estado);
    return estado;
  }

  /** El usuario pulsó el interruptor: pide el permiso, obtiene el token y lo registra en la API. */
  async activar(): Promise<void> {
    const permiso = await Notification.requestPermission();
    if (permiso !== 'granted') {
      this.estado.set(permiso === 'denied' ? 'bloqueado' : 'inactivo');
      return;
    }
    try {
      await this.registrar();
    } catch (e) {
      console.error('No se pudo activar el push', e);
      throw new ErrorPush(e);
    }
    this.estado.set('activo');
  }

  /** El usuario apagó el interruptor: este navegador deja de recibir y no se vuelve a registrar solo. */
  async desactivar(): Promise<void> {
    await this.darDeBaja();
    localStorage.removeItem(CLAVE);
    this.estado.set('inactivo');
  }

  /**
   * Al cerrar sesión (con la sesión aún vigente): se da de baja el token, pero se recuerda que este
   * usuario lo tenía activo para registrarlo de nuevo cuando vuelva a entrar.
   */
  async alSalir(): Promise<void> {
    const guardado = this.leer();
    if (!guardado?.token) return;
    await this.darDeBaja();
    this.guardar({ usuarioId: guardado.usuarioId, token: null });
  }

  /** Al cargar la aplicación con sesión de empresa. Nunca falla: el push no debe estorbar el resto. */
  async alEntrar(): Promise<void> {
    try {
      if (!this.soportado() || !this.usuarioId()) return;
      const guardado = this.leer();
      if (!guardado || !(await this.config()).activo) return;
      if (guardado.usuarioId !== this.usuarioId()) {
        // Lo tenía otro usuario que no cerró sesión (se le venció): ese token deja de servirle.
        if (guardado.token) await this.borrarToken();
        localStorage.removeItem(CLAVE);
        return;
      }
      if (Notification.permission === 'granted') await this.registrar();
    } catch {
      // Se reintenta la próxima vez que entre.
    }
  }

  private async registrar(): Promise<void> {
    const config = await this.config();
    const registro = await navigator.serviceWorker.register(SERVICE_WORKER, { scope: '/' });
    await navigator.serviceWorker.ready;
    const { getToken } = await import('firebase/messaging');
    const token = await getToken(await this.firebase(config), { vapidKey: config.vapidKey!, serviceWorkerRegistration: registro });
    await firstValueFrom(this.http.post(api('/api/v1/notificaciones/dispositivos'), {
      token, plataforma: 'web', descripcion: describirNavegador(),
    }));
    this.guardar({ usuarioId: this.usuarioId()!, token });
  }

  private async darDeBaja(): Promise<void> {
    const guardado = this.leer();
    if (!guardado?.token) return;
    try {
      await firstValueFrom(this.http.post(api('/api/v1/notificaciones/dispositivos/baja'), { token: guardado.token }));
    } catch {
      // Si la API no responde, borrar el token en Firebase basta: el siguiente envío lo marca inválido.
    }
    await this.borrarToken();
  }

  private async borrarToken(): Promise<void> {
    try {
      const config = await this.config();
      if (!config.activo) return;
      const { deleteToken } = await import('firebase/messaging');
      await deleteToken(await this.firebase(config));
    } catch {
      // Sin conexión con Firebase: el token vence solo.
    }
  }

  private async abrir(ruta: string, notificacionId?: string): Promise<void> {
    if (notificacionId) {
      try {
        await firstValueFrom(this.http.post(api(`/api/v1/notificaciones/${notificacionId}/leida`), {}));
        this.llegadas.update(n => n + 1);
      } catch {
        // No impide abrir lo que avisa.
      }
    }
    await this.router.navigateByUrl(ruta);
  }

  private config(): Promise<ConfiguracionPush> {
    this.configuracion ??= firstValueFrom(this.http.get<ConfiguracionPush>(api('/api/v1/notificaciones/push/configuracion')))
      .catch((e: unknown) => {
        this.configuracion = undefined; // se vuelve a pedir la próxima vez
        throw e;
      });
    return this.configuracion;
  }

  private async firebase(config: ConfiguracionPush): Promise<Messaging> {
    if (this.mensajeria) return this.mensajeria;
    const [{ initializeApp, getApps }, { getMessaging }] = await Promise.all([import('firebase/app'), import('firebase/messaging')]);
    const app: FirebaseApp = getApps()[0] ?? initializeApp({
      apiKey: config.apiKey!,
      authDomain: config.authDomain ?? undefined,
      projectId: config.projectId!,
      messagingSenderId: config.messagingSenderId!,
      appId: config.appId!,
    });
    this.mensajeria = getMessaging(app);
    return this.mensajeria;
  }

  private usuarioId(): string | undefined {
    const usuario = this.sesion.usuario();
    return usuario?.tenantId ? usuario.id : undefined;
  }

  private leer(): Guardado | null {
    try {
      return JSON.parse(localStorage.getItem(CLAVE) ?? 'null') as Guardado | null;
    } catch {
      return null;
    }
  }

  private guardar(guardado: Guardado): void {
    localStorage.setItem(CLAVE, JSON.stringify(guardado));
  }
}

/** "Chrome en Windows": para reconocer el equipo en la lista de dispositivos. */
function describirNavegador(): string {
  const ua = navigator.userAgent;
  const navegador = /Edg\//.test(ua) ? 'Edge' : /OPR\//.test(ua) ? 'Opera' : /Firefox\//.test(ua) ? 'Firefox'
    : /Chrome\//.test(ua) ? 'Chrome' : /Safari\//.test(ua) ? 'Safari' : 'Navegador';
  const sistema = /Windows/.test(ua) ? 'Windows' : /Android/.test(ua) ? 'Android' : /iPhone|iPad/.test(ua) ? 'iOS'
    : /Mac OS/.test(ua) ? 'macOS' : /Linux/.test(ua) ? 'Linux' : '';
  return sistema ? `${navegador} en ${sistema}` : navegador;
}

/** Error al activar: si vino de Firebase (no de la API), su código y mensaje ayudan a configurar el proyecto. */
export class ErrorPush extends Error {
  constructor(readonly original: unknown) {
    const firebase = original as { code?: string; message?: string } | null;
    super(firebase?.code?.startsWith('messaging/') || firebase?.code?.startsWith('installations/')
      ? `Firebase rechazó el registro (${firebase.code}): ${firebase.message ?? ''}`
      : '');
  }
}
