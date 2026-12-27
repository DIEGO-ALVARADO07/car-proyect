import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { consulta } from '../../core/consulta';
import { descargar } from '../../core/descargas';
import { InventarioQuieto } from '../../core/modelos';

/** RF-REP-02: productos con stock que no se venden hace N días (o nunca) y la plata que tienen quieta. */
@Component({
  selector: 'app-inventario-quieto',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, CurrencyPipe, DatePipe, DecimalPipe, MatButtonModule, MatButtonToggleModule, MatCardModule, MatIconModule, MatPaginatorModule, MatProgressBarModule],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Inventario quieto</h1>
      <button mat-stroked-button (click)="excel()"><mat-icon>download</mat-icon> Excel</button>
    </div>
    <p>Productos con stock que no se han vendido en los últimos:</p>
    <mat-button-toggle-group [value]="dias()" (change)="elegirDias($event.value)" aria-label="Días sin vender" class="dias">
      @for (d of opciones; track d) { <mat-button-toggle [value]="d">{{ d }} días</mat-button-toggle> }
    </mat-button-toggle-group>
    @if (reporte.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (reporte.error()) { <p class="negativo">{{ error(reporte.error()) }}</p> }

    @if (reporte.value(); as r) {
      <div class="tarjetas">
        <mat-card appearance="outlined"><mat-card-content><div class="etiqueta">Productos</div><div class="valor">{{ r.productos | number }}</div></mat-card-content></mat-card>
        <mat-card appearance="outlined"><mat-card-content><div class="etiqueta">Unidades</div><div class="valor">{{ r.unidades | number: '1.0-2' }}</div></mat-card-content></mat-card>
        @if (r.valorInmovilizado !== null) {
          <mat-card appearance="outlined"><mat-card-content><div class="etiqueta">Plata quieta (al costo)</div><div class="valor">{{ r.valorInmovilizado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div></mat-card-content></mat-card>
        }
      </div>
      <div class="tabla-ancha">
        <table class="tabla">
          <thead><tr><th>Referencia</th><th>Producto</th><th>Ubicación</th><th class="numero">Stock</th><th>Última venta</th>@if (r.valorInmovilizado !== null) {<th class="numero">Valor</th>}</tr></thead>
          <tbody>
            @for (i of r.items; track i.productoId) {
              <tr>
                <td><a [routerLink]="['/productos', i.productoId]">{{ i.referencia }}</a></td>
                <td>{{ i.nombre }}</td>
                <td>{{ i.ubicacion }}</td>
                <td class="numero">{{ i.stock | number: '1.0-2' }}</td>
                <td>{{ i.ultimaVenta ? (i.ultimaVenta | date: 'mediumDate') + ' (' + i.diasSinVender + ' días)' : 'Nunca' }}</td>
                @if (r.valorInmovilizado !== null) { <td class="numero">{{ i.valorInmovilizado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td> }
              </tr>
            } @empty {
              <tr><td colspan="6" class="vacio">Todo lo que hay en stock se ha vendido en este tiempo.</td></tr>
            }
          </tbody>
        </table>
      </div>
      @if (r.productos > tamano) {
        <mat-paginator [length]="r.productos" [pageIndex]="pagina()" [pageSize]="tamano" [hidePageSize]="true" (page)="pagina.set($event.pageIndex)" />
      }
    }
  `,
  styles: `
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .dias { margin-bottom: 16px; flex-wrap: wrap; }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; font-variant-numeric: tabular-nums; }
    .vacio { text-align: center; color: var(--mat-sys-on-surface-variant); padding: 16px; }
  `,
})
export class PantallaInventarioQuieto {
  private readonly http = inject(HttpClient);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly opciones = [30, 60, 90, 180, 365];
  protected readonly dias = signal(90);
  protected readonly tamano = 50;
  protected readonly pagina = signal(0);

  protected readonly reporte = consulta({
    params: () => ({ dias: this.dias(), pagina: this.pagina() }),
    stream: ({ params }) =>
      this.http.get<InventarioQuieto>(api('/api/v1/inventario/sin-movimiento'), {
        params: new HttpParams().set('dias', params.dias).set('pagina', params.pagina + 1).set('tamano', this.tamano),
      }),
  });

  protected elegirDias(dias: number): void {
    this.dias.set(dias);
    this.pagina.set(0);
  }

  protected async excel(): Promise<void> {
    try {
      await descargar(this.http, '/api/v1/inventario/sin-movimiento/excel', new HttpParams().set('dias', this.dias()), 'inventario-quieto.xlsx');
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
