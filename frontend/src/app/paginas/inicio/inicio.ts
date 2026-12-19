import { CurrencyPipe, DecimalPipe, PercentPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { api, mensajeError } from '../../core/api';
import { PanelFinanzas, Periodo } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { Avisos } from '../../core/avisos';
import { descargar } from '../../core/descargas';

interface Indicador {
  titulo: string;
  valor: number;
  variacion: number | null;
  /** true = subir es malo (gastos). */
  invertido?: boolean;
}

/** Inicio: con permiso de finanzas, el panel del periodo (RF-FIN-01 a 03); si no, el saludo. */
@Component({
  selector: 'app-inicio',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CurrencyPipe, DecimalPipe, PercentPipe, MatButtonModule, MatCardModule, MatButtonToggleModule, MatIconModule, MatProgressBarModule, MatTableModule],
  template: `
    <h1 class="titulo-pagina">Hola, {{ sesion.usuario()?.nombre }}</h1>

    @if (verFinanzas) {
      <div class="fila-filtros">
        <mat-button-toggle-group [value]="periodo()" (change)="periodo.set($event.value)" aria-label="Periodo">
          <mat-button-toggle value="dia">Hoy</mat-button-toggle>
          <mat-button-toggle value="semana">Esta semana</mat-button-toggle>
          <mat-button-toggle value="mes">Este mes</mat-button-toggle>
        </mat-button-toggle-group>
        <span class="espacio"></span>
        <button mat-stroked-button (click)="flujoCaja()"><mat-icon>download</mat-icon> Flujo de caja (Excel)</button>
      </div>
      @if (panel.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
      @if (panel.error(); as e) { <p class="error">{{ mensaje(e) }}</p> }

      @if (panel.hasValue()) {
        <div class="indicadores">
          @for (i of indicadores(); track i.titulo) {
            <mat-card appearance="outlined">
              <mat-card-content>
                <div class="etiqueta">{{ i.titulo }}</div>
                <div class="valor">{{ i.valor | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
                @if (i.variacion !== null) {
                  <div class="variacion" [class.bien]="(i.variacion >= 0) !== !!i.invertido" [class.mal]="(i.variacion < 0) !== !!i.invertido">
                    <mat-icon inline>{{ i.variacion >= 0 ? 'trending_up' : 'trending_down' }}</mat-icon>
                    {{ i.variacion / 100 | percent: '1.0-1' }} frente al periodo anterior
                  </div>
                }
              </mat-card-content>
            </mat-card>
          }
        </div>

        <mat-card appearance="outlined" class="tabla">
          <mat-card-header><mat-card-title>Lo más vendido</mat-card-title></mat-card-header>
          <mat-card-content>
            @if (panel.value().topPorVentas.length === 0) {
              <p>Todavía no hay ventas en este periodo.</p>
            } @else {
              <table mat-table [dataSource]="panel.value().topPorVentas">
                <ng-container matColumnDef="producto">
                  <th mat-header-cell *matHeaderCellDef>Producto</th>
                  <td mat-cell *matCellDef="let p">{{ p.referencia }} · {{ p.descripcion }}</td>
                </ng-container>
                <ng-container matColumnDef="cantidad">
                  <th mat-header-cell *matHeaderCellDef class="numero">Cantidad</th>
                  <td mat-cell *matCellDef="let p" class="numero">{{ p.cantidad | number: '1.0-3' }}</td>
                </ng-container>
                <ng-container matColumnDef="total">
                  <th mat-header-cell *matHeaderCellDef class="numero">Ventas</th>
                  <td mat-cell *matCellDef="let p" class="numero">{{ p.totalVentas | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
                </ng-container>
                <tr mat-header-row *matHeaderRowDef="columnas"></tr>
                <tr mat-row *matRowDef="let fila; columns: columnas"></tr>
              </table>
            }
          </mat-card-content>
        </mat-card>
      }
    } @else {
      <p>Use el menú para ir a sus tareas.</p>
    }
  `,
  styles: `
    .indicadores { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 16px; margin: 16px 0; }
    .etiqueta { font: var(--mat-sys-label-large); color: var(--mat-sys-on-surface-variant); }
    .valor { font: var(--mat-sys-headline-medium); margin: 4px 0; }
    .variacion { font: var(--mat-sys-body-small); display: flex; align-items: center; gap: 4px; color: var(--mat-sys-on-surface-variant); }
    .bien { color: #1b7f3b; }
    .mal { color: var(--mat-sys-error); }
    .tabla table { width: 100%; }
    .error { color: var(--mat-sys-error); }
    .espacio { flex: 1; }
  `,
})
export class Inicio {
  private readonly http = inject(HttpClient);
  private readonly avisos = inject(Avisos);
  protected readonly sesion = inject(Sesion);
  protected readonly verFinanzas = this.sesion.tiene('finanzas.ver');
  protected readonly periodo = signal<Periodo>('dia');
  protected readonly columnas = ['producto', 'cantidad', 'total'];
  protected readonly mensaje = mensajeError;

  /** RF-FIN-04: entradas y salidas del periodo elegido, día por día, en Excel. */
  protected async flujoCaja(): Promise<void> {
    try {
      await descargar(this.http, '/api/v1/finanzas/flujo-caja/excel', new HttpParams().set('periodo', this.periodo()), 'flujo-de-caja.xlsx');
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected readonly panel = rxResource({
    params: () => (this.verFinanzas ? this.periodo() : undefined),
    stream: ({ params }) => this.http.get<PanelFinanzas>(api('/api/v1/finanzas/panel'), { params: { periodo: params } }),
  });

  protected readonly indicadores = computed<Indicador[]>(() => {
    if (!this.panel.hasValue()) return [];
    const { actual: a, variacion: v } = this.panel.value();
    return [
      { titulo: 'Ventas', valor: a.totalVentas, variacion: v.totalVentas },
      { titulo: 'Margen bruto', valor: a.margenBruto, variacion: v.margenBruto },
      { titulo: 'Gastos', valor: a.gastos, variacion: v.gastos, invertido: true },
      { titulo: 'Utilidad', valor: a.utilidad, variacion: v.utilidad },
      { titulo: 'Flujo de efectivo', valor: a.flujoEfectivoNeto, variacion: v.flujoEfectivoNeto },
    ];
  });
}
