import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { hoy } from '../../core/fechas';
import { Calendario as CalendarioDto, Ocurrencia } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { ESTADOS_OCURRENCIA } from '../../core/textos';
import { DatosConfirmar, DialogoConfirmar } from '../../compartido/dialogo-confirmar';
import { DialogoAjusteOcurrencia, DialogoPago } from './dialogos';

/** RF-CAL-02 a 04: lo que el negocio tiene que pagar, por mes o lo próximo, con lo vencido primero. */
@Component({
  selector: 'app-calendario',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink, CurrencyPipe, DatePipe, MatButtonModule, MatButtonToggleModule, MatCardModule, MatIconModule, MatMenuModule,
    MatProgressBarModule,
  ],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Calendario de pagos</h1>
      <a mat-stroked-button routerLink="/calendario/obligaciones"><mat-icon>event_repeat</mat-icon> Pagos del negocio</a>
    </div>
    <div class="controles">
      <mat-button-toggle-group [value]="vista()" (change)="vista.set($event.value)" aria-label="Vista">
        <mat-button-toggle value="proximos">Próximos 30 días</mat-button-toggle>
        <mat-button-toggle value="mes">Por mes</mat-button-toggle>
      </mat-button-toggle-group>
      @if (vista() === 'mes') {
        <div class="mes">
          <button mat-icon-button (click)="mover(-1)" aria-label="Mes anterior"><mat-icon>chevron_left</mat-icon></button>
          <span class="nombre-mes">{{ mes() | date: 'MMMM y' }}</span>
          <button mat-icon-button (click)="mover(1)" aria-label="Mes siguiente"><mat-icon>chevron_right</mat-icon></button>
        </div>
      }
    </div>
    @if (calendario.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (calendario.error()) { <p class="negativo">{{ error(calendario.error()) }}</p> }

    @if (calendario.value(); as c) {
      <div class="tarjetas">
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Vencido sin pagar</div>
          <div class="valor" [class.negativo]="c.totalVencido > 0">{{ c.totalVencido | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
        </mat-card-content></mat-card>
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Por pagar</div>
          <div class="valor">{{ c.totalPendiente | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
        </mat-card-content></mat-card>
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Pagado</div>
          <div class="valor">{{ c.totalPagado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
        </mat-card-content></mat-card>
      </div>

      @for (dia of dias(); track dia.fecha) {
        <h3 class="dia" [class.hoy]="dia.fecha === hoyIso">{{ dia.fecha | date: 'EEEE d \\'de\\' MMMM' }} @if (dia.fecha === hoyIso) { · hoy }</h3>
        @for (o of dia.items; track o.obligacionId + o.fechaOriginal) {
          <div class="pago" [class]="o.estado">
            <div class="crece">
              <strong>{{ o.nombre }}</strong> @if (o.ajustada) { <small>(cambiado)</small> }
              <br /><small>{{ o.categoriaNombre }} @if (o.proveedorNombre) { · {{ o.proveedorNombre }} }
                @if (o.estado === 'pagado' && o.pagadoEn) { · pagado el {{ o.pagadoEn | date: 'mediumDate' }} }
                @if (o.estado === 'vencido') { · venció hace {{ -o.diasParaVencer }} días }
              </small>
            </div>
            <div class="monto">{{ (o.montoPagado ?? o.monto) | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
            <div class="estado">{{ estados[o.estado] }}</div>
            @if (gestiona && (o.estado === 'pendiente' || o.estado === 'vencido')) {
              <button mat-flat-button (click)="pagar(o)">Pagar</button>
              <button mat-icon-button [matMenuTriggerFor]="menu" aria-label="Más opciones"><mat-icon>more_vert</mat-icon></button>
              <mat-menu #menu="matMenu">
                <button mat-menu-item (click)="ajustar(o)"><mat-icon>edit_calendar</mat-icon> Cambiar monto o fecha</button>
                <button mat-menu-item (click)="omitir(o)"><mat-icon>event_busy</mat-icon> Esta vez no se paga</button>
              </mat-menu>
            }
          </div>
        }
      } @empty {
        <p class="vacio">No hay pagos en este periodo. Agréguelos en <a routerLink="/calendario/obligaciones">Pagos del negocio</a>.</p>
      }
    }
  `,
  styles: `
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .controles { display: flex; align-items: center; gap: 16px; flex-wrap: wrap; margin-bottom: 16px; }
    .mes { display: flex; align-items: center; gap: 4px; font: var(--mat-sys-title-medium); }
    .nombre-mes { display: inline-block; min-width: 150px; text-align: center; }
    .nombre-mes::first-letter, .dia::first-letter { text-transform: uppercase; }
    .dia { font: var(--mat-sys-title-small); margin: 20px 0 6px; color: var(--mat-sys-on-surface-variant); }
    .dia.hoy { color: var(--mat-sys-primary); }
    .pago { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; padding: 10px 12px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 8px; margin-bottom: 6px; }
    .pago.vencido { border-color: var(--mat-sys-error); background: color-mix(in srgb, var(--mat-sys-error-container) 35%, transparent); }
    .pago.pagado, .pago.omitido { opacity: 0.65; }
    .crece { flex: 1 1 220px; }
    .monto { font: var(--mat-sys-title-medium); white-space: nowrap; }
    .estado { min-width: 80px; font: var(--mat-sys-label-large); }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { color: var(--mat-sys-on-surface-variant); padding: 24px 0; }
  `,
})
export class Calendario {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly gestiona = inject(Sesion).tiene('calendario.gestionar');
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_OCURRENCIA;
  protected readonly hoyIso = (() => {
    const d = hoy();
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
  })();
  protected readonly vista = signal<'proximos' | 'mes'>('proximos');
  protected readonly mes = signal(new Date(hoy().getFullYear(), hoy().getMonth(), 1));

  protected readonly calendario = rxResource({
    params: () => ({ vista: this.vista(), mes: this.mes() }),
    stream: ({ params }) =>
      params.vista === 'proximos'
        ? this.http.get<CalendarioDto>(api('/api/v1/calendario/proximos'))
        : this.http.get<CalendarioDto>(api('/api/v1/calendario'), {
            params: new HttpParams().set('mes', `${params.mes.getFullYear()}-${String(params.mes.getMonth() + 1).padStart(2, '0')}`),
          }),
  });

  /** Agrupados por fecha de vencimiento, en orden. */
  protected readonly dias = computed(() => {
    const grupos = new Map<string, Ocurrencia[]>();
    for (const o of [...(this.calendario.value()?.ocurrencias ?? [])].sort((a, b) => a.fechaVencimiento.localeCompare(b.fechaVencimiento))) {
      grupos.set(o.fechaVencimiento, [...(grupos.get(o.fechaVencimiento) ?? []), o]);
    }
    return [...grupos.entries()].map(([fecha, items]) => ({ fecha, items }));
  });

  protected mover(meses: number): void {
    this.mes.update(m => new Date(m.getFullYear(), m.getMonth() + meses, 1));
  }

  private ruta(o: Ocurrencia): string {
    return `/api/v1/calendario/obligaciones/${o.obligacionId}/ocurrencias/${o.fechaOriginal}`;
  }

  protected async pagar(o: Ocurrencia): Promise<void> {
    const r = await firstValueFrom(this.dialogo.open(DialogoPago, { data: o }).afterClosed());
    if (!r) return;
    await this.hacer(() => firstValueFrom(this.http.post(api(`${this.ruta(o)}/pagar`), r)), 'Pago registrado; quedó como gasto.');
  }

  protected async ajustar(o: Ocurrencia): Promise<void> {
    const r = await firstValueFrom(this.dialogo.open(DialogoAjusteOcurrencia, { data: o }).afterClosed());
    if (!r) return;
    await this.hacer(() => firstValueFrom(this.http.put(api(this.ruta(o)), r)), 'Vencimiento cambiado.');
  }

  protected async omitir(o: Ocurrencia): Promise<void> {
    const si = await firstValueFrom(
      this.dialogo
        .open<DialogoConfirmar, DatosConfirmar, boolean>(DialogoConfirmar, {
          data: { titulo: 'Esta vez no se paga', mensaje: `${o.nombre} del ${o.fechaVencimiento} queda omitido. Los siguientes vencimientos siguen igual.`, boton: 'Omitir' },
        })
        .afterClosed(),
    );
    if (!si) return;
    await this.hacer(() => firstValueFrom(this.http.post(api(`${this.ruta(o)}/omitir`), {})), 'Vencimiento omitido.');
  }

  private async hacer(accion: () => Promise<unknown>, mensaje: string): Promise<void> {
    try {
      await accion();
      this.avisos.ok(mensaje);
      this.calendario.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
