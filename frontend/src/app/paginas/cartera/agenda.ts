import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { api, mensajeError } from '../../core/api';
import { consulta } from '../../core/consulta';
import { AgendaCobro, Pagina } from '../../core/modelos';
import { CANALES_GESTION, RESULTADOS_GESTION, texto } from '../../core/textos';

/** RF-CAR-10: a quién cobrar hoy: promesas de pago para hoy y créditos con cuotas vencidas. */
@Component({
  selector: 'app-agenda',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, CurrencyPipe, DatePipe, MatButtonModule, MatCardModule, MatIconModule, MatPaginatorModule, MatProgressBarModule, MatTooltipModule],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/cartera" aria-label="Volver a la cartera"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Agenda de cobro de hoy</h1>
    </div>
    @if (agenda.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (agenda.error()) { <p class="negativo">{{ error(agenda.error()) }}</p> }

    @for (a of agenda.value()?.items ?? []; track a.creditoId) {
      <mat-card appearance="outlined" class="tarjeta">
        <mat-card-content>
          <div class="fila">
            <div class="crece">
              <span class="motivo" [class.promesa]="a.motivo === 'promesa_hoy'">{{ a.motivo === 'promesa_hoy' ? 'Prometió pagar hoy' : a.diasMora + ' días de mora' }}</span>
              <h3><a [routerLink]="['/cartera', a.creditoId]">{{ a.clienteNombre }}</a></h3>
              <div>
                Vencido <strong>{{ a.valorVencido | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong>
                @if (a.valorPromesa) { · prometió {{ a.valorPromesa | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} }
                · saldo {{ a.saldo | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} · venta {{ a.ventaNumero }}
              </div>
              <small>
                @if (a.ultimaGestionFecha) {
                  Última gestión: {{ resultado(a.ultimaGestionResultado) }} por {{ canal(a.ultimaGestionCanal) }}, {{ a.ultimaGestionFecha | date: 'medium' }}
                } @else { Sin gestiones todavía }
                · {{ a.responsableNombre }}
                @if (a.telefono && !a.autorizaLlamada) { <br />No autorizó llamadas de cobro }
              </small>
            </div>
            <div class="contacto">
              @if (a.telefono) {
                <a mat-icon-button [href]="'tel:' + a.telefono" matTooltip="Llamar {{ a.telefono }}" aria-label="Llamar"><mat-icon>call</mat-icon></a>
              }
              @if (a.whatsapp && a.autorizaWhatsapp) {
                <a mat-icon-button [href]="whatsapp(a.whatsapp)" target="_blank" rel="noopener" matTooltip="WhatsApp" aria-label="Escribir por WhatsApp"><mat-icon>chat</mat-icon></a>
              }
              <a mat-stroked-button [routerLink]="['/cartera', a.creditoId]">Abrir</a>
            </div>
          </div>
        </mat-card-content>
      </mat-card>
    } @empty {
      @if (!agenda.isLoading() && !agenda.error()) { <p class="vacio">No hay cobros pendientes para hoy.</p> }
    }
    @if ((agenda.value()?.total ?? 0) > tamano) {
      <mat-paginator [length]="agenda.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="tamano" [hidePageSize]="true" (page)="pagina.set($event.pageIndex)" />
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; margin-bottom: 16px; }
    .encabezado h1 { margin: 0; }
    .tarjeta { margin-bottom: 12px; }
    .fila { display: flex; gap: 16px; align-items: center; flex-wrap: wrap; }
    .crece { flex: 1 1 300px; }
    h3 { margin: 4px 0; font: var(--mat-sys-title-medium); }
    .motivo { font: var(--mat-sys-label-medium); color: var(--mat-sys-error); }
    .motivo.promesa { color: var(--mat-sys-primary); }
    .contacto { display: flex; gap: 4px; align-items: center; }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { color: var(--mat-sys-on-surface-variant); padding: 24px 0; }
  `,
})
export class Agenda {
  private readonly http = inject(HttpClient);
  protected readonly error = mensajeError;
  protected readonly canal = (v: string | null) => texto(CANALES_GESTION, v);
  protected readonly resultado = (v: string | null) => texto(RESULTADOS_GESTION, v);

  protected readonly tamano = 20;
  protected readonly pagina = signal(0);

  protected readonly agenda = consulta({
    params: () => this.pagina(),
    stream: ({ params }) =>
      this.http.get<Pagina<AgendaCobro>>(api('/api/v1/cartera/agenda'), {
        params: new HttpParams().set('pagina', params + 1).set('tamano', this.tamano),
      }),
  });

  protected whatsapp(numero: string): string {
    return `https://wa.me/${numero.replace(/\D/g, '')}`;
  }
}
