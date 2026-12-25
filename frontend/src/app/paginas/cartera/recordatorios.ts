import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { Recordatorio } from '../../core/modelos';

const TIPOS: Record<string, string> = { preventivo: 'Antes del vencimiento', dia_vencimiento: 'Día del vencimiento', mora: 'En mora' };
const ESTADOS: Record<string, string> = {
  programado: 'Programado', enviado: 'Enviado', entregado: 'Entregado', leido: 'Leído', fallido: 'Falló', omitido: 'No se envió',
};
const MOTIVOS: Record<string, string> = {
  sin_autorizacion: 'el cliente no autorizó WhatsApp',
  fuera_horario: 'fuera del horario de la Ley 2300',
  festivo: 'era festivo',
  ya_contactado_semana: 'ya se le contactó esa semana',
  tope_whatsapp: 'se llegó al tope de WhatsApp del plan',
  credito_pagado: 'el crédito ya estaba pagado',
  sin_configurar: 'WhatsApp no está configurado',
};

/** RF-CAR-29: los recordatorios por WhatsApp del crédito, enviados u omitidos con su motivo. */
@Component({
  selector: 'app-recordatorios-credito',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, MatButtonModule, MatIconModule],
  template: `
    <h2 class="subtitulo">Recordatorios por WhatsApp</h2>
    @for (r of lista(); track r.id) {
      <div class="recordatorio" [class.omitido]="r.estado === 'omitido'" [class.fallido]="r.estado === 'fallido'">
        <div class="crece">
          <strong>{{ tipos[r.tipo] ?? r.tipo }}</strong> · {{ r.fecha | date: 'mediumDate' }} · {{ estados[r.estado] ?? r.estado }}
          @if (r.motivoOmision) { <small>: {{ motivos[r.motivoOmision] ?? r.motivoOmision }}</small> }
          @if (r.error) { <small class="negativo"> ({{ r.error }})</small> }
          <br /><small>{{ r.destino ?? 'Sin número' }} @if (r.enviadoEn) { · enviado {{ r.enviadoEn | date: 'd MMM, h:mm a' }} } @if (r.intentos > 1) { · {{ r.intentos }} intentos }</small>
          @if (abierto() === r.id) { <p class="mensaje">{{ r.mensaje }}</p> }
        </div>
        <button mat-icon-button (click)="abierto.set(abierto() === r.id ? null : r.id)" [attr.aria-label]="abierto() === r.id ? 'Ocultar el mensaje' : 'Ver el mensaje'">
          <mat-icon>{{ abierto() === r.id ? 'expand_less' : 'chat' }}</mat-icon>
        </button>
      </div>
    } @empty {
      <p class="vacio">Ninguno todavía. Se activan en Ajustes del negocio → Crédito y solo le llegan a clientes que autorizaron WhatsApp.</p>
    }
  `,
  styles: `
    .subtitulo { font: var(--mat-sys-title-medium); margin: 24px 0 8px; }
    .recordatorio { display: flex; align-items: flex-start; gap: 8px; padding: 8px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .recordatorio.omitido { opacity: 0.7; }
    .crece { flex: 1; }
    .mensaje { white-space: pre-wrap; background: var(--mat-sys-surface-container); padding: 8px; border-radius: 8px; margin: 6px 0 0; }
    small, .vacio { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class RecordatoriosCredito {
  readonly lista = input.required<Recordatorio[]>();
  protected readonly tipos = TIPOS;
  protected readonly estados = ESTADOS;
  protected readonly motivos = MOTIVOS;
  protected readonly abierto = signal<string | null>(null);
}
