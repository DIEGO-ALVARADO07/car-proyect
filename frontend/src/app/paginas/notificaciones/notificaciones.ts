import { DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Notificacion, Pagina } from '../../core/modelos';
import { rutaNotificacion } from '../../layout/campanita';

/** RF-NOT-01: todas mis notificaciones, la más reciente primero. */
@Component({
  selector: 'app-notificaciones',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DatePipe, MatButtonModule, MatButtonToggleModule, MatIconModule, MatPaginatorModule, MatProgressBarModule],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Notificaciones</h1>
      <div class="botones">
        <a mat-stroked-button routerLink="/mi-cuenta"><mat-icon>tune</mat-icon> Qué me llega</a>
        <button mat-stroked-button (click)="todasLeidas()"><mat-icon>done_all</mat-icon> Marcar todas como leídas</button>
      </div>
    </div>
    <mat-button-toggle-group [value]="soloNoLeidas()" (change)="soloNoLeidas.set($event.value); pagina.set(0)" aria-label="Filtro" class="filtro">
      <mat-button-toggle [value]="false">Todas</mat-button-toggle>
      <mat-button-toggle [value]="true">Sin leer</mat-button-toggle>
    </mat-button-toggle-group>
    @if (lista.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (lista.error()) { <p class="negativo">{{ error(lista.error()) }}</p> }
    @for (n of lista.value()?.items ?? []; track n.id) {
      <button class="notificacion" type="button" [class.sin-leer]="!n.leida" (click)="abrir(n)">
        <span class="punto" aria-hidden="true"></span>
        <span class="texto">
          <strong>{{ n.titulo }}</strong>
          <span class="mensaje">{{ n.mensaje }}</span>
        </span>
        <span class="fecha">{{ n.creadoEn | date: 'd MMM, h:mm a' }}</span>
      </button>
    } @empty {
      @if (!lista.isLoading()) { <p class="vacio">{{ soloNoLeidas() ? 'No tiene notificaciones sin leer.' : 'No tiene notificaciones.' }}</p> }
    }
    <mat-paginator [length]="lista.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="30" [hidePageSize]="true" (page)="paginar($event)" />
  `,
  styles: `
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .botones { display: flex; gap: 8px; flex-wrap: wrap; }
    .filtro { margin-bottom: 12px; }
    .notificacion { display: flex; gap: 12px; align-items: flex-start; width: 100%; padding: 12px 8px; border: 0; border-bottom: 1px solid var(--mat-sys-outline-variant); background: none; text-align: left; font: inherit; color: inherit; cursor: pointer; }
    .notificacion:hover { background: var(--mat-sys-surface-container-high); }
    .punto { width: 8px; height: 8px; border-radius: 50%; margin-top: 6px; flex: none; }
    .sin-leer .punto { background: var(--mat-sys-primary); }
    .sin-leer { background: color-mix(in srgb, var(--mat-sys-primary-container) 30%, transparent); }
    .texto { flex: 1; display: flex; flex-direction: column; gap: 2px; }
    .mensaje { color: var(--mat-sys-on-surface-variant); }
    .fecha { white-space: nowrap; color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-body-small); }
    .vacio { color: var(--mat-sys-on-surface-variant); padding: 24px 0; }
  `,
})
export class Notificaciones {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly soloNoLeidas = signal(false);
  protected readonly pagina = signal(0);

  protected readonly lista = rxResource({
    params: () => ({ solo: this.soloNoLeidas(), pagina: this.pagina() }),
    stream: ({ params }) =>
      this.http.get<Pagina<Notificacion>>(api('/api/v1/notificaciones'), {
        params: new HttpParams().set('soloNoLeidas', params.solo).set('pagina', params.pagina + 1).set('tamano', 30),
      }),
  });

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
  }

  protected async abrir(n: Notificacion): Promise<void> {
    if (!n.leida) {
      try {
        await firstValueFrom(this.http.post(api(`/api/v1/notificaciones/${n.id}/leida`), {}));
      } catch {
        // No impide abrir lo que avisa.
      }
    }
    const destino = rutaNotificacion(n);
    if (destino) await this.router.navigate(destino);
    else this.lista.reload();
  }

  protected async todasLeidas(): Promise<void> {
    try {
      await firstValueFrom(this.http.post(api('/api/v1/notificaciones/leidas'), {}));
      this.avisos.ok('Todas marcadas como leídas.');
      this.lista.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
