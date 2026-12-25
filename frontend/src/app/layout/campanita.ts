import { DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { MatBadgeModule } from '@angular/material/badge';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api } from '../core/api';
import { Notificacion, Pagina } from '../core/modelos';
import { CentroNotificaciones, rutaNotificacion } from '../core/notificaciones';

/** RF-NOT-01: la campanita con el número sin leer (se revisa cada minuto) y las últimas notificaciones. */
@Component({
  selector: 'app-campanita',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, MatBadgeModule, MatButtonModule, MatDividerModule, MatIconModule, MatMenuModule],
  template: `
    <button mat-icon-button [matMenuTriggerFor]="menu" (menuOpened)="abrir()" aria-label="Notificaciones">
      <mat-icon [matBadge]="noLeidas() || null" matBadgeColor="warn" matBadgeSize="small" [matBadgeHidden]="!noLeidas()">notifications</mat-icon>
    </button>
    <mat-menu #menu="matMenu" class="menu-notificaciones" xPosition="before">
      <div class="cabeza" (click)="$event.stopPropagation()">
        <strong>Notificaciones</strong>
        @if (noLeidas()) { <button mat-button (click)="todasLeidas()">Marcar todas como leídas</button> }
      </div>
      <mat-divider />
      @for (n of lista(); track n.id) {
        <button mat-menu-item class="item" [class.sin-leer]="!n.leida" (click)="ir(n)">
          <div class="texto">
            <div class="titulo">{{ n.titulo }}</div>
            <div class="mensaje">{{ n.mensaje }}</div>
            <div class="fecha">{{ n.creadoEn | date: 'd MMM, h:mm a' }}</div>
          </div>
        </button>
      } @empty {
        <div class="vacio">{{ cargando() ? 'Cargando…' : 'No tiene notificaciones.' }}</div>
      }
      <mat-divider />
      <button mat-menu-item routerLink="/notificaciones"><mat-icon>list</mat-icon> Ver todas</button>
    </mat-menu>
  `,
  styles: `
    .cabeza { display: flex; align-items: center; justify-content: space-between; padding: 4px 8px 4px 16px; gap: 8px; }
    .item { height: auto !important; min-height: 64px; white-space: normal; line-height: 1.3; padding-top: 8px; padding-bottom: 8px; }
    .texto { display: flex; flex-direction: column; gap: 2px; }
    .titulo { font-weight: 500; }
    .mensaje { font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    .fecha { font: var(--mat-sys-label-small); color: var(--mat-sys-on-surface-variant); }
    .sin-leer { background: color-mix(in srgb, var(--mat-sys-primary-container) 45%, transparent); }
    .vacio { padding: 16px; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Campanita {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly centro = inject(CentroNotificaciones);
  protected readonly noLeidas = this.centro.noLeidas;
  protected readonly lista = signal<Notificacion[]>([]);
  protected readonly cargando = signal(false);

  constructor() {
    void this.centro.contar();
    const cada = setInterval(() => void this.centro.contar(), 60_000);
    inject(DestroyRef).onDestroy(() => clearInterval(cada));
  }

  protected async abrir(): Promise<void> {
    this.cargando.set(true);
    try {
      const p = await firstValueFrom(
        this.http.get<Pagina<Notificacion>>(api('/api/v1/notificaciones'), { params: new HttpParams().set('tamano', 15) }),
      );
      this.lista.set(p.items);
    } catch {
      this.lista.set([]);
    } finally {
      this.cargando.set(false);
    }
  }

  protected async ir(n: Notificacion): Promise<void> {
    if (!n.leida) await this.centro.leer(n.id);
    const destino = rutaNotificacion(n);
    if (destino) await this.router.navigate(destino);
  }

  protected async todasLeidas(): Promise<void> {
    try {
      await this.centro.leerTodas();
      this.lista.update(l => l.map(n => ({ ...n, leida: true })));
    } catch {
      // Se reintenta la próxima vez.
    }
  }
}
