import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Obligacion } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { FRECUENCIAS_OBLIGACION } from '../../core/textos';
import { DialogoObligacion } from './dialogos';

/** RF-CAL-01: los pagos del negocio (arriendo, servicios, nómina, impuestos, compras a crédito). */
@Component({
  selector: 'app-obligaciones',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, CurrencyPipe, DatePipe, MatButtonModule, MatButtonToggleModule, MatIconModule, MatMenuModule, MatProgressBarModule],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/calendario" aria-label="Volver al calendario"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Pagos del negocio</h1>
      <span class="crece"></span>
      @if (gestiona) { <button mat-flat-button (click)="editar(null)"><mat-icon>add</mat-icon> Pago nuevo</button> }
    </div>
    <mat-button-toggle-group [value]="activas()" (change)="activas.set($event.value)" aria-label="Estado" class="estado">
      <mat-button-toggle [value]="true">Activos</mat-button-toggle>
      <mat-button-toggle [value]="false">Desactivados</mat-button-toggle>
    </mat-button-toggle-group>
    @if (obligaciones.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (obligaciones.error()) { <p class="negativo">{{ error(obligaciones.error()) }}</p> }
    @for (o of obligaciones.value() ?? []; track o.id) {
      <div class="obligacion">
        <div class="crece">
          <strong>{{ o.nombre }}</strong>
          <br /><small>
            {{ o.categoriaNombre }} · {{ o.frecuencia ? frecuencias[o.frecuencia] : 'Una sola vez' }}
            @if (o.proveedorNombre) { · {{ o.proveedorNombre }} }
            @if (o.recepcionId) { · compra a crédito }
          </small>
        </div>
        <div class="monto">{{ o.montoEstimado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
        <div class="proximo">{{ o.proximoVencimiento ? 'Próximo: ' + (o.proximoVencimiento | date: 'mediumDate') : 'Sin vencimientos pendientes' }}</div>
        @if (gestiona) {
          <button mat-icon-button [matMenuTriggerFor]="menu" aria-label="Opciones"><mat-icon>more_vert</mat-icon></button>
          <mat-menu #menu="matMenu">
            @if (!o.recepcionId) { <button mat-menu-item (click)="editar(o)"><mat-icon>edit</mat-icon> Editar</button> }
            <button mat-menu-item (click)="cambiar(o)"><mat-icon>{{ o.activa ? 'pause_circle' : 'play_circle' }}</mat-icon> {{ o.activa ? 'Desactivar' : 'Activar' }}</button>
          </mat-menu>
        }
      </div>
    } @empty {
      @if (!obligaciones.isLoading()) { <p class="vacio">No hay pagos {{ activas() ? 'activos' : 'desactivados' }}.</p> }
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; margin-bottom: 8px; }
    .encabezado h1 { margin: 0; }
    .estado { margin: 8px 0 16px; }
    .obligacion { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; padding: 10px 12px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 8px; margin-bottom: 6px; }
    .crece { flex: 1 1 220px; }
    .monto { font: var(--mat-sys-title-medium); white-space: nowrap; }
    .proximo { min-width: 160px; color: var(--mat-sys-on-surface-variant); }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { color: var(--mat-sys-on-surface-variant); padding: 24px 0; }
  `,
})
export class Obligaciones {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly gestiona = inject(Sesion).tiene('calendario.gestionar');
  protected readonly error = mensajeError;
  protected readonly frecuencias = FRECUENCIAS_OBLIGACION;
  protected readonly activas = signal(true);

  protected readonly obligaciones = rxResource({
    params: () => this.activas(),
    stream: ({ params }) =>
      this.http.get<Obligacion[]>(api('/api/v1/calendario/obligaciones'), { params: new HttpParams().set('activa', params) }),
  });

  protected async editar(o: Obligacion | null): Promise<void> {
    const r = await firstValueFrom(this.dialogo.open(DialogoObligacion, { data: o }).afterClosed());
    if (!r) return;
    this.avisos.ok(o ? 'Pago actualizado.' : 'Pago creado: ya aparece en el calendario.');
    this.obligaciones.reload();
  }

  protected async cambiar(o: Obligacion): Promise<void> {
    try {
      await firstValueFrom(this.http.post(api(`/api/v1/calendario/obligaciones/${o.id}/${o.activa ? 'desactivar' : 'activar'}`), {}));
      this.avisos.ok(o.activa ? 'Pago desactivado: no genera más vencimientos.' : 'Pago activado.');
      this.obligaciones.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
