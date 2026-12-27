import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { api, mensajeError } from '../../core/api';
import { consulta } from '../../core/consulta';
import { AutorizacionCliente } from '../../core/modelos';

const ORIGENES: Record<AutorizacionCliente['origen'], string> = {
  ficha: 'En los datos del cliente',
  venta: 'En una venta',
  whatsapp: 'El cliente, por WhatsApp',
  anterior: 'Antes de guardar el historial',
};

/** RNF-LEG-01: la prueba de cada autorización del cliente (la puede pedir en cualquier momento). */
@Component({
  selector: 'app-autorizaciones-cliente',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, MatButtonModule, MatDialogModule, MatProgressBarModule],
  template: `
    <h2 mat-dialog-title>Autorizaciones de {{ datos.nombre }}</h2>
    <mat-dialog-content>
      @if (historial.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
      @if (historial.error()) { <p class="negativo">{{ error(historial.error()) }}</p> }
      @for (a of historial.value() ?? []; track a.id) {
        <section class="registro">
          <strong>{{ a.datos ? 'Autorizó el uso de sus datos' : 'Retiró la autorización' }}</strong>
          <small>{{ a.fecha | date: 'medium' }} · {{ origenes[a.origen] }}@if (a.usuarioNombre) { · registró {{ a.usuarioNombre }} }</small>
          @if (a.datos) { <div>Canales de cobro: {{ canales(a) }}</div> }
          @if (a.datos || a.origen === 'whatsapp') { <p class="texto">{{ a.texto }}</p> }
        </section>
      } @empty {
        @if (!historial.isLoading() && !historial.error()) { <p>Este cliente no ha autorizado el uso de sus datos.</p> }
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end"><button mat-button mat-dialog-close>Cerrar</button></mat-dialog-actions>
  `,
  styles: `
    .registro { display: flex; flex-direction: column; gap: 4px; padding: 12px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .registro:last-child { border-bottom: 0; }
    .texto { margin: 0; padding: 8px; border-radius: 8px; background: var(--mat-sys-surface-container); font: var(--mat-sys-body-small); }
    small { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class AutorizacionesCliente {
  private readonly http = inject(HttpClient);
  protected readonly datos = inject<{ id: string; nombre: string }>(MAT_DIALOG_DATA);
  protected readonly error = mensajeError;
  protected readonly origenes = ORIGENES;
  protected readonly historial = consulta({
    stream: () => this.http.get<AutorizacionCliente[]>(api(`/api/v1/clientes/${this.datos.id}/autorizaciones`)),
  });

  protected canales(a: AutorizacionCliente): string {
    const lista = [a.whatsapp && `WhatsApp ${a.whatsapp}`, a.llamada && `llamada al ${a.llamada}`, a.correo && `correo ${a.correo}`].filter(Boolean);
    return lista.length ? lista.join(', ') : 'ninguno';
  }
}
