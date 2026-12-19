import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Pagina, SolicitudCreditoDetalle, Venta } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { ESTADOS_SOLICITUD, FRECUENCIAS } from '../../core/textos';
import { DatosTexto, DialogoTexto } from '../ventas/dialogos-venta';

/** RF-CAR-15, 16: primeros créditos que esperan la decisión del Dueño. El vendedor ve las suyas y puede retirarlas. */
@Component({
  selector: 'app-solicitudes',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink, CurrencyPipe, DatePipe, DecimalPipe, MatButtonModule, MatButtonToggleModule, MatCardModule, MatIconModule,
    MatProgressBarModule,
  ],
  template: `
    <h1 class="titulo-pagina">Solicitudes de crédito</h1>
    <mat-button-toggle-group [value]="estado()" (change)="estado.set($event.value)" aria-label="Estado de las solicitudes" class="estados">
      <mat-button-toggle value="pendiente">Pendientes</mat-button-toggle>
      <mat-button-toggle value="">Todas</mat-button-toggle>
    </mat-button-toggle-group>
    @if (solicitudes.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (solicitudes.error()) { <p class="negativo">{{ error(solicitudes.error()) }}</p> }

    @for (s of solicitudes.value()?.items ?? []; track s.id) {
      <mat-card appearance="outlined" class="tarjeta">
        <mat-card-content>
          <div class="cabeza">
            <div>
              <h3><a [routerLink]="['/clientes', s.cliente.id]">{{ s.cliente.nombre }}</a></h3>
              <small>{{ s.cliente.tipoDocumento.toUpperCase() }} {{ s.cliente.numeroDocumento }} · pidió {{ s.solicitadoPorNombre }}, {{ s.creadoEn | date: 'medium' }}</small>
            </div>
            <div class="total">{{ s.total | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
          </div>
          <ul class="lineas">
            @for (l of s.lineas; track l.productoId) {
              <li>{{ l.cantidad | number: '1.0-2' }} × {{ l.referencia }} {{ l.descripcion }}</li>
            }
          </ul>
          <p>
            Cuota inicial {{ s.cuotaInicial | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} · {{ s.numeroCuotas }} cuotas
            {{ (frecuencias[s.frecuencia] ?? s.frecuencia).toLowerCase() }} desde el {{ s.fechaPrimerVencimiento | date: 'mediumDate' }}
          </p>
          @if (s.estado === 'pendiente') {
            <p class="vence">Vence {{ s.expiraEn | date: 'medium' }} si nadie la resuelve.</p>
          } @else {
            <p><strong>{{ estados[s.estado] }}</strong> @if (s.resueltoEn) { el {{ s.resueltoEn | date: 'medium' }} }
              @if (s.motivoRechazo) { · {{ s.motivoRechazo }} }
              @if (s.ventaId) { · <a [routerLink]="['/ventas', s.ventaId]">ver la venta</a> }
            </p>
          }
          @if (s.notas) { <p><small>Notas: {{ s.notas }}</small></p> }
        </mat-card-content>
        @if (s.estado === 'pendiente') {
          <mat-card-actions align="end">
            @if (puedeAprobar) {
              <button mat-button class="peligro" (click)="rechazar(s)" [disabled]="ocupado()">Rechazar</button>
              <button mat-flat-button (click)="aprobar(s)" [disabled]="ocupado()"><mat-icon>check</mat-icon> Aprobar y registrar la venta</button>
            } @else if (s.solicitadoPor === miId) {
              <button mat-button (click)="cancelar(s)" [disabled]="ocupado()">Retirar la solicitud</button>
            }
          </mat-card-actions>
        }
      </mat-card>
    } @empty {
      @if (!solicitudes.isLoading()) { <p class="vacio">{{ estado() === 'pendiente' ? 'No hay solicitudes pendientes.' : 'No hay solicitudes.' }}</p> }
    }
  `,
  styles: `
    .estados { margin-bottom: 16px; }
    .tarjeta { margin-bottom: 12px; }
    .cabeza { display: flex; justify-content: space-between; gap: 16px; align-items: start; }
    h3 { margin: 0; font: var(--mat-sys-title-medium); }
    .total { font: var(--mat-sys-title-large); white-space: nowrap; }
    .lineas { margin: 8px 0; padding-left: 20px; }
    .vence { color: var(--mat-sys-on-surface-variant); }
    .peligro { color: var(--mat-sys-error); }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { color: var(--mat-sys-on-surface-variant); padding: 24px 0; }
  `,
})
export class Solicitudes {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  private readonly router = inject(Router);
  private readonly sesion = inject(Sesion);
  protected readonly puedeAprobar = this.sesion.tiene('cartera.aprobar');
  protected readonly miId = this.sesion.usuario()?.id;
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_SOLICITUD;
  protected readonly frecuencias = FRECUENCIAS;
  protected readonly estado = signal('pendiente');
  protected readonly ocupado = signal(false);

  protected readonly solicitudes = rxResource({
    params: () => this.estado(),
    stream: ({ params }) => {
      let p = new HttpParams().set('tamano', 50);
      if (params) p = p.set('estado', params);
      return this.http.get<Pagina<SolicitudCreditoDetalle>>(api('/api/v1/solicitudes-credito'), { params: p });
    },
  });

  protected async aprobar(s: SolicitudCreditoDetalle): Promise<void> {
    await this.accion(async () => {
      const venta = await firstValueFrom(this.http.post<Venta>(api(`/api/v1/solicitudes-credito/${s.id}/aprobar`), {}));
      this.avisos.ok(`Crédito aprobado: venta ${venta.numero} registrada.`);
      await this.router.navigate(['/ventas', venta.id]);
    });
  }

  protected async rechazar(s: SolicitudCreditoDetalle): Promise<void> {
    const motivo = await firstValueFrom(
      this.dialogo
        .open<DialogoTexto, DatosTexto, string>(DialogoTexto, {
          data: {
            titulo: `Rechazar el crédito de ${s.cliente.nombre}`,
            mensaje: 'No se registra la venta. El vendedor recibe el aviso con el motivo.',
            etiqueta: 'Motivo',
            boton: 'Rechazar',
            peligro: true,
          },
        })
        .afterClosed(),
    );
    if (!motivo) return;
    await this.accion(async () => {
      await firstValueFrom(this.http.post(api(`/api/v1/solicitudes-credito/${s.id}/rechazar`), { motivo }));
      this.avisos.ok('Solicitud rechazada.');
      this.solicitudes.reload();
    });
  }

  protected async cancelar(s: SolicitudCreditoDetalle): Promise<void> {
    await this.accion(async () => {
      await firstValueFrom(this.http.post(api(`/api/v1/solicitudes-credito/${s.id}/cancelar`), {}));
      this.avisos.ok('Solicitud retirada.');
      this.solicitudes.reload();
    });
  }

  private async accion(hacer: () => Promise<void>): Promise<void> {
    this.ocupado.set(true);
    try {
      await hacer();
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }
}
