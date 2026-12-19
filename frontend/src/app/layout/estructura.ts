import { BreakpointObserver, Breakpoints } from '@angular/cdk/layout';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatMenuModule } from '@angular/material/menu';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { map } from 'rxjs';
import { PushNavegador } from '../core/push';
import { Sesion } from '../core/sesion';
import { Campanita } from './campanita';
import { MENU } from './menu';

/** Marco de la aplicación con sesión: barra superior, menú lateral según permisos y el contenido. */
@Component({
  selector: 'app-estructura',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterOutlet, RouterLink, RouterLinkActive, MatSidenavModule, MatToolbarModule, MatListModule, MatIconModule,
    MatButtonModule, MatMenuModule, MatDividerModule, Campanita,
  ],
  template: `
    <mat-sidenav-container class="contenedor">
      <mat-sidenav #menu [mode]="movil() ? 'over' : 'side'" [opened]="!movil()" class="menu">
        <div class="marca">Inventario</div>
        <mat-nav-list>
          @for (opcion of opciones(); track opcion.ruta; let i = $index) {
            @if (opcion.grupo && opcion.grupo !== opciones()[i - 1]?.grupo) {
              <div class="grupo">{{ opcion.grupo }}</div>
            }
            <a mat-list-item [routerLink]="opcion.ruta" routerLinkActive="activa" [routerLinkActiveOptions]="{ exact: !!opcion.exacto }" (click)="movil() && menu.close()">
              <mat-icon matListItemIcon>{{ opcion.icono }}</mat-icon>
              <span matListItemTitle>{{ opcion.texto }}</span>
            </a>
          }
        </mat-nav-list>
      </mat-sidenav>

      <mat-sidenav-content>
        <mat-toolbar class="barra">
          @if (movil()) {
            <button mat-icon-button aria-label="Abrir el menú" (click)="menu.toggle()"><mat-icon>menu</mat-icon></button>
          }
          <span class="espacio"></span>
          @if (sesion.usuario()?.tenantId) { <app-campanita /> }
          <button mat-button [matMenuTriggerFor]="cuenta" aria-label="Mi cuenta">
            <mat-icon>account_circle</mat-icon>
            <span class="nombre">{{ sesion.usuario()?.nombre }}</span>
          </button>
          <mat-menu #cuenta="matMenu">
            <div class="correo">{{ sesion.usuario()?.email }}</div>
            <mat-divider />
            <a mat-menu-item routerLink="/mi-cuenta"><mat-icon>manage_accounts</mat-icon>Mi cuenta</a>
            @if (sesion.tiene('empresa.configurar') || sesion.tiene('sucursales.gestionar') || sesion.tiene('cartera.politicas') || sesion.tiene('notificaciones.configurar')) {
              <a mat-menu-item routerLink="/ajustes"><mat-icon>settings</mat-icon>Ajustes del negocio</a>
            }
            <button mat-menu-item (click)="salir()"><mat-icon>logout</mat-icon>Cerrar sesión</button>
          </mat-menu>
        </mat-toolbar>
        <main class="contenido"><router-outlet /></main>
      </mat-sidenav-content>
    </mat-sidenav-container>
  `,
  styles: `
    .contenedor { height: 100vh; }
    .menu { width: 240px; }
    .marca { font: var(--mat-sys-title-large); padding: 20px 16px 12px; color: var(--mat-sys-primary); }
    .grupo { font: var(--mat-sys-label-small); text-transform: uppercase; letter-spacing: 0.06em; color: var(--mat-sys-on-surface-variant); padding: 12px 16px 2px; }
    mat-nav-list a { height: 40px; }
    .activa { background: var(--mat-sys-secondary-container); }
    .barra { position: sticky; top: 0; z-index: 2; background: var(--mat-sys-surface-container); }
    .espacio { flex: 1; }
    .nombre { margin-left: 8px; }
    .correo { padding: 8px 16px; font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    .contenido { padding: 24px; max-width: 1400px; margin: 0 auto; }
    @media (max-width: 599px) { .contenido { padding: 12px; } .nombre { display: none; } }
  `,
})
export class Estructura {
  protected readonly sesion = inject(Sesion);
  private readonly push = inject(PushNavegador);
  protected readonly movil = toSignal(
    inject(BreakpointObserver).observe([Breakpoints.XSmall, Breakpoints.Small]).pipe(map(r => r.matches)),
    { initialValue: false },
  );
  protected readonly opciones = computed(() =>
    MENU.filter(o => (o.superAdmin ? this.sesion.esSuperAdmin() : o.permiso === null || this.sesion.tiene(o.permiso))),
  );

  constructor() {
    // RF-NOT-02: si este usuario tenía el push encendido aquí, el navegador se vuelve a registrar.
    void this.push.alEntrar();
  }

  protected async salir(): Promise<void> {
    await this.push.alSalir();
    await this.sesion.salir();
  }
}
