import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api } from './api';
import { Tokens, UsuarioActual } from './modelos';

const CLAVE_RENOVACION = 'inventario.renovacion';

/**
 * Sesión del usuario. El token de acceso (15 min) vive solo en memoria; el de renovación (7 días,
 * rotativo) en localStorage para no pedir la contraseña al recargar. Al vencer el de acceso, el
 * interceptor lo renueva una sola vez aunque fallen varias peticiones a la vez.
 */
@Injectable({ providedIn: 'root' })
export class Sesion {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private accessToken: string | null = null;
  private renovando: Promise<boolean> | null = null;

  readonly usuario = signal<UsuarioActual | null>(null);
  readonly autenticado = computed(() => this.usuario() !== null);
  readonly esSuperAdmin = computed(() => this.usuario()?.roles.includes('SuperAdmin') ?? false);
  private readonly permisos = computed(() => new Set(this.usuario()?.permisos ?? []));

  get token(): string | null {
    return this.accessToken;
  }

  tiene(permiso: string): boolean {
    return this.permisos().has(permiso);
  }

  /** Al abrir la aplicación: si hay sesión guardada, la retoma sin pedir la contraseña. */
  /** Retoma la sesión guardada. Si el servidor no responde (arrancando, sin red), reintenta un par de veces. */
  async iniciar(): Promise<void> {
    for (let intento = 0; intento < 6 && localStorage.getItem(CLAVE_RENOVACION); intento++) {
      if (await this.renovar()) return;
      await new Promise(r => setTimeout(r, 2000));
    }
  }

  async login(email: string, password: string): Promise<void> {
    await this.abrir(await firstValueFrom(this.http.post<Tokens>(api('/api/v1/auth/login'), { email, password })));
  }

  /** RF-PLT-17: el invitado crea su contraseña y queda con la sesión iniciada. */
  async activar(token: string, password: string): Promise<void> {
    await this.abrir(await firstValueFrom(this.http.post<Tokens>(api('/api/v1/auth/activar'), { token, password })));
  }

  /** Renueva el token de acceso. Varias llamadas a la vez comparten la misma renovación. */
  renovar(): Promise<boolean> {
    this.renovando ??= this.renovarAhora().finally(() => (this.renovando = null));
    return this.renovando;
  }

  async salir(): Promise<void> {
    const refreshToken = localStorage.getItem(CLAVE_RENOVACION);
    if (refreshToken) {
      try {
        await firstValueFrom(this.http.post(api('/api/v1/auth/logout'), { refreshToken }));
      } catch {
        // Igual se cierra en este equipo.
      }
    }
    this.cerrarLocal();
    await this.router.navigateByUrl('/login');
  }

  /** Olvida la sesión en este equipo (token vencido, cuenta bloqueada…). */
  cerrarLocal(): void {
    this.accessToken = null;
    localStorage.removeItem(CLAVE_RENOVACION);
    this.usuario.set(null);
  }

  private async renovarAhora(): Promise<boolean> {
    const refreshToken = localStorage.getItem(CLAVE_RENOVACION);
    if (!refreshToken) return false;
    try {
      const tokens = await firstValueFrom(this.http.post<Tokens>(api('/api/v1/auth/refresh'), { refreshToken }));
      await this.abrir(tokens);
      return true;
    } catch (e) {
      // Solo se olvida la sesión si el servidor la rechazó; una caída momentánea no debe sacar al usuario.
      const rechazada = e instanceof HttpErrorResponse && e.status >= 400 && e.status < 500;
      if (rechazada) this.cerrarLocal();
      return false;
    }
  }

  private async abrir(tokens: Tokens): Promise<void> {
    this.accessToken = tokens.accessToken;
    localStorage.setItem(CLAVE_RENOVACION, tokens.refreshToken);
    this.usuario.set(await firstValueFrom(this.http.get<UsuarioActual>(api('/api/v1/auth/yo'))));
  }
}
